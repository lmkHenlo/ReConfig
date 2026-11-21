using System;
using System.Text;

namespace ReConfig.UI
{
    [Flags]
    public enum InputTextFlags
    {
        None = 0,
        /// <summary>Report every change as it is typed (search boxes). Otherwise the value is committed on Enter or when the field loses focus.</summary>
        Live = 1,
        /// <summary>Select everything when the field is clicked.</summary>
        AutoSelectAll = 2,
        /// <summary>Only characters that can be part of a number.</summary>
        CharsNumeric = 4,
        ReadOnly = 8,
    }

    /// <summary>Single-line text editing (ImGui's InputText), and the key-capture box.</summary>
    public sealed partial class Gui
    {
        private sealed class TextEditState
        {
            public uint Id;
            public readonly StringBuilder Text = new StringBuilder();
            public string Initial = "";
            public int Cursor;
            public int Anchor;
            public float ScrollX;
            public float Blink;
            public bool Dragging;
        }

        private readonly TextEditState _edit = new TextEditState();

        /// <summary>
        /// A text field. Without <see cref="InputTextFlags.Live"/> it returns true once, when the edit is committed
        /// (Enter, Tab, or clicking elsewhere) and the text changed; Escape puts the old text back.
        /// </summary>
        public bool InputText(string label, ref string value, string hint = null, InputTextFlags flags = InputTextFlags.None, float width = -1f)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var labelSize = CalcTextSize(text);
            var w = width >= 0f ? width : ConsumeItemWidth();
            var pos = _current.CursorPos;
            var frame = new RectF(pos.X, pos.Y, pos.X + w, pos.Y + FrameHeight());
            var total = new RectF(frame.X0, frame.Y0, frame.X1 + (labelSize.X > 0f ? Style.ItemInnerSpacing.X + labelSize.X : 0f), frame.Y1);
            ItemSize(total.Size, Style.FramePadding.Y);
            if (!ItemAdd(frame, id)) return false;

            var hovered = ItemHoverable(frame, id);
            if (hovered && MouseClicked[0] && ActiveId != id && (flags & InputTextFlags.ReadOnly) == 0)
            {
                StartTextEdit(id, value ?? "", (flags & InputTextFlags.AutoSelectAll) != 0);
                if ((flags & InputTextFlags.AutoSelectAll) == 0) PlaceCursorFromMouse(frame, false);
            }

            var changed = false;
            if (ActiveId == id && _edit.Id == id)
            {
                var filter = (flags & InputTextFlags.CharsNumeric) != 0 ? (Func<char, bool>)NumericFilter : null;
                var live = (flags & InputTextFlags.Live) != 0;
                if (InputTextCore(id, frame, out var committed, out var newText, filter, live))
                {
                    if (live || committed)
                    {
                        if (newText != (value ?? ""))
                        {
                            value = newText;
                            changed = true;
                            MarkItemEdited(id);
                        }
                    }
                }
            }
            else
            {
                RenderFrame(frame, GetColor(StyleCol.FrameBg));
                var shown = value ?? "";
                var textPos = new Vec2(frame.X0 + Style.FramePadding.X, frame.Y0 + Style.FramePadding.Y);
                _current.Dl.PushClipRect(frame);
                if (shown.Length == 0 && !string.IsNullOrEmpty(hint)) _current.Dl.AddText(Font, textPos, GetColor(StyleCol.TextDisabled), hint);
                else _current.Dl.AddText(Font, textPos, GetColor(StyleCol.Text), shown);
                _current.Dl.PopClipRect();
            }
            ItemUpdateStatus(id);
            if (labelSize.X > 0f) RenderText(new Vec2(frame.X1 + Style.ItemInnerSpacing.X, frame.Y0 + Style.FramePadding.Y), text, GetColor(StyleCol.Text));
            return changed;
        }

        internal void StartTextEdit(uint id, string initial, bool selectAll)
        {
            SetActiveId(id);
            _keyboardOwner = id;
            _edit.Id = id;
            _edit.Text.Length = 0;
            _edit.Text.Append(initial);
            _edit.Initial = initial;
            _edit.Cursor = initial.Length;
            _edit.Anchor = selectAll ? 0 : initial.Length;
            _edit.ScrollX = 0f;
            _edit.Blink = -0.30f;
            _edit.Dragging = !selectAll;
        }

