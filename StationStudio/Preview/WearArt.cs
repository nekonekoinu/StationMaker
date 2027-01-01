using System;
using System.Numerics;

namespace StationStudio.Preview;

/// <summary>
/// Paving, kerbs, concrete, stairs and roofs as they get with the years. Where dirt gathers was looked up in photographs of real stations:
/// on paving in the joints, as drips and trodden gum, and in clouds where nobody walks; on the yellow strip between the studs; on a wall beside the track as brown iron dust, in runs from under the kerb;
/// on sheet roofs in streaks down the slope, at the foot of the seams and where sheets end, and every sheet is a little different.
/// age: 0 = new, 1 = the classic station, Modern = the modern one. The pictures cover several metres, or the same stain would come back at every step.
/// </summary>
static class WearArt
{
    public const float Modern = .5f, Classic = 1f;
    static Vector3 C(int hex) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    static readonly Vector3 s_Soot = C(0x48423A), s_Iron = C(0x6A4A34), s_Rust = C(0x7A4A2C), s_Moss = C(0x5C5E44);
    static float Fr(float x) => x - MathF.Floor(x);
    static float S(float a, float b, float x) => Noise.S(a, b, x);
    static float Up(float x) => MathF.Max(0, x);
    static float Joint(float u, float v, int nu, int nv, float su, float sv) { float a = Fr(u * nu), b = Fr(v * nv); return MathF.Min(MathF.Min(a, 1 - a) * su / nu, MathF.Min(b, 1 - b) * sv / nv); }
    static Vector3 Dirt(Vector3 c, Vector3 with, float much) => Vector3.Lerp(c, with, Math.Clamp(much, 0, .85f));

    /// <summary>Noise that goes on from any cell of the picture into any other one (n by n of them), as Scatter puts them together: along the edges of a cell it is the same for all, and weaker: a strong one was seen as a grid.</summary>
    const float Quiet = .75f;
    static float Cloud(float u, float v, int pu, int pv, int oct, int s, int n)
    {
        float x = Fr(u * n), y = Fr(v * n), w = S(0, .26f, MathF.Min(MathF.Min(x, 1 - x), MathF.Min(y, 1 - y))); float edge = w < 1 ? Noise.Fbm(x, y, Math.Max(1, pu / n), Math.Max(1, pv / n), oct, s + 500) : 0, own = w > 0 ? Noise.Fbm(u, v, pu, pv, oct, s) : 0;
        return (edge * Quiet * (1 - w) + own * w) / MathF.Sqrt(w * w + (1 - w) * (1 - w));
    }

    /// <summary>Round spots in a grid of nu by nv cells, not in every one: 1 in the middle of a spot. least and most: the radius in metres.</summary>
    static float Spots(float u, float v, int nu, int nv, float su, float sv, float share, float least, float most, float soft, int s, int cells = 0)
    {
        float x = u * nu, y = v * nv, best = 0; int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
        {
            int cx = ((xi + i) % nu + nu) % nu, cy = ((yi + j) % nv + nv) % nv; if (Noise.R(cx, cy, s) > share) continue;
            float dx = (xi + i + .15f + .7f * Noise.R(cx, cy, s + 1) - x) * su / nu, dy = (yi + j + .15f + .7f * Noise.R(cx, cy, s + 2) - y) * sv / nv, r = least + (most - least) * Noise.R(cx, cy, s + 3); if (cells > 0 && Cut((xi + i + .15f + .7f * Noise.R(cx, cy, s + 1)) / nu, su, r) | Cut((yi + j + .15f + .7f * Noise.R(cx, cy, s + 2)) / nv, sv, r)) continue; float d = MathF.Sqrt(dx * dx + dy * dy);
            best = MathF.Max(best, S(r, r * (1 - soft), d) * (.55f + .45f * Noise.R(cx, cy, s + 4)));
        }
        return best;

        bool Cut(float at, float size, float r) { float e = Fr(at * cells); return MathF.Min(e, 1 - e) * size / cells < r; }      // it would end at the edge of a cell
    }

