using System;
using System.Collections.Generic;

namespace ReConfig.UI.Fonts
{
    /// <summary>
    /// Anti-aliased polygon coverage rasterizer (the signed-area accumulation method of font-rs, which gives the
    /// same result as stb_truetype for glyph outlines). Coordinates are in pixels, y down.
    /// </summary>
    internal sealed class Rasterizer
    {
        private float[] _acc = new float[256];
        private int _w;
        private int _h;
        private int _stride;

        public void Reset(int w, int h)
        {
            _w = w;
            _h = h;
            _stride = w + 2;
            var need = _stride * h + 4;
            if (_acc.Length < need) _acc = new float[need];
            else Array.Clear(_acc, 0, need);
        }

        public void DrawLine(float x0, float y0, float x1, float y1)
        {
            if (Math.Abs(y0 - y1) <= float.Epsilon) return;
            float dir;
            if (y0 < y1)
            {
                dir = 1f;
            }
            else
            {
                dir = -1f;
                var tx = x0; x0 = x1; x1 = tx;
                var ty = y0; y0 = y1; y1 = ty;
            }
            var dxdy = (x1 - x0) / (y1 - y0);
            var x = x0;
            var yStart = y0 < 0f ? 0 : (int)y0;
            if (y0 < 0f) x -= y0 * dxdy;
            var yEnd = Math.Min(_h, (int)Math.Ceiling(y1));
            for (var y = yStart; y < yEnd; y++)
            {
                var lineStart = y * _stride;
                var dy = Math.Min(y + 1f, y1) - Math.Max(y, y0);
                var xNext = x + dxdy * dy;
                var d = dy * dir;
                float xa, xb;
                if (x < xNext) { xa = x; xb = xNext; }
                else { xa = xNext; xb = x; }
                // Keep the span inside the row (outlines can poke a hair outside the box).
                if (xa < 0f) xa = 0f;
                if (xb < 0f) xb = 0f;
                if (xa > _w) xa = _w;
                if (xb > _w) xb = _w;
                var xaFloor = (float)Math.Floor(xa);
                var xai = (int)xaFloor;
                var xbCeil = (float)Math.Ceiling(xb);
                var xbi = (int)xbCeil;
                if (xbi <= xai + 1)
                {
                    var xmf = 0.5f * (xa + xb) - xaFloor;
                    _acc[lineStart + xai] += d - d * xmf;
                    _acc[lineStart + xai + 1] += d * xmf;
                }
                else
                {
                    var s = 1f / (xb - xa);
                    var xaf = xa - xaFloor;
                    var a0 = 0.5f * s * (1f - xaf) * (1f - xaf);
                    var xbf = xb - xbCeil + 1f;
                    var am = 0.5f * s * xbf * xbf;
                    _acc[lineStart + xai] += d * a0;
                    if (xbi == xai + 2)
                    {
                        _acc[lineStart + xai + 1] += d * (1f - a0 - am);
                    }
                    else
                    {
                        var a1 = s * (1.5f - xaf);
                        _acc[lineStart + xai + 1] += d * (a1 - a0);
                        for (var xi = xai + 2; xi < xbi - 1; xi++) _acc[lineStart + xi] += d * s;
                        var a2 = a1 + (xbi - xai - 3) * s;
                        _acc[lineStart + xbi - 1] += d * (1f - a2 - am);
                    }
                    _acc[lineStart + xbi] += d * am;
                }
                x = xNext;
            }
        }

        /// <summary>Writes the coverage (0..255) into <paramref name="dest"/> at (dx, dy) with row pitch <paramref name="pitch"/>.</summary>
        public void Resolve(byte[] dest, int dx, int dy, int pitch)
        {
            var acc = 0f;
            for (var y = 0; y < _h; y++)
            {
                var row = y * _stride;
                for (var x = 0; x < _stride; x++)
                {
                    acc += _acc[row + x];
                    if (x >= _w) continue;
                    var v = Math.Abs(acc);
                    if (v > 1f) v = 1f;
                    dest[(dy + y) * pitch + dx + x] = (byte)(v * 255f + 0.5f);
                }
            }
        }

        public void DrawPolygons(List<List<Vec2>> polys, float scale, float offX, float offY)
        {
            foreach (var poly in polys)
            {
                var n = poly.Count;
                for (var i = 0; i < n; i++)
                {
                    var a = poly[i];
                    var b = poly[(i + 1) % n];
                    // Font units are y up; the bitmap is y down.
                    DrawLine(a.X * scale + offX, -a.Y * scale + offY, b.X * scale + offX, -b.Y * scale + offY);
                }
            }
        }
    }
}
