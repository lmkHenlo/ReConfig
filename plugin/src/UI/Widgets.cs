using System;
using System.Collections.Generic;
using System.Globalization;

namespace ReConfig.UI
{
    [Flags]
    public enum TreeNodeFlags
    {
        None = 0,
        Framed = 1,
        DefaultOpen = 2,
        NoTreePushOnOpen = 4,
        /// <summary>Hover and click over the whole row, not just the label.</summary>
        SpanAvailWidth = 8,
        Selected = 16,
        /// <summary>Centre the label within the item width (ReShade's category headers).</summary>
        CenterLabel = 32,
    }

    /// <summary>The widgets, drawn the way Dear ImGui draws them.</summary>
    public sealed partial class Gui
    {
        // ================================================================================================ text

        public void TextUnformatted(string text) => TextEx(text, GetColor(StyleCol.Text));
        public void Text(string text) => TextEx(text, GetColor(StyleCol.Text));
        public void TextDisabled(string text) => TextEx(text, GetColor(StyleCol.TextDisabled));
        public void TextColored(uint col, string text) => TextEx(text, GetColor(col));

        public void TextWrapped(string text)
        {
            PushTextWrapPos(0f);
            TextEx(text, GetColor(StyleCol.Text));
            PopTextWrapPos();
        }

        public void TextWrappedColored(uint col, string text)
        {
            PushTextWrapPos(0f);
            TextEx(text, GetColor(col));
            PopTextWrapPos();
        }

        private void TextEx(string text, uint col)
        {
            var w = _current;
            var wrap = CurrentWrapWidth();
            var pos = new Vec2(w.CursorPos.X, w.CursorPos.Y + w.CurrLineTextBaseOffset);
            var size = CalcTextSize(text ?? "", false, wrap);
            var bb = RectF.FromSize(pos.X, pos.Y, size.X, size.Y);
            ItemSize(size, 0f);
            if (!ItemAdd(bb, 0)) return;
            w.Dl.AddText(Font, pos, col, text ?? "", 0, -1, wrap);
        }

        /// <summary>A label column and a value column (ReShade's "File: / Version:" rows).</summary>
        public void LabelText(string label, string value, float valueX)
        {
            TextUnformatted(label);
            SameLine(valueX);
            TextWrapped(value);
        }

        public void Bullet()
        {
            var w = _current;
            var lineH = Math.Max(Math.Min(w.CurrLineHeight, FontSize + Style.FramePadding.Y * 2f), FontSize);
            var bb = RectF.FromSize(w.CursorPos.X, w.CursorPos.Y, FontSize, lineH);
            ItemSize(bb.Size);
            if (!ItemAdd(bb, 0))
            {
                SameLine(0f, Style.FramePadding.X * 2f);
                return;
            }
            RenderBullet(w.Dl, new Vec2(bb.X0 + Style.FramePadding.X + FontSize * 0.5f, bb.Y0 + lineH * 0.5f), GetColor(StyleCol.Text));
            SameLine(0f, Style.FramePadding.X * 2f);
        }

        // ================================================================================================ buttons

        private Vec2 CalcItemSize(Vec2 size, float defaultW, float defaultH)
        {
            if (size.X == 0f) size.X = defaultW;
            else if (size.X < 0f) size.X = Math.Max(4f, GetContentRegionAvail().X + size.X);
            if (size.Y == 0f) size.Y = defaultH;
            else if (size.Y < 0f) size.Y = Math.Max(4f, GetContentRegionAvail().Y + size.Y);
            return size;
        }

        public bool Button(string label, Vec2 size = default, ButtonFlags flags = ButtonFlags.None, Vec2? textAlign = null)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var ts = CalcTextSize(text);
            var pos = _current.CursorPos;
            size = CalcItemSize(size, ts.X + Style.FramePadding.X * 2f, ts.Y + Style.FramePadding.Y * 2f);
            var bb = new RectF(pos, pos + size);
            ItemSize(size, Style.FramePadding.Y);
            if (!ItemAdd(bb, id)) return false;
            var pressed = ButtonBehavior(bb, id, out var hovered, out var held, flags);
            var col = GetColor(held && hovered ? StyleCol.ButtonActive : hovered ? StyleCol.ButtonHovered : StyleCol.Button);
            RenderFrame(bb, col);
            var inner = new RectF(bb.X0 + Style.FramePadding.X, bb.Y0 + Style.FramePadding.Y, bb.X1 - Style.FramePadding.X, bb.Y1 - Style.FramePadding.Y);
            RenderTextClipped(inner, text, textAlign ?? new Vec2(0.5f, 0.5f), GetColor(StyleCol.Text));
            return pressed;
        }