    public static Tex Concrete(float age) => Tex.Bake(8, 8, 2048, 2048, (u, v) =>
    {
        float n = Noise.Fbm(u, v, 8, 8), f = Noise.Fbm(u, v, 128, 128, 3, 9), st = Noise.Fbm(u, v, 48, 4, 4, 5), pore = S(.16f, .05f, Noise.Cell(u, v, 180, 3).d1) * (Noise.Cell(u, v, 180, 3).id > .8f ? 1 : 0);
        float cloud = Noise.Fbm(u, v, 5, 5, 5, 61), run = Up(Noise.Fbm(u, v, 64, 2, 4, 63)) * Up(.35f + 1.6f * Noise.Fbm(u, v, 6, 3, 3, 65));
        var c = C(0xA9A8A2) * (1 + .09f * n + .06f * f + .08f * st - .35f * pore); c = Dirt(c, s_Soot, age * (.07f + .26f * Up(cloud + .08f) + .75f * run + .04f * f)); c = Dirt(c, s_Iron, age * .20f * Up(Noise.Fbm(u, v, 7, 4, 4, 67) - .05f));
        float x = Fr(u * 2), g = S(.003f, .009f, MathF.Min(x, 1 - x) * 4); c *= .70f + .30f * g;      // a joint every four metres, where Scatter may cut
        return (c, .86f + .08f * n, 0, .0006f * f - .003f * pore + .002f * g);
    });

    public static Tex Coping(float age) => Tex.Bake(2, 8, 1024, 4096, (u, v) =>
    {
        int k = (int)(v * 4); float t = v * 4, j = MathF.Min(Fr(t), 1 - Fr(t)) * 2, n = Noise.Fbm(u, v, 5, 20), f = Noise.Fbm(u, v, 160, 640, 2, 3), g = S(.004f, .008f, j), id = Noise.R(k, 3, 7) - .5f, cloud = Noise.Fbm(u, v, 3, 11, 5, 21);
        float rib = MathF.Abs(Fr(v * 200) - .5f) < .2f && Fr(u) > .05f && Fr(u) < .16f ? 1 : 0, halo = S(.10f, .0f, j), spot = Spots(u, v, 6, 24, 2, 8, .30f, .010f, .028f, .35f, 31);
        var c = C(0xBDBBB4) * (1 + .09f * n + .05f * f + .07f * id * (.4f + age)); c = Dirt(c, s_Soot, age * (.09f + .30f * Up(cloud + .05f) + .20f * halo * (.6f + 1.2f * Up(cloud + .3f)) + .34f * spot)); c = Dirt(c, s_Iron, age * (.10f + .34f * Up(Noise.Fbm(u, v, 4, 9, 4, 25))));
        return (Vector3.Lerp(Vector3.Lerp(C(0x55534F), s_Soot * .62f, age), c, g), .84f, 0, .004f * g + .0004f * f + .0015f * rib);
    });

    public static Tex Paver(float age) => Tex.Bake(4.8f, 4.8f, 2048, 2048, (u, v) =>
    {
        const int N = Scatter.PaverCells; float j = Joint(u, v, 16, 16, 4.8f, 4.8f), g = S(.0015f, .0045f, j); int a = (int)(u * 16), b = (int)(v * 16); float id = Noise.R(a, b, 2), n = Cloud(u, v, 8, 8, 5, 4, N), f = Noise.Fbm(u, v, 400, 400, 2, 1);
        // clouds of dust, the joints with what lies in them, drips and gum, and now and then a slab that was put in later
        float cloud = Cloud(u, v, 4, 4, 5, 41, N), fine = Cloud(u, v, 24, 24, 4, 43, N), halo = S(.030f, .0f, j), gum = Spots(u, v, 13, 13, 4.8f, 4.8f, .25f, .010f, .024f, .30f, 45, N), spill = Spots(u, v, 5, 5, 4.8f, 4.8f, .60f, .10f, .30f, .75f, 47, N) * Math.Clamp(.7f + 1.5f * fine, 0, 1); bool later = Noise.R(a, b, 49) > .985f;
        var c = C(0xA6A39C) * (.93f + .13f * id + .07f * n + .07f * f);
        c = Dirt(c, s_Soot, age * (later ? .02f : .12f + .40f * Up(cloud + .06f) + .12f * fine + .16f * halo * (.5f + Up(cloud + .4f)) + .15f * (Noise.R(a, b, 51) - .5f) + .24f * spill) + age * .52f * gum);
        return (Vector3.Lerp(Vector3.Lerp(C(0x6A6760), s_Soot * .72f, age), c, g), .72f + .1f * n, 0, .0015f * g + .0002f * f);
    });

