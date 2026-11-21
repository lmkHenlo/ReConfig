using System;

namespace ReConfig.UI
{
    public enum Dir
    {
        Left,
        Right,
        Up,
        Down,
    }

    /// <summary>Cursor layout and low-level rendering helpers, following Dear ImGui's semantics.</summary>
    public sealed partial class Gui
    {
        public float FrameHeight() => (float)Math.Round(FontSize + Style.FramePadding.Y * 2f);
        public float FrameHeightWithSpacing() => FrameHeight() + Style.ItemSpacing.Y;
        public float TextLineHeight() => FontSize;
        public float TextLineHeightWithSpacing() => FontSize + Style.ItemSpacing.Y;

        /// <summary>Advances the cursor past an item of <paramref name="size"/> (ImGui's ItemSize).</summary>
        public void ItemSize(Vec2 size, float textBaselineY = -1f)
        {
            var w = _current;
            var offsetToMatchBaseline = textBaselineY >= 0f ? Math.Max(0f, w.CurrLineTextBaseOffset - textBaselineY) : 0f;
            var lineY1 = w.IsSameLine ? w.CursorPosPrevLine.Y : w.CursorPos.Y;
            var lineHeight = Math.Max(w.CurrLineHeight, w.CursorPos.Y - lineY1 + size.Y + offsetToMatchBaseline);

            w.CursorPosPrevLine = new Vec2(w.CursorPos.X + size.X, lineY1);
            w.CursorPos = new Vec2((float)Math.Round(w.Rect.X0 + w.Padding.X + w.Indent), (float)Math.Round(lineY1 + lineHeight + Style.ItemSpacing.Y));
            w.CursorMaxPos = new Vec2(Math.Max(w.CursorMaxPos.X, w.CursorPosPrevLine.X), Math.Max(w.CursorMaxPos.Y, w.CursorPos.Y - Style.ItemSpacing.Y));

            w.PrevLineHeight = lineHeight;
            w.PrevLineTextBaseOffset = Math.Max(w.CurrLineTextBaseOffset, textBaselineY);
            w.CurrLineHeight = 0f;
            w.CurrLineTextBaseOffset = 0f;
            w.IsSameLine = false;
        }

        /// <summary>
        /// Puts the next item on the same line: <paramref name="offsetFromStartX"/> &gt; 0 places it at that x from
        /// the window's left edge; otherwise after the previous item plus <paramref name="spacing"/> (default ItemSpacing.x).
        /// </summary>
        public void SameLine(float offsetFromStartX = 0f, float spacing = -1f)
        {
            var w = _current;
            if (offsetFromStartX != 0f)
            {
                if (spacing < 0f) spacing = 0f;
                w.CursorPos = new Vec2(w.Rect.X0 + offsetFromStartX + spacing, w.CursorPosPrevLine.Y);
            }
            else
            {
                if (spacing < 0f) spacing = Style.ItemSpacing.X;
                w.CursorPos = new Vec2(w.CursorPosPrevLine.X + spacing, w.CursorPosPrevLine.Y);
            }
            w.CurrLineHeight = w.PrevLineHeight;
            w.CurrLineTextBaseOffset = w.PrevLineTextBaseOffset;
            w.IsSameLine = true;
        }

        public void NewLine()
        {
            var w = _current;
            if (w.CurrLineHeight > 0f) ItemSize(Vec2.Zero);
            else ItemSize(new Vec2(0f, FontSize));
        }

        public void Spacing() => ItemSize(Vec2.Zero);

        public void Dummy(Vec2 size)
        {
            var bb = RectF.FromSize(_current.CursorPos.X, _current.CursorPos.Y, size.X, size.Y);
            ItemSize(size);
            ItemAdd(bb, 0);
        }

        public void Indent(float w = 0f) => _current.Indent += w > 0f ? w : Style.IndentSpacing;

        public void Unindent(float w = 0f)
        {
            _current.Indent -= w > 0f ? w : Style.IndentSpacing;
            _current.CursorPos.X = (float)Math.Round(_current.Rect.X0 + _current.Padding.X + _current.Indent);
        }

