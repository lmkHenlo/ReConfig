using System;
using System.Collections.Generic;
using ReConfig.UI.Fonts;

namespace ReConfig.UI
{
    [Flags]
    public enum WindowFlags
    {
        None = 0,
        /// <summary>Size to fit the content (popups, tooltips, splash).</summary>
        AutoResize = 1,
        NoBackground = 2,
        /// <summary>Not hoverable, never takes clicks (splash, tooltips).</summary>
        NoInputs = 4,
        Popup = 8,
        Tooltip = 16,
        NoScrollbar = 32,
        Child = 64,
        /// <summary>Background is drawn with FrameBg (ImGui's ChildFlags_FrameStyle).</summary>
        FrameStyle = 128,
    }

    internal sealed class GroupData
    {
        public Vec2 BackupCursorPos;
        public Vec2 BackupCursorMaxPos;
        public float BackupIndent;
        public float BackupCurrLineHeight;
        public float BackupCurrLineTextBaseOffset;
        public bool Hovered;
        public bool Active;
        public bool Deactivated;
        public bool Edited;
        public bool ActivatedThisFrame;
    }

    internal sealed class Window
    {
        public uint Id;
        public string Name;
        public WindowFlags Flags;
        public Window Parent;
        public Window Root;
        public RectF Rect;
        public RectF InnerRect;   // Rect minus borders and scrollbar
        public RectF ClipRect;    // what content is clipped to
        public RectF WorkRect;    // layout area (inner rect minus padding)
        public Vec2 Padding;
        public DrawList Dl;       // the root's content list (children draw into their root's list)
        public DrawList BgDl;     // root windows only: background, drawn before Dl

        public Vec2 CursorPos;
        public Vec2 CursorPosPrevLine;
        public Vec2 CursorStartPos;
        public Vec2 CursorMaxPos;
        public float CurrLineHeight;
        public float PrevLineHeight;
        public float CurrLineTextBaseOffset;
        public float PrevLineTextBaseOffset;
        public bool IsSameLine;
        public float Indent;
        public float ItemWidthDefault;
        public readonly List<float> ItemWidthStack = new List<float>();
        public readonly List<float> TextWrapPosStack = new List<float>();
        public readonly List<GroupData> GroupStack = new List<GroupData>();

        public float ScrollY;
        public float ScrollMaxY;
        public float ContentHeight;      // measured last frame
        public Vec2 ContentSize;         // measured last frame (for auto-resize)
        public bool HasScrollbar;
        public float? ScrollTargetY;
        public float MaxHeight = float.MaxValue;
        public int LastFrameActive = -1;
        public int FirstFrame = -1;
        public bool Hidden;              // first frame of an auto-resized window: laid out, not drawn
        public int Order;                // z-order of root windows this frame
        public readonly List<Window> ChildrenThisFrame = new List<Window>();
    }

    internal struct PopupRef
    {
        public uint Id;
        public Vec2 OpenMousePos;
        public int OpenFrame;
        public Window Window;
    }

    /// <summary>The finished frame: all vertices and indices, and draw commands in back-to-front order.</summary>
    public sealed class DrawData
    {
        public DrawVert[] Vtx = new DrawVert[4096];
        public int VtxCount;
        public int[] Idx = new int[8192];
        public int IdxCount;
        public readonly List<DrawCmd> Cmds = new List<DrawCmd>();
        public FontAtlas Atlas;

        internal void Clear()
        {
            VtxCount = 0;
            IdxCount = 0;
            Cmds.Clear();
        }

        internal void Append(DrawList dl)
        {
            if (dl.IdxCount == 0) return;
            if (VtxCount + dl.VtxCount > Vtx.Length) Array.Resize(ref Vtx, Math.Max(Vtx.Length * 2, VtxCount + dl.VtxCount));
            if (IdxCount + dl.IdxCount > Idx.Length) Array.Resize(ref Idx, Math.Max(Idx.Length * 2, IdxCount + dl.IdxCount));
            Array.Copy(dl.Vtx, 0, Vtx, VtxCount, dl.VtxCount);
            var baseV = VtxCount;
            for (var i = 0; i < dl.IdxCount; i++) Idx[IdxCount + i] = dl.Idx[i] + baseV;
            foreach (var c in dl.Cmds)
            {
                if (c.IdxCount == 0 || c.Clip.IsEmpty) continue;
                Cmds.Add(new DrawCmd { Clip = c.Clip, IdxOffset = c.IdxOffset + IdxCount, IdxCount = c.IdxCount });
            }
            VtxCount += dl.VtxCount;
            IdxCount += dl.IdxCount;
        }
    }

    /// <summary>
    /// A small immediate-mode GUI that follows Dear ImGui's model and look: call <see cref="NewFrame"/>, submit
    /// windows and widgets, then <see cref="Render"/> and hand the <see cref="DrawData"/> to a backend.
    /// Nothing here depends on Unity.
    /// </summary>
    public sealed partial class Gui
    {
        public readonly Style Style = new Style();
        public readonly GuiIO IO = new GuiIO();
        public Font Font { get; private set; }
        public FontAtlas Atlas { get; }
        public float FontSize => Font.Size;
        public int FrameCount { get; private set; }
        public double Time { get; private set; }
        public readonly DrawData DrawData = new DrawData();

        // Mouse.
        private readonly bool[] _mouseDownPrev = new bool[3];
        private readonly float[] _mouseDownDuration = { -1f, -1f, -1f };
        private readonly float[] _mouseDownDurationPrev = { -1f, -1f, -1f };
        private readonly double[] _mouseClickedTime = { -10, -10, -10 };
        private readonly Vec2[] _mouseClickedPos = new Vec2[3];
        public readonly bool[] MouseClicked = new bool[3];
        public readonly bool[] MouseReleased = new bool[3];
        public readonly bool[] MouseDoubleClicked = new bool[3];
        public Vec2 MouseDelta { get; private set; }
        private Vec2 _mousePosPrev = new Vec2(-10000f, -10000f);
        private float _mouseStationaryTimer;