        /// <summary>A button drawn with a highlight while <paramref name="on"/> (ReShade's toggle_button).</summary>
        public bool ToggleButton(string label, ref bool on, float width = 0f)
        {
            if (on) PushColor(StyleCol.Button, Style.Colors[(int)StyleCol.ButtonActive]);
            var pressed = Button(label, new Vec2(width, 0f));
            if (on) PopColor();
            if (pressed) on = !on;
            return pressed;
        }

        /// <summary>A button with no frame padding on y (ImGui's SmallButton), used for the ↶ reset buttons.</summary>
        public bool SmallButton(string label)
        {
            var backup = Style.FramePadding;
            Style.FramePadding = new Vec2(backup.X, 0f);
            var pressed = Button(label);
            Style.FramePadding = backup;
            return pressed;
        }

        public bool ArrowButton(string strId, Dir dir, Vec2 size = default, ButtonFlags flags = ButtonFlags.None)
        {
            var id = GetId(strId);
            var sz = FrameHeight();
            if (size.X <= 0f) size = new Vec2(sz, sz);
            var pos = _current.CursorPos;
            var bb = new RectF(pos, pos + size);
            ItemSize(size, size.Y >= FrameHeight() ? Style.FramePadding.Y : -1f);
            if (!ItemAdd(bb, id)) return false;
            var pressed = ButtonBehavior(bb, id, out var hovered, out var held, flags);
            RenderFrame(bb, GetColor(held && hovered ? StyleCol.ButtonActive : hovered ? StyleCol.ButtonHovered : StyleCol.Button));
            RenderArrow(_current.Dl, new Vec2(bb.X0 + Math.Max(0f, (size.X - FontSize) * 0.5f), bb.Y0 + Math.Max(0f, (size.Y - FontSize) * 0.5f)), GetColor(StyleCol.Text), dir);
            return pressed;
        }

        /// <summary>An invisible clickable area.</summary>
        public bool InvisibleButton(string strId, Vec2 size, out bool hovered, out bool held, ButtonFlags flags = ButtonFlags.None)
        {
            var id = GetId(strId);
            size = CalcItemSize(size, 0f, 0f);
            var pos = _current.CursorPos;
            var bb = new RectF(pos, pos + size);
            ItemSize(size);
            hovered = held = false;
            if (!ItemAdd(bb, id)) return false;
            return ButtonBehavior(bb, id, out hovered, out held, flags);
        }

        /// <summary>
        /// ReShade's confirm_button: a button that opens a small popup asking "Yes / No". Returns true on Yes.
        /// </summary>
        public bool ConfirmButton(string label, float width, string message)
        {
            var res = false;
            if (Button(label, new Vec2(width, 0f))) OpenPopup(label);
            if (BeginPopup(label))
            {
                TextUnformatted(message);
                var bw = (float)Math.Floor(Math.Max(GetContentRegionAvail().X, CalcTextSize(message).X) / 2f - Style.ItemInnerSpacing.X);
                bw = Math.Max(bw, FontSize * 5f);
                if (Button(Icons.Ok + " Yes", new Vec2(bw, 0f)))
                {
                    CloseCurrentPopup();
                    res = true;
                }
                SameLine();
                if (Button(Icons.Cancel + " No", new Vec2(bw, 0f))) CloseCurrentPopup();
                EndPopup();
            }
            return res;
        }

        // ================================================================================================ colour stack

        private readonly List<KeyValuePair<StyleCol, uint>> _colorStack = new List<KeyValuePair<StyleCol, uint>>();

        public void PushColor(StyleCol c, uint value)
        {
            _colorStack.Add(new KeyValuePair<StyleCol, uint>(c, Style.Colors[(int)c]));
            Style.Colors[(int)c] = value;
        }