        public Vec2 GetCursorScreenPos() => _current.CursorPos;

        public void SetCursorScreenPos(Vec2 p)
        {
            _current.CursorPos = p;
            _current.CursorMaxPos = new Vec2(Math.Max(_current.CursorMaxPos.X, p.X), Math.Max(_current.CursorMaxPos.Y, p.Y));
            _current.IsSameLine = false;
        }

        /// <summary>Cursor x relative to the window's left edge (for SameLine offsets).</summary>
        public float GetCursorPosX() => _current.CursorPos.X - _current.Rect.X0;

        public RectF GetWindowRect() => _current.Rect;

        /// <summary>Right edge of the content region, relative to the window's left edge (for right-aligned text).</summary>
        public float GetContentRegionMaxX() => _current.WorkRect.X1 - _current.Rect.X0;

        public float GetWindowWidth() => _current.Rect.Width;

        public Vec2 GetContentRegionAvail()
        {
            var w = _current;
            // As in ImGui, the region is the window's visible height, moving with the scroll. (Adding the scroll range
            // here fed back on itself: once a window overflowed, items sized to fill it kept it overflowing.)
            return new Vec2(w.WorkRect.X1 - w.CursorPos.X, w.WorkRect.Y1 - w.ScrollY - w.CursorPos.Y);
        }

        /// <summary>Width of the next item: SetNextItemWidth, the pushed width, or 65 % of the window (ImGui's default).</summary>
        public float CalcItemWidth()
        {
            var w = _current;
            float width;
            if (!float.IsNaN(_nextItemWidth)) width = _nextItemWidth;
            else if (w.ItemWidthStack.Count > 0) width = w.ItemWidthStack[w.ItemWidthStack.Count - 1];
            else width = w.ItemWidthDefault;
            if (width < 0f) width = Math.Max(1f, GetContentRegionAvail().X + width);
            return (float)Math.Floor(width);
        }

        private float ConsumeItemWidth()
        {
            var width = CalcItemWidth();
            _nextItemWidth = float.NaN;
            return width;
        }

        public void SetNextItemWidth(float width) => _nextItemWidth = width;
        public void PushItemWidth(float width) => _current.ItemWidthStack.Add(width == 0f ? _current.ItemWidthDefault : width);
        public void PopItemWidth() => _current.ItemWidthStack.RemoveAt(_current.ItemWidthStack.Count - 1);

        /// <summary>Text wrap position: 0 = right edge of the content region; &gt; 0 = that width from the cursor.</summary>
        public void PushTextWrapPos(float wrapWidth = 0f) => _current.TextWrapPosStack.Add(wrapWidth);
        public void PopTextWrapPos() => _current.TextWrapPosStack.RemoveAt(_current.TextWrapPosStack.Count - 1);

        private float CurrentWrapWidth()
        {
            var w = _current;
            if (w.TextWrapPosStack.Count == 0) return 0f;
            var v = w.TextWrapPosStack[w.TextWrapPosStack.Count - 1];
            if (v < 0f) return 0f;
            if (v == 0f) return Math.Max(1f, w.WorkRect.X1 - w.CursorPos.X);
            return v;
        }

        /// <summary>Lines up following text with framed widgets on the same line.</summary>
        public void AlignTextToFramePadding()
        {
            var w = _current;
            w.CurrLineHeight = Math.Max(w.CurrLineHeight, FontSize + Style.FramePadding.Y * 2f);
            w.CurrLineTextBaseOffset = Math.Max(w.CurrLineTextBaseOffset, Style.FramePadding.Y);
        }

        public void SetNextItemOpen(bool open) => _nextItemOpen = open;

        public void BeginGroup()
        {
            var w = _current;
            w.GroupStack.Add(new GroupData
            {
                BackupCursorPos = w.CursorPos,
                BackupCursorMaxPos = w.CursorMaxPos,
                BackupIndent = w.Indent,
                BackupCurrLineHeight = w.CurrLineHeight,
                BackupCurrLineTextBaseOffset = w.CurrLineTextBaseOffset,
            });
            w.Indent = w.CursorPos.X - w.Rect.X0 - w.Padding.X;
            w.CursorMaxPos = w.CursorPos;
            w.CurrLineHeight = 0f;
        }