        private void PlaceCursorFromMouse(RectF frame, bool extend)
        {
            var x = IO.MousePos.X - (frame.X0 + Style.FramePadding.X) + _edit.ScrollX;
            var i = 0;
            var acc = 0f;
            var s = _edit.Text.ToString();
            while (i < s.Length)
            {
                var a = Font.CharAdvance(s[i]);
                if (acc + a * 0.5f > x) break;
                acc += a;
                i++;
            }
            _edit.Cursor = i;
            if (!extend) _edit.Anchor = i;
            _edit.Blink = -0.30f;
        }

        /// <summary>
        /// Edits the active text in <paramref name="frame"/>. Returns true when something happened: a change
        /// (<paramref name="live"/>) or the end of the edit (<paramref name="committed"/> true if kept, false if reverted).
        /// </summary>
        internal bool InputTextCore(uint id, RectF frame, out bool committed, out string result, Func<char, bool> filter, bool live = false)
        {
            committed = false;
            var st = _edit;
            KeepAliveId(id);
            var ended = false;
            var reverted = false;
            var changed = false;
            st.Blink += IO.DeltaTime;

            // Mouse: click to move, drag to select, double-click selects all, click outside ends the edit.
            var mouseIn = !_blockInputThisFrame && frame.Intersect(_current.ClipRect).Contains(IO.MousePos) && _hoveredWindow == _current;
            if (MouseClicked[0])
            {
                if (mouseIn)
                {
                    if (MouseDoubleClicked[0])
                    {
                        st.Anchor = 0;
                        st.Cursor = st.Text.Length;
                        st.Dragging = false;
                    }
                    else if (!_activeIdJustActivated)
                    {
                        PlaceCursorFromMouse(frame, IO.KeyShift);
                        st.Dragging = true;
                    }
                }
                else
                {
                    ended = true;
                }
            }
            else if (st.Dragging && IO.MouseDown[0])
            {
                PlaceCursorFromMouse(frame, true);
            }
            if (!IO.MouseDown[0]) st.Dragging = false;

            if (!ended)
            {
                var ctrl = IO.KeyCtrl;
                var shift = IO.KeyShift;
                foreach (var c in IO.InputChars)
                {
                    if (c < 32 || c == 127) continue;
                    if (filter != null && !filter(c)) continue;
                    DeleteSelection(st);
                    st.Text.Insert(st.Cursor, c);
                    st.Cursor++;
                    st.Anchor = st.Cursor;
                    changed = true;
                }
                if (IsKeyPressed(GuiKey.Left)) MoveCursor(st, ctrl ? WordLeft(st) : (HasSelection(st) && !shift ? Math.Min(st.Cursor, st.Anchor) : Math.Max(0, st.Cursor - 1)), shift);
                if (IsKeyPressed(GuiKey.Right)) MoveCursor(st, ctrl ? WordRight(st) : (HasSelection(st) && !shift ? Math.Max(st.Cursor, st.Anchor) : Math.Min(st.Text.Length, st.Cursor + 1)), shift);
                if (IsKeyPressed(GuiKey.Home)) MoveCursor(st, 0, shift);
                if (IsKeyPressed(GuiKey.End)) MoveCursor(st, st.Text.Length, shift);
                if (IsKeyPressed(GuiKey.Backspace))
                {
                    if (HasSelection(st)) changed |= DeleteSelection(st);
                    else if (st.Cursor > 0)
                    {
                        var to = ctrl ? WordLeft(st) : st.Cursor - 1;
                        st.Text.Remove(to, st.Cursor - to);
                        st.Cursor = st.Anchor = to;
                        changed = true;
                    }
                }
                if (IsKeyPressed(GuiKey.Delete))
                {
                    if (HasSelection(st)) changed |= DeleteSelection(st);
                    else if (st.Cursor < st.Text.Length)
                    {
                        var to = ctrl ? WordRight(st) : st.Cursor + 1;
                        st.Text.Remove(st.Cursor, to - st.Cursor);
                        changed = true;
                    }
                }
                if (ctrl && IsKeyPressed(GuiKey.A, false))
                {
                    st.Anchor = 0;
                    st.Cursor = st.Text.Length;
                }
                if (ctrl && (IsKeyPressed(GuiKey.C, false) || IsKeyPressed(GuiKey.X, false)) && HasSelection(st))
                {
                    var a = Math.Min(st.Cursor, st.Anchor);
                    var b = Math.Max(st.Cursor, st.Anchor);
                    IO.SetClipboard(st.Text.ToString(a, b - a));
                    if (IsKeyPressed(GuiKey.X, false)) changed |= DeleteSelection(st);
                }
                if (ctrl && IsKeyPressed(GuiKey.V))
                {
                    var clip = IO.GetClipboard() ?? "";
                    var sb = new StringBuilder();
                    foreach (var c in clip)
                    {
                        if (c == '\r' || c == '\n') continue;
                        if (c < 32) continue;
                        if (filter != null && !filter(c)) continue;
                        sb.Append(c);
                    }
                    if (sb.Length > 0)
                    {
                        DeleteSelection(st);
                        st.Text.Insert(st.Cursor, sb.ToString());
                        st.Cursor += sb.Length;
                        st.Anchor = st.Cursor;
                        changed = true;
                    }
                }
                if (ctrl && IsKeyPressed(GuiKey.Z, false))
                {
                    st.Text.Length = 0;
                    st.Text.Append(st.Initial);
                    st.Cursor = st.Anchor = st.Text.Length;
                    changed = true;
                }
                if (IsKeyPressed(GuiKey.Enter, false) || IsKeyPressed(GuiKey.Tab, false)) ended = true;
                if (IsKeyPressed(GuiKey.Escape, false))
                {
                    ended = true;
                    reverted = true;
                }
                if (changed) st.Blink = -0.30f;
            }

            result = st.Text.ToString();
            if (ended)
            {
                if (reverted)
                {
                    result = st.Initial;
                    committed = false;
                }
                else
                {
                    committed = true;
                }
                ClearActiveId();
            }

            // Draw.
            var dl = _current.Dl;
            RenderFrame(frame, GetColor(StyleCol.FrameBg));
            var textPos = new Vec2(frame.X0 + Style.FramePadding.X, frame.Y0 + Style.FramePadding.Y);
            var innerW = frame.Width - Style.FramePadding.X * 2f;
            var s = st.Text.ToString();
            var cursorX = Font.CalcTextWidth(s, 0, Math.Min(st.Cursor, s.Length));
            if (cursorX < st.ScrollX) st.ScrollX = Math.Max(0f, cursorX - innerW * 0.25f);
            else if (cursorX - st.ScrollX > innerW) st.ScrollX = cursorX - innerW;
            dl.PushClipRect(frame);
            var origin = new Vec2(textPos.X - st.ScrollX, textPos.Y);
            if (!ended && HasSelection(st))
            {
                var a = Math.Min(st.Cursor, st.Anchor);
                var b = Math.Max(st.Cursor, st.Anchor);
                var x0 = Font.CalcTextWidth(s, 0, a);
                var x1 = Font.CalcTextWidth(s, 0, b);
                dl.PrimRect(origin.X + x0, origin.Y - 1f, origin.X + x1, origin.Y + FontSize + 2f, GetColor(StyleCol.TextSelectedBg));
            }
            dl.AddText(Font, origin, GetColor(StyleCol.Text), ended ? result : s);
            if (!ended && (st.Blink <= 0f || st.Blink % 1.20f <= 0.80f))
            {
                var cx = (float)Math.Floor(origin.X + cursorX);
                dl.PrimRect(cx, origin.Y + 0.5f, cx + 1f, origin.Y + FontSize - 1.5f, GetColor(StyleCol.Text));
            }
            dl.PopClipRect();
            return changed && live || ended;
        }

