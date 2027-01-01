using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace StationStudio.Preview;

/// <summary>The pictures of the classic building, see ClassicArt. "classicbake" writes them for the game.</summary>
static partial class GameTextures
{
    static readonly Lazy<System.Collections.Generic.List<GamePicture>> s_Classic = new(() => { using var f = File.OpenRead(Environment.GetEnvironmentVariable("CLASSIC") ?? "StationDisplayProto/classic.bin"); return GamePicture.ReadAll(f); });
    public static System.Collections.Generic.List<GamePicture> Classic => s_Classic.Value;
    static Vector3 Hex(int h) => new(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f);
    static float Fr(float x) => x - MathF.Floor(x);

    sealed class Raw
    {
        readonly byte[] _d; readonly int _w, _h;
        public Raw(string folder, string name) { _d = File.ReadAllBytes(Path.Combine(folder, name + ".raw")); _w = BitConverter.ToInt32(_d, 0); _h = BitConverter.ToInt32(_d, 4); }
        /// <summary>v from below. The mean of a small square, as the pictures are drawn larger than they are used.</summary>
        public Vector3 At(float u, float v, float du, float dv)
        {
            Vector3 s = default; const int n = 4; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { int x = Math.Clamp((int)((u + du * ((i + .5f) / n - .5f)) * _w), 0, _w - 1), y = Math.Clamp((int)((1 - v - dv * ((j + .5f) / n - .5f)) * _h), 0, _h - 1), k = 8 + (y * _w + x) * 3; s += new Vector3(_d[k], _d[k + 1], _d[k + 2]); }
            return s / (255f * n * n);
        }
    }

    /// <summary>How old the stone looks: 0 = new, 1 = as in the game. Another number for a comparison: AGE.</summary>
    static readonly float s_Age = float.TryParse(Environment.GetEnvironmentVariable("AGE"), System.Globalization.CultureInfo.InvariantCulture, out float a) ? a : 1f;
    /// <summary>What lies evenly over all of the stone.</summary>
    const float Tone = .045f;
    /// <summary>How much more there is on the uppermost metres of a wall. In photographs of such buildings the band over and under the cornice is grey, about four fifths as bright as the wall below, which the rain keeps nearly white.</summary>
    const float High = .17f;
    static readonly Vector3 s_Soot = Hex(0x4A443B), s_Moss = Hex(0x5C5C46);

    /// <summary>What the years did to a stone. soot: from 0 to 1.</summary>
    static Vector3 Aged(Vector3 c, float soot) { float grey = c.X * .3f + c.Y * .59f + c.Z * .11f, a = Math.Clamp(s_Age, 0, 2); c = Vector3.Lerp(c, new Vector3(grey, grey * .985f, grey * .95f), .30f * MathF.Min(a, 1.4f)) * (1 - .015f * a); return Vector3.Lerp(c, s_Soot, Math.Clamp(soot * 1.65f * a, 0, .86f)); }     /* the sun of the game is strong: what is faint in a preview is not seen there at all */

