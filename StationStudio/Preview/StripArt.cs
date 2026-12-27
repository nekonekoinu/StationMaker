using System;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Draws the bands of Strips: windows with frames, blinds and light behind them, panels, stone, louvres.</summary>
static class StripArt
{
    /// <summary>What one spot of a band is made of. Colour and light are linear; tilt = how far the surface leans besides its relief.</summary>
    struct Spot { public Vector3 Color; public float Rough, Metal, Height; public Vector2 Tilt; public Vector3 Glow; }

    const int W = 2048;
    static float R(int a, int b, int s = 0) => Noise.R(a, b, s);
    static float Fr(float x) => x - MathF.Floor(x);
    static float S(float a, float b, float x) => Noise.S(a, b, x);
    static Vector3 Grey(float v) => new(v);

    public static Material[] Make(float glow)
    {
        var r = new Material[(int)Mat.Count];
        foreach (Strips.Band band in Strips.All)
        {
            Func<float, float, Spot> f = band.Mat switch
            {
                Mat.WindowA => (u, v) => Window(u, v, 0), Mat.WindowB => (u, v) => Window(u, v, 1), Mat.WindowC => (u, v) => Window(u, v, 2), Mat.Display => Display,
                Mat.CladLight => CladLight, Mat.CladStone => Stone, Mat.CladDark => CladDark, Mat.Louvre => Louvre, Mat.GlowBand => Glow, _ => CladGlass,
            };
            int w = W, h = band.Count; var t = new Tex { W = w, H = h, SU = 1, SV = 1, Color = new Vector4[w * h], Nrm = new Vector4[w * h] }; var g = new Tex { W = w, H = h, SU = 1, SV = 1, Color = new Vector4[w * h], Nrm = new Vector4[w * h] };
            var high = new float[w * h]; var lean = new Vector2[w * h]; float px = Strips.Long / w, py = band.High / h;
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++) { Spot s = f((x + .5f) / w, (y + .5f) / h); int i = y * w + x; t.Color[i] = new Vector4(Vector3.Clamp(s.Color, default, Vector3.One), Math.Clamp(s.Rough, .03f, 1f)); high[i] = s.Height; lean[i] = s.Tilt; t.Nrm[i].Z = s.Metal; g.Color[i] = new Vector4(s.Glow, 0); }
            });
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int up = Math.Min(h - 1, y + 1), dn = Math.Max(0, y - 1); float dx = (high[y * w + (x + 1) % w] - high[y * w + (x + w - 1) % w]) / (2 * px), dy = (high[up * w + x] - high[dn * w + x]) / ((up - dn) * py); Vector2 l = lean[y * w + x];
                    t.Nrm[y * w + x] = new Vector4(l.X - dx, l.Y - dy, t.Nrm[y * w + x].Z, 0);
                }
            });
            r[(int)band.Mat] = new Material { T = t, Shine = g, Glow = new Vector3(glow) };
        }
        return r;
    }

    static readonly Vector3 Warm = new(1f, .74f, .46f), Soft = new(1f, .89f, .74f), Cool = new(.93f, .97f, 1f);

    /// <summary>A mirror that leans its own way, and is not quite flat.</summary>
    static Vector2 Pane(int id, float x, float y, int s) => new((R(id, 1, s) - .5f) * .030f + (x - .5f) * .016f * (R(id, 2, s) < .5f ? -1 : 1), (R(id, 3, s) - .5f) * .026f + (y - .5f) * .014f);

    /// <summary>A storey of glass, 3 m high; kind 0 has a rail and a pane that opens below, 1 a rail above, 2 is one tall pane.</summary>
    static Spot Window(float u, float v, int kind)
    {
        int seed = 100 + kind * 37, bay = Math.Min(15, (int)(u * 16)); float x = Fr(u * 16), y = v * 3f, ex = MathF.Min(x, 1 - x) * 1.5f, ey = MathF.Min(y, 3f - y);
        float rail = kind == 0 ? .86f : kind == 1 ? 2.32f : -9f; bool half = kind == 1 && R(bay, 7, seed) < .35f;      // some have a post in the middle
        float frame = MathF.Min(MathF.Min(ex - .040f, ey - .050f), MathF.Abs(y - rail) - .030f); if (half && y < rail) frame = MathF.Min(frame, MathF.Abs(x - .5f) * 1.5f - .025f);
        var s = new Spot();
        if (frame < 0f) { s.Color = new(.030f, .033f, .037f); s.Rough = .42f; s.Metal = .55f; s.Height = .020f; return s; }
        int pane = bay * 4 + (y > rail ? 1 : 0) + (half && x > .5f ? 2 : 0); float tone = .86f + .28f * R(pane, 5, seed), edge = S(0f, .035f, frame);
        var glass = new Vector3(.150f, .190f, .215f) * tone; s.Color = glass * (.75f + .25f * edge); s.Metal = .86f; s.Rough = .075f + .03f * R(pane, 6, seed); s.Tilt = Pane(pane, x, y / 3f, seed); s.Height = 0f;
        // blinds, seen through the glass
        float draw = R(bay / (R(bay / 4, 1, seed) < .5f ? 2 : 1), 11, seed), drop = draw < .52f ? 0f : draw < .80f ? .30f + 1.6f * (draw - .52f) / .28f : draw < .93f ? 1.95f : 3f; bool behind = 3f - y < drop;
        if (behind) { float slat = Fr(y / .075f); s.Color = Vector3.Lerp(s.Color, new Vector3(.27f, .27f, .255f) * (.88f + .20f * slat) * (.9f + .2f * R(bay, 12, seed)), .72f); s.Metal = .22f; s.Rough = .12f; }
        // light: a room is two or three windows wide
        int room = (bay * 3 + kind * 2) / (R(kind, bay / 5, 77) < .5f ? 7 : 5); float on = R(room, 21, seed); if (on > .47f) { if (on > .86f) s.Glow = Soft * .010f; return s; }
        Vector3 hue = R(room, 22, seed) < .34f ? Warm : R(room, 23, seed) < .75f ? Soft : Cool; float power = .055f + .10f * R(room, 24, seed) + .03f * R(bay, 25, seed), light = power * (.62f + .50f * y / 3f);
        light *= 1f - .45f * S(.95f, .35f, y - .28f * Noise.Fbm(u, .3f, 48, 1, 3, seed)) * (kind == 2 ? .3f : 1f);       // desks, plants, somebody's back
        if (!behind) { float lamp = S(.030f, .012f, MathF.Abs(y - 2.56f)) * S(.10f, .16f, MathF.Min(x, 1 - x)); light += lamp * power * 1.6f * (R(room, 26, seed) < .7f ? 1 : 0); light *= .95f + .12f * Noise.Fbm(u, v, 40, 6, 3, seed + 3); }
        else { light *= .55f + .12f * Fr(y / .075f); hue = Vector3.Lerp(hue, Warm, .35f); }
        s.Glow = hue * light * (.80f + .20f * edge); return s;
    }

    /// <summary>The glass of shops, 3 m high: large panes with film on them, soft shapes and posters behind.</summary>
    static Spot Display(float u, float v)
    {
        int bay = Math.Min(7, (int)(u * 8)); float x = Fr(u * 8), y = v * 3f, ex = MathF.Min(x, 1 - x) * 3f, ey = MathF.Min(y, 3f - y), frame = MathF.Min(MathF.Min(ex - .035f, ey - .045f), MathF.Abs(y - 2.45f) - .028f); var s = new Spot();
        if (frame < 0f) { s.Color = new(.030f, .033f, .037f); s.Rough = .42f; s.Metal = .55f; s.Height = .020f; return s; }
        int pane = bay * 2 + (y > 2.45f ? 1 : 0); s.Tilt = Pane(pane, x, y / 3f, 9) * .7f; s.Rough = .10f; s.Metal = .62f; s.Color = new Vector3(.17f, .20f, .215f) * (.9f + .2f * R(pane, 5, 9));
        Vector3 hue = R(bay, 1, 41) < .5f ? Soft : Vector3.Lerp(Soft, Warm, .55f); float light = .085f + .065f * R(bay, 2, 41);
        if (y > 2.45f) { s.Glow = hue * light * 1.25f; return s; }
        // shapes behind film: racks, tables, people waiting; none has a sharp edge
        float n = Noise.Fbm(u, v * .5f, 26, 4, 3, 5), low = S(1.35f + .5f * R(bay, 3, 41) + .5f * n, .55f + .4f * n, y); light *= 1.08f - .52f * low; light *= .92f + .16f * y / 2.45f;
        // a poster in some
        float px = R(bay, 4, 41) * .5f + .22f, dx = MathF.Abs(x - px) * 3f, dy = MathF.Abs(y - 1.35f); bool poster = R(bay, 5, 41) < .30f && dx < .42f && dy < .62f;
        if (poster) { int c = (int)(R(bay, 6, 41) * 5); Vector3 k = c switch { 0 => new(.52f, .13f, .10f), 1 => new(.09f, .21f, .34f), 2 => new(.50f, .36f, .12f), 3 => new(.12f, .28f, .19f), _ => new(.50f, .47f, .42f) }; float art = .75f + .5f * Noise.Fbm(u, v, 60, 9, 3, 13); s.Color = k * .75f * art; s.Metal = .05f; s.Rough = .16f; s.Glow = Vector3.Lerp(k, Grey(.4f), .25f) * light * art; return s; }
        s.Color = Vector3.Lerp(s.Color, Grey(.20f), .25f * S(2.4f, 0f, y)); s.Glow = hue * light; return s;
    }

    /// <summary>Dirt that the rain has carried down from the joints: 0..1.</summary>
    static float Rain(float u, float v, int s) => MathF.Max(0f, Noise.Fbm(u, v, 160, 2, 3, s)) * (.4f + .6f * MathF.Max(0f, Noise.Fbm(u, .5f, 24, 1, 3, s + 5) + .4f));

    /// <summary>Aluminium panels, 1.5 by 1.3 m, warm white.</summary>
    static Spot CladLight(float u, float v)
    {
        int i = (int)(u * 16), j = (int)(v * 3); float x = Fr(u * 16), y = Fr(v * 3), e = MathF.Min(MathF.Min(x, 1 - x) * 1.5f, MathF.Min(y, 1 - y) * 1.3f), gap = S(.005f, .012f, e), id = R(i, j, 3) - .5f; float rain = Rain(u, v, 31) * (.55f + .45f * (1 - y));
        var c = new Vector3(.545f, .535f, .505f) * (1f + .085f * id - .22f * rain + .03f * Noise.Fbm(u, v, 48, 8, 3, 4)); return new Spot { Color = Vector3.Lerp(new(.05f, .05f, .05f), c, gap), Rough = .36f + .10f * rain + .04f * id, Metal = .12f, Height = .010f * S(.004f, .016f, e), Tilt = new((R(i, j, 5) - .5f) * .012f, (R(i, j, 6) - .5f) * .012f) };
    }

    /// <summary>The same in graphite, one row of 1.5 m.</summary>
    static Spot CladDark(float u, float v)
    {
        int i = (int)(u * 16); float x = Fr(u * 16), e = MathF.Min(MathF.Min(x, 1 - x) * 1.5f, MathF.Min(v, 1 - v) * 1.5f), gap = S(.005f, .012f, e), id = R(i, 2, 13) - .5f, rain = Rain(u, v, 51);
        var c = new Vector3(.060f, .064f, .070f) * (1f + .22f * id + .55f * rain + .10f * Noise.Fbm(u, v, 48, 3, 3, 14)); return new Spot { Color = Vector3.Lerp(new(.010f, .010f, .011f), c, gap), Rough = .34f + .16f * rain + .05f * id, Metal = .42f, Height = .010f * S(.004f, .016f, e), Tilt = new((R(i, 0, 15) - .5f) * .012f, (R(i, 0, 16) - .5f) * .012f) };
    }

    /// <summary>Limestone in rows of 0.6 m, slabs of 1.2 m.</summary>
    static Spot Stone(float u, float v)
    {
        int j = (int)(v * 5); float across = u * 20 + (j % 2) * .5f; int i = (int)across % 20; float x = Fr(across), y = Fr(v * 5), e = MathF.Min(MathF.Min(x, 1 - x) * 1.2f, MathF.Min(y, 1 - y) * .6f), gap = S(.003f, .008f, e), id = R(i, j, 23) - .5f;
        float cloud = Noise.Fbm(Fr(u + R(i, j, 24)), v, 40, 5, 4, 25), grain = Noise.Fbm(u, v, 420, 52, 2, 26), rain = Rain(u, v, 71); var c = Vector3.Lerp(new(.430f, .375f, .300f), new(.475f, .430f, .360f), id + .5f) * (1f + .13f * cloud + .07f * grain - .20f * rain);
        return new Spot { Color = Vector3.Lerp(new(.085f, .075f, .063f), c, gap), Rough = .74f + .08f * cloud, Metal = 0f, Height = .007f * S(.002f, .012f, e) + .0006f * grain };
    }

    /// <summary>Blades one above the other, 12.5 cm apart.</summary>
    static Spot Louvre(float u, float v)
    {
        float t = Fr(v * 12), x = Fr(u * 16), ex = MathF.Min(x, 1 - x) * 1.5f; if (ex < .035f) return new Spot { Color = new(.055f, .058f, .063f), Rough = .42f, Metal = .5f, Height = .03f };
        float blade = S(.0f, .10f, t) * S(1f, .72f, t); return new Spot { Color = Vector3.Lerp(new(.006f, .006f, .007f), new Vector3(.105f, .110f, .118f) * (.65f + .5f * t), blade), Rough = .46f, Metal = .45f, Tilt = new(0f, -.55f * blade), Height = 0f };
    }

    /// <summary>A band of light behind milky glass, in lengths of 1.5 m.</summary>
    static Spot Glow(float u, float v)
    {
        float x = Fr(u * 16), ex = MathF.Min(x, 1 - x) * 1.5f, joint = S(.004f, .014f, ex), y = MathF.Min(v, 1 - v); return new Spot { Color = new Vector3(.62f, .59f, .53f) * (.25f + .75f * joint), Rough = .30f, Metal = 0f, Glow = new Vector3(1f, .77f, .46f) * (.75f * (.55f + .45f * S(0f, .4f, y)) * (.35f + .65f * joint)) };
    }

    /// <summary>Dark glass before a floor: like the windows, but nothing is ever seen behind it.</summary>
    static Spot CladGlass(float u, float v)
    {
        int bay = (int)(u * 16); float x = Fr(u * 16), e = MathF.Min(MathF.Min(x, 1 - x) * 1.5f - .022f, MathF.Min(v, 1 - v) * 1.2f - .012f); if (e < 0f) return new Spot { Color = new(.030f, .033f, .037f), Rough = .42f, Metal = .55f, Height = .014f };
        return new Spot { Color = new Vector3(.105f, .130f, .148f) * (.88f + .24f * R(bay, 3, 61)), Rough = .10f, Metal = .80f, Tilt = Pane(bay, x, v, 61) };
    }
}
