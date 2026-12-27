using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// One arched roof over all tracks and platforms, in place of the canopies: steel ribs on columns at the backs of the outer platforms (or
    /// beyond an outermost track without one), roofing on the flanks and glass along the crown. The wires hang from the ribs. The signs hang
    /// from slim booms over the platforms, at the height where the canopies would be.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>The widest a great roof can be, from column to column.</summary>
        public const float WidestRoof = 70f;
        const float BoomY = 3.30f;                  // over the platform: underside of the booms
        const float RoofBeside = 2.6f;              // from an outermost track without a platform to the columns
        const float GableY = 8.25f;                 // the glass of the ends begins over the wires

        /// <summary>The curve of the great roof across the tracks: half an ellipse on two columns.</summary>
        readonly struct Arch
        {
            public readonly float C, W, Y0, R; public readonly bool Left, Right;    // Left, Right: the column stands on a platform
            public Arch(StationSpec s)
            {
                Layout p = s.Plan; Left = p.LeftSide; Right = p.RightSide; int last = p.Tracks.Length - 1;
                float a = Left ? p.Platforms[0].X0 + 0.14f : p.Tracks[0] - RoofBeside, c = Right ? p.Platforms[p.Platforms.Length - 1].X1 - 0.14f : p.Tracks[last] + RoofBeside;
                C = (a + c) / 2f; W = (c - a) / 2f; Y0 = s.PlatformTop + 4.1f; R = MathF.Min(0.5f * W + 1f, 14f);
                foreach (float t in p.Tracks) { float u = (t - C) / W; R = MathF.Max(R, (8.0f - Y0) / MathF.Sqrt(1f - u * u)); }     // over the wires everywhere
            }
            /// <summary>t from 0 (right) to pi (left); by = metres outside the curve.</summary>
            public Vector2 At(float t, float by = 0f) { float c = MathF.Cos(t), n = MathF.Sin(t); Vector2 o = Out(t); return new Vector2(C + W * c + o.X * by, Y0 + R * n + o.Y * by); }
            public Vector2 Out(float t) => Vector2.Normalize(new Vector2(MathF.Cos(t) * R, MathF.Sin(t) * W));
            public float Y(float x) { float u = (x - C) / W; return Y0 + R * MathF.Sqrt(MathF.Max(0f, 1f - u * u)); }
        }

        /// <summary>From column to column, to see whether it can be built.</summary>
        public static float RoofWidth(Layout plan) => 2f * new Arch(new StationSpec { Plan = plan }).W;
        /// <summary>Its highest point over the track.</summary>
        public static float RoofTop(StationSpec s) { var a = new Arch(s); return a.Y0 + a.R + 0.3f; }

        /// <param name="at">Where the ribs stand; null = as the columns of the canopies.</param>
        /// <param name="gate">Half of the opening for gates in the back of this platform.</param>
        static void GreatRoof(MeshBuilder b, StationSpec s, float z0, float z1, float[] at = null, Func<Layout.Platform, float> gate = null)
        {
            if (at == null) { float bay = Bays(s, z0, z1, out int bays); at = new float[bays + 1]; for (int i = 0; i <= bays; i++) at[i] = z0 + 1f + i * bay; }
            // unlike the canopies it goes on to the ends of the platforms; everything on them, and the gates, stay where they are
            float wall0 = z0, wall1 = z1; var ribs = new List<float>(at);
            if (s.From == null && z0 < 0f && z0 - s.Z0 > 1.5f) { float end = s.Z0 + 0.5f, first = ribs[0]; int k = Math.Max(1, (int)MathF.Round((first - end - 1f) / s.Bay)); for (int i = 1; i <= k; i++) ribs.Insert(0, first + (end + 1f - first) * i / k); z0 = end; }
            if (s.To == null && !s.Head && z1 > 0f && s.Z1 - z1 > 1.5f) { float end = s.Z1 - 0.5f, last = ribs[ribs.Count - 1]; int k = Math.Max(1, (int)MathF.Round((end - 1f - last) / s.Bay)); for (int i = 1; i <= k; i++) ribs.Add(last + (end - 1f - last) * i / k); z1 = end; }
            float every = at.Length > 1 ? at[1] - at[0] : 8f, post0 = at[0] - 0.01f, post1 = at[at.Length - 1] + 0.01f; at = ribs.ToArray();
            var arch = new Arch(s); int n = b.Lod == 0 ? 28 : b.Lod == 1 ? 16 : 8; b.X = Matrix4x4.Identity; float step = MathF.PI / n; const float thick = 0.20f;
            // the skin: roofing with a lining under it on the flanks, glass along the crown
            int glass = (int)MathF.Round(n * 0.32f); bool Clear(int i) => i >= glass && i < n - glass;
            for (int i = 0; i < n; i++)
            {
                float t0 = i * step, t1 = t0 + step; Vector2 p = arch.At(t0), q = arch.At(t1), op = arch.Out(t0), oq = arch.Out(t1); Vector3 np = P(op.X, op.Y, 0f), nq = P(oq.X, oq.Y, 0f);
                if (Clear(i)) { p = arch.At(t0, thick * 0.6f); q = arch.At(t1, thick * 0.6f); b.Quad(P(p.X, p.Y, z0), P(q.X, q.Y, z0), P(q.X, q.Y, z1), P(p.X, p.Y, z1), np, nq, nq, np, Mat.Glass); continue; }
                b.UVOrigin = Q(0f, z0); b.Quad(P(p.X, p.Y, z0), P(q.X, q.Y, z0), P(q.X, q.Y, z1), P(p.X, p.Y, z1), -np, -nq, -nq, -np, Mat.Wood);
                p = arch.At(t0, thick); q = arch.At(t1, thick); b.SwapUV = true; b.Quad(P(p.X, p.Y, z0), P(q.X, q.Y, z0), P(q.X, q.Y, z1), P(p.X, p.Y, z1), np, nq, nq, np, Mat.RoofMetal); b.SwapUV = false;
            }
            b.UVOrigin = Vector2.Zero;
            void Along(float t, float by, float w, float h, Mat m) { Vector2 p = arch.At(t, by); b.Beam(P(p.X, p.Y, z0), P(p.X, p.Y, z1), w, h, m, up: P(arch.Out(t).X, arch.Out(t).Y, 0f), caps: b.Lod == 0, chamfer: 0f); }
            // where glass and roofing meet, and between the panes
            foreach (int i in new[] { glass, n - glass }) Along(i * step, thick * 0.6f, 0.22f, 0.26f, Mat.SteelWhite);
            if (b.Lod < 2) for (int i = glass + 1; i < n - glass; i++) Along(i * step, thick * 0.55f, 0.06f, 0.10f, Mat.SteelWhite);
            if (b.Lod == 0) for (int i = 2; i < glass; i += 3) Along(i * step, -0.09f, 0.12f, 0.16f, Mat.SteelWhite);
            // gutters and the beams on the columns
            foreach (int g in new[] { -1, 1 })
            {
                float x = arch.C + g * arch.W; b.Box(x - 0.15f, x + 0.15f, arch.Y0 - 0.34f, arch.Y0 + 0.04f, z0, z1, Mat.SteelWhite, 0.015f);
                float o = x + g * 0.15f; b.Box(MathF.Min(o, o + g * 0.24f), MathF.Max(o, o + g * 0.24f), arch.Y0 - 0.12f, arch.Y0 + 0.10f, z0, z1, Mat.SteelDark, 0.02f);
            }
            // ribs and columns
            float depth = 0.34f + 0.006f * arch.W;
            foreach (float z in at)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = arch.At(i * step, -depth / 2f), q = arch.At((i + 1) * step, -depth / 2f), d = Vector2.Normalize(q - p) * (depth * 0.04f);
                    b.Beam(P(p.X - d.X, p.Y - d.Y, z), P(q.X + d.X, q.Y + d.Y, z), depth, 0.20f, Mat.SteelWhite, up: Vector3.UnitZ, caps: false, chamfer: b.Lod == 0 ? 0.015f : 0f);
                }
                foreach (int g in new[] { -1, 1 })
                {
                    bool on = g > 0 ? arch.Right : arch.Left; float x = arch.C + g * arch.W, foot = on ? s.PlatformTop : -0.2f; b.Hold(P(x, 0f, z));
                    b.Beam(P(x, foot, z), P(x, arch.Y0 - 0.1f, z), 0.30f, 0.30f, Mat.SteelWhite, 0.30f, 0.30f, up: Vector3.UnitZ, chamfer: 0.03f);
                    if (on) b.Box(x - 0.17f, x + 0.17f, foot - 0.01f, foot + 0.60f, z - 0.17f, z + 0.17f, Mat.SteelDark, 0.02f); else b.Box(x - 0.38f, x + 0.38f, -0.2f, 0.20f, z - 0.38f, z + 0.38f, Mat.Concrete, 0.03f);
                    b.Release();
                }
            }
            // the last rib of either end is a broad rim; over the wires the ends are closed with glass
            foreach (int g in new[] { -1, 1 })
            {
                float z = g < 0 ? z0 : z1; if ((g < 0 ? s.From : s.To) != null) continue;
                for (int i = 0; i < n; i++) { Vector2 p = arch.At(i * step, thick * 0.35f), q = arch.At((i + 1) * step, thick * 0.35f); b.Beam(P(p.X, p.Y, z), P(q.X, q.Y, z), 0.42f, 0.16f, Mat.SteelWhite, up: Vector3.UnitZ, caps: false, chamfer: 0f); }
                Gable(b, arch, z - g * 0.10f, g);
            }
            Booms(b, s, arch, z0, z1, at, wall0, wall1, every, gate, post0, post1);
            WiresFromRoof(b, s, arch, at);
            // some light onto the vault and the tracks
            for (float z = z0 + 6f; z < z1 - 3f; z += 14f) b.Lamp(P(arch.C, arch.Y0 + arch.R * 0.72f, z), 1.6f, true);
        }

        static void Gable(MeshBuilder b, Arch arch, float z, int g)
        {
            if (arch.Y0 + arch.R - GableY < 0.7f) return; float u = (GableY - arch.Y0) / arch.R, half = arch.W * MathF.Sqrt(1f - u * u) - 0.1f; int n = Math.Max(4, 2 * (int)MathF.Round(half / 1.6f)); float d = 2f * half / n;
            b.Beam(P(arch.C - half, GableY, z), P(arch.C + half, GableY, z), 0.16f, 0.22f, Mat.SteelWhite, caps: false, chamfer: 0f);
            for (int i = 0; i < n; i++)
            {
                float x0 = arch.C - half + i * d, x1 = x0 + d, y0 = MathF.Max(GableY, arch.Y(x0) - 0.05f), y1 = MathF.Max(GableY, arch.Y(x1) - 0.05f);
                b.Quad(P(x0, GableY, z), P(x1, GableY, z), P(x1, y1, z), P(x0, y0, z), P(0f, 0f, g), Mat.Glass);
                if (i > 0) b.Beam(P(x0, GableY, z), P(x0, y0, z), 0.07f, 0.12f, Mat.SteelWhite, up: Vector3.UnitZ, caps: false, chamfer: 0f);
            }
        }

        /// <summary>What the signs hang from: two rails with a line of light between them over every edge of a platform.</summary>
        static void Booms(MeshBuilder b, StationSpec s, Arch arch, float z0, float z1, float[] at, float wall0, float wall1, float bay, Func<Layout.Platform, float> gate, float post0, float post1)
        {
            float h = s.PlatformTop, y = h + BoomY, a = z0 + 0.3f, c = z1 - 0.3f;
            void Boom(float x, float half)      // its middle; the rails are over the rods of the signs
            {
                foreach (int g in new[] { -1, 1 }) b.Box(x + g * half - 0.045f, x + g * half + 0.045f, y, y + 0.12f, a, c, Mat.SteelWhite, b.Lod == 0 ? 0.01f : 0f);
                b.Box(x - 0.17f, x + 0.17f, y + 0.02f, y + 0.12f, a, c, Mat.SteelWhite, b.Lod == 0 ? 0.01f : 0f);
                b.Quad(P(x - 0.06f, y + 0.015f, a + 0.1f), P(x + 0.06f, y + 0.015f, a + 0.1f), P(x + 0.06f, y + 0.015f, c - 0.1f), P(x - 0.06f, y + 0.015f, c - 0.1f), -Vector3.UnitY, Mat.LedWhite);
                if (b.Lod < 2) for (float z = a + 0.05f; z < c; z += 2f) b.Box(x - half, x + half, y + 0.04f, y + 0.10f, z - 0.03f, z + 0.03f, Mat.SteelWhite);
            }
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                if (p.Island)
                {
                    b.X = Centre(p); b.Even = true; float half = p.Width / 2f, u = half - 2.3f; bool one = u < 1.05f; float far = one ? 0.87f : u + 0.72f;
                    if (one) Boom(0f, 0.87f); else foreach (int g in new[] { -1, 1 }) Boom(g * u, 0.72f);
                    foreach (int g in new[] { -1, 1 }) b.LampRow(P(g * MathF.Max(u, 0.9f), y - 0.1f, a), P(g * MathF.Max(u, 0.9f), y - 0.1f, c), 7f);
                    foreach (float z in at)
                    {
                        if (z < post0 || z > post1)
                        {
                            // beyond the canopies people walk where a column would be: it hangs from the roof
                            float up = arch.Y((p.X0 + p.X1) / 2f) - 0.25f; foreach (int g in new[] { -1, 1 }) b.Beam(P(g * 0.06f, y + 0.12f, z), P(g * 0.45f, up, z), 0.05f, 0.05f, Mat.SteelWhite, up: Vector3.UnitZ, chamfer: 0f);
                        }
                        else
                        {
                            b.Hold(P(0f, 0f, z)); b.Box(-0.20f, 0.20f, h, h + 0.025f, z - 0.20f, z + 0.20f, Mat.SteelDark, 0.006f); b.Beam(P(0f, h + 0.02f, z), P(0f, y + 0.55f, z), 0.24f, 0.18f, Mat.SteelWhite, 0.16f, 0.14f, up: Vector3.UnitZ, chamfer: 0.02f);
                            b.Box(-0.14f, 0.14f, h + 0.03f, h + 0.60f, z - 0.11f, z + 0.11f, Mat.SteelDark, 0.02f); b.Release();
                        }
                        foreach (int g in new[] { -1, 1 }) { b.Beam(P(0f, y + 0.17f, z), P(g * far, y + 0.15f, z), 0.10f, 0.14f, Mat.SteelWhite, 0.08f, 0.08f, chamfer: 0f); b.Cylinder(P(0f, y + 0.52f, z), P(g * far * 0.86f, y + 0.18f, z), 0.016f, Mat.Stainless, -1, 6, false); }
                    }
                    b.Even = false; continue;
                }
                foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X;
                float x = s.Edge + 2.3f, back = s.Outer - 0.14f; Boom(x, 0.72f); b.LampRow(P(x, y - 0.1f, a), P(x, y - 0.1f, c), 5f);
                foreach (float z in at) { b.Beam(P(back, y + 0.17f, z), P(x - 0.72f, y + 0.15f, z), 0.10f, 0.18f, Mat.SteelWhite, 0.08f, 0.08f, chamfer: 0f); b.Cylinder(P(back, h + 4.0f, z), P(x + 0.2f, y + 0.2f, z), 0.016f, Mat.Stainless, -1, 6, false); }
                float open = gate == null ? 0f : gate(p);
                if (open > 0f) { float g = GateAt(s); if (g - open > wall0 + 1.6f) WindWall(b, s, wall0 + 1f, g - open - 0.1f, bay); if (g + open < wall1 - 1.6f) WindWall(b, s, g + open + 0.1f, wall1 - 1f, bay); }
                else WindWall(b, s, wall0 + 1f, wall1 - 1f, bay);
            }
            b.X = Matrix4x4.Identity;
        }

        /// <summary>The overhead wires hang from some of the ribs, as far apart as the recipe wants.</summary>
        static void WiresFromRoof(MeshBuilder b, StationSpec s, Arch arch, float[] at)
        {
            if (!s.Wired) return; const float wire = 6.0f; float last = float.NegativeInfinity;
            for (int i = 0; i < at.Length; i++)
            {
                if (i > 0 && i < at.Length - 1 && at[i + 1] - last <= s.Look.Wires + 1f) continue; float z = at[i]; last = z;
                for (int k = 0; k < s.Plan.Tracks.Length; k++)
                {
                    if (s.IsSubway(k)) continue; float t = s.Plan.Tracks[k], top = arch.Y(t) - 0.35f, low = MathF.Min(top - 0.05f, 7.55f); b.Hold(P(t, 0f, z));
                    foreach (int g in new[] { -1, 1 }) b.Beam(P(t + g * 0.45f, arch.Y(t + g * 0.45f) - 0.30f, z), P(t + g * 0.05f, low, z), 0.06f, 0.06f, Mat.SteelWhite, caps: false, chamfer: 0f);
                    b.Cylinder(P(t, low + 0.04f, z), P(t, low - 0.30f, z), 0.065f, Mat.SteelDark, 0.065f, 10); b.Cylinder(P(t, low - 0.30f, z), P(t, wire, z), 0.028f, Mat.Alu, 0.028f, 8);
                    b.Box(t - 0.03f, t + 0.03f, wire - 0.02f, wire + 0.05f, z - 0.12f, z + 0.12f, Mat.SteelDark); b.Release();
                }
            }
        }
    }
}