        /// <summary>Ends a group. Returns the group's state: hovered, active, deactivated, edited (like ImGui's LastItem).</summary>
        public GroupResult EndGroup()
        {
            var w = _current;
            var g = w.GroupStack[w.GroupStack.Count - 1];
            w.GroupStack.RemoveAt(w.GroupStack.Count - 1);
            var bb = new RectF(g.BackupCursorPos, new Vec2(Math.Max(w.CursorMaxPos.X, g.BackupCursorPos.X), Math.Max(w.CursorMaxPos.Y, g.BackupCursorPos.Y)));
            w.CursorPos = g.BackupCursorPos;
            w.CursorMaxPos = new Vec2(Math.Max(g.BackupCursorMaxPos.X, w.CursorMaxPos.X), Math.Max(g.BackupCursorMaxPos.Y, w.CursorMaxPos.Y));
            w.Indent = g.BackupIndent;
            w.CurrLineHeight = g.BackupCurrLineHeight;
            w.CurrLineTextBaseOffset = Math.Max(g.BackupCurrLineTextBaseOffset, w.PrevLineTextBaseOffset);
            w.IsSameLine = false;
            ItemSize(bb.Size);
            LastItemId = 0;
            LastItemRect = bb;
            _lastItemHoveredRaw = ItemHoveredRaw(bb);
            _lastItemHovered = g.Hovered;
            _lastItemEdited = g.Edited;
            // Groups nested in this one see what happened inside.
            foreach (var outer in w.GroupStack)
            {
                outer.Hovered |= g.Hovered;
                outer.Active |= g.Active;
                outer.Deactivated |= g.Deactivated;
                outer.Edited |= g.Edited;
                outer.ActivatedThisFrame |= g.ActivatedThisFrame;
            }
            return new GroupResult { Hovered = g.Hovered, Active = g.Active, Deactivated = g.Deactivated, Edited = g.Edited, Activated = g.ActivatedThisFrame, Rect = bb };
        }

        // ================================================================================================ text

        public Vec2 CalcTextSize(string text, bool hideAfterDoubleHash = false, float wrapWidth = 0f)
        {
            if (string.IsNullOrEmpty(text)) return new Vec2(0f, FontSize);
            var end = text.Length;
            if (hideAfterDoubleHash)
            {
                var h = text.IndexOf("##", StringComparison.Ordinal);
                if (h >= 0) end = h;
            }
            if (wrapWidth <= 0f)
            {
                var lines = 1;
                var trailingEmpty = false;
                for (var i = 0; i < end; i++)
                {
                    if (text[i] == '\n')
                    {
                        lines++;
                        trailingEmpty = true;
                    }
                    else if (text[i] != '\r')
                    {
                        trailingEmpty = false;
                    }
                }
                if (trailingEmpty) lines--;
                return new Vec2((float)Math.Ceiling(Font.CalcTextWidth(text, 0, end)), Math.Max(1, lines) * FontSize);
            }
            // Wrapped: count lines the way DrawList.AddText lays them out.
            var maxW = 0f;
            var count = 0;
            var lineStart = 0;
            while (lineStart <= end)
            {
                var hardEnd = text.IndexOf('\n', lineStart, end - lineStart);
                if (hardEnd < 0) hardEnd = end;
                var s = lineStart;
                do
                {
                    var lineEnd = Font.WrapPosition(text, s, hardEnd, wrapWidth);
                    if (s == hardEnd) lineEnd = hardEnd;
                    maxW = Math.Max(maxW, Font.CalcTextWidth(text, s, TrimRight(text, s, lineEnd)));
                    count++;
                    s = Fonts.Font.SkipBlanks(text, lineEnd, hardEnd);
                }
                while (s < hardEnd);
                if (hardEnd == end) break;
                lineStart = hardEnd + 1;
            }
            return new Vec2((float)Math.Ceiling(maxW), count * FontSize);
        }

        private static int TrimRight(string text, int start, int end)
        {
            while (end > start && (text[end - 1] == ' ' || text[end - 1] == '\t')) end--;
            return end;
        }