    /// <summary>Five courses of the wall. zone: 0 = anywhere, 1 = under a cornice, 2 = at the foot.</summary>
    static (Vector3, float, float, float) Course5(float u, float v, int zone)
    {
        // limestone in courses: every stone a little different, a fine arris, rain and dust in the joints
        int row = (int)(v * 5); float off = row % 2 * .5f + (Noise.R(row, 3, 41) - .5f) * .28f, x = u * 4 + off, a = Fr(x), b = Fr(v * 5); int col = ((int)MathF.Floor(x) % 4 + 4) % 4; float j = MathF.Min(MathF.Min(a, 1 - a) * 1.55f, MathF.Min(b, 1 - b) * .62f), g = Noise.S(.0035f, .0075f, j), edge = Noise.S(.0075f, .030f, j);
        float id = Noise.R(col, row, 4 + zone * 7), hue = Noise.R(col, row, 14 + zone * 7), n = Noise.Fbm(u, v, 5, 3, 5, 3), f = Noise.Fbm(u, v, 150, 75, 3, 6), bed = Noise.Fbm(Fr(u + id), Fr(v + hue), 5, 50, 4, 21), rain = Noise.Fbm(u, v, 45, 2, 4, 8), pit = Noise.S(.12f, .04f, Noise.Cell(u, v, 130, 5).d1) * (Noise.R((int)(u * 130), (int)(v * 130), 6) > .86f ? 1 : 0);
        var c = Vector3.Lerp(Hex(0xD8CEBC), Hex(0xE9E2D4), id); c = Vector3.Lerp(c, Hex(0xDDCFB8), hue * .35f) * (1 + .055f * n + .035f * f + .05f * bed + .05f * rain - .22f * pit) * (.955f + .045f * edge);
        // the whole wall is a little darker than new stone, evenly; with a breath of soot in clouds, half of what it was up to 0.98.0; most is where it gathers: under what is over the wall and at its foot
        float cloud = Noise.Fbm(u, v, 4, 2, 5, 61), fine = Noise.Fbm(u, v, 34, 17, 4, 62), thin = Noise.Fbm(u, v, 70, 2, 4, 63), wide = Noise.Fbm(u, v, 18, 1, 4, 64);
        float soot = Tone + .105f * cloud + .055f * fine + .075f * (Noise.R(col, row, 77 + zone) - .5f) + .075f * Noise.S(.05f, .0f, j) + .07f * MathF.Max(0, wide + .5f * thin) + .18f * pit, moss = 0;
        if (zone == 1)
        {
            // from the top down, in runs of all lengths; it is thin where they end, so that it goes over into the plain wall
            float down = (1 - v) * 3.1f, run = Math.Clamp(.72f + 1.7f * Noise.Fbm(u, .3f, 22, 1, 4, 65) + .8f * Noise.Fbm(u, .6f, 90, 1, 3, 66), .12f, 1.75f), t = Math.Clamp(1 - down / run, 0, 1);
            soot += High * Noise.S(3.05f, 1.7f, down + .5f * cloud) + .31f * t * t * (3 - 2 * t) * (1 + .5f * thin + .25f * fine) + .06f * Noise.S(.70f, .25f, down);
        }
        if (zone == 2)
        {
            float up = v * 3.1f, high = Math.Clamp(.42f + .7f * Noise.Fbm(u, .4f, 9, 1, 4, 67) + .25f * Noise.Fbm(u, .7f, 60, 1, 3, 68), .12f, 1.0f), t = Math.Clamp(1 - up / high, 0, 1);
            soot += .20f * t * (1 + .5f * fine); moss = .12f * Noise.S(.4f, 0, up) * Math.Clamp(.45f + 1.3f * cloud + .5f * fine, 0, 1);
        }
        c = Aged(c, MathF.Max(0, soot)); c = Vector3.Lerp(c, s_Moss, Math.Clamp(moss * s_Age, 0, .5f)); float worn = MathF.Min(s_Age, 1.5f);
        var joint = Vector3.Lerp(Vector3.Lerp(Hex(0x8F8370), Hex(0x57503F), Math.Clamp(.65f * worn, 0, 1)), s_Soot * .55f, Math.Clamp(soot * s_Age, 0, .8f)); return (Vector3.Lerp(joint, c, g), .80f + .06f * f, 0, .005f * g + .0012f * edge + .0004f * f + .0005f * bed - .0012f * pit - .0008f * worn * MathF.Max(0, fine) * (1 - edge));
    }

    static Tex Blocks() => Tex.Bake(ClassicArt.Length * 4f, ClassicArt.Course * 5f, 2048, 1024, (u, v) => Course5(u, v, 0));

    static Tex Dressed() => Tex.Bake(4, 4, 1024, 1024, (u, v) =>
    {
        float n = Noise.Fbm(u, v, 3, 3, 5, 3), f = Noise.Fbm(u, v, 200, 200, 3, 6), bed = Noise.Fbm(u, v, 5, 70, 4, 21), cloud = Noise.Fbm(u, v, 5, 5, 5, 71), thin = Noise.Fbm(u, v, 60, 4, 4, 72), fine = Noise.Fbm(u, v, 30, 30, 4, 73);
        return (Aged(Hex(0xE2D9C8) * (1 + .055f * n + .03f * f + .035f * bed), MathF.Max(0, .085f + .125f * cloud + .085f * thin + .055f * fine)), .76f, 0, .0003f * f);
    });

