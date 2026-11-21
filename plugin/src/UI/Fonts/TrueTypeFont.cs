using System;
using System.Collections.Generic;
using System.Text;

namespace ReConfig.UI.Fonts
{
    /// <summary>
    /// A minimal reader for TrueType (glyf-outline) fonts and font collections: character map, horizontal metrics
    /// and glyph outlines, simple and composite. Enough to rasterize the overlay's fonts the way stb_truetype does
    /// for Dear ImGui (no hinting). CFF (.otf) outlines are not supported; such fonts are reported as unusable.
    /// </summary>
    public sealed class TrueTypeFont
    {
        private readonly byte[] _d;
        private int _cmapSub;
        private int _cmapFormat;
        private int _glyf;
        private int _loca;
        private int _hmtx;
        private int _locaFormat;
        private int _numGlyphs;
        private int _numHMetrics;
        private readonly Dictionary<int, int> _glyphCache = new Dictionary<int, int>();

        public int UnitsPerEm { get; private set; }
        public int Ascent { get; private set; }
        public int Descent { get; private set; }
        public int LineGap { get; private set; }
        public string FamilyName { get; private set; } = "";

        private TrueTypeFont(byte[] data)
        {
            _d = data;
        }

        /// <summary>Loads a .ttf, or font <paramref name="index"/> of a .ttc. Returns null with a reason if unusable.</summary>
        public static TrueTypeFont Load(byte[] data, int index, out string error)
        {
            error = null;
            try
            {
                if (data == null || data.Length < 12) { error = "file too small"; return null; }
                var f = new TrueTypeFont(data);
                var offset = 0;
                var tag = f.Tag(0);
                if (tag == "ttcf")
                {
                    var count = (int)f.U32(8);
                    if (index < 0 || index >= count) { error = "font index out of range"; return null; }
                    offset = (int)f.U32(12 + index * 4);
                }
                else if (tag == "OTTO")
                {
                    error = "CFF-based OpenType fonts are not supported";
                    return null;
                }
                if (!f.Init(offset, out error)) return null;
                return f;
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
        }

        private bool Init(int fontStart, out string error)
        {
            error = null;
            var numTables = U16(fontStart + 4);
            int head = 0, hhea = 0, maxp = 0, cmap = 0, name = 0;
            for (var i = 0; i < numTables; i++)
            {
                var rec = fontStart + 12 + 16 * i;
                var t = Tag(rec);
                var off = (int)U32(rec + 8);
                switch (t)
                {
                    case "head": head = off; break;
                    case "hhea": hhea = off; break;
                    case "maxp": maxp = off; break;
                    case "cmap": cmap = off; break;
                    case "loca": _loca = off; break;
                    case "glyf": _glyf = off; break;
                    case "hmtx": _hmtx = off; break;
                    case "name": name = off; break;
                }
            }
            if (head == 0 || hhea == 0 || maxp == 0 || cmap == 0 || _loca == 0 || _glyf == 0 || _hmtx == 0)
            {
                error = "missing required tables (head, hhea, maxp, cmap, loca, glyf, hmtx)";
                return false;
            }

            UnitsPerEm = U16(head + 18);
            _locaFormat = S16(head + 50);
            _numGlyphs = U16(maxp + 4);
            Ascent = S16(hhea + 4);
            Descent = S16(hhea + 6);
            LineGap = S16(hhea + 8);
            _numHMetrics = U16(hhea + 34);
            if (UnitsPerEm <= 0 || Ascent - Descent <= 0) { error = "bad metrics"; return false; }

            // Pick the best Unicode character map: full repertoire (format 12) first, then the BMP (format 4).
            var numCmaps = U16(cmap + 2);
            var best = -1;
            var bestScore = -1;
            for (var i = 0; i < numCmaps; i++)
            {
                var rec = cmap + 4 + 8 * i;
                var platform = U16(rec);
                var encoding = U16(rec + 2);
                var sub = cmap + (int)U32(rec + 4);
                var format = U16(sub);
                var score = -1;
                if (platform == 3 && encoding == 10 && format == 12) score = 6;
                else if (platform == 0 && format == 12) score = 5;
                else if (platform == 3 && encoding == 1 && format == 4) score = 4;
                else if (platform == 0 && format == 4) score = 3;
                else if (platform == 3 && encoding == 0 && format == 4) score = 2;
                else if (format == 6 || format == 0) score = 1;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = sub;
                }
            }
            if (best < 0) { error = "no usable character map"; return false; }
            _cmapSub = best;
            _cmapFormat = U16(best);

            if (name != 0) FamilyName = ReadName(name, 1) ?? "";
            return true;
        }

