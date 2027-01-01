using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The station house of a station on the ground: it stands beside the tracks at the back of a side platform, and people walk from the
    /// street through its hall and the gates straight onto the platform. A hall with a steep gable towards the street, its front of glass
    /// with wooden bars and a clock in the gable, and two low wings: the waiting room and the office.
    /// People walk through it as through a gate house (GateHouse), only that it is deeper.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>Half of the house along the track, how deep it is, how much farther from the track than others its square is, and how far it has to be from the ends of its section.</summary>
        public const float HouseHalf = 9f, HouseDepth = 6.2f, HouseOut = 4f, HouseSide = 14f;
        const float HouseLanding = 1.3f;                // before its door, at the height of the floor
        const float HallHalf = 4f;                      // of the hall in its middle
        const float HouseLink = 0.95f;                  // so far from the platform a low roof joins the house to the canopy
        const float WingTop = 3.30f, WingUnder = 2.78f; // the wings' roof, over the floor
        const float GableEave = 4.0f, GableRidge = 7.0f, GableOut = 0.45f, GableEnd = 2.0f;   // the hall's roof: underside at the eaves and at the ridge, beyond the walls, over the steps

        /// <summary>In the frame of the platform's face, like GateHouse.</summary>
        static void StationHouse(MeshBuilder b, StationSpec s, float street)
        {
            float h = s.PlatformTop, o = s.Outer, w = o + HouseDepth, c = GateAt(s), z0 = c - HouseHalf, z1 = c + HouseHalf, f = h + 0.004f, under = MathF.Min(street, 0f) - 0.6f, a = o + HouseLink;
            // floor and base
            b.Box(o - 0.02f, w + 0.05f, under, h, z0 - 0.05f, z1 + 0.05f, Mat.Concrete, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
            b.UVOrigin = Q(o, z0); b.Quad(P(o - 0.28f, f, z0), P(w + 0.05f, f, z0), P(w + 0.05f, f, z1), P(o - 0.28f, f, z1), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero;
            // the low roof between the canopy and the house
            float y = h + WingUnder; b.Quad(P(o - 0.05f, y, z0 - 0.3f), P(a, y, z0 - 0.3f), P(a, y, z1 + 0.3f), P(o - 0.05f, y, z1 + 0.3f), -Vector3.UnitY, Mat.Wood);
            b.SwapUV = true; b.Quad(P(o - 0.05f, y + 0.2f, z0 - 0.3f), P(a, y + 0.2f, z0 - 0.3f), P(a, y + 0.2f, z1 + 0.3f), P(o - 0.05f, y + 0.2f, z1 + 0.3f), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false;
            b.Box(o - 0.10f, o - 0.05f, y - 0.03f, y + 0.23f, z0 - 0.35f, z1 + 0.35f, Mat.SteelWhite, 0.01f); foreach (int g in new[] { -1, 1 }) { float e = c + g * (HouseHalf + 0.3f); b.Box(o - 0.05f, a, y - 0.03f, y + 0.23f, e, e + g * 0.05f, Mat.SteelWhite, 0.01f); }
            Light(b, o + 0.45f, y, z0 + 0.6f, z1 - 0.6f); b.LampRow(P(o + 0.45f, y - 0.12f, z0 + 1f), P(o + 0.45f, y - 0.12f, z1 - 1f), 6f, 0.7f);

            WaitingRoom(b, o, a, w, h, street, z0, c - HallHalf);
            Office(b, o, a, w, h, street, c + HallHalf, z1);
            StationHall(b, o, a, w, h, street, c);
            float gates = o + 1.9f; b.Box(gates - 0.06f, gates + 0.06f, f + 2.70f, f + 2.86f, c - HallHalf, c + HallHalf, Mat.SteelDark, 0.01f);
            GateLine(b, gates, c, f, f + 2.70f, HallHalf - 0.12f);
            GateStair(b, s, c, w, HouseLanding, street, under);
            Ramp(b, w, h, street, under, c + GateSteps, z1);
        }

        /// <summary>A line of light in a ceiling.</summary>
        static void Light(MeshBuilder b, float x, float y, float z0, float z1, Mat m = Mat.LedWhite) => b.Quad(P(x - 0.04f, y - 0.012f, z0), P(x + 0.04f, y - 0.012f, z0), P(x + 0.04f, y - 0.012f, z1), P(x - 0.04f, y - 0.012f, z1), -Vector3.UnitY, m);

        // ---------------------------------------------------------------- the hall under the gable

        static void StationHall(MeshBuilder b, float o, float a, float w, float h, float street, float c)
        {
            float f = h + 0.004f, eave = h + GableEave, ridge = h + GableRidge, half = HallHalf + GableOut, slope = (ridge - eave) / half, end = w + GableEnd, thick = 0.24f * MathF.Sqrt(1f + slope * slope);
            float Ceiling(float z) => ridge - MathF.Abs(z - c) * slope;
            // the roof, one folded slab: wood below, steel above
            b.UVOrigin = Q(a, c);
            b.Extrude(new[] { Q(c - half, eave), Q(c, ridge), Q(c + half, eave), Q(c + half, eave + thick), Q(c, ridge + thick), Q(c - half, eave + thick) }, a - 0.15f, end, true, i => i < 2 ? Mat.Wood : i == 3 || i == 4 ? Mat.RoofMetal : Mat.SteelDark, Mat.SteelDark);
            b.UVOrigin = Vector2.Zero;
            float seat = MathF.Sqrt(1f + slope * slope);
            foreach (int g in new[] { -1, 1 })
            {
                // gutter, downpipe, and a strip of steel along the edge that is seen from the street
                float e = c + g * half; b.Box(a - 0.15f, end, eave + thick - 0.16f, eave + thick + 0.02f, e, e + g * 0.13f, Mat.SteelDark, 0.01f);
                b.Tube(new[] { P(a + 0.1f, eave + thick - 0.14f, e + g * 0.06f), P(a + 0.1f, eave - 0.25f, e - g * (GableOut - 0.12f)), P(a + 0.1f, h + WingTop, e - g * (GableOut - 0.12f)) }, 0.045f, Mat.SteelDark, 8);
                b.Beam(P(end + 0.02f, eave + thick * 0.5f, e), P(end + 0.02f, ridge + thick * 0.5f, c), 0.05f, thick / seat + 0.06f, Mat.SteelWhite, up: P(0f, seat, g * slope));
            }
            b.Box(a - 0.15f, end, ridge + thick - 0.05f, ridge + thick + 0.05f, c - 0.14f, c + 0.14f, Mat.SteelDark, 0.02f);

            // walls: glass over the wings' roofs, glass in both gables
            float low = h + WingTop - 0.05f, bar = b.Lod == 0 ? 1.0f : 2.0f;
            foreach (int g in new[] { -1, 1 })
            {
                float z = c + g * HallHalf; Vector3 n = P(0, 0, g); b.Quad(P(a, low, z), P(w, low, z), P(w, eave + 0.1f, z), P(a, eave + 0.1f, z), n, Mat.Glass);
                int k = (int)MathF.Round((w - a) / 1.3f); for (int i = 0; i <= k; i++) { float x = a + (w - a) * i / k; b.Box(x - 0.03f, x + 0.03f, low, Ceiling(z) + 0.02f, z - 0.06f, z + 0.06f, Mat.SteelDark); }
                foreach (float x in new[] { a, w }) b.Box(x - 0.10f, x + 0.10f, f, Ceiling(z) + 0.05f, z - 0.10f, z + 0.10f, Mat.SteelDark, 0.01f);
            }
            float door = h + 2.62f;     // the beam over the way in
            foreach (var (x, g, from) in new[] { (a, -1, h + WingUnder + 0.2f), (w, 1, door + 0.18f) })
            {
                Vector3 n = P(g, 0, 0); b.Quad(P(x, from, c - HallHalf), P(x, from, c), P(x, Ceiling(c), c), P(x, Ceiling(c - HallHalf), c - HallHalf), n, Mat.Glass); b.Quad(P(x, from, c), P(x, from, c + HallHalf), P(x, Ceiling(c + HallHalf), c + HallHalf), P(x, Ceiling(c), c), n, Mat.Glass);
                for (float d = bar; d < HallHalf - 0.2f; d += bar) foreach (int j in new[] { -1, 1 }) b.Box(x - 0.07f, x + 0.07f, from, Ceiling(c + d) + 0.02f, c + j * d - 0.03f, c + j * d + 0.03f, Mat.SteelDark); b.Box(x - 0.07f, x + 0.07f, from, Ceiling(c) + 0.02f, c - 0.03f, c + 0.03f, Mat.SteelDark);
                float tie = h + 4.15f; if (b.Lod < 2) b.Box(x - 0.05f, x + 0.05f, tie, tie + 0.08f, c - HallHalf + 0.2f, c + HallHalf - 0.2f, Mat.SteelDark);
            }
            b.Box(a - 0.10f, a + 0.06f, h + WingUnder - 0.10f, h + WingUnder + 0.24f, c - HallHalf, c + HallHalf, Mat.SteelDark, 0.01f);
            b.Box(w - 0.10f, w + 0.12f, door, door + 0.20f, c - HallHalf, c + HallHalf, Mat.SteelDark, 0.01f);
            // beside the way in
            foreach (int g in new[] { -1, 1 })
            {
                float q = c + g * HallHalf, p = c + g * GateSteps, m = (p + q) / 2f; b.Quad(P(w, f + 0.1f, MathF.Min(p, q)), P(w, f + 0.1f, MathF.Max(p, q)), P(w, door, MathF.Max(p, q)), P(w, door, MathF.Min(p, q)), Vector3.UnitX, Mat.Glass);
                foreach (float z in new[] { p, m }) b.Box(w - 0.06f, w + 0.06f, f, door, z - 0.035f, z + 0.035f, Mat.SteelDark); b.Box(w - 0.06f, w + 0.06f, f, f + 0.10f, p, q, Mat.SteelDark);
                if (b.Lod == 0) b.Quad(P(w + 0.008f, f + 0.85f, MathF.Min(p, q)), P(w + 0.008f, f + 0.85f, MathF.Max(p, q)), P(w + 0.008f, f + 1.0f, MathF.Max(p, q)), P(w + 0.008f, f + 1.0f, MathF.Min(p, q)), Vector3.UnitX, Mat.GlassFrit);
            }

            // before it: two posts of wood, a beam with the name between them, and wooden bars up to the roof with the clock among them
            float px = end - 0.28f, beam = h + 3.42f, top = beam + 0.34f, clock = h + 5.32f; const float face = 0.62f;
            foreach (int g in new[] { -1, 1 })
            {
                float z = c + g * (HallHalf - 0.12f); b.Box(px - 0.14f, px + 0.14f, street + 0.45f, Ceiling(z) + 0.05f, z - 0.14f, z + 0.14f, Mat.Wood, 0.02f); b.Box(px - 0.22f, px + 0.22f, MathF.Min(street, 0f) - 0.6f, street + 0.45f, z - 0.22f, z + 0.22f, Mat.Concrete, 0.03f, MeshBuilder.Skip.NegY);
                // rafters from the wall to the bars, seen from below
                if (b.Lod == 0) foreach (float d in new[] { 1.0f, 2.0f, 3.0f }) b.Box(w, px, Ceiling(c + d) - 0.16f, Ceiling(c + d) + 0.03f, c + g * d - 0.045f, c + g * d + 0.045f, Mat.Wood);
            }
            b.Box(px - 0.10f, px + 0.10f, beam, top, c - HallHalf, c + HallHalf, Mat.Wood, 0.015f);
            float step = b.Lod == 0 ? 0.25f : b.Lod == 1 ? 0.5f : 1f, thin = b.Lod == 2 ? 0.10f : 0.045f; int bars = (int)MathF.Floor((HallHalf - 0.3f) / step);
            for (int i = -bars; i <= bars; i++)
            {
                float z = c + i * step, up = Ceiling(z) + 0.03f, from = top - 0.02f, d = MathF.Abs(z - c), r = face + 0.10f; if (d < r) { float k = MathF.Sqrt(r * r - d * d); b.Box(px - 0.05f, px + 0.05f, from, clock - k, z - thin, z + thin, Mat.Wood); from = clock + k; }
                b.Box(px - 0.05f, px + 0.05f, from, up, z - thin, z + thin, Mat.Wood);
            }
            b.Cylinder(P(px - 0.09f, clock, c), P(px + 0.09f, clock, c), face + 0.06f, Mat.SteelDark, -1, 36); b.SignFace(P(px + 0.096f, clock, c), Vector3.UnitX, face * 1.30f, face * 1.30f, Clock);
            b.Box(px + 0.10f, px + 0.17f, beam - 0.17f, beam + 0.51f, c - 2.56f, c + 2.56f, Mat.SteelDark, 0.02f); b.NameFace(P(px + 0.178f, beam + 0.17f, c), Vector3.UnitX, 4.9f, 0.6125f, false);
            b.LampRow(P(w + 1f, h + 3.2f, c - 2f), P(w + 1f, h + 3.2f, c + 2f), 2.4f, 0.8f);
            if (b.Lod == 2) return;

            // light: rows of round lamps on thin rods
            foreach (float z in new[] { c - 1.8f, c + 1.8f }) for (int i = 0; i < 2; i++)
                {
                    float x = a + 1.5f + i * 2.2f, y = h + 3.75f; b.Cylinder(P(x, y + 0.1f, z), P(x, Ceiling(z), z), 0.012f, Mat.SteelDark, -1, 6); b.Cylinder(P(x, y - 0.02f, z), P(x, y + 0.12f, z), 0.26f, Mat.SteelDark, 0.10f, 20);
                    b.Cylinder(P(x, y - 0.035f, z), P(x, y - 0.018f, z), 0.22f, Mat.LedWarm, 0.22f, 18); b.Lamp(P(x, y - 0.3f, z), 0.8f, true);
                }
            // trusses: a tie of steel and a post under the ridge
            if (b.Lod == 0) foreach (float x in new[] { a + 1.7f, a + 3.5f }) { b.Beam(P(x, eave + 0.15f, c - HallHalf), P(x, eave + 0.15f, c + HallHalf), 0.05f, 0.05f, Mat.SteelDark); b.Beam(P(x, eave + 0.15f, c), P(x, ridge, c), 0.05f, 0.05f, Mat.SteelDark); }
        }

        // ---------------------------------------------------------------- the wings

        /// <summary>The flat roof of a wing from za to zb, its edges standing up a little; it reaches out over what stands before the wall.</summary>
        static void WingRoof(MeshBuilder b, float a, float w, float h, float za, float zb, int outer)
        {
            float x1 = w + 1.15f, y0 = h + WingUnder, y1 = h + WingTop, p = outer < 0 ? za - 0.55f : za, q = outer > 0 ? zb + 0.55f : zb;
            b.Quad(P(a, y0, p), P(x1, y0, p), P(x1, y0, q), P(a, y0, q), -Vector3.UnitY, Mat.Wood); b.SwapUV = true; b.Quad(P(a, y1 - 0.08f, p), P(x1, y1 - 0.08f, p), P(x1, y1 - 0.08f, q), P(a, y1 - 0.08f, q), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false;
            float e = outer < 0 ? p : q; b.Box(x1 - 0.02f, x1 + 0.06f, y0 - 0.03f, y1, p, q, Mat.SteelDark, 0.012f); b.Box(a - 0.04f, a + 0.04f, y0 - 0.004f, y1, p, q, Mat.SteelDark); b.Box(a - 0.04f, x1 + 0.06f, y0 - 0.03f, y1, e, e + outer * 0.07f, Mat.SteelDark, 0.012f);
            b.Quad(P(x1 + 0.066f, y0 + 0.05f, p + 0.1f), P(x1 + 0.066f, y0 + 0.05f, q - 0.1f), P(x1 + 0.066f, y0 + 0.09f, q - 0.1f), P(x1 + 0.066f, y0 + 0.09f, p + 0.1f), Vector3.UnitX, Mat.SteelWhite);
            Light(b, w + 0.55f, y0, p + 0.5f, q - 0.5f, Mat.LedWarm); b.LampRow(P(w + 0.55f, y0 - 0.12f, p + 0.8f), P(w + 0.55f, y0 - 0.12f, q - 0.8f), 3f, 0.6f);
        }

        /// <summary>A wall of windows in dark steel on a low wall of wood. fix: x of a wall along the track (alongX false) or z of one across it; the door from d0 to d1 stays open.</summary>
        static void Windowed(MeshBuilder b, bool alongX, float fix, float p, float q, float f, float top, int outward, float sill, float d0 = 0f, float d1 = 0f)
        {
            void Bar(float a0, float a1, float y0, float y1, float t, Mat m) { if (a1 - a0 < 0.005f) return; if (alongX) b.Box(a0, a1, y0, y1, fix - t, fix + t, m); else b.Box(fix - t, fix + t, y0, y1, a0, a1, m); }
            Vector3 At(float t, float y) => alongX ? P(t, y, fix) : P(fix, y, t); Vector3 n = alongX ? P(0, 0, outward) : P(outward, 0, 0);
            void Run(float a0, float a1)
            {
                if (a1 - a0 < 0.12f) return; Bar(a0, a1, f, f + sill, 0.07f, Mat.Wood); Bar(a0, a1, f + sill, f + sill + 0.05f, 0.09f, Mat.SteelDark); Bar(a0, a1, top - 0.10f, top, 0.05f, Mat.SteelDark);
                b.Quad(At(a0, f + sill + 0.05f), At(a1, f + sill + 0.05f), At(a1, top - 0.1f), At(a0, top - 0.1f), n, Mat.Glass); int k = Math.Max(1, (int)MathF.Round((a1 - a0) / 1.25f)); for (int i = 0; i <= k; i++) { float t = a0 + (a1 - a0) * i / k; Bar(MathF.Max(a0, t - 0.03f), MathF.Min(a1, t + 0.03f), f + sill, top, 0.05f, Mat.SteelDark); }
            }
            if (d1 <= d0) { Run(p, q); return; }
            Run(p, d0); Run(d1, q); Bar(d0, d1, f + 2.15f, f + 2.23f, 0.06f, Mat.SteelDark); foreach (float t in new[] { d0, d1 }) Bar(t - 0.035f, t + 0.035f, f, top, 0.06f, Mat.SteelDark); b.Quad(At(d0, f + 2.23f), At(d1, f + 2.23f), At(d1, top), At(d0, top), n, Mat.Glass);
        }

        /// <summary>A wall with wooden boards upright before it. Seen from outward.</summary>
        static void Boarded(MeshBuilder b, bool alongX, float fix, float p, float q, float y0, float y1, int outward)
        {
            if (q - p < 0.02f || y1 - y0 < 0.02f) return; void Bar(float a0, float a1, float from, float to, Mat m) { float u = MathF.Min(from, to), v = MathF.Max(from, to); if (alongX) b.Box(a0, a1, y0, y1, u, v, m); else b.Box(u, v, y0, y1, a0, a1, m); }
            Bar(p, q, fix - outward * 0.08f, fix, b.Lod == 2 ? Mat.Wood : Mat.SteelDark); if (b.Lod == 2) return; float every = b.Lod == 0 ? 0.16f : 0.32f, half = every * 0.36f; int n = Math.Max(1, (int)MathF.Round((q - p) / every)); float d = (q - p) / n;
            for (int i = 0; i < n; i++) { float t = p + (i + 0.5f) * d; Bar(t - half, t + half, fix, fix + outward * 0.035f, Mat.Wood); }
        }

        static void WaitingRoom(MeshBuilder b, float o, float a, float w, float h, float street, float z0, float z1)
        {
            float f = h + 0.004f, top = h + WingUnder, back = o + 0.12f; WingRoof(b, a, w, h, z0, z1, -1);
            Windowed(b, false, w, z0 + 0.1f, z1 - 0.1f, f, top, 1, 0.45f); Windowed(b, false, back, z0 + 0.1f, z1, f, top, -1, 0.45f, z1 - 1.5f, z1 - 0.3f);
            Boarded(b, true, z0, back - 0.07f, w + 0.07f, f - 0.02f, top, -1);
            Windowed(b, true, z1, a + 0.1f, w - 0.1f, f, top, 1, 0.0f, w - 2.4f, w - 1.2f);
            if (b.Lod == 2) return;
            b.Box(back, w, f, top - 0.004f, z0 + 0.004f, z0 + 0.03f, Mat.Panel);      // the wall of boards from inside
            float y = h + WingUnder; foreach (float x in new[] { o + 2.3f, o + 4.4f }) Light(b, x, y, z0 + 0.5f, z1 - 0.5f, Mat.LedWarm); b.Lamp(P(o + 3.3f, y - 0.2f, (z0 + z1) / 2f), 1.1f, true);
            if (b.Lod > 0) return;
            // seats in two rows back to back, a bench at the window, a machine and pictures on the wall, a plant
            float mid = o + 3.0f; Matrix4x4 was = b.X; Bench(b, mid, f, z0 + 2.1f, 5); b.X = Matrix4x4.CreateScale(-1f, 1f, 1f) * Matrix4x4.CreateTranslation(2f * mid + 0.62f, 0f, 0f) * was; Bench(b, mid, f, z0 + 2.1f, 5); b.X = was;
            LongBench(b, w - 0.62f, w - 0.18f, z0 + 0.5f, z1 - 0.7f, f);
            b.Box(o + 0.7f, o + 1.5f, f + 0.06f, f + 1.83f, z0 + 0.05f, z0 + 0.75f, Mat.SteelWhite, 0.02f); b.Box(o + 0.75f, o + 1.45f, f, f + 0.06f, z0 + 0.07f, z0 + 0.7f, Mat.SteelDark); b.SignFace(P(o + 1.1f, f + 0.95f, z0 + 0.756f), Vector3.UnitZ, 0.74f, 1.70f, Vending);
            foreach (var (x, r) in new[] { (o + 2.4f, Poster1), (o + 3.3f, Poster2) }) { b.Box(x - 0.40f, x + 0.40f, f + 0.85f, f + 2.05f, z0 + 0.03f, z0 + 0.07f, Mat.Alu, 0.01f); b.SignFace(P(x, f + 1.45f, z0 + 0.074f), Vector3.UnitZ, 0.74f, 1.08f, r); }
            b.Cylinder(P(w - 0.6f, f, z0 + 0.35f), P(w - 0.6f, f + 0.42f, z0 + 0.35f), 0.17f, Mat.Coping, 0.22f, 16); foreach (var (dx, dy, dz) in new[] { (0f, .72f, 0f), (.12f, .92f, .08f), (-.1f, 1.05f, .02f), (.03f, 1.22f, -.05f) }) b.Sphere(P(w - 0.6f + dx, f + dy, z0 + 0.35f + dz), 0.2f, Mat.Leaf, 9, 6);
            // outside under the eaves: a bench and two bicycles
            b.Thing(Walkways.Bench, P(w + 0.68f, street, z1 - 1.55f), Vector3.UnitX); Bicycle(b, P(w + 0.55f, street, z0 + 0.75f), Mat.ClothB); Bicycle(b, P(w + 0.85f, street, z0 + 1.0f), Mat.SeatShell);
        }

        static void Office(MeshBuilder b, float o, float a, float w, float h, float street, float z0, float z1)
        {
            float f = h + 0.004f, top = h + WingUnder, back = o + 0.12f, sill = f + 1.0f, head = f + 2.15f, w0 = z0 + 1.0f, w1 = z1 - 0.9f; WingRoof(b, a, w, h, z0, z1, 1);
            // to the street: boards round a long window nobody can look through
            foreach (int g in new[] { 1, -1 })
            {
                float x = g > 0 ? w : back; Boarded(b, false, x, z0 + 0.1f, w0, f - 0.02f, top, g); Boarded(b, false, x, w1, z1 + 0.07f, f - 0.02f, top, g); Boarded(b, false, x, w0, w1, f - 0.02f, sill, g); Boarded(b, false, x, w0, w1, head, top, g);
                b.Quad(P(x, sill, w0), P(x, sill, w1), P(x, head, w1), P(x, head, w0), P(g, 0, 0), Mat.PaneLit); b.Box(x - 0.05f, x + 0.05f, sill, sill + 0.05f, w0, w1, Mat.SteelDark); b.Box(x - 0.05f, x + 0.05f, head - 0.05f, head, w0, w1, Mat.SteelDark); int n = 3; for (int i = 0; i <= n; i++) { float z = w0 + (w1 - w0) * i / n; b.Box(x - 0.05f, x + 0.05f, sill, head, z - 0.03f, z + 0.03f, Mat.SteelDark); }
            }
            Boarded(b, true, z1, back - 0.07f, w + 0.07f, f - 0.02f, top, 1);
            // to the hall: machines for tickets, a counter window and a map of the lines
            b.Box(a, w - 0.1f, f, top + 0.05f, z0, z0 + 0.12f, Mat.Panel); if (b.Lod == 2) return;
            foreach (float x in new[] { w - 0.95f, w - 1.95f }) { b.Box(x - 0.42f, x + 0.42f, f, f + 1.75f, z0 - 0.24f, z0, Mat.SteelWhite, 0.02f); b.SignFace(P(x, f + 1.20f, z0 - 0.244f), P(0, 0, -1), 0.74f, 0.74f, TicketMachine); }
            b.Box(w - 2.45f, w - 0.45f, f + 1.80f, f + 2.45f, z0 - 0.06f, z0, Mat.SteelDark, 0.01f); b.SignFace(P(w - 1.45f, f + 2.125f, z0 - 0.064f), P(0, 0, -1), 1.6f, 0.4f, SignGates);
            float k = a + 1.35f; b.Box(k - 0.55f, k + 0.55f, f + 1.0f, f + 2.1f, z0 - 0.04f, z0, Mat.SteelDark, 0.01f); b.Quad(P(k - 0.50f, f + 1.05f, z0 - 0.044f), P(k + 0.50f, f + 1.05f, z0 - 0.044f), P(k + 0.50f, f + 2.05f, z0 - 0.044f), P(k - 0.50f, f + 2.05f, z0 - 0.044f), P(0, 0, -1), Mat.PaneLit); b.Box(k - 0.65f, k + 0.65f, f + 0.96f, f + 1.0f, z0 - 0.34f, z0, Mat.Wood, 0.008f);
        }

        /// <summary>A ramp down along the front of the office, where the floor is not too high for it.</summary>
        static void Ramp(MeshBuilder b, float w, float h, float street, float under, float z0, float z1)
        {
            float rise = h - street, x0 = w + 0.06f, x1 = w + 1.28f, flat = z0 + 1.15f, length = rise * 11f; if (rise < 0.08f || flat + length > z1 + 0.4f) { Beds(b, w, street, z0 + 2.3f, z1); return; }
            float foot = flat + length; b.Box(x0, x1, under, h, z0, flat, Mat.Concrete, 0f, MeshBuilder.Skip.NegY); b.Quad(P(x0, h + 0.004f, z0), P(x1, h + 0.004f, z0), P(x1, h + 0.004f, flat), P(x0, h + 0.004f, flat), Vector3.UnitY, Mat.Paver);
            b.Extrude(new[] { Q(flat, under), Q(foot, under), Q(foot, street + 0.005f), Q(flat, h) }, x0, x1, true, i => i == 2 ? Mat.Paver : Mat.Concrete, Mat.Concrete); if (b.Lod == 2) return;
            foreach (float up in new[] { 0.65f, 0.85f }) { b.Tube(new[] { P(x1 - 0.06f, h + up, z0 + 0.12f), P(x1 - 0.06f, h + up, flat), P(x1 - 0.06f, street + up, foot), P(x1 - 0.06f, street + up, foot + 0.3f) }, 0.019f, Mat.Stainless, 8); }
            int n = Math.Max(1, (int)MathF.Round(length / 1.4f)); for (int i = -1; i <= n; i++) { float z = i < 0 ? z0 + 0.15f : flat + length * i / n, y = i < 0 ? h : h - rise * i / n; b.Cylinder(P(x1 - 0.06f, y - 0.05f, z), P(x1 - 0.06f, y + 0.85f, z), 0.019f, Mat.Stainless, -1, 8); }
        }

        /// <summary>Green in long troughs before a wall.</summary>
        static void Beds(MeshBuilder b, float w, float street, float z0, float z1)
        {
            b.Box(w + 0.30f, w + 0.95f, street, street + 0.48f, z0, z1 - 0.3f, Mat.Coping, 0.03f); if (b.Lod == 2) return; int n = Math.Max(1, (int)((z1 - 0.3f - z0) / 0.42f)); for (int i = 0; i < n; i++) { float z = z0 + (i + 0.5f) * (z1 - 0.3f - z0) / n; b.Sphere(P(w + 0.62f, street + 0.56f + 0.05f * (i % 3), z), 0.27f, Mat.Leaf, 8, 5); }
        }
    }
}
