using System;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Draws the bands of Trims. Colours are linear; u is 0..1 along 12 m, v is 0..1 up the band; all of it goes on sideways, and the high bands upwards too.</summary>
static class TrimArt
{
    struct Spot { public Vector3 Color; public float Rough, Metal, Height; public Vector2 Tilt; }

    static float R(int a, int b, int s = 0) => Noise.R(a, b, s);
    static float Fr(float x) => x - MathF.Floor(x);
    static float S(float a, float b, float x) => Noise.S(a, b, x);
    static float Edge(float t, float size) => MathF.Min(t, 1 - t) * size;
    static Vector3 Hex(int h) => new(Tex.Lin((h >> 16 & 255) / 255f), Tex.Lin((h >> 8 & 255) / 255f), Tex.Lin((h & 255) / 255f));

    public static Material[] Make()
    {
        var r = new Material[(int)Mat.Count];
        foreach (Trims.Band band in Trims.All)
        {
            Func<float, float, Spot> f = band.Mat switch
            {
                Mat.TrimTile => (u, v) => Tile(u, v, false), Mat.TrimTileHead => (u, v) => Tile(u, v, true), Mat.TrimClay => (u, v) => Clay(u, v, false), Mat.TrimClayHead => (u, v) => Clay(u, v, true),
                Mat.TrimStone => (u, v) => Stone(u, v, false), Mat.TrimStoneHead => (u, v) => Stone(u, v, true), Mat.TrimZinc => (u, v) => Zinc(u, v, false), Mat.TrimZincHead => (u, v) => Zinc(u, v, true),
                Mat.FrameLight => (u, v) => Sheet(u, v, Hex(0xD9D9D5), 71), Mat.FrameDark => (u, v) => Sheet(u, v, Hex(0x3B4045), 83), Mat.Spandrel => Spandrel, Mat.TrackWall => TrackWall, _ => Soffit,
            };
            int w = Trims.Wide, h = band.Count; var t = new Tex { W = w, H = h, SU = 1, SV = 1, Color = new Vector4[w * h], Nrm = new Vector4[w * h] }; var high = new float[w * h]; var lean = new Vector2[w * h]; float px = Trims.Long / w, py = band.High / h;
            // three by three samples: joints are thinner than a pixel
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    Vector4 c = default; float z = 0, m = 0; Vector2 l = default; const int n = 3; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { Spot s = f((x + (i + .5f) / n) / w, (y + (j + .5f) / n) / h); c += new Vector4(Vector3.Clamp(s.Color, default, Vector3.One), Math.Clamp(s.Rough, .03f, 1f)); z += s.Height; m += s.Metal; l += s.Tilt; }
                    int k = y * w + x; t.Color[k] = c / (n * n); high[k] = z / (n * n); lean[k] = l / (n * n); t.Nrm[k].Z = m / (n * n);
                }
            });
            bool on = band.High == Trims.Wall;
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int up = on ? (y + 1) % h : Math.Min(h - 1, y + 1), dn = on ? (y + h - 1) % h : Math.Max(0, y - 1); float dx = (high[y * w + (x + 1) % w] - high[y * w + (x + w - 1) % w]) / (2 * px), dy = (high[up * w + x] - high[dn * w + x]) / ((on ? 2 : up - dn) * py);
                    Vector2 l = lean[y * w + x]; t.Nrm[y * w + x] = new Vector4(l.X - dx, l.Y - dy, t.Nrm[y * w + x].Z, 0);
                }
            });
            r[(int)band.Mat] = new Material { T = t };
        }
        return r;
    }

    /// <summary>What rain and years do to a wall: streaks that go on from band to band (they depend on u alone, but for a little), and under the coping much more. 0..1.</summary>
    static float Rain(float u, float v, bool head, int s)
    {
        float lines = MathF.Max(0f, .5f * Noise.Fbm(u, .5f, 90, 1, 4, s) + .5f * Noise.Fbm(u, .25f, 260, 1, 3, s + 9)) * (.35f + .65f * MathF.Max(0f, Noise.Fbm(u, .5f, 9, 1, 3, s + 5) + .45f)), broken = 1f + .35f * Noise.Fbm(u, v, 60, head ? 2 : 6, 3, s + 11);
        float under = head ? S(0f, 1f, v) : 0f; return Math.Clamp(lines * broken * (.55f + 1.9f * under) + .16f * under * under, 0f, 1f);
    }

    /// <summary>Glazed tiles of 95 by 45 mm in four shades of sand, a wider joint every 3 m.</summary>
    static Spot Tile(float u, float v, bool head)
    {
        float high = head ? Trims.Head : Trims.Wall; int rows = head ? 24 : 72, j = Math.Min(rows - 1, (int)(v * rows)); float across = u * 120 + (j & 1) * .5f; int i = (int)across % 120; int s = head ? 7 : 3; float x = Fr(across), y = Fr(v * rows);
        float e = MathF.Min(Edge(x, .1f), Edge(y, .05f)) - .0025f, face = S(-.0004f, .0012f, e); float pick = R(i, j, s), id = R(i, j, s + 1);
        Vector3 c = pick < .34f ? Hex(0xB9A58B) : pick < .62f ? Hex(0xAD987D) : pick < .86f ? Hex(0xC4B39B) : Hex(0x9A866D); float cloud = Noise.Fbm(u, v, 14, head ? 2 : 5, 4, 12), rain = Rain(u, v, head, 31);
        c *= .93f + .14f * id; c *= 1f + .10f * cloud - .42f * rain; Vector3 mortar = Hex(0x857A6B) * (1f + .12f * cloud - .35f * rain); float seal = MathF.Abs(Fr(u * 4 + .5f) - .5f) * 3f; bool joint = seal < .006f;
        if (joint) return new Spot { Color = Hex(0x6B6459) * (1f - .3f * rain), Rough = .85f, Height = -.004f };
        float dome = S(0f, .008f, e); return new Spot { Color = Vector3.Lerp(mortar, c, face), Rough = .90f - face * (.52f - .10f * id - .22f * rain), Height = .0032f * face + .0010f * dome, Tilt = face * new Vector2(R(i, j, s + 2) - .5f, R(i, j, s + 4) - .5f) * .045f };
    }

    /// <summary>Earthenware with upright ribs, pieces of 0.3 by 1.2 m in warm grey-brown.</summary>
    static Spot Clay(float u, float v, bool head)
    {
        float high = head ? Trims.Head : Trims.Wall; int rows = head ? 1 : 3, j = Math.Min(rows - 1, (int)(v * rows)), i = (int)(u * 40) % 40, s = head ? 57 : 51; float x = Fr(u * 40), y = Fr(v * rows), ey = Edge(y, 1.2f), ex = Edge(x, .3f);
        float gap = S(.002f, .006f, MathF.Min(ex, ey)); float rib = Fr(u * 240), round = MathF.Sqrt(MathF.Max(0f, 1f - (2f * rib - 1f) * (2f * rib - 1f) / .74f)); bool groove = MathF.Abs(2f * rib - 1f) > .86f;
        float id = R(i, j, s) - .5f, cloud = Noise.Fbm(u, v, 30, head ? 3 : 9, 4, 52), grain = Noise.Fbm(u, v, 700, head ? 70 : 210, 2, 53), rain = Rain(u, v, head, 54);
        Vector3 c = Vector3.Lerp(Hex(0x9C7A62), Hex(0xB08E74), id + .5f) * (1f + .08f * cloud + .07f * grain - .40f * rain); c *= groove ? .42f : .74f + .26f * round;
        return new Spot { Color = Vector3.Lerp(Hex(0x2C2622), c, gap), Rough = .70f + .06f * cloud + .10f * rain, Height = gap * (groove ? 0f : .012f * round) };
    }

    /// <summary>Slabs of pale stone, 1.2 by 0.6 m, one row half a slab further than the next.</summary>
    static Spot Stone(float u, float v, bool head)
    {
        int rows = head ? 2 : 6, j = Math.Min(rows - 1, (int)(v * rows)); float across = u * 10 + (j & 1) * .5f; int i = (int)across % 10, s = head ? 97 : 91; float x = Fr(across), y = Fr(v * rows), e = MathF.Min(Edge(x, 1.2f), Edge(y, .6f)), gap = S(.003f, .007f, e), id = R(i, j, s) - .5f;
        float turn = R(i, j, s + 3), cloud = Noise.Fbm(Fr(u + turn), v, 26, head ? 3 : 8, 5, 92), vein = MathF.Abs(Noise.Fbm(Fr(u + turn * .7f), v, 18, head ? 5 : 14, 4, 93)), grain = Noise.Fbm(u, v, 640, head ? 64 : 192, 2, 94), rain = Rain(u, v, head, 95);
        Vector3 c = Vector3.Lerp(Hex(0xB4AC9D), Hex(0xC9C2B4), id + .5f) * (1f + .13f * cloud + .06f * grain - .46f * rain); c = Vector3.Lerp(Hex(0x9D9180), c, S(0f, .10f, vein) * .35f + .65f);
        return new Spot { Color = Vector3.Lerp(Hex(0x4A463F), c, gap), Rough = .66f + .08f * cloud + .10f * rain, Height = .006f * S(.002f, .010f, e) + .0007f * grain, Tilt = new Vector2(R(i, j, s + 5) - .5f, R(i, j, s + 6) - .5f) * .014f };
    }

    /// <summary>Dark sheet metal with a standing seam every 0.4 m; the sheets are 3.6 m long and end where the neighbour's do not.</summary>
    static Spot Zinc(float u, float v, bool head)
    {
        int k = (int)(u * 30) % 30; float x = Fr(u * 30), ex = Edge(x, .4f), seam = S(.016f, .009f, ex), foot = S(.045f, .018f, ex) * (1 - seam), id = R(k, 1, 111) - .5f; float cloud = Noise.Fbm(u, v, 24, head ? 2 : 6, 5, 112), rain = Rain(u, v, head, 113), dust = Noise.Fbm(u, v, 200, head ? 20 : 60, 3, 114);
        float at = head ? 9f : Fr(v - R(k, 2, 115)) * 3.6f, end = head ? 0f : S(.010f, .004f, MathF.Min(at, 3.6f - at)) * (1 - seam); Vector3 c = Vector3.Lerp(Hex(0x4B4F51), Hex(0x5C6062), id + .5f + .35f * cloud) * (1f + .07f * dust + .45f * rain + .55f * seam - .38f * foot - .5f * end);
        float buckle = Noise.Fbm(u, v, 30, head ? 1 : 3, 2, 116 + k % 3); return new Spot { Color = c, Rough = .40f + .16f * rain + .08f * cloud + .05f * id, Metal = .35f, Height = .022f * seam - .002f * end, Tilt = new Vector2(.05f * buckle + (R(k, 4, 117) - .5f) * .02f, .035f * Noise.Fbm(u, v, 30, head ? 2 : 6, 2, 119)) * (1 - seam) };
    }

    /// <summary>Painted sheets round openings and along the edges of floors: 1.5 m long, not quite even, a little dust and what the rain has left.</summary>
    static Spot Sheet(float u, float v, Vector3 paint, int s)
    {
        int i = (int)(u * 8) % 8; float x = Fr(u * 8), ex = Edge(x, 1.5f), gap = S(.003f, .007f, ex), id = R(i, 0, s) - .5f, cloud = Noise.Fbm(u, v, 40, 3, 4, s + 1), dust = Noise.Fbm(u, v, 420, 32, 2, s + 2), rain = MathF.Max(0f, Noise.Fbm(u, v * .3f, 220, 1, 4, s + 3)) * (.4f + .6f * (1 - v));
        Vector3 c = paint * (1f + .075f * id + .05f * cloud + .025f * dust - .24f * rain); return new Spot { Color = Vector3.Lerp(paint * .16f, c, gap), Rough = .40f + .08f * cloud + .14f * rain, Metal = .06f, Height = .004f * S(.002f, .010f, ex), Tilt = new Vector2((R(i, 1, s) - .5f) * .016f + .010f * cloud, (R(i, 2, s) - .5f) * .012f) * gap };
    }

    /// <summary>Glass painted dark from behind, before the edges of the floors.</summary>
    static Spot Spandrel(float u, float v)
    {
        int i = (int)(u * 8) % 8; float x = Fr(u * 8), ex = Edge(x, 1.5f), ey = Edge(v, 1.2f), gap = S(.004f, .009f, MathF.Min(ex, ey)), id = R(i, 3, 131) - .5f, rain = MathF.Max(0f, Noise.Fbm(u, v * .3f, 200, 1, 4, 132));
        Vector3 c = Hex(0x3E4A50) * (1f + .16f * id + .30f * rain + .06f * Noise.Fbm(u, v, 30, 3, 3, 133)); return new Spot { Color = Vector3.Lerp(Hex(0x0C0D0E), c, gap), Rough = .10f + .14f * rain, Metal = .55f, Height = .003f * gap, Tilt = new Vector2((R(i, 4, 131) - .5f) * .022f + (x - .5f) * .012f, (R(i, 5, 131) - .5f) * .018f) * gap };
    }

    /// <summary>The wall of a platform beside the track: concrete, brown with the iron dust of wheels and brakes, most of all low down; from under the kerb the rain draws it in runs.</summary>
    static Spot TrackWall(float u, float v)
    {
        float x = Fr(u * 6), joint = S(.004f, .010f, Edge(x, 2f)), cloud = Noise.Fbm(u, v, 26, 3, 5, 171), grain = Noise.Fbm(u, v, 500, 50, 2, 172), id = R((int)(u * 6) % 6, 1, 173) - .5f, fall = (1 - v) * 1.2f;
        float reach = Math.Clamp(.34f + 1.3f * Noise.Fbm(u, .4f, 60, 1, 4, 174) + .6f * Noise.Fbm(u, .7f, 240, 1, 3, 175), .05f, 1.1f), run = S(reach, reach * .15f, fall) * Math.Clamp(.55f + 1.4f * Noise.Fbm(u, .2f, 130, 1, 3, 176), 0, 1), low = S(.95f, .15f, v);
        Vector3 c = Hex(0xA19D94) * (1f + .08f * id + .10f * cloud + .06f * grain); c = Vector3.Lerp(c, Hex(0x6E5240), Math.Clamp(.20f + .34f * low + .22f * cloud, 0, .7f)); c = Vector3.Lerp(c, Hex(0x463A30), Math.Clamp(.46f * run + .16f * S(.10f, 0f, fall), 0, .7f));
        return new Spot { Color = Vector3.Lerp(Hex(0x3A322A), c, joint), Rough = .88f, Height = .003f * joint + .0006f * grain };
    }

    /// <summary>Boards of 0.15 m along the band, the colour of oak, for undersides and the reveals of openings.</summary>
    static Spot Soffit(float u, float v)
    {
        int j = Math.Min(9, (int)(v * 10)); float y = Fr(v * 10), off = R(j, 1, 141), run = u * 4 + off; int i = (int)run % 4; float end = Edge(Fr(run), 3f), e = MathF.Min(Edge(y, .15f), end), gap = S(.003f, .007f, e), id = R(i, j, 142); float grain = Noise.Fbm(Fr(u + id), v, 40, 90, 4, 143 + j), fine = Noise.Fbm(Fr(u + id), v, 160, 220, 2, 153);
        Vector3 c = Vector3.Lerp(Hex(0x94714A), Hex(0xB18C60), id) * (1f + .24f * grain + .10f * fine); return new Spot { Color = Vector3.Lerp(Hex(0x1F1811), c, gap), Rough = .56f + .08f * grain, Height = .006f * gap + .0004f * grain };
    }
}