        private static bool HasSelection(TextEditState st) => st.Cursor != st.Anchor;

        private static bool DeleteSelection(TextEditState st)
        {
            if (!HasSelection(st)) return false;
            var a = Math.Min(st.Cursor, st.Anchor);
            var b = Math.Max(st.Cursor, st.Anchor);
            st.Text.Remove(a, b - a);
            st.Cursor = st.Anchor = a;
            return true;
        }

        private static void MoveCursor(TextEditState st, int to, bool select)
        {
            st.Cursor = Math.Max(0, Math.Min(st.Text.Length, to));
            if (!select) st.Anchor = st.Cursor;
            st.Blink = -0.30f;
        }

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        private static int WordLeft(TextEditState st)
        {
            var i = st.Cursor;
            while (i > 0 && !IsWordChar(st.Text[i - 1])) i--;
            while (i > 0 && IsWordChar(st.Text[i - 1])) i--;
            return i;
        }

        private static int WordRight(TextEditState st)
        {
            var i = st.Cursor;
            var n = st.Text.Length;
            while (i < n && IsWordChar(st.Text[i])) i++;
            while (i < n && !IsWordChar(st.Text[i])) i++;
            return i;
        }

        // ================================================================================================ key capture

        /// <summary>
        /// ReShade's key_input_box: shows the shortcut; click it and press a key (with Ctrl/Shift/Alt) to set it,
        /// Backspace to clear it, Escape to leave it as it was. Values are BepInEx KeyboardShortcut text
        /// ("F1", "LeftControl + F1"... main key first). Returns true when it changed.
        /// </summary>
        public bool KeyBox(string label, ref string value)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var labelSize = CalcTextSize(text);
            var w = ConsumeItemWidth();
            var pos = _current.CursorPos;
            var frame = new RectF(pos.X, pos.Y, pos.X + w, pos.Y + FrameHeight());
            var total = new RectF(frame.X0, frame.Y0, frame.X1 + (labelSize.X > 0f ? Style.ItemInnerSpacing.X + labelSize.X : 0f), frame.Y1);
            ItemSize(total.Size, Style.FramePadding.Y);
            if (!ItemAdd(frame, id)) return false;
            var hovered = ItemHoverable(frame, id);
            var changed = false;
            if (hovered && MouseClicked[0] && ActiveId != id)
            {
                SetActiveId(id);
                _keyboardOwner = id;
            }
            var active = ActiveId == id;
            if (active)
            {
                KeepAliveId(id);
                if (MouseClicked[0] && !hovered && !_activeIdJustActivated)
                {
                    ClearActiveId();
                    active = false;
                }
                else if (IO.KeyCodePressed != null)
                {
                    var key = IO.KeyCodePressed;
                    if (key == "Escape")
                    {
                        // Leave it as it was.
                    }
                    else if (key == "Backspace")
                    {
                        if ((value ?? "") != "")
                        {
                            value = "";
                            changed = true;
                        }
                    }
                    else
                    {
                        var sb = new StringBuilder(key);
                        foreach (var m in IO.ModifierKeyCodes) sb.Append(" + ").Append(m);
                        var nv = sb.ToString();
                        if (nv != value)
                        {
                            value = nv;
                            changed = true;
                        }
                    }
                    ClearActiveId();
                    active = false;
                }
            }
            if (changed) MarkItemEdited(id);
            ItemUpdateStatus(id);
            RenderFrame(frame, GetColor(active ? StyleCol.FrameBgActive : StyleCol.FrameBg));
            var textPos = new Vec2(frame.X0 + Style.FramePadding.X, frame.Y0 + Style.FramePadding.Y);
            var dl = _current.Dl;
            dl.PushClipRect(frame);
            if (active) dl.AddText(Font, textPos, GetColor(StyleCol.TextDisabled), "Press a key... (Backspace clears, Esc cancels)");
            else if (string.IsNullOrEmpty(value)) dl.AddText(Font, textPos, GetColor(StyleCol.TextDisabled), "Click to set keyboard shortcut");
            else dl.AddText(Font, textPos, GetColor(StyleCol.Text), value);
            dl.PopClipRect();
            if (labelSize.X > 0f) RenderText(new Vec2(frame.X1 + Style.ItemInnerSpacing.X, frame.Y0 + Style.FramePadding.Y), text, GetColor(StyleCol.Text));
            if (!active && hovered && IsItemHoveredForTooltip())
                SetTooltip("Click in the field and press any key to change the shortcut to that key or press backspace to remove the shortcut.");
            return changed;
        }
    }
}