        /// <summary>Glyph index for a Unicode code point, or 0 if the font has none.</summary>
        public int FindGlyph(int cp)
        {
            if (_glyphCache.TryGetValue(cp, out var g)) return g;
            g = FindGlyphUncached(cp);
            _glyphCache[cp] = g;
            return g;
        }

        private int FindGlyphUncached(int cp)
        {
            var s = _cmapSub;
            switch (_cmapFormat)
            {
                case 0:
                    return cp < 256 ? _d[s + 6 + cp] : 0;
                case 6:
                {
                    var first = U16(s + 6);
                    var count = U16(s + 8);
                    return cp >= first && cp < first + count ? U16(s + 10 + 2 * (cp - first)) : 0;
                }
                case 4:
                {
                    if (cp > 0xFFFF) return 0;
                    var segCount = U16(s + 6) / 2;
                    var ends = s + 14;
                    var starts = ends + segCount * 2 + 2;
                    var deltas = starts + segCount * 2;
                    var ranges = deltas + segCount * 2;
                    // Binary search the first segment whose end >= cp.
                    int lo = 0, hi = segCount - 1;
                    while (lo < hi)
                    {
                        var mid = (lo + hi) / 2;
                        if (U16(ends + mid * 2) < cp) lo = mid + 1;
                        else hi = mid;
                    }
                    var start = U16(starts + lo * 2);
                    if (cp < start || U16(ends + lo * 2) < cp) return 0;
                    var delta = S16(deltas + lo * 2);
                    var ro = U16(ranges + lo * 2);
                    if (ro == 0) return (cp + delta) & 0xFFFF;
                    var addr = ranges + lo * 2 + ro + 2 * (cp - start);
                    if (addr + 1 >= _d.Length) return 0;
                    var gid = U16(addr);
                    return gid == 0 ? 0 : (gid + delta) & 0xFFFF;
                }
                case 12:
                {
                    var groups = (int)U32(s + 12);
                    int lo = 0, hi = groups - 1;
                    while (lo <= hi)
                    {
                        var mid = (lo + hi) / 2;
                        var g0 = s + 16 + mid * 12;
                        var startChar = (long)U32(g0);
                        var endChar = (long)U32(g0 + 4);
                        if (cp < startChar) hi = mid - 1;
                        else if (cp > endChar) lo = mid + 1;
                        else return (int)(U32(g0 + 8) + (cp - startChar));
                    }
                    return 0;
                }
            }
            return 0;
        }

        public void GetHMetrics(int glyph, out int advance, out int lsb)
        {
            if (glyph < _numHMetrics)
            {
                advance = U16(_hmtx + 4 * glyph);
                lsb = S16(_hmtx + 4 * glyph + 2);
            }
            else
            {
                advance = U16(_hmtx + 4 * (_numHMetrics - 1));
                lsb = S16(_hmtx + 4 * _numHMetrics + 2 * (glyph - _numHMetrics));
            }
        }

        private int GlyphOffset(int glyph)
        {
            if (glyph < 0 || glyph >= _numGlyphs) return -1;
            int g1, g2;
            if (_locaFormat == 0)
            {
                g1 = _glyf + U16(_loca + glyph * 2) * 2;
                g2 = _glyf + U16(_loca + glyph * 2 + 2) * 2;
            }
            else
            {
                g1 = _glyf + (int)U32(_loca + glyph * 4);
                g2 = _glyf + (int)U32(_loca + glyph * 4 + 4);
            }
            return g1 == g2 ? -1 : g1;
        }

        /// <summary>
        /// The glyph's outline in font units, flattened to closed polygons (y up). Quadratic curves are split into
        /// line segments fine enough for <paramref name="pixelScale"/> (pixels per font unit).
        /// </summary>
        public List<List<Vec2>> GetFlattenedOutline(int glyph, float pixelScale)
        {
            var contours = new List<List<Vec2>>();
            AppendOutline(glyph, 1f, 0f, 0f, 1f, 0f, 0f, pixelScale, contours, 0);
            return contours;
        }

