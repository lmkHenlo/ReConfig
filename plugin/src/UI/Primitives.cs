using System;

namespace ReConfig.UI
{
    /// <summary>A 2D point or size in screen pixels (origin top-left, y down).</summary>
    public struct Vec2
    {
        public float X;
        public float Y;

        public Vec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public static readonly Vec2 Zero = new Vec2(0f, 0f);

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Y * s);

        public override string ToString() => "(" + X + ", " + Y + ")";
    }

    /// <summary>An axis-aligned rectangle given by its corners.</summary>
    public struct RectF
    {
        public float X0;
        public float Y0;
        public float X1;
        public float Y1;

        public RectF(float x0, float y0, float x1, float y1)
        {
            X0 = x0;
            Y0 = y0;
            X1 = x1;
            Y1 = y1;
        }

        public RectF(Vec2 min, Vec2 max) : this(min.X, min.Y, max.X, max.Y) { }

        public static RectF FromSize(float x, float y, float w, float h) => new RectF(x, y, x + w, y + h);

        public float Width => X1 - X0;
        public float Height => Y1 - Y0;
        public Vec2 Min => new Vec2(X0, Y0);
        public Vec2 Max => new Vec2(X1, Y1);
        public Vec2 Size => new Vec2(X1 - X0, Y1 - Y0);
        public Vec2 Center => new Vec2((X0 + X1) * 0.5f, (Y0 + Y1) * 0.5f);
        public bool IsEmpty => X1 <= X0 || Y1 <= Y0;

        public bool Contains(Vec2 p) => p.X >= X0 && p.Y >= Y0 && p.X < X1 && p.Y < Y1;

        public bool Overlaps(RectF r) => r.Y0 < Y1 && r.Y1 > Y0 && r.X0 < X1 && r.X1 > X0;

        public RectF Intersect(RectF r)
        {
            var x0 = Math.Max(X0, r.X0);
            var y0 = Math.Max(Y0, r.Y0);
            var x1 = Math.Min(X1, r.X1);
            var y1 = Math.Min(Y1, r.Y1);
            if (x1 < x0) x1 = x0;
            if (y1 < y0) y1 = y0;
            return new RectF(x0, y0, x1, y1);
        }

        public RectF Expand(float a) => new RectF(X0 - a, Y0 - a, X1 + a, Y1 + a);

        public RectF Translate(float dx, float dy) => new RectF(X0 + dx, Y0 + dy, X1 + dx, Y1 + dy);

        public override string ToString() => "[" + X0 + "," + Y0 + " - " + X1 + "," + Y1 + "]";
    }

    /// <summary>
    /// Colours are packed like Dear ImGui's ImU32: 0xAABBGGRR, straight (not premultiplied) alpha, sRGB.
    /// </summary>
    public static class Col
    {
        public static uint Rgba(int r, int g, int b, int a = 255)
        {
            return (uint)(Clamp8(r) | (Clamp8(g) << 8) | (Clamp8(b) << 16) | (Clamp8(a) << 24));
        }

        public static uint Float(float r, float g, float b, float a)
        {
            return Rgba((int)(Sat(r) * 255f + 0.5f), (int)(Sat(g) * 255f + 0.5f), (int)(Sat(b) * 255f + 0.5f), (int)(Sat(a) * 255f + 0.5f));
        }

        public static int R(uint c) => (int)(c & 0xFF);
        public static int G(uint c) => (int)((c >> 8) & 0xFF);
        public static int B(uint c) => (int)((c >> 16) & 0xFF);
        public static int A(uint c) => (int)(c >> 24);

        public static uint WithAlpha(uint c, int a) => (c & 0x00FFFFFFu) | ((uint)Clamp8(a) << 24);

        public static uint Transparent(uint c) => c & 0x00FFFFFFu;

        /// <summary>Multiplies the alpha by <paramref name="f"/>.</summary>
        public static uint MulAlpha(uint c, float f)
        {
            if (f >= 1f) return c;
            return WithAlpha(c, (int)(A(c) * Sat(f) + 0.5f));
        }

        /// <summary>Linear interpolation of every channel, like ImLerp on ImVec4 colours.</summary>
        public static uint Lerp(uint a, uint b, float t)
        {
            return Rgba(
                (int)(R(a) + (R(b) - R(a)) * t + 0.5f),
                (int)(G(a) + (G(b) - G(a)) * t + 0.5f),
                (int)(B(a) + (B(b) - B(a)) * t + 0.5f),
                (int)(A(a) + (A(b) - A(a)) * t + 0.5f));
        }

        /// <summary>Parses RRGGBB or RRGGBBAA (optionally with #).</summary>
        public static bool TryParseHex(string s, out uint col)
        {
            col = 0;
            if (s == null) return false;
            s = s.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return false;
            if (!uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var v)) return false;
            if (s.Length == 6) v = (v << 8) | 0xFF;
            col = Rgba((int)(v >> 24), (int)((v >> 16) & 0xFF), (int)((v >> 8) & 0xFF), (int)(v & 0xFF));
            return true;
        }

        public static string ToHex(uint c, bool withAlpha = true)
        {
            var s = R(c).ToString("X2") + G(c).ToString("X2") + B(c).ToString("X2");
            return withAlpha ? s + A(c).ToString("X2") : s;
        }

        private static int Clamp8(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

        private static float Sat(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
