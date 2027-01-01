using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A building with the station in it (StationSpec.Tower storeys over the hall): its walls go from the ground to the roof, and the trains
    /// run through a large opening at both ends. Nobody walks in the upper part, and the walls are open where people walk, so the ways are
    /// those of the same station without it. Its windows cannot be looked through: there is nothing behind them.
    /// Up to 0.30 it was a box on columns over the station; the user found that the two did not belong together.
    /// </summary>
    public static partial class ModernStation
    {
        public const int LeastTower = 3, MostTower = 20;
        const float TowerStorey = 3.9f, TowerSlab = 0.9f;
        /// <summary>Lowest underside of a tower over tracks: the beams for the wires end inside its floor.</summary>
        const float TowerClear = 7.5f;
        /// <summary>How far the piers and the bands stand before the glass.</summary>
        const float PierOut = 0.30f, BandOut = 0.14f;

        /// <summary>From the lowest to the highest the track is within "half" of the middle.</summary>
        static (float Low, float High) Rises(Alignment line, float half)
        {
            float low = 0f, high = 0f; for (float z = -half; z <= half + 0.01f; z += 0.5f) { float r = line.Rise(z); low = MathF.Min(low, r); high = MathF.Max(high, r); } return (low, high);
        }

        // ---------------------------------------------------------------- walls

        /// <summary>One outside wall: a runs along it, o outwards from the glass.</summary>
        readonly struct Side
        {
            public readonly bool AlongX; public readonly float Fix; public readonly int Out;
            public Side(bool alongX, float fix, int outward) { AlongX = alongX; Fix = fix; Out = outward; }
            public int Seed => (AlongX ? 2 : 0) + (Out > 0 ? 1 : 0);
            public void Box(MeshBuilder b, float a0, float a1, float y0, float y1, float o0, float o1, Mat m, float bevel = 0f)
            {
                if (a1 - a0 < 0.02f || y1 - y0 < 0.02f) return; float p = Fix + Out * o0, q = Fix + Out * o1; if (Strips.Is(m)) { if (AlongX) Clad(b, a0, a1, y0, y1, p, q, m); else Clad(b, p, q, y0, y1, a0, a1, m); return; } if (AlongX) b.Box(a0, a1, y0, y1, p, q, m, bevel); else b.Box(p, q, y0, y1, a0, a1, m, bevel);
            }
            public void Face(MeshBuilder b, float a0, float a1, float y0, float y1, float o, Mat m)
            {
                float p = Fix + Out * o; if (AlongX) b.Quad(P(a0, y0, p), P(a1, y0, p), P(a1, y1, p), P(a0, y1, p), P(0, 0, Out), m); else b.Quad(P(p, y0, a0), P(p, y0, a1), P(p, y1, a1), P(p, y1, a0), P(Out, 0, 0), m);
            }
            /// <summary>Glass out of a band of Strips: "bays" of its windows from number "from" on.</summary>
            public void Glass(MeshBuilder b, float a0, float a1, float y0, float y1, float o, Mat m, int from, float bays)
            {
                float p = Fix + Out * o; Vector2 n = AlongX ? Q(0, Out) : Q(Out, 0); ModernStation.Pane3(b, AlongX ? Q(a0, p) : Q(p, a0), AlongX ? Q(a1, p) : Q(p, a1), n, n, y0, y1, m, from, from + bays);
            }
            public Vector3 At(float a, float y, float o) => AlongX ? P(a, y, Fix + Out * o) : P(Fix + Out * o, y, a);
            public Vector3 Normal => AlongX ? P(0, 0, Out) : P(Out, 0, 0);
        }

        /// <summary>The outline of the glass, and how wide the piers at its corners are, across the tracks (at the smaller and the larger x) and along them.</summary>
        sealed class Block
        {
            public float X0, X1, Z0, Z1, Px0, Px1, Pz; public Style T = Style.Lines;
            public Side[] Sides => new[] { new Side(false, X1, 1), new Side(false, X0, -1), new Side(true, Z1, 1), new Side(true, Z0, -1) };
            /// <summary>What is between the piers.</summary>
            public (float A, float B) Between(Side w) => w.AlongX ? (X0 + Px0, X1 - Px1) : (Z0 + Pz, Z1 - Pz);
        }

        /// <summary>The leg of a corner's pier that stands in the wall along the tracks; it has the edge.</summary>
        static void PierAlong(MeshBuilder b, Block k, int g, int e, float y0, float y1)
        {
            float x = g > 0 ? k.X1 : k.X0, z = e > 0 ? k.Z1 : k.Z0; Clad(b, x - g * 0.12f, x + g * PierOut, y0, y1, z - e * k.Pz, z + e * PierOut, k.T.Foot);
        }

        /// <summary>The other leg, in the wall across them.</summary>
        static void PierAcross(MeshBuilder b, Block k, int g, int e, float y0, float y1)
        {
            float x = g > 0 ? k.X1 : k.X0, z = e > 0 ? k.Z1 : k.Z0, wide = g > 0 ? k.Px1 : k.Px0; Clad(b, x - g * wide, x - g * 0.12f, y0, y1, z - e * 0.12f, z + e * PierOut, k.T.Foot);
        }

        static void Piers(MeshBuilder b, Block k, float y0, float y1) { foreach (int g in new[] { -1, 1 }) foreach (int e in new[] { -1, 1 }) { PierAlong(b, k, g, e, y0, y1); PierAcross(b, k, g, e, y0, y1); } }

        static int Bays(float wide) => Math.Max(1, (int)MathF.Round(wide / 1.55f));

        /// <summary>A storey of windows from a0 to a1: a closed band of "sill" below and "head" above the glass. lit: 6 and more = shops, else offices.</summary>
        static void Windows(MeshBuilder b, Side w, float a0, float a1, float y0, float y1, float sill, float head, Mat band, int seed, int lit, int rows = 1, float bandOut = BandOut)
        {
            if (a1 - a0 < 0.3f) return; int n = Bays(a1 - a0); float d = (a1 - a0) / n, g0 = y0 + sill, g1 = y1 - head;
            if (sill > 0f) w.Box(b, a0, a1, y0, g0, -0.10f, bandOut, band); if (head > 0f) w.Box(b, a0, a1, g1, y1, -0.10f, bandOut, band);
            for (int i = 0; i < rows; i++) w.Glass(b, a0, a1, g0 + (g1 - g0) * i / rows, g0 + (g1 - g0) * (i + 1) / rows, 0f, lit >= 6 ? Mat.Display : s_Window[Dice(seed, i, w.Seed) % 3], Dice(seed, i, w.Seed + 17) % Strips.Bays, n);
            if (b.Lod == 2) return;
            for (int i = 0; i <= n; i += b.Lod + 1) w.Box(b, a0 + i * d - 0.03f, a0 + i * d + 0.03f, g0, g1, -0.02f, 0.09f, Mat.SteelDark);
            for (int i = 1; i < rows; i++) { float y = g0 + (g1 - g0) * i / rows; w.Box(b, a0, a1, y - 0.05f, y + 0.05f, -0.02f, 0.11f, Mat.SteelDark); }
        }

        /// <summary>Upright bars before the glass, at every other window.</summary>
        static void Fins(MeshBuilder b, Side w, float a0, float a1, float y0, float y1, float deep, Mat m = Mat.SteelWhite)
        {
            int n = Bays(a1 - a0); float d = (a1 - a0) / n; if (n < 4) return; for (int i = 2; i < n - 1; i += 2) w.Box(b, a0 + i * d - 0.06f, a0 + i * d + 0.06f, y0, y1, 0f, deep, m);
        }

        /// <summary>The station's name on a wall, on a dark board; its middle at a and y.</summary>
        static void NameOn(MeshBuilder b, Side w, float a, float y, float wide, float o)
        {
            float high = wide / 8f; w.Box(b, a - wide / 2f - 0.15f, a + wide / 2f + 0.15f, y - high / 2f - 0.10f, y + high / 2f + 0.10f, o - 0.14f, o, Mat.SteelDark, 0.02f); b.NameFace(w.At(a, y, o + 0.008f), w.Normal, wide, high, false);
        }

        /// <summary>A thin strip round all four sides.</summary>
        static void Ledge(MeshBuilder b, Block k, float y0, float y1, float o, Mat m) => b.Box(k.X0 - o, k.X1 + o, y0, y1, k.Z0 - o, k.Z1 + o, m, 0.02f);

        // ---------------------------------------------------------------- over the station: the same for all kinds

        /// <summary>
        /// From the lowest floor over the station (y0 = its underside) to the roof, in parts as such buildings have them: shops as wide as the station,
        /// a band of light and a terrace on them; behind that a storey of glass, the offices, in two parts of different height when there is room,
        /// and a storey set back under the roof. Heights are level.
        /// </summary>
        static void Upper(MeshBuilder b, StationSpec s, Block k, float y0, int storeys)
        {
            const float o = PierOut + 0.10f; Style t = k.T; int shops = storeys > 3 ? 2 : 1, rest = storeys - shops, seed = storeys * 7 + (int)MathF.Round(k.X1 - k.X0); float y = y0 + TowerSlab;
            // the floor that carries it all
            b.UVOrigin = Q(k.X0, k.Z0); b.Quad(P(k.X0 - o, y0, k.Z0 - o), P(k.X1 + o, y0, k.Z0 - o), P(k.X1 + o, y0, k.Z1 + o), P(k.X0 - o, y0, k.Z1 + o), -Vector3.UnitY, Mat.Wood); b.UVOrigin = Vector2.Zero;
            var edge = new Outline(k.X0, k.X1, k.Z0, k.Z1, 0f, b.Lod); Band(b, edge, y0, y0 + 0.10f, o, Mat.SteelDark); Band(b, edge, y0 + 0.10f, y, o, Mat.CladDark); Ring(b, edge, y - 0.08f, y, o - 0.01f, o + 0.12f, Mat.SteelDark);
            // shops
            var foot = new Outline(k.X0, k.X1, k.Z0, k.Z1, t.Round > 1.5f ? 2.4f : t.Round, b.Lod); if (foot.R > 0f) edge.Level(b, y, o, true, Mat.SteelDark); float first = y;
            if (s.TowerApart && !ShowApart)
            {
                // the station ends here: with a roof one can look at, should the building on it be gone; that building hides it
                foot.Level(b, y + 0.02f, -0.12f, true, Mat.Paver); Ring(b, foot, y, y + 0.30f, -0.30f, -0.12f, Mat.SteelDark); if (b.Over == null) return; b.Over.PlaceAs(b); b = b.Over;
            }
            for (int i = 0; i < shops; i++, y += TowerStorey)
            {
                Ring(b, foot, y, y + 0.34f, -0.08f, 0.10f, t.Foot, true, false); Band(b, foot, y + 0.34f, y + TowerStorey - 0.50f, -0.08f, Mat.Display, Dice(seed, i, 3) % 8 * 2); Ring(b, foot, y + TowerStorey - 0.50f, y + TowerStorey, -0.08f, 0.14f, i + 1 < shops ? Mat.CladGlass : t.Foot, true, true);
                if (b.Lod < 2) Ring(b, foot, y + TowerStorey - 0.06f, y + TowerStorey + 0.06f, 0.12f, 0.34f, t.Bright ? Mat.SteelWhite : Mat.SteelDark);
            }
            if (b.Lod == 0) Posts(b, foot, first, y, 1, 0.030f, -0.08f, 0.11f, Mat.SteelDark); Posts(b, foot, first, y, t == Style.Upright ? 2 : 4, t == Style.Upright ? 0.10f : 0.34f, -0.08f, 0.40f, t.Foot, t.Round < 1.5f);
            Band(b, foot, y, y + 0.42f, 0.10f, Mat.GlowBand); Ring(b, foot, y + 0.42f, y + 0.60f, -0.3f, 0.46f, t.Bright ? Mat.SteelWhite : Mat.SteelDark); Ring(b, foot, y - 0.05f, y - 0.004f, 0.09f, 0.46f, t.Bright ? Mat.SteelWhite : Mat.SteelDark); y += 0.60f; foot.Level(b, y - 0.03f, -0.29f, true, Mat.Paver);
            Offices(b, t, foot, y, rest, storeys, seed);
        }

        /// <summary>The storeys over the station alone, in the frame of the station.</summary>
        public static Mesh BuildTower(StationSpec s, int lod)
        {
            var b = new MeshBuilder(s.Line, lod) { Swap = s.Look.Materials, Over = new MeshBuilder(s.Line, lod) { Swap = s.Look.Materials } }; Build(b, s); return b.Over.Mesh;
        }

        /// <summary>Offices on a roof (foot = its outline, y = its floor): set back, along the longer side in two parts when there is room.</summary>
        static void Offices(MeshBuilder b, Style t, Outline foot, float y, int rest, int storeys, int seed)
        {
            float w = foot.X1 - foot.X0, d = foot.Z1 - foot.Z0, least = MathF.Min(w, d), back = rest < 3 ? 0.35f : Math.Clamp((least - 13f) * 0.16f, 0.45f, 2.6f); bool alongZ = d >= w; float a0 = (alongZ ? foot.Z0 : foot.X0) + back, a1 = (alongZ ? foot.Z1 : foot.X1) - back; if (back > 0.4f) Terrace(b, foot, y, back, seed);
            Outline Part(float p, float q, float c, float r) => alongZ ? new Outline(foot.X0 + c, foot.X1 - c, p, q, r, b.Lod) : new Outline(p, q, foot.Z0 + c, foot.Z1 - c, r, b.Lod);
            bool two = rest >= 5 && a1 - a0 >= 20f, turn = Dice(seed, 1, 1) % 2 == 0; float cut = (a1 - a0) * 0.60f; Outline tall = !two ? Part(a0, a1, back, t.Round) : turn ? Part(a1 - cut, a1, back, t.Round) : Part(a0, a0 + cut, back, t.Round);
            if (two)
            {
                int less = Math.Max(2, rest / 4), high = rest - less; Outline low = turn ? Part(a0, a1 - cut + 0.6f + t.Round, back + 0.9f, 0f) : Part(a0 + cut - 0.6f - t.Round, a1, back + 0.9f, 0f); Punched(b, low, t.Other, y, high, seed + 5); float top = y + high * TowerStorey; Deck(b, low, top, 0.55f, 0.24f, t.Other, Mat.SteelDark, Mat.Paver);
                Terrace(b, low, top + 0.55f, 2f, seed + 1); float m0 = turn ? a0 + 2.4f : a0 + cut + 1.2f, m1 = turn ? a1 - cut - 1.2f : a1 - 2.4f, mid = back + 0.9f + 2.6f; if (m1 - m0 > 4f) { if (alongZ) Machines(b, foot.X0 + mid, foot.X1 - mid, m0, m1, top + 0.12f, t, seed + 2); else Machines(b, m0, m1, foot.Z0 + mid, foot.Z1 - mid, top + 0.12f, t, seed + 2); }
            }
            int n = rest; bool neck = rest >= 4, crown = rest >= 5 && t != Style.Upright; Mat soffit = t.Bright ? Mat.Wood : Mat.SteelDark;
            void Set(float at, float by, int salt)
            {
                // a storey of glass set back, with columns before it
                Outline line = tall.Grown(-by, b.Lod); Ring(b, line, at, at + 0.25f, -0.05f, 0.06f, Mat.SteelDark, true, false); Band(b, line, at + 0.25f, at + TowerStorey, -0.004f, Mat.Display, salt * 2); if (b.Lod < 2) { Posts(b, line, at, at + TowerStorey, 1, 0.03f, 0f, 0.09f, Mat.SteelDark); Posts(b, tall, at, at + TowerStorey, 4, 0.16f, -0.55f, -0.23f, t.Bright ? Mat.SteelWhite : Mat.SteelDark, false); }
            }
            if (neck) { Set(y, 1.0f, 1); y += TowerStorey; n--; tall.Level(b, y - 0.02f, t.SillOut, false, soffit); Ring(b, tall, y - 0.16f, y, -0.12f, t.SillOut + 0.10f, t.Bright ? Mat.SteelWhite : Mat.SteelDark); }
            if (crown) n--; float start = y; Floors(b, tall, t, y, n, seed); y += n * TowerStorey; if (n > 5 && t != Style.Upright && two) Core(b, tall, alongZ, t, start, y + 2.6f, n, seed);
            if (crown) { Ring(b, tall, y - 0.14f, y + 0.14f, -0.2f, t.SillOut + 0.30f, t.Ledge); tall.Level(b, y + 0.10f, 0f, true, Mat.Paver); Set(y + 0.10f, 1.25f, 2); y += TowerStorey + 0.10f; tall.Level(b, y - 0.05f, 0.55f, false, soffit); }
            // under the roof a band of light; its wall carries the name
            float lip = crown ? 0.55f : t.SillOut + 0.06f; Ring(b, tall, y - 0.02f, y + 0.12f, -0.2f, lip + 0.05f, t.Bright ? Mat.SteelWhite : Mat.SteelDark, false); Band(b, tall, y + 0.12f, y + 0.50f, lip - 0.06f, Mat.GlowBand); Deck(b, tall, y + 0.50f, 1.40f, lip, t.Bright ? Mat.CladLight : Mat.CladDark, t.Bright ? Mat.SteelWhite : Mat.SteelDark); tall.Level(b, y + 0.50f, lip, false, Mat.SteelDark);
            if (t == Style.Upright && b.Lod < 2) { Posts(b, tall, y, y + 3.4f, b.Lod + 1, t.FinHalf, 0.16f, t.FinOut, t.Fin); Ring(b, tall, y + 3.3f, y + 3.45f, 0.16f, t.FinOut + 0.02f, Mat.SteelDark); }
            float r = y + 0.62f, name = y + 0.50f + 0.72f, front = lip + (t == Style.Upright ? 0.62f : 0.13f); foreach (int g in new[] { -1, 1 }) { NameOn(b, new Side(false, g < 0 ? tall.X0 : tall.X1, g), (tall.Z0 + tall.Z1) / 2f, name, MathF.Min(tall.Z1 - tall.Z0 - 2f * tall.R - 0.6f, 9.6f), front); NameOn(b, new Side(true, g < 0 ? tall.Z0 : tall.Z1, g), (tall.X0 + tall.X1) / 2f, name, MathF.Min(tall.X1 - tall.X0 - 2f * tall.R - 0.6f, 9.6f), front); }
            float room = MathF.Min(2.4f, MathF.Min(tall.X1 - tall.X0, tall.Z1 - tall.Z0) * 0.14f); Machines(b, tall.X0 + room, tall.X1 - room, tall.Z0 + room, tall.Z1 - room, r, t, seed + 3); if (storeys >= 10) Mast(b, tall.X0 + room + 0.9f, tall.Z1 - room - 0.4f, r + 0.02f, 7f + storeys * 0.35f);
        }

        /// <summary>The shaft of the lifts on both long sides: two walls of stone up to over the roof, glass between them.</summary>
        static void Core(MeshBuilder b, Outline line, bool alongZ, Style t, float y0, float y1, int storeys, int seed)
        {
            float a0 = alongZ ? line.Z0 : line.X0, a1 = alongZ ? line.Z1 : line.X1; if (a1 - a0 < 14f) return; float reach = MathF.Max(t.Reach, t.FinOut) + 0.22f; Mat wall = t == Style.Grid ? Mat.CladDark : Mat.CladStone;
            foreach (int g in new[] { -1, 1 })
            {
                var w = alongZ ? new Side(false, g > 0 ? line.X1 : line.X0, g) : new Side(true, g > 0 ? line.Z1 : line.Z0, g); float at = a0 + (a1 - a0) * (g > 0 ? 0.32f : 0.68f); const float half = 2.25f, pier = 1.05f;
                foreach (int e in new[] { -1, 1 }) { float p = at + e * half, q = at + e * (half + pier); w.Box(b, MathF.Min(p, q), MathF.Max(p, q), y0, y1, -0.3f, reach, wall); }
                for (int i = 0; i < storeys; i++) { float y = y0 + i * TowerStorey; w.Box(b, at - half, at + half, y, y + 0.5f, -0.1f, reach - 0.34f, Mat.CladGlass); w.Glass(b, at - half, at + half, y + 0.5f, y + TowerStorey, reach - 0.38f, Mat.WindowC, Dice(seed, i / 4, g + 9) % 13, 3f); if (b.Lod == 0) for (int j = 1; j < 3; j++) w.Box(b, at - half + 1.5f * j - 0.03f, at - half + 1.5f * j + 0.03f, y + 0.5f, y + TowerStorey, reach - 0.40f, reach - 0.28f, Mat.SteelDark); }
                float top = y0 + storeys * TowerStorey; w.Box(b, at - half, at + half, top, y1 - 0.3f, -0.3f, reach - 0.34f, Mat.CladGlass); w.Box(b, at - half - pier - 0.05f, at + half + pier + 0.05f, y1, y1 + 0.10f, -0.35f, reach + 0.05f, Mat.SteelDark); w.Box(b, at - half - pier, at + half + pier, top, y1, -0.6f, -0.3f, wall);
            }
        }

        /// <summary>The inside of a wall: plain, with a gap from d0 to d1 up to "over" when d1 is more.</summary>
        static void Lining(MeshBuilder b, Side w, float a0, float a1, float y0, float y1, float d0 = 0f, float d1 = 0f, float over = 0f)
        {
            if (d1 <= d0) { w.Box(b, a0, a1, y0, y1, -0.22f, -0.10f, Mat.Panel); return; }
            w.Box(b, a0, d0 - 0.004f, y0, y1, -0.216f, -0.104f, Mat.Panel); w.Box(b, d1 + 0.004f, a1, y0, y1, -0.216f, -0.104f, Mat.Panel); w.Box(b, d0 - 0.004f, d1 + 0.004f, over + 0.004f, y1, -0.216f, -0.104f, Mat.Panel);
        }

        /// <summary>A way in from d0 to d1: a dark frame, and a flat roof with lamps before it. floor: where people walk, over: its height, top: the band above it ends there.</summary>
        static void WayIn(MeshBuilder b, Mat foot, Side w, float d0, float d1, float floor, float over, float top, float reach)
        {
            const float frame = 0.30f; w.Box(b, d0 - frame, d0, floor - 0.6f, over + frame, -0.22f, PierOut + 0.12f, Mat.SteelDark); w.Box(b, d1, d1 + frame, floor - 0.6f, over + frame, -0.22f, PierOut + 0.12f, Mat.SteelDark); w.Box(b, d0, d1, over, over + frame, -0.22f, PierOut + 0.12f, Mat.SteelDark);
            w.Box(b, d0 - frame, d1 + frame, over + frame, top, -0.10f, BandOut, foot); if (reach <= 0f) return;
            float a0 = d0 - 0.7f, a1 = d1 + 0.7f, o0 = PierOut + 0.10f, o1 = PierOut + reach, y = over + 0.02f; w.Box(b, a0, a1, y, y + 0.22f, o0, o1, Mat.SteelWhite, 0.02f);
            void Under(float p, float q, float u, float v, float at, Mat m) { b.Quad(w.At(p, at, u), w.At(q, at, u), w.At(q, at, v), w.At(p, at, v), -Vector3.UnitY, m); }
            Under(a0 + 0.08f, a1 - 0.08f, o0, o1 - 0.08f, y - 0.004f, Mat.Wood); float mid = (o0 + o1) / 2f; Under(a0 + 0.4f, a1 - 0.4f, mid - 0.05f, mid + 0.05f, y - 0.012f, Mat.LedWarm); b.LampRow(w.At(a0, y - 0.15f, mid), w.At(a1, y - 0.15f, mid), 3.2f, 0.9f);
        }

        /// <summary>Storeys of about the usual height between two heights; none in a gap too low for windows.</summary>
        static List<(float Y0, float Y1)> Storeys(float y0, float y1)
        {
            var r = new List<(float, float)>(); int n = (int)MathF.Round((y1 - y0) / 3.8f); if (y1 - y0 >= 2.4f) n = Math.Max(1, n); for (int i = 0; i < n; i++) r.Add((y0 + (y1 - y0) * i / n, y0 + (y1 - y0) * (i + 1) / n)); return r;
        }

        /// <summary>Single windows in a closed wall, wherever "free" allows.</summary>
        static void Holes(MeshBuilder b, Side w, float a0, float a1, float y0, float y1, int seed, Func<float, float, bool> free)
        {
            int n = (int)((a1 - a0) / 2.7f); if (n < 1 || y1 - y0 < 0.9f) return; float d = (a1 - a0) / n;
            for (int i = 0; i < n; i++)
            {
                float p = a0 + i * d + (d - 1.7f) / 2f, q = p + 1.7f; if (!free(p - 0.1f, q + 0.1f)) continue; w.Glass(b, p, q, y0, y1, 0.012f, s_Window[Dice(seed, i, w.Seed) % 3], Dice(seed, i, w.Seed + 5) % Strips.Bays, 1f); if (b.Lod == 2) continue;
                w.Box(b, p - 0.08f, q + 0.08f, y0 - 0.10f, y0, 0f, 0.12f, Mat.SteelWhite); w.Box(b, p - 0.08f, q + 0.08f, y1, y1 + 0.08f, 0f, 0.08f, Mat.SteelWhite); foreach (float x in new[] { p - 0.04f, (p + q) / 2f, q + 0.04f }) w.Box(b, x - 0.04f, x + 0.04f, y0, y1, 0f, 0.07f, Mat.SteelDark);
            }
        }

        // ---------------------------------------------------------------- around a hall that lies across the tracks

        /// <summary>The building around the hall that lies across the tracks, in place of its roof and its walls to the sides; y1 = top of the hall's walls.</summary>
        static void TowerOnHall(MeshBuilder b, StationSpec s, float y1)
        {
            Mat foot = Style.Of(s).Foot; float X = s.HallX, Z = s.HallEnd, f = s.Floor; var (low, high) = Rises(s.Line, Z); Layout plan = s.Plan;
            // a level ceiling: over the walls at the ends, which go up and down with the track
            float y0 = y1 + high + 0.02f, deck = f - 0.55f + low; b.X = Matrix4x4.Identity; b.Level = true;
            foreach (int g in new[] { -1, 1 }) b.Box(-X - 0.10f, X + 0.10f, y1 + low - 0.06f, y0 + 0.05f, g * Z - 0.09f, g * Z + 0.09f, Mat.SteelWhite);
            int across = Math.Max(4, (int)MathF.Round(2f * X / 6.8f)); float apart = 2f * (X - 0.4f) / across;
            for (int i = 0; i < across; i++)
            {
                float x = (i - (across - 1) / 2f) * apart; LightLine(b, x, 0.07f, y0 - 0.012f, -Z + 0.8f, Z - 0.8f, new List<Hole>());
                for (float z = 3.6f; z < Z - 1f; z += StationSpec.Part) foreach (int g in new[] { -1, 1 }) b.Lamp(P(x, y0 - 0.3f, g * z), 1f, true);
            }
            // the opening for the trains: from the outer edge of what lies there to that on the other side
            float left = plan.Tracks[0] - 2.6f, right = plan.Tracks[plan.Tracks.Length - 1] + 2.6f; foreach (Layout.Platform p in plan.Platforms) { left = MathF.Min(left, p.X0); right = MathF.Max(right, p.X1); }
            const float out0 = 0.22f; left = MathF.Max(left - 0.35f, -X + 1.2f); right = MathF.Min(right + 0.35f, X - 1.2f);
            var k = new Block { X0 = -X - out0, X1 = X + out0, Z0 = -Z - out0, Z1 = Z + out0, Pz = Math.Clamp(Z * 0.16f, 1.3f, 3f), T = Style.Of(s) }; k.Px0 = MathF.Min(3.2f, left - k.X0); k.Px1 = MathF.Min(3.2f, k.X1 - right);
            float Ground(int g, float z) => s.Cut == null ? 0f : s.Cut.Beside(s, g, z);
            foreach (int g in new[] { -1, 1 })
            {
                Side w = k.Sides[g > 0 ? 0 : 1]; var (a, c) = k.Between(w); float lowest = float.MaxValue, most = float.MinValue; for (float z = -Z; z <= Z + 0.01f; z += 1f) { float y = Ground(g, z) + (s.Cut == null ? s.Line.Rise(z) : 0f); lowest = MathF.Min(lowest, y); most = MathF.Max(most, y); }
                float under = lowest - 0.8f - s.Down, ground = most; foreach (int e in new[] { -1, 1 }) PierAlong(b, k, g, e, under, y0);
                // under the hall: closed, but for the way to the lift and to the street
                bool way = s.Cut == null && (g == s.Front || s.Back); float d0 = HallWay0, d1 = HallWay1, over = ground + 2.75f; if (deck - ground > 2.2f)
                {
                    if (way && over + 0.4f < deck) { Lining(b, w, -Z, Z, under, deck, d0, d1, over); WayIn(b, foot, w, d0, d1, ground, over, MathF.Max(over + 0.35f, MathF.Min(ground + 4.0f, deck)), 1.8f); } else Lining(b, w, -Z, Z, under, deck);
                    float mid = MathF.Min(ground + 4.0f, deck); if (deck - mid < 2.4f) mid = deck;
                    void Lower(float p, float q) { if (q - p < 1f) { w.Box(b, p, q, under, mid, -0.10f, BandOut, foot); return; } w.Box(b, p, q, under, ground + 0.02f, -0.10f, BandOut, foot); Windows(b, w, p, q, ground, mid, 0.7f, 0.55f, foot, 11, 4); }
                    if (way && over + 0.4f < deck) { Lower(a, d0 - 0.3f); Lower(d1 + 0.3f, c); } else Lower(a, c);
                    if (mid < deck) Windows(b, w, a, c, mid, deck, 0.8f, 0.4f, foot, 12, 3);
                }
                else w.Box(b, a, c, under, deck, -0.22f, BandOut, foot);
                // the hall itself: glass from floor to ceiling
                w.Box(b, a, c, deck, f + low + 0.45f, -0.10f, PierOut + 0.06f, Mat.SteelWhite); Lining(b, w, -Z, Z, f + low + 0.4f, y0); Windows(b, w, a, c, f + low + 0.45f, y0, 0f, 0f, Mat.SteelWhite, 21, 7, 2); Fins(b, w, a, c, f + low + 0.45f, y0, PierOut, Mat.Wood);
                NameOn(b, w, 0f, y0 + TowerSlab / 2f, MathF.Min(2f * Z - 2f * k.Pz - 0.6f, 9.6f), PierOut + 0.24f);
            }
            foreach (int e in new[] { -1, 1 })
            {
                // beside the trains: walls from the ground to the hall, and a dark frame round the opening
                Side w = k.Sides[e > 0 ? 2 : 3]; float z = e * Z;
                foreach (int g in new[] { -1, 1 })
                {
                    float down = Ground(g, z) + (s.Cut == null ? s.Line.Rise(z) : 0f), p = g > 0 ? right : k.X0 + 0.12f, q = g > 0 ? k.X1 - 0.12f : left; if (deck - down < 0.6f) continue; w.Box(b, p, q, down - 0.8f - s.Down, deck, -0.22f, PierOut, foot);
                    if (deck - down > 3f) { float at = g > 0 ? right : left; w.Box(b, MathF.Min(at, at - g * 0.25f), MathF.Max(at, at - g * 0.25f), s.Line.Rise(z) - 0.2f, deck, -0.7f, PierOut + 0.12f, Mat.SteelDark); }
                }
                w.Box(b, left - 0.02f, right + 0.02f, f - 1.12f + s.Line.Rise(z), f - 0.40f + s.Line.Rise(z), -0.10f, PierOut + 0.12f, Mat.SteelDark);
            }
            Upper(b, s, k, y0, s.Tower); b.Level = false;
        }

        /// <summary>Under a hall across the tracks: where the building is open to the street, along the track. The lift stands behind it.</summary>
        const float HallWay0 = -3.4f, HallWay1 = 1.2f;

        // ---------------------------------------------------------------- around a station on elevated tracks

        /// <summary>The building around a station on elevated tracks: the hall is its ground floor, the platforms are some storeys up in it.</summary>
        static void TowerOnViaduct(MeshBuilder b, StationSpec s)
        {
            Mat foot = Style.Of(s).Foot; Layout plan = s.Plan; var v = new Viaduct(s); float Z = Viaduct.End(s.Extra), f = s.Floor, X = TowerHalf(plan), hall = Viaduct.HallX(plan); var (low, high) = Rises(s.Line, Z); float y0 = TowerClear + high, deck = low - 0.6f, first = MathF.Min(f + 4.5f, deck), under = f - 1.6f;
            b.X = Matrix4x4.Identity; b.Level = true;
            // the opening for the trains
            float left = plan.Tracks[0] - Viaduct.DeckEdge, right = plan.Tracks[plan.Tracks.Length - 1] + Viaduct.DeckEdge, in0 = left, in1 = right, up0 = 0.25f, up1 = 0.25f; foreach (Layout.Platform p in plan.Platforms) { if (p.X0 < in0) { in0 = p.X0; up0 = s.PlatformTop + 0.12f; } if (p.X1 > in1) { in1 = p.X1; up1 = s.PlatformTop + 0.12f; } }
            left = MathF.Max(in0 - 0.35f, -X + 1.0f); right = MathF.Min(in1 + 0.35f, X - 1.0f);
            // the way in from the street: before the gates, as wide as the corner allows
            float half = (s.Inside ? Well.GateHalf : 2.6f) + 1.3f, d0 = v.Gate - half, d1 = MathF.Min(v.Gate + half, Z - 0.9f); var ceiling = new Ceiling(s, hall + 0.9f);
            var k = new Block { X0 = -X, X1 = X, Z0 = -Z, Z1 = Z, Px0 = MathF.Min(3.4f, left + X), Px1 = MathF.Min(3.4f, X - right), Pz = MathF.Min(Math.Clamp(Z * 0.15f, 1.3f, 3.2f), Z - d1 - 0.3f), T = Style.Of(s) };
            foreach (int g in new[] { -1, 1 })
            {
                Side w = k.Sides[g > 0 ? 0 : 1]; var (a, c) = k.Between(w); bool way = g == s.Front || s.Back; foreach (int e in new[] { -1, 1 }) PierAlong(b, k, g, e, under, y0);
                float over = MathF.Max(f + 2.85f, MathF.Min(MathF.Min(f + 3.8f, first - 0.45f), ceiling.At(g * hall) - 0.12f));
                void Ground(float p, float q, int seed) { if (q - p < 1f) { w.Box(b, p, q, under, first, -0.10f, BandOut, foot); return; } w.Box(b, p, q, under, f + 0.02f, -0.10f, BandOut, foot); Windows(b, w, p, q, f, first, 0.55f, 0.60f, foot, seed, 7); }
                if (way) { Lining(b, w, -Z, Z, under, y0, d0, d1, over); WayIn(b, foot, w, d0, d1, f, over, first, 2.6f); Ground(a, d0 - 0.3f, 1); Ground(d1 + 0.3f, c, 2); } else { Lining(b, w, -Z, Z, under, y0); Ground(a, c, 3); }
                // the strip between the hall and this wall
                float x0 = MathF.Min(g * hall, g * (X - 0.12f)), x1 = MathF.Max(g * hall, g * (X - 0.12f)); b.Box(x0, x1, under, f + 0.018f, -Z, Z, Mat.FloorTile, 0f, MeshBuilder.Skip.NegY); b.Box(x0, x1, over + 0.02f, over + 0.12f, -Z, Z, Mat.Wood);
                if (way) b.LampRow(P(g * (hall + X) / 2f, over - 0.1f, d0), P(g * (hall + X) / 2f, over - 0.1f, d1), 2.6f, 0.9f);
                // storeys up to the platforms, then one tall one with the platforms behind it
                var floors = Storeys(first, deck); if (floors.Count == 0) w.Box(b, a, c, first, deck, -0.10f, BandOut, foot); for (int i = 0; i < floors.Count; i++) Windows(b, w, a, c, floors[i].Y0, floors[i].Y1, 0.95f, 0.40f, foot, 5 + i, 3);
                w.Box(b, a, c, deck, deck + 0.65f, -0.10f, PierOut + 0.06f, Mat.SteelWhite); Windows(b, w, a, c, deck + 0.65f, y0, 0f, 0f, Mat.SteelWhite, 31, 7, 3); Fins(b, w, a, c, deck + 0.65f, y0, PierOut + 0.10f, Mat.Wood);
                NameOn(b, w, 0f, y0 + TowerSlab / 2f, MathF.Min(2f * Z - 2f * k.Pz - 0.6f, 12.8f), PierOut + 0.24f);
                // a ledge from what lies nearest up to the wall
                b.Level = false; float e0 = g > 0 ? in1 : -in0, top = g > 0 ? up1 : up0; b.Box(MathF.Min(g * (e0 - 0.02f), g * (X - 0.12f)), MathF.Max(g * (e0 - 0.02f), g * (X - 0.12f)), Viaduct.Under, top, -Z, Z, Mat.Concrete); b.Level = true;
            }
            foreach (int e in new[] { -1, 1 })
            {
                Side w = k.Sides[e > 0 ? 2 : 3]; float rise = s.Line.Rise(e * Z);
                w.Box(b, k.X0 + 0.12f, left, under, y0, -0.22f, PierOut, foot); w.Box(b, right, k.X1 - 0.12f, under, y0, -0.22f, PierOut, foot);
                // below the tracks and platforms: closed up to them, open for stairs that go out here
                bool Deck(float x) { foreach (float t in plan.Tracks) if (MathF.Abs(x - t) < Viaduct.DeckEdge - 0.02f) return true; return false; } bool Stair(float x, float room) { if (!s.Inside) foreach (Layout.Platform p in plan.Platforms) if (MathF.Abs(x - p.StairX) < StairHalf + 0.12f + room) return true; return false; }
                var cuts = new List<float> { left, right }; void Cut(float x) { if (x > left + 0.05f && x < right - 0.05f) cuts.Add(x); } foreach (float t in plan.Tracks) foreach (int g in new[] { -1, 1 }) Cut(t + g * Viaduct.DeckEdge); if (!s.Inside) foreach (Layout.Platform p in plan.Platforms) foreach (int g in new[] { -1, 1 }) Cut(p.StairX + g * (StairHalf + 0.12f));
                cuts.Sort(); for (int i = 0; i + 1 < cuts.Count; i++) { float p = cuts[i], q = cuts[i + 1], x = (p + q) / 2f; if (q - p > 0.03f) w.Box(b, p, q, Stair(x, 0f) ? f + 2.98f : under, (Deck(x) ? Viaduct.DeckUnder : Viaduct.Under) + rise + 0.05f, -0.22f, 0f, foot); }
                float roof = Viaduct.DeckUnder + rise - 0.35f; int row = 0; void Row(float p, float q) { float t0 = p + 1.0f, t1 = MathF.Min(q - 0.7f, roof); if (t1 - t0 > 0.9f) Holes(b, w, left + 0.5f, right - 0.5f, t0, t1, 70 + row, (m, n) => { for (float x = m; x <= n; x += 0.2f) if (Stair(x, 0.3f)) return false; return true; }); row++; }
                Row(f, first); foreach (var (p, q) in Storeys(first, deck)) Row(p, q);
                // a dark frame round the opening
                float sole = Viaduct.Under + rise - 0.25f; w.Box(b, left - 0.02f, left + 0.28f, sole, y0, -0.8f, PierOut + 0.12f, Mat.SteelDark); w.Box(b, right - 0.28f, right + 0.02f, sole, y0, -0.8f, PierOut + 0.12f, Mat.SteelDark); w.Box(b, left, right, y0 - 0.30f, y0 + 0.02f, -0.8f, PierOut + 0.12f, Mat.SteelDark);
            }
            foreach (int g in new[] { -1, 1 }) LightLine(b, g * (X - 1.4f), 0.06f, y0 - 0.012f, -Z + 0.8f, Z - 0.8f, new List<Hole>());
            foreach (Layout.Platform p in plan.Platforms) LightLine(b, p.Middle, 0.08f, y0 - 0.012f, -Z + 0.8f, Z - 0.8f, new List<Hole>());
            Upper(b, s, k, y0, s.Tower); b.Level = false;
        }

        /// <summary>Where its walls to both sides stand, every two metres: across (X) and along (Y) the tracks. Nothing else may be there.</summary>
        public static List<Vector2> TowerLegs(Layout plan, float extra)
        {
            float Z = Viaduct.End(extra), x = TowerHalf(plan) - 0.3f; var r = new List<Vector2>(); int n = (int)MathF.Ceiling(Z); foreach (int g in new[] { -1, 1 }) for (int i = 0; i <= n; i++) r.Add(new Vector2(g * x, -Z + 2f * Z * i / n)); return r;
        }

        /// <summary>Half its width across elevated tracks.</summary>
        public static float TowerHalf(Layout plan)
        {
            float e = Viaduct.HallX(plan) + 0.9f; e = MathF.Max(e, MathF.Max(-plan.Tracks[0], plan.Tracks[plan.Tracks.Length - 1]) + Viaduct.DeckEdge + 0.4f);
            foreach (Layout.Platform p in plan.Platforms) e = MathF.Max(e, MathF.Max(-p.X0, p.X1) + 0.5f); return e + 1.1f;
        }

        // ---------------------------------------------------------------- around the hall of a terminus

        /// <summary>The building around the hall of a terminus. H = ceiling of the hall, X = half its width, D its depth, under = how far down its base goes. The front stays clear glass between the piers.</summary>
        static void TowerOnHead(MeshBuilder b, StationSpec s, float X, float D, float H, float under)
        {
            const float o = 0.10f; Mat foot = Style.Of(s).Foot; var k = new Block { T = Style.Of(s), X0 = -X - o, X1 = X + o, Z0 = -o, Z1 = D + o, Px0 = 1.7f, Px1 = 1.7f, Pz = 1.7f };
            foreach (int g in new[] { -1, 1 })
            {
                Side w = k.Sides[g > 0 ? 0 : 1]; var (a, c) = k.Between(w); foreach (int e in new[] { -1, 1 }) PierAlong(b, k, g, e, under, H); PierAcross(b, k, g, 1, under, H); PierAcross(b, k, g, -1, HeadLintel + 0.3f, H);
                w.Box(b, a, c, under, 0.02f, -0.10f, BandOut, foot); Lining(b, w, 0.1f, D, 0f, H); Windows(b, w, a, c, 0f, H, 0.7f, 0.2f, foot, 15, 7, 3); Fins(b, w, a, c, 0.7f, H, PierOut, Mat.Wood);
            }
            Side back = k.Sides[3]; var (l, r) = k.Between(back); Windows(b, back, l, r, HeadLintel + 0.3f, H, 0f, 0f, Mat.SteelWhite, 16, 7); back.Box(b, -X, X, HeadLintel + 0.3f, H, -0.3f, -0.14f, Mat.Panel);
            Upper(b, s, k, H, s.Tower); float at = k.Z1 + PierOut + 0.10f, end = D + 4.4f, side = X + 0.8f;
            b.Box(-side, side, H, H + 0.34f, at - 0.02f, end, Mat.SteelWhite, 0.02f, MeshBuilder.Skip.NegY); b.UVOrigin = Q(-X, 0f); b.Quad(P(-side, H, at), P(side, H, at), P(side, H, end), P(-side, H, end), -Vector3.UnitY, Mat.Wood); b.UVOrigin = Vector2.Zero;
            foreach (float x in new[] { -X + 0.4f, X - 0.4f }) b.Beam(P(x, H + TowerSlab - 0.1f, at), P(x, H + 0.30f, end - 0.4f), 0.10f, 0.10f, Mat.SteelWhite);
        }

        // ---------------------------------------------------------------- what stores and shops show

        /// <summary>Lines of light along the outside of a storey, some of them off; and a few lamps.</summary>
        static void Lines(MeshBuilder b, float x0, float x1, float z0, float z1, float y, float in1, int seed, float lamp)
        {
            void Line(bool alongX, float fix, float a, float e)
            {
                int n = Math.Max(1, (int)MathF.Round((e - a) / 3f)); float d = (e - a) / n; const float half = 0.07f;
                for (int i = 0; i < n; i++)
                {
                    seed = unchecked(seed * 1103515245 + 12345); if ((seed >> 16 & 7) < 2) continue; float p = a + i * d + 0.25f, q = a + (i + 1) * d - 0.25f;
                    if (alongX) b.Quad(P(p, y, fix - half), P(q, y, fix - half), P(q, y, fix + half), P(p, y, fix + half), -Vector3.UnitY, Mat.LedWhite); else b.Quad(P(fix - half, y, p), P(fix + half, y, p), P(fix + half, y, q), P(fix - half, y, q), -Vector3.UnitY, Mat.LedWhite);
                }
            }
            Line(true, z0 + in1, x0 + 0.6f, x1 - 0.6f); Line(true, z1 - in1, x0 + 0.6f, x1 - 0.6f); Line(false, x0 + in1, z0 + 0.6f, z1 - 0.6f); Line(false, x1 - in1, z0 + 0.6f, z1 - 0.6f);
            if (lamp <= 0f) return; float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, qx = (x1 - x0) / 4f;
            foreach (int g in new[] { -1, 1 }) { b.Lamp(P(g < 0 ? x0 + in1 : x1 - in1, y - 0.3f, cz), lamp, true); foreach (int e in new[] { -1, 1 }) b.Lamp(P(cx + e * qx, y - 0.3f, g < 0 ? z0 + in1 : z1 - in1), lamp, true); }
        }

        /// <summary>A display table with goods, or a tall rack.</summary>
        static void Counter(MeshBuilder b, Vector3 p, bool alongX, int seed)
        {
            Mat[] goods = { Mat.SeatShell, Mat.ClothB, Mat.TrainStripe, Mat.WhiteLine, Mat.Tactile, Mat.Wood }; float hx = alongX ? 0.9f : 0.35f, hz = alongX ? 0.35f : 0.9f; bool tall = (seed & 3) == 0;
            if (tall)
            {
                b.Box(p.X - hx, p.X + hx, p.Y, p.Y + 0.12f, p.Z - hz, p.Z + hz, Mat.SteelDark); for (int r = 0; r < 4; r++) { float y = p.Y + 0.14f + r * 0.44f; b.Box(p.X - hx, p.X + hx, y, y + 0.03f, p.Z - hz, p.Z + hz, Mat.SteelWhite); b.Box(p.X - hx * 0.9f, p.X + hx * 0.9f, y + 0.03f, y + 0.33f, p.Z - hz * 0.9f, p.Z + hz * 0.9f, goods[Math.Abs(seed + r * 5) % goods.Length]); }
                return;
            }
            b.Box(p.X - hx, p.X + hx, p.Y + 0.76f, p.Y + 0.80f, p.Z - hz, p.Z + hz, Mat.Wood, 0.01f); b.Box(p.X - hx * 0.8f, p.X + hx * 0.8f, p.Y, p.Y + 0.76f, p.Z - hz * 0.7f, p.Z + hz * 0.7f, Mat.SteelWhite);
            for (int i = 0; i < 3; i++) { float t = (i - 1) * 0.55f, x = p.X + (alongX ? t : 0f), z = p.Z + (alongX ? 0f : t), h = 0.12f + 0.07f * (Math.Abs(seed + i) % 4); b.Box(x - 0.2f, x + 0.2f, p.Y + 0.80f, p.Y + 0.80f + h, z - 0.2f, z + 0.2f, goods[Math.Abs(seed + i * 3) % goods.Length], 0.01f); }
        }
    }
}