        // Keys.
        private readonly Dictionary<GuiKey, float> _keyDownDuration = new Dictionary<GuiKey, float>();
        private readonly Dictionary<GuiKey, float> _keyDownDurationPrev = new Dictionary<GuiKey, float>();

        // Items.
        public uint HoveredId { get; private set; }
        private uint _hoveredIdPrevFrame;
        private float _hoveredIdTimer;
        public uint ActiveId { get; private set; }
        private uint _activeIdPrevFrame;
        private bool _activeIdIsAlive;
        private bool _activeIdJustActivated;
        private Window _activeIdWindow;
        public Vec2 ActiveIdClickOffset;

        public uint LastItemId { get; private set; }
        public RectF LastItemRect { get; private set; }
        private bool _lastItemHovered;
        private bool _lastItemHoveredRaw;
        private bool _lastItemEdited;
        private uint _keyboardOwner;

        // Windows.
        private readonly Dictionary<uint, Window> _windows = new Dictionary<uint, Window>();
        private readonly List<Window> _windowStack = new List<Window>();
        private readonly List<Window> _rootsThisFrame = new List<Window>();
        private List<Window> _rootsPrevFrame = new List<Window>();
        private Window _current;
        private Window _hoveredWindow;
        private Window _hoveredRoot;
        private bool _blockInputThisFrame;
        // A List used as a stack: Stack<T> is in System.dll on older Unity versions and in mscorlib on newer ones.
        private readonly List<DrawList> _freeLists = new List<DrawList>();
        private readonly List<DrawList> _usedLists = new List<DrawList>();

        // Popups.
        private readonly List<PopupRef> _openPopups = new List<PopupRef>();
        private readonly List<uint> _beginPopupStack = new List<uint>();

        // IDs and storage.
        private readonly List<uint> _idStack = new List<uint>();
        private readonly Dictionary<uint, bool> _boolStorage = new Dictionary<uint, bool>();
        private readonly Dictionary<uint, float> _floatStorage = new Dictionary<uint, float>();

        // Disabled scope.
        private int _disabledDepth;
        private float _disabledAlphaBackup;

        // Next-item settings.
        private float _nextItemWidth = float.NaN;
        private bool? _nextItemOpen;

        // Tooltip text requested this frame (shown after the frame's windows).
        private string _pendingTooltip;
        private uint _tooltipItem;

        public Gui(FontAtlas atlas)
        {
            Atlas = atlas;
        }

        public void SetFont(Font font) => Font = font;

        // ================================================================================================ frame

        public void NewFrame()
        {
            if (Font == null) throw new InvalidOperationException("SetFont before NewFrame");
            FrameCount++;
            Time += IO.DeltaTime;

            // Mouse.
            MouseDelta = IsMousePosValid(IO.MousePos) && IsMousePosValid(_mousePosPrev) ? IO.MousePos - _mousePosPrev : Vec2.Zero;
            if (Math.Abs(MouseDelta.X) > 0.5f || Math.Abs(MouseDelta.Y) > 0.5f) _mouseStationaryTimer = 0f;
            else _mouseStationaryTimer += IO.DeltaTime;
            _mousePosPrev = IO.MousePos;
            for (var b = 0; b < 3; b++)
            {
                var down = IO.MouseDown[b];
                MouseClicked[b] = down && !_mouseDownPrev[b];
                MouseReleased[b] = !down && _mouseDownPrev[b];
                _mouseDownDurationPrev[b] = _mouseDownDuration[b];
                _mouseDownDuration[b] = down ? (_mouseDownDuration[b] < 0f ? 0f : _mouseDownDuration[b] + IO.DeltaTime) : -1f;
                MouseDoubleClicked[b] = false;
                if (MouseClicked[b])
                {
                    var d = IO.MousePos - _mouseClickedPos[b];
                    if (Time - _mouseClickedTime[b] < IO.MouseDoubleClickTime && d.X * d.X + d.Y * d.Y < IO.MouseDoubleClickMaxDist * IO.MouseDoubleClickMaxDist)
                    {
                        MouseDoubleClicked[b] = true;
                        _mouseClickedTime[b] = -10;
                    }
                    else
                    {
                        _mouseClickedTime[b] = Time;
                    }
                    _mouseClickedPos[b] = IO.MousePos;
                }
                _mouseDownPrev[b] = down;
            }

            // Keys.
            _keyDownDurationPrev.Clear();
            foreach (var kv in _keyDownDuration) _keyDownDurationPrev[kv.Key] = kv.Value;
            var keys = new List<GuiKey>(_keyDownDuration.Keys);
            foreach (var k in keys)
                if (!IO.KeysDown.Contains(k)) _keyDownDuration.Remove(k);
            foreach (var k in IO.KeysDown)
                _keyDownDuration[k] = _keyDownDuration.TryGetValue(k, out var t) ? t + IO.DeltaTime : 0f;

            // Hovered item timer.
            if (HoveredId != 0 && HoveredId == _hoveredIdPrevFrame) _hoveredIdTimer += IO.DeltaTime;
            else _hoveredIdTimer = 0f;
            _hoveredIdPrevFrame = HoveredId;
            HoveredId = 0;

            // Active item.
            _activeIdPrevFrame = ActiveId;
            _activeIdIsAlive = false;
            _activeIdJustActivated = false;

            // Which window is under the mouse (from last frame's windows and rectangles).
            _rootsPrevFrame = new List<Window>(_rootsThisFrame);
            _rootsThisFrame.Clear();
            _blockInputThisFrame = false;
            UpdateHoveredWindow();
            if ((MouseClicked[0] || MouseClicked[1]) && _openPopups.Count > 0)
            {
                // Clicking outside the open popups closes them; the click goes no further.
                var keep = -1;
                for (var i = _openPopups.Count - 1; i >= 0; i--)
                {
                    var w = _openPopups[i].Window;
                    if (w != null && _hoveredRoot == w)
                    {
                        keep = i;
                        break;
                    }
                }
                if (keep < _openPopups.Count - 1)
                {
                    _openPopups.RemoveRange(keep + 1, _openPopups.Count - keep - 1);
                    if (keep < 0)
                    {
                        _blockInputThisFrame = true;
                        UpdateHoveredWindow();
                    }
                }
            }

            _freeLists.AddRange(_usedLists);
            _usedLists.Clear();
            _idStack.Clear();
            _idStack.Add(0x9E3779B9u);
            _pendingTooltip = null;
            if (_disabledDepth > 0) Style.Alpha = _disabledAlphaBackup;
            _disabledDepth = 0;
            _disabledStack.Clear();
            LastItemId = 0;
            IO.WantCaptureMouse = _hoveredRoot != null;
        }

