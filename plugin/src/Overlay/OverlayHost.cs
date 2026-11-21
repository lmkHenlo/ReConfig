using System;
using System.Collections.Generic;
using ReConfig.Config;
using ReConfig.UI;
using G = ReConfig.UI.Gui;

namespace ReConfig.Overlay
{
    /// <summary>
    /// The overlay's screens, laid out like ReShade's: a full-height panel docked on the left with the tabs Home,
    /// Mods, Settings, Log and About in its title bar; the start-up splash; and a small message corner. Nothing
    /// here depends on Unity: the plugin feeds input in and draws what comes out.
    /// </summary>
    public sealed partial class OverlayHost
    {
        public const string ProductName = "ReConfig";

        private readonly G _gui;
        private readonly ConfigCatalog _catalog;
        private readonly IOverlaySettings _settings;
        private readonly IOverlayPlatform _platform;
        private readonly LogBuffer _log;

        private static readonly string[] TabNames = { "Home", "Mods", "Settings", "Log", "About" };
        private int _tab;

        private double _splashUntil = -1;
        private string _osd;
        private bool _osdError;
        private double _osdUntil;
        private bool _fontScaling;
        private double _now;
        private float _pendingFontScale = -1f;

        public bool IsOpen { get; private set; }

        // Title-bar dragging (moving and docking the panel).
        private uint _titleDragId;
        private bool _titleDragMoved;
        private Vec2 _titleDragStart;
        private Vec2 _titleDragOffset;
        private bool _dockPreview;
        public string KeyName => string.IsNullOrEmpty(_settings.OverlayKey) ? "(no key set)" : _settings.OverlayKey;

        public OverlayHost(G gui, ConfigCatalog catalog, IOverlaySettings settings, IOverlayPlatform platform, LogBuffer log)
        {
            _gui = gui;
            _catalog = catalog;
            _settings = settings;
            _platform = platform;
            _log = log;
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            _splashUntil = -1;
            foreach (var s in _catalog.Sources) s.CheckForExternalChanges();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _gui.CloseAllPopups();
            _gui.ClearActiveId();
            _catalog.CommitAll();
        }

        public void ShowSplash(double now, double seconds) => _splashUntil = now + seconds;

        public void ShowMessage(string text, bool error = false, double seconds = 4)
        {
            _osd = text;
            _osdError = error;
            _osdUntil = _now + seconds;
        }

        /// <summary>The font size the settings ask for on this screen (ReShade's automatic 1x/1.5x/2x).</summary>
        public float TargetFontSize(float screenHeight)
        {
            var scale = _pendingFontScale > 0f ? _pendingFontScale : _settings.FontScale;
            if (scale <= 0f) scale = screenHeight >= 2160 ? 2f : screenHeight >= 1440 ? 1.5f : 1f;
            scale = Math.Max(0.5f, Math.Min(4f, scale));
            return (float)Math.Round(13f * scale);
        }

        private float CurrentScale(float screenHeight)
        {
            var s = _settings.FontScale;
            if (s <= 0f) s = screenHeight >= 2160 ? 2f : screenHeight >= 1440 ? 1.5f : 1f;
            return s;
        }

        private void ApplyStyle()
        {
            var st = _gui.Style;
            if (!Col.TryParseHex(_settings.AccentColor, out var accent)) accent = Style.DefaultAccent;
            if (accent != st.Accent) st.SetColors(Col.WithAlpha(accent, 255));
            st.Alpha = Math.Max(0.1f, Math.Min(1f, _settings.Alpha));
            st.SetRounding(Math.Max(0f, Math.Min(12f, _settings.FrameRounding)));
        }

        /// <summary>Whether anything is on screen at <paramref name="now"/> (seconds, any steady clock).</summary>
        public bool NeedsFrame(double now) => IsOpen || (_splashUntil > now) || (_osd != null && now < _osdUntil) || _fontScaling;

