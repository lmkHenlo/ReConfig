using System;
using System.IO;
using System.IO.Compression;
using ReConfig.UI;
using ReConfig.UI.Fonts;

/// <summary>Rasterizes DrawData into an RGBA image (gamma-space blending, like a D3D/ImGui backend) and writes PNGs.</summary>
public sealed class SoftRaster
{
    public readonly int W, H;
    public readonly float[] Px; // RGBA 0..1

    public SoftRaster(int w, int h, uint clear)
    {
        W = w; H = h; Px = new float[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            Px[i * 4] = Col.R(clear) / 255f; Px[i * 4 + 1] = Col.G(clear) / 255f; Px[i * 4 + 2] = Col.B(clear) / 255f; Px[i * 4 + 3] = 1f;
        }
    }

    public void Draw(DrawData dd)
    {
        var atlas = dd.Atlas;
        foreach (var cmd in dd.Cmds)
        {
            int cx0 = Math.Max(0, (int)Math.Round(cmd.Clip.X0)), cy0 = Math.Max(0, (int)Math.Round(cmd.Clip.Y0));
            int cx1 = Math.Min(W, (int)Math.Round(cmd.Clip.X1)), cy1 = Math.Min(H, (int)Math.Round(cmd.Clip.Y1));
            for (int i = cmd.IdxOffset; i < cmd.IdxOffset + cmd.IdxCount; i += 3)
                Tri(dd.Vtx[dd.Idx[i]], dd.Vtx[dd.Idx[i + 1]], dd.Vtx[dd.Idx[i + 2]], atlas, cx0, cy0, cx1, cy1);
        }
    }

    private void Tri(DrawVert a, DrawVert b, DrawVert c, FontAtlas atlas, int cx0, int cy0, int cx1, int cy1)
    {
        float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
        if (Math.Abs(area) < 1e-8f) return;
        int x0 = Math.Max(cx0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
        int x1 = Math.Min(cx1, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
        int y0 = Math.Max(cy0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
        int y1 = Math.Min(cy1, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float w0 = ((b.X - px) * (c.Y - py) - (c.X - px) * (b.Y - py)) / area;
                float w1 = ((c.X - px) * (a.Y - py) - (a.X - px) * (c.Y - py)) / area;
                float w2 = 1f - w0 - w1;
                // Top-left fill rule, so the two triangles of a quad never both cover a pixel.
                if (!Inside(w0, b, c, area) || !Inside(w1, c, a, area) || !Inside(w2, a, b, area)) continue;
                float u = w0 * a.U + w1 * b.U + w2 * c.U;
                float v = w0 * a.V + w1 * b.V + w2 * c.V;
                float tex = Sample(atlas, u, v);
                float r = w0 * Col.R(a.Col) + w1 * Col.R(b.Col) + w2 * Col.R(c.Col);
                float g = w0 * Col.G(a.Col) + w1 * Col.G(b.Col) + w2 * Col.G(c.Col);
                float bl = w0 * Col.B(a.Col) + w1 * Col.B(b.Col) + w2 * Col.B(c.Col);
                float al = (w0 * Col.A(a.Col) + w1 * Col.A(b.Col) + w2 * Col.A(c.Col)) / 255f * tex;
                int o = (y * W + x) * 4;
                Px[o] = Px[o] * (1 - al) + r / 255f * al;
                Px[o + 1] = Px[o + 1] * (1 - al) + g / 255f * al;
                Px[o + 2] = Px[o + 2] * (1 - al) + bl / 255f * al;
            }
    }

    private static bool Inside(float w, DrawVert p, DrawVert q, float area)
    {
        if (w > 1e-6f) return true;
        if (w < -1e-6f) return false;
        // On the edge p->q: keep it only for top or left edges (orientation-aware).
        float dx = q.X - p.X, dy = q.Y - p.Y;
        if (area < 0) { dx = -dx; dy = -dy; }
        return (dy == 0 && dx < 0) || dy > 0;
    }

    private static float Sample(FontAtlas atlas, float u, float v)
    {
        // Bilinear, like the GPU sampler.
        float fx = u * atlas.Width - 0.5f, fy = v * atlas.Height - 0.5f;
        int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
        float tx = fx - ix, ty = fy - iy;
        float P(int x, int y) { x = Math.Clamp(x, 0, atlas.Width - 1); y = Math.Clamp(y, 0, atlas.Height - 1); return atlas.Pixels[y * atlas.Width + x] / 255f; }
        return (P(ix, iy) * (1 - tx) + P(ix + 1, iy) * tx) * (1 - ty) + (P(ix, iy + 1) * (1 - tx) + P(ix + 1, iy + 1) * tx) * ty;
    }

    public void SavePng(string path, int scale = 1)
    {
        int w = W * scale, h = H * scale;
        var raw = new byte[h * (w * 3 + 1)];
        for (int y = 0; y < h; y++)
        {
            raw[y * (w * 3 + 1)] = 0;
            for (int x = 0; x < w; x++)
            {
                int o = ((y / scale) * W + (x / scale)) * 4;
                int d = y * (w * 3 + 1) + 1 + x * 3;
                raw[d] = (byte)Math.Clamp((int)(Px[o] * 255 + 0.5f), 0, 255);
                raw[d + 1] = (byte)Math.Clamp((int)(Px[o + 1] * 255 + 0.5f), 0, 255);
                raw[d + 2] = (byte)Math.Clamp((int)(Px[o + 2] * 255 + 0.5f), 0, 255);
            }
        }
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        WBE(ihdr, 0, (uint)w); WBE(ihdr, 4, (uint)h); ihdr[8] = 8; ihdr[9] = 2; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        Chunk(fs, "IHDR", ihdr);
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
            Chunk(fs, "IDAT", ms.ToArray());
        }
        Chunk(fs, "IEND", Array.Empty<byte>());
    }

    private static void WBE(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; WBE(len, 0, (uint)data.Length); s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(type); s.Write(t); s.Write(data);
        uint crc = Crc(t, 0xFFFFFFFFu); crc = Crc(data, crc) ^ 0xFFFFFFFFu;
        var c = new byte[4]; WBE(c, 0, crc); s.Write(c);
    }

    private static uint[] _table;
    private static uint Crc(byte[] d, uint crc)
    {
        if (_table == null) { _table = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; _table[n] = c; } }
        foreach (var b in d) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    public static void SaveAtlas(FontAtlas a, string path)
    {
        var r = new SoftRaster(a.Width, a.Height, Col.Rgba(0, 0, 0));
        for (int i = 0; i < a.Width * a.Height; i++) { float v = a.Pixels[i] / 255f; r.Px[i * 4] = v; r.Px[i * 4 + 1] = v; r.Px[i * 4 + 2] = v; }
        r.SavePng(path);
    }
}