    public static Tex Tactile(float age) => Tex.Bake(1.2f, 4.8f, 1024, 4096, (u, v) =>
    {
        float j = Joint(u, v, 3, 16, 1.2f, 4.8f), g = S(.001f, .003f, j); float cu = Fr(u * 3) * .4f, cv = Fr(v * 16) * .3f; int k = (int)(v * 16), l = (int)(u * 3);   // 0.3 m of studs, then the inner line
        float hgt = 0; if (cu < .30f) { float du = Fr(cu / .06f) - .5f, dv = Fr(cv / .06f) - .5f, r = MathF.Sqrt(du * du + dv * dv) * .06f; hgt = S(.0135f, .0085f, r); }
        else hgt = S(.016f, .010f, MathF.Abs(cu - .35f)) * S(.0f, .008f, MathF.Min(cv, .3f - cv));
        // shoes keep the tops clean; the rest stays between them
        float n = Noise.Fbm(u, v, 4, 16, 5, 6), cloud = Noise.Fbm(u, v, 2, 7, 5, 71), id = Noise.R(k, l, 73) - .5f; var c = Vector3.Lerp(C(0xE3B21C), C(0xC79E3A), .55f * age) * (1 + .10f * n + .05f * hgt + .10f * age * id);
        c = Dirt(c, s_Soot, age * ((.08f + .14f * Up(cloud + .15f)) * (1 - .45f * hgt) + .24f * (1 - hgt) * Math.Clamp(.62f + .6f * cloud, 0, 1)));
        return (Vector3.Lerp(Vector3.Lerp(C(0x7A6420), s_Soot * .8f, .6f * age), c, g), .62f, 0, .005f * hgt + .001f * g);
    });

    public static Tex Tread(float age) => Tex.Bake(2.4f, 2.4f, 1024, 1024, (u, v) =>
    {
        float n = Noise.Fbm(u, v, 12, 12), f = Noise.Cell(u, v, 120, 2).id, cloud = Noise.Fbm(u, v, 5, 5, 5, 81), gum = Spots(u, v, 8, 8, 2.4f, 2.4f, .14f, .009f, .018f, .3f, 83);
        return (Dirt(C(0x8E8C88) * (.94f + .1f * n + .12f * f), s_Soot, age * (.08f + .38f * Up(cloud + .08f) + .4f * gum)), .7f, 0, .0002f * f);
    });

    /// <summary>What is on a sheet roof: x across the sheets, y down the slope; seam and end: how near these are, 0..1. The streaks begin somewhere and run out.</summary>
    static Vector3 Roofed(Vector3 c, float u, float v, float seam, float foot, float end, float below, int k, int sheet, float age)
    {
        float streak = Up(Noise.Fbm(u, v, 110, 3, 4, 91) + .05f) * Up(.30f + 1.5f * Noise.Fbm(u, v, 14, 3, 3, 93)), cloud = Noise.Fbm(u, v, 5, 5, 5, 95), fine = Noise.Fbm(u, v, 60, 60, 3, 97), rusty = Noise.R(k, sheet, 99) > .68f ? 1 : .18f;
        c *= 1 + age * (.12f * (Noise.R(k, 9, 101) - .5f) + .10f * (Noise.R(k, sheet, 102) - .5f));
        c = Dirt(c, s_Soot, age * (.05f + .28f * Up(cloud + .05f) + 1.25f * streak + .26f * foot * (.6f + 1.5f * Up(cloud + .2f)) + .07f * fine)); c = Dirt(c, s_Moss, age * .30f * Up(Noise.Fbm(u, v, 9, 6, 5, 103) - .10f));
        // where a sheet ends water stays; to both sides, as nothing here says which way is down
        return Dirt(c, s_Rust, age * rusty * (.45f * end + .62f * below * Up(.2f + 2f * Noise.Fbm(u, v, 90, 3, 3, 105))) * (1 - .5f * seam));
    }