        /// <summary>Builds this frame's overlay. Call between Gui.NewFrame and Gui.Render.</summary>
        public void Frame(double now)
        {
            _now = now;
            ApplyStyle();
            var screen = _gui.IO.DisplaySize;
            var top = 0f;
            if (_splashUntil > now && !IsOpen) top = DrawSplash(screen);
            if (IsOpen)
            {
                if (_gui.IsAnyPopupOpen && _gui.ActiveId == 0 && _gui.IsKeyPressed(GuiKey.Escape, false)) _gui.CloseAllPopups();
                HandleFontScaling(screen);
                DrawPanel(screen, top);
                // Anything not being dragged or typed is written now (sliders write once, when released).
                if (_gui.ActiveId == 0) _catalog.CommitAll();
                CollectMessages();
            }
            DrawOsd(screen);
        }

        private void HandleFontScaling(Vec2 screen)
        {
            var io = _gui.IO;
            if (io.KeyCtrl && io.MouseWheel != 0f && _gui.IsAnyWindowHovered)
            {
                var s = CurrentScale(screen.Y);
                s = Math.Max(0.5f, Math.Min(4f, s + io.MouseWheel * 0.25f));
                _settings.FontScale = s;
                io.MouseWheel = 0f;
                _fontScaling = true;
            }
            if (_fontScaling)
            {
                if (!io.KeyCtrl) _fontScaling = false;
                var text = "Scaling font size (" + (int)Math.Round(13f * CurrentScale(screen.Y)) + ") with 'Ctrl' + mouse wheel";
                var size = _gui.CalcTextSize(text);
                var pad = _gui.Style.WindowPadding * 2f;
                var rect = new RectF(screen.X * 0.5f - size.X * 0.5f - pad.X, screen.Y * 0.5f - size.Y * 0.5f - pad.Y, screen.X * 0.5f + size.X * 0.5f + pad.X, screen.Y * 0.5f + size.Y * 0.5f + pad.Y);
                var dl = _gui.GetForegroundDrawList();
                dl.AddRectFilled(rect, _gui.GetColor(StyleCol.WindowBg), _gui.Style.WindowRounding);
                dl.AddText(_gui.Font, new Vec2(rect.X0 + pad.X, rect.Y0 + pad.Y), _gui.GetColor(StyleCol.Text), text);
            }
        }

        private void CollectMessages()
        {
            foreach (var s in _catalog.Sources)
            {
                if (s.LastMessage == null) continue;
                ShowMessage(s.LastMessage, s.LastMessageIsError, s.LastMessageIsError ? 8 : 4);
                s.LastMessage = null;
            }
        }

        // ================================================================================================ panel

        private void DrawPanel(Vec2 screen, float top)
        {
            var g = _gui;
            var st = g.Style;
            var width = (float)Math.Round(Math.Max(Math.Min(screen.X - 40f, 26f * g.FontSize), Math.Min(screen.X * Math.Max(0.15f, Math.Min(0.9f, _settings.PanelWidth)), screen.X - 40f)));
            var rect = PanelRect(screen, top, width);
            g.BeginWindow(ProductName + "##panel", rect, WindowFlags.NoScrollbar, Vec2.Zero);

            DrawTitleBar(rect, screen, top);

            var contentTop = rect.Y0 + g.FrameHeight();
            g.SetCursorScreenPos(new Vec2(rect.X0, contentTop));
            g.BeginChild("##tab" + _tab, new Vec2(rect.Width, rect.Height - g.FrameHeight()), false, WindowFlags.None, st.WindowPadding);
            switch (_tab)
            {
                case 0: DrawHome(); break;
                case 1: DrawMods(); break;
                case 2: DrawSettingsTab(); break;
                case 3: DrawLog(); break;
                default: DrawAbout(); break;
            }
            g.EndChild();
            // A floating panel gets ImGui's window border, so it stands out from the game behind it.
            if (!_settings.PanelDocked) g.GetWindowDrawList().AddRect(rect, g.GetColor(StyleCol.Border));
            g.EndWindow();

            DrawPanelResizers(rect, screen, top);
            if (_dockPreview)
            {
                // Where the panel goes if released now (ImGui's docking preview).
                var preview = new RectF(0f, top, width, screen.Y);
                var dl = g.GetForegroundDrawList();
                dl.AddRectFilled(preview, Col.WithAlpha(g.GetColor(StyleCol.TabSelected), 70));
                dl.AddRect(preview, g.GetColor(StyleCol.TabSelected), 0f, 2f);
            }
        }