        public void PopColor(int count = 1)
        {
            for (var i = 0; i < count; i++)
            {
                var kv = _colorStack[_colorStack.Count - 1];
                _colorStack.RemoveAt(_colorStack.Count - 1);
                Style.Colors[(int)kv.Key] = kv.Value;
            }
        }

        // ================================================================================================ checkbox

        public bool Checkbox(string label, ref bool v)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var labelSize = CalcTextSize(text);
            var square = FrameHeight();
            var pos = _current.CursorPos;
            var totalW = square + (labelSize.X > 0f ? Style.ItemInnerSpacing.X + labelSize.X : 0f);
            var totalBb = new RectF(pos.X, pos.Y, pos.X + totalW, pos.Y + labelSize.Y + Style.FramePadding.Y * 2f);
            ItemSize(totalBb.Size, Style.FramePadding.Y);
            if (!ItemAdd(totalBb, id)) return false;
            var pressed = ButtonBehavior(totalBb, id, out var hovered, out var held);
            if (pressed)
            {
                v = !v;
                MarkItemEdited(id);
            }
            var checkBb = new RectF(pos.X, pos.Y, pos.X + square, pos.Y + square);
            RenderFrame(checkBb, GetColor(held && hovered ? StyleCol.FrameBgActive : hovered ? StyleCol.FrameBgHovered : StyleCol.FrameBg));
            if (v)
            {
                var pad = Math.Max(1f, (float)Math.Floor(square / 6f));
                RenderCheckMark(_current.Dl, new Vec2(checkBb.X0 + pad, checkBb.Y0 + pad), GetColor(StyleCol.CheckMark), square - pad * 2f);
            }
            if (labelSize.X > 0f) RenderText(new Vec2(checkBb.X1 + Style.ItemInnerSpacing.X, checkBb.Y0 + Style.FramePadding.Y), text, GetColor(StyleCol.Text));
            return pressed;
        }

        // ================================================================================================ separators, bars

        public void Separator()
        {
            var w = _current;
            var x1 = w.Rect.X0 + w.Padding.X * 0.5f;
            var x2 = w.Rect.X1 - w.Padding.X * 0.5f - (w.HasScrollbar ? Style.ScrollbarSize : 0f);
            var y = w.CursorPos.Y;
            var bb = new RectF(x1, y, x2, y + 1f);
            ItemSize(new Vec2(0f, 1f));
            if (!ItemAdd(bb, 0)) return;
            w.Dl.PrimRect(bb.X0, bb.Y0, bb.X1, bb.Y1, GetColor(StyleCol.Separator));
        }

        /// <summary>ImGui's ProgressBar. <paramref name="width"/> &lt;= 0 = to the right edge.</summary>
        public void ProgressBar(float fraction, float width, string overlay = null)
        {
            var pos = _current.CursorPos;
            var size = CalcItemSize(new Vec2(width <= 0f ? -float.Epsilon : width, 0f), CalcItemWidth(), FrameHeight());
            if (width <= 0f) size.X = GetContentRegionAvail().X;
            var bb = new RectF(pos, pos + size);
            ItemSize(size, Style.FramePadding.Y);
            if (!ItemAdd(bb, 0)) return;
            RenderFrame(bb, GetColor(StyleCol.FrameBg));
            fraction = Math.Max(0f, Math.Min(1f, fraction));
            if (fraction > 0f) _current.Dl.AddRectFilled(new RectF(bb.X0, bb.Y0, bb.X0 + bb.Width * fraction, bb.Y1), GetColor(StyleCol.PlotHistogram), Style.FrameRounding);
            if (!string.IsNullOrEmpty(overlay)) RenderTextClipped(bb, overlay, new Vec2(0.5f, 0.5f), GetColor(StyleCol.Text));
        }

        /// <summary>ReShade's 5 px splitter between the effect list and the variable editor. Returns the drag delta while held.</summary>
        public float HorizontalSplitter(string strId, float height = 5f)
        {
            var id = GetId(strId);
            var pos = _current.CursorPos;
            var size = new Vec2(GetContentRegionAvail().X, height);
            var bb = new RectF(pos, pos + size);
            ItemSize(size);
            if (!ItemAdd(bb, id)) return 0f;
            ButtonBehavior(bb, id, out var hovered, out var held);
            RenderFrame(bb, GetColor(held && hovered ? StyleCol.ButtonActive : hovered || held ? StyleCol.ButtonHovered : StyleCol.Button));
            return held ? MouseDelta.Y : 0f;
        }

        // ================================================================================================ sliders

        /// <summary>
        /// ImGui's SliderScalar for a double: drag the grab, or Ctrl+click to type a value. Integers snap to whole
        /// numbers; floats round to <paramref name="decimals"/> (ImGui rounds to the display format).
        /// </summary>
        public bool SliderDouble(string label, ref double v, double min, double max, int decimals, bool isInt, string format = null, float width = -1f)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var w = width >= 0f ? width : ConsumeItemWidth();
            var labelSize = CalcTextSize(text);
            var pos = _current.CursorPos;
            var frame = new RectF(pos.X, pos.Y, pos.X + w, pos.Y + FrameHeight());
            var total = new RectF(frame.X0, frame.Y0, frame.X1 + (labelSize.X > 0f ? Style.ItemInnerSpacing.X + labelSize.X : 0f), frame.Y1);
            ItemSize(total.Size, Style.FramePadding.Y);
            if (!ItemAdd(frame, id)) return false;

            // Ctrl+click: type a value in place.
            var tempId = id ^ 0x5A5A5A5Au;
            var hovered = ItemHoverable(frame, id);
            if (hovered && MouseClicked[0] && IO.KeyCtrl)
            {
                StartTextEdit(tempId, FormatNumber(v, isInt ? 0 : decimals), true);
            }
            if (ActiveId == tempId)
            {
                var edited = false;
                LastItemId = tempId;
                if (InputTextCore(tempId, frame, out var committed, out var newText, NumericFilter))
                {
                    if (committed && TryParseNumber(newText, out var parsed))
                    {
                        if (isInt) parsed = Math.Round(parsed);
                        parsed = Math.Max(min, Math.Min(max, parsed));
                        if (parsed != v)
                        {
                            v = parsed;
                            edited = true;
                            MarkItemEdited(tempId);
                        }
                    }
                }
                ItemUpdateStatus(tempId);
                if (labelSize.X > 0f) RenderText(new Vec2(frame.X1 + Style.ItemInnerSpacing.X, frame.Y0 + Style.FramePadding.Y), text, GetColor(StyleCol.Text));
                return edited;
            }

            if (hovered && MouseClicked[0] && !IO.KeyCtrl) SetActiveId(id);
            var changed = false;
            var grabPadding = 2f;
            var sliderSz = frame.Width - grabPadding * 2f;
            var grabSz = Style.GrabMinSize;
            var range = max - min;
            if (isInt && range >= 0) grabSz = Math.Max((float)(sliderSz / (range + 1)), Style.GrabMinSize);
            grabSz = Math.Min(grabSz, sliderSz);
            var usable = sliderSz - grabSz;
            var usableMin = frame.X0 + grabPadding + grabSz * 0.5f;
            if (ActiveId == id)
            {
                if (IO.MouseDown[0])
                {
                    var t = usable > 0f ? (IO.MousePos.X - usableMin) / usable : 0f;
                    t = Math.Max(0f, Math.Min(1f, t));
                    var nv = min + range * t;
                    nv = isInt ? Math.Round(nv) : Math.Round(nv, Math.Max(0, Math.Min(10, decimals)));
                    nv = Math.Max(min, Math.Min(max, nv));
                    if (nv != v)
                    {
                        v = nv;
                        changed = true;
                        MarkItemEdited(id);
                    }
                }
                else
                {
                    ClearActiveId();
                }
            }
            ItemUpdateStatus(id);

            var frameCol = GetColor(ActiveId == id ? StyleCol.FrameBgActive : hovered ? StyleCol.FrameBgHovered : StyleCol.FrameBg);
            RenderFrame(frame, frameCol);
            var tv = range != 0 ? (float)((v - min) / range) : 0f;
            tv = Math.Max(0f, Math.Min(1f, tv));
            var gx = usableMin + usable * tv;
            var grab = new RectF((float)Math.Round(gx - grabSz * 0.5f), frame.Y0 + grabPadding, (float)Math.Round(gx + grabSz * 0.5f), frame.Y1 - grabPadding);
            _current.Dl.AddRectFilled(grab, GetColor(ActiveId == id ? StyleCol.SliderGrabActive : StyleCol.SliderGrab), Style.GrabRounding);
            var valueText = format ?? FormatNumber(v, isInt ? 0 : decimals);
            RenderTextClipped(frame, valueText, new Vec2(0.5f, 0.5f), GetColor(StyleCol.Text));
            if (labelSize.X > 0f) RenderText(new Vec2(frame.X1 + Style.ItemInnerSpacing.X, frame.Y0 + Style.FramePadding.Y), text, GetColor(StyleCol.Text));
            return changed;
        }

        /// <summary>ReShade's slider_with_buttons: slider, then "&lt;" and "&gt;" step buttons (repeat while held), then the label.</summary>
        public bool SliderWithButtons(string label, ref double v, double min, double max, double step, int decimals, bool isInt, string format = null)
        {
            var text = LabelText(label);
            var buttonSize = FrameHeight();
            var spacing = Style.ItemInnerSpacing.X;
            var itemWidth = ConsumeItemWidth();
            var res = false;
            BeginGroup();
            PushId(label);
            var sliderW = Math.Max(1f, itemWidth - 2f * (spacing + buttonSize));
            res |= SliderDouble("##value", ref v, min, max, decimals, isInt, format, sliderW);
            SameLine(0f, spacing);
            if (ArrowStepButton("<", buttonSize) && v > min)
            {
                v = Math.Max(min, RoundStep(v - step, decimals, isInt));
                res = true;
                MarkItemEdited(LastItemId);
            }
            SameLine(0f, spacing);
            if (ArrowStepButton(">", buttonSize) && v < max)
            {
                v = Math.Min(max, RoundStep(v + step, decimals, isInt));
                res = true;
                MarkItemEdited(LastItemId);
            }
            PopId();
            if (text.Length > 0)
            {
                SameLine(0f, spacing);
                TextUnformatted(text);
            }
            EndGroup();
            return res;
        }

        private bool ArrowStepButton(string glyph, float size)
        {
            return Button(glyph, new Vec2(size, 0f), ButtonFlags.PressedOnClick | ButtonFlags.Repeat);
        }

        private static double RoundStep(double v, int decimals, bool isInt) => isInt ? Math.Round(v) : Math.Round(v, Math.Max(0, Math.Min(10, decimals)));

        public static string FormatNumber(double v, int decimals)
        {
            if (decimals <= 0) return Math.Round(v).ToString("0", CultureInfo.InvariantCulture);
            return v.ToString("F" + Math.Min(10, decimals), CultureInfo.InvariantCulture);
        }

        public static bool TryParseNumber(string s, out double v)
        {
            return double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        internal static bool NumericFilter(char c) => (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '+' || c == 'e' || c == 'E';

        // ================================================================================================ combo

        /// <summary>ImGui's BeginCombo: a frame with the preview text and an arrow button; returns true while its list is open.</summary>
        public bool BeginCombo(string label, string preview, float width = -1f, int popupMaxItems = 8)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var labelSize = CalcTextSize(text);
            var w = width >= 0f ? width : ConsumeItemWidth();
            var arrowSize = FrameHeight();
            var pos = _current.CursorPos;
            var bb = new RectF(pos.X, pos.Y, pos.X + w, pos.Y + FrameHeight());
            var total = new RectF(bb.X0, bb.Y0, bb.X1 + (labelSize.X > 0f ? Style.ItemInnerSpacing.X + labelSize.X : 0f), bb.Y1);
            ItemSize(total.Size, Style.FramePadding.Y);
            if (!ItemAdd(bb, id)) return false;
            var popupId = "##combo" + id.ToString(CultureInfo.InvariantCulture);
            var open = IsPopupOpen(popupId);
            var pressed = ButtonBehavior(bb, id, out var hovered, out _);
            if (pressed && !open)
            {
                OpenPopup(popupId);
                open = true;
            }
            else if (pressed)
            {
                CloseAllPopups();
                open = false;
            }

            var valueX2 = Math.Max(bb.X0, bb.X1 - arrowSize);
            var dl = _current.Dl;
            dl.AddRectFilled(new RectF(bb.X0, bb.Y0, valueX2, bb.Y1), GetColor(hovered ? StyleCol.FrameBgHovered : StyleCol.FrameBg), Style.FrameRounding, w <= arrowSize ? Corners.All : Corners.TopLeft | Corners.BottomLeft);
            dl.AddRectFilled(new RectF(valueX2, bb.Y0, bb.X1, bb.Y1), GetColor(open || hovered ? StyleCol.ButtonHovered : StyleCol.Button), Style.FrameRounding, w <= arrowSize ? Corners.All : Corners.TopRight | Corners.BottomRight);
            if (valueX2 + arrowSize - Style.FramePadding.X <= bb.X1)
                RenderArrow(dl, new Vec2(valueX2 + Style.FramePadding.Y, bb.Y0 + Style.FramePadding.Y), GetColor(StyleCol.Text), Dir.Down);
            if (!string.IsNullOrEmpty(preview))
                RenderTextClipped(new RectF(bb.X0 + Style.FramePadding.X, bb.Y0 + Style.FramePadding.Y, valueX2, bb.Y1), preview, new Vec2(0f, 0f), GetColor(StyleCol.Text), new RectF(bb.X0, bb.Y0, valueX2, bb.Y1));
            if (labelSize.X > 0f) RenderText(new Vec2(bb.X1 + Style.ItemInnerSpacing.X, bb.Y0 + Style.FramePadding.Y), text, GetColor(StyleCol.Text));
            if (!open) return false;

            var maxH = (FontSize + Style.ItemSpacing.Y) * popupMaxItems - Style.ItemSpacing.Y + Style.WindowPadding.Y * 2f;
            return BeginPopup(popupId, new Vec2(bb.X0, bb.Y1), bb.Width, maxH);
        }

        public void EndCombo() => EndPopup();

        /// <summary>A highlighted row (ImGui's Selectable). In a popup, pressing it closes the popup.</summary>
        public bool Selectable(string label, bool selected, bool closePopup = true, float width = 0f, bool spanAllWidth = true)
        {
            var id = GetId(label);
            var text = LabelText(label);
            var labelSize = CalcTextSize(text);
            var pos = _current.CursorPos;
            var w = spanAllWidth ? Math.Max(labelSize.X, GetContentRegionAvail().X) : labelSize.X;
            if (width > 0f) w = width;
            var size = new Vec2(w, labelSize.Y);
            ItemSize(size);
            // The hit box covers half the item spacing around the row, so rows touch.
            var spacingL = (float)Math.Floor(Style.ItemSpacing.X * 0.5f);
            var spacingU = (float)Math.Floor(Style.ItemSpacing.Y * 0.5f);
            var bb = new RectF(pos.X - spacingL, pos.Y - spacingU, pos.X + w + (Style.ItemSpacing.X - spacingL), pos.Y + size.Y + (Style.ItemSpacing.Y - spacingU));
            if (!ItemAdd(bb, id)) return false;
            var pressed = ButtonBehavior(bb, id, out var hovered, out var held);
            if (hovered || selected)
            {
                var col = GetColor(held && hovered ? StyleCol.HeaderActive : hovered ? StyleCol.HeaderHovered : StyleCol.Header);
                RenderFrame(bb, col, false, 0f);
            }
            RenderTextClipped(new RectF(pos.X, pos.Y, pos.X + w, pos.Y + size.Y), text, Vec2.Zero, GetColor(StyleCol.Text), bb);
            if (pressed && closePopup && _beginPopupStack.Count > 0) CloseCurrentPopup();
            return pressed;
        }

        /// <summary>ReShade's combo_with_buttons: a combo, then "&lt;" "&gt;" buttons that step through the items (wrapping), then the label.</summary>
        public bool ComboWithButtons(string label, IList<string> items, ref int index, string previewIfNone = null)
        {
            var text = LabelText(label);
            var buttonSize = FrameHeight();
            var spacing = Style.ItemInnerSpacing.X;
            var itemWidth = ConsumeItemWidth() - 2f * (spacing + buttonSize);
            var res = false;
            BeginGroup();
            PushId(label);
            var preview = index >= 0 && index < items.Count ? items[index] : previewIfNone ?? "";
            if (BeginCombo("##value", preview, Math.Max(1f, itemWidth)))
            {
                for (var i = 0; i < items.Count; i++)
                {
                    PushId(i);
                    if (Selectable(items[i], i == index))
                    {
                        index = i;
                        res = true;
                        MarkItemEdited(LastItemId);
                    }
                    PopId();
                }
                EndCombo();
            }
            BeginDisabled(items.Count == 0);
            SameLine(0f, spacing);
            if (Button("<", new Vec2(buttonSize, 0f)) && items.Count > 0)
            {
                index = index <= 0 ? items.Count - 1 : index - 1;
                res = true;
                MarkItemEdited(LastItemId);
            }
            SameLine(0f, spacing);
            if (Button(">", new Vec2(buttonSize, 0f)) && items.Count > 0)
            {
                index = index >= items.Count - 1 ? 0 : index + 1;
                res = true;
                MarkItemEdited(LastItemId);
            }
            EndDisabled();
            PopId();
            if (text.Length > 0)
            {
                SameLine(0f, spacing);
                TextUnformatted(text);
            }
            EndGroup();
            return res;
        }

        // ================================================================================================ trees

        public bool TreeNode(string label, TreeNodeFlags flags = TreeNodeFlags.None, string rightText = null)
        {
            var id = GetId(label);
            return TreeNodeBehavior(id, flags, LabelText(label), rightText);
        }

        public bool CollapsingHeader(string label, TreeNodeFlags flags = TreeNodeFlags.None)
        {
            return TreeNode(label, flags | TreeNodeFlags.Framed | TreeNodeFlags.NoTreePushOnOpen);
        }

        public bool TreeNodeIsOpen(string label, bool defaultOpen) => GetBool(GetId(label), defaultOpen);

        public void SetTreeNodeOpen(string label, bool open) => SetBool(GetId(label), open);

        private bool TreeNodeBehavior(uint id, TreeNodeFlags flags, string text, string rightText)
        {
            var w = _current;
            var framed = (flags & TreeNodeFlags.Framed) != 0;
            var padding = framed ? Style.FramePadding : new Vec2(Style.FramePadding.X, Math.Min(w.CurrLineTextBaseOffset, Style.FramePadding.Y));
            var labelSize = CalcTextSize(text);
            var textOffsetX = FontSize + (framed ? padding.X * 3f : padding.X * 2f);
            var textOffsetY = Math.Max(padding.Y, w.CurrLineTextBaseOffset);
            var textWidth = FontSize + labelSize.X + padding.X * 2f;
            var frameHeight = Math.Max(Math.Min(w.CurrLineHeight, FontSize + Style.FramePadding.Y * 2f), labelSize.Y + padding.Y * 2f);
            var pos = w.CursorPos;
            var frame = new RectF(pos.X, pos.Y, w.WorkRect.X1, pos.Y + frameHeight);
            if (framed)
            {
                frame.X0 = w.WorkRect.X0 + w.Indent - (float)Math.Floor(w.Padding.X * 0.5f - 1f);
                frame.X1 += (float)Math.Floor(w.Padding.X * 0.5f);
            }
            var centerOffset = 0f;
            if ((flags & TreeNodeFlags.CenterLabel) != 0)
            {
                var itemW = CalcItemWidth();
                centerOffset = Math.Max(0f, (float)Math.Floor((itemW - labelSize.X - FontSize) * 0.5f) - padding.X);
            }
            var textPos = new Vec2(pos.X + textOffsetX + centerOffset, pos.Y + textOffsetY);
            ItemSize(new Vec2(textWidth + centerOffset, frameHeight), padding.Y);

            var interact = frame;
            if (!framed && (flags & TreeNodeFlags.SpanAvailWidth) == 0)
                interact.X1 = pos.X + centerOffset + textWidth + (labelSize.X > 0f ? Style.ItemSpacing.X * 2f : 0f);

            var isOpen = GetBool(id, (flags & TreeNodeFlags.DefaultOpen) != 0);
            if (_nextItemOpen.HasValue)
            {
                isOpen = _nextItemOpen.Value;
                SetBool(id, isOpen);
                _nextItemOpen = null;
            }

            if (!ItemAdd(interact, id))
            {
                if (isOpen && (flags & TreeNodeFlags.NoTreePushOnOpen) == 0) TreePushRaw(id);
                return isOpen;
            }
            var pressed = ButtonBehavior(interact, id, out var hovered, out var held);
            if (pressed)
            {
                isOpen = !isOpen;
                SetBool(id, isOpen);
            }

            var dl = w.Dl;
            var textCol = GetColor(StyleCol.Text);
            var selected = (flags & TreeNodeFlags.Selected) != 0;
            if (framed)
            {
                RenderFrame(frame, GetColor(held && hovered ? StyleCol.HeaderActive : hovered ? StyleCol.HeaderHovered : StyleCol.Header));
                RenderArrow(dl, new Vec2(textPos.X - textOffsetX + padding.X, textPos.Y), textCol, isOpen ? Dir.Down : Dir.Right);
            }
            else
            {
                if (hovered || selected)
                    RenderFrame(frame, GetColor(held && hovered ? StyleCol.HeaderActive : hovered ? StyleCol.HeaderHovered : StyleCol.Header), false, 0f);
                RenderArrow(dl, new Vec2(textPos.X - textOffsetX + padding.X, textPos.Y + FontSize * 0.15f), textCol, isOpen ? Dir.Down : Dir.Right, 0.70f);
            }
            RenderText(textPos, text, textCol);
            if (!string.IsNullOrEmpty(rightText))
            {
                var rw = CalcTextSize(rightText).X;
                var rx = frame.X1 - rw - (framed ? padding.X : Style.ItemSpacing.X);
                if (rx > textPos.X + labelSize.X + Style.ItemSpacing.X)
                    RenderText(new Vec2(rx, textPos.Y), rightText, GetColor(StyleCol.TextDisabled));
            }
            if (isOpen && (flags & TreeNodeFlags.NoTreePushOnOpen) == 0) TreePushRaw(id);
            return isOpen;
        }

        private void TreePushRaw(uint id)
        {
            Indent();
            _idStack.Add(id);
        }

        public void TreePop()
        {
            Unindent();
            _idStack.RemoveAt(_idStack.Count - 1);
        }

        // ================================================================================================ colour swatch

        /// <summary>A colour square with a checkerboard under translucent colours (ImGui's ColorButton).</summary>
        public bool ColorButton(string strId, uint col, Vec2 size)
        {
            var id = GetId(strId);
            if (size.X <= 0f) size = new Vec2(FrameHeight(), FrameHeight());
            var pos = _current.CursorPos;
            var bb = new RectF(pos, pos + size);
            ItemSize(size, size.Y >= FrameHeight() ? Style.FramePadding.Y : 0f);
            if (!ItemAdd(bb, id)) return false;
            var pressed = ButtonBehavior(bb, id, out var hovered, out _);
            var dl = _current.Dl;
            if (Col.A(col) < 255)
            {
                var cell = (float)Math.Floor(size.Y * 0.5f);
                for (var y = bb.Y0; y < bb.Y1; y += cell)
                    for (var x = bb.X0; x < bb.X1; x += cell)
                    {
                        var odd = ((int)((x - bb.X0) / cell) + (int)((y - bb.Y0) / cell)) % 2 == 1;
                        dl.PrimRect(x, y, Math.Min(x + cell, bb.X1), Math.Min(y + cell, bb.Y1), GetColor(odd ? Col.Rgba(204, 204, 204) : Col.Rgba(128, 128, 128)));
                    }
            }
            dl.AddRectFilled(bb, GetColor(col), Style.FrameRounding);
            if (hovered) dl.AddRect(bb, GetColor(StyleCol.Border), Style.FrameRounding);
            return pressed;
        }
    }
}
