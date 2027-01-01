using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;
using Hole = StationStudio.ClassicKit.Hole;
using Moulding = StationStudio.ClassicKit.Moulding;
using Sides = StationStudio.ClassicKit.Sides;
using Skip = StationStudio.MeshBuilder.Skip;

namespace StationStudio
{
    /// <summary>
    /// The grand building: one tall block that reaches from its porch of giant columns right through to the gates, between two broad wings of two thirds its height. The great
    /// hall lies along that block, from the front to the tracks. Beside it the wings leave a court open on either side, by which the tall windows of the hall get their light.
    /// All of it is in metres, x and z as everywhere in the building.
    /// </summary>
    static partial class ClassicHall
    {
        /// <summary>Half of the tall block and of the hall in it; the columns and the openings between them; the wings' front, the hall from its inner columns to the wall with the gates.</summary>
        internal const float BlockHalf = 23.7f, RoomHalf = 20.55f; const float ColumnsHalf = 17.2f, PorchZ = -1.6f, WingZ = 14f, DoorZ = 15.2f, RoomZ = 20.6f; internal const float RoomEnd = 93.4f;
        /// <summary>The middle of the hall: there is the desk, and there the ways through the wings begin.</summary>
        internal const float RoomMid = (RoomZ + RoomEnd) / 2f;
        const float ColumnTop = 22f, BlockCornice = 26f, BlockTop = 34.6f, WingWindow = 16.8f, WingCornice = 19.9f, WingTop = 25f, WingRoof = 24.1f;
        /// <summary>The corners of a wing stand forward a little, and so does the middle of its end.</summary>
        internal const float Corner = 13.5f, Forward = 0.35f; const float EndHalf = 9.3f;
        /// <summary>The court: out to there, from and to there, and the roof over the rooms below it.</summary>
        const float CourtX = 37f, CourtZ0 = 28.2f, CourtZ1 = 85.8f, CourtRoof = 11.7f;
        const int SideBays = 9; const float SideBay = (RoomEnd - RoomZ) / SideBays, SideHalf = 2.9f, SideLow = 6.4f, SideHigh = 22.2f, OverCourt = 12.6f;
        /// <summary>Half of a gate in the wall towards the tracks.</summary>
        internal const float GrandGate = 1.9f;
        internal static float[] RearBays => s_Five; static readonly float[] s_Five = { -12.4f, -6.2f, 0f, 6.2f, 12.4f }, s_Six = { -15.5f, -9.3f, -3.1f, 3.1f, 9.3f, 15.5f };
        static float SideAt(int i) => RoomZ + (i + 0.5f) * SideBay;
        /// <summary>A place along a face as its frame counts: to the right of who stands before it.</summary>
        static float Along(int to, float w) => to == 0 || to == 2 ? w : -w;
        static float Into(int to, float off, float deep) => to == 0 || to == 3 ? off + deep : off - deep;

        // ---------------------------------------------------------------- parts

        /// <summary>A giant column with a head of leaves in two rows and scrolls at its corners.</summary>
        static void Giant(ClassicKit k, float x, float z, float y0, float y1, float r, Mat head = A.Stone)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float H = 2.4f * r, neck = y1 - H, foot = y0 + 0.95f * r; Vector3 c = V(x, 0f, z); float q = r * 1.36f; b.Box(x - q, x + q, y0, y0 + 0.36f * r, z - q, z + q, A.Stone, near ? 0.03f : 0f, Skip.NegY);
            k.Lathe(c, new[] { (r * 1.3f, y0 + 0.36f * r), (r * 1.34f, y0 + 0.46f * r), (r * 1.3f, y0 + 0.58f * r), (r * 1.12f, y0 + 0.62f * r), (r * 1.12f, y0 + 0.7f * r), (r * 1.19f, y0 + 0.78f * r), (r * 1.12f, y0 + 0.86f * r), (r, foot) }, A.Stone, 40);
            int seg = near ? 40 : k.Lod == 1 ? 16 : 8; (float R, float Y)[] p = far ? new[] { (r, foot), (r * 0.86f, neck) } : new[] { (r, foot), (r * 0.985f, y0 + (neck - y0) * 0.4f), (r * 0.86f, neck) }; const int flutes = 24;
            for (int m = 0; m + 1 < p.Length; m++) for (int i = 0; i < seg; i++)
            {
                Vector3 D(int j) { float a = j * 2f * MathF.PI / seg; return V(MathF.Cos(a), 0f, MathF.Sin(a)); } Vector3 d = D(i), e = D(i + 1); float u0 = i * flutes / (float)seg / 32f, u1 = (i + 1) * flutes / (float)seg / 32f;
                b.Quad(c + d * p[m].R + V(0, p[m].Y, 0), c + e * p[m].R + V(0, p[m].Y, 0), c + e * p[m + 1].R + V(0, p[m + 1].Y, 0), c + d * p[m + 1].R + V(0, p[m + 1].Y, 0), d, e, e, d, A.In(A.Flutes, u0, 0.1f), A.In(A.Flutes, u1, 0.1f), A.In(A.Flutes, u1, 0.9f), A.In(A.Flutes, u0, 0.9f), A.Art);
            }
            k.Lathe(c, new[] { (r * 0.88f, neck), (r * 0.95f, neck + 0.05f * r), (r * 0.95f, neck + 0.12f * r), (r * 0.86f, neck + 0.16f * r), (r * 0.9f, neck + 0.55f * H), (r * 1.2f, neck + 0.88f * H) }, head, 32);
            if (!far)
            {
                Vector3 up = Vector3.UnitY; void Leaves(int n, float turn, (float R, float Y, float W)[] s)
                {
                    for (int i = 0; i < n; i++) { float a = (i + turn) * 2f * MathF.PI / n; Vector3 o = V(MathF.Cos(a), 0f, MathF.Sin(a)), t = V(-o.Z, 0f, o.X); for (int j = 0; j + 1 < s.Length; j++) { Vector3 f = c + o * (s[j].R * r) + up * (neck + s[j].Y * H), e = c + o * (s[j + 1].R * r) + up * (neck + s[j + 1].Y * H); b.Beam(f, e, s[j].W * r, 0.09f * r, head, s[j + 1].W * r, 0.07f * r, Vector3.Cross(t, Vector3.Normalize(e - f)), chamfer: 0f); } }
                }
                if (near) Leaves(8, 0f, new[] { (0.93f, 0.08f, 0.50f), (1.02f, 0.30f, 0.58f), (1.20f, 0.42f, 0.36f), (1.27f, 0.36f, 0.14f) });
                Leaves(8, 0.5f, near ? new[] { (0.94f, 0.12f, 0.42f), (1.04f, 0.52f, 0.52f), (1.24f, 0.67f, 0.34f), (1.33f, 0.60f, 0.12f) } : new[] { (0.98f, 0.12f, 0.6f), (1.26f, 0.66f, 0.4f) });
                for (int i = 0; i < 4; i++) { float a = (i + 0.5f) * MathF.PI / 2f; Vector3 o = V(MathF.Cos(a), 0f, MathF.Sin(a)), t = V(-o.Z, 0f, o.X), s = c + o * (1.52f * r) + up * (neck + 0.76f * H); b.Beam(c + o * (1.0f * r) + up * (neck + 0.55f * H), s + up * (0.07f * H), 0.22f * r, 0.12f * r, head, 0.24f * r, 0.12f * r, t, chamfer: 0f); if (near) b.Cylinder(s - t * (0.15f * r), s + t * (0.15f * r), 0.19f * r, head, -1, 10); }
            }
            q = 1.3f * r; b.Box(x - q, x + q, neck + 0.88f * H, neck + 0.94f * H, z - q, z + q, head, 0f); q = 1.38f * r; b.Box(x - q, x + q, neck + 0.94f * H, y1, z - q, z + q, head, near ? 0.02f : 0f, Skip.PosY);
        }

        /// <summary>A flat one on a wall, 2w wide.</summary>
        static void Flat(ClassicKit k, float x, float y0, float y1, float w, float o, Mat m, Mat head)
        {
            MeshBuilder b = k.B; const Skip s = Skip.PosZ; float neck = y1 - 2f; b.Box(x - w, x + w, y0, neck - 0.06f, -o, 0f, m, 0f, s | Skip.PosY); if (k.Far) { b.Box(x - w * 1.15f, x + w * 1.15f, neck - 0.1f, y1, -o * 1.6f, 0f, head, 0f, s); return; }
            b.Box(x - w * 1.12f, x + w * 1.12f, neck - 0.12f, neck, -o * 1.2f, 0f, head, 0f, s); b.Box(x - w * 0.98f, x + w * 0.98f, neck, y1 - 0.3f, -o * 1.05f, 0f, head, 0f, s); b.Box(x - w * 1.28f, x + w * 1.28f, y1 - 0.3f, y1, -o * 1.9f, 0f, head, k.Near ? 0.03f : 0f, s); if (!k.Near) return;
            for (int i = 0; i < 5; i++) { float q = x + (i - 2f) * w * 0.4f; b.Box(q - w * 0.13f, q + w * 0.13f, y0 + 0.5f, neck - 0.5f, -o - 0.05f, -o, m, 0.02f, s); }
            foreach (var (n, lo, hi, d) in new[] { (4, 0.05f, 0.85f, 1.5f), (3, 0.6f, 1.5f, 1.8f) }) for (int i = 0; i < n; i++) { float q = x + (i - (n - 1) / 2f) * w * 0.5f; b.Beam(V(q, neck + lo, -o * 1.05f), V(q, neck + hi, -o * d), w * 0.42f, 0.10f, head, w * 0.30f, 0.08f, V(0f, 0f, -1f), chamfer: 0f); }
        }