        /// <summary>The panel's rectangle: docked on the left at full height, or floating where it was left.</summary>
        private RectF PanelRect(Vec2 screen, float top, float width)
        {
            if (_settings.PanelDocked) return new RectF(0f, top, width, screen.Y);
            var minH = Math.Min(screen.Y - top, 10f * _gui.FrameHeight());
            var h = (float)Math.Round(Math.Max(minH, Math.Min(screen.Y - top, _settings.PanelHeight * screen.Y)));
            var x = (float)Math.Round(ClampX(_settings.PanelX * screen.X, width, screen));
            var y = (float)Math.Round(ClampY(_settings.PanelY * screen.Y, h, screen, top));
            return new RectF(x, y, x + width, y + h);
        }

        /// <summary>At least this much of the title bar stays on screen, so the panel can always be dragged back.</summary>
        private const float KeepVisible = 80f;

        private static float ClampX(float x, float width, Vec2 screen) => Math.Max(-(width - KeepVisible), Math.Min(screen.X - KeepVisible, x));

        /// <summary>Vertically the whole panel stays on screen (its height never exceeds the screen's), so its bottom edge and corner stay reachable.</summary>
        private static float ClampY(float y, float height, Vec2 screen, float top) => Math.Max(top, Math.Min(screen.Y - height, y));

        private void SetDocked(bool docked)
        {
            if (_settings.PanelDocked == docked) return;
            _settings.PanelDocked = docked;
            ShowMessage(docked ? "Docked on the left. Drag the title bar to move it again." : "Undocked: drag the title bar to move it, its edges or corner to resize it.", false, 3);
        }

