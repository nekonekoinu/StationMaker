using System;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>One tiling material picture set, made from a function: colour, roughness, metal and height.</summary>
sealed class Tex
{
    public int W, H; public float SU, SV;       // pixels, tile size in metres
    public Vector4[] Color; public Vector4[] Nrm;  // rgb+rough; nx,ny,metal

    public delegate (Vector3 srgb, float rough, float metal, float height) Fn(float u, float v);

    public static Tex Bake(float su, float sv, int w, int h, Fn f)
    {
        var t = new Tex { W = w, H = h, SU = su, SV = sv, Color = new Vector4[w * h], Nrm = new Vector4[w * h] };
        var hgt = new float[w * h]; var met = new float[w * h];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                var (c, r, m, z) = f((x + .5f) / w, (y + .5f) / h);
                t.Color[y * w + x] = new Vector4(Lin(c.X), Lin(c.Y), Lin(c.Z), Math.Clamp(r, .03f, 1)); hgt[y * w + x] = z; met[y * w + x] = m;
            }
        });
        float px = su / w, py = sv / h;
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float dx = (hgt[y * w + (x + 1) % w] - hgt[y * w + (x + w - 1) % w]) / (2 * px), dy = (hgt[(y + 1) % h * w + x] - hgt[(y + h - 1) % h * w + x]) / (2 * py);
                t.Nrm[y * w + x] = new Vector4(-dx, -dy, met[y * w + x], 0);
            }
        });
        return t;
    }

    public static float Lin(float c) { c = Math.Clamp(c, 0, 1); return c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f); }

    public void Sample(Vector2 uv, out Vector4 c, out Vector4 n)
    {
        float x = uv.X / SU, y = uv.Y / SV; x = (x - MathF.Floor(x)) * W - .5f; y = (y - MathF.Floor(y)) * H - .5f;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y); float fx = x - x0, fy = y - y0;
        int x1 = (x0 + 1) % W, y1 = (y0 + 1) % H; if (x0 < 0) x0 += W; if (y0 < 0) y0 += H;
        c = Vector4.Lerp(Vector4.Lerp(Color[y0 * W + x0], Color[y0 * W + x1], fx), Vector4.Lerp(Color[y1 * W + x0], Color[y1 * W + x1], fx), fy);
        n = Vector4.Lerp(Vector4.Lerp(Nrm[y0 * W + x0], Nrm[y0 * W + x1], fx), Vector4.Lerp(Nrm[y1 * W + x0], Nrm[y1 * W + x1], fx), fy);
    }
}

static class Noise
{
    static uint H(int x, int y, int s) { uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177); h = (h ^ (h >> 13)) * 1274126177u; return h ^ (h >> 16); }
    public static float R(int x, int y, int s = 0) => (H(x, y, s) & 0xffffff) / 16777216f;
    static int M(int a, int p) { a %= p; return a < 0 ? a + p : a; }
    /// <summary>Tiling gradient noise, about -1..1. u,v in 0..1, p = cells per tile.</summary>
    public static float G(float u, float v, int pu, int pv, int s = 0)
    {
        float x = u * pu, y = v * pv; int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y); float fx = x - xi, fy = y - yi;
        float D(int i, int j) { float a = R(M(xi + i, pu), M(yi + j, pv), s) * 6.2831853f; return MathF.Cos(a) * (fx - i) + MathF.Sin(a) * (fy - j); }
        float wx = fx * fx * fx * (fx * (fx * 6 - 15) + 10), wy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        float a0 = D(0, 0), a1 = D(1, 0), b0 = D(0, 1), b1 = D(1, 1);
        return 1.5f * ((a0 + (a1 - a0) * wx) * (1 - wy) + (b0 + (b1 - b0) * wx) * wy);
    }
    public static float Fbm(float u, float v, int pu, int pv, int oct = 5, int s = 0) { float r = 0, a = .5f; for (int i = 0; i < oct; i++) { r += a * G(u, v, pu, pv, s + i); pu *= 2; pv *= 2; a *= .5f; } return r; }
    /// <summary>Tiling cells: distance to nearest and second nearest point, id of the nearest.</summary>
    public static (float d1, float d2, float id) Cell(float u, float v, int p, int s = 0)
    {
        float x = u * p, y = v * p; int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y); float a = 9, b = 9, id = 0;
        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
        {
            int cx = M(xi + i, p), cy = M(yi + j, p); float dx = xi + i + R(cx, cy, s) - x, dy = yi + j + R(cx, cy, s + 1) - y, d = dx * dx + dy * dy;
            if (d < a) { b = a; a = d; id = R(cx, cy, s + 2); } else if (d < b) b = d;
        }
        return (MathF.Sqrt(a), MathF.Sqrt(b), id);
    }
    public static float S(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
}

