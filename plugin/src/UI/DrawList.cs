using System;
using System.Collections.Generic;
using ReConfig.UI.Fonts;

namespace ReConfig.UI
{
    public struct DrawVert
    {
        public float X, Y, U, V;
        public uint Col;
    }

    public struct DrawCmd
    {
        public RectF Clip;
        public int IdxOffset;
        public int IdxCount;
    }

    [Flags]
    public enum Corners
    {
        None = 0,
        TopLeft = 1,
        TopRight = 2,
        BottomLeft = 4,
        BottomRight = 8,
        Top = TopLeft | TopRight,
        Bottom = BottomLeft | BottomRight,
        All = 15,
    }

    /// <summary>
    /// Triangles to draw, with clip rectangles, built the way Dear ImGui's ImDrawList builds them: solid shapes use
    /// the atlas' white texel, anti-aliasing is a 1 px fringe fading to transparent, text is quads from the atlas.
    /// </summary>
    public sealed class DrawList
    {
        public DrawVert[] Vtx = new DrawVert[1024];
        public int VtxCount;
        public int[] Idx = new int[2048];
        public int IdxCount;
        public readonly List<DrawCmd> Cmds = new List<DrawCmd>();

        private readonly List<RectF> _clipStack = new List<RectF>();
        private readonly List<Vec2> _path = new List<Vec2>(64);
        private Vec2[] _tmpNormals = new Vec2[64];
        private Vec2[] _tmpPoints = new Vec2[256];
        private FontAtlas _atlas;
        private float _whiteU, _whiteV;
        private const float AaSize = 1f;

        public RectF CurrentClip { get; private set; }

        public void Reset(FontAtlas atlas, RectF screen)
        {
            _atlas = atlas;
            _whiteU = atlas.WhiteU;
            _whiteV = atlas.WhiteV;
            VtxCount = 0;
            IdxCount = 0;
            Cmds.Clear();
            _clipStack.Clear();
            _path.Clear();
            CurrentClip = screen;
            Cmds.Add(new DrawCmd { Clip = screen, IdxOffset = 0, IdxCount = 0 });
        }

        public void PushClipRect(RectF r, bool intersect = true)
        {
            _clipStack.Add(CurrentClip);
            SetClip(intersect ? CurrentClip.Intersect(r) : r);
        }

        public void PopClipRect()
        {
            var r = _clipStack[_clipStack.Count - 1];
            _clipStack.RemoveAt(_clipStack.Count - 1);
            SetClip(r);
        }

        private void SetClip(RectF r)
        {
            CurrentClip = r;
            var last = Cmds[Cmds.Count - 1];
            if (last.IdxCount == 0)
            {
                last.Clip = r;
                Cmds[Cmds.Count - 1] = last;
            }
            else
            {
                Cmds.Add(new DrawCmd { Clip = r, IdxOffset = IdxCount, IdxCount = 0 });
            }
        }

        private void Reserve(int vtx, int idx)
        {
            if (VtxCount + vtx > Vtx.Length) Array.Resize(ref Vtx, Math.Max(Vtx.Length * 2, VtxCount + vtx));
            if (IdxCount + idx > Idx.Length) Array.Resize(ref Idx, Math.Max(Idx.Length * 2, IdxCount + idx));
            var last = Cmds[Cmds.Count - 1];
            last.IdxCount += idx;
            Cmds[Cmds.Count - 1] = last;
        }

        private void V(float x, float y, float u, float v, uint col)
        {
            ref var vt = ref Vtx[VtxCount++];
            vt.X = x;
            vt.Y = y;
            vt.U = u;
            vt.V = v;
            vt.Col = col;
        }

        private void I(int a, int b, int c)
        {
            Idx[IdxCount++] = a;
            Idx[IdxCount++] = b;
            Idx[IdxCount++] = c;
        }

        // ------------------------------------------------------------------------------------------------ rects

        public void PrimRect(float x0, float y0, float x1, float y1, uint col)
        {
            if ((col >> 24) == 0 || x1 <= x0 || y1 <= y0) return;
            if (!CurrentClip.Overlaps(new RectF(x0, y0, x1, y1))) return;
            Reserve(4, 6);
            var b = VtxCount;
            V(x0, y0, _whiteU, _whiteV, col);
            V(x1, y0, _whiteU, _whiteV, col);
            V(x1, y1, _whiteU, _whiteV, col);
            V(x0, y1, _whiteU, _whiteV, col);
            I(b, b + 1, b + 2);
            I(b, b + 2, b + 3);
        }

