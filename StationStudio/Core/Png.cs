using System;
using System.IO;
using System.IO.Compression;

namespace StationStudio
{
    /// <summary>A reader for PNG pictures of plugins: 8 bits per channel, not interlaced, which is what paint programs write unless told otherwise.</summary>
    public sealed class Png
    {
        public int W, H;
        /// <summary>Four bytes per pixel. The first row is the lowest one, as in the game's textures.</summary>
        public byte[] Rgba;
        public bool HasAlpha;

        const int Head = 33;

        static int BE(byte[] b, int at) => b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3];

        /// <summary>Size and kind only; quick. Throws when it is not a picture this can read.</summary>
        public static (int W, int H) Look(string file)
        {
            var b = new byte[Head]; int n = 0;
            using (var f = File.OpenRead(file)) while (n < Head) { int k = f.Read(b, n, Head - n); if (k == 0) break; n += k; }
            Check(b, n); return (BE(b, 16), BE(b, 20));
        }

        public static (int W, int H) Look(byte[] b) { Check(b, Math.Min(b.Length, Head)); return (BE(b, 16), BE(b, 20)); }

        /// <summary>Makes width and height powers of two, at most so large.</summary>
        public void Fit(int most, Skins.Kind kind)
        {
            while (W > most || H > most) { Rgba = Skins.Half(Rgba, W, H, kind); W = Math.Max(1, W / 2); H = Math.Max(1, H / 2); }
            int Near(int n) { int p = 1; while (p * 1.42f < n) p *= 2; return Math.Max(4, Math.Min(most, p)); }
            int w = Near(W), h = Near(H); if (w == W && h == H) return; var r = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                float v = Math.Max(0f, (y + 0.5f) * H / h - 0.5f); int y0 = Math.Min(H - 1, (int)v), y1 = Math.Min(H - 1, y0 + 1); float fy = v - y0;
                for (int x = 0; x < w; x++)
                {
                    float u = Math.Max(0f, (x + 0.5f) * W / w - 0.5f); int x0 = Math.Min(W - 1, (int)u), x1 = Math.Min(W - 1, x0 + 1); float fx = u - x0;
                    for (int k = 0; k < 4; k++) { float a = Rgba[(y0 * W + x0) * 4 + k] * (1f - fx) + Rgba[(y0 * W + x1) * 4 + k] * fx, b = Rgba[(y1 * W + x0) * 4 + k] * (1f - fx) + Rgba[(y1 * W + x1) * 4 + k] * fx; r[(y * w + x) * 4 + k] = (byte)MathF.Round(a * (1f - fy) + b * fy); }
                }
            }
            Rgba = r; W = w; H = h;
        }

        static void Check(byte[] b, int n)
        {
            byte[] sign = { 137, 80, 78, 71, 13, 10, 26, 10 }; if (n > 2 && b[0] == 0xFF && b[1] == 0xD8) throw new InvalidDataException("this is a JPEG picture; save it as PNG");
            if (n < Head) throw new InvalidDataException("not a PNG picture"); for (int i = 0; i < 8; i++) if (b[i] != sign[i]) throw new InvalidDataException("not a PNG picture");
            if (b[12] != 'I' || b[13] != 'H' || b[14] != 'D' || b[15] != 'R') throw new InvalidDataException("not a PNG picture");
            int w = BE(b, 16), h = BE(b, 20); if (w < 1 || h < 1 || w > 4096 || h > 4096) throw new InvalidDataException($"the picture is {w} x {h}; at most 4096 x 4096");
            if (b[24] != 8) throw new InvalidDataException("the picture must have 8 bits per channel"); if (Array.IndexOf(new byte[] { 0, 2, 3, 4, 6 }, b[25]) < 0) throw new InvalidDataException("not a PNG picture");
            if (b[28] != 0) throw new InvalidDataException("the picture must not be interlaced");
        }

        public static Png Read(string file) => Read(File.ReadAllBytes(file));

        public static Png Read(byte[] b)
        {
            Check(b, b.Length); var p = new Png { W = BE(b, 16), H = BE(b, 20) }; int kind = b[25], ch = kind == 0 || kind == 3 ? 1 : kind == 4 ? 2 : kind == 2 ? 3 : 4;
            byte[] colors = null, clear = null; using var data = new MemoryStream();
            for (int at = 8; at + 12 <= b.Length;)
            {
                int n = BE(b, at); if (n < 0 || n > b.Length - at - 12) throw new InvalidDataException("the picture is cut off"); string t = "" + (char)b[at + 4] + (char)b[at + 5] + (char)b[at + 6] + (char)b[at + 7]; int from = at + 8;
                if (t == "PLTE") { colors = new byte[n]; Buffer.BlockCopy(b, from, colors, 0, n); }
                else if (t == "tRNS") { clear = new byte[n]; Buffer.BlockCopy(b, from, clear, 0, n); }
                else if (t == "IDAT") data.Write(b, from, n);
                else if (t == "IEND") break;
                at += n + 12;
            }
            if (data.Length < 3 || kind == 3 && colors == null) throw new InvalidDataException("the picture is cut off");
            int row = p.W * ch; if ((row + 1L) * p.H > data.Length * 1100L) throw new InvalidDataException("the picture is damaged"); /* deflate makes nothing smaller than that */ var raw = new byte[(row + 1) * p.H]; data.Position = 2;    // two bytes of zlib before what .NET reads
            using (var z = new DeflateStream(data, CompressionMode.Decompress)) for (int n = 0; n < raw.Length;) { int k = z.Read(raw, n, raw.Length - n); if (k == 0) throw new InvalidDataException("the picture is cut off"); n += k; }
            p.Rgba = new byte[p.W * p.H * 4]; p.HasAlpha = kind == 4 || kind == 6 || kind == 3 && clear != null;
            for (int y = 0; y < p.H; y++)
            {
                int at = y * (row + 1) + 1, up = at - row - 1; byte f = raw[at - 1]; if (f > 4) throw new InvalidDataException("the picture is damaged");
                for (int i = 0; i < row; i++)
                {
                    int a = i >= ch ? raw[at + i - ch] : 0, u = y > 0 ? raw[up + i] : 0, c = y > 0 && i >= ch ? raw[up + i - ch] : 0, add = 0;
                    if (f == 1) add = a; else if (f == 2) add = u; else if (f == 3) add = (a + u) / 2;
                    else if (f == 4) { int v = a + u - c, da = Math.Abs(v - a), du = Math.Abs(v - u), dc = Math.Abs(v - c); add = da <= du && da <= dc ? a : du <= dc ? u : c; }
                    raw[at + i] = (byte)(raw[at + i] + add);
                }
                int to = (p.H - 1 - y) * p.W * 4;
                for (int x = 0; x < p.W; x++, to += 4)
                {
                    int s = at + x * ch; byte r, g, l, o = 255;
                    if (kind == 3) { int i = raw[s]; if (i * 3 + 2 >= colors.Length) throw new InvalidDataException("the picture is damaged"); r = colors[i * 3]; g = colors[i * 3 + 1]; l = colors[i * 3 + 2]; if (clear != null && i < clear.Length) o = clear[i]; }
                    else if (ch <= 2) { r = g = l = raw[s]; if (ch == 2) o = raw[s + 1]; }
                    else { r = raw[s]; g = raw[s + 1]; l = raw[s + 2]; if (ch == 4) o = raw[s + 3]; }
                    p.Rgba[to] = r; p.Rgba[to + 1] = g; p.Rgba[to + 2] = l; p.Rgba[to + 3] = o;
                }
            }
            return p;
        }
    }
}