    static Tex Slabs() => Tex.Bake(9.6f, 9.6f, 2048, 2048, (u, v) =>
    {
        int row = (int)(v * 8); float x = u * 4 + row % 2 * .5f, a = Fr(x), b = Fr(v * 8); int col = (int)x % 4; float j = MathF.Min(MathF.Min(a, 1 - a) * 2.4f, MathF.Min(b, 1 - b) * 1.2f), g = Noise.S(.0012f, .004f, j), id = Noise.R(col, row, 9), turn = Noise.R(col, row, 19);
        float su = Fr(u + id), sv = Fr(v + turn), wave = .012f * Noise.Fbm(su, sv, 6, 9, 4, 31), t = Fr(sv + wave), bed = Noise.Fbm(su, t, 3, 90, 5, 12), band = Noise.Fbm(su, t, 2, 22, 4, 44), n = Noise.Fbm(u, v, 8, 8, 5, 3), fine = Noise.Fbm(su, t, 40, 420, 2, 52), p0 = Noise.Fbm(su, t, 70, 330, 3, 40), pore = Noise.S(.30f, .40f, p0) * Noise.S(-.10f, .22f, bed);
        var c = Vector3.Lerp(Hex(0xD9C6A5), Hex(0xEDE1CB), Math.Clamp(.52f + 1.1f * bed + .5f * band, 0, 1)); c = Vector3.Lerp(c, Hex(0xC9A679), Math.Clamp(1.1f * band - .22f, 0, .45f)) * (.965f + .07f * id + .04f * n + .05f * fine) * (1 - .30f * pore); { float years = MathF.Min(s_Age, 1.5f), dust = Noise.Fbm(u, v, 5, 4, 5, 81); c = Vector3.Lerp(c, c * new Vector3(.90f, .865f, .79f), years * Math.Clamp(.55f + .9f * dust, 0, 1)); }
        return (Vector3.Lerp(Vector3.Lerp(Hex(0xA08C6E), Hex(0x6E5E48), .5f * MathF.Min(s_Age, 1.5f)), c, g), .30f + .45f * pore + .05f * n + (1 - g) * .4f, 0, .0012f * g - .0011f * pore);
    });

    static float Veins(float u, float v, int q, int f, float w) { float du = .06f * Noise.Fbm(u, v, 4, 4, 4, 200 + q), dv = .06f * Noise.Fbm(u, v, 4, 4, 4, 240 + q); return Noise.S(w, 0, MathF.Abs(Noise.Fbm(Fr(u + du), Fr(v + dv), f, f, 5, 70 + q * 7))); }

    static Tex Marble() => Tex.Bake(6.2f, 6.2f, 2048, 2048, (u, v) =>
    {
        float a = Fr(u * 4), b = Fr(v * 4), g = Noise.S(.0012f, .003f, MathF.Min(MathF.Min(a, 1 - a), MathF.Min(b, 1 - b)) * 1.55f); int q = (int)(u * 4) + 4 * (int)(v * 4); float id = Noise.R(q, 3, 5), n = Noise.Fbm(Fr(u + id), v, 5, 5, 6, 5), m = Noise.Fbm(u, Fr(v + id), 30, 30, 4, 25), v1 = Veins(Fr(u + id), Fr(v + id * .7f), 1, 7, .020f), v2 = Veins(Fr(u + id * .3f), Fr(v + id), 2, 16, .014f);
        var c = Vector3.Lerp(Hex(0xDCCFB6), Hex(0xEFE6D4), Math.Clamp(.5f + .9f * n + .25f * m, 0, 1)) * (.97f + .05f * id); c = Vector3.Lerp(c, Hex(0xB08D68), .34f * v1); c = Vector3.Lerp(c, Hex(0xC4B49A), .30f * v2); float worn = Noise.Fbm(u, v, 9, 9, 4, 91);
        return (Vector3.Lerp(Hex(0x9C8F7D), c, g), .11f + .05f * MathF.Max(0, worn) + (1 - g) * .4f, 0, 0);
    });