        public void PrimRectUV(float x0, float y0, float x1, float y1, float u0, float v0, float u1, float v1, uint col)
        {
            Reserve(4, 6);
            var b = VtxCount;
            V(x0, y0, u0, v0, col);
            V(x1, y0, u1, v0, col);
            V(x1, y1, u1, v1, col);
            V(x0, y1, u0, v1, col);
            I(b, b + 1, b + 2);
            I(b, b + 2, b + 3);
        }

        public void AddRectFilled(RectF r, uint col, float rounding = 0f, Corners corners = Corners.All)
        {
            if ((col >> 24) == 0) return;
            if (rounding <= 0.5f || corners == Corners.None)
            {
                PrimRect(r.X0, r.Y0, r.X1, r.Y1, col);
                return;
            }
            PathRect(r.Min, r.Max, rounding, corners);
            PathFillConvex(col);
        }

        /// <summary>A 1 px (or thicker) outline inside the rectangle, like ImGui's AddRect with the +0.5 offsets.</summary>
        public void AddRect(RectF r, uint col, float rounding = 0f, float thickness = 1f, Corners corners = Corners.All)
        {
            if ((col >> 24) == 0) return;
            if (rounding <= 0.5f)
            {
                var t = Math.Max(1f, (float)Math.Round(thickness));
                PrimRect(r.X0, r.Y0, r.X1, r.Y0 + t, col);
                PrimRect(r.X0, r.Y1 - t, r.X1, r.Y1, col);
                PrimRect(r.X0, r.Y0 + t, r.X0 + t, r.Y1 - t, col);
                PrimRect(r.X1 - t, r.Y0 + t, r.X1, r.Y1 - t, col);
                return;
            }
            PathRect(new Vec2(r.X0 + 0.5f, r.Y0 + 0.5f), new Vec2(r.X1 - 0.5f, r.Y1 - 0.5f), rounding, corners);
            PathStroke(col, true, thickness);
        }

        public void AddLine(Vec2 a, Vec2 b, uint col, float thickness = 1f)
        {
            if ((col >> 24) == 0) return;
            _path.Add(a + new Vec2(0.5f, 0.5f));
            _path.Add(b + new Vec2(0.5f, 0.5f));
            PathStroke(col, false, thickness);
        }

        public void AddTriangleFilled(Vec2 a, Vec2 b, Vec2 c, uint col)
        {
            if ((col >> 24) == 0) return;
            _path.Add(a);
            _path.Add(b);
            _path.Add(c);
            PathFillConvex(col);
        }

        public void AddCircleFilled(Vec2 center, float radius, uint col, int segments = 0)
        {
            if ((col >> 24) == 0 || radius < 0.5f) return;
            if (segments <= 0) segments = Math.Max(8, Math.Min(64, (int)(radius * 1.5f) + 6));
            PathArcTo(center, radius, 0f, (float)(Math.PI * 2.0) * (segments - 1f) / segments, segments - 1);
            PathFillConvex(col);
        }

        // ------------------------------------------------------------------------------------------------ paths

        public void PathLineTo(Vec2 p) => _path.Add(p);

        public void PathClear() => _path.Clear();

        public void PathArcTo(Vec2 c, float radius, float aMin, float aMax, int segments)
        {
            if (radius < 0.5f)
            {
                _path.Add(c);
                return;
            }
            for (var i = 0; i <= segments; i++)
            {
                var a = aMin + (float)i / segments * (aMax - aMin);
                _path.Add(new Vec2(c.X + (float)Math.Cos(a) * radius, c.Y + (float)Math.Sin(a) * radius));
            }
        }

        /// <summary>ImGui's PathArcToFast: angles in twelfths of a circle (0 = +X, 3 = +Y/down).</summary>
        public void PathArcToFast(Vec2 c, float radius, int aMinOf12, int aMaxOf12)
        {
            if (radius < 0.5f)
            {
                _path.Add(c);
                return;
            }
            var steps = Math.Max(2, Math.Min(12, (int)(radius * 0.6f) + 2)) * Math.Max(1, aMaxOf12 - aMinOf12) / 3;
            PathArcTo(c, radius, aMinOf12 * (float)Math.PI / 6f, aMaxOf12 * (float)Math.PI / 6f, Math.Max(1, steps));
        }