        /// <summary>
        /// The dock node's title bar: window-menu button, then the tabs, then the line under them. The empty part to
        /// the right of the tabs is the drag handle, as in ImGui: dragging it undocks the panel and moves it, dropping
        /// it on the screen's left edge docks it again, and double-clicking it toggles between the two.
        /// </summary>
        private void DrawTitleBar(RectF panel, Vec2 screen, float top)
        {
            var g = _gui;
            var st = g.Style;
            var dl = g.GetWindowDrawList();
            var h = g.FrameHeight();
            var title = new RectF(panel.X0, panel.Y0, panel.X1, panel.Y0 + h);
            dl.AddRectFilled(title, g.GetColor(StyleCol.TitleBgActive));

            // Window menu (ImGui's dock menu button): lists the tabs.
            var x = title.X0 + st.FramePadding.X;
            var menuBb = new RectF(x, title.Y0 + st.FramePadding.Y, x + g.FontSize, title.Y0 + st.FramePadding.Y + g.FontSize);
            var menuId = g.GetId("#COLLAPSE");
            g.SetCursorScreenPos(menuBb.Min);
            g.ItemSize(menuBb.Size);
            g.ItemAdd(menuBb, menuId);
            if (g.ButtonBehavior(menuBb, menuId, out var mh, out var mheld)) g.OpenPopup("##windowmenu");
            if (mh || mheld) dl.AddRectFilled(menuBb, g.GetColor(mheld && mh ? StyleCol.ButtonActive : StyleCol.ButtonHovered));
            var sz = g.FontSize;
            var tc = g.GetColor(StyleCol.Text);
            dl.AddRectFilled(new RectF(menuBb.X0 + sz * 0.20f, menuBb.Y0 + sz * 0.15f, menuBb.X0 + sz * 0.80f, menuBb.Y0 + sz * 0.30f), tc);
            var tip = new Vec2(menuBb.X0 + sz * 0.50f, menuBb.Y0 + sz * 0.85f);
            dl.AddTriangleFilled(new Vec2(tip.X - sz * 0.30f, tip.Y - sz * 0.40f), new Vec2(tip.X + sz * 0.30f, tip.Y - sz * 0.40f), tip, tc);

            // Tabs.
            var barX0 = menuBb.X1 + st.ItemInnerSpacing.X;
            var tx = barX0;
            for (var i = 0; i < TabNames.Length; i++)
            {
                var label = TabNames[i];
                var tw = (float)Math.Round(g.CalcTextSize(label).X + st.FramePadding.X * 2f);
                var bb = new RectF(tx, title.Y0, tx + tw, title.Y1);
                if (bb.X0 >= title.X1 - st.FramePadding.X) break;
                var id = g.GetId("###tab" + i);
                g.SetCursorScreenPos(bb.Min);
                g.ItemSize(bb.Size);
                g.ItemAdd(bb, id);
                if (g.ButtonBehavior(bb, id, out var hovered, out var held, G.ButtonFlags.PressedOnClick))
                {
                    SelectTab(i);
                    g.SetActiveId(id); // SelectTab lets go of the active item; this tab keeps it, for dragging.
                    // As in ImGui, dragging a tab drags its window, so a narrow panel whose tabs fill the bar can still be moved.
                    StartTitleDrag(id, panel);
                }
                var selected = _tab == i;
                var col = g.GetColor(held || hovered ? StyleCol.TabHovered : selected ? StyleCol.TabSelected : StyleCol.Tab);
                TabBackground(dl, bb, col);
                if (selected && st.TabBarOverlineSize > 0f)
                {
                    var r = st.TabRounding;
                    var y = bb.Y0 + 1f;
                    if (r > 0f)
                    {
                        dl.PathArcToFast(new Vec2(bb.X0 + r, y + r), r, 7, 9);
                        dl.PathArcToFast(new Vec2(bb.X1 - r, y + r), r, 9, 11);
                        dl.PathStroke(g.GetColor(StyleCol.TabSelectedOverline), false, st.TabBarOverlineSize);
                    }
                    else
                    {
                        dl.PrimRect(bb.X0, y - 1f, bb.X1, y - 1f + st.TabBarOverlineSize, g.GetColor(StyleCol.TabSelectedOverline));
                    }
                }
                dl.PushClipRect(bb);
                dl.AddText(g.Font, new Vec2(bb.X0 + st.FramePadding.X, bb.Y0 + st.FramePadding.Y), g.GetColor(StyleCol.Text), label);
                dl.PopClipRect();
                tx = bb.X1 + st.ItemInnerSpacing.X;
            }
            DrawTitleDragHandle(new RectF(Math.Min(tx, title.X1), title.Y0, title.X1, title.Y1), panel);
            UpdateTitleDrag(panel, screen, top);

            // The line under the tabs, in the selected tab's colour.
            if (st.TabBarBorderSize > 0f)
                dl.PrimRect(barX0 - (float)Math.Floor(st.WindowPadding.X * 0.5f), title.Y1 - st.TabBarBorderSize, title.X1 - st.FramePadding.X + (float)Math.Floor(st.WindowPadding.X * 0.5f), title.Y1, g.GetColor(StyleCol.TabSelected));

            if (g.BeginPopup("##windowmenu", new Vec2(menuBb.X0, title.Y1)))
            {
                for (var i = 0; i < TabNames.Length; i++)
                    if (g.Selectable(TabNames[i] + "##menu" + i, _tab == i)) SelectTab(i);
                g.Separator();
                if (_settings.PanelDocked)
                {
                    if (g.Selectable("Undock (move and resize freely)##dock", false)) SetDocked(false);
                }
                else if (g.Selectable("Dock on the left##dock", false)) SetDocked(true);
                g.EndPopup();
            }
        }