        private static bool IsMousePosValid(Vec2 p) => p.X > -9000f && p.Y > -9000f;

        private void UpdateHoveredWindow()
        {
            _hoveredWindow = null;
            _hoveredRoot = null;
            if (_blockInputThisFrame) return;
            var mouse = IO.MousePos;
            for (var i = _rootsPrevFrame.Count - 1; i >= 0; i--)
            {
                var w = _rootsPrevFrame[i];
                if ((w.Flags & WindowFlags.NoInputs) != 0 || w.Hidden) continue;
                if (_openPopups.Count > 0 && !IsOpenPopupWindow(w)) continue;
                if (!w.Rect.Contains(mouse)) continue;
                _hoveredRoot = w;
                _hoveredWindow = DeepestChildAt(w, mouse);
                return;
            }
        }

        private bool IsOpenPopupWindow(Window w)
        {
            foreach (var p in _openPopups)
                if (p.Window == w) return true;
            return false;
        }

        private static Window DeepestChildAt(Window w, Vec2 mouse)
        {
            for (var i = w.ChildrenThisFrame.Count - 1; i >= 0; i--)
            {
                var c = w.ChildrenThisFrame[i];
                if (c.ClipRect.Contains(mouse) || (c.Rect.Intersect(w.ClipRect).Contains(mouse)))
                    return DeepestChildAt(c, mouse);
            }
            return w;
        }

        /// <summary>Finishes the frame and fills <see cref="DrawData"/>.</summary>
        public DrawData Render()
        {
            if (_pendingTooltip != null) DrawTooltipWindow(_pendingTooltip);

            if (ActiveId != 0 && !_activeIdIsAlive) ClearActiveId();
            // Popups that weren't submitted this frame are closed.
            for (var i = _openPopups.Count - 1; i >= 0; i--)
            {
                var p = _openPopups[i];
                if (p.OpenFrame < FrameCount && (p.Window == null || p.Window.LastFrameActive != FrameCount))
                    _openPopups.RemoveAt(i);
            }

            DrawData.Clear();
            DrawData.Atlas = Atlas;
            for (var i = 0; i < _rootsThisFrame.Count; i++)
            {
                var w = _rootsThisFrame[i];
                if (w.Hidden) continue;
                DrawData.Append(w.BgDl);
                DrawData.Append(w.Dl);
            }
            if (_foregroundList != null && _foregroundFrame == FrameCount) DrawData.Append(_foregroundList);
            IO.WantTextInput = _keyboardOwner != 0 && _keyboardOwner == ActiveId;
            IO.EndOfFrameReset();
            return DrawData;
        }

        private DrawList RentList()
        {
            DrawList dl;
            if (_freeLists.Count > 0)
            {
                dl = _freeLists[_freeLists.Count - 1];
                _freeLists.RemoveAt(_freeLists.Count - 1);
            }
            else dl = new DrawList();
            dl.Reset(Atlas, new RectF(0, 0, IO.DisplaySize.X, IO.DisplaySize.Y));
            _usedLists.Add(dl);
            return dl;
        }

        // ================================================================================================ input queries

        public bool IsMouseDown(int b) => IO.MouseDown[b];

        public bool IsMouseClicked(int b, bool repeat = false)
        {
            if (MouseClicked[b]) return true;
            if (!repeat || !IO.MouseDown[b]) return false;
            return RepeatAmount(_mouseDownDurationPrev[b], _mouseDownDuration[b]) > 0;
        }

        public bool IsMouseHoveringRect(RectF r) => r.Contains(IO.MousePos);

        public bool IsKeyDown(GuiKey k) => IO.KeysDown.Contains(k);

        public bool IsKeyPressed(GuiKey k, bool repeat = true)
        {
            if (!_keyDownDuration.TryGetValue(k, out var t)) return false;
            if (t == 0f) return true;
            if (!repeat) return false;
            var prev = _keyDownDurationPrev.TryGetValue(k, out var p) ? p : -1f;
            return RepeatAmount(prev, t) > 0;
        }

        private int RepeatAmount(float tPrev, float t)
        {
            var delay = IO.KeyRepeatDelay;
            var rate = IO.KeyRepeatRate;
            if (t == 0f) return 1;
            if (tPrev < 0f || t <= delay) return 0;
            var countPrev = tPrev < delay ? -1 : (int)((tPrev - delay) / rate);
            var count = (int)((t - delay) / rate);
            return count - countPrev;
        }

        // ================================================================================================ IDs

        public uint GetId(string label)
        {
            return Hash(label, _idStack[_idStack.Count - 1]);
        }

        public uint GetId(int n)
        {
            return HashInt(n, _idStack[_idStack.Count - 1]);
        }