        public void PathRect(Vec2 a, Vec2 b, float rounding, Corners corners)
        {
            var w = b.X - a.X;
            var h = b.Y - a.Y;
            rounding = Math.Min(rounding, Math.Abs(w) * (((corners & Corners.Top) == Corners.Top || (corners & Corners.Bottom) == Corners.Bottom) ? 0.5f : 1f) - 1f);
            rounding = Math.Min(rounding, Math.Abs(h) * (((corners & (Corners.TopLeft | Corners.BottomLeft)) == (Corners.TopLeft | Corners.BottomLeft) || (corners & (Corners.TopRight | Corners.BottomRight)) == (Corners.TopRight | Corners.BottomRight)) ? 0.5f : 1f) - 1f);
            if (rounding <= 0.5f || corners == Corners.None)
            {
                _path.Add(a);
                _path.Add(new Vec2(b.X, a.Y));
                _path.Add(b);
                _path.Add(new Vec2(a.X, b.Y));
                return;
            }
            var rtl = (corners & Corners.TopLeft) != 0 ? rounding : 0f;
            var rtr = (corners & Corners.TopRight) != 0 ? rounding : 0f;
            var rbr = (corners & Corners.BottomRight) != 0 ? rounding : 0f;
            var rbl = (corners & Corners.BottomLeft) != 0 ? rounding : 0f;
            PathArcToFast(new Vec2(a.X + rtl, a.Y + rtl), rtl, 6, 9);
            PathArcToFast(new Vec2(b.X - rtr, a.Y + rtr), rtr, 9, 12);
            PathArcToFast(new Vec2(b.X - rbr, b.Y - rbr), rbr, 0, 3);
            PathArcToFast(new Vec2(a.X + rbl, b.Y - rbl), rbl, 3, 6);
        }

        public void PathFillConvex(uint col)
        {
            AddConvexPolyFilled(_path, col);
            _path.Clear();
        }

        public void PathStroke(uint col, bool closed, float thickness)
        {
            AddPolyline(_path, col, closed, thickness);
            _path.Clear();
        }

        private static void FixNormal(ref float x, ref float y)
        {
            var d2 = x * x + y * y;
            if (d2 > 0.000001f)
            {
                var inv = 1f / d2;
                if (inv > 100f) inv = 100f;
                x *= inv;
                y *= inv;
            }
        }

        private void EnsureTemp(int normals, int points)
        {
            if (_tmpNormals.Length < normals) _tmpNormals = new Vec2[normals * 2];
            if (_tmpPoints.Length < points) _tmpPoints = new Vec2[points * 2];
        }

        /// <summary>Anti-aliased convex fill (ImGui's AddConvexPolyFilled). Points are clockwise on screen.</summary>
        public void AddConvexPolyFilled(List<Vec2> pts, uint col)
        {
            var n = pts.Count;
            if (n < 3 || (col >> 24) == 0) return;
            var colTrans = col & 0x00FFFFFFu;
            EnsureTemp(n, 0);
            Reserve(n * 2, (n - 2) * 3 + n * 6);
            var inner = VtxCount;
            var outer = VtxCount + 1;
            for (var i = 2; i < n; i++) I(inner, inner + ((i - 1) << 1), inner + (i << 1));
            for (int i0 = n - 1, i1 = 0; i1 < n; i0 = i1++)
            {
                var dx = pts[i1].X - pts[i0].X;
                var dy = pts[i1].Y - pts[i0].Y;
                var d2 = dx * dx + dy * dy;
                if (d2 > 0f)
                {
                    var inv = 1f / (float)Math.Sqrt(d2);
                    dx *= inv;
                    dy *= inv;
                }
                _tmpNormals[i0] = new Vec2(dy, -dx);
            }
            for (int i0 = n - 1, i1 = 0; i1 < n; i0 = i1++)
            {
                var n0 = _tmpNormals[i0];
                var n1 = _tmpNormals[i1];
                var dmx = (n0.X + n1.X) * 0.5f;
                var dmy = (n0.Y + n1.Y) * 0.5f;
                FixNormal(ref dmx, ref dmy);
                dmx *= AaSize * 0.5f;
                dmy *= AaSize * 0.5f;
                V(pts[i1].X - dmx, pts[i1].Y - dmy, _whiteU, _whiteV, col);
                V(pts[i1].X + dmx, pts[i1].Y + dmy, _whiteU, _whiteV, colTrans);
                I(inner + (i1 << 1), inner + (i0 << 1), outer + (i0 << 1));
                I(outer + (i0 << 1), outer + (i1 << 1), inner + (i1 << 1));
            }
        }