    public static Tex RoofMetal(float age) => Tex.Bake(7.2f, 7.2f, 2048, 1024, (u, v) =>
    {
        int k = (int)(u * 16) % 16; float x = Fr(u * 16), s = MathF.Min(x, 1 - x) * .45f, seam = S(.016f, .008f, s), foot = S(.060f, .018f, s) * (1 - seam), n = Noise.Fbm(u, v, 12, 8, 5, 2), d = Noise.Fbm(u, v, 80, 6, 3, 8);
        float along = v * 2 + Scatter.End(k) / 8f, at = Fr(along) * 3.6f, end = S(.016f, .006f, MathF.Min(at, 3.6f - at)) * (1 - seam), below = S(.60f, 0f, MathF.Min(at, 3.6f - at));
        return (Roofed(C(0x5E676D) * (1 + .07f * n + .06f * d + .12f * seam - .26f * age * end), u, v, seam, foot, end, below, k, (int)along % 2, age), .38f + .08f * n + .10f * age * Up(d), .55f, .025f * seam);
    });

    /// <summary>The same sheets in dark steel: every strip a little different, ends of sheets, streaks the rain has left, not quite flat between the seams.</summary>
    public static Tex RoofDark(float age) => Tex.Bake(7.2f, 7.2f, 2048, 1024, (u, v) =>
    {
        int k = (int)(u * 16) % 16; float x = Fr(u * 16), s = MathF.Min(x, 1 - x) * .45f, seam = S(.024f, .014f, s), foot = S(.060f, .024f, s) * (1 - seam);
        float along = v * 2 + Scatter.End(k) / 8f, at = Fr(along) * 3.6f, end = S(.014f, .006f, MathF.Min(at, 3.6f - at)) * (1 - seam), below = S(.60f, 0f, MathF.Min(at, 3.6f - at)), id = Noise.R(k, 5, 17) - .5f;
        float n = Noise.Fbm(u, v, 12, 10, 5, 2), rain = Noise.Fbm(u, v, 56, 4, 2, 21), dust = Noise.Fbm(u, v, 240, 180, 3, 33);
        var c = C(0x41474D) * (1 + .10f * id + .10f * n + .07f * rain + .05f * dust + .75f * seam - .42f * foot - .40f * end); c = Vector3.Lerp(c, C(0x6E6A62), age * .30f * Up(Noise.Fbm(u, v, 100, 3, 4, 91) + .05f));     // on what is dark dust is seen, not soot
        return (Roofed(c, u, v, seam, 0, end, below, k, (int)along % 2, age * .7f), .48f + .12f * n + .08f * rain + .05f * id - .06f * seam, .5f, .025f * seam - .003f * end + .0035f * n);
    });

    /// <summary>The painted boards under a classic roof: grey from smoke along the joints, and rings where it once came through.</summary>
    public static Tex Boards() => Tex.Bake(4.8f, 4.8f, 1024, 1024, (u, v) =>
    {
        int k = (int)(u * 32); float x = Fr(u * 32), j = MathF.Min(x, 1 - x) * .15f, g = S(.0015f, .006f, j), id = Noise.R(k, 3, 7), n = Noise.Fbm(u, v, 12, 5, 4, 3), run = Noise.Fbm(u, v, 160, 4, 3, 9), cloud = Noise.Fbm(u, v, 3, 3, 5, 111), wet = Noise.Fbm(u, v, 11, 3, 5, 113), ring = S(.05f, .0f, MathF.Abs(wet - .24f));
        var c = C(0xCFC5AD) * (.96f + .07f * id + .04f * n + .03f * run); c = Dirt(c, s_Soot, .07f + .30f * Up(cloud + .08f) + .12f * S(.035f, 0, j) + .20f * Up(run) * Up(.5f + cloud)); c = Dirt(c, C(0x8A6A45), .09f * ring + .10f * S(.18f, .30f, wet));
        return (c * (.62f + .38f * g), .62f, 0, .004f * g);
    });
}
