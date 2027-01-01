using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>
/// Writes the material pictures in the form the game takes: colour as DXT1, metal/coat/-/smoothness as DXT5,
/// normals uncompressed, all with ready-made smaller sizes (mips).
/// File: "SST1", count, then per picture: name, format (0 RGBA32, 1 DXT1, 3 RGB24, 5 DXT5), sRGB flag, w, h, mips, bytes. Deflate packed.
/// </summary>
static partial class GameTextures
{
    sealed class Img { public int W, H; public Vector4[] C; public Vector4[] N; }   // linear rgb + smoothness; normal + metal

    static Img Half(Img a)
    {
        int w = Math.Max(1, a.W / 2), h = Math.Max(1, a.H / 2); var r = new Img { W = w, H = h, C = new Vector4[w * h], N = new Vector4[w * h] };
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                Vector4 c = default, n = default;
                for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) { int k = Math.Min(a.H - 1, y * 2 + j) * a.W + Math.Min(a.W - 1, x * 2 + i); c += a.C[k]; n += a.N[k]; }
                r.C[y * w + x] = c / 4; r.N[y * w + x] = n / 4;
            }
        });
        return r;
    }

    static byte B(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
    static float Srgb(float c) => c <= .0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;

    static byte[] Color(Img a) { var o = new byte[a.W * a.H * 4]; for (int i = 0; i < a.C.Length; i++) { o[i * 4] = B(Srgb(a.C[i].X)); o[i * 4 + 1] = B(Srgb(a.C[i].Y)); o[i * 4 + 2] = B(Srgb(a.C[i].Z)); o[i * 4 + 3] = 255; } return o; }
    static byte[] Mask(Img a) { var o = new byte[a.W * a.H * 4]; for (int i = 0; i < a.C.Length; i++) { o[i * 4] = B(a.N[i].W); o[i * 4 + 3] = B(a.C[i].W); } return o; }
    static byte[] Normal(Img a)
    {
        var o = new byte[a.W * a.H * 4];
        for (int i = 0; i < a.N.Length; i++) { var n = Vector3.Normalize(new Vector3(a.N[i].X, a.N[i].Y, a.N[i].Z)); o[i * 4] = B(n.X * .5f + .5f); o[i * 4 + 1] = B(n.Y * .5f + .5f); o[i * 4 + 2] = B(n.Z * .5f + .5f); o[i * 4 + 3] = 255; }
        return o;
    }

    static void AlphaBlock(Span<byte> a, Span<byte> o)
    {
        int hi = 0, lo = 255; foreach (byte v in a) { hi = Math.Max(hi, v); lo = Math.Min(lo, v); }
        o[0] = (byte)hi; o[1] = (byte)lo; ulong ix = 0;
        if (hi > lo) for (int i = 0; i < 16; i++) { int t = (int)MathF.Round((hi - a[i]) * 7f / (hi - lo)); ix |= (ulong)(t == 0 ? 0 : t == 7 ? 1 : t + 1) << (i * 3); }
        for (int i = 0; i < 6; i++) o[2 + i] = (byte)(ix >> (8 * i));
    }

    static byte[] Dxt(byte[] rgba, int w, int h, bool alpha)
    {
        int bw = (w + 3) / 4, bh = (h + 3) / 4, s = alpha ? 16 : 8; var r = new byte[bw * bh * s];
        Parallel.For(0, bh, by =>
        {
            var px = new Vector3[16]; Span<byte> al = stackalloc byte[16];
            for (int bx = 0; bx < bw; bx++)
            {
                for (int i = 0; i < 16; i++) { int k = (Math.Min(h - 1, by * 4 + i / 4) * w + Math.Min(w - 1, bx * 4 + i % 4)) * 4; px[i] = new Vector3(rgba[k], rgba[k + 1], rgba[k + 2]); al[i] = rgba[k + 3]; }
                int at = (by * bw + bx) * s; if (alpha) { AlphaBlock(al, r.AsSpan(at, 8)); at += 8; }
                Dxt1.Block(px, r, at);
            }
        });
        return r;
    }

    static Img FromTex(Tex t) { var a = new Img { W = t.W, H = t.H, C = new Vector4[t.W * t.H], N = new Vector4[t.W * t.H] }; for (int i = 0; i < a.C.Length; i++) { a.C[i] = t.Color[i] with { W = 1 - t.Color[i].W }; var n = Vector3.Normalize(new Vector3(t.Nrm[i].X, t.Nrm[i].Y, 1)); a.N[i] = new Vector4(n, t.Nrm[i].Z); } return a; }
    static Img Flat(int w, int h, Func<int, int, (Vector3 lin, float rough, float metal)> f) { var a = new Img { W = w, H = h, C = new Vector4[w * h], N = new Vector4[w * h] }; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { var (c, r, m) = f(x, y); a.C[y * w + x] = new Vector4(c, 1 - r); a.N[y * w + x] = new Vector4(0, 0, 1, m); } return a; }

    /// <summary>The picture of the outside of buildings: the two plain cells, above them the bands of Strips. light: what shines, else what it is made of.</summary>
    static Img Bands(Material[] mats, Material pane, bool light)
    {
        const int w = 2048, h = Strips.Lines; var a = new Img { W = w, H = h, C = new Vector4[w * h], N = new Vector4[w * h] }; Array.Fill(a.N, new Vector4(0, 0, 1, 0)); Array.Fill(a.C, new Vector4(0, 0, 0, .5f));
        for (int y = 0; y < Strips.Cells; y++) for (int x = 0; x < w; x++) a.C[y * w + x] = light ? new Vector4(new Vector3(x >= w / 2 ? GameMaterials.Window : 1f), 0) : x >= w / 2 ? new Vector4(pane.Base * .65f, 1 - pane.Rough) : new Vector4(.9f, .86f, .8f, .5f);
        foreach (Strips.Band b in Strips.All)
        {
            Material m = mats[(int)b.Mat]; if (m.T.W != w || m.T.H != b.Count) throw new Exception(b.Mat + ": size"); if (light) { for (int i = 0; i < w * b.Count; i++) { Vector4 c = m.Shine.Color[i]; a.C[b.From * w + i] = new Vector4(c.X, c.Y, c.Z, 0); } continue; }
            Img t = FromTex(m.T); float f = b.Mat is Mat.CladLight or Mat.CladStone ? .72f : .85f; for (int i = 0; i < t.C.Length; i++) { Vector4 c = t.C[i]; a.C[b.From * w + i] = new Vector4(c.X * f, c.Y * f, c.Z * f, c.W); a.N[b.From * w + i] = t.N[i]; }
        }
        return a;
    }

    /// <summary>The picture of the walls over a hall, see Trims. Metal as little as in the palette: the game's mirrors the night sky and goes black.</summary>
    static Img Facade(Material[] mats)
    {
        const int w = Trims.Wide, h = Trims.Lines; var a = new Img { W = w, H = h, C = new Vector4[w * h], N = new Vector4[w * h] }; Array.Fill(a.N, new Vector4(0, 0, 1, 0)); Array.Fill(a.C, new Vector4(.2f, .2f, .2f, .3f));
        foreach (Trims.Band b in Trims.All)
        {
            Tex t = mats[(int)b.Mat].T; if (t.W != w || t.H != b.Count) throw new Exception(b.Mat + ": size"); Img i = FromTex(t); float f = b.Mat is Mat.FrameLight ? .66f : b.Mat is Mat.TrimZinc or Mat.TrimZincHead or Mat.FrameDark or Mat.Spandrel ? .85f : .72f;
            for (int k = 0; k < i.C.Length; k++) { Vector4 c = i.C[k], n = i.N[k]; a.C[b.From * w + k] = new Vector4(c.X * f, c.Y * f, c.Z * f, c.W); a.N[b.From * w + k] = n with { W = n.W * .4f }; }
        }
        return a;
    }

    /// <summary>A little unrest in what is dark: DXT1 has few dark tones, and even ones turn into green and purple patches.</summary>
    static byte[] Loosen(byte[] px, Img a)
    {
        var dice = new Random(5); for (int i = 0; i < px.Length; i += 4) { float v = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), by = Math.Clamp((110f - v) / 60f, 0f, 1f) * 7f; if (by <= 0f) continue; int d = (int)MathF.Round((float)(dice.NextDouble() - dice.NextDouble()) * by); for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Clamp(px[i + c] + d, 0, 255); }
        return px;
    }

    /// <summary>The game's sun is stronger than the preview's: at full brightness paving and white steel wash out (seen in the game, 0.1.1).</summary>
    static void Darken(Img a, float f) { for (int i = 0; i < a.C.Length; i++) a.C[i] = new Vector4(a.C[i].X * f, a.C[i].Y * f, a.C[i].Z * f, a.C[i].W); }

    public static void Bake(string outFile, byte[] signs)
    {
        var mats = Materials.Make(false); using var ms = new MemoryStream(); using var bw = new BinaryWriter(ms); int count = 0;
        void Put(string name, Img a, Func<Img, byte[]> get, int fmt, bool srgb, bool mips)
        {
            int w = a.W, h = a.H, n = 0; using var data = new MemoryStream();
            for (var m = a; ; m = Half(m)) { var px = get(m); data.Write(fmt == 0 ? px : Dxt(px, m.W, m.H, fmt == 5)); n++; if (!mips || (m.W == 1 && m.H == 1)) break; }
            bw.Write(name); bw.Write((byte)fmt); bw.Write(srgb); bw.Write(w); bw.Write(h); bw.Write(n); bw.Write((int)data.Length); bw.Write(data.ToArray()); count++;
            Console.WriteLine($"{name,-18} {w}x{h} mips {n} format {fmt} {data.Length / 1024} KB");
        }
        for (int g = 2; g < GameMaterials.Sign; g++)
        {
            var mat = Enum.Parse<Mat>(GameMaterials.Groups[g]); var t = mats[(int)mat].T; var tile = GameMaterials.Tile(g); if (t.SU != tile.X || t.SV != tile.Y) throw new Exception($"{mat}: tile size differs between preview and game");
            var a = Half(FromTex(t)); if (g == 7) for (int i = 0; i < a.C.Length; i++) { a.C[i].W *= 0.55f; a.N[i].W *= 0.3f; }   /* the painted roof mirrored the moon as white glare */ Darken(a, g == 6 || g == 7 ? 0.8f : 0.6f); string n = GameMaterials.Groups[g];
            Put(n + ".c", a, Color, g == 7 ? 0 : 1, true, true);   // DXT1 turns the dark, even roof into green and purple patches
            // where a picture covers more metres than it did (0.99.1), relief and gloss stay as large as they were
            if (mat is not (Mat.Wood or Mat.FloorTile)) a = Half(a); Put(n + ".m", a, Mask, 5, false, true); Put(n + ".n", a, Normal, 0, false, true);
        }
        {
            var a = Half(FromTex(mats[(int)Mat.RoofDark].T)); for (int i = 0; i < a.C.Length; i++) { a.C[i].W *= 0.7f; a.N[i].W *= 0.3f; } Darken(a, 0.8f);
            Put("RoofDark.c", a, Color, 0, true, true); a = Half(a); Put("RoofDark.m", a, Mask, 5, false, true); Put("RoofDark.n", a, Normal, 0, false, true);
        }
        int cell = 8, size = GameMaterials.PaletteCells * cell;
        var pal = Flat(size, size, (x, y) => { int i = y / cell * GameMaterials.PaletteCells + x / cell; if (i >= (int)Mat.Count) return (default, .5f, 0); var m = mats[i]; if (m.T != null) { var c = m.T.Color[m.T.W * m.T.H / 2]; return (new Vector3(c.X, c.Y, c.Z), c.W, 0); } return (m.Base, m.Rough, m.Metal * 0.4f); });   // full metal mirrors the night sky: bins and handrails went black
        Darken(pal, 0.65f); Put("Palette.c", pal, Color, 0, true, false); Put("Palette.m", pal, Mask, 0, false, false);
        var led = Flat(4, 4, (x, y) => (new Vector3(.9f, .86f, .8f), .5f, 0)); Put("Led.c", led, Color, 0, true, false); Put("Led.m", led, Mask, 0, false, false);
        Put("Glass.m", Flat(4, 4, (x, y) => (default, 0, 0)), Mask, 0, false, false);   // evenly smooth; the game's glass template brings a mopped floor's streaks
        Put("Led.e", Flat(4, 4, (x, y) => (Vector3.One, 0, 0)), Color, 0, true, false); Put("Flat.n", led, Normal, 0, false, false);
        // left: boards that face the street; right: windows with light behind them, by day like the others
        var pane = mats[(int)Mat.Pane]; var soft = Bands(mats, pane, false); Put("Soft.c", soft, Color, 0, true, true); Put("Soft.m", soft, Mask, 5, false, true); Put("Soft.n", Half(soft), Normal, 0, false, true); Put("Soft.e", Half(Bands(mats, pane, true)), Color, 0, true, true);
        {
            var a = Facade(mats); Put("Facade.c", a, m => Loosen(Color(m), m), 1, true, true); var h = Half(a); Put("Facade.m", h, Mask, 5, false, true); Put("Facade.n", h, Normal, 0, false, true);
        }
        {
            // brands, posters, and what stands on shelves; the game's sun is strong here too
            if (!PrintArt.Here) throw new Exception("prints.raw is missing: python prints.py prints.raw prints.png"); var m = mats[(int)Mat.Print]; var a = FromTex(m.T); Darken(a, 0.72f);
            Put("Print.c", a, i => Loosen(Color(i), i), 1, true, true); var h = Half(a); Put("Print.m", h, Mask, 5, false, true); Put("Print.n", h, Normal, 0, false, true);
            Put("Print.e", Half(new Img { W = m.Shine.W, H = m.Shine.H, C = m.Shine.Color, N = a.N }), Color, 1, true, true);
        }
        // The words are drawn into this one in the game (SignArt), so it goes along uncompressed, three bytes per pixel.
        bw.Write("Sign.c"); bw.Write((byte)3); bw.Write(true); bw.Write(2048); bw.Write(2048); bw.Write(1); bw.Write(signs.Length); bw.Write(signs); count++;
        Put("Sign.m", Flat(4, 4, (x, y) => (default, .35f, 0)), Mask, 0, false, false);
        bw.Flush(); using var f = File.Create(outFile); f.Write(Encoding.ASCII.GetBytes("SST1")); f.Write(BitConverter.GetBytes(count)); using (var z = new DeflateStream(f, CompressionLevel.SmallestSize, true)) z.Write(ms.GetBuffer(), 0, (int)ms.Length);
        Console.WriteLine($"{count} pictures, {ms.Length / 1048576f:0.0} MB, packed {f.Length / 1048576f:0.0} MB -> {outFile}");
    }
}