        /// <summary>The empty part of the title bar: drag to move, double-click to dock or undock.</summary>
        private void DrawTitleDragHandle(RectF bb, RectF panel)
        {
            var g = _gui;
            if (bb.Width <= 0f) return;
            var id = g.GetId("##titledrag");
            g.SetCursorScreenPos(bb.Min);
            g.ItemSize(bb.Size);
            g.ItemAdd(bb, id);
            if (g.ButtonBehavior(bb, id, out var hovered, out _, G.ButtonFlags.PressedOnClick)) StartTitleDrag(id, panel);
            if (hovered && g.MouseDoubleClicked[0])
            {
                EndTitleDrag();
                SetDocked(!_settings.PanelDocked);
            }
        }

        private void StartTitleDrag(uint id, RectF panel)
        {
            var mouse = _gui.IO.MousePos;
            _titleDragId = id;
            _titleDragMoved = false;
            _titleDragStart = mouse;
            _titleDragOffset = mouse - panel.Min;
        }

        private void EndTitleDrag()
        {
            _titleDragId = 0;
            _titleDragMoved = false;
            _dockPreview = false;
        }

        /// <summary>Moves the panel while a title-bar item is held, and docks it if it's let go over the screen's left edge.</summary>
        private void UpdateTitleDrag(RectF panel, Vec2 screen, float top)
        {
            var g = _gui;
            if (_titleDragId == 0) return;
            if (g.ActiveId != _titleDragId || !g.IO.MouseDown[0])
            {
                // Released.
                if (_dockPreview) SetDocked(true);
                EndTitleDrag();
                return;
            }
            var mouse = g.IO.MousePos;
            // ImGui's undocking threshold: a small wobble on a click doesn't move anything.
            if (!_titleDragMoved && (Math.Abs(mouse.X - _titleDragStart.X) > 6f || Math.Abs(mouse.Y - _titleDragStart.Y) > 6f))
            {
                _titleDragMoved = true;
                if (_settings.PanelDocked) SetDocked(false);
            }
            if (!_titleDragMoved) return;
            var x = ClampX(mouse.X - _titleDragOffset.X, panel.Width, screen);
            var y = ClampY(mouse.Y - _titleDragOffset.Y, panel.Height, screen, top);
            _settings.PanelX = x / Math.Max(1f, screen.X);
            _settings.PanelY = y / Math.Max(1f, screen.Y);
            _dockPreview = mouse.X <= 8f;
        }

        private void SelectTab(int i)
        {
            if (_tab == i) return;
            _gui.ClearActiveId();
            _tab = i;
        }

        /// <summary>ImGui's TabItemBackground: rounded top corners, 1 px off the top, stopping at the tab bar line.</summary>
        private void TabBackground(DrawList dl, RectF bb, uint col)
        {
            var st = _gui.Style;
            var rounding = Math.Max(0f, Math.Min(st.TabRounding, bb.Width * 0.5f - 1f));
            var y1 = bb.Y0 + 1f;
            var y2 = bb.Y1 - st.TabBarBorderSize;
            dl.PathLineTo(new Vec2(bb.X0, y2));
            dl.PathArcToFast(new Vec2(bb.X0 + rounding, y1 + rounding), rounding, 6, 9);
            dl.PathArcToFast(new Vec2(bb.X1 - rounding, y1 + rounding), rounding, 9, 12);
            dl.PathLineTo(new Vec2(bb.X1, y2));
            dl.PathFillConvex(col);
        }