        internal void RenderText(Vec2 pos, string text, uint col, int start = 0, int end = -1, float wrapWidth = 0f)
        {
            _current.Dl.AddText(Font, pos, col, text, start, end, wrapWidth);
        }

        /// <summary>Text inside <paramref name="bb"/> with alignment (0..1), clipped to the box.</summary>
        internal void RenderTextClipped(RectF bb, string text, Vec2 align, uint col, RectF? clip = null)
        {
            var end = text.IndexOf("##", StringComparison.Ordinal);
            if (end < 0) end = text.Length;
            if (end == 0) return;
            var size = new Vec2(Font.CalcTextWidth(text, 0, end), FontSize);
            var pos = bb.Min;
            if (align.X > 0f) pos.X = Math.Max(pos.X, pos.X + (bb.Width - size.X) * align.X);
            if (align.Y > 0f) pos.Y = Math.Max(pos.Y, pos.Y + (bb.Height - size.Y) * align.Y);
            var c = clip ?? bb;
            var needClip = pos.X + size.X > c.X1 || pos.Y + size.Y > c.Y1 || pos.X < c.X0;
            if (needClip) _current.Dl.PushClipRect(c);
            _current.Dl.AddText(Font, pos, col, text, 0, end);
            if (needClip) _current.Dl.PopClipRect();
        }

        internal void RenderFrame(RectF bb, uint col, bool border = false, float rounding = -1f)
        {
            if (rounding < 0f) rounding = Style.FrameRounding;
            _current.Dl.AddRectFilled(bb, col, rounding);
        }

        /// <summary>ImGui's RenderArrow: a filled triangle in a FontSize box at <paramref name="pos"/>.</summary>
        internal void RenderArrow(DrawList dl, Vec2 pos, uint col, Dir dir, float scale = 1f)
        {
            var h = FontSize;
            var r = h * 0.40f * scale;
            var center = pos + new Vec2(h * 0.50f, h * 0.50f * scale);
            Vec2 a, b, c;
            switch (dir)
            {
                case Dir.Up:
                case Dir.Down:
                    if (dir == Dir.Up) r = -r;
                    a = new Vec2(0f, 0.750f) * r;
                    b = new Vec2(-0.866f, -0.750f) * r;
                    c = new Vec2(0.866f, -0.750f) * r;
                    break;
                default:
                    if (dir == Dir.Left) r = -r;
                    a = new Vec2(0.750f, 0f) * r;
                    b = new Vec2(-0.750f, 0.866f) * r;
                    c = new Vec2(-0.750f, -0.866f) * r;
                    break;
            }
            // a, b, c run clockwise on screen for every direction, which the anti-aliasing fringe relies on.
            dl.AddTriangleFilled(center + a, center + b, center + c, col);
        }

        /// <summary>ImGui's RenderCheckMark.</summary>
        internal void RenderCheckMark(DrawList dl, Vec2 pos, uint col, float sz)
        {
            var thickness = Math.Max(sz / 5f, 1f);
            sz -= thickness * 0.5f;
            pos += new Vec2(thickness * 0.25f, thickness * 0.25f);
            var third = sz / 3f;
            var bx = pos.X + third;
            var by = pos.Y + sz - third * 0.5f;
            dl.PathLineTo(new Vec2(bx - third, by - third));
            dl.PathLineTo(new Vec2(bx, by));
            dl.PathLineTo(new Vec2(bx + third * 2f, by - third * 2f));
            dl.PathStroke(col, false, thickness);
        }

        internal void RenderBullet(DrawList dl, Vec2 pos, uint col)
        {
            dl.AddCircleFilled(pos, FontSize * 0.20f, col, FontSize < 22 ? 8 : FontSize < 40 ? 12 : 0);
        }
    }

    public struct GroupResult
    {
        public bool Hovered;
        public bool Active;
        /// <summary>An item in the group stopped being active this frame (mouse released, text committed).</summary>
        public bool Deactivated;
        /// <summary>A value changed this frame.</summary>
        public bool Edited;
        public bool Activated;
        public RectF Rect;
    }
}