        /// <summary>Somewhere in the bands of windows (see Strips): no two next to each other are alike.</summary>
        static int Pick(int a, int b) { uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663 + 83492791); h ^= h >> 13; h *= 2654435761u; return (int)((h >> 17) % 16u); }

        /// <summary>A flat face of old metal before a wall, x to the right.</summary>
        static void Leaf(ClassicKit k, float x0, float x1, float y0, float y1, float z, Vector4 cell, float v0 = 0f, float v1 = 1f) => k.B.Quad(V(x0, y0, z), V(x1, y0, z), V(x1, y1, z), V(x0, y1, z), V(0, 0, -1), V(0, 0, -1), V(0, 0, -1), V(0, 0, -1), A.In(cell, 0f, v0), A.In(cell, 1f, v0), A.In(cell, 1f, v1), A.In(cell, 0f, v1), A.Art);

        /// <summary>A bar of it that lies across: its face, and what one sees of its upper and lower side.</summary>
        static void Rail(ClassicKit k, float x0, float x1, float y0, float y1, float z0, float z1, Vector4 cell)
        {
            Leaf(k, x0, x1, y0, y1, z0, cell); if (!k.Near) return; Vector2 t0 = A.In(cell, 0f, 0f), t1 = A.In(cell, 1f, 0f), t2 = A.In(cell, 1f, 0.3f), t3 = A.In(cell, 0f, 0.3f);
            foreach (var (y, n) in new[] { (y0, V(0, -1, 0)), (y1, V(0, 1, 0)) }) k.B.Quad(V(x0, y, z0), V(x1, y, z0), V(x1, y, z1), V(x0, y, z1), n, n, n, n, t0, t1, t2, t3, A.Art);
        }

        /// <summary>An upright rib of light bronze that runs through all storeys, twisted like a rope, with a round nose. from: how far it stands out.</summary>
        static void Rib(ClassicKit k, float x, float lo, float hi, float from, float half)
        {
            MeshBuilder b = k.B; float q = half * 0.5f, z1 = -from, z0 = -from + half * 0.9f; (float X, float Z)[] p = k.Near ? new[] { (-half, 0.1f), (-half, z0), (-q, z1), (q, z1), (half, z0), (half, 0.1f) } : new[] { (-half, 0.1f), (-half, z1), (half, z1), (half, 0.1f) };
            int parts = k.Near ? Math.Max(1, (int)MathF.Round((hi - lo) / 1.9f)) : 1, last = p.Length - 2; Vector3 N(int i) => Vector3.Normalize(V(p[i + 1].Z - p[i].Z, 0f, p[i].X - p[i + 1].X)); Vector3 Soft(int i) => i <= 0 ? N(0) : i > last ? N(last) : k.Near ? Vector3.Normalize(N(i - 1) + N(i)) : N(i);
            for (int i = 0; i <= last; i++)
            {
                bool side = i == 0 || i == last; int n = side ? 1 : parts; Vector3 na = side ? N(i) : Soft(i), nb = side ? N(i) : k.Near ? Soft(i + 1) : N(i); float u0 = side ? 0f : (p[i].X + half) / (2f * half), u1 = side ? 0.12f : (p[i + 1].X + half) / (2f * half);
                for (int j = 0; j < n; j++) { float y0 = lo + (hi - lo) * j / n, y1 = lo + (hi - lo) * (j + 1) / n; b.Quad(V(x + p[i].X, y0, p[i].Z), V(x + p[i + 1].X, y0, p[i + 1].Z), V(x + p[i + 1].X, y1, p[i + 1].Z), V(x + p[i].X, y1, p[i].Z), na, nb, nb, na, A.In(A.Rope, u0, 0f), A.In(A.Rope, u1, 0f), A.In(A.Rope, u1, 1f), A.In(A.Rope, u0, 1f), A.Art); }
            }
        }

        /// <summary>A panel of green metal: a flat border, then a hollow, and in it a raised field with an edge.</summary>
        static void Field(ClassicKit k, float x0, float x1, float y0, float y1, float z, int no)
        {
            float v0 = 0.07f * (no % 5), v1 = v0 + 0.72f; if (!k.Near) { Leaf(k, x0, x1, y0, y1, z, A.Patina, v0, v1); return; }
            MeshBuilder b = k.B; float s = MathF.Min(1f, MathF.Min(x1 - x0, y1 - y0) / 0.7f); (float In, float Z)[] p = { (0f, 0f), (0.055f * s, 0f), (0.085f * s, 0.055f), (0.125f * s, 0.055f), (0.17f * s, 0.012f) }; bool turned = no % 2 > 0;
            Vector2 T(Vector3 q) { float u = (q.X - x0) / (x1 - x0); return A.In(A.Patina, turned ? 1f - u : u, v0 + (v1 - v0) * (q.Y - y0) / (y1 - y0)); }
            void Face(Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 n) => b.Quad(a, c, d, e, n, n, n, n, T(a), T(c), T(d), T(e), A.Art);
            for (int i = 0; i + 1 < p.Length; i++)
            {
                float a = p[i].In, c = p[i + 1].In, za = z + p[i].Z, zc = z + p[i + 1].Z, d = MathF.Sqrt((c - a) * (c - a) + (zc - za) * (zc - za)), o = (c - a) / d, t = (zc - za) / d;
                Face(V(x0 + a, y0 + a, za), V(x1 - a, y0 + a, za), V(x1 - c, y0 + c, zc), V(x0 + c, y0 + c, zc), V(0f, t, -o)); Face(V(x0 + a, y1 - a, za), V(x1 - a, y1 - a, za), V(x1 - c, y1 - c, zc), V(x0 + c, y1 - c, zc), V(0f, -t, -o));
                Face(V(x0 + a, y0 + a, za), V(x0 + a, y1 - a, za), V(x0 + c, y1 - c, zc), V(x0 + c, y0 + c, zc), V(t, 0f, -o)); Face(V(x1 - a, y0 + a, za), V(x1 - a, y1 - a, za), V(x1 - c, y1 - c, zc), V(x1 - c, y0 + c, zc), V(-t, 0f, -o));
            }
            var (e0, ez) = p[p.Length - 1]; Face(V(x0 + e0, y0 + e0, z + ez), V(x1 - e0, y0 + e0, z + ez), V(x1 - e0, y1 - e0, z + ez), V(x0 + e0, y1 - e0, z + ez), V(0, 0, -1));
        }

        /// <summary>A window with two sashes, the upper one before the lower. What one sees in it, a blind half down, a lamp, a dark room, is that of window no "bay" of the picture (see Strips), without its frame.</summary>
        static void Sash(ClassicKit k, float x0, float x1, float y0, float y1, float z, int bay)
        {
            MeshBuilder b = k.B; float u0 = (bay % 16 + 0.06f) / 16f, u1 = (bay % 16 + 0.94f) / 16f, ym = (y0 + y1) / 2f; void Pane(float lo, float hi, float at, float v0, float v1) => b.Quad(V(x0, lo, at), V(x1, lo, at), V(x1, hi, at), V(x0, hi, at), V(0, 0, -1), V(0, 0, -1), V(0, 0, -1), V(0, 0, -1), new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), Mat.WindowC);
            if (!k.Near) { Pane(y0, y1, z + 0.08f, 0.05f, 0.95f); if (!k.Far) Leaf(k, x0, x1, ym - 0.04f, ym + 0.04f, z + 0.05f, A.Dark); return; }
            Pane(ym, y1, z + 0.06f, 0.5f, 0.95f); Pane(y0, ym, z + 0.115f, 0.05f, 0.5f); const float w = 0.045f;
            Rail(k, x0, x1, y1 - 0.055f, y1, z + 0.02f, z + 0.06f, A.Dark); Rail(k, x0, x1, ym - 0.03f, ym + 0.035f, z + 0.02f, z + 0.115f, A.Dark); Rail(k, x0, x1, y0, y0 + 0.085f, z + 0.07f, z + 0.115f, A.Dark);
            foreach (var (lo, hi, at) in new[] { (ym + 0.035f, y1 - 0.055f, z + 0.02f), (y0 + 0.085f, ym - 0.03f, z + 0.07f) }) { Leaf(k, x0, x0 + w, lo, hi, at, A.Dark); Leaf(k, x1 - w, x1, lo, hi, at, A.Dark); foreach (int g in new[] { -1, 1 }) { float x = g < 0 ? x0 + w : x1 - w; Vector3 n = V(-g, 0, 0); b.Quad(V(x, lo, at), V(x, hi, at), V(x, hi, at + 0.045f), V(x, lo, at + 0.045f), n, n, n, n, A.In(A.Dark, 0f, 0f), A.In(A.Dark, 0f, 1f), A.In(A.Dark, 0.5f, 1f), A.In(A.Dark, 0.5f, 0f), A.Art); } }
        }

        /// <summary>
        /// The windows of the storeys over each other in one tall opening: ribs from top to bottom, between them pairs of sashes and panels of green metal. Counted from the top, so
        /// that the storeys lie at one height all round; what is left over at the foot is a panel, over a door a tall one and a row of low panes.
        /// </summary>
        static void Storeyed(ClassicKit k, float a, float c, float lo, float hi, int seed)
        {
            const float window = 2.55f, panel = 1.25f, low = 0.55f; int n = Math.Max(2, (int)MathF.Round((c - a) / 0.8f)); float each = (c - a) / n; var parts = new List<(float Y0, float Y1, bool Glass)>(); float y = hi;
            while (true) { parts.Add((y - window, y, true)); y -= window; if (y - lo < window + panel + 0.4f) break; parts.Add((y - panel, y, false)); y -= panel; }
            if (y - lo > 1.9f) { parts.Add((lo + low, y, false)); parts.Add((lo, lo + low, true)); } else if (y - lo > 0.05f) parts.Add((lo, y, false));
            if (k.Far)
            {
                int no = -1; foreach (var (y0, y1, glass) in parts) { no++; if (!glass) { Leaf(k, a, c, y0, y1, 0f, A.Patina, 0.2f, 0.6f); continue; } float u = Pick(seed, no) / 16f; b_Quad(V(a, y0, 0f), V(c, y0, 0f), V(c, y1, 0f), V(a, y1, 0f), new Vector2(u, 0.05f), new Vector2(u + n / 16f, 0.95f)); } return;
            }
            void b_Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector2 t, Vector2 e) { Vector3 f = V(0, 0, -1); k.B.Quad(p, q, r, s, f, f, f, f, t, new Vector2(e.X, t.Y), e, new Vector2(t.X, e.Y), Mat.WindowC); }
            const float rib = 0.052f; for (int j = 0; j < parts.Count; j++) for (int i = 0; i < n; i++)
            {
                var (y0, y1, glass) = parts[j]; float x0 = a + i * each + (i == 0 ? rib * 1.6f : rib), x1 = a + (i + 1) * each - (i == n - 1 ? rib * 1.6f : rib); if (!glass) { Field(k, x0, x1, y0, y1, 0.015f, seed + i * 3 + j * 7); continue; }
                if (y1 - y0 < 1f) { int bay = Pick(seed, j) + i; float u0 = (bay % 16 + 0.06f) / 16f; b_Quad(V(x0, y0, 0.09f), V(x1, y0, 0.09f), V(x1, y1, 0.09f), V(x0, y1, 0.09f), new Vector2(u0, 0.45f), new Vector2(u0 + 0.88f / 16f, 0.65f)); Rail(k, x0, x1, y0, y0 + 0.06f, 0.02f, 0.09f, A.Dark); } else Sash(k, x0, x1, y0, y1, 0.01f, Pick(seed, j) + i);
            }
            // a ledge over every panel, under the sashes, and the ribs before all of it
            foreach (var (y0, y1, glass) in parts) if (!glass) { Rail(k, a, c, y1 - 0.035f, y1 + 0.03f, -0.05f, 0.13f, A.Patina); if (!k.Near) k.B.Quad(V(a, y1 + 0.03f, -0.05f), V(c, y1 + 0.03f, -0.05f), V(c, y1 + 0.03f, 0.1f), V(a, y1 + 0.03f, 0.1f), V(0, 1, 0), A.Teal); }
            for (int i = 0; i <= n; i++) { bool edge = i == 0 || i == n; Rib(k, edge ? i == 0 ? a + rib * 0.8f : c - rib * 0.8f : a + i * each, lo, hi, edge ? 0.12f : 0.19f, edge ? rib * 0.8f : rib); }
        }

        /// <summary>
        /// A window as high as the hall: ribs with a frame of green metal beside each, tall panes between them, a cross-bar at every "rows"th of its height. One can look through it if it is "seen"; else there is light behind it.
        /// </summary>
        static void Tall(ClassicKit k, float a, float c, float lo, float hi, int lights, int rows, bool seen)
        {
            MeshBuilder b = k.B; float back = seen ? 0f : 0.09f, each = (c - a) / lights; const float rib = 0.058f, frame = 0.05f; Skip s = seen ? Skip.None : Skip.PosZ; if (k.Far) { b.Quad(V(a, lo, back), V(c, lo, back), V(c, hi, back), V(a, hi, back), V(0, 0, -1), Mat.PaneLit); for (int i = 1; i < lights; i += 2) { float x = a + (i + 0.5f) * each; Leaf(k, x - 0.1f, x + 0.1f, lo, hi, -0.05f, A.Rope); } return; }
            b.Quad(V(a, lo, back), V(c, lo, back), V(c, hi, back), V(a, hi, back), V(0, 0, -1), seen ? Mat.Glass : Mat.PaneLit); const float deep = 0.09f;
            for (int j = 0; j <= rows; j++) { float y = lo + (hi - lo) * j / rows, q = j == 0 || j == rows ? 0.09f : 0.055f, y0 = MathF.Max(lo, y - q), y1 = MathF.Min(hi, y + q); b.Box(a, c, y0, y1, -deep, deep, A.Teal, 0f, s | Skip.NegX | Skip.PosX); if (k.Near && j > 0 && j < rows) b.Box(a, c, y - 0.02f, y + 0.02f, -deep - 0.03f, -deep, A.Teal, 0f, Skip.PosZ | Skip.NegX | Skip.PosX); }
            for (int i = 0; i <= lights; i++)
            {
                bool edge = i == 0 || i == lights; float x = i == 0 ? a + rib * 0.8f : i == lights ? c - rib * 0.8f : a + i * each, half = edge ? rib * 0.8f : rib; Rib(k, x, lo, hi, edge ? 0.14f : 0.21f, half); if (seen) b.Box(x - half, x + half, lo, hi, 0.1f, 0.17f, A.Bronze, 0f, Skip.NegZ | Skip.PosY | Skip.NegY);
                if (k.Near) foreach (int g in new[] { -1, 1 }) { float p = x + g * half, q = p + g * frame; if (g < 0 ? i == 0 : i == lights) continue; b.Box(MathF.Min(p, q), MathF.Max(p, q), lo, hi, -0.05f, 0.05f, A.Teal, 0f, s | Skip.PosY | Skip.NegY | (g < 0 ? Skip.PosX : Skip.NegX)); }
            }
        }

        /// <summary>What closes an opening in a high wall that lets out warm air: bars of stone that cross.</summary>
        static void Lattice(ClassicKit k, float x, float y, float w, float h)
        {
            MeshBuilder b = k.B; const float t = 0.035f; void Bar(float x0, float y0, float x1, float y1) => b.Beam(V(x0, y0, -0.045f), V(x1, y1, -0.045f), 2f * t, 0.06f, A.Stone, up: V(0, 0, -1), caps: false, chamfer: 0f);
            for (int g = -1; g <= 1; g += 2) for (int i = -3; i <= 3; i++) { float o = i * 0.6f; /* the line y = g * x + o inside the frame */ float p = MathF.Max(-w, g > 0 ? -h - o : o - h), q = MathF.Min(w, g > 0 ? h - o : o + h); if (q - p < 0.1f) continue; Bar(x + p, y + g * p + o, x + q, y + g * q + o); }
        }

        /// <summary>A pier of a wall between two tall openings: its face stands out a little between narrow edges, under a small head.</summary>
        static void Pier(ClassicKit k, float a, float d)
        {
            if (d - a < 1.1f || k.Far) return; MeshBuilder b = k.B; const float o = 0.07f, edge = 0.2f, top = WingWindow - 0.52f, foot = F + 1.35f; Matrix4x4 was = b.X; float p = a + edge, q = d - edge;
            if (k.Near) { b.X = Matrix4x4.CreateTranslation(0f, 0f, -o) * was; k.Wall(p, q, foot, top, null, 0f, A.Block, A.Block, WingCornice + 0.05f); b.X = was; b.Quad(V(p, foot, -o), V(p, foot, 0f), V(p, top, 0f), V(p, top, -o), V(-1, 0, 0), A.Stone); b.Quad(V(q, foot, -o), V(q, foot, 0f), V(q, top, 0f), V(q, top, -o), V(1, 0, 0), A.Stone); }
            b.Box(a, d, top, top + 0.08f, -o - 0.05f, 0f, A.Stone, 0f, Skip.PosZ); b.Box(a, d, top + 0.08f, WingWindow - 0.12f, -o, 0f, A.Stone, 0f, Skip.PosZ); b.Box(a, d, WingWindow - 0.12f, WingWindow, -o - 0.07f, 0f, A.Stone, 0f, Skip.PosZ);
        }

        /// <summary>A large lantern of green bronze on a wall: a cage with eight sides round milky glass, a cap like a small dome.</summary>
        static void WallLantern(ClassicKit k, float x, float y)
        {
            MeshBuilder b = k.B; const float z = -0.46f, r = 0.31f; Vector3 c = V(x, 0f, z); if (k.Far) return; b.Cylinder(V(x, y + 0.3f, z), V(x, y + 1.62f, z), r * 0.84f, Mat.LedSoft, -1, 8, false);
            k.Lathe(c, new[] { (0.02f, y - 0.16f), (0.06f, y - 0.12f), (0.05f, y - 0.04f), (r * 0.6f, y + 0.06f), (r * 0.95f, y + 0.18f), (r * 1.12f, y + 0.2f), (r * 1.12f, y + 0.27f), (r * 0.98f, y + 0.31f), (r * 0.8f, y + 0.31f) }, A.Teal, 24);
            k.Lathe(c, new[] { (r * 0.8f, y + 1.6f), (r * 1.0f, y + 1.6f), (r * 1.2f, y + 1.68f), (r * 1.2f, y + 1.76f), (r * 1.02f, y + 1.79f), (r * 0.9f, y + 1.94f), (r * 0.62f, y + 2.07f), (r * 0.3f, y + 2.13f), (r * 0.22f, y + 2.2f), (r * 0.3f, y + 2.27f), (r * 0.12f, y + 2.33f), (0.004f, y + 2.42f) }, A.Teal, 24);
            foreach (float h in new[] { y + 0.23f, y + 1.72f }) b.Box(x - 0.05f, x + 0.05f, h - 0.05f, h + 0.05f, z + 0.1f, 0f, A.Teal, 0f, Skip.PosZ | Skip.NegZ); b.Box(x - 0.13f, x + 0.13f, y + 0.05f, y + 1.9f, -0.08f, 0f, A.Teal, 0f, Skip.PosZ); if (!k.Near) return;
            for (int i = 0; i < 8; i++) { float t = (i + 0.5f) * MathF.PI / 4f; Vector3 o = V(MathF.Cos(t) * r * 0.95f, 0f, MathF.Sin(t) * r * 0.95f); b.Beam(c + o + V(0, y + 0.29f, 0), c + o + V(0, y + 1.62f, 0), 0.05f, 0.05f, A.Teal, up: Vector3.Normalize(o), caps: false, chamfer: 0f); }
            foreach (float h in new[] { 0.62f, 1.3f }) for (int i = 0; i < 8; i++) { Vector3 P(int j) { float t = (j + 0.5f) * MathF.PI / 4f; return c + V(MathF.Cos(t) * r * 0.9f, y + h, MathF.Sin(t) * r * 0.9f); } b.Beam(P(i), P(i + 1), 0.03f, 0.03f, A.Teal, up: V(0, 1, 0), caps: false, chamfer: 0f); }
        }

        /// <summary>
        /// A door of an old street front: posts and a beam of ribbed stone with a crest, and two leaves of bronze and glass under a pane. In the frame of a face; z: how deep its posts stand;
        /// upTo: how high the opening is that it stands in.
        /// </summary>
        static void Portal(ClassicKit k, float x, float half, float z, bool open, float upTo)
        {
            MeshBuilder b = k.B; bool near = k.Near; const float door = 0.95f; Skip s = open && !k.Far ? Skip.None : Skip.PosZ; const Skip flat = Skip.PosZ; float top = F + 3.55f, high = F + 2.85f, back = z + 0.42f, w = half - door;
            void Panes(float l, float r, float lo, float hi, float d) { int bay = Pick((int)(x * 3f), (int)(z * 50f)) % 8; float u0 = (bay + 0.03f) / 8f, u1 = u0 + 0.6f / 8f, v0 = MathF.Max(0.03f, (lo - F) / 3f), v1 = (hi - F) / 3f; Vector3 n = V(0, 0, -1); b.Quad(V(l, lo, d), V(r, lo, d), V(r, hi, d), V(l, hi, d), n, n, n, n, new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1), Mat.Display); }
            if (k.Far) { Panes(x - door, x + door, F, high, z + 0.1f); foreach (int g in new[] { -1, 1 }) b.Box(g > 0 ? x + door : x - half, g > 0 ? x + half : x - door, F, high, z, back, A.Stone, 0f, flat); b.Box(x - half, x + half, high, upTo, z, back, A.Stone, 0f, flat); return; }
            foreach (int g in new[] { -1, 1 }) { float l = g > 0 ? x + door : x - half; b.Box(l, l + w, F, high, z, back, A.Stone, 0f, s); if (near) for (int i = 0; i < 5; i++) { float q = l + (i + 0.5f) * w / 5f; b.Box(q - w * 0.075f, q + w * 0.075f, F, high + (g > 0 ? i + 0.5f : 4.5f - i) * (top - high) / 5f, z - 0.05f, z, A.Stone, 0.015f, flat); } }
            b.Box(x - half, x + half, high, top, z, back, A.Stone, 0f, s); if (near) for (int i = 0; i < 5; i++) { float y = high + (i + 0.5f) * (top - high) / 5f, h = door + (i + 0.5f) * w / 5f; b.Box(x - h, x + h, y - 0.05f, y + 0.05f, z - 0.05f, z, A.Stone, 0.015f, flat); }
            b.Box(x - half + 0.12f, x + half - 0.12f, top, top + 0.36f, z - 0.02f, back, A.Stone, 0f, s); foreach (int g in new[] { -1, 1 }) b.Box(x + g * (half - 0.10f) - 0.13f, x + g * (half - 0.10f) + 0.13f, top - 0.02f, top + 0.44f, z - 0.09f, back, A.Stone, near ? 0.02f : 0f, s); if (near) for (float q = x - half + 0.34f; q < x + half - 0.3f; q += 0.12f) b.Box(q, q + 0.07f, top + 0.04f, top + 0.32f, z - 0.08f, z - 0.02f, A.Stone, 0f, flat);
            // a pane over the leaves; an open one shows the room behind it
            float leaf = F + 2.3f, d = z + 0.30f; b.Box(x - door, x + door, leaf, leaf + 0.1f, d - 0.07f, d + 0.05f, A.Bronze); if (open) b.Quad(V(x - door, leaf + 0.1f, d), V(x + door, leaf + 0.1f, d), V(x + door, high, d), V(x - door, high, d), V(0, 0, -1), Mat.Glass); else Panes(x - door, x + door, leaf + 0.1f, high, d);
            if (near) for (int i = 1; i < 6; i++) { float q = x - door + i * door / 3f; b.Box(q - 0.018f, q + 0.018f, leaf + 0.1f, high, d - 0.03f, open ? d + 0.012f : d, A.Bronze, 0f, s); }
            if (open) { foreach (int g in new[] { -1, 1 }) b.Box(x + g * (door - 0.03f) - 0.025f, x + g * (door - 0.03f) + 0.025f, F + 0.02f, leaf - 0.02f, d, d + 0.88f, A.Bronze); return; }
            Panes(x - door, x + door, F, leaf, d); foreach (int g in new[] { -1, 1 })
            {
                float l = x + g * door / 2f, h = door / 2f; foreach (float q in new[] { l - h + 0.055f, l + h - 0.055f }) b.Box(q - 0.055f, q + 0.055f, F, leaf, d - 0.06f, d, A.Bronze, near ? 0.01f : 0f, flat); b.Box(l - h, l + h, F, F + 0.36f, d - 0.055f, d, A.Bronze, 0f, flat); b.Box(l - h, l + h, leaf - 0.1f, leaf, d - 0.055f, d, A.Bronze, 0f, flat); if (!near) continue;
                b.Box(l - h + 0.09f, l + h - 0.09f, F + 0.06f, F + 0.3f, d - 0.075f, d - 0.055f, A.Gold, 0.008f, flat); b.Box(l - h, l + h, F + 0.98f, F + 1.04f, d - 0.055f, d, A.Bronze, 0f, flat); b.Cylinder(V(l - g * 0.29f, F + 0.85f, d - 0.12f), V(l - g * 0.29f, F + 1.35f, d - 0.12f), 0.018f, A.Gold, -1, 6); foreach (float q in new[] { 0.88f, 1.32f }) b.Box(l - g * 0.29f - 0.012f, l - g * 0.29f + 0.012f, F + q - 0.012f, F + q + 0.012f, d - 0.12f, d - 0.05f, A.Gold, 0f, flat);
            }
        }

        static void Reveal(ClassicKit k, float a, float c, float lo, float hi, float deep, Mat m)
        {
            MeshBuilder b = k.B; b.Quad(V(a, lo, 0), V(a, lo, deep), V(a, hi, deep), V(a, hi, 0), V(1, 0, 0), m); b.Quad(V(c, lo, 0), V(c, lo, deep), V(c, hi, deep), V(c, hi, 0), V(-1, 0, 0), m); b.Quad(V(a, hi, 0), V(c, hi, 0), V(c, hi, deep), V(a, hi, deep), V(0, -1, 0), m); b.Quad(V(a, lo, 0), V(c, lo, 0), V(c, lo, deep), V(a, lo, deep), V(0, 1, 0), m);
        }

        /// <summary>The foot of a wall between two of its openings: a plain course below, and over it bands under a small round.</summary>
        static void WallFoot(ClassicKit k, float a, float d, float down, float o = 0.16f)
        {
            if (d - a < 0.05f) return; MeshBuilder b = k.B; const Skip s = Skip.PosZ; b.Box(a, d, down, F + 0.55f, -o - 0.06f, 0f, A.Stone, k.Near ? 0.02f : 0f, s | Skip.NegY); if (k.Far) return; b.Box(a, d, F + 0.55f, F + 1.35f, -o, 0f, A.Stone, 0f, s); if (k.Near) foreach (float y in new[] { 0.75f, 0.95f, 1.15f, 1.33f }) b.Box(a, d, F + y - 0.035f, F + y + 0.035f, -o - 0.05f, -o, A.Stone, 0f, s);
        }

        enum Below { Window, Door, Steps }

        /// <summary>
        /// A wall of a wing from p to q, as high as its cornice, with one tall opening for all storeys at every place in "at", 2w wide. below: what is at the foot of them.
        /// </summary>
        static void WingWall(ClassicKit k, int to, float off, float p, float q, float[] at, float w, float down, float ground, Func<int, Below> below, ref int no, Func<float, float> lift = null, float foot = 0f)
        {
            // lift: a door to a platform behind the wall, so much higher than the floor; foot: the platform there
            float Up(float u) => lift == null ? float.NaN : lift(Along(to, u)); MeshBuilder b = k.B; const float deep = 0.72f; float a = MathF.Min(Along(to, p), Along(to, q)), d = MathF.Max(Along(to, p), Along(to, q)); var us = at.Select(x => Along(to, x)).OrderBy(x => x).ToArray(); k.On(to, off); k.Wall(a, d, down, WingCornice + 0.05f, us.Select(u => new Hole(u - w, u + w, float.IsNaN(Up(u)) ? F : F + Up(u), WingWindow)), deep, A.Block, A.Stone);
            float from = a; void Foot(float p1, float q1) { WallFoot(k, p1, q1, down); Pier(k, p1, q1); if (lift != null) RearFoot(k, p1, q1, F + foot); } foreach (float u in us) { Foot(from, u - w); from = u + w; } Foot(from, d);
            for (int i = 0; i < us.Length; i++)
            {
                float u = us[i], up = Up(u); bool back = !float.IsNaN(up); Below what = back ? Below.Door : below(i); float y = back ? F + up : F, lo = what == Below.Window ? F + 1.6f : y + 3.9f; no++; k.On(to, Into(to, off, 0.62f)); Storeyed(k, u - w, u + w, lo, WingWindow, no * 5 + to); k.On(to, off);
                if (what == Below.Window) { b.Box(u - w, u + w, F, lo, 0.12f, deep, A.Stone, 0f, Skip.PosZ); if (k.Near) Panel(b, u, (F + lo) / 2f, w - 0.3f, 0.5f, 0.12f, A.Stone); continue; }
                foreach (int g in new[] { -1, 1 }) { float half = MathF.Min(w - 0.22f, 1.75f), l = g > 0 ? u + half : u - w, r = g > 0 ? u + w : u - half; if (r - l > 0.02f) b.Quad(V(l, y, 0.57f), V(r, y, 0.57f), V(r, lo, 0.57f), V(l, lo, 0.57f), V(0, 0, -1), A.Stone); }
                b.Quad(V(u - w, lo, 0.05f), V(u + w, lo, 0.05f), V(u + w, lo, deep), V(u - w, lo, deep), V(0, 1, 0), A.Stone); if (back) { ClassicKit high = k.Lifted(up); high.On(to, off); Portal(high, u, MathF.Min(w - 0.22f, 1.75f), 0.16f, true, F + 3.9f); k.On(to, off); } else Portal(k, u, MathF.Min(w - 0.22f, 1.75f), 0.16f, false, F + 3.9f); if (what == Below.Steps) Stoop(k, u, 1.6f, ground, down);
            }
        }

        /// <summary>From a door in a wing down to the street: the landing, and every step.</summary>
        internal const float TerraceDeep = 1.3f, TerraceStep = 0.32f;

        /// <summary>Steps down from the wall of the frame at hand, from x0 to x1 and as far out as "land" before the first of them.</summary>
        static void Flight(ClassicKit k, float x0, float x1, float land, float ground, float down)
        {
            int n = (int)MathF.Ceiling((F - ground) / 0.17f - 0.05f); if (n < 1) return; float r = (F - ground) / n; const Skip s = Skip.NegY | Skip.PosZ; k.B.Box(x0, x1, down, F - 0.004f, -land, 0f, Mat.StairTread, 0f, s); if (k.Far) { if (n > 1) k.B.Box(x0, x1, down, (F + ground) / 2f, -land - (n - 1) * TerraceStep, -land, Mat.StairTread, 0f, s); return; }
            for (int i = 1; i < n; i++) k.B.Box(x0, x1, down, F - i * r, -land - i * TerraceStep, -land - (i - 1) * TerraceStep, Mat.StairTread, 0f, s);
        }

        /// <summary>The same for a single door, between two low blocks of stone.</summary>
        static void Stoop(ClassicKit k, float x, float half, float ground, float down)
        {
            if (F - ground < 0.05f) return; Flight(k, x - half, x + half, TerraceDeep, ground, down); if (!k.Far) foreach (int g in new[] { -1, 1 }) Block1(k, x + g * (half + 0.17f), 0.17f, -TerraceDeep, down);
        }
        static void Block1(ClassicKit k, float x, float half, float z, float down) { MeshBuilder b = k.B; b.Box(x - half, x + half, down, F + 0.42f, z, 0f, A.Stone, 0f, Skip.NegY | Skip.PosZ); b.Box(x - half - 0.05f, x + half + 0.05f, F + 0.42f, F + 0.54f, z - 0.05f, 0f, A.Stone, k.Near ? 0.02f : 0f, Skip.PosZ); }

        /// <summary>One flight before all the doors in the front of a wing, from the steps of the porch to a block of stone at the corner.</summary>
        static void Terrace(ClassicKit k, int g, float from, float to, float z, float ground, float down)
        {
            if (F - ground < 0.05f) return; k.On(0, z); const float end = 0.8f; Flight(k, MathF.Min(g * from, g * (to - end)), MathF.Max(g * from, g * (to - end)), TerraceDeep, ground, down); int n = (int)MathF.Ceiling((F - ground) / 0.17f - 0.05f); Block1(k, g * (to - end / 2f), end / 2f, -TerraceDeep - (n - 1) * TerraceStep - 0.1f, down);
            // the wall between the corner and the porch stands back a little; the landing goes on to it
            k.Plan(); float a = MathF.Min(g * BlockHalf, g * (to - Corner)), d = MathF.Max(g * BlockHalf, g * (to - Corner)); k.B.Quad(V(a, F - 0.004f, z), V(d, F - 0.004f, z), V(d, F - 0.004f, z + Forward + 0.05f), V(a, F - 0.004f, z + Forward + 0.05f), V(0, 1, 0), Mat.StairTread);
        }

        /// <summary>The wall over a cornice, set back a little: outside as old as the rest, inside up from the roof. l, r: it has an end there one can see.</summary>
        static void Attic(ClassicKit k, int to, float off, float p, float q, float back, float y0, float y1, float roof, float thick, float cope, bool l, bool r)
        {
            MeshBuilder b = k.B; float a = MathF.Min(Along(to, p), Along(to, q)), d = MathF.Max(Along(to, p), Along(to, q)); k.On(to, Into(to, off, back)); float e = l ? back + 0.05f : 0f, f = r ? back + 0.05f : 0f; b.Quad(V(a - e, y0 + 0.02f, -back), V(d + f, y0 + 0.02f, -back), V(d + f, y0 + 0.02f, 0.05f), V(a - e, y0 + 0.02f, 0.05f), V(0, 1, 0), A.Stone); k.Wall(a, d, y0, y1, null, 0f, A.Block, A.Block); if (l) b.Quad(V(a, y0, 0), V(a, y0, thick), V(a, y1, thick), V(a, y1, 0), V(-1, 0, 0), A.Block); if (r) b.Quad(V(d, y0, 0), V(d, y0, thick), V(d, y1, thick), V(d, y1, 0), V(1, 0, 0), A.Block);
            b.Quad(V(a, roof, thick), V(d, roof, thick), V(d, y1, thick), V(a, y1, thick), V(0, 0, 1), A.Stone); k.Sweep(a, d, 0f, thick, A.Stone, Sides.Front | Sides.Back | (l ? Sides.Left : 0) | (r ? Sides.Right : 0), ClassicKit.Coping.At(y1, cope)); float up = y1 + 0.26f * cope, n = 0.1f * cope; b.Quad(V(l ? a + n : a, up, n), V(r ? d - n : d, up, n), V(r ? d - n : d, up, thick - n), V(l ? a + n : a, up, thick - n), V(0, 1, 0), A.Stone);
        }

        /// <summary>Between the end of such a wall along a side (at "end") and the one round the corner, before which it stops for its coping: outside, inside, and on the cornice. corner: the face of that other side. In metres.</summary>
        static void AtticCorner(ClassicKit k, int g, float X, float corner, float end, float back, float thick, float y0, float y1, float roof)
        {
            MeshBuilder b = k.B; float s = MathF.Sign(end - corner), outer = g * (X - back), inner = g * (X - back - thick), a = corner + s * (back + thick), e = corner + s * (back + 0.05f);
            b.Quad(V(outer, y0, a - s * 0.03f), V(outer, y0, end), V(outer, y1, end), V(outer, y1, a - s * 0.03f), V(g, 0, 0), A.Block); b.Quad(V(inner, roof, a), V(inner, roof, end), V(inner, y1, end), V(inner, y1, a), V(-g, 0, 0), A.Stone);
            b.Quad(V(g * (X - back - 0.05f), y0 + 0.02f, e), V(g * X, y0 + 0.02f, e), V(g * X, y0 + 0.02f, end), V(g * (X - back - 0.05f), y0 + 0.02f, end), V(0, 1, 0), A.Stone);
        }

        /// <summary>A cornice that throws a deep shadow: a row of teeth has its place under it (see Teeth).</summary>
        static Moulding GrandCornice(float y, float s) => new Moulding(0f, y).Out(0.03f * s).Up(y + 0.04f * s).Out(0.05f * s).Up(y + 0.22f * s).Out(0.20f * s).Ovolo(0.28f * s, y + 0.30f * s).Out(0.52f * s).Up(y + 0.47f * s).Out(0.55f * s).Cyma(0.70f * s, y + 0.68f * s).Up(y + 0.73f * s).To(-0.05f, y + 0.82f * s);

        /// <summary>What goes with that cornice from p to q: the teeth, and along its upper edge a crest of small upright leaves.</summary>
        static void Teeth(ClassicKit k, int to, float off, float p, float q, float y, float s)
        {
            if (k.Far) return; k.On(to, off); float a = MathF.Min(Along(to, p), Along(to, q)), d = MathF.Max(Along(to, p), Along(to, q)), each = 0.32f * s; int n = (int)((d - a) / each); if (n < 1) return; MeshBuilder b = k.B; if (!k.Near) n /= 2; float w = (d - a) / n;
            for (int i = 0; i < n; i++) { float x = a + (i + 0.5f) * w; b.Box(x - w * 0.3f, x + w * 0.3f, y + 0.045f * s, y + 0.22f * s, -0.185f * s, -0.05f * s, A.Stone, 0f, Skip.PosZ | Skip.PosY); }
            if (!k.Near) return; int m = Math.Max(1, (int)((d - a) / (0.27f * s))); w = (d - a) / m; float z = -0.64f * s, lo = y + 0.70f * s, h = 0.20f * s, r = 0.105f * s; Vector3 front = V(0, 0, -1);
            for (int i = 0; i < m; i++)
            {
                float x = a + (i + 0.5f) * w; Vector3 l0 = V(x - r, lo, z), r0 = V(x + r, lo, z), r1 = V(x + r * 0.8f, lo + h * 0.74f, z - 0.02f), l1 = V(x - r * 0.8f, lo + h * 0.74f, z - 0.02f), top = V(x, lo + h, z - 0.03f), rear = V(x, lo + 0.02f, z + 0.12f * s);
                b.Quad(l0, r0, r1, l1, front, A.Stone); b.Tri(l1, r1, top, front, A.Stone); Vector3 L = Vector3.Normalize(V(-0.7f, 0.5f, 0.5f)), R = Vector3.Normalize(V(0.7f, 0.5f, 0.5f)); b.Quad(l0, l1, top, rear, L, A.Stone); b.Quad(r0, r1, top, rear, R, A.Stone);
            }
        }

        static readonly float s_BlockC = 1.8f, s_WingC = 1.35f;
        static Moulding WingBand(float s = 1f) => new Moulding(0.02f, 17.75f).Out(0.12f * s).Up(18.0f).Ovolo(0.22f * s, 18.12f).Out(0.05f).Up(18.3f);

        // ---------------------------------------------------------------- the outside

        static void GrandShell(ClassicKit k, ClassicForm c, float ground)
        {
            k.Stones = 1.5f; float below = MathF.Min(ground, 0f) - 0.6f; Block(k, c, below); GrandPorch(k, below); if (c.Wings) foreach (int g in new[] { -1, 1 }) GrandWing(k, c, g, below, ground);
        }

        /// <summary>The tall block without its porch.</summary>
        static void Block(ClassicKit k, ClassicForm c, float down)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float X = BlockHalf, z1 = c.Back; k.Plan(); b.Box(-X + 0.05f, X - 0.05f, down, F - 0.004f, WingZ, z1 - 0.05f, Mat.StairTread, 0f, Skip.NegY | Skip.NegZ);
            // its sides: the tall windows of the hall, over the court where there are wings; without them lower ones too, or in the middle the gates
            foreach (int g in new[] { -1, 1 })
            {
                int to = g > 0 ? 2 : 3; float off = g * X; bool gates = !c.Wings && c.Turn != 0 && g == c.GateEnd; float from = c.Wings ? CourtZ0 - 0.1f : WingZ, end = c.Wings ? CourtZ1 + 0.1f : z1, lo = c.Wings ? OverCourt : SideLow, U0 = MathF.Min(Along(to, from), Along(to, end)), U1 = MathF.Max(Along(to, from), Along(to, end));
                var tall = Enumerable.Range(0, SideBays).Where(i => !c.Wings || i > 0 && i < SideBays - 1).Select(i => Along(to, SideAt(i))).Select(u => new Hole(u - SideHalf, u + SideHalf, lo, SideHigh)).ToArray(); k.On(to, off); k.Wall(U0, U1, c.Wings ? CourtRoof - 0.1f : 5.7f, ColumnTop + 0.6f, tall, 1.5f, A.Block, A.Stone); foreach (Hole h in tall) { k.On(to, Into(to, off, 1.5f)); Tall(k, h.A, h.C, h.Low, h.High, 7, c.Wings ? 4 : 7, true); k.On(to, off); k.Surround(h.A, h.C, h.Low, h.High, true, 0.3f); }
                if (c.Wings) foreach (var (p, q) in new[] { (WingZ, WingZ + Forward), (z1 - Forward, z1) }) k.Wall(MathF.Min(Along(to, p), Along(to, q)), MathF.Max(Along(to, p), Along(to, q)), down, WingRoof, null, 0f, A.Block, A.Block);      // beside the fronts of the wings, which stand back a little
                if (c.Wings) { foreach (var (p, q) in new[] { (WingZ, CourtZ0), (CourtZ1, z1) }) k.Wall(MathF.Min(Along(to, p), Along(to, q)), MathF.Max(Along(to, p), Along(to, q)), WingRoof - 1.5f, WingRoof + 0.02f, null, 0f, A.Block, A.Block); continue; }
                float mid = Along(to, RoomMid); var low = Enumerable.Range(0, SideBays).Where(i => !gates || Math.Abs(i - SideBays / 2) > 1).Select(i => Along(to, SideAt(i))).Select(u => new Hole(u - SideHalf, u + SideHalf, F + 1.5f, 5.2f)).ToArray(); k.On(to, off); k.Wall(U0, U1, down, 5.7f, gates ? low.Concat(s_ThreeGates.Select(o => new Hole(mid + o - GateWide, mid + o + GateWide, F, 4.7f))) : low, gates ? X - RoomHalf : 1.5f, A.Block, A.Stone, ColumnTop + 0.6f); foreach (Hole h in low) { k.On(to, Into(to, off, 1.5f)); Tall(k, h.A, h.C, h.Low, h.High, 7, 2, true); k.On(to, off); k.Surround(h.A, h.C, h.Low, h.High, true, 0.2f); }
                k.On(to, off); if (!gates) { WallFoot(k, U0, U1, down); continue; } float beside = k.Open ? EndHalf : 6.95f; WallFoot(k, U0, mid - beside, down); WallFoot(k, mid + beside, U1, down); if (far) FarGates(k, to, off, RoomMid);
            }
            // towards the tracks: the gates, a ledge over them, and five tall windows between flat columns
            float[] five = s_Five; k.On(1, z1); bool Way1(float x) => c.Turn == 0 && Way(k, x) || RearWay(k, x); float Low(float x) => Way1(x) ? F : F + 1.35f; k.Wall(-X, X, down, ColumnTop + 0.6f, five.SelectMany(x => new[] { new Hole(-x - GrandGate, -x + GrandGate, Low(x), 4.7f), new Hole(-x - GrandGate, -x + GrandGate, 8.6f, 21f) }), z1 - RoomEnd, A.Block, A.Travertine);
            foreach (float x in five) { k.On(1, z1 - 1.2f); Tall(k, -x - GrandGate, -x + GrandGate, 8.6f, 21f, 5, 5, true); if (!Way1(x)) Tall(k, -x - GrandGate, -x + GrandGate, Low(x), 4.7f, 5, 2, true); else if (far) { b.Quad(V(-x - GrandGate, F, 0f), V(-x + GrandGate, F, 0f), V(-x + GrandGate, 4.7f, 0f), V(-x - GrandGate, 4.7f, 0f), V(0, 0, -1), Mat.PaneLit); } }
            k.On(1, z1); if (k.Rear != null) { float at = -X; foreach (float x in five.Where(x => RearWay(k, x)).Select(x => -x).OrderBy(x => x).Append(X + GrandGate)) { float to = x - GrandGate; if (to > at) { WallFoot(k, at, to, down); RearFoot(k, at == -X ? at : at + 0.3f, x > X ? to : to - 0.3f, F + k.Rear.Doors[2].High); } at = x + GrandGate; } RearWays(k, c); k.On(1, z1); } else foreach (var (p, q) in c.Turn != 0 ? new[] { (-X, X) } : new[] { (-X, -21.4f), (21.4f, X) }) WallFoot(k, p, q, down); if (!far) { b.Box(-X, X, 7.55f, 7.85f, -0.14f, 0f, A.Stone, 0f, Skip.PosZ); foreach (float x in s_Six) Flat(k, x, 7.85f, ColumnTop, 0.85f, 0.2f, A.Stone, A.Stone); }
            // round all of it, the porch too, a beam in three steps, a frieze, a cornice, and the high wall over that
            k.Plan(); Moulding beam = new Moulding(0.02f, ColumnTop).Up(22.5f).Out(0.09f).Up(23.05f).Out(0.16f).Up(23.55f).Ovolo(0.30f, 23.78f).Out(0.05f).Up(BlockCornice), top = GrandCornice(BlockCornice, s_BlockC); k.Sweep(-X, X, PorchZ, z1, A.Stone, Sides.All, beam); k.Sweep(-X, X, PorchZ, z1, A.Stone, Sides.All, top); foreach (var (to, off, p, q) in new[] { (0, PorchZ, -X, X), (1, z1, -X, X), (2, X, PorchZ, z1), (3, -X, PorchZ, z1) }) Teeth(k, to, off, p, q, BlockCornice, s_BlockC);
            const float back = 0.55f, roof = 33.6f, thick = 0.7f, y0 = 27.4f, cope = 2.2f; Attic(k, 0, PorchZ, -X + back, X - back, back, y0, BlockTop, roof, thick, cope, true, true); Attic(k, 1, z1, -X + back, X - back, back, y0, BlockTop, roof, thick, cope, true, true);
            foreach (int g in new[] { -1, 1 })
            {
                float p = PorchZ + back + thick + 0.17f * cope, q = z1 - back - thick - 0.17f * cope; int to = g > 0 ? 2 : 3; Attic(k, to, g * X, p, q, back, y0, BlockTop, roof, thick, cope, false, false); k.Plan(); foreach (var (z, e) in new[] { (PorchZ, p), (z1, q) }) AtticCorner(k, g, X, z, e, back, thick, y0, BlockTop, roof);
                // gratings in it, to let out the warm air
                if (!far) for (float z = 21f; z < 92f; z += 5.4f) { k.On(to, g * (X - back), z); b.Quad(V(-1.05f, 29.6f, -0.012f), V(1.05f, 29.6f, -0.012f), V(1.05f, 31.7f, -0.012f), V(-1.05f, 31.7f, -0.012f), V(0, 0, -1), Mat.SteelDark); Panel(k, 0f, 30.65f, 1.2f, 1.2f, 0.15f, 0.08f); if (near) Lattice(k, 0f, 30.65f, 1.05f, 1.05f); }
            }
            k.Plan(); b.Quad(V(-X + 1f, roof, PorchZ + 1f), V(X - 1f, roof, PorchZ + 1f), V(X - 1f, roof, z1 - 1f), V(-X + 1f, roof, z1 - 1f), V(0, 1, 0), Mat.Concrete); if (!far) foreach (float z in new[] { 26f, 57f, 88f }) { b.Box(-3.2f, 3.2f, roof - 0.02f, roof + 0.9f, z - 2f, z + 2f, A.Stone, 0f, Skip.NegY); b.Box(-3.4f, 3.4f, roof + 0.9f, roof + 1.05f, z - 2.2f, z + 2.2f, Mat.RoofMetal); }
        }

        /// <summary>The porch: solid corners, six giant columns between them in front and two at either side, and behind them five tall windows over five doors.</summary>
        static void GrandPorch(ClassicKit k, float down)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; const float X = BlockHalf, z0 = PorchZ, pier = 3.4f, r = 1.05f; k.Plan(); b.Box(-X - 0.25f, X + 0.25f, down, F, -1.9f * ClassicForm.GrandScale, WingZ, Mat.StairTread, 0f, Skip.NegY);
            foreach (int g in new[] { -1, 1 })
            {
                float l = MathF.Min(g * ColumnsHalf, g * X), h = MathF.Max(g * ColumnsHalf, g * X); foreach (var (to, off, p, q) in new[] { (0, z0, l, h), (1, pier, l, h), (2, h, z0, pier), (3, l, z0, pier) }) { float a = MathF.Min(Along(to, p), Along(to, q)), d = MathF.Max(Along(to, p), Along(to, q)); k.On(to, off); k.Wall(a, d, F, ColumnTop, null, 0f, A.Block, A.Block); }
                k.Plan(); b.Box(l, h, ColumnTop, ColumnTop + 0.6f, z0, pier, A.Stone, 0f, Skip.PosY | Skip.NegY); Moulding foot = new Moulding(0.24f, F).Up(F + 0.55f).Out(0.17f).Up(F + 1.25f).Cavetto(0.03f, F + 1.5f).Out(0f); k.Sweep(l, h, z0, pier, A.Stone, Sides.All, foot); k.Sweep(l, h, z0, pier, A.Stone, Sides.All, new Moulding(0f, 20.9f).Out(0.10f).Up(21.25f).Ovolo(0.24f, 21.45f).Up(21.62f).Out(0f));
                float x = g * (X - 1.75f); foreach (float z in new[] { pier + 1.75f, WingZ - 1.75f }) Giant(k, x, z, F, ColumnTop, r * 0.95f); k.Plan(); float bx = MathF.Min(g * (X - 3.3f), g * X), by = MathF.Max(g * (X - 3.3f), g * X); b.Box(bx, by, ColumnTop, ColumnTop + 0.6f, z0, WingZ, A.Stone, 0f, Skip.PosY);
            }
            foreach (float x in s_Six) Giant(k, x, 0f, F, ColumnTop, r); k.Plan(); b.Box(-X + 3.3f, X - 3.3f, ColumnTop, ColumnTop + 0.6f, z0, 1.6f, A.Stone, 0f, Skip.PosY | Skip.NegX | Skip.PosX);
            // its ceiling: sunk squares in two rows
            const float high = ColumnTop + 0.55f; b.Quad(V(-X + 3.3f, high, 1.5f), V(X - 3.3f, high, 1.5f), V(X - 3.3f, high, WingZ), V(-X + 3.3f, high, WingZ), V(0, -1, 0), A.Cream); float x0 = X - 3.3f, each = 2f * x0 / 8f, deep = (WingZ - 1.6f) / 3f; if (!far) for (int i = 0; i < 8; i++) for (int j = 0; j < 3; j++) { float a = -x0 + i * each, z = 1.6f + j * deep; Frame(b, a + 0.05f, a + each - 0.05f, z + 0.05f, z + deep - 0.05f, 0.42f, high - 0.32f, high, A.Stone); if (near) { Frame(b, a + 0.47f, a + each - 0.47f, z + 0.47f, z + deep - 0.47f, 0.16f, high - 0.18f, high, A.Stone); b.Cylinder(V(a + each / 2f, high, z + deep / 2f), V(a + each / 2f, high - 0.12f, z + deep / 2f), 0.38f, A.Stone, 0.2f, 12); } }
            // the wall behind the columns
            k.On(0, WingZ); const float w = 1.95f, lo = 5.3f, hi = 21.2f; k.Wall(-X, X, F, high, s_Five.SelectMany(x => new[] { new Hole(x - w, x + w, F, 4.4f), new Hole(x - w, x + w, lo, hi) }), DoorZ - WingZ, A.Block, A.Stone); float at = -X; foreach (float x in s_Five) { WallFoot(k, at, x - w, F); at = x + w; } WallFoot(k, at, X, F);
            foreach (float x in s_Five)
            {
                k.On(0, WingZ + 0.7f); Tall(k, x - w, x + w, lo, hi, 5, 7, true); k.On(0, WingZ); Portal(k, x, 1.95f, 0.1f, true, 4.4f); if (far) continue; b.Box(x - w, x + w, F + 3.9f, 4.4f, 0.12f, DoorZ - WingZ, A.Stone, 0f); b.Box(x - w - 0.2f, x + w + 0.2f, 4.95f, 5.25f, -0.24f, 0.3f, A.Stone, near ? 0.03f : 0f);
            }
            if (!far) foreach (float x in s_Six) { k.On(0, WingZ); Flat(k, x, F + 1.35f, 21.9f, 0.8f, 0.16f, A.Stone, A.Stone); k.On(0, WingZ - 0.16f); WallLantern(k, x, 4.0f); }
            foreach (float x in new[] { -12.4f, 0f, 12.4f }) { k.Plan(); b.Lamp(V(x, 9f, 7f), 5f, true); }
        }

        /// <summary>One of the wings: high windows of several storeys between flat piers, corners that stand forward, a door in every bay of the front.</summary>
        static void GrandWing(ClassicKit k, ClassicForm c, int g, float down, float ground)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float X = c.Half, x0 = BlockHalf, xc = X - Corner, z0 = WingZ, z1 = c.Back, mid = c.GateMid, rear = z1 - Corner + 1.5f; int no = g > 0 ? 1 : 0, side = g > 0 ? 2 : 3, inner = g > 0 ? 3 : 2; float[] Row(float p, float q, int n) => Enumerable.Range(0, n).Select(i => g * (p + (i + 0.5f) * (q - p) / n)).ToArray(); float[] Rows(float p, float q, int n) => Enumerable.Range(0, n).Select(i => p + (i + 0.5f) * (q - p) / n).ToArray();
            k.Plan(); b.Box(MathF.Min(g * x0, g * (X - 0.4f)), MathF.Max(g * x0, g * (X - 0.4f)), down, F - 0.01f, z0 + 0.4f, z1 - 0.4f, Mat.Concrete, 0f, Skip.NegY);
            // front and back: six bays, and one in the corner
            WingWall(k, 0, z0 + Forward, g * x0, g * xc, Row(x0, xc, 6), 2.0f, down, ground, _ => Below.Door, ref no); WingWall(k, 0, z0, g * xc, g * X, new[] { g * (xc + X) / 2f }, 2.5f, down, ground, _ => Below.Door, ref no); Terrace(k, g, x0 + 0.25f, X, z0, ground, down);
            WingWall(k, 1, z1 - Forward, g * x0, g * xc, Row(x0, xc, 6), 2.0f, down, ground, _ => Below.Window, ref no, RearLift(k, g), RearLevel(k, g)); WingWall(k, 1, z1, g * xc, g * X, new[] { g * (xc + X) / 2f }, 2.5f, down, ground, _ => Below.Window, ref no, RearLift(k, g), RearLevel(k, g));
            // the end: its corners, three bays beside its middle on either side, and there the three doors
            WingWall(k, side, g * X, z0, z0 + Corner, new[] { z0 + Corner / 2f }, 2.5f, down, ground, _ => c.Turn != 0 && g == c.GateEnd ? Below.Window : Below.Steps, ref no); WingWall(k, side, g * X, rear, z1, new[] { (rear + z1) / 2f }, 2.5f, down, ground, _ => Below.Window, ref no);
            foreach (var (p, q) in new[] { (z0 + Corner, mid - EndHalf), (mid + EndHalf, rear) }) WingWall(k, side, g * (X - Forward), p, q, Rows(p, q, 3), 1.9f, down, ground, _ => Below.Window, ref no);
            GrandEnd(k, c, g, down, ground);
            // the narrow faces where something stands forward
            void Edge(int to, float off, float p, float q) { k.On(to, off); k.Wall(MathF.Min(Along(to, p), Along(to, q)), MathF.Max(Along(to, p), Along(to, q)), down, WingCornice + 0.05f, null, 0f, A.Block, A.Block); }
            Edge(inner, g * xc, z0, z0 + Forward); Edge(inner, g * xc, z1 - Forward, z1); Edge(1, z0 + Corner, g * (X - Forward), g * X); Edge(0, rear, g * (X - Forward), g * X); Edge(0, mid - EndHalf, g * (X - Forward), g * X); Edge(1, mid + EndHalf, g * (X - Forward), g * X);
            // bands and cornices: round the wing, and round what stands forward
            void Bands(float a, float d, float p, float q, Sides s) { k.Plan(); float l = MathF.Min(g * a, g * d), r = MathF.Max(g * a, g * d); k.Sweep(l, r, p, q, A.Stone, s, WingBand()); k.Sweep(l, r, p, q, A.Stone, s, GrandCornice(WingCornice, s_WingC)); }
            Sides outer = g > 0 ? Sides.Right : Sides.Left; Bands(x0, X - Forward, z0 + Forward, z1 - Forward, Sides.Front | Sides.Back | outer); Bands(xc, X, z0, z0 + Corner, Sides.All); Bands(xc, X, rear, z1, Sides.All); Bands(X - 2f, X, mid - EndHalf, mid + EndHalf, Sides.All);
            Teeth(k, 0, z0 + Forward, g * x0, g * (xc - 0.6f), WingCornice, s_WingC); Teeth(k, 0, z0, g * xc, g * X, WingCornice, s_WingC); Teeth(k, side, g * X, z0, z0 + Corner, WingCornice, s_WingC); Teeth(k, side, g * X, rear, z1, WingCornice, s_WingC); Teeth(k, side, g * X, mid - EndHalf, mid + EndHalf, WingCornice, s_WingC); foreach (var (p, q) in new[] { (z0 + Corner + 0.6f, mid - EndHalf - 0.6f), (mid + EndHalf + 0.6f, rear - 0.6f) }) Teeth(k, side, g * (X - Forward), p, q, WingCornice, s_WingC);
            // the wall over it, and the roof
            const float set = 0.5f, thick = 0.6f, y0 = 20.9f, cope = 1.7f; float o = 0.17f * cope; void Over(int to, float off, float p, float q, bool atP, bool atQ) { bool right = Along(to, 1f) > 0f == q > p; Attic(k, to, off, p, q, set, y0, WingTop, WingRoof, thick, cope, right ? atP : atQ, right ? atQ : atP); }
            Over(0, z0 + Forward, g * (x0 - 0.6f), g * xc, false, false); Over(0, z0, g * xc, g * (X - set), true, true); Over(1, z1 - Forward, g * (x0 - 0.6f), g * xc, false, false); Over(1, z1, g * xc, g * (X - set), true, true);
            Over(side, g * X, z0 + set + thick + o, z0 + Corner, false, true); foreach (var (p, q) in new[] { (z0 + Corner, mid - EndHalf), (mid + EndHalf, rear) }) Over(side, g * (X - Forward), p, q, false, false); Over(side, g * X, mid - EndHalf, mid + EndHalf, true, true); Over(side, g * X, rear, z1 - set - thick - o, true, false);
            // beside the ends of the front one and the back one, which it leaves free for their copings
            k.Plan(); foreach (var (z, e) in new[] { (z0, z0 + set + thick + o), (z1, z1 - set - thick - o) }) AtticCorner(k, g, X, z, e, set, thick, y0, WingTop, WingRoof);
            void Roof(float a, float d, float p, float q, float y) { k.Plan(); float l = MathF.Min(g * a, g * d), r = MathF.Max(g * a, g * d); b.Quad(V(l, y, p), V(r, y, p), V(r, y, q), V(l, y, q), V(0, 1, 0), Mat.Concrete); } float in_ = set + 0.2f; Roof(CourtX, X - in_ - Forward, z0 + in_ + Forward, z1 - in_ - Forward, WingRoof); Roof(x0, CourtX, z0 + in_ + Forward, CourtZ0, WingRoof); Roof(x0, CourtX, CourtZ1, z1 - in_ - Forward, WingRoof);
            // the court, with rows of plain windows
            int rows = 3; foreach (var (to, off, p, q, n) in new[] { (inner, g * CourtX, CourtZ0, CourtZ1, 14), (1, CourtZ0, g * x0, g * CourtX, 3), (0, CourtZ1, g * x0, g * CourtX, 3) })
            {
                float a = MathF.Min(Along(to, p), Along(to, q)), d = MathF.Max(Along(to, p), Along(to, q)), st = (d - a) / n; var holes = far ? null : Enumerable.Range(0, n).SelectMany(i => Enumerable.Range(0, rows).Select(j => new Hole(a + (i + 0.5f) * st - 0.85f, a + (i + 0.5f) * st + 0.85f, 13f + j * 3.7f, 15.3f + j * 3.7f))).ToList(); k.On(to, off); k.Wall(a, d, CourtRoof - 0.05f, WingTop - 0.3f, holes, 0.36f, A.Block, A.Stone); k.Sweep(a, d, 0f, 0.45f, A.Stone, Sides.Front | Sides.Back, ClassicKit.Coping.At(WingTop - 0.3f, 1f)); b.Quad(V(a, WingTop - 0.06f, 0f), V(d, WingTop - 0.06f, 0f), V(d, WingTop - 0.06f, 0.45f), V(a, WingTop - 0.06f, 0.45f), V(0, 1, 0), A.Stone); b.Quad(V(a, WingRoof, 0.45f), V(d, WingRoof, 0.45f), V(d, WingTop - 0.3f, 0.45f), V(a, WingTop - 0.3f, 0.45f), V(0, 0, 1), A.Stone);
                if (holes == null) continue; int m = 0; k.On(to, Into(to, off, 0.22f)); foreach (Hole h in holes) { m++; for (int i = 0; i < 2; i++) { float half = (h.C - h.A) / 2f; Sash(k, h.A + i * half + i * 0.03f, h.A + (i + 1) * half - (1 - i) * 0.03f, h.Low, h.High, 0f, Pick(m, to) + i); } b.Box((h.A + h.C) / 2f - 0.05f, (h.A + h.C) / 2f + 0.05f, h.Low, h.High, -0.05f, 0.1f, A.Bronze, 0f, Skip.PosZ | Skip.PosY | Skip.NegY); } k.On(to, off); if (near) foreach (Hole h in holes) b.Box(h.A - 0.1f, h.C + 0.1f, h.Low - 0.14f, h.Low, -0.10f, 0.1f, A.Stone, 0f, Skip.PosZ);
            }
            k.Plan(); RoofWithLight(k, c, MathF.Min(g * x0, g * CourtX), MathF.Max(g * x0, g * CourtX), CourtZ0, CourtZ1, g);
            // what stands on the roof
            if (!far) foreach (var (x, z, h, w, d) in new[] { (46f, 40f, 2.6f, 5f, 4f), (60f, 74f, 3f, 4f, 6f) }) { k.Plan(); b.Box(g * x - w, g * x + w, WingRoof - 0.02f, WingRoof + h, z - d, z + d, A.Block, 0f, Skip.NegY); b.Box(g * x - w - 0.2f, g * x + w + 0.2f, WingRoof + h, WingRoof + h + 0.2f, z - d - 0.2f, z + d + 0.2f, A.Stone); }
        }

        /// <summary>The middle of a wing's end: three doors, to the street or to the trains, and windows over them.</summary>
        static void GrandEnd(ClassicKit k, ClassicForm c, int g, float down, float ground)
        {
            MeshBuilder b = k.B; bool near = k.Near; int to = g > 0 ? 2 : 3; float off = g * c.Half, zc = c.GateMid; bool trains = c.Turn != 0 && g == c.GateEnd; const float h = EndHalf, lo = 6.1f; if (!trains && c.End(g) is ClassicForm.EndDoor street) { ground = F + street.Street; down = MathF.Min(down, ground - 0.6f); } k.On(to, off, zc);
            var doors = s_ThreeGates.Select(o => new Hole(o - GateWide, o + GateWide, F, 4.7f)); var over = s_ThreeGates.Select(o => new Hole(o - 1.9f, o + 1.9f, lo, WingWindow)).ToArray(); k.Wall(-h, h, down, 5.3f - 0.02f, doors, FaceThick, A.Stone, A.Stone); k.Wall(-h, h, 5.28f, WingCornice + 0.05f, over, 0.72f, A.Block, A.Stone); b.Box(-h, h, 5.1f, 5.45f, -0.2f, 0f, A.Stone, near ? 0.03f : 0f, Skip.PosZ);
            foreach (float o in s_ThreeGates) { k.On(to, Into(to, off, 0.62f), zc); Storeyed(k, o - 1.9f, o + 1.9f, lo, WingWindow, 77 + (int)o + g); } k.On(to, off, zc);
            if (!k.Open || !trains) { WallFoot(k, -h, -GateEvery - GateWide, down); WallFoot(k, GateEvery + GateWide, h, down); }
            if (!trains) Flight(k, -h + 1.8f, h - 1.8f, StreetLanding, ground, down);
            if (k.Far) { FarGates(k, to, off, zc); return; } foreach (int s in new[] { -1, 1 }) foreach (float x in new[] { GateEvery / 2f }) b.Box(s * x - 0.2f, s * x + 0.2f, F, 5.1f, -0.09f, 0f, A.Stone, 0f, Skip.PosZ); if (trains) return;
            foreach (float o in s_ThreeGates) Doors(k, o, 0.55f, 2f * GateWide, 4, 4.7f); foreach (int s in new[] { -1, 1 }) WallLantern(k, s * (h - 1.15f), 2.6f);
        }
        /// <summary>From those doors to the first step down.</summary>
        internal const float StreetLanding = 1.6f;

        // ---------------------------------------------------------------- the hall

        /// <param name="gates">The number over each gate from the left, seen from the hall; 0 = none.</param>
        static void GrandRoom(ClassicKit k, ClassicForm c, Func<int, int> gates)
        {
            MeshBuilder b = k.B; bool near = k.Near; const float X = RoomHalf, H = 29.41f, up = F + 0.006f, G = ClassicForm.GrandScale, z0 = RoomZ, z1 = RoomEnd; float v = near ? 0.03f : 0f, y16 = F + (16f - F) * G; k.Plan();
            // the floor, from the doors to the gates
            b.UVOrigin = new Vector2(-3.1f, RoomMid - 3.1f); b.Quad(V(-X, F, z0 - 0.4f), V(X, F, z0 - 0.4f), V(X, F, z1), V(-X, F, z1), V(0, 1, 0), A.Marble); b.Quad(V(-ColumnsHalf, F, DoorZ), V(ColumnsHalf, F, DoorZ), V(ColumnsHalf, F, z0 - 0.4f), V(-ColumnsHalf, F, z0 - 0.4f), V(0, 1, 0), A.Marble);
            foreach (float x in s_Five) { b.Quad(V(x - 1.95f, F, WingZ), V(x + 1.95f, F, WingZ), V(x + 1.95f, F, DoorZ), V(x - 1.95f, F, DoorZ), V(0, 1, 0), A.Marble); }
            Ring(k, -X + 0.9f, X - 0.9f, z0 + 1.6f, z1 - 1.2f, 0.7f, up); if (near) Ring(k, -X + 2f, X - 2f, z0 + 2.7f, z1 - 2.3f, 0.14f, up); for (int i = 0; i < SideBays; i++) { float z = SideAt(i); foreach (float x in new[] { -11.4f, 0f, 11.4f }) { float w = x == 0f ? 4.2f : 3.2f; if (z - 3.4f < z0 + 2.9f || z + 3.4f > z1 - 2.4f) continue; Ring(k, x - w, x + w, z - 3.4f, z + 3.4f, 0.3f, up); if (near) Ring(k, x - 1f, x + 1f, z - 1f, z + 1f, 0.36f, up); } }

            // its long sides: windows as high as five storeys between flat piers, and shops at their feet
            foreach (int g in new[] { -1, 1 })
            {
                int to = g > 0 ? 3 : 2; float U(float z) => Along(to, z); bool passage = c.Wings && Ways2(c, g), bare = !c.Wings && c.Turn != 0 && g == c.GateEnd; const float w = 2.9f, top = 4.4f; var (nh, nt) = Neck(c); float a = MathF.Min(U(z0), U(z1)), d = MathF.Max(U(z0), U(z1)); var holes = new List<Hole>();
                for (int i = 0; i < SideBays; i++) { float u = U(SideAt(i)); holes.Add(new Hole(u - SideHalf, u + SideHalf, SideLow, SideHigh)); if (i == SideBays - 1 && c.Wings && HasGallery(k, g)) holes.Add(new Hole(u - GalleryWay, u + GalleryWay, F, RearHead)); else if (i != SideBays / 2 || !c.Wings && !bare) holes.Add(c.Wings ? new Hole(u - w, u + w, F, top) : new Hole(u - w, u + w, F + 1.5f, 5.2f)); else if (passage) holes.Add(new Hole(u - nh, u + nh, F, nt)); else if (bare) holes.AddRange(s_ThreeGates.Select(o => new Hole(u + o - GateWide, u + o + GateWide, F, 4.7f))); }
                // the one in the middle is wider than the window over it
                var mid = holes.Where(h => h.Low < 1f && MathF.Abs((h.A + h.C) / 2f - U(SideAt(SideBays / 2))) < 6f && h.C - h.A != 2f * SideHalf).ToList(); float m0 = U(SideAt(SideBays / 2)) - SideBay / 2f, m1 = m0 + SideBay; if (bare) { m0 -= 3.2f; m1 += 3.2f; }
                const float into = BlockHalf - RoomHalf - 1.5f; float lower = bare ? 0f : into; k.On(to, g * X); if (mid.Count == 0) k.Wall(a, d, F, y16, holes, into, A.Travertine, A.Travertine);
                else { k.Wall(a, m0, F, 5.7f, holes.Where(h => h.High < 5.7f && h.C <= m0), lower, A.Travertine, A.Travertine); k.Wall(m1, d, F, 5.7f, holes.Where(h => h.High < 5.7f && h.A >= m1), lower, A.Travertine, A.Travertine); k.Wall(m0, m1, F, 5.7f, mid, 0f, A.Travertine, A.Travertine); k.Wall(a, d, 5.7f, y16, holes.Where(h => h.High > 5.7f), into, A.Travertine, A.Travertine); }
                float from = a; foreach (Hole h in holes.Where(h => h.Low < 1f).OrderBy(h => h.A)) { float o = h.C - h.A > 6f ? 0.32f : 0.2f; if (h.A - o - from > 0.15f) Dado(k, from, h.A - o, near); from = h.C + o; } if (d - from > 0.15f) Dado(k, from, d, near);
                for (int i = 0; i < SideBays; i++)
                {
                    float u = U(SideAt(i)); bool lit = !c.Wings || i > 0 && i < SideBays - 1; k.On(to, Into(to, g * X, 1.6f)); if (!c.Wings) { } else if (!lit) Tall(k, u - SideHalf, u + SideHalf, SideLow, SideHigh, 7, 7, false); else { Tall(k, u - SideHalf, u + SideHalf, SideLow, OverCourt - 0.5f, 7, 2, false); b.Box(u - SideHalf, u + SideHalf, OverCourt - 0.5f, OverCourt, -0.1f, 0.045f, A.Bronze); }
                    k.On(to, g * X); b.Box(u - SideHalf - 0.12f, u + SideHalf + 0.12f, SideLow - 0.75f, SideLow, -0.12f, 0f, A.Travertine, 0f, Skip.PosZ); if (near) for (int j = 0; j < 9; j++) b.Box(u - 2.6f + j * 0.6f, u - 2.2f + j * 0.6f, SideLow - 0.6f, SideLow - 0.15f, -0.16f, -0.12f, A.Gold, 0.02f, Skip.PosZ); if (near) k.Surround(u - SideHalf, u + SideHalf, SideLow, SideHigh, false, 0.2f, A.Travertine);
                    if (i == SideBays - 1 && c.Wings && HasGallery(k, g)) { GalleryDoor(k, g, lower); Gallery(k, c, g); } else if (c.Wings && i != SideBays / 2) Shop(k, u, w, top, i == SideBays / 2 + 1 && g < 0 ? 0 : 1 + (g > 0 ? i : 8 - i) % 9);
                }
                // boards at the feet of the piers, and a clock on the two in the middle
                for (int i = 1; i < SideBays; i++) { k.On(to, g * X, 0f); float u = U(z0 + i * SideBay); if (bare && MathF.Abs(i - SideBays / 2f) < 1f) continue; b.Box(u - 0.62f, u + 0.62f, 1.7f, 4.1f, -0.2f, 0f, A.Bronze, v, Skip.PosZ); int n = i % 4; k.Cell(V(u, 1.78f, -0.205f), 1.04f, 2.2f, V(0, 0, -1), A.Screens, n / 4f + 0.002f, (n + 1) / 4f - 0.002f); if (i == SideBays / 2 || i == SideBays / 2 + 1) { Matrix4x4 was = b.X; b.X = Matrix4x4.CreateTranslation(0f, 0f, -0.05f) * was; k.Clock(u, 7.4f, 0.88f); b.X = was; } }
                if (bare) foreach (float o in s_ThreeGates) GateOf(k, o, 0, g * X, GateWide, k.Open ? 0 : 4, 1.05f, BlockHalf - X + 0.1f, to, SideAt(SideBays / 2));
            }

            // towards the tracks: gates under five tall windows, and half columns with gilded heads between them under a beam
            k.On(0, z1); bool Way1(float x) => c.Turn == 0 && Way(k, x) || RearWay(k, x); float Low(float x) => Way1(x) ? F : F + 1.35f; k.Wall(-X, X, F, y16, s_Five.SelectMany(x => new[] { new Hole(x - GrandGate, x + GrandGate, Low(x), 4.7f), new Hole(x - GrandGate, x + GrandGate, 8.6f, 21f) }), 0f, A.Travertine, A.Travertine); float g0 = -X; foreach (float x in s_Five) { if (!Way1(x)) { k.Surround(x - GrandGate, x + GrandGate, Low(x) + 0.012f, 4.7f, true, 0.24f, A.Travertine); continue; } Dado(k, g0, x - GrandGate - 0.32f, near); g0 = x + GrandGate + 0.32f; } Dado(k, g0, X, near);
            b.Box(-X, X, 7.3f, 7.7f, -0.34f, 0f, A.Travertine, v, Skip.PosZ); b.Box(-X, X, ColumnTop, F + (13.3f - F) * G, -1.24f, 0f, A.Travertine, v, Skip.PosZ); k.Plan(); foreach (float x in s_Six) Giant(k, x, z1 - 0.12f, F, ColumnTop, 0.76f, A.Gold); k.On(0, z1); if (near) foreach (float x in s_Five) k.Surround(x - GrandGate, x + GrandGate, 8.6f, 21f, false, 0.2f, A.Travertine); for (int i = 0; i < s_Five.Length; i++) if (Way1(s_Five[i])) { if (k.Rear == null) GateOf(k, s_Five[i], gates(i), z1, GrandGate, 4, 0.98f, 1.5f); else { GateOf(k, s_Five[i], k.Rear.Number, z1, GrandGate, 0); GatesBefore(k, 4, 0.98f); } }

            // towards the street: six great columns, between them a low wall with doors, and a balcony over the lobby behind it
            k.On(1, z0); foreach (int g in new[] { -1, 1 }) { float l = g > 0 ? ColumnsHalf : -X, r = g > 0 ? X : -ColumnsHalf; k.Wall(l, r, F, ColumnTop, null, 0f, A.Travertine, A.Travertine); Dado(k, l, r, near); } k.Wall(-X, X, ColumnTop, y16, null, 0f, A.Travertine, A.Travertine);
            k.Plan(); foreach (int g in new[] { -1, 1 }) b.Quad(V(g * ColumnsHalf, F, DoorZ), V(g * ColumnsHalf, F, z0), V(g * ColumnsHalf, ColumnTop, z0), V(g * ColumnsHalf, ColumnTop, DoorZ), V(-g, 0, 0), A.Travertine); b.Quad(V(-ColumnsHalf, ColumnTop, DoorZ), V(ColumnsHalf, ColumnTop, DoorZ), V(ColumnsHalf, ColumnTop, z0), V(-ColumnsHalf, ColumnTop, z0), V(0, -1, 0), A.Cream);
            if (near) for (int i = 0; i < 11; i++) { float w = 2f * ColumnsHalf / 11f, a = -ColumnsHalf + i * w; Frame(b, a + 0.1f, a + w - 0.1f, DoorZ + 0.3f, z0 - 1.6f, 0.3f, ColumnTop - 0.22f, ColumnTop, A.Gold); }
            foreach (float x in s_Six) Giant(k, x, z0 - 1.05f, F, ColumnTop, 0.95f, A.Gold); k.On(1, DoorZ); k.Wall(-ColumnsHalf, ColumnsHalf, F, ColumnTop, s_Five.SelectMany(x => new[] { new Hole(-x - 1.95f, -x + 1.95f, F, 4.4f), new Hole(-x - 1.95f, -x + 1.95f, 5.3f, 21.2f) }), 0f, A.Travertine, A.Travertine); foreach (float x in s_Six) Flat(k, x, 5.6f, ColumnTop, 0.72f, 0.2f, A.Travertine, A.Gold);
            const float bal = 4.95f; float zb = z0 - 1.05f; k.Plan(); b.Box(-ColumnsHalf, ColumnsHalf, 4.55f, bal, DoorZ, zb, A.Travertine, 0f, Skip.NegX | Skip.PosX | Skip.NegZ); foreach (float x in new[] { -12.4f, -6.2f, 0f, 6.2f, 12.4f }) { b.Box(x - 0.7f, x + 0.7f, 4.43f, 4.55f, DoorZ + 1.4f, DoorZ + 2.8f, A.Bronze, 0f, Skip.PosY); b.Box(x - 0.6f, x + 0.6f, 4.38f, 4.43f, DoorZ + 1.5f, DoorZ + 2.7f, Mat.LedSoft, 0f, Skip.PosY); b.Lamp(V(x, 4.1f, DoorZ + 2.1f), 1.6f, true); }
            k.On(1, zb + 0.18f); const float dw = 1.35f, dt = F + 3f; foreach (float x in s_Five)
            {
                foreach (int g in new[] { -1, 1 }) { float l = g > 0 ? x + dw : x - 2.2f, r = g > 0 ? x + 2.2f : x - dw; b.Box(l, r, F, bal, 0f, 0.36f, A.Walnut, 0f, Skip.NegY); b.Box(g > 0 ? l : l + 0.35f, g > 0 ? r - 0.35f : r, F, dt + 0.5f, -0.10f, 0f, A.Travertine, v, Skip.PosZ | Skip.NegY); if (near) for (int i = 0; i < 3; i++) { float q = x + g * (dw + 0.09f + i * 0.14f); b.Box(q - 0.04f, q + 0.04f, F, dt + 0.08f + i * 0.14f, -0.14f, -0.10f, A.Travertine, 0.015f, Skip.PosZ); } }
                b.Box(x - dw, x + dw, dt, bal, 0f, 0.36f, A.Walnut, 0f, Skip.NegX | Skip.PosX); b.Box(x - dw, x + dw, dt, dt + 0.5f, -0.10f, 0f, A.Travertine, 0f, Skip.PosZ | Skip.NegX | Skip.PosX); b.Box(x - dw - 0.5f, x + dw + 0.5f, dt + 0.5f, dt + 0.82f, -0.15f, 0f, A.Travertine, v, Skip.PosZ); if (near) for (int i = 0; i < 12; i++) b.Cylinder(V(x - 1.6f + i * 0.291f, dt + 0.66f, -0.15f), V(x - 1.6f + i * 0.291f, dt + 0.66f, -0.21f), 0.12f, A.Gold, 0.08f, 10);
                // the leaves stand open; a rail of gilded bars over them
                foreach (int g in new[] { -1, 1 }) b.Box(x + g * (dw - 0.03f) - 0.025f, x + g * (dw - 0.03f) + 0.025f, F + 0.02f, F + 2.4f, 0.36f, 1.6f, A.Bronze); b.Box(x - dw, x + dw, F + 2.42f, F + 2.52f, 0.13f, 0.23f, A.Bronze); b.Quad(V(x - dw, F + 2.52f, 0.18f), V(x + dw, F + 2.52f, 0.18f), V(x + dw, dt, 0.18f), V(x - dw, dt, 0.18f), V(0, 0, -1), Mat.Glass);
                foreach (float y in new[] { bal + 0.08f, bal + 1.0f }) b.Box(x - 2.2f, x + 2.2f, y - 0.04f, y + 0.04f, 0.05f, 0.17f, A.Gold, 0f); if (near) for (int i = 0; i < 17; i++) { float q = x - 2.15f + i * 0.269f; b.Box(q - 0.03f, q + 0.03f, bal + 0.12f, bal + 0.96f, 0.08f, 0.14f, A.Gold, 0f, Skip.PosY | Skip.NegY); }
            }

            // under the ceiling, and that, larger than elsewhere
            k.Scale = G; float X1 = X / G, Z0 = z0 / G, Z1 = z1 / G; foreach (var (to, off, half, mid) in new[] { (0, Z1, X1, 0f), (1, Z0, X1, 0f), (2, -X1, (Z1 - Z0) / 2f, (Z0 + Z1) / 2f), (3, X1, (Z1 - Z0) / 2f, (Z0 + Z1) / 2f) }) { k.On(to, off, mid); Crown(k, half, near); } Ceil(k, X1, Z0, Z1); foreach (float z in new[] { 0, 2, 4, 6, 8 }.Select(i => SideAt(i) / G)) foreach (float x in new[] { -10.4f / G, 10.4f / G }) Lantern(k, x, z, 8f); k.Scale = 1f; foreach (int i in new[] { 1, 3, 5, 7 }) b.Lamp(V(0f, 19f, SideAt(i)), -6f, true);

            // what stands there; the middle of the hall stays free
            Desk(k, 0f, RoomMid); foreach (float x in new[] { -11.4f, 11.4f }) foreach (int i in new[] { 1, 2, 6, 7 }) foreach (float o in new[] { -1.9f, 1.9f }) if (x < 0f || i > 2) Benches(k, x, SideAt(i) + o); foreach (int i in new[] { 1, 2 }) Cafe(k, 11.4f, SideAt(i));
            foreach (float z in new[] { 38f, 78f }) foreach (float x in new[] { 0f }) { k.Plan(); b.Box(x - 3.2f, x + 3.2f, 7.4f, 10.2f, z - 0.15f, z + 0.15f, A.Bronze, v); foreach (int s in new[] { -1, 1 }) { foreach (float q in new[] { -1.55f, 1.55f }) k.Cell(V(x + q, 8.05f, z + s * 0.155f), 2.95f, 1.48f, V(0, 0, s), (q > 0) == (s > 0) ? A.Led : A.Board); b.Cylinder(V(x + s * 2.6f, 10.2f, z), V(x + s * 2.6f, H, z), 0.03f, A.Bronze, -1, 5, false); } }
            if (c.Wings) foreach (int g in new[] { -1, 1 }) if (Ways2(c, g)) Passage(k, c, X, !k.Open && c.Turn != 0 && g == c.GateEnd, g);
        }

        /// <summary>A way leads through this wing: to the trains, or to a door in the street beside the station.</summary>
        static bool Ways2(ClassicForm c, int g) => c.Wings;
    }
}