        private void AppendOutline(int glyph, float a, float b, float c, float d, float e, float f, float pixelScale, List<List<Vec2>> output, int depth)
        {
            if (depth > 8) return;
            var g = GlyphOffset(glyph);
            if (g < 0) return;
            var numContours = S16(g);
            if (numContours > 0)
            {
                ReadSimple(g, numContours, a, b, c, d, e, f, pixelScale, output);
            }
            else if (numContours < 0)
            {
                // Composite glyph.
                var p = g + 10;
                while (true)
                {
                    var flags = U16(p);
                    var gidx = U16(p + 2);
                    p += 4;
                    float dx = 0f, dy = 0f;
                    if ((flags & 1) != 0)
                    {
                        if ((flags & 2) != 0) { dx = S16(p); dy = S16(p + 2); }
                        p += 4;
                    }
                    else
                    {
                        if ((flags & 2) != 0) { dx = (sbyte)_d[p]; dy = (sbyte)_d[p + 1]; }
                        p += 2;
                    }
                    float ma = 1f, mb = 0f, mc = 0f, md = 1f;
                    if ((flags & 8) != 0)
                    {
                        ma = md = F2Dot14(p);
                        p += 2;
                    }
                    else if ((flags & 0x40) != 0)
                    {
                        ma = F2Dot14(p);
                        md = F2Dot14(p + 2);
                        p += 4;
                    }
                    else if ((flags & 0x80) != 0)
                    {
                        ma = F2Dot14(p);
                        mb = F2Dot14(p + 2);
                        mc = F2Dot14(p + 4);
                        md = F2Dot14(p + 6);
                        p += 8;
                    }
                    // Compose: child point -> component transform -> parent transform.
                    var na = a * ma + c * mb;
                    var nb = b * ma + d * mb;
                    var nc = a * mc + c * md;
                    var nd = b * mc + d * md;
                    var ne = a * dx + c * dy + e;
                    var nf = b * dx + d * dy + f;
                    AppendOutline(gidx, na, nb, nc, nd, ne, nf, pixelScale, output, depth + 1);
                    if ((flags & 0x20) == 0) break;
                }
            }
        }

        private void ReadSimple(int g, int numContours, float a, float b, float c, float d, float e, float f, float pixelScale, List<List<Vec2>> output)
        {
            var endPts = new int[numContours];
            for (var i = 0; i < numContours; i++) endPts[i] = U16(g + 10 + i * 2);
            var n = endPts[numContours - 1] + 1;
            var instrLen = U16(g + 10 + numContours * 2);
            var p = g + 12 + numContours * 2 + instrLen;

            var flags = new byte[n];
            for (var i = 0; i < n;)
            {
                var fl = _d[p++];
                flags[i++] = fl;
                if ((fl & 8) != 0)
                {
                    var rep = _d[p++];
                    for (var r = 0; r < rep && i < n; r++) flags[i++] = fl;
                }
            }
            var xs = new int[n];
            var x = 0;
            for (var i = 0; i < n; i++)
            {
                var fl = flags[i];
                if ((fl & 2) != 0)
                {
                    var dx = _d[p++];
                    x += (fl & 16) != 0 ? dx : -dx;
                }
                else if ((fl & 16) == 0)
                {
                    x += S16(p);
                    p += 2;
                }
                xs[i] = x;
            }
            var ys = new int[n];
            var y = 0;
            for (var i = 0; i < n; i++)
            {
                var fl = flags[i];
                if ((fl & 4) != 0)
                {
                    var dy = _d[p++];
                    y += (fl & 32) != 0 ? dy : -dy;
                }
                else if ((fl & 32) == 0)
                {
                    y += S16(p);
                    p += 2;
                }
                ys[i] = y;
            }

            var start = 0;
            for (var ci = 0; ci < numContours; ci++)
            {
                var end = endPts[ci];
                var count = end - start + 1;
                if (count >= 2)
                {
                    var poly = new List<Vec2>();
                    // Transformed points of this contour.
                    var px = new float[count];
                    var py = new float[count];
                    var on = new bool[count];
                    for (var i = 0; i < count; i++)
                    {
                        float ox = xs[start + i], oy = ys[start + i];
                        px[i] = a * ox + c * oy + e;
                        py[i] = b * ox + d * oy + f;
                        on[i] = (flags[start + i] & 1) != 0;
                    }
                    // Find a starting on-curve point (or the midpoint of two off-curve points).
                    int first = -1;
                    for (var i = 0; i < count; i++) if (on[i]) { first = i; break; }
                    float sx, sy;
                    if (first < 0)
                    {
                        sx = (px[0] + px[count - 1]) * 0.5f;
                        sy = (py[0] + py[count - 1]) * 0.5f;
                        first = count - 1; // walk starts at point 0
                    }
                    else
                    {
                        sx = px[first];
                        sy = py[first];
                    }
                    poly.Add(new Vec2(sx, sy));
                    float curX = sx, curY = sy;
                    bool hasCtrl = false;
                    float ctrlX = 0, ctrlY = 0;
                    for (var k = 1; k <= count; k++)
                    {
                        var i = (first + k) % count;
                        if (on[i])
                        {
                            if (hasCtrl)
                            {
                                Quad(poly, curX, curY, ctrlX, ctrlY, px[i], py[i], pixelScale);
                                hasCtrl = false;
                            }
                            else
                            {
                                poly.Add(new Vec2(px[i], py[i]));
                            }
                            curX = px[i];
                            curY = py[i];
                        }
                        else
                        {
                            if (hasCtrl)
                            {
                                var mx = (ctrlX + px[i]) * 0.5f;
                                var my = (ctrlY + py[i]) * 0.5f;
                                Quad(poly, curX, curY, ctrlX, ctrlY, mx, my, pixelScale);
                                curX = mx;
                                curY = my;
                            }
                            ctrlX = px[i];
                            ctrlY = py[i];
                            hasCtrl = true;
                        }
                    }
                    if (hasCtrl) Quad(poly, curX, curY, ctrlX, ctrlY, sx, sy, pixelScale);
                    output.Add(poly);
                }
                start = end + 1;
            }
        }