        /// <summary>Anti-aliased polyline (ImGui's AddPolyline without textured lines).</summary>
        public void AddPolyline(List<Vec2> pts, uint col, bool closed, float thickness)
        {
            var n = pts.Count;
            if (n < 2 || (col >> 24) == 0) return;
            var count = closed ? n : n - 1;
            var thick = thickness > AaSize;
            var colTrans = col & 0x00FFFFFFu;
            thickness = Math.Max(thickness, 1f);
            EnsureTemp(n, n * 4);
            Reserve(thick ? n * 4 : n * 3, thick ? count * 18 : count * 12);

            for (var i1 = 0; i1 < count; i1++)
            {
                var i2 = i1 + 1 == n ? 0 : i1 + 1;
                var dx = pts[i2].X - pts[i1].X;
                var dy = pts[i2].Y - pts[i1].Y;
                var d2 = dx * dx + dy * dy;
                if (d2 > 0f)
                {
                    var inv = 1f / (float)Math.Sqrt(d2);
                    dx *= inv;
                    dy *= inv;
                }
                _tmpNormals[i1] = new Vec2(dy, -dx);
            }
            if (!closed) _tmpNormals[n - 1] = _tmpNormals[n - 2];

            var idx1 = VtxCount;
            if (!thick)
            {
                var half = AaSize;
                if (!closed)
                {
                    _tmpPoints[0] = pts[0] + _tmpNormals[0] * half;
                    _tmpPoints[1] = pts[0] - _tmpNormals[0] * half;
                    _tmpPoints[(n - 1) * 2] = pts[n - 1] + _tmpNormals[n - 1] * half;
                    _tmpPoints[(n - 1) * 2 + 1] = pts[n - 1] - _tmpNormals[n - 1] * half;
                }
                for (var i1 = 0; i1 < count; i1++)
                {
                    var i2 = i1 + 1 == n ? 0 : i1 + 1;
                    var idx2 = i1 + 1 == n ? VtxCount : idx1 + 3;
                    var dmx = (_tmpNormals[i1].X + _tmpNormals[i2].X) * 0.5f;
                    var dmy = (_tmpNormals[i1].Y + _tmpNormals[i2].Y) * 0.5f;
                    FixNormal(ref dmx, ref dmy);
                    dmx *= half;
                    dmy *= half;
                    _tmpPoints[i2 * 2] = new Vec2(pts[i2].X + dmx, pts[i2].Y + dmy);
                    _tmpPoints[i2 * 2 + 1] = new Vec2(pts[i2].X - dmx, pts[i2].Y - dmy);
                    I(idx2, idx1, idx1 + 2);
                    I(idx1 + 2, idx2 + 2, idx2);
                    I(idx2 + 1, idx1 + 1, idx1);
                    I(idx1, idx2, idx2 + 1);
                    idx1 = idx2;
                }
                for (var i = 0; i < n; i++)
                {
                    V(pts[i].X, pts[i].Y, _whiteU, _whiteV, col);
                    V(_tmpPoints[i * 2].X, _tmpPoints[i * 2].Y, _whiteU, _whiteV, colTrans);
                    V(_tmpPoints[i * 2 + 1].X, _tmpPoints[i * 2 + 1].Y, _whiteU, _whiteV, colTrans);
                }
            }
            else
            {
                var halfInner = (thickness - AaSize) * 0.5f;
                if (!closed)
                {
                    var l = n - 1;
                    _tmpPoints[0] = pts[0] + _tmpNormals[0] * (halfInner + AaSize);
                    _tmpPoints[1] = pts[0] + _tmpNormals[0] * halfInner;
                    _tmpPoints[2] = pts[0] - _tmpNormals[0] * halfInner;
                    _tmpPoints[3] = pts[0] - _tmpNormals[0] * (halfInner + AaSize);
                    _tmpPoints[l * 4] = pts[l] + _tmpNormals[l] * (halfInner + AaSize);
                    _tmpPoints[l * 4 + 1] = pts[l] + _tmpNormals[l] * halfInner;
                    _tmpPoints[l * 4 + 2] = pts[l] - _tmpNormals[l] * halfInner;
                    _tmpPoints[l * 4 + 3] = pts[l] - _tmpNormals[l] * (halfInner + AaSize);
                }
                for (var i1 = 0; i1 < count; i1++)
                {
                    var i2 = i1 + 1 == n ? 0 : i1 + 1;
                    var idx2 = i1 + 1 == n ? VtxCount : idx1 + 4;
                    var dmx = (_tmpNormals[i1].X + _tmpNormals[i2].X) * 0.5f;
                    var dmy = (_tmpNormals[i1].Y + _tmpNormals[i2].Y) * 0.5f;
                    FixNormal(ref dmx, ref dmy);
                    var ox = dmx * (halfInner + AaSize);
                    var oy = dmy * (halfInner + AaSize);
                    var ix = dmx * halfInner;
                    var iy = dmy * halfInner;
                    _tmpPoints[i2 * 4] = new Vec2(pts[i2].X + ox, pts[i2].Y + oy);
                    _tmpPoints[i2 * 4 + 1] = new Vec2(pts[i2].X + ix, pts[i2].Y + iy);
                    _tmpPoints[i2 * 4 + 2] = new Vec2(pts[i2].X - ix, pts[i2].Y - iy);
                    _tmpPoints[i2 * 4 + 3] = new Vec2(pts[i2].X - ox, pts[i2].Y - oy);
                    I(idx2 + 1, idx1 + 1, idx1 + 2);
                    I(idx1 + 2, idx2 + 2, idx2 + 1);
                    I(idx2 + 1, idx1 + 1, idx1);
                    I(idx1, idx2, idx2 + 1);
                    I(idx2 + 2, idx1 + 2, idx1 + 3);
                    I(idx1 + 3, idx2 + 3, idx2 + 2);
                    idx1 = idx2;
                }
                for (var i = 0; i < n; i++)
                {
                    V(_tmpPoints[i * 4].X, _tmpPoints[i * 4].Y, _whiteU, _whiteV, colTrans);
                    V(_tmpPoints[i * 4 + 1].X, _tmpPoints[i * 4 + 1].Y, _whiteU, _whiteV, col);
                    V(_tmpPoints[i * 4 + 2].X, _tmpPoints[i * 4 + 2].Y, _whiteU, _whiteV, col);
                    V(_tmpPoints[i * 4 + 3].X, _tmpPoints[i * 4 + 3].Y, _whiteU, _whiteV, colTrans);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ text

        /// <summary>
        /// Draws text at <paramref name="pos"/> (top-left of the first line). With <paramref name="wrapWidth"/> &gt; 0
        /// lines are word-wrapped like ImGui. Glyphs entirely outside the clip rectangle are skipped.
        /// </summary>
        public void AddText(Font font, Vec2 pos, uint col, string text, int start = 0, int end = -1, float wrapWidth = 0f)
        {
            if (text == null || (col >> 24) == 0) return;
            if (end < 0) end = text.Length;
            var clip = CurrentClip;
            var x = (float)Math.Floor(pos.X);
            var y = (float)Math.Floor(pos.Y);
            var lineH = font.Size;
            var invW = 1f / font.Atlas.Width;
            var lineStart = start;
            while (lineStart <= end)
            {
                var hardEnd = text.IndexOf('\n', lineStart, end - lineStart);
                if (hardEnd < 0) hardEnd = end;
                var s = lineStart;
                do
                {
                    var lineEnd = hardEnd;
                    if (wrapWidth > 0f)
                    {
                        lineEnd = font.WrapPosition(text, s, hardEnd, wrapWidth);
                    }
                    if (y > clip.Y1) return;
                    if (y + lineH >= clip.Y0)
                    {
                        var cx = x;
                        for (var i = s; i < lineEnd; i++)
                        {
                            var c = text[i];
                            if (c == '\r') continue;
                            if (c == '\t')
                            {
                                cx += font.CharAdvance(c);
                                continue;
                            }
                            var g = font.GetGlyph(c);
                            if (g.Visible && cx + g.X0 <= clip.X1 && cx + g.X1 >= clip.X0)
                            {
                                var invH = 1f / font.Atlas.Height;
                                PrimRectUV(cx + g.X0, y + g.Y0, cx + g.X1, y + g.Y1,
                                    g.AtlasX * invW, g.AtlasY * invH, (g.AtlasX + g.AtlasW) * invW, (g.AtlasY + g.AtlasH) * invH, col);
                            }
                            cx += g.AdvanceX;
                            if (cx > clip.X1 && wrapWidth <= 0f) break;
                        }
                    }
                    y += lineH;
                    s = wrapWidth > 0f ? Font.SkipBlanks(text, lineEnd, hardEnd) : hardEnd;
                }
                while (s < hardEnd);
                lineStart = hardEnd + 1;
            }
        }
    }
}