        public void PushId(string s) => _idStack.Add(GetId(s));
        public void PushId(int n) => _idStack.Add(GetId(n));
        public void PopId() => _idStack.RemoveAt(_idStack.Count - 1);

        /// <summary>FNV-1a of the label; "###x" hashes only "x" (so the visible text can change).</summary>
        private static uint Hash(string s, uint seed)
        {
            var start = 0;
            var tri = s.IndexOf("###", StringComparison.Ordinal);
            if (tri >= 0) start = tri;
            var h = 2166136261u ^ seed;
            for (var i = start; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return h == 0 ? 1u : h;
        }

        private static uint HashInt(int n, uint seed)
        {
            var h = 2166136261u ^ seed;
            for (var i = 0; i < 4; i++)
            {
                h ^= (uint)((n >> (i * 8)) & 0xFF);
                h *= 16777619u;
            }
            return h == 0 ? 1u : h;
        }

        /// <summary>The visible part of a label (before "##").</summary>
        public static string LabelText(string label)
        {
            var i = label.IndexOf("##", StringComparison.Ordinal);
            return i < 0 ? label : label.Substring(0, i);
        }

        public bool GetBool(uint id, bool def) => _boolStorage.TryGetValue(id, out var v) ? v : def;
        public void SetBool(uint id, bool v) => _boolStorage[id] = v;
        public float GetFloat(uint id, float def) => _floatStorage.TryGetValue(id, out var v) ? v : def;
        public void SetFloat(uint id, float v) => _floatStorage[id] = v;

        // ================================================================================================ active / hovered

        public void SetActiveId(uint id)
        {
            ActiveId = id;
            _activeIdJustActivated = true;
            _activeIdIsAlive = true;
            _activeIdWindow = _current;
        }

        public void ClearActiveId()
        {
            ActiveId = 0;
            _activeIdWindow = null;
            _keyboardOwner = 0;
        }

        public void KeepAliveId(uint id)
        {
            if (ActiveId == id) _activeIdIsAlive = true;
        }

        public bool IsActiveIdJustActivated => _activeIdJustActivated;

        /// <summary>Mark the current item as edited (its value changed this frame).</summary>
        public void MarkItemEdited(uint id)
        {
            _lastItemEdited = true;
            foreach (var g in _current.GroupStack) g.Edited = true;
        }

        public bool IsItemHovered() => _lastItemHovered;
        /// <summary>Hovered even while disabled or another item is active (for tooltips), after a short still delay.</summary>
        public bool IsItemHoveredForTooltip()
        {
            if (!_lastItemHoveredRaw) return false;
            if (ActiveId != 0 && ActiveId != LastItemId) return false;
            if (_mouseStationaryTimer < Style.HoverStationaryDelay) return false;
            return true;
        }

        public bool IsItemActive() => LastItemId != 0 && ActiveId == LastItemId;
        public bool IsItemEdited() => _lastItemEdited;
        public bool IsItemClicked(int button = 0) => _lastItemHovered && MouseClicked[button];

        public bool IsItemDeactivated() => LastItemId != 0 && _activeIdPrevFrame == LastItemId && ActiveId != LastItemId;

        public bool IsAnyItemActive => ActiveId != 0;

        public bool IsWindowHovered() => _hoveredWindow != null && _current != null && _hoveredWindow.Root == _current.Root;

        public bool IsAnyWindowHovered => _hoveredRoot != null;

        /// <summary>Can the mouse interact with <paramref name="bb"/> for item <paramref name="id"/> this frame.</summary>
        internal bool ItemHoverable(RectF bb, uint id)
        {
            if (_blockInputThisFrame) return false;
            if (_hoveredWindow != _current) return false;
            if (!bb.Intersect(_current.ClipRect).Contains(IO.MousePos)) return false;
            if (ActiveId != 0 && ActiveId != id) return false;
            if (_disabledDepth > 0) return false;
            if (id != 0) HoveredId = id;
            return true;
        }

        private bool ItemHoveredRaw(RectF bb)
        {
            if (_blockInputThisFrame) return false;
            if (_hoveredWindow != _current) return false;
            return bb.Intersect(_current.ClipRect).Contains(IO.MousePos);
        }

        /// <summary>Registers an item. Returns false when it is clipped (callers may skip drawing).</summary>
        internal bool ItemAdd(RectF bb, uint id)
        {
            LastItemId = id;
            LastItemRect = bb;
            _lastItemEdited = false;
            _lastItemHoveredRaw = ItemHoveredRaw(bb);
            _lastItemHovered = _lastItemHoveredRaw && (ActiveId == 0 || ActiveId == id) && _disabledDepth == 0;
            if (id != 0)
            {
                KeepAliveId(id);
                foreach (var g in _current.GroupStack)
                {
                    if (_lastItemHovered) g.Hovered = true;
                    if (ActiveId == id) g.Active = true;
                    if (_activeIdPrevFrame == id && ActiveId != id) g.Deactivated = true;
                }
            }
            else if (_lastItemHovered)
            {
                foreach (var g in _current.GroupStack) g.Hovered = true;
            }
            // An active item is never treated as clipped, so it keeps receiving input (ImGui: IsClippedEx).
            return bb.Overlaps(_current.ClipRect) || (id != 0 && (id == ActiveId || id == _activeIdPrevFrame));
        }

        /// <summary>After an item: refresh its hovered/active state (widgets call this once they've handled input).</summary>
        internal void ItemUpdateStatus(uint id)
        {
            _lastItemHovered = _lastItemHoveredRaw && (ActiveId == 0 || ActiveId == id) && _disabledDepth == 0;
            foreach (var g in _current.GroupStack)
            {
                if (ActiveId == id && id != 0)
                {
                    g.Active = true;
                    if (_activeIdJustActivated) g.ActivatedThisFrame = true;
                }
                if (_lastItemHovered) g.Hovered = true;
            }
        }

        public enum ButtonFlags
        {
            None = 0,
            PressedOnClick = 1,
            Repeat = 2,
            MouseRight = 4,
            AllowOverlap = 8,
        }

        /// <summary>Dear ImGui's ButtonBehavior: press on release over the item (or on click), with repeat.</summary>
        internal bool ButtonBehavior(RectF bb, uint id, out bool hovered, out bool held, ButtonFlags flags = ButtonFlags.None)
        {
            var button = (flags & ButtonFlags.MouseRight) != 0 ? 1 : 0;
            hovered = ItemHoverable(bb, id);
            var pressed = false;
            if (hovered && MouseClicked[button])
            {
                SetActiveId(id);
                ActiveIdClickOffset = IO.MousePos - bb.Min;
                if ((flags & ButtonFlags.PressedOnClick) != 0 || (flags & ButtonFlags.Repeat) != 0) pressed = true;
            }
            if ((flags & ButtonFlags.Repeat) != 0 && ActiveId == id && !MouseClicked[button] && hovered && IsMouseClicked(button, true))
                pressed = true;

            held = false;
            if (ActiveId == id)
            {
                if (IO.MouseDown[button])
                {
                    held = true;
                }
                else
                {
                    if (hovered && (flags & (ButtonFlags.PressedOnClick | ButtonFlags.Repeat)) == 0) pressed = true;
                    ClearActiveId();
                }
            }
            ItemUpdateStatus(id);
            return pressed;
        }

        // ================================================================================================ windows

        private Window GetOrCreateWindow(string name, uint id, WindowFlags flags)
        {
            if (!_windows.TryGetValue(id, out var w))
            {
                w = new Window { Id = id, Name = name, FirstFrame = FrameCount };
                _windows[id] = w;
            }
            w.Flags = flags;
            return w;
        }

        /// <summary>
        /// A top-level window (ReShade's docked panel, the splash). With <see cref="WindowFlags.AutoResize"/> the
        /// height (and at least the given width) comes from last frame's content; it is hidden on its first frame.
        /// </summary>
        public void BeginWindow(string name, RectF rect, WindowFlags flags = WindowFlags.None, Vec2? padding = null)
        {
            var id = Hash(name, 0x51ED270Bu);
            var w = GetOrCreateWindow(name, id, flags);
            w.Parent = null;
            w.Root = w;
            w.Padding = padding ?? Style.WindowPadding;
            w.MaxHeight = float.MaxValue;
            w.Hidden = false;
            if ((flags & WindowFlags.AutoResize) != 0)
            {
                w.Hidden = w.LastFrameActive < FrameCount - 1;
                var size = w.ContentSize + w.Padding * 2f;
                rect = new RectF(rect.X0, rect.Y0, rect.X0 + Math.Max(rect.Width, size.X), rect.Y0 + size.Y);
            }
            BeginRootCommon(w, rect);
        }

        private void BeginRootCommon(Window w, RectF rect)
        {
            w.Rect = rect;
            w.Dl = RentList();
            w.BgDl = RentList();
            w.LastFrameActive = FrameCount;
            w.ChildrenThisFrame.Clear();
            w.Order = _rootsThisFrame.Count;
            _rootsThisFrame.Add(w);
            SetupWindowLayout(w);
            DrawWindowBackground(w);
            w.Dl.PushClipRect(w.ClipRect, false);
            _windowStack.Add(w);
            _current = w;
            _idStack.Add(w.Id);
        }

        private void SetupWindowLayout(Window w)
        {
            var border = (w.Flags & WindowFlags.Child) != 0 ? (w.Flags & WindowFlags.NoBackground) != 0 ? 0f : Style.ChildBorderSize : (w.Flags & (WindowFlags.Popup | WindowFlags.Tooltip)) != 0 ? Style.PopupBorderSize : 0f;

            // Scrollbar if last frame's content didn't fit.
            // The border sits inside the padding (as in ImGui), so it doesn't count against the content.
            w.ScrollMaxY = Math.Max(0f, w.ContentHeight + w.Padding.Y * 2f - w.Rect.Height);
            w.HasScrollbar = (w.Flags & WindowFlags.NoScrollbar) == 0 && w.ScrollMaxY > 0f;
            if (w.ScrollTargetY.HasValue)
            {
                w.ScrollY = w.ScrollTargetY.Value;
                w.ScrollTargetY = null;
            }
            if (w.ScrollY > w.ScrollMaxY) w.ScrollY = w.ScrollMaxY;
            if (w.ScrollY < 0f) w.ScrollY = 0f;
            w.ScrollY = (float)Math.Round(w.ScrollY);

            var sb = w.HasScrollbar ? Style.ScrollbarSize : 0f;
            w.InnerRect = new RectF(w.Rect.X0 + border, w.Rect.Y0 + border, w.Rect.X1 - border - sb, w.Rect.Y1 - border);
            // Content may run into half the padding before it is clipped (ImGui's InnerClipRect).
            var clipPadX = Math.Max(0f, (float)Math.Floor(w.Padding.X * 0.5f) - border);
            w.ClipRect = new RectF(
                (float)Math.Round(w.InnerRect.X0 + clipPadX),
                (float)Math.Round(w.InnerRect.Y0),
                (float)Math.Round(w.InnerRect.X1 - (w.HasScrollbar ? 0f : clipPadX)),
                (float)Math.Round(w.InnerRect.Y1));
            if (w.Parent != null) w.ClipRect = w.ClipRect.Intersect(w.Parent.ClipRect);
            w.WorkRect = new RectF(w.InnerRect.X0 + w.Padding.X - border, w.InnerRect.Y0 + w.Padding.Y - border, w.InnerRect.X1 - w.Padding.X + border, w.InnerRect.Y1 - w.Padding.Y + border);
            if (w.HasScrollbar) w.WorkRect.X1 = w.InnerRect.X1 - w.Padding.X + (border > 0 ? border : 0);

            w.CursorStartPos = new Vec2((float)Math.Round(w.Rect.X0 + w.Padding.X), (float)Math.Round(w.Rect.Y0 + w.Padding.Y - w.ScrollY));
            w.CursorPos = w.CursorStartPos;
            w.CursorPosPrevLine = w.CursorPos;
            w.CursorMaxPos = w.CursorStartPos;
            w.CurrLineHeight = w.PrevLineHeight = 0f;
            w.CurrLineTextBaseOffset = w.PrevLineTextBaseOffset = 0f;
            w.IsSameLine = false;
            w.Indent = 0f;
            w.ItemWidthStack.Clear();
            w.TextWrapPosStack.Clear();
            w.GroupStack.Clear();
            w.ItemWidthDefault = (w.Flags & (WindowFlags.AutoResize | WindowFlags.Tooltip | WindowFlags.Popup)) != 0 ? (float)Math.Floor(FontSize * 16f) : (float)Math.Max(1f, Math.Floor(w.Rect.Width * 0.65f));
        }

        private void DrawWindowBackground(Window w)
        {
            if ((w.Flags & WindowFlags.NoBackground) != 0) return;
            var dl = (w.Flags & WindowFlags.Child) != 0 ? w.Dl : w.BgDl;
            uint bg;
            float rounding;
            if ((w.Flags & WindowFlags.Child) != 0)
            {
                bg = GetColor((w.Flags & WindowFlags.FrameStyle) != 0 ? StyleCol.FrameBg : StyleCol.ChildBg);
                rounding = (w.Flags & WindowFlags.FrameStyle) != 0 ? Style.FrameRounding : Style.ChildRounding;
            }
            else if ((w.Flags & (WindowFlags.Popup | WindowFlags.Tooltip)) != 0)
            {
                bg = GetColor(StyleCol.PopupBg);
                rounding = Style.PopupRounding;
            }
            else
            {
                bg = GetColor(StyleCol.WindowBg);
                rounding = Style.WindowRounding;
            }
            dl.AddRectFilled(w.Rect, bg, rounding);
            var hasBorder = ((w.Flags & WindowFlags.Child) != 0 && (w.Flags & WindowFlags.FrameStyle) == 0 && Style.ChildBorderSize > 0f)
                            || ((w.Flags & (WindowFlags.Popup | WindowFlags.Tooltip)) != 0 && Style.PopupBorderSize > 0f);
            if (hasBorder) dl.AddRect(w.Rect, GetColor(StyleCol.Border), rounding);
        }

        public void EndWindow()
        {
            var w = _current;
            FinishWindowContent(w);
            w.Dl.PopClipRect();
            if (w.HasScrollbar) Scrollbar(w);
            _windowStack.RemoveAt(_windowStack.Count - 1);
            _idStack.RemoveAt(_idStack.Count - 1);
            _current = _windowStack.Count > 0 ? _windowStack[_windowStack.Count - 1] : null;
        }

        private void FinishWindowContent(Window w)
        {
            var contentH = w.CursorMaxPos.Y - w.CursorStartPos.Y;
            var contentW = w.CursorMaxPos.X - w.CursorStartPos.X;
            w.ContentHeight = Math.Max(0f, contentH);
            w.ContentSize = new Vec2(Math.Max(0f, contentW), Math.Max(0f, contentH));

            // Mouse wheel scrolls the hovered window, or the nearest parent that can scroll.
            if (IO.MouseWheel != 0f && !IO.KeyCtrl && _hoveredWindow == w)
            {
                var target = w;
                while (target != null && (target.ScrollMaxY <= 0f || (target.Flags & WindowFlags.NoScrollbar) != 0)) target = target.Parent;
                if (target != null)
                {
                    var step = (float)Math.Floor(Math.Min(5f * FontSize, target.InnerRect.Height * 0.67f));
                    target.ScrollTargetY = Math.Max(0f, Math.Min(target.ScrollMaxY, target.ScrollY - IO.MouseWheel * step));
                    IO.MouseWheel = 0f;
                }
            }
        }

        private void Scrollbar(Window w)
        {
            var id = Hash("#SCROLLY", w.Id);
            var bb = new RectF(w.InnerRect.X1, w.InnerRect.Y0, w.InnerRect.X1 + Style.ScrollbarSize, w.InnerRect.Y1);
            var dl = w.Dl;
            dl.PushClipRect(bb.Expand(1f), false);
            dl.AddRectFilled(bb, GetColor(StyleCol.ScrollbarBg), Style.WindowRounding);
            var pad = Style.ScrollbarPadding;
            var track = new RectF(bb.X0 + pad, bb.Y0 + pad, bb.X1 - pad, bb.Y1 - pad);
            var visible = w.InnerRect.Height;
            var total = Math.Max(visible, w.ContentHeight + w.Padding.Y * 2f);
            var grabH = Math.Max(Math.Min(Style.GrabMinSize, track.Height), track.Height * visible / total);
            var scrollMax = Math.Max(1f, w.ScrollMaxY);

            var saved = _current;
            _current = w;
            var hovered = !_blockInputThisFrame && _hoveredWindow == w && bb.Contains(IO.MousePos) && (ActiveId == 0 || ActiveId == id);
            if (hovered && MouseClicked[0])
            {
                SetActiveId(id);
                var grabY0 = track.Y0 + (track.Height - grabH) * (w.ScrollY / scrollMax);
                // Click on the grab keeps the offset; click on the track jumps so the grab centres on the mouse.
                ActiveIdClickOffset = IO.MousePos.Y >= grabY0 && IO.MousePos.Y < grabY0 + grabH ? new Vec2(0, IO.MousePos.Y - grabY0) : new Vec2(0, grabH * 0.5f);
            }
            var held = false;
            if (ActiveId == id)
            {
                KeepAliveId(id);
                if (IO.MouseDown[0])
                {
                    held = true;
                    var t = (IO.MousePos.Y - ActiveIdClickOffset.Y - track.Y0) / Math.Max(1f, track.Height - grabH);
                    if (t < 0f) t = 0f;
                    if (t > 1f) t = 1f;
                    w.ScrollTargetY = (float)Math.Round(t * w.ScrollMaxY);
                }
                else
                {
                    ClearActiveId();
                }
            }
            _current = saved;
            var scrollY = w.ScrollTargetY ?? w.ScrollY;
            var gy = track.Y0 + (track.Height - grabH) * (scrollY / scrollMax);
            var col = GetColor(held ? StyleCol.ScrollbarGrabActive : hovered ? StyleCol.ScrollbarGrabHovered : StyleCol.ScrollbarGrab);
            dl.AddRectFilled(new RectF(track.X0, gy, track.X1, gy + grabH), col, Style.ScrollbarRounding);
            dl.PopClipRect();
        }

        /// <summary>A scrolling region inside the current window (ImGui's BeginChild). Always call EndChild.</summary>
        public bool BeginChild(string strId, Vec2 size, bool border, WindowFlags extra = WindowFlags.None, Vec2? padding = null)
        {
            var parent = _current;
            var id = GetId(strId);
            var avail = GetContentRegionAvail();
            if (size.X <= 0f) size.X = Math.Max(4f, avail.X + size.X);
            if (size.Y <= 0f) size.Y = Math.Max(4f, avail.Y + size.Y);
            var pos = parent.CursorPos;
            var rect = new RectF((float)Math.Round(pos.X), (float)Math.Round(pos.Y), (float)Math.Round(pos.X + size.X), (float)Math.Round(pos.Y + size.Y));
            ItemSize(rect.Size);
            ItemAdd(rect, 0);

            var flags = WindowFlags.Child | extra | (border ? WindowFlags.None : WindowFlags.NoBackground);
            var w = GetOrCreateWindow(strId, id, flags);
            w.Parent = parent;
            w.Root = parent.Root;
            w.Padding = border || (extra & WindowFlags.FrameStyle) != 0 ? Style.WindowPadding : Vec2.Zero;
            if ((extra & WindowFlags.FrameStyle) != 0) w.Padding = Style.FramePadding;
            if (padding.HasValue) w.Padding = padding.Value;
            w.Rect = rect;
            w.Dl = parent.Dl;
            w.BgDl = null;
            w.LastFrameActive = FrameCount;
            w.ChildrenThisFrame.Clear();
            w.Hidden = false;
            parent.ChildrenThisFrame.Add(w);
            SetupWindowLayout(w);
            DrawWindowBackground(w);
            w.Dl.PushClipRect(w.ClipRect, false);
            _windowStack.Add(w);
            _current = w;
            _idStack.Add(id);
            return rect.Overlaps(parent.ClipRect);
        }

        public void EndChild()
        {
            var w = _current;
            FinishWindowContent(w);
            w.Dl.PopClipRect();
            if (w.HasScrollbar) Scrollbar(w);
            _windowStack.RemoveAt(_windowStack.Count - 1);
            _idStack.RemoveAt(_idStack.Count - 1);
            _current = _windowStack[_windowStack.Count - 1];
        }

        /// <summary>Scrolls the current window so the cursor's line is at the top (ratio 0) or centre (0.5).</summary>
        public void SetScrollHereY(float ratio = 0f)
        {
            // Like ImGui: the line of the last item submitted.
            var w = _current;
            var lineY = w.CursorPosPrevLine.Y - Style.ItemSpacing.Y * 0.5f + w.ScrollY - w.CursorStartPos.Y;
            var visibleH = w.InnerRect.Height - w.Padding.Y * 2f;
            w.ScrollTargetY = Math.Max(0f, lineY - visibleH * ratio);
        }

        public float GetScrollY() => _current.ScrollY;
        public void SetScrollY(float y) => _current.ScrollTargetY = y;

        // ================================================================================================ popups

        public void OpenPopup(string strId)
        {
            var id = GetId(strId);
            for (var i = 0; i < _openPopups.Count; i++)
            {
                if (_openPopups[i].Id == id)
                {
                    // Re-opening: keep it and close anything above.
                    _openPopups.RemoveRange(i + 1, _openPopups.Count - i - 1);
                    var p = _openPopups[i];
                    p.OpenMousePos = IO.MousePos;
                    p.OpenFrame = FrameCount;
                    _openPopups[i] = p;
                    return;
                }
            }
            // Opening from a non-popup window closes every popup; from a popup, the ones above it.
            var depth = _beginPopupStack.Count;
            if (_openPopups.Count > depth) _openPopups.RemoveRange(depth, _openPopups.Count - depth);
            _openPopups.Add(new PopupRef { Id = id, OpenMousePos = IO.MousePos, OpenFrame = FrameCount });
        }

        public bool IsPopupOpen(string strId)
        {
            var id = GetId(strId);
            foreach (var p in _openPopups)
                if (p.Id == id) return true;
            return false;
        }

        public bool IsAnyPopupOpen => _openPopups.Count > 0;

        public void CloseCurrentPopup()
        {
            if (_beginPopupStack.Count == 0) return;
            var id = _beginPopupStack[_beginPopupStack.Count - 1];
            for (var i = 0; i < _openPopups.Count; i++)
            {
                if (_openPopups[i].Id == id)
                {
                    _openPopups.RemoveRange(i, _openPopups.Count - i);
                    return;
                }
            }
        }

        public void CloseAllPopups() => _openPopups.Clear();

        /// <summary>
        /// Begins an open popup as a window sized to last frame's content (hidden on its first frame).
        /// <paramref name="pos"/> places it (null = where the mouse was when it opened); <paramref name="minWidth"/>
        /// and <paramref name="maxHeight"/> constrain it, with a scrollbar past <paramref name="maxHeight"/>.
        /// </summary>
        public bool BeginPopup(string strId, Vec2? pos = null, float minWidth = 0f, float maxHeight = float.MaxValue)
        {
            var id = GetId(strId);
            var index = -1;
            for (var i = 0; i < _openPopups.Count; i++)
                if (_openPopups[i].Id == id) { index = i; break; }
            if (index < 0) return false;
            var p = _openPopups[index];

            var w = GetOrCreateWindow(strId, id, WindowFlags.Popup);
            w.Parent = null;
            w.Root = w;
            w.Padding = Style.WindowPadding;
            w.Hidden = w.LastFrameActive < FrameCount - 1;
            var contentH = w.ContentSize.Y + w.Padding.Y * 2f;
            var height = Math.Min(contentH, maxHeight);
            var width = Math.Max(minWidth, w.ContentSize.X + w.Padding.X * 2f + (contentH > maxHeight ? Style.ScrollbarSize : 0f));
            var at = pos ?? p.OpenMousePos;
            var screen = IO.DisplaySize;
            if (at.X + width > screen.X - 3f) at.X = Math.Max(3f, screen.X - 3f - width);
            if (at.Y + height > screen.Y - 3f)
            {
                // Below the widget doesn't fit: try above it, else push it up.
                var above = pos.HasValue ? pos.Value.Y - FrameHeight() - height : -1f;
                at.Y = above >= 3f ? above : Math.Max(3f, screen.Y - 3f - height);
            }
            var rect = new RectF((float)Math.Round(at.X), (float)Math.Round(at.Y), (float)Math.Round(at.X + width), (float)Math.Round(at.Y + height));
            p.Window = w;
            _openPopups[index] = p;
            _beginPopupStack.Add(id);
            BeginRootCommon(w, rect);
            return true;
        }

        public void EndPopup()
        {
            EndWindow();
            _beginPopupStack.RemoveAt(_beginPopupStack.Count - 1);
        }

        /// <summary>Right-click on the last item opens <paramref name="strId"/> at the mouse. Returns true while open.</summary>
        public bool BeginPopupContextItem(string strId)
        {
            if (_lastItemHoveredRaw && MouseReleased[1] && _disabledDepth == 0) OpenPopup(strId);
            return BeginPopup(strId);
        }

        // ================================================================================================ tooltips

        /// <summary>Shows a tooltip for the last item when it is hovered and the mouse rests on it.</summary>
        public void SetItemTooltip(string text)
        {
            if (!string.IsNullOrEmpty(text) && IsItemHoveredForTooltip()) SetTooltip(text);
        }

        public void SetTooltip(string text)
        {
            _pendingTooltip = text;
            _tooltipItem = LastItemId;
        }

        private void DrawTooltipWindow(string text)
        {
            var w = GetOrCreateWindow("##Tooltip", 0x7001u, WindowFlags.Tooltip | WindowFlags.NoInputs);
            w.Parent = null;
            w.Root = w;
            w.Padding = Style.WindowPadding;
            w.Hidden = w.LastFrameActive < FrameCount - 1;
            var size = w.ContentSize + w.Padding * 2f;
            var at = IO.MousePos + new Vec2(16f, 10f);
            if (at.X + size.X > IO.DisplaySize.X) at.X = Math.Max(0f, IO.MousePos.X - size.X - 4f);
            if (at.Y + size.Y > IO.DisplaySize.Y) at.Y = Math.Max(0f, IO.MousePos.Y - size.Y - 4f);
            var saved = _current;
            var savedStack = new List<Window>(_windowStack);
            _windowStack.Clear();
            BeginRootCommon(w, new RectF((float)Math.Round(at.X), (float)Math.Round(at.Y), (float)Math.Round(at.X + size.X), (float)Math.Round(at.Y + size.Y)));
            PushTextWrapPos(FontSize * 35f);
            TextUnformatted(text);
            PopTextWrapPos();
            EndWindow();
            _windowStack.AddRange(savedStack);
            _current = saved;
        }

        // ================================================================================================ disabled

        public void BeginDisabled(bool disabled = true)
        {
            _disabledStack.Add(disabled);
            if (!disabled) return;
            if (_disabledDepth == 0)
            {
                _disabledAlphaBackup = Style.Alpha;
                Style.Alpha *= Style.DisabledAlpha;
            }
            _disabledDepth++;
        }

        private readonly List<bool> _disabledStack = new List<bool>();

        public void EndDisabled()
        {
            var was = _disabledStack[_disabledStack.Count - 1];
            _disabledStack.RemoveAt(_disabledStack.Count - 1);
            if (!was) return;
            _disabledDepth--;
            if (_disabledDepth == 0) Style.Alpha = _disabledAlphaBackup;
        }

        public bool IsDisabled => _disabledDepth > 0;

        // ================================================================================================ colours

        public uint GetColor(StyleCol c) => Col.MulAlpha(Style.Colors[(int)c], Style.Alpha);
        public uint GetColor(uint c) => Col.MulAlpha(c, Style.Alpha);

        internal DrawList WindowDrawList => _current.Dl;
        public DrawList GetWindowDrawList() => _current.Dl;

        /// <summary>A draw list on top of everything this frame (font-scaling message).</summary>
        public DrawList GetForegroundDrawList()
        {
            if (_foregroundList == null || _foregroundFrame != FrameCount)
            {
                _foregroundList = RentList();
                _foregroundFrame = FrameCount;
            }
            return _foregroundList;
        }

        private DrawList _foregroundList;
        private int _foregroundFrame = -1;
    }
}
