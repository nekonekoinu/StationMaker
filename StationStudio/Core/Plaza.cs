using System;
using System.Numerics;

namespace StationStudio
{
    /// <summary>What can be on the lot beside the square in place of a store (Mall.Storeys 1 and 2): a garden with benches, or a place for bicycles.</summary>
    public static partial class ModernStation
    {
        /// <summary>In the frame of the lot. The street is at z1; g = -1: the square is beside x0, 1: beside x1.</summary>
        static void Plaza(MeshBuilder b, Mall m, float x0, float x1, float z0, float z1)
        {
            int g = -m.Side; if (g < 0) x0 -= 0.5f; else x1 += 0.5f; z1 += 0.3f; const float y = 0.05f;
            b.Box(x0, x1, -1.6f, y - 0.004f, z0, z1, Mat.Concrete, 0f, MeshBuilder.Skip.NegY); b.UVOrigin = Q(x0, z0); b.Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), Vector3.UnitY, Mat.Paver); b.UVOrigin = Vector2.Zero;
            switch (m.Storeys)
            {
                case Mall.Bicycles: Bicycles(b, m, x0, x1, z0, z1, y); break;
                case Mall.Stone: StoneSquare(b, x0, x1, z0, z1, y); break;
                case Mall.Water: WaterSquare(b, x0, x1, z0, z1, y); break;
                case Mall.Canopy: RoundRoof(b, x0, x1, z0, z1, y); break;
                case Mall.Timber: WoodSquare(b, x0, x1, z0, z1, y); break;
                default: Garden(b, x0, x1, z0, z1, y); break;
            }
        }

        /// <summary>A tree of the game's own; in the picture of the model there is nothing.</summary>
        static void SmallTree(MeshBuilder b, Vector3 foot, int seed) => b.Thing(Walkways.Tree, foot, P(MathF.Cos(seed), 0f, MathF.Sin(seed)));

        /// <summary>Benches of the game's own, as many as there is room for, side by side along a line; "front" is where those who sit look. People sit down on them, which they cannot on a model.</summary>
        static void Benches(MeshBuilder b, Vector3 from, Vector3 to, Vector3 front)
        {
            float l = (to - from).Length(); int n = Math.Max(1, (int)(l / BenchLong)); for (int i = 0; i < n; i++) b.Thing(Walkways.Bench, Vector3.Lerp(from, to, (i + 0.5f) / n), front);
        }

        public const float BenchLong = 2.15f;

        /// <summary>Earth with low bushes and flowers in a row.</summary>
        static void Shrubs(MeshBuilder b, Vector3 from, Vector3 to, int n, int seed) { for (int i = 0; i < n; i++) SmallBush(b, Vector3.Lerp(from, to, n == 1 ? 0.5f : i / (n - 1f)), seed + i); }

        static void SmallBush(MeshBuilder b, Vector3 foot, int seed) => b.Thing(seed % 2 == 0 ? Walkways.Bush : Walkways.Bloom, foot, P(MathF.Cos(seed * 2.4f), 0f, MathF.Sin(seed * 2.4f)));

        static void ParkLamp(MeshBuilder b, Vector3 foot)
        {
            b.Beam(foot, foot + P(0f, 3.7f, 0f), 0.10f, 0.10f, Mat.SteelDark, 0.07f, 0.07f); b.Box(foot.X - 0.22f, foot.X + 0.22f, foot.Y + 3.7f, foot.Y + 3.76f, foot.Z - 0.22f, foot.Z + 0.22f, Mat.SteelDark); float y = foot.Y + 3.695f;
            b.Quad(P(foot.X - 0.18f, y, foot.Z - 0.18f), P(foot.X + 0.18f, y, foot.Z - 0.18f), P(foot.X + 0.18f, y, foot.Z + 0.18f), P(foot.X - 0.18f, y, foot.Z + 0.18f), -Vector3.UnitY, Mat.LedWarm); b.Lamp(foot + P(0f, 3.5f, 0f), 1.1f);
        }

        static void Garden(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            // beds in two rows with ways between, a round one with a larger tree in the middle
            float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, deep = z1 - z0, bed = MathF.Min(3.4f, (deep - 6f) / 2f - 0.4f);
            foreach (int gz in new[] { -1, 1 }) foreach (int gx in new[] { -1, 1 }) for (int i = 0; i < 2; i++)
            {
                float p = cx + gx * (3.6f + i * 6.0f), q = p + gx * 4.6f, l = MathF.Min(p, q), r = MathF.Max(p, q), a = cz + gz * (deep / 2f - 0.8f), c = a - gz * bed, k = MathF.Min(a, c), n = MathF.Max(a, c); int seed = i * 4 + (gx + 1) + (gz + 1) / 2;
                if (l < x0 + 0.3f || r > x1 - 0.3f) continue; b.Box(l, r, y, y + 0.42f, k, n, Mat.Concrete, 0.04f, MeshBuilder.Skip.NegY); b.Box(l + 0.18f, r - 0.18f, y + 0.40f, y + 0.46f, k + 0.18f, n - 0.18f, Mat.Bark, 0.02f, MeshBuilder.Skip.NegY);
                float tx = l + 1.3f + 0.2f * (seed % 3), mz = (k + n) / 2f; SmallTree(b, P(tx, y + 0.45f, mz), seed); Shrubs(b, P(tx + 1.2f, y + 0.45f, mz - bed * 0.18f), P(r - 0.75f, y + 0.45f, mz + bed * 0.18f), 2, seed);
                // a bench along the side of the way
                float e = c - gz * 0.50f, h = (l + r) / 2f; Benches(b, P(h - 1.1f, y, e), P(h + 1.1f, y, e), P(0f, 0f, -gz)); if (i == 0) b.Thing(Walkways.Bin, P(h + gx * 1.6f, y, e), P(0f, 0f, -gz));
            }
            float rad = MathF.Min(2.0f, deep / 2f - 3.0f); b.Cylinder(P(cx, y, cz), P(cx, y + 0.42f, cz), rad, Mat.Concrete, rad, 28); b.Cylinder(P(cx, y + 0.40f, cz), P(cx, y + 0.47f, cz), rad - 0.45f, Mat.Bark, rad - 0.45f, 24); b.Cylinder(P(cx, y + 0.42f, cz), P(cx, y + 0.455f, cz), rad - 0.02f, Mat.Wood, rad - 0.02f, 28);
            SmallTree(b, P(cx, y + 0.45f, cz), 21); if (rad > 1.7f) for (int i = 0; i < 4; i++) SmallBush(b, P(cx + 0.95f * MathF.Cos(i * 1.571f), y + 0.45f, cz + 0.95f * MathF.Sin(i * 1.571f)), i);
            foreach (int gx in new[] { -1, 1 }) foreach (int gz in new[] { -1, 1 }) ParkLamp(b, P(cx + gx * 8.9f, y, cz + gz * (deep / 2f - 0.8f - bed / 2f)));
        }

        static void Bicycles(MeshBuilder b, Mall m, float x0, float x1, float z0, float z1, float y)
        {
            // pairs of rows along the street under light roofs, front wheels to each other
            float deep = z1 - z0; int pairs = Math.Max(1, (int)((deep - 0.8f) / 6.2f)); float every = deep / pairs, a = x0 + 1.2f, c = x1 - 1.2f;
            for (int i = 0; i < pairs; i++)
            {
                float z = z0 + (i + 0.5f) * every; const float roof = 2.35f; int posts = 6; float d = (c - a) / posts;
                for (int k = 0; k <= posts; k++) { float x = a + k * d; b.Beam(P(x, y, z), P(x, y + roof + 0.1f, z), 0.10f, 0.10f, Mat.SteelWhite); foreach (int g in new[] { -1, 1 }) b.Beam(P(x, y + roof - 0.02f, z), P(x, y + roof + 0.24f, z + g * 1.95f), 0.06f, 0.10f, Mat.SteelWhite, 0.05f, 0.05f); }
                foreach (int g in new[] { -1, 1 })
                {
                    Vector3 n = Vector3.Normalize(P(0f, 2f, -g * 0.27f)); float l = y + roof + 0.05f, h = y + roof + 0.31f, e = z + g * 2.0f; b.Quad(P(a - 0.4f, l, z), P(c + 0.4f, l, z), P(c + 0.4f, h, e), P(a - 0.4f, h, e), -n, Mat.Panel); b.SwapUV = true; b.Quad(P(a - 0.4f, l + 0.05f, z), P(c + 0.4f, l + 0.05f, z), P(c + 0.4f, h + 0.05f, e), P(a - 0.4f, h + 0.05f, e), n, Mat.RoofMetal); b.SwapUV = false;
                    b.Box(a - 0.42f, c + 0.42f, h - 0.03f, h + 0.08f, MathF.Min(e, e + g * 0.05f), MathF.Max(e, e + g * 0.05f), Mat.SteelWhite); b.Box(a, c, y + 0.20f, y + 0.25f, z + g * 0.22f - 0.025f, z + g * 0.22f + 0.025f, Mat.Stainless);
                }
                b.Quad(P(a, y + roof - 0.015f, z - 0.06f), P(c, y + roof - 0.015f, z - 0.06f), P(c, y + roof - 0.015f, z + 0.06f), P(a, y + roof - 0.015f, z + 0.06f), -Vector3.UnitY, Mat.LedWhite); b.Box(a, c, y + roof - 0.012f, y + roof + 0.05f, z - 0.09f, z + 0.09f, Mat.SteelWhite); b.LampRow(P(a, y + roof - 0.2f, z), P(c, y + roof - 0.2f, z), 7f, 0.9f);
                int count = (int)((c - a) / 0.62f); foreach (int g in new[] { -1, 1 }) for (int k = 0; k < count; k++) { int r = Dice(k, i, g + 3); if (r % 9 < 2) continue; Bicycle(b, P(a + (k + 0.5f) * 0.62f, y, z + g * 0.36f), g, r); }
            }
        }

        /// <summary>The front wheel is at "at", the rest behind it towards g along z.</summary>
        static void Bicycle(MeshBuilder b, Vector3 at, int g, int seed)
        {
            Mat paint = new[] { Mat.SteelDark, Mat.SteelWhite, Mat.SeatShell, Mat.ClothB, Mat.TrainStripe, Mat.Alu }[seed / 11 % 6]; Vector3 A(float along, float up) => at + P(0f, up, g * along); const float r = 0.33f;
            if (b.Lod == 2) { b.Box(at.X - 0.05f, at.X + 0.05f, at.Y + 0.1f, at.Y + 0.85f, MathF.Min(at.Z, at.Z + g * 1.4f), MathF.Max(at.Z, at.Z + g * 1.4f), paint); return; }
            foreach (float w in new[] { 0f, 1.06f })
            {
                int n = b.Lod == 0 ? 14 : 8; for (int i = 0; i < n; i++) { float t = i * 2f * MathF.PI / n, u = t + 2f * MathF.PI / n; b.Beam(A(w + MathF.Cos(t) * r, r + MathF.Sin(t) * r), A(w + MathF.Cos(u) * r, r + MathF.Sin(u) * r), 0.035f, 0.035f, Mat.Rubber, caps: false, chamfer: 0f); }
                if (b.Lod == 0) for (int i = 0; i < 3; i++) { float t = i * MathF.PI / 3f; b.Beam(A(w + MathF.Cos(t) * r, r + MathF.Sin(t) * r), A(w - MathF.Cos(t) * r, r - MathF.Sin(t) * r), 0.008f, 0.008f, Mat.Stainless, caps: false, chamfer: 0f); }
            }
            Vector3 head = A(0.20f, 0.80f), seat = A(0.72f, 0.74f), crank = A(0.62f, 0.27f), rear = A(1.06f, r), front = A(0f, r); foreach (var (p, q) in new[] { (head, crank), (head + P(0f, -0.10f, 0f), seat + P(0f, -0.16f, 0f)), (seat, crank), (crank, rear), (seat + P(0f, -0.08f, 0f), rear), (head, front) }) b.Beam(p, q, 0.035f, 0.035f, paint, caps: false, chamfer: 0f);
            Vector3 bar = A(0.24f, 0.98f); b.Beam(head, bar, 0.03f, 0.03f, Mat.Stainless, caps: false, chamfer: 0f); b.Beam(bar + P(-0.25f, 0f, 0f), bar + P(0.25f, 0f, 0f), 0.03f, 0.03f, Mat.SteelDark, chamfer: 0f); b.Box(at.X - 0.07f, at.X + 0.07f, at.Y + 0.80f, at.Y + 0.86f, MathF.Min(A(0.62f, 0f).Z, A(0.88f, 0f).Z), MathF.Max(A(0.62f, 0f).Z, A(0.88f, 0f).Z), Mat.SteelDark, 0.015f); b.Beam(seat, A(0.74f, 0.81f), 0.03f, 0.03f, Mat.Stainless, caps: false, chamfer: 0f);
            if (seed % 3 != 0) { float z0 = at.Z - g * 0.22f, z1 = at.Z + g * 0.10f; b.Box(at.X - 0.17f, at.X + 0.17f, at.Y + 0.72f, at.Y + 0.95f, MathF.Min(z0, z1), MathF.Max(z0, z1), Mat.Alu); }
        }
    }
}
