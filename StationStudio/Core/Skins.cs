using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace StationStudio
{
    /// <summary>A picture as the graphics card takes it, all sizes one after the other. Format: 0 = four bytes per pixel, 1 = DXT1, 3 = three bytes (not for the card), 5 = DXT5.</summary>
    public sealed class GamePicture
    {
        public string Name; public int Format, W, H, Mips; public bool Srgb; public byte[] Data;

        /// <summary>The file Preview's "bake" writes. only: a single picture out of it.</summary>
        public static List<GamePicture> ReadAll(Stream s, string only = null)
        {
            var head = new byte[8]; if (s.Read(head, 0, 8) != 8 || Encoding.ASCII.GetString(head, 0, 4) != "SST1") throw new InvalidDataException("textures.bin");
            int count = BitConverter.ToInt32(head, 4); var list = new List<GamePicture>(); using var br = new BinaryReader(new DeflateStream(s, CompressionMode.Decompress));
            for (int i = 0; i < count; i++)
            {
                var p = new GamePicture { Name = br.ReadString(), Format = br.ReadByte(), Srgb = br.ReadBoolean(), W = br.ReadInt32(), H = br.ReadInt32(), Mips = br.ReadInt32() };
                int n = br.ReadInt32(); p.Data = br.ReadBytes(n); if (p.Data.Length != n) throw new InvalidDataException("textures.bin: " + p.Name); if (only == null || p.Name == only) list.Add(p);
            }
            return list;
        }

        /// <summary>Of a picture with four channels only the last, and the first out of the colours: that is all a mask has.</summary>
        void Smooth(byte[] r, int bw)
        {
            var c = new Vector3[4];
            for (int y = 0; y < H; y += 4) for (int x = 0; x < W; x += 4)
            {
                int at = (y / 4 * bw + x / 4) * 16; int hi = Data[at], lo = Data[at + 1]; ulong ix = 0; for (int i = 0; i < 6; i++) ix |= (ulong)Data[at + 2 + i] << (8 * i); Dxt1.Colors(Data, at + 8, c);
                for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) if (x + i < W && y + j < H) { int k = ((y + j) * W + x + i) * 4, n = (int)(ix >> ((j * 4 + i) * 3)) & 7; r[k + 3] = (byte)(n == 0 ? hi : n == 1 ? lo : hi > lo ? (hi * (8 - n) + lo * (n - 1)) / 7 : lo); r[k] = (byte)c[Data[at + 12 + j] >> (i * 2) & 3].X; }
            }
        }

        /// <summary>The largest size, four bytes per pixel.</summary>
        public byte[] Pixels()
        {
            var r = new byte[W * H * 4];
            if (Format == 0) { Buffer.BlockCopy(Data, 0, r, 0, r.Length); return r; }
            if (Format != 1 && Format != 5) throw new NotSupportedException("format " + Format);
            int bw = (W + 3) / 4; if (Format == 5) { Smooth(r, bw); return r; } var c = new Vector3[4];
            for (int y = 0; y < H; y += 4) for (int x = 0; x < W; x += 4)
            {
                Dxt1.Colors(Data, (y / 4 * bw + x / 4) * 8, c); int at = (y / 4 * bw + x / 4) * 8 + 4;
                for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) if (x + i < W && y + j < H) { Vector3 v = c[Data[at + j] >> (i * 2) & 3]; int k = ((y + j) * W + x + i) * 4; r[k] = (byte)v.X; r[k + 1] = (byte)v.Y; r[k + 2] = (byte)v.Z; r[k + 3] = 255; }
            }
            return r;
        }
    }

    /// <summary>Makes the pictures of a look that brings colours or pictures of its own; only those that differ from the program's.</summary>
    public static class Skins
    {
        /// <summary>Materials that are a plain colour; all of them are cells of one small picture.</summary>
        public static readonly Mat[] Plain = { Mat.WhiteLine, Mat.SteelWhite, Mat.SteelDark, Mat.Alu, Mat.GlassFrit, Mat.NosingDark, Mat.Panel, Mat.SeatShell, Mat.Rubber, Mat.Stainless };
        /// <summary>Materials that are a pattern.</summary>
        public static readonly Mat[] Patterns = { Mat.Concrete, Mat.Coping, Mat.Paver, Mat.Tactile, Mat.Wood, Mat.RoofMetal, Mat.RoofDark, Mat.StairTread, Mat.FloorTile };

        /// <summary>Plain colours for the models of a plugin.</summary>
        public static readonly Mat[] Paints = { Mat.Paint1, Mat.Paint2, Mat.Paint3, Mat.Paint4, Mat.Paint5, Mat.Paint6, Mat.Paint7, Mat.Paint8 };

        /// <summary>The patterns and the pictures for models.</summary>
        public static readonly Mat[] WithOwn = Patterns.Concat(new[] { Mat.Own, Mat.Own2, Mat.Own3, Mat.Own4 }).ToArray();
        static bool Cell(Mat m) => Array.IndexOf(Plain, m) >= 0 || Array.IndexOf(Paints, m) >= 0;

        /// <summary>own: a picture of the program by its name, such as "Wood.c". The result has names of the same kind.</summary>
        public static Dictionary<string, GamePicture> Make(Recipe r, Func<string, GamePicture> own)
        {
            var all = new Dictionary<string, GamePicture>();
            if (r.Colors.Keys.Any(Cell))
            {
                GamePicture c = Copy(own("Palette.c")), m = Copy(own("Palette.m"));
                foreach (var e in r.Colors)
                {
                    if (!Cell(e.Key)) continue; int cell = c.W / GameMaterials.PaletteCells, x0 = (int)e.Key % GameMaterials.PaletteCells * cell, y0 = (int)e.Key / GameMaterials.PaletteCells * cell;
                    for (int y = y0; y < y0 + cell; y++) for (int x = x0; x < x0 + cell; x++)
                    {
                        int i = (y * c.W + x) * 4; c.Data[i] = B(e.Value.Rgb.X); c.Data[i + 1] = B(e.Value.Rgb.Y); c.Data[i + 2] = B(e.Value.Rgb.Z);
                        if (e.Value.Metal != null) m.Data[i] = B(e.Value.Metal.Value); if (e.Value.Smooth != null) m.Data[i + 3] = B(e.Value.Smooth.Value);
                    }
                }
                all[c.Name] = c; all[m.Name] = m;
            }
            foreach (Mat mat in WithOwn)
            {
                r.Skins.TryGetValue(mat, out Skin s); r.Colors.TryGetValue(mat, out Shade tone); if (s == null && tone == null) continue; string n = mat.ToString();
                byte[] px; int w, h, format;
                if (s?.Color != null) { Png p = s.Color.Open(Kind.Color); px = p.Rgba; w = p.W; h = p.H; format = 1; Dye(px, s.Tint); } else { GamePicture o = own(n + ".c"); px = o.Pixels(); w = o.W; h = o.H; format = o.Format; }
                if (tone != null) Tone(px, tone.Rgb);
                all[n + ".c"] = new GamePicture { Name = n + ".c", Srgb = true, W = w, H = h, Format = format, Data = format == 1 ? Dxt1.WithMips(new Canvas(w, h, Three(px)), out int mips) : Sizes(px, w, h, Kind.Color, out mips), Mips = mips };
                if (s?.Mask != null)
                {
                    // red = metal, alpha = smooth; the game takes green for a coat of varnish, where other programs put shadows
                    Png p = s.Mask.Open(Kind.Plain); for (int i = 0; i < p.Rgba.Length; i += 4) { if (s.RoughMetal) { p.Rgba[i] = B(p.Rgba[i + 2] / 255f * s.Metal); p.Rgba[i + 3] = B(1f - p.Rgba[i + 1] / 255f * (1f - s.Smooth)); } p.Rgba[i + 1] = p.Rgba[i + 2] = 0; } all[n + ".m"] = new GamePicture { Name = n + ".m", W = p.W, H = p.H, Format = 5, Data = Dxt5.WithMips(p.Rgba, p.W, p.H, out int k), Mips = k };
                }
                else if (s != null || tone.Smooth != null || tone.Metal != null) all[n + ".m"] = Even(n + ".m", B(tone?.Metal ?? s?.Metal ?? 0f), 0, 0, B(tone?.Smooth ?? s?.Smooth ?? 0.3f));
                if (s?.Normal != null) { Png p = s.Normal.Open(Kind.Normal); all[n + ".n"] = new GamePicture { Name = n + ".n", W = p.W, H = p.H, Format = 0, Data = Sizes(p.Rgba, p.W, p.H, Kind.Normal, out int k), Mips = k }; }
                else if (s != null) all[n + ".n"] = Even(n + ".n", 128, 128, 255, 255);     // the program's own relief does not fit another picture
            }
            return all;
        }

        /// <summary>Every pixel times a colour given as light.</summary>
        static void Dye(byte[] px, Vector3 by)
        {
            if ((by - Vector3.One).Length() < 0.01f) return; var t = new byte[3][]; for (int k = 0; k < 3; k++) { float f = k == 0 ? by.X : k == 1 ? by.Y : by.Z; t[k] = new byte[256]; for (int i = 0; i < 256; i++) t[k][i] = B(Srgb(MathF.Min(1f, Lin(i / 255f) * f))); }
            for (int i = 0; i < px.Length; i += 4) for (int k = 0; k < 3; k++) px[i + k] = t[k][px[i + k]];
        }

        static byte B(float v) => (byte)Math.Max(0, Math.Min(255, (int)MathF.Round(v * 255f)));
        static GamePicture Copy(GamePicture p) => new GamePicture { Name = p.Name, Format = p.Format == 0 ? 0 : throw new NotSupportedException(p.Name), W = p.W, H = p.H, Mips = 1, Srgb = p.Srgb, Data = (byte[])p.Data.Clone() };
        static GamePicture Even(string name, byte r, byte g, byte b, byte a) { var d = new byte[64]; for (int i = 0; i < 64; i += 4) { d[i] = r; d[i + 1] = g; d[i + 2] = b; d[i + 3] = a; } return new GamePicture { Name = name, W = 4, H = 4, Mips = 1, Data = d }; }
        static byte[] Three(byte[] px) { var r = new byte[px.Length / 4 * 3]; for (int i = 0, k = 0; i < px.Length; i += 4) { r[k++] = px[i]; r[k++] = px[i + 1]; r[k++] = px[i + 2]; } return r; }

        public static float Lin(float c) => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
        public static float Srgb(float c) => c <= .0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;

        /// <summary>Light and dark stay where they are, but the average becomes this colour.</summary>
        static void Tone(byte[] px, Vector3 to)
        {
            var lin = new float[256]; for (int i = 0; i < 256; i++) lin[i] = Lin(i / 255f); double r = 0, g = 0, b = 0; int n = px.Length / 4;
            for (int i = 0; i < px.Length; i += 4) { r += lin[px[i]]; g += lin[px[i + 1]]; b += lin[px[i + 2]]; }
            var mean = new Vector3((float)(r / n), (float)(g / n), (float)(b / n)); float grey = (mean.X + mean.Y + mean.Z) / 3f; if (grey <= 0f) return;
            // how light each spot is, compared with all of it, is kept; a little of the picture's own play of colours too
            var t = new Vector3(Lin(to.X), Lin(to.Y), Lin(to.Z));
            for (int i = 0; i < px.Length; i += 4)
            {
                var c = new Vector3(lin[px[i]], lin[px[i + 1]], lin[px[i + 2]]); float light = (c.X + c.Y + c.Z) / 3f / grey; var own = c / Vector3.Max(mean, new Vector3(1e-4f)); Vector3 v = t * (own * .4f + new Vector3(light) * .6f);
                px[i] = B(Srgb(MathF.Min(1f, v.X))); px[i + 1] = B(Srgb(MathF.Min(1f, v.Y))); px[i + 2] = B(Srgb(MathF.Min(1f, v.Z)));
            }
        }

        public enum Kind { Color, Normal, Plain }

        /// <summary>Half as large: colours are averaged as light, reliefs keep their length.</summary>
        public static byte[] Half(byte[] px, int w, int h, Kind kind)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2); var r = new byte[nw * nh * 4]; var lin = new float[256]; for (int i = 0; i < 256; i++) lin[i] = kind == Kind.Color ? Lin(i / 255f) : i / 255f;
            Parallel.For(0, nh, y =>
            {
                for (int x = 0; x < nw; x++)
                {
                    Vector4 s = default; for (int j = 0; j < 4; j++) { int k = (Math.Min(h - 1, y * 2 + j / 2) * w + Math.Min(w - 1, x * 2 + j % 2)) * 4; s += new Vector4(lin[px[k]], lin[px[k + 1]], lin[px[k + 2]], px[k + 3] / 255f); }
                    s /= 4f; if (kind == Kind.Normal) { var n = new Vector3(s.X, s.Y, s.Z) * 2f - Vector3.One; n = n.LengthSquared() > 1e-6f ? Vector3.Normalize(n) : Vector3.UnitZ; s = new Vector4(n * .5f + new Vector3(.5f), 1f); }
                    int at = (y * nw + x) * 4; if (kind == Kind.Color) s = new Vector4(Srgb(s.X), Srgb(s.Y), Srgb(s.Z), s.W); r[at] = B(s.X); r[at + 1] = B(s.Y); r[at + 2] = B(s.Z); r[at + 3] = B(s.W);
                }
            });
            return r;
        }

        static byte[] Sizes(byte[] px, int w, int h, Kind kind, out int mips)
        {
            using var all = new MemoryStream(); for (mips = 1; ; mips++) { all.Write(px, 0, px.Length); if (w == 1 && h == 1) return all.ToArray(); px = Half(px, w, h, kind); w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); }
        }
    }

    /// <summary>DXT5: colours as in DXT1 and a channel of its own for how smooth a thing is.</summary>
    public static class Dxt5
    {
        static void Alpha(byte[] px, byte[] o, int at)
        {
            int hi = 0, lo = 255; foreach (byte v in px) { hi = Math.Max(hi, v); lo = Math.Min(lo, v); }
            o[at] = (byte)hi; o[at + 1] = (byte)lo; ulong ix = 0;
            if (hi > lo) for (int i = 0; i < 16; i++) { int t = (int)MathF.Round((hi - px[i]) * 7f / (hi - lo)); ix |= (ulong)(t == 0 ? 0 : t == 7 ? 1 : t + 1) << (i * 3); }
            for (int i = 0; i < 6; i++) o[at + 2 + i] = (byte)(ix >> (8 * i));
        }

        public static byte[] One(byte[] rgba, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4; var r = new byte[bw * bh * 16];
            Parallel.For(0, bh, by =>
            {
                var px = new Vector3[16]; var al = new byte[16];
                for (int bx = 0; bx < bw; bx++)
                {
                    for (int i = 0; i < 16; i++) { int k = (Math.Min(h - 1, by * 4 + i / 4) * w + Math.Min(w - 1, bx * 4 + i % 4)) * 4; px[i] = new Vector3(rgba[k], rgba[k + 1], rgba[k + 2]); al[i] = rgba[k + 3]; }
                    int at = (by * bw + bx) * 16; Alpha(al, r, at); Dxt1.Block(px, r, at + 8);
                }
            });
            return r;
        }

        public static byte[] WithMips(byte[] rgba, int w, int h, out int mips)
        {
            using var all = new MemoryStream(); for (mips = 1; ; mips++) { byte[] b = One(rgba, w, h); all.Write(b, 0, b.Length); if (w == 1 && h == 1) return all.ToArray(); rgba = Skins.Half(rgba, w, h, Skins.Kind.Plain); w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); }
        }
    }
}
