using System;
using System.Collections.Generic;

namespace ReConfig.UI.Fonts
{
    /// <summary>One glyph placed in the atlas. Positions are pixels relative to the pen at the top of the line.</summary>
    public struct Glyph
    {
        public float X0, Y0, X1, Y1;
        /// <summary>Atlas pixel rectangle.</summary>
        public int AtlasX, AtlasY, AtlasW, AtlasH;
        public float AdvanceX;
        public bool Visible;
    }

    /// <summary>
    /// A single-channel glyph atlas packed in shelves, filled on demand. The top-left 3x3 texels are opaque white,
    /// used for solid shapes, so the whole overlay draws from one texture. The backend uploads it when
    /// <see cref="Version"/> changes.
    /// </summary>
    public sealed class FontAtlas
    {
        public int Width { get; private set; } = 512;
        public int Height { get; private set; } = 256;
        public byte[] Pixels { get; private set; }
        /// <summary>Bumped whenever pixels change; the renderer re-uploads when it differs from what it has.</summary>
        public int Version { get; private set; } = 1;
        /// <summary>Bumped when glyph positions are invalidated (atlas cleared); fonts drop their caches.</summary>
        public int Generation { get; private set; } = 1;

        private int _penX;
        private int _penY;
        private int _rowH;
        private const int Pad = 1;
        private const int MaxSize = 4096;

        public FontAtlas()
        {
            Pixels = new byte[Width * Height];
            ResetPacking();
        }

        public float WhiteU => 1.5f / Width;
        public float WhiteV => 1.5f / Height;

        private void ResetPacking()
        {
            Array.Clear(Pixels, 0, Pixels.Length);
            for (var y = 0; y < 3; y++)
                for (var x = 0; x < 3; x++)
                    Pixels[y * Width + x] = 255;
            _penX = 3 + Pad;
            _penY = 0;
            _rowH = 3;
        }

        /// <summary>Drops every glyph (used when the font size changes a lot and the atlas is full).</summary>
        public void Clear()
        {
            ResetPacking();
            Generation++;
            Version++;
        }

        /// <summary>Reserves a w x h area. Returns false if the atlas is at its maximum size and full.</summary>
        public bool Allocate(int w, int h, out int x, out int y)
        {
            x = y = 0;
            if (w > Width - Pad) return false;
            if (_penX + w + Pad > Width)
            {
                _penX = 0;
                _penY += _rowH + Pad;
                _rowH = 0;
            }
            while (_penY + h + Pad > Height)
            {
                if (Height >= MaxSize) return false;
                Grow();
            }
            x = _penX;
            y = _penY;
            _penX += w + Pad;
            if (h > _rowH) _rowH = h;
            return true;
        }

        private void Grow()
        {
            // Height doubles; existing rows keep their pixel positions (UVs are computed at draw time).
            var newH = Height * 2;
            var p = new byte[Width * newH];
            Buffer.BlockCopy(Pixels, 0, p, 0, Pixels.Length);
            Pixels = p;
            Height = newH;
            Version++;
        }

        public void MarkDirty() => Version++;
    }

    /// <summary>A face used by a <see cref="Font"/>, with its own scale and vertical offset (like ImGui's merged fonts).</summary>
    public sealed class FontSource
    {
        public TrueTypeFont Face;
        /// <summary>Extra vertical offset in pixels at 13 px, scaled with the size (ImGui: GlyphOffset).</summary>
        public float GlyphOffsetY;
        /// <summary>Snap advances to whole pixels (ImGui: PixelSnapH).</summary>
        public bool PixelSnap = true;
        /// <summary>Only use this face for code points in [First, Last].</summary>
        public int First;
        public int Last = 0x10FFFF;
    }

    /// <summary>
    /// A set of faces at one pixel size: the first face that has a glyph draws it (ImGui's MergeMode), the first
    /// face gives the line metrics. Missing characters draw as '?'.
    /// </summary>
    public sealed class Font
    {
        private readonly FontAtlas _atlas;
        private readonly List<FontSource> _sources;
        private readonly Dictionary<int, Glyph> _glyphs = new Dictionary<int, Glyph>();
        private readonly Rasterizer _raster = new Rasterizer();
        private int _generation;
        private Glyph _fallback;
        private bool _hasFallback;

        public float Size { get; }
        /// <summary>Baseline offset from the top of a line, in pixels.</summary>
        public float Ascent { get; }
        public FontAtlas Atlas => _atlas;

        public Font(FontAtlas atlas, List<FontSource> sources, float size)
        {
            _atlas = atlas;
            _sources = sources;
            Size = size;
            var main = sources[0].Face;
            var scale = size / (main.Ascent - main.Descent);
            Ascent = (float)Math.Ceiling(main.Ascent * scale);
            _generation = atlas.Generation;
        }

        public Glyph GetGlyph(int cp)
        {
            if (_generation != _atlas.Generation)
            {
                _glyphs.Clear();
                _hasFallback = false;
                _generation = _atlas.Generation;
            }
            if (_glyphs.TryGetValue(cp, out var g)) return g;
            if (TryBuild(cp, out g))
            {
                _glyphs[cp] = g;
                return g;
            }
            if (!_hasFallback)
            {
                TryBuild('?', out _fallback);
                _hasFallback = true;
            }
            _glyphs[cp] = _fallback;
            return _fallback;
        }