        /// <summary>
        /// Resizing: the right edge (the dock splitter when docked), and when floating also the bottom edge and ImGui's
        /// resize grip in the bottom-right corner. Each is its own small window on top of the panel.
        /// </summary>
        private void DrawPanelResizers(RectF panel, Vec2 screen, float top)
        {
            var g = _gui;
            var docked = _settings.PanelDocked;
            var mouse = g.IO.MousePos;

            if (Grab("rightedge", new RectF(panel.X1 - 3f, panel.Y0, panel.X1 + 3f, panel.Y1), out var hovered, out var held))
                _settings.PanelWidth = Math.Max(0.15f, Math.Min(0.9f, (mouse.X - (docked ? 0f : panel.X0)) / Math.Max(1f, screen.X)));
            if (hovered || held)
                g.GetWindowDrawList().PrimRect(panel.X1 - 1f, panel.Y0, panel.X1 + 1f, panel.Y1, g.GetColor(held ? StyleCol.SeparatorActive : StyleCol.SeparatorHovered));
            g.EndWindow();
            if (docked) return;

            if (Grab("bottomedge", new RectF(panel.X0, panel.Y1 - 3f, panel.X1, panel.Y1 + 3f), out hovered, out held))
                SetHeight(mouse.Y - panel.Y0, screen, top);
            if (hovered || held)
                g.GetWindowDrawList().PrimRect(panel.X0, panel.Y1 - 1f, panel.X1, panel.Y1 + 1f, g.GetColor(held ? StyleCol.SeparatorActive : StyleCol.SeparatorHovered));
            g.EndWindow();

            var size = (float)Math.Floor(Math.Max(g.FontSize * 1.10f, g.Style.WindowRounding + 1f + g.FontSize * 0.2f));
            var corner = new RectF(panel.X1 - size, panel.Y1 - size, panel.X1, panel.Y1);
            if (Grab("corner", corner, out hovered, out held))
            {
                _settings.PanelWidth = Math.Max(0.15f, Math.Min(0.9f, (mouse.X - panel.X0) / Math.Max(1f, screen.X)));
                SetHeight(mouse.Y - panel.Y0, screen, top);
            }
            // ImGui's resize grip: a triangle in the corner, in the button colours.
            var col = g.GetColor(held ? StyleCol.ButtonActive : hovered ? StyleCol.ButtonHovered : StyleCol.Button);
            g.GetWindowDrawList().AddTriangleFilled(new Vec2(corner.X1, corner.Y0), new Vec2(corner.X1, corner.Y1), new Vec2(corner.X0, corner.Y1), col);
            g.EndWindow();
        }

        private void SetHeight(float pixels, Vec2 screen, float top)
        {
            var max = screen.Y - top;
            var h = Math.Max(Math.Min(max, 10f * _gui.FrameHeight()), Math.Min(max, pixels));
            _settings.PanelHeight = Math.Max(0.15f, Math.Min(1f, h / Math.Max(1f, screen.Y)));
        }

        /// <summary>Begins a small input-only window over <paramref name="bb"/> with one draggable item. The caller ends the window.</summary>
        private bool Grab(string name, RectF bb, out bool hovered, out bool held)
        {
            var g = _gui;
            g.BeginWindow(ProductName + "##" + name, bb, WindowFlags.NoBackground | WindowFlags.NoScrollbar, Vec2.Zero);
            var id = g.GetId("##grab");
            g.ItemSize(bb.Size);
            g.ItemAdd(bb, id);
            g.ButtonBehavior(bb, id, out hovered, out held);
            return held;
        }

        // ================================================================================================ splash, messages

