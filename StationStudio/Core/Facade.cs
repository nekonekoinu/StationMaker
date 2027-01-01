using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The outside of the buildings over and beside a station (up to 0.32 flat bands and one colour of glass: beside the game's own buildings it
    /// looked like a stage set). Walls follow an outline with round corners; storeys are bands of Strips with ledges, posts and fins before them.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>A piece of wall seen from above: from A to B with what is outside at each end (longer than 1 at a sharp corner, so that everything moved outwards still meets), and which windows of the band it shows.</summary>
        readonly struct Run
        {
            public readonly Vector2 A, B, NA, NB; public readonly float U0, U1; public readonly bool Round;
            public Run(Vector2 a, Vector2 b, Vector2 na, Vector2 nb, float u0, float u1, bool round) { A = a; B = b; NA = na; NB = nb; U0 = u0; U1 = u1; Round = round; }
            /// <summary>Number of windows, of a straight piece.</summary>
            public int Bays => Math.Max(1, (int)MathF.Round(U1 - U0));
        }

        /// <summary>A rectangle with round corners, as the outline of walls.</summary>
        sealed class Outline
        {
            public readonly float X0, X1, Z0, Z1, R; public readonly List<Run> Runs = new List<Run>(); readonly List<Vector2> _arc = new List<Vector2>();      // a quarter circle of radius 1, from +x to +z

            public Outline(float x0, float x1, float z0, float z1, float r, int lod)
            {
                X0 = x0; X1 = x1; Z0 = z0; Z1 = z1; R = r = MathF.Max(0f, MathF.Min(r, MathF.Min(x1 - x0, z1 - z0) / 2f - 0.8f)); int seg = r < 0.05f ? 0 : r < 1f ? lod == 0 ? 2 : 1 : lod == 0 ? 6 : lod == 1 ? 3 : 2;
                for (int i = 0; i <= seg; i++) { float w = seg == 0 ? MathF.PI / 4f : MathF.PI / 2f * i / seg; _arc.Add(new Vector2(MathF.Cos(w), MathF.Sin(w))); }
                // round it goes: the side at x1 with z growing, that at z1 with x falling, x0, z0
                float u = 0f; var centres = new[] { Q(x1 - r, z1 - r), Q(x0 + r, z1 - r), Q(x0 + r, z0 + r), Q(x1 - r, z0 + r) }; var outs = new[] { Q(1, 0), Q(0, 1), Q(-1, 0), Q(0, -1) };
                Vector2 Turn(Vector2 v, int k) => k == 0 ? v : k == 1 ? Q(-v.Y, v.X) : k == 2 ? -v : Q(v.Y, -v.X);
                for (int k = 0; k < 4; k++)
                {
                    Vector2 n = outs[k], next = outs[(k + 1) % 4], from = centres[(k + 3) % 4] + n * r, to = centres[k] + n * r; Vector2 na = seg == 0 ? n + outs[(k + 3) % 4] : n, nb = seg == 0 ? n + next : n;
                    int bays = StationStudio.ModernStation.Bays((to - from).Length()); Runs.Add(new Run(from, to, na, nb, u, u + bays, false)); u += bays; if (seg == 0) continue;
                    float arc = MathF.Max(1f, MathF.Round(r * MathF.PI / 2f / Strips.Bay)); for (int i = 0; i < seg; i++) { Vector2 p = Turn(_arc[i], k), q = Turn(_arc[i + 1], k); Runs.Add(new Run(centres[k] + p * r, centres[k] + q * r, p, q, u + arc * i / seg, u + arc * (i + 1) / seg, true)); }
                    u += arc;
                }
            }

            /// <summary>The same with everything moved outwards by o (inwards when negative).</summary>
            public Outline Grown(float o, int lod) => new Outline(X0 - o, X1 + o, Z0 - o, Z1 + o, MathF.Max(0f, R + o), lod);

            /// <summary>A level face over all of it.</summary>
            public void Level(MeshBuilder b, float y, float o, bool up, Mat m)
            {
                Vector3 n = up ? Vector3.UnitY : -Vector3.UnitY; b.Quad(P(X0 - o, y, Z0 + R), P(X1 + o, y, Z0 + R), P(X1 + o, y, Z1 - R), P(X0 - o, y, Z1 - R), n, m); float r = R + o; if (r <= 0f && R <= 0f) return;
                if (_arc.Count == 1) { if (o > 0f) foreach (int g in new[] { -1, 1 }) { float z = g < 0 ? Z0 : Z1; b.Quad(P(X0 - o, y, z), P(X1 + o, y, z), P(X1 + o, y, z + g * o), P(X0 - o, y, z + g * o), n, m); } return; }
                for (int i = 0; i + 1 < _arc.Count; i++) foreach (int g in new[] { -1, 1 })
                {
                    Vector2 p = _arc[i] * r, q = _arc[i + 1] * r; float z = g < 0 ? Z0 + R : Z1 - R; b.Quad(P(X0 + R - p.X, y, z + g * p.Y), P(X1 - R + p.X, y, z + g * p.Y), P(X1 - R + q.X, y, z + g * q.Y), P(X0 + R - q.X, y, z + g * q.Y), n, m);
                }
            }
        }

        static Vector3 At(Vector2 p, float y) => new Vector3(p.X, y, p.Y);
        static Vector3 To(Vector2 n) { n = Vector2.Normalize(n); return new Vector3(n.X, 0f, n.Y); }

        /// <summary>An upright face from a to c. Glass takes the whole height of its band; panels and stone go on in rows from y0 up. u: in windows.</summary>
        static void Pane3(MeshBuilder b, Vector2 a, Vector2 c, Vector2 na, Vector2 nc, float y0, float y1, Mat m, float u0, float u1)
        {
            if (y1 - y0 < 0.01f || (c - a).LengthSquared() < 1e-6f) return; Vector3 n0 = To(na), n1 = To(nc); if (!Strips.Is(m)) { b.Quad(At(a, y0), At(c, y0), At(c, y1), At(a, y1), n0, n1, n1, n0, m); return; }
            Strips.Band band = Strips.Of(m); bool rows = m == Mat.CladLight || m == Mat.CladDark || m == Mat.CladStone || m == Mat.Louvre; u0 /= Strips.Bays; u1 /= Strips.Bays; float high = rows ? band.High : y1 - y0;
            for (float y = y0; y < y1 - 0.005f; y += high) { float t = MathF.Min(y + high, y1), v = rows ? (t - y) / high : 1f; b.Quad(At(a, y), At(c, y), At(c, t), At(a, t), n0, n1, n1, n0, Q(u0, 0f), Q(u1, 0f), Q(u1, v), Q(u0, v), m); }
        }

        /// <summary>A face all round, o before the outline.</summary>
        static void Band(MeshBuilder b, Outline line, float y0, float y1, float o, Mat m, float shift = 0f) { foreach (Run r in line.Runs) Pane3(b, r.A + r.NA * o, r.B + r.NB * o, r.Round ? r.NA : Out(r), r.Round ? r.NB : Out(r), y0, y1, m, r.U0 + shift, r.U1 + shift); }
        static Vector2 Out(Run r) { Vector2 d = r.B - r.A; return Vector2.Normalize(Q(d.Y, -d.X)); }

        /// <summary>A strip all round from o0 to o1 before the outline: its front, and what is seen of it from above and below.</summary>
        static void Ring(MeshBuilder b, Outline line, float y0, float y1, float o0, float o1, Mat m, bool top = true, bool under = true, Mat? flat = null)
        {
            Band(b, line, y0, y1, o1, m); Mat f = flat ?? (Strips.Is(m) ? Mat.SteelDark : m); foreach (Run r in line.Runs) foreach (int g in new[] { -1, 1 })
            {
                if (g > 0 ? !top : !under) continue; float y = g > 0 ? y1 : y0; b.Quad(At(r.A + r.NA * o0, y), At(r.B + r.NB * o0, y), At(r.B + r.NB * o1, y), At(r.A + r.NA * o1, y), P(0, g, 0), f);
            }
        }

        /// <summary>A post before a wall at p: n = outwards, half its width to both sides.</summary>
        static void Post(MeshBuilder b, Vector2 p, Vector2 n, float half, float y0, float y1, float o0, float o1, Mat m, bool ends = false)
        {
            Vector2 t = Q(-n.Y, n.X); Vector2 a = p - t * half, c = p + t * half; float w = half * 2f / Strips.Bay, d = (o1 - o0) / Strips.Bay; Pane3(b, a + n * o1, c + n * o1, n, n, y0, y1, m, 0f, w); Pane3(b, a + n * o0, a + n * o1, -t, -t, y0, y1, m, 0f, d); Pane3(b, c + n * o1, c + n * o0, t, t, y0, y1, m, w, w + d);
            if (ends) foreach (int g in new[] { -1, 1 }) { float y = g > 0 ? y1 : y0; b.Quad(At(a + n * o0, y), At(c + n * o0, y), At(c + n * o1, y), At(a + n * o1, y), P(0, g, 0), Strips.Is(m) ? Mat.SteelDark : m); }
        }

        /// <summary>Posts between the windows all round, at every so many.</summary>
        static void Posts(MeshBuilder b, Outline line, float y0, float y1, int every, float half, float o0, float o1, Mat m, bool round = true, bool ends = false)
        {
            foreach (Run r in line.Runs)
            {
                if (r.Round) { if (round) Post(b, r.A, r.NA, half, y0, y1, o0, o1, m, ends); continue; }
                Vector2 n = Out(r); int c = r.Bays, off = c % every / 2; for (int i = line.R > 0.05f && round ? 1 : 0; i <= c; i++) { if ((i - off) % every != 0) continue; if ((i == 0 || i == c) && line.R <= 0.05f && half > 0.2f) continue; Post(b, Vector2.Lerp(r.A, r.B, i / (float)c), n, half, y0, y1, o0, o1, m, ends); }
            }
        }

        /// <summary>A box with panels or stone on its upright sides, in rows from "from" up when given.</summary>
        static void Clad(MeshBuilder b, float x0, float x1, float y0, float y1, float z0, float z1, Mat m, Mat? top = null)
        {
            if (y1 - y0 < 0.02f) return; (x0, x1) = (MathF.Min(x0, x1), MathF.Max(x0, x1)); (z0, z1) = (MathF.Min(z0, z1), MathF.Max(z0, z1)); if (x1 - x0 < 0.02f || z1 - z0 < 0.02f) return;
            float w = (x1 - x0) / Strips.Bay, d = (z1 - z0) / Strips.Bay; Pane3(b, Q(x1, z0), Q(x1, z1), Q(1, 0), Q(1, 0), y0, y1, m, 0f, d); Pane3(b, Q(x1, z1), Q(x0, z1), Q(0, 1), Q(0, 1), y0, y1, m, 0f, w); Pane3(b, Q(x0, z1), Q(x0, z0), Q(-1, 0), Q(-1, 0), y0, y1, m, 0f, d); Pane3(b, Q(x0, z0), Q(x1, z0), Q(0, -1), Q(0, -1), y0, y1, m, 0f, w);
            Mat f = top ?? (Strips.Is(m) ? m == Mat.CladDark || m == Mat.Louvre ? Mat.SteelDark : Mat.SteelWhite : m); b.Quad(P(x0, y1, z0), P(x1, y1, z0), P(x1, y1, z1), P(x0, y1, z1), Vector3.UnitY, f); b.Quad(P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1), P(x0, y0, z1), -Vector3.UnitY, f);
        }

        // ---------------------------------------------------------------- the three ways to build

        /// <summary>How the walls of a building look: what stands between the storeys, how far the ledges reach, posts and fins.</summary>
        sealed class Style
        {
            public Mat Sill, Foot, Ledge, Fin, Other; public float SillHigh, SillOut, Head, Reach, Thick, FinHalf, FinOut, Round; public int Every; public bool Bright;

            /// <summary>Long ledges and round corners.</summary>
            public static readonly Style Lines = new Style { Sill = Mat.CladGlass, SillHigh = 0.85f, SillOut = 0.05f, Head = 0.12f, Ledge = Mat.SteelWhite, Reach = 0.62f, Thick = 0.17f, Fin = Mat.Alu, Every = 0, Round = 3.2f, Foot = Mat.CladStone, Other = Mat.CladStone, Bright = true };
            /// <summary>Fins from the shops up to the roof.</summary>
            public static readonly Style Upright = new Style { Sill = Mat.CladDark, SillHigh = 0.80f, SillOut = 0.04f, Head = 0.10f, Ledge = Mat.SteelDark, Reach = 0.16f, Thick = 0.12f, Fin = Mat.Alu, FinHalf = 0.045f, FinOut = 0.46f, Every = 1, Round = 0.7f, Foot = Mat.CladDark, Other = Mat.CladDark };
            /// <summary>A deep grid of light panels.</summary>
            public static readonly Style Grid = new Style { Sill = Mat.CladLight, SillHigh = 0.55f, SillOut = 0.34f, Head = 0.25f, Ledge = Mat.SteelWhite, Reach = 0.40f, Thick = 0.08f, Fin = Mat.CladLight, FinHalf = 0.21f, FinOut = 0.36f, Every = 2, Round = 0f, Foot = Mat.CladLight, Other = Mat.CladDark, Bright = true };

            /// <summary>The one that suits the station's look.</summary>
            public static Style Of(StationSpec s) { Mat[] m = s.Look.Materials; return m == null ? Lines : m[(int)Mat.SteelWhite] == Mat.SteelDark ? Upright : m[(int)Mat.SteelDark] == Mat.Alu ? Grid : Lines; }
        }

        static readonly Mat[] s_Window = { Mat.WindowA, Mat.WindowB, Mat.WindowC };

        /// <summary>Storeys one above the other: for each a sill, the windows and a ledge; the posts go through all of them.</summary>
        static void Floors(MeshBuilder b, Outline line, Style t, float y0, int count, int seed)
        {
            const float back = -0.07f; int kind = Dice(seed, 3, 7) % 3; float top = y0 + count * TowerStorey;
            for (int i = 0; i < count; i++)
            {
                float y = y0 + i * TowerStorey, sill = y + t.SillHigh, head = y + TowerStorey - t.Head; bool shut = count > 9 && i == count / 2;      // machines, halfway up
                Ring(b, line, y, sill, back, t.SillOut, t.Sill, true, t.SillOut > 0.2f, t.Bright ? Mat.SteelWhite : Mat.SteelDark); Band(b, line, sill, head, back, shut ? Mat.Louvre : s_Window[(kind + (Dice(seed, i, 5) % 5 == 0 ? 1 : 0)) % 3], Dice(seed, i, 11) % Strips.Bays);
                Ring(b, line, head, y + TowerStorey, back, t.SillOut, t.Sill == Mat.CladGlass ? Mat.SteelDark : t.Bright ? Mat.SteelWhite : Mat.SteelDark, false, true);
                if (t.Reach > 0f && (b.Lod < 2 || t.Reach > 0.3f)) { bool deep = t == Style.Upright && i % 4 == 0; Ring(b, line, y - t.Thick * 0.5f, y + t.Thick * (deep ? 1.6f : 0.5f), t.SillOut - 0.02f, deep ? 0.52f : t.Reach, t.Ledge); }
            }
            float slim = MathF.Max(0.075f, t.SillOut + 0.02f); if (MathF.Abs(slim - t.FinOut) < 0.003f) slim = t.FinOut - 0.004f; if (b.Lod == 0) Posts(b, line, y0, top, 1, 0.028f, back, slim, Mat.SteelDark);
            if (t.Every > 0 && (b.Lod < 2 || t.FinHalf > 0.1f)) Posts(b, line, y0, top, t.Every * (b.Lod == 1 && t.Every == 1 ? 2 : 1), t.FinHalf * (b.Lod == 1 ? 1.4f : 1f), back, t.FinOut, t.Fin, t.Round < 1.5f);
        }

        /// <summary>Stone or panels with single tall windows in them: posts as wide as the windows are narrow.</summary>
        static void Punched(MeshBuilder b, Outline line, Mat wall, float y0, int count, int seed)
        {
            const float back = -0.10f, o = 0.20f; float top = y0 + count * TowerStorey; Mat flat = wall == Mat.CladDark ? Mat.SteelDark : Mat.SteelWhite;
            for (int i = 0; i < count; i++)
            {
                float y = y0 + i * TowerStorey; Ring(b, line, y, y + 0.75f, back, o, wall, true, false, flat); Band(b, line, y + 0.75f, y + 3.30f, back, Mat.WindowC, Dice(seed, i, 13) % Strips.Bays); Ring(b, line, y + 3.30f, y + TowerStorey, back, o, wall, false, true, flat);
                if (b.Lod == 0) Ring(b, line, y + 0.70f, y + 0.78f, o - 0.01f, o + 0.07f, flat);
            }
            Posts(b, line, y0, top, 1, 0.34f, back, o + 0.012f, wall, true);
            foreach (Run r in line.Runs) if (!r.Round && line.R <= 0.05f) { Vector2 n = Out(r), d = Vector2.Normalize(r.B - r.A); foreach (var (p, g) in new[] { (r.A, 1), (r.B, -1) }) Pane3(b, p + d * (g * 0.62f) + n * (o + 0.012f), p - d * (g * (o + 0.012f)) + n * (o + 0.012f), n, n, y0, top, wall, 0f, 0.55f); }
        }

        // ---------------------------------------------------------------- roofs

        /// <summary>A roof with a wall round it: parapet, gravel, and what stands on it.</summary>
        static void Deck(MeshBuilder b, Outline line, float y, float wall, float o, Mat front, Mat cap, Mat ground = Mat.Concrete)
        {
            Ring(b, line, y - 0.02f, y + wall, -0.28f, o, front, false, true); Ring(b, line, y + wall, y + wall + 0.07f, -0.32f, o + 0.05f, cap); foreach (Run r in line.Runs) { Vector2 n0 = r.Round ? r.NA : Out(r), n1 = r.Round ? r.NB : Out(r); Pane3(b, r.A - r.NA * 0.28f, r.B - r.NB * 0.28f, -n0, -n1, y, y + wall, cap, 0f, 1f); }
            line.Level(b, y + 0.12f, -0.27f, true, ground);
        }

        /// <summary>Machines on a roof of x0..x1 by z0..z1: coolers in rows behind louvres, the head of the lift, ducts, a tank.</summary>
        static void Machines(MeshBuilder b, float x0, float x1, float z0, float z1, float y, Style t, int seed)
        {
            float wide = x1 - x0, deep = z1 - z0; if (wide < 4f || deep < 4f) return; bool alongZ = deep >= wide; float a0 = alongZ ? z0 : x0, a1 = alongZ ? z1 : x1, c0 = alongZ ? x0 : z0, c1 = alongZ ? x1 : z1, room = MathF.Min(5.2f, (a1 - a0) * 0.36f);
            void Put(float p0, float p1, float h0, float h1, float q0, float q1, Mat m, Mat? top = null) { if (alongZ) Clad(b, q0, q1, h0, h1, p0, p1, m, top); else Clad(b, p0, p1, h0, h1, q0, q1, m, top); }
            void Bar(float p0, float p1, float h0, float h1, float q0, float q1, Mat m, float bevel = 0f) { if (alongZ) b.Box(q0, q1, h0, h1, p0, p1, m, bevel); else b.Box(p0, p1, h0, h1, q0, q1, m, bevel); }
            Vector3 V(float p, float h, float q) => alongZ ? P(q, h, p) : P(p, h, q);
            // the head of the lifts, with a smaller one for the ropes on it
            float mid = (c0 + c1) / 2f, half = MathF.Min(3.2f, (c1 - c0) / 2f - 0.6f), end = a0 + room; Put(a0, end, y, y + 4.3f, mid - half, mid + half, t.Other == Mat.CladStone ? Mat.CladLight : Mat.CladDark); Bar(a0 - 0.08f, end + 0.08f, y + 4.3f, y + 4.42f, mid - half - 0.08f, mid + half + 0.08f, Mat.SteelDark);
            Put(a0 + room * 0.25f, a0 + room * 0.75f, y + 4.42f, y + 5.9f, mid - half * 0.5f, mid + half * 0.5f, Mat.Louvre); if (b.Lod < 2) { Bar(a0 + 0.9f, a0 + 1.9f, y, y + 2.15f, mid + half, mid + half + 0.05f, Mat.SteelDark); Bar(a0 + 0.7f, a0 + 2.1f, y + 2.35f, y + 2.43f, mid + half, mid + half + 0.8f, Mat.SteelDark); }
            // louvres round the coolers, open above
            float s0 = end + 0.9f, s1 = a1, high = y + 2.9f; if (s1 - s0 > 3.4f)
            {
                foreach (float q in new[] { c0, c1 - 0.12f }) Put(s0, s1, y + 0.25f, high, q, q + 0.12f, Mat.Louvre); foreach (float p in new[] { s0, s1 - 0.12f }) Put(p, p + 0.12f, y + 0.25f, high, c0 + 0.12f, c1 - 0.12f, Mat.Louvre);
                int rows = Math.Max(1, (int)((c1 - c0 - 1.4f) / 2.9f)), n = Math.Max(1, (int)((s1 - s0 - 1.4f) / 2.6f)); float dq = (c1 - c0) / rows, dp = (s1 - s0) / n;
                for (int i = 0; i < n; i++) for (int j = 0; j < rows; j++)
                {
                    if (rows * n > 3 && Dice(i, j, seed) % 6 == 0) continue; float p = s0 + (i + 0.5f) * dp, q = c0 + (j + 0.5f) * dq; Bar(p - 1.02f, p + 1.02f, y + 0.35f, y + 2.05f, q - 1.0f, q + 1.0f, Mat.SteelWhite, 0.03f); if (b.Lod == 2) continue;
                    b.Cylinder(V(p, y + 2.04f, q), V(p, y + 2.34f, q), 0.76f, Mat.Alu, 0.80f, b.Lod == 0 ? 18 : 10, false); b.Cylinder(V(p, y + 2.05f, q), V(p, y + 2.20f, q), 0.74f, Mat.SteelDark, 0.74f, b.Lod == 0 ? 14 : 8); if (b.Lod == 0) { foreach (int g in new[] { -1, 1 }) Bar(p + g * 0.8f - 0.07f, p + g * 0.8f + 0.07f, y + 0.12f, y + 0.36f, q - 0.95f, q + 0.95f, Mat.SteelDark); for (float h = y + 0.6f; h < y + 1.9f; h += 0.16f) Bar(p - 1.035f, p + 1.035f, h, h + 0.05f, q - 0.9f, q + 0.9f, Mat.SteelDark); }
                }
            }
            if (b.Lod == 2) return;
            // a duct from one to the other, with a cowl
            float dz = mid - half - 0.75f; if (dz - 0.45f > c0 - 2f) { Bar(a0 + 0.6f, s0 + 0.3f, y + 0.35f, y + 1.05f, MathF.Max(c0 - 1.2f, dz - 0.4f), dz + 0.4f, Mat.Alu, 0.02f); }
        }

        /// <summary>A thin mast with rods for the lightning.</summary>
        static void Mast(MeshBuilder b, float x, float z, float y, float high)
        {
            b.Cylinder(P(x, y, z), P(x, y + high * 0.55f, z), 0.13f, Mat.SteelWhite, 0.10f, b.Lod == 0 ? 10 : 6); b.Cylinder(P(x, y + high * 0.55f, z), P(x, y + high, z), 0.065f, Mat.SteelWhite, 0.03f, 6); if (b.Lod == 2) return;
            foreach (float h in new[] { 0.42f, 0.50f }) foreach (int g in new[] { -1, 1 }) b.Box(x + g * 0.35f - 0.12f, x + g * 0.35f + 0.12f, y + high * h, y + high * h + 0.9f, z - 0.06f, z + 0.06f, Mat.SteelWhite); b.Box(x - 0.4f, x + 0.4f, y + high * 0.46f, y + high * 0.46f + 0.05f, z - 0.03f, z + 0.03f, Mat.SteelDark);
        }

        /// <summary>A terrace round what stands on it: a glass rail, beds with shrubs. in0: how wide it is.</summary>
        static void Terrace(MeshBuilder b, Outline line, float y, float wide, int seed)
        {
            foreach (Run r in line.Runs) { Vector2 a = r.A - r.NA * 0.10f, c = r.B - r.NB * 0.10f; b.Quad(At(a, y), At(c, y), At(c, y + 0.95f), At(a, y + 0.95f), To(r.NA), To(r.NB), To(r.NB), To(r.NA), Mat.Glass); }
            if (b.Lod < 2) Ring(b, line, y + 0.95f, y + 1.0f, -0.13f, -0.07f, Mat.Alu); if (wide < 1.3f) return;
            foreach (Run r in line.Runs)
            {
                if (r.Round) continue; Vector2 n = Out(r), d = r.B - r.A; float len = d.Length(); d /= len; int k = (int)(len / 6f); for (int i = 0; i < k; i++)
                {
                    float at = (i + 0.5f) * len / k; if (Dice(i, (int)MathF.Abs(n.X * 3f + n.Y), seed) % 4 == 0) continue; Vector2 p = r.A + d * at - n * 0.75f; Post(b, p - n * 0.3f, n, 2.0f, y - 0.1f, y + 0.42f, 0f, 0.6f, Mat.SteelDark, true); b.Quad(At(p - d * 1.95f - n * 0.27f, y + 0.425f), At(p + d * 1.95f - n * 0.27f, y + 0.425f), At(p + d * 1.95f + n * 0.27f, y + 0.425f), At(p - d * 1.95f + n * 0.27f, y + 0.425f), Vector3.UnitY, Mat.Bark);
                    for (int j = 0; j < (b.Lod == 0 ? 5 : 3); j++) { float w = (j + 0.5f) / (b.Lod == 0 ? 5 : 3) * 3.6f - 1.8f, s = 0.36f + 0.05f * (Dice(i, j, seed + 3) % 5); b.Sphere(At(p + d * w, y + 0.42f + s * 0.7f), s, Mat.Leaf, b.Lod == 0 ? 9 : 6, b.Lod == 0 ? 5 : 4); }
                }
            }
        }
    }
}