        private bool TryBuild(int cp, out Glyph glyph)
        {
            glyph = default;
            foreach (var src in _sources)
            {
                if (cp < src.First || cp > src.Last) continue;
                var face = src.Face;
                var gi = face.FindGlyph(cp);
                if (gi == 0 && cp != 0) continue;
                var scale = Size / (face.Ascent - face.Descent);
                face.GetHMetrics(gi, out var adv, out _);
                glyph.AdvanceX = adv * scale;
                if (src.PixelSnap) glyph.AdvanceX = (float)Math.Round(glyph.AdvanceX);
                var offY = (float)Math.Floor(src.GlyphOffsetY * Size / 13f);

                if (cp == ' ' || cp == '\t' || !face.GetGlyphBox(gi, out var bx0, out var by0, out var bx1, out var by1) || bx1 <= bx0 || by1 <= by0)
                {
                    glyph.Visible = false;
                    return true;
                }

                var ix0 = (int)Math.Floor(bx0 * scale);
                var iy0 = (int)Math.Floor(-by1 * scale);
                var ix1 = (int)Math.Ceiling(bx1 * scale);
                var iy1 = (int)Math.Ceiling(-by0 * scale);
                var w = ix1 - ix0;
                var h = iy1 - iy0;
                if (w <= 0 || h <= 0 || w > 512 || h > 512)
                {
                    glyph.Visible = false;
                    return true;
                }
                if (!_atlas.Allocate(w, h, out var ax, out var ay))
                {
                    // Full at the maximum size: start over (glyphs are rebuilt as they are drawn again).
                    _atlas.Clear();
                    _glyphs.Clear();
                    _generation = _atlas.Generation;
                    if (!_atlas.Allocate(w, h, out ax, out ay)) return false;
                }
                var outline = face.GetFlattenedOutline(gi, scale);
                _raster.Reset(w, h);
                _raster.DrawPolygons(outline, scale, -ix0, -iy0);
                _raster.Resolve(_atlas.Pixels, ax, ay, _atlas.Width);
                _atlas.MarkDirty();

                glyph.Visible = true;
                glyph.X0 = ix0;
                glyph.Y0 = iy0 + Ascent + offY;
                glyph.X1 = ix1;
                glyph.Y1 = iy1 + Ascent + offY;
                glyph.AtlasX = ax;
                glyph.AtlasY = ay;
                glyph.AtlasW = w;
                glyph.AtlasH = h;
                return true;
            }
            return false;
        }

        public float CharAdvance(char c)
        {
            if (c == '\t') return GetGlyph(' ').AdvanceX * 4f;
            return GetGlyph(c).AdvanceX;
        }

        /// <summary>Width of text[start..end) on one line (stops at a newline).</summary>
        public float CalcTextWidth(string text, int start = 0, int end = -1)
        {
            if (text == null) return 0f;
            if (end < 0) end = text.Length;
            var w = 0f;
            var lineW = 0f;
            for (var i = start; i < end; i++)
            {
                var c = text[i];
                if (c == '\n')
                {
                    if (lineW > w) w = lineW;
                    lineW = 0f;
                    continue;
                }
                if (c == '\r') continue;
                lineW += CharAdvance(c);
            }
            return Math.Max(w, lineW);
        }

        /// <summary>
        /// Where a line of text[start..end) (no newlines in it) wraps to fit <paramref name="wrapWidth"/>: Dear ImGui's
        /// CalcWordWrapPosition, which breaks at blanks or after punctuation, and mid-word only for a word too long
        /// for a whole line. Always advances at least one character.
        /// </summary>
        public int WrapPosition(string text, int start, int end, float wrapWidth)
        {
            var lineWidth = 0f;
            var wordWidth = 0f;
            var blankWidth = 0f;
            var wordEnd = start;
            var prevWordEnd = -1;
            var insideWord = true;
            var s = start;
            while (s < end)
            {
                var c = text[s];
                var next = s + 1;
                if (c == '\r') { s = next; continue; }
                var cw = CharAdvance(c);
                if (c == ' ' || c == '\t' || c == '　')
                {
                    if (insideWord)
                    {
                        lineWidth += blankWidth;
                        blankWidth = 0f;
                        wordEnd = s;
                    }
                    blankWidth += cw;
                    insideWord = false;
                }
                else
                {
                    wordWidth += cw;
                    if (insideWord)
                    {
                        wordEnd = next;
                    }
                    else
                    {
                        prevWordEnd = wordEnd;
                        lineWidth += wordWidth + blankWidth;
                        wordWidth = blankWidth = 0f;
                    }
                    insideWord = c != '.' && c != ',' && c != ';' && c != '!' && c != '?' && c != '"';
                }
                if (lineWidth + wordWidth > wrapWidth)
                {
                    if (wordWidth < wrapWidth) s = prevWordEnd >= 0 ? prevWordEnd : wordEnd;
                    break;
                }
                s = next;
            }
            if (s == start && start < end) return start + 1;
            return s;
        }

        /// <summary>After a wrap, the next line starts past the blanks (ImGui: CalcWordWrapNextLineStart).</summary>
        public static int SkipBlanks(string text, int i, int end)
        {
            while (i < end && (text[i] == ' ' || text[i] == '\t')) i++;
            return i;
        }
    }
}