        /// <summary>ReShade's start-up bar. Returns its height (the panel sits under it while it shows).</summary>
        private float DrawSplash(Vec2 screen)
        {
            var g = _gui;
            var st = g.Style;
            var savedAlpha = st.Alpha;
            st.Alpha = 1f;
            g.PushColor(StyleCol.WindowBg, Col.Rgba(30, 30, 30, (int)(0.7f * 255)));
            g.BeginWindow(ProductName + "##splash", new RectF(st.WindowPadding.X, st.WindowPadding.Y, screen.X - 20f + st.WindowPadding.X, st.WindowPadding.Y + 1f), WindowFlags.AutoResize | WindowFlags.NoInputs | WindowFlags.NoScrollbar);
            g.TextUnformatted(ProductName + " " + _platform.ModVersion + " by lmkHenlo");
            var mods = 0;
            var errors = 0;
            foreach (var s in _catalog.Sources)
            {
                if (s.IsSelf) continue;
                mods++;
                if (s.Error != null) errors++;
            }
            g.TextUnformatted(mods + (mods == 1 ? " config file" : " config files") + " to edit in-game.");
            g.Spacing();
            g.ProgressBar(0f, -1f);
            g.SameLine(15f);
            var label = "Press '";
            g.TextUnformatted(label);
            g.SameLine(0f, 0f);
            g.TextColored(Col.Rgba(255, 255, 255), KeyName);
            g.SameLine(0f, 0f);
            g.TextUnformatted("' to open the configuration overlay.");
            if (errors > 0 || !_platform.InputBlockingWorks)
            {
                g.Spacing();
                if (errors > 0) g.TextColored(Style.ColorRed, "There were errors reading some config files. Open the overlay for details.");
                if (!_platform.InputBlockingWorks) g.TextColored(Style.ColorYellow, "Some of the game's input couldn't be blocked: the game may react to input while the overlay is open.");
            }
            var h = g.GetWindowRect().Height;
            g.EndWindow();
            g.PopColor();
            st.Alpha = savedAlpha;
            return h + st.WindowPadding.X * 2f;
        }

        private void DrawOsd(Vec2 screen)
        {
            if (_osd == null || _now > _osdUntil) return;
            var g = _gui;
            var st = g.Style;
            var wrap = Math.Min(g.FontSize * 40f, screen.X * 0.45f);
            var size = g.CalcTextSize(_osd, false, wrap);
            var w = size.X + st.WindowPadding.X * 2f;
            var x = screen.X - w - st.WindowPadding.X;
            g.PushColor(StyleCol.WindowBg, Col.Rgba(30, 30, 30, (int)(0.85f * 255)));
            g.BeginWindow(ProductName + "##osd", new RectF(x, st.WindowPadding.Y, x + w, st.WindowPadding.Y + 1f), WindowFlags.AutoResize | WindowFlags.NoInputs | WindowFlags.NoScrollbar);
            g.PushTextWrapPos(wrap);
            if (_osdError) g.TextColored(Style.ColorRed, _osd);
            else g.TextUnformatted(_osd);
            g.PopTextWrapPos();
            g.EndWindow();
            g.PopColor();
        }

        // ================================================================================================ helpers

        /// <summary>ReShade's search_input_box: a hint with the search icon and a clear button while it has text.</summary>
        private bool SearchBox(string id, ref string filter, string hint, float width)
        {
            var g = _gui;
            if (width == 0f) width = g.GetContentRegionAvail().X;
            else if (width < 0f) width = g.GetContentRegionAvail().X + width;
            var showClear = !string.IsNullOrEmpty(filter);
            g.SetNextItemWidth(width - (showClear ? g.FrameHeight() + g.Style.ItemSpacing.X : 0f));
            var changed = g.InputText(id, ref filter, hint + " " + Icons.Search, InputTextFlags.Live | InputTextFlags.AutoSelectAll);
            if (showClear)
            {
                g.SameLine();
                if (g.Button(Icons.Cancel + "##clear" + id, new Vec2(g.FrameHeight(), 0f)))
                {
                    filter = "";
                    changed = true;
                }
            }
            return changed;
        }

        private void Open(string path)
        {
            try
            {
                _platform.OpenPath(path);
            }
            catch (Exception e)
            {
                ShowMessage("Couldn't open " + path + ": " + e.Message, true);
            }
        }

        private IEnumerable<ConfigSource> ModSources()
        {
            foreach (var s in _catalog.Sources)
                if (!s.IsSelf) yield return s;
        }
    }
}