sealed class Material
{
    public Tex T; public Vector3 Base = new(.5f); public float Rough = .5f, Metal; public Vector3 Emit, Glow /* shines, but is lit too, and too weak to light other things */; public Tex Shine /* how much of Glow where, one band of Strips */; public bool Glass, Sign; public float Tint = 1; public bool Thin;
}

static class Materials
{
    static Vector3 C(int hex) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    static Vector3 L(int hex) { var c = C(hex); return new(Tex.Lin(c.X), Tex.Lin(c.Y), Tex.Lin(c.Z)); }
    static float Fr(float x) => x - MathF.Floor(x);
    /// <summary>Distance to the nearest joint of a grid with nu x nv cells per tile, in metres.</summary>
    static float Joint(float u, float v, int nu, int nv, float su, float sv) { float a = Fr(u * nu), b = Fr(v * nv); return MathF.Min(MathF.Min(a, 1 - a) * su / nu, MathF.Min(b, 1 - b) * sv / nv); }

    public static Material[] Make(bool night, Recipe look = null) { Material[] m = Make(night); if (look != null) PluginCheck.Dress(m, look); return m; }

    static readonly Lazy<Material[]> s_Trims = new(TrimArt.Make);

    static Material[] Make(bool night)
    {
        var m = new Material[(int)Mat.Count]; for (int i = 0; i < m.Length; i++) m[i] = new Material();
        void Plain(Mat k, int hex, float r, float metal = 0) => m[(int)k] = new Material { Base = L(hex), Rough = r, Metal = metal };
        void Baked(Mat k, float su, float sv, int w, int h, Tex.Fn f) => m[(int)k] = new Material { T = Tex.Bake(su, sv, w, h, f) };

        m[(int)Mat.Concrete] = new Material { T = WearArt.Concrete(WearArt.Modern) }; m[(int)Mat.Coping] = new Material { T = WearArt.Coping(WearArt.Modern) }; m[(int)Mat.Paver] = new Material { T = WearArt.Paver(WearArt.Modern) }; m[(int)Mat.Tactile] = new Material { T = WearArt.Tactile(WearArt.Modern) };
        Baked(Mat.Wood, 1.2f, 4.8f, 1024, 2048, (u, v) =>
        {
            int k = (int)(u * 12); float x = Fr(u * 12), off = Noise.R(k, 7), end = Fr(v * 2 + off), id = Noise.R(k, (int)MathF.Floor(v * 2 + off) % 2, 3);
            float gap = Noise.S(.05f, .10f, MathF.Min(x, 1 - x)) * Noise.S(.0008f, .002f, MathF.Min(end, 1 - end));
            float grain = Noise.Fbm(Fr(u + id), v, 96, 5, 4, k), ring = MathF.Sin(40 * (x + .25f * Noise.G(u, v, 12, 6, k + 50))) * .5f;
            var c = Vector3.Lerp(C(0xB98C58), C(0xDDB985), id) * (1 + .22f * grain + .05f * ring); return (Vector3.Lerp(C(0x4A3420), c, gap), .52f + .1f * grain, 0, .009f * gap + .0004f * grain);
        });
        m[(int)Mat.RoofMetal] = new Material { T = WearArt.RoofMetal(WearArt.Modern) }; m[(int)Mat.RoofDark] = new Material { T = WearArt.RoofDark(WearArt.Modern) }; m[(int)Mat.StairTread] = new Material { T = WearArt.Tread(WearArt.Modern) };
        Baked(Mat.FloorTile, 2.4f, 2.4f, 1024, 1024, (u, v) =>
        {
            float g = Noise.S(.0008f, .002f, Joint(u, v, 4, 4, 2.4f, 2.4f)); float id = Noise.R((int)(u * 4), (int)(v * 4), 5), sp = Noise.Cell(u, v, 220, 4).id;
            return (Vector3.Lerp(C(0x77736B), C(0xCFCAC0) * (.95f + .04f * id + .09f * sp), g), .16f + .05f * sp + (1 - g) * .4f, 0, .0004f * g);
        });
        Baked(Mat.Ballast, 2, 2, 1024, 1024, (u, v) =>
        {
            var a = Noise.Cell(u, v, 38, 1); var b = Noise.Cell(u, v, 60, 11); float e = Noise.S(0, .35f, a.d2 - a.d1), n = Noise.Fbm(u, v, 3, 3, 4, 7), h = e * (.6f + .4f * a.id);
            return (Vector3.Lerp(C(0x7C7268), C(0x9A948C), a.id) * (.38f + .66f * e) * (1 + .15f * n + .12f * (b.id - .5f)), .93f, 0, .022f * h);
        });
        Baked(Mat.Grass, 6, 6, 1024, 1024, (u, v) => { float n = Noise.Fbm(u, v, 5, 5, 6), f = Noise.Fbm(u, v, 170, 170, 3, 4); return (Vector3.Lerp(C(0x64783A), C(0x93A058), .5f + .35f * n) * (1 + .5f * f), .95f, 0, .02f * f); });
        Baked(Mat.Asphalt, 3, 3, 1024, 1024, (u, v) => { var c = Noise.Cell(u, v, 200, 2); float n = Noise.Fbm(u, v, 3, 3); return (C(0x55565A) * (.85f + .3f * c.id + .1f * n), .9f, 0, .0015f * c.id); });
        Baked(Mat.Plaza, 3.6f, 3.6f, 1024, 1024, (u, v) =>
        {
            int row = (int)(v * 12); float u2 = Fr(u + (row % 2) * .5f / 6), g = Noise.S(.002f, .005f, Joint(u2, v, 6, 12, 3.6f, 3.6f)), id = Noise.R((int)(u2 * 6), row, 4), n = Noise.Fbm(u, v, 4, 4, 5, 3), f = Noise.Fbm(u, v, 220, 220, 2, 6);
            return (Vector3.Lerp(C(0x6B675F), Vector3.Lerp(C(0xA79F92), C(0xBDB5A7), id) * (1 + .07f * n + .08f * f), g), .8f, 0, .002f * g);
        });
        Baked(Mat.Panel, 2, 2, 256, 256, (u, v) => { float n = Noise.Fbm(u, v, 4, 4, 5, 2); return (C(0xD9D8D3) * (1 + .03f * n), .45f + .05f * n, 0, 0); });

        Plain(Mat.WhiteLine, 0xD9D6CA, .6f); Plain(Mat.SteelWhite, 0xDADAD4, .35f); Plain(Mat.SteelDark, 0x33373C, .38f); Plain(Mat.Alu, 0xC4C7C9, .34f, .85f);
        m[(int)Mat.Glass] = new Material { Glass = true, Tint = .955f }; m[(int)Mat.GlassFrit] = new Material { Base = L(0xE9EDEC), Rough = .5f, Thin = true };
        Plain(Mat.NosingDark, 0x2B2C2E, .8f); Plain(Mat.SeatShell, 0x1F5F78, .38f); Plain(Mat.Rubber, 0x222222, .8f); Plain(Mat.Stainless, 0xC9CBCC, .24f, 1);
        Plain(Mat.Sleeper, 0x9C988F, .88f); Plain(Mat.Rail, 0x8A8079, .30f, .9f);
        Plain(Mat.TrainBody, 0xC8CBCD, .30f, .9f); Plain(Mat.TrainStripe, 0x0E8A64, .35f); Plain(Mat.TrainGlass, 0x11161A, .06f); Plain(Mat.TrainDark, 0x3A3D40, .6f);
        Plain(Mat.Leaf, 0x5C7A34, .7f); m[(int)Mat.Leaf].Thin = true; Plain(Mat.Bark, 0x5B4A3A, .95f); Plain(Mat.Skin, 0xC99B7B, .6f); Plain(Mat.ClothA, 0x2F3B52, .9f); Plain(Mat.ClothB, 0x9B3D3A, .9f); Plain(Mat.ClothC, 0xD8D2C4, .9f);
        float e = night ? 16f : 11f; m[(int)Mat.LedWhite] = new Material { Emit = new Vector3(1f, .93f, .84f) * e }; m[(int)Mat.LedWarm] = new Material { Emit = new Vector3(1f, .80f, .58f) * e };
        Plain(Mat.Pane, 0x93A8AD, .24f); m[(int)Mat.LedSoft] = new Material { Base = new(.85f), Glow = new Vector3(1f, .90f, .76f) * (night ? e * GameMaterials.SoftLight : 0f) }; m[(int)Mat.PaneLit] = new Material { Base = m[(int)Mat.Pane].Base, Rough = .24f, Glow = new Vector3(1f, .90f, .76f) * (night ? e * GameMaterials.SoftLight * GameMaterials.Window : 0f) };
        var bands = StripArt.Make(night ? e * GameMaterials.SoftLight : 0f); foreach (Strips.Band b in Strips.All) m[(int)b.Mat] = bands[(int)b.Mat]; var trims = s_Trims.Value; foreach (Trims.Band b in Trims.All) m[(int)b.Mat] = trims[(int)b.Mat];
        m[(int)Mat.Print] = PrintArt.Make(night ? e * GameMaterials.SoftLight : 0f); m[(int)Mat.Sign] = new Material { Sign = true, Rough = .35f }; m[(int)Mat.Name] = m[(int)Mat.Sign];
        return m;
    }
}