        private static void Quad(List<Vec2> poly, float x0, float y0, float x1, float y1, float x2, float y2, float pixelScale)
        {
            // Same subdivision rule as font-rs: segments grow with the curve's deviation in pixels.
            var devx = (x0 - 2f * x1 + x2) * pixelScale;
            var devy = (y0 - 2f * y1 + y2) * pixelScale;
            var devsq = devx * devx + devy * devy;
            if (devsq < 0.333f)
            {
                poly.Add(new Vec2(x2, y2));
                return;
            }
            var n = 1 + (int)Math.Floor(Math.Sqrt(Math.Sqrt(3.0 * devsq)));
            for (var i = 1; i <= n; i++)
            {
                var t = (float)i / n;
                var mt = 1f - t;
                poly.Add(new Vec2(mt * mt * x0 + 2f * mt * t * x1 + t * t * x2, mt * mt * y0 + 2f * mt * t * y1 + t * t * y2));
            }
        }

        public bool GetGlyphBox(int glyph, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = y0 = x1 = y1 = 0;
            var g = GlyphOffset(glyph);
            if (g < 0) return false;
            x0 = S16(g + 2);
            y0 = S16(g + 4);
            x1 = S16(g + 6);
            y1 = S16(g + 8);
            return true;
        }

        private string ReadName(int name, int nameId)
        {
            try
            {
                var count = U16(name + 2);
                var strings = name + U16(name + 4);
                for (var i = 0; i < count; i++)
                {
                    var rec = name + 6 + 12 * i;
                    var platform = U16(rec);
                    var id = U16(rec + 6);
                    if (id != nameId) continue;
                    var len = U16(rec + 8);
                    var off = strings + U16(rec + 10);
                    if (platform == 3 || platform == 0) return Encoding.BigEndianUnicode.GetString(_d, off, len);
                    if (platform == 1) return Encoding.ASCII.GetString(_d, off, len);
                }
            }
            catch
            {
                // Names are informational only.
            }
            return null;
        }

        private string Tag(int o) => new string(new[] { (char)_d[o], (char)_d[o + 1], (char)_d[o + 2], (char)_d[o + 3] });
        private int U16(int o) => (_d[o] << 8) | _d[o + 1];
        private int S16(int o) => (short)((_d[o] << 8) | _d[o + 1]);
        private uint U32(int o) => ((uint)_d[o] << 24) | ((uint)_d[o + 1] << 16) | ((uint)_d[o + 2] << 8) | _d[o + 3];
        private float F2Dot14(int o) => S16(o) / 16384f;
    }
}