    static Tex Ornaments(string folder)
    {
        Raw R(string n) => new(folder, n); Raw board = R("board"), clock = R("clock"), coffer = R("coffer"), frieze = R("frieze"), led = R("led"), num = R("num"), screens = R("screens"), signs = R("signs2"), sun = R("small"); const float s = ClassicArt.Side; const float d = 1 / s;
        static bool In(float x, float y, Vector4 c, out float u, out float v) { u = (x - c.X) / c.Z; v = (y - c.Y) / c.W; return u >= 0 && u < 1 && v >= 0 && v < 1; }
        static bool On(float y, ClassicArt.Band b, out float v) { v = (y - b.From) / b.Count; return v >= 0 && v < 1; }
        return Tex.Bake(4, 8, ClassicArt.Side, ClassicArt.Tall, (uu, vv) =>
        {
            float x = uu * s, y = vv * ClassicArt.Tall, u, v; vv *= 2; if (On(y, ClassicArt.Eaves, out _)) return Old(ClassicArt.Eaves, 1); if (On(y, ClassicArt.Foot, out _)) return Old(ClassicArt.Foot, 2);
            // beyond its edge a band goes on as what is next to it on the wall; how deep the joints are is meant for the metres of the wall, not for those of this picture
            (Vector3, float, float, float) Old(ClassicArt.Band b, int zone) { float t = (y - b.From - b.Edge) / (b.Count - 2f * b.Edge); bool plain = zone == 1 ? t < 0 : t >= 1; var (c, rough, metal, high) = Course5(uu, plain ? Fr(t) : Math.Clamp(t, 0, .99999f), plain ? 0 : zone); return (c, rough, metal, high * 4f / b.Wide); } (Vector3, float, float, float) Pic(Raw r, Vector4 c, float rough, float v0 = 0, float v1 = 1) => (r.At(u, v0 + (v1 - v0) * v, 1 / c.Z, (v1 - v0) / c.W), rough, 0, 0);
            // paint and gold leaf: the gold shines a little
            (Vector3, float, float, float) Painted(Vector3 c) { float au = Math.Clamp((c.X - c.Z - .28f) * 6, 0, 1) * (c.Y > .45f ? 1 : 0), o = Noise.Fbm(uu, vv, 20, 20, 4, 8); return (c * (1 + .06f * o), .62f - .28f * au, .55f * au, .006f * au); }
            if (On(y, ClassicArt.DarkMarble, out v)) { float w = v * .125f, n = Noise.Fbm(uu, w, 5, 5, 6, 15), v1 = Veins(uu, w, 3, 5, .022f), v2 = Veins(uu, w, 5, 13, .012f), br = Noise.Fbm(uu, w, 22, 22, 4, 60); var c = Vector3.Lerp(Hex(0x3E211B), Hex(0x6E3D30), Math.Clamp(.45f + 1.0f * n + .3f * br, 0, 1)); c = Vector3.Lerp(c, Hex(0xCDB49C), .75f * v1); return (Vector3.Lerp(c, Hex(0xCDB49C), .41f * v2), .10f, 0, 0); }
            if (On(y, ClassicArt.Wood, out v)) { float w = v * .35f, wv = .05f * Noise.Fbm(uu, w, 2, 4, 4, 8), g = Noise.Fbm(uu, Fr(w + wv), 3, 90, 4, 3), fig = Noise.Fbm(uu, Fr(w + wv), 2, 9, 4, 13), pore = Noise.S(.2f, .4f, Noise.Fbm(uu, w, 14, 260, 2, 33)); return (Vector3.Lerp(Hex(0x5A3620), Hex(0x96643C), Math.Clamp(.45f + 1.1f * fig + .35f * g, 0, 1)) * (1 - .3f * pore), .26f + .12f * pore, 0, -.0004f * pore); }
            if (On(y, ClassicArt.Frieze, out v)) return Painted(frieze.At(Fr(uu * 4), v, 4 * d, 1f / ClassicArt.Frieze.Count));
            if (On(y, ClassicArt.Plate, out v))
            {
                // green iron: two rows of rivets, an edge above and below
                float a = Fr(uu * 32) - .5f, m = a * .125f, h = 0; foreach (float at in new[] { .2f, .8f }) { float dy = (v - at) * .25f, q = MathF.Sqrt(m * m + dy * dy); h = MathF.Max(h, Noise.S(.017f, .008f, q)); } float n = Noise.Fbm(uu, v, 9, 3, 4, 3), f = Noise.Fbm(uu, v, 120, 20, 2, 9);
                float rust = Math.Clamp(.55f * MathF.Max(0, Noise.Fbm(uu, v, 26, 2, 4, 78) - .02f) + .22f * Noise.S(.05f, .9f, h) * Noise.R((int)(uu * 32), 1, 79) + .10f * MathF.Max(0, f), 0, .5f) * MathF.Min(s_Age, 1.5f);
                return (Vector3.Lerp(Hex(0x3C4C43) * (1 + .10f * n + .05f * f + .10f * h), Hex(0x6A4630), rust), .42f + .10f * n + .3f * rust, 0, .006f * h + .0004f * f);
            }
            if (On(y, ClassicArt.Flutes, out _)) { float t0 = Fr((Fr(vv * 16) - .1f) / .8f) /* a drum goes from .1 to .9, see ClassicKit.Column: the next one begins as this one ends */, t = Fr(uu * 32), deep = MathF.Pow(MathF.Max(0, MathF.Sin(t * MathF.PI) - .18f) / .82f, .6f), n = Noise.Fbm(uu, t0, 8, 3, 4, 3), f = Noise.Fbm(uu, t0, 260, 20, 3, 6); float run = Noise.Fbm(uu, t0, 64, 1, 4, 74); return (Aged(Hex(0xE2D9C8) * (1 + .05f * n + .03f * f - .10f * deep), MathF.Max(0, .035f + .30f * deep * (.8f + run) + .16f * run + .08f * n)), .76f, 0, -.021f * deep); }
            if (In(x, y, ClassicArt.Numbers, out u, out v)) return Pic(num, ClassicArt.Numbers, .4f);
            if (In(x, y, ClassicArt.Cafe, out u, out v)) return Pic(signs, ClassicArt.Cafe, .4f, .755f, .995f);
            if (In(x, y, ClassicArt.Tickets, out u, out v)) return Pic(signs, ClassicArt.Tickets, .4f, .505f, .745f);
            if (In(x, y, ClassicArt.Coffer, out u, out v)) return Painted(coffer.At(u, v, 1 / 512f, 1 / 512f));
            if (In(x, y, ClassicArt.Clock, out u, out v)) return Pic(clock, ClassicArt.Clock, .45f);
            if (In(x, y, ClassicArt.Screens, out u, out v)) return Pic(screens, ClassicArt.Screens, .25f);
            if (In(x, y, ClassicArt.Led, out u, out v)) return Pic(led, ClassicArt.Led, .25f);
            if (In(x, y, ClassicArt.Board, out u, out v)) return Pic(board, ClassicArt.Board, .5f);
            if (In(x, y, ClassicArt.Sun, out u, out v)) { float k = sun.At(u, v, 1 / 384f, 1 / 384f).X, bed = Noise.Fbm(u, v, 3, 60, 4, 12); return (Vector3.Lerp(Hex(0x8E7450), Hex(0xF0E5CF), Math.Clamp(.15f + k, 0, 1)) * (1 + .05f * bed), .45f, 0, .05f * k); }
            // the old metal of tall windows: green rust that has run down in streaks, darker where water stands, the bronze here and there still to be seen; a twisted rib; a sash painted nearly black
            if (In(x, y, ClassicArt.Patina, out u, out v)) { float run = Noise.Fbm(u, v * .25f, 7, 2, 4, 301), thin = Noise.Fbm(u, v * .4f, 22, 5, 3, 302), cloud = Noise.Fbm(u, v, 3, 6, 4, 303), t = Math.Clamp(.40f + .45f * run + .12f * thin + .55f * cloud, 0, 1); var c = Vector3.Lerp(Hex(0xC3CFBF), Hex(0x9AAC9B), t); c = Vector3.Lerp(c, Hex(0x74816F), .35f * Noise.S(.18f, .55f, run + .4f * cloud)); c = Vector3.Lerp(c, Hex(0x8A7A5E), .28f * Noise.S(.22f, .5f, thin - .3f * cloud)); return (c, .58f + .05f * thin, .08f, 0); }
            if (In(x, y, ClassicArt.Rope, out u, out v)) { float turn = Fr(v * 32 + u * 1.1f), round = MathF.Sin(turn * MathF.PI), n = Noise.Fbm(u, v, 3, 9, 4, 311), side = MathF.Sin(Math.Clamp(u, 0, 1) * MathF.PI); return (Vector3.Lerp(Hex(0x8F846D), Hex(0xCBC0A8), Math.Clamp(.10f + .60f * round + .35f * side, 0, 1)) * (1 + .10f * n), .74f, .08f, .0014f * round); }
            if (In(x, y, ClassicArt.Dark, out u, out v)) { float n = Noise.Fbm(u, v, 5, 9, 4, 321); return (Vector3.Lerp(Hex(0x3A433D), Hex(0x59645A), Math.Clamp(.35f + .9f * n, 0, 1)), .5f, .1f, .0003f * n); }
            return (Hex(0x4A3826), .5f, 0, 0);
        });
    }

    /// <summary>Another colour on the average, as Skins.Tone does it for the colours of a look: these pictures come after it.</summary>
    static void Mean(Img a, Vector3 to) { Vector3 s = default; foreach (Vector4 c in a.C) s += new Vector3(c.X, c.Y, c.Z); s /= a.C.Length; var by = new Vector3(Tex.Lin(to.X), Tex.Lin(to.Y), Tex.Lin(to.Z)) / s; for (int i = 0; i < a.C.Length; i++) a.C[i] = new Vector4(a.C[i].X * by.X, a.C[i].Y * by.Y, a.C[i].Z * by.Z, a.C[i].W); }

    public static void BakeClassic(string folder, string outFile)
    {
        using var ms = new MemoryStream(); using var bw = new BinaryWriter(ms); int count = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
        void Put(string name, Img a, Func<Img, byte[]> get, int fmt, bool srgb)
        {
            int w = a.W, h = a.H, n = 0; using var data = new MemoryStream(); for (var m = a; ; m = Half(m)) { var px = get(m); data.Write(fmt == 0 ? px : Dxt(px, m.W, m.H, fmt == 5)); n++; if (m.W == 1 && m.H == 1) break; }
            bw.Write(name); bw.Write((byte)fmt); bw.Write(srgb); bw.Write(w); bw.Write(h); bw.Write(n); bw.Write((int)data.Length); bw.Write(data.ToArray()); count++;
        }
        void All(Mat mat, Tex t, float dark, bool relief = true)
        {
            var a = FromTex(t); var half = Half(a); Darken(a, dark); string n = mat.ToString(); Put(n + ".c", a, m => Loosen(Color(m), m), 1, true); Put(n + ".m", half, Mask, 5, false); if (relief) Put(n + ".n", half, Normal, 0, false);
            Console.WriteLine($"{n,-10} {t.W}x{t.H} {clock.ElapsedMilliseconds} ms");
        }
        All(ClassicArt.Block, Blocks(), .62f); All(ClassicArt.Stone, Dressed(), .62f); All(ClassicArt.Travertine, Slabs(), .62f); All(ClassicArt.Art, Ornaments(folder), .66f); All(ClassicArt.Marble, Marble(), .60f, false);
        All(Mat.Wood, WearArt.Boards(), .80f);
        // what the modern station has too, but older; relief and gloss are the same as there
        void Older(Mat mat, Tex t, float dark, int to = 0) { var a = Half(FromTex(t)); if (to != 0) Mean(a, Hex(to)); else Darken(a, dark); Put(mat + ".c", a, m => Loosen(Color(m), m), 1, true); Console.WriteLine($"{mat,-10} {a.W}x{a.H} {clock.ElapsedMilliseconds} ms"); }
        Older(Mat.Concrete, WearArt.Concrete(WearArt.Classic), .6f); Older(Mat.Coping, WearArt.Coping(WearArt.Classic), .6f); Older(Mat.Paver, WearArt.Paver(WearArt.Classic), .6f); Older(Mat.Tactile, WearArt.Tactile(WearArt.Classic), .6f);
        Older(Mat.RoofMetal, WearArt.RoofMetal(WearArt.Classic), 0, 0x5E6A62); Older(Mat.StairTread, WearArt.Tread(WearArt.Classic), 0, 0x827B71);
        Put("FloorTile.n", Flat(4, 4, (x, y) => (default, .5f, 0)), Normal, 0, false);
        bw.Flush(); using var f = File.Create(outFile); f.Write(Encoding.ASCII.GetBytes("SST1")); f.Write(BitConverter.GetBytes(count)); using (var z = new DeflateStream(f, CompressionLevel.SmallestSize, true)) z.Write(ms.GetBuffer(), 0, (int)ms.Length);
        Console.WriteLine($"{count} pictures, {ms.Length / 1048576f:0.0} MB, packed {f.Length / 1048576f:0.0} MB -> {outFile}");
    }
}
