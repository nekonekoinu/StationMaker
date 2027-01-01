using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;
using Hole = StationStudio.ClassicKit.Hole;
using Moulding = StationStudio.ClassicKit.Moulding;
using Sides = StationStudio.ClassicKit.Sides;

namespace StationStudio
{
    /// <summary>The choices for a classic building, as they are recorded: "classic:7:wings:high" and so on.</summary>
    public sealed partial class ClassicForm
    {
        /// <summary>The front is made of bays of one width between giant columns: more of them make the hall longer, never higher.</summary>
        public int Bays = Usual;
        public const int Usual = 7, Large = 13, Huge = 19, Least = 5, Most = 19;
        public const float Bay = 6.2f;
        /// <summary>Low wings beside the hall.</summary>
        public bool Wings = true;
        /// <summary>Platforms 1.10 m over the rails instead of 0.85 m.</summary>
        public bool High;
        public const float UsualTop = 0.85f, HighTop = 1.10f;
        public float Top => High ? HighTop : UsualTop;

        /// <summary>A much larger building of its own shape: see ClassicHall.GrandShell. Its ceiling is that of the others so many times larger. Only with Usual bays.</summary>
        public bool Grand;
        public const float GrandScale = 1.75f;
        public float Scale => Grand ? GrandScale : 1f;
        /// <summary>Over the ground around it, up to there nothing may lead through its upper parts.</summary>
        public float Tall => Grand ? 40f : 24f;

        /// <summary>From the middle to the outer end of the hall's solid ends, and to that of the wings. The hall of a grand one lies the other way: it is long from the front to the tracks, and the wings beside it are broad.</summary>
        public float Ends => Grand ? ClassicHall.BlockHalf : 31f + (Bays - 7) * 3.1f;
        public float Wing => !Wings ? 0f : Grand ? 52.3f : Bays > 15 ? 36f : 15f;
        public float Half => Ends + Wing;

        public string ToText() => "classic:" + Bays.ToString(CultureInfo.InvariantCulture) + (Grand ? ":grand" : "") + (Wings ? ":wings" : "") + (High ? ":high" : "") + (Along ? ":along" : "") + (Broad ? ":broad" : "") + (Plain ? ":plain" : "") + (Turn == 0 ? "" : Turn > 0 ? ":right" : ":left") + EndsText();
        /// <summary>Null when it is none.</summary>
        public static ClassicForm Parse(string w)
        {
            string[] p = w.Split(':'); if (p.Length < 2 || p[0] != "classic" || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < Least || n > Most || n % 2 == 0) return null; var r = new ClassicForm { Bays = n, Wings = false };
            for (int i = 2; i < p.Length; i++) if (p[i] == "grand" && n == Usual && i == 2) r.Grand = true; else if (p[i] == "wings" && !r.Wings) r.Wings = true; else if (p[i] == "high" && !r.High) r.High = true; else if (p[i] == "along" && !r.Along) r.Along = true; else if (p[i] == "broad" && r.Along && !r.Broad) r.Broad = true; else if (p[i] == "plain" && r.Along && !r.Plain) r.Plain = true; else if ((p[i] == "right" || p[i] == "left") && r.Turn == 0) r.Turn = p[i] == "right" ? 1 : -1; else if (!r.ParseEnd(p[i])) return null; return r.Right != null && !r.HasEnd(1) || r.Left != null && !r.HasEnd(-1) ? null : r;
        }
    }

    /// <summary>
    /// A great hall of stone behind giant columns, with a gilded ceiling: the classic station building. The plan has x along the front, z from the
    /// columns inwards; the floor is at ClassicKit.Floor. Not after any one station; proportions, ornament and pictures are made for this program.
    /// </summary>
    static partial class ClassicHall
    {
        const float F = ClassicKit.Floor, Z0 = 5f, Z1 = 28.5f, Back = 29.6f, Mid = (Z0 + Z1) / 2f, Ceiling = 17f;
        /// <summary>From the front edge of the porch to the foot of the columns, and to where the platforms begin at a terminus.</summary>
        public const float Porch = 1.9f;
        public static float ToPlatforms(ClassicForm c) => c.Back + 8.4f;
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>The middles of the bays, and of the columns between them.</summary>
        static float[] BaysOf(ClassicForm c) => Enumerable.Range(0, c.Bays).Select(i => (i - (c.Bays - 1) / 2f) * ClassicForm.Bay).ToArray();
        static float[] Piers(ClassicForm c) => BaysOf(c).Skip(1).Select(x => x - ClassicForm.Bay / 2f).ToArray();

        // ---------------------------------------------------------------- the outside

        /// <param name="ground">The street, in the heights of the plan; walls go down below it.</param>
        public static void Shell(ClassicKit k, ClassicForm c, float ground)
        {
            if (c.Grand) { GrandShell(k, c, ground); return; }
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float S = (c.Bays - 7) * 3.1f, e = 20.9f + S, X1 = c.Ends, zb = 30.4f, down = MathF.Min(ground, 0f) - 0.6f; float[] bays = BaysOf(c), piers = Piers(c); const Sides fbr = Sides.All; float bev = near ? 0.03f : 0f;
            k.Plan(); b.Box(0.05f - X1, X1 - 0.05f, down, F - 0.004f, -1.55f, Back, Mat.StairTread, 0f, MeshBuilder.Skip.NegY); b.Box(-e, e, down, F, -Porch, 4.1f, Mat.StairTread, 0f, MeshBuilder.Skip.NegY);
            Colonnade(k, c, e, true);

            foreach (int g in new[] { -1, 1 }) End(k, c, g, e, X1, zb, down);
            if (c.Wings) foreach (int g in new[] { -1, 1 }) LowWing(k, g, X1, c.Wing, down, c: c);
            Rear(k, c, e, down);
            // a flat roof behind the parapet; the raised deck over the hall has three long lights
            k.Plan(); float rx = 20.2f + S; b.Quad(V(-e, 18.4f, 4.3f), V(e, 18.4f, 4.3f), V(e, 18.4f, 28.8f), V(-e, 18.4f, 28.8f), V(0, 1, 0), Mat.Concrete); foreach (var (to, off) in new[] { (0, 7.2f), (1, 26f), (2, rx), (3, -rx) }) { k.On(to, off); bool ends = to > 1; float p = ends ? to == 2 ? 7.2f : -26f : -rx, q = ends ? to == 2 ? 26f : -7.2f : rx; k.Wall(p, q, 18.4f, 19.5f, null, 0f, A.Block, A.Block); }
            foreach (int g in new[] { -1, 1 }) { k.On(g > 0 ? 2 : 3, g * e); float p = g > 0 ? 4.4f : -28.7f; k.Wall(p, p + 24.3f, 16.2f, 18.4f, null, 0f, A.Block, A.Block); }       // its ends, over the lower roofs beside it
            k.Plan(); k.Sweep(-rx, rx, 7.2f, 26f, A.Stone, fbr, ClassicKit.Coping.At(19.5f, 1f)); b.Quad(V(-rx - 0.05f, 19.75f, 7.1f), V(rx + 0.05f, 19.75f, 7.1f), V(rx + 0.05f, 19.75f, 26.1f), V(-rx - 0.05f, 19.75f, 26.1f), V(0, 1, 0), Mat.Concrete);
            foreach (float z in new[] { 11.2f, 16.6f, 22f }) k.Skylight(true, z, -17.5f - S, 17.5f + S, 19.76f, 1.5f, 1.2f, true);
        }

        /// <summary>The front: giant columns before tall windows, a beam and a wall over them, and the clock. doors: one can go in below the windows.</summary>
        static void Colonnade(ClassicKit k, ClassicForm c, float e, bool doors)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float[] bays = BaysOf(c), piers = Piers(c); const Sides fbr = Sides.All; float bev = near ? 0.03f : 0f; const float door = 4.4f; k.Plan();
            foreach (float x in piers) k.Column(x, 0f, F, 13.05f, 0.92f);

            // the wall behind the columns: a tall window over the doors in every bay
            var front = bays.Select(x => new Hole(x - 2.15f, x + 2.15f, F, 12.3f)).ToArray();
            k.On(0, 4.1f); k.Wall(-e - 0.1f, e + 0.1f, F, 13.0f, front, 0.9f, A.Block, A.Stone); foreach (float x in bays) k.Surround(x - 2.15f, x + 2.15f, F, 12.3f, false, 0.26f);
            foreach (float x in bays) if (!doors) { k.On(0, 4.62f); k.Window(x - 2.15f, x + 2.15f, F, 12.3f, 3, 3, 13, true, true, 3); } else { k.On(0, 4.62f); k.Window(x - 2.15f, x + 2.15f, door, 12.3f, 3, 3, 9, true, true, 2); if (!far) { k.On(0, 4.1f); k.Plan(); Doors(k, x, 4.6f); } else { k.On(0, 4.62f); b.Quad(V(x - 2.15f, F, 0), V(x + 2.15f, F, 0), V(x + 2.15f, door, 0), V(x - 2.15f, door, 0), V(0, 0, -1), Mat.PaneLit); } }
            if (!far) foreach (float x in piers)
            {
                k.On(0, 4.1f, x); b.Box(-0.5f, 0.5f, F, 1.3f, -0.22f, 0f, A.Stone, bev, MeshBuilder.Skip.PosZ); b.Box(-0.45f, 0.45f, 1.3f, 12.2f, -0.10f, 0f, A.Stone, 0f, MeshBuilder.Skip.PosZ); if (near) for (int i = 0; i < 5; i++) b.Box(-0.43f + i * 0.176f, -0.31f + i * 0.176f, 1.3f, 12.2f, -0.17f, -0.10f, A.Stone, 0.03f, MeshBuilder.Skip.PosZ);
                k.Sweep(-0.45f, 0.45f, -0.10f, 0f, A.Stone, Sides.Front | Sides.Left | Sides.Right, new Moulding(0f, 12.2f).Out(0.05f).Up(12.5f).Ovolo(0.14f, 12.68f).Up(12.98f).Out(0f));
            }
            // the ceiling of the porch: a sunk panel in every bay, with a lantern
            k.Plan(); b.Quad(V(-e, 13.0f, -0.4f), V(e, 13.0f, -0.4f), V(e, 13.0f, 4.1f), V(-e, 13.0f, 4.1f), V(0, -1, 0), A.Cream);
            if (!far) foreach (float x in bays)
            {
                for (int i = 0; i < (near ? 2 : 1); i++) { float o = 0.2f * i; Frame(b, x - 2.25f + o, x + 2.25f - o, 0.7f + o, 3.8f - o, 0.2f, 12.76f + 0.1f * i, 13.0f, i == 1 ? A.Teal : A.Stone); }
                b.Cylinder(V(x, 12.35f, 2.25f), V(x, 12.95f, 2.25f), 0.30f, Mat.LedSoft, 0.34f, 8); foreach (float y in new[] { 12.33f, 12.92f }) b.Cylinder(V(x, y, 2.25f), V(x, y + 0.06f, 2.25f), 0.37f, A.Bronze, -1, 8); b.Lamp(V(x, 12.2f, 2.25f), 1.3f);
            }

            // the beam over the columns: three bands, a frieze, teeth, a cornice
            b.Box(-e, e, 13.05f, 15.0f, -0.96f, 0.98f, A.Stone, 0f, MeshBuilder.Skip.PosY); k.Sweep(-e, e, -0.96f, 0.98f, A.Stone, Sides.Front, new Moulding(0f, 13.05f).Out(0.02f).Up(13.33f).Out(0.05f).Up(13.64f).Out(0.08f).Up(13.90f).Ovolo(0.17f, 14.05f).Out(0.02f).Up(15.0f).Ovolo(0.12f, 15.13f).Up(15.40f).Ovolo(0.24f, 15.50f).Out(0.66f).Up(15.72f).Cyma(0.90f, 15.92f).Up(15.97f).To(-1.0f, 16.02f));
            if (near)
            {
                k.On(0, -0.98f); int n = (int)MathF.Round(2f * e / 1.24f); for (int i = 0; i < n; i++) { float x = -e + (i + 0.5f) * 2f * e / n; if (i % 2 == 0) b.Cylinder(V(x, 14.55f, 0.02f), V(x, 14.55f, -0.07f), 0.30f, A.Stone, 0.22f, 12); else foreach (float o in new[] { -0.24f, 0f, 0.24f }) b.Box(x + o - 0.08f, x + o + 0.08f, 14.16f, 14.92f, -0.07f, 0f, A.Stone, 0f, MeshBuilder.Skip.PosZ); }
                for (float x = -e + 0.12f; x < e - 0.1f; x += 0.36f) b.Box(x, x + 0.21f, 15.17f, 15.39f, -0.24f, -0.05f, A.Stone, 0f, MeshBuilder.Skip.PosZ | MeshBuilder.Skip.PosY); k.Plan();
            }
            // over it a wall with ribs over the columns and panels between them
            k.On(0, 0.3f); k.Wall(-e, e, 15.95f, 18.8f, null, 0f, A.Block, A.Block); k.Plan(); b.Box(-e, e, 15.95f, 19.19f, 0.4f, 4.4f, A.Stone, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.NegZ); k.Sweep(-e, e, 0.3f, 4.4f, A.Stone, Sides.Front | Sides.Back, ClassicKit.Coping.At(18.8f, 1.5f));
            if (!far) { k.On(0, 0.3f); foreach (float x in piers) for (int i = -3; i <= 3; i++) { if (!near && i % 2 != 0) continue; b.Box(x + i * 0.25f - 0.09f, x + i * 0.25f + 0.09f, 16.35f, 18.5f - 0.2f * Math.Abs(i), -0.16f, 0f, A.Stone, bev, MeshBuilder.Skip.PosZ); } foreach (float x in bays) if (MathF.Abs(x) > 5.3f) { Panel(k, x, 17.52f, 1.45f, 0.58f); if (near) b.Cylinder(V(x, 17.52f, 0f), V(x, 17.52f, -0.09f), 0.36f, A.Stone, 0.25f, 40); } }
            // the raised middle with the clock
            k.On(0, -0.15f); k.Wall(-5.2f, 5.2f, 16.0f, 20.35f, null, 0f, A.Block, A.Block); foreach (int g in new[] { 2, 3 }) { k.On(g, g == 2 ? 5.2f : -5.2f); float p = g == 2 ? -0.15f : -4.45f, q = g == 2 ? 4.45f : 0.15f; k.Wall(p, q, 16.0f, 20.35f, null, 0f, A.Block, A.Block); } k.On(1, 4.45f); k.Wall(-5.2f, 5.2f, 18.8f, 20.35f, null, 0f, A.Block, A.Block);
            k.Plan(); k.Sweep(-5.2f, 5.2f, -0.15f, 4.4f, A.Stone, fbr, ClassicKit.Cornice(20.2f, 0.62f)); b.Box(-4.4f, 4.4f, 20.6f, 21.6f, 0.1f, 4.2f, A.Stone, 0f, MeshBuilder.Skip.NegY); k.Sweep(-4.4f, 4.4f, 0.1f, 4.2f, A.Stone, fbr, ClassicKit.Coping.At(21.35f, 1f));
            k.On(0, -0.15f); k.Clock(0f, 18.35f, 1.5f); if (!far) for (int i = 0; i < 24; i++) { float a = i * MathF.PI / 12f; Vector3 d = V(MathF.Sin(a), MathF.Cos(a), 0f), o = V(0f, 18.35f, -0.05f); /* none runs into the cornice over it */ b.Beam(o + d * 1.66f, o + d * MathF.Min(i % 2 == 0 ? 2.25f : 2.02f, 1.86f / MathF.Max(0.1f, MathF.Abs(d.Y))), 0.13f, 0.14f, A.Bronze, 0.04f, 0.05f, V(0, 0, -1), chamfer: 0.015f); } if (!far) foreach (int g in new[] { -1, 1 }) for (int i = 0; i < 4; i++) b.Box(g * (4.75f - i * 0.42f) - 0.13f, g * (4.75f - i * 0.42f) + 0.13f, 16.3f, 19.95f - 0.35f * i, -0.17f, 0f, A.Stone, bev, MeshBuilder.Skip.PosZ);
        }

        static void Frame(MeshBuilder b, float x0, float x1, float z0, float z1, float w, float y0, float y1, Mat m)
        {
            const MeshBuilder.Skip s = MeshBuilder.Skip.PosY; b.Box(x0, x1, y0, y1, z0, z0 + w, m, 0f, s); b.Box(x0, x1, y0, y1, z1 - w, z1, m, 0f, s); b.Box(x0, x0 + w, y0, y1, z0 + w, z1 - w, m, 0f, s | MeshBuilder.Skip.NegZ | MeshBuilder.Skip.PosZ); b.Box(x1 - w, x1, y0, y1, z0 + w, z1 - w, m, 0f, s | MeshBuilder.Skip.NegZ | MeshBuilder.Skip.PosZ);
        }

        /// <summary>A raised frame on a wall.</summary>
        static void Panel(ClassicKit k, float x, float y, float hx, float hy, float w = 0.13f, float o = 0.07f, Mat m = A.Stone)
        {
            MeshBuilder b = k.B; const MeshBuilder.Skip s = MeshBuilder.Skip.PosZ; float v = k.Near ? 0.02f : 0f; b.Box(x - hx, x + hx, y + hy - w, y + hy, -o, 0f, m, v, s); b.Box(x - hx, x + hx, y - hy, y - hy + w, -o, 0f, m, v, s); b.Box(x - hx, x - hx + w, y - hy + w, y + hy - w, -o, 0f, m, v, s); b.Box(x + hx - w, x + hx, y - hy + w, y + hy - w, -o, 0f, m, v, s);
        }

        /// <summary>Doors of bronze and glass under a window, and the canopy before them; the middle ones stand open.</summary>
        static void Doors(ClassicKit k, float x, float z, float w = 4.3f, int n = 4, float top = 4.4f)
        {
            MeshBuilder b = k.B; bool near = k.Near; const float leaf = F + 2.75f; float a0 = x - w / 2f, d = w / n; int ribs = (int)MathF.Round(w * 2.8f);
            b.Box(a0, a0 + w, top - 0.55f, top, z - 0.2f, z + 0.2f, A.Bronze); if (near) for (int i = 0; i <= ribs; i++) b.Box(a0 + 0.02f + i * w / (ribs + 0.4f), a0 + 0.12f + i * w / (ribs + 0.4f), top - 0.45f, top - 0.1f, z - 0.26f, z + 0.26f, i % 3 == 0 ? A.Gold : A.Bronze);
            b.Box(a0, a0 + w, leaf, leaf + 0.18f, z - 0.16f, z + 0.16f, A.Bronze); b.Quad(V(a0, leaf + 0.18f, z), V(a0 + w, leaf + 0.18f, z), V(a0 + w, top - 0.55f, z), V(a0, top - 0.55f, z), V(0, 0, -1), Mat.Glass);
            for (int i = 0; i <= n; i++) { if (i == n / 2) continue; b.Box(a0 + i * d - 0.06f, a0 + i * d + 0.06f, F, leaf, z - 0.12f, z + 0.12f, A.Bronze); }
            for (int i = 0; i < n; i++)
            {
                bool open = i == n / 2 - 1 || i == n / 2; float hinge = i < n / 2 ? a0 + i * d + 0.06f : a0 + (i + 1) * d - 0.06f, to = i < n / 2 ? 1f : -1f, l = d - 0.12f;
                if (open) { b.Box(hinge, hinge + to * 0.05f, F + 0.02f, leaf - 0.02f, z + 0.05f, z + 0.05f + l, A.Bronze, 0f); continue; }
                float p = MathF.Min(hinge, hinge + to * l), q = p + l; b.Quad(V(p, F, z), V(q, F, z), V(q, leaf, z), V(p, leaf, z), V(0, 0, -1), Mat.Glass); b.Box(p, q, F, F + 0.34f, z - 0.04f, z + 0.04f, A.Bronze); b.Box(p, q, F + 1.05f, F + 1.13f, z - 0.06f, z + 0.06f, A.Gold);
            }
            b.Box(a0 + 0.25f, a0 + w - 0.25f, leaf + 0.02f, leaf + 0.16f, z - 1.7f, z - 0.1f, A.Bronze, near ? 0.02f : 0f); b.Quad(V(a0 + 0.4f, leaf + 0.015f, z - 1.55f), V(a0 + w - 0.4f, leaf + 0.015f, z - 1.55f), V(a0 + w - 0.4f, leaf + 0.015f, z - 0.3f), V(a0 + 0.4f, leaf + 0.015f, z - 0.3f), V(0, -1, 0), Mat.LedSoft);
        }

        /// <summary>One of the solid ends of the hall.</summary>
        static void End(ClassicKit k, ClassicForm c, int g, float e, float X1, float zb, float down, bool over = false)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float bev = near ? 0.03f : 0f, l = g > 0 ? e : -X1, r = g > 0 ? X1 : -e, cx = (l + r) / 2f; const float top = 15.35f, w = 3.0f;
            void Tall(float x, float wide, float lo, float hi, int rows, bool lit) { k.Window(x - wide / 2f, x + wide / 2f, lo, hi, 3, near ? 2 : 1, rows, false, lit, rows > 6 ? 2 : 0); k.Surround(x - wide / 2f, x + wide / 2f, lo, hi, true); }
            // front
            k.On(0, -1.6f); k.Wall(l, r, down, top, new[] { new Hole(cx - w / 2f, cx + w / 2f, 2.75f, 11.3f) }, 0.45f, A.Block, A.Stone); k.On(0, -1.6f + 0.42f); k.Window(cx - w / 2f, cx + w / 2f, 2.75f, 11.3f, 3, near ? 2 : 1, 9, false, g > 0, 2); k.On(0, -1.6f); k.Surround(cx - w / 2f, cx + w / 2f, 2.75f, 11.3f, true);
            if (!far) { foreach (int s in new[] { -1, 1 }) Sconce(k, cx + s * 3.45f, 4.0f); for (int i = 0; i < 5; i++) b.Box(cx - 1.55f + i * 0.7f, cx - 1.25f + i * 0.7f, 12.75f, 14.75f - 0.28f * Math.Abs(i - 2), -0.15f, 0f, A.Stone, bev, MeshBuilder.Skip.PosZ); }
            // towards the porch
            k.On(g > 0 ? 3 : 2, g * e); if (g > 0) k.Wall(-4.2f, 1.6f, F, top, null, 0f, A.Block, A.Block); else k.Wall(-1.6f, 4.2f, F, top, null, 0f, A.Block, A.Block);
            // the end: windows over the wing, or tall ones without it
            bool wing = c.Wings; float lo1 = wing ? 9.75f : 2.75f, hi1 = wing ? 14.1f : 11.3f, ww = wing ? 2.2f : 2.6f; int m = over ? Math.Max(1, (int)MathF.Round((zb - 1.4f) / 5.5f)) : 5; var at = new float[m]; for (int i = 0; i < m; i++) at[i] = (g > 0 ? 1f : -1f) * (over ? (zb - 1.6f) / 2f + (i - (m - 1) / 2f) * 5.5f : 3.4f + i * 5.5f); int to = g > 0 ? 2 : 3; float p = g > 0 ? -1.6f : -zb, q = g > 0 ? zb : 1.6f, zc = c.GateMid; bool gates = !over && c.Turn != 0 && g == c.GateEnd;
            if (gates && !wing) FaceOfEnd(k, g, X1, zb, zc, down, top); else { k.On(to, g * X1); if (gates) { float sz = g > 0 ? 1f : -1f; k.Wall(p, q, down, 8f, new[] { new Hole(sz * zc - PassRoom, sz * zc + PassRoom, down, 7.2f) }, 0f, A.Block, A.Block); } k.Wall(p, q, gates ? 8f : down, top, at.Select(u => new Hole(u - ww / 2f, u + ww / 2f, lo1, hi1)), 0.45f, A.Block, A.Stone); for (int i = 0; i < m; i++) { k.On(to, g * (X1 - 0.42f)); k.Window(at[i] - ww / 2f, at[i] + ww / 2f, lo1, hi1, 3, 1, wing ? 5 : 9, false, i % 3 == 1, wing ? 0 : 2); k.On(to, g * X1); k.Surround(at[i] - ww / 2f, at[i] + ww / 2f, lo1, hi1, true, 0.24f); } }
            k.On(1, zb); if (over) { k.Wall(-r, -l, down, top, new[] { new Hole(-cx - w / 2f, -cx + w / 2f, 2.75f, 11.3f) }, 0.45f, A.Block, A.Stone); k.On(1, zb - 0.42f); k.Window(-cx - w / 2f, -cx + w / 2f, 2.75f, 11.3f, 3, near ? 2 : 1, 9, false, g < 0, 2); k.On(1, zb); k.Surround(-cx - w / 2f, -cx + w / 2f, 2.75f, 11.3f, true); } else k.Wall(-r, -l, down, top, null, 0f, A.Block, A.Block);
            k.On(g > 0 ? 3 : 2, g * e); float from = over ? zb - 5.8f : Back - 0.1f; if (g > 0) k.Wall(-zb, -from, F, top, null, 0f, A.Block, A.Block); else k.Wall(from, zb, F, top, null, 0f, A.Block, A.Block);
            // foot, cornice, and two steps on the roof
            k.Plan(); Sides s0 = Sides.Front | Sides.Back | (g > 0 ? Sides.Right : Sides.Left); Moulding base_ = new Moulding(0.30f, down).Up(over ? F + 0.1f : 0.75f).Out(0.27f).Up(0.92f).Cavetto(0.02f, 1.25f).Out(0f); if (!gates) k.Sweep(l, r, -1.6f, zb, A.Stone, s0, base_); else if (wing) { k.Sweep(l, r, -1.6f, 4f, A.Stone, s0 & ~Sides.Back, base_); k.Sweep(l, r, 28.5f, zb, A.Stone, s0 & ~Sides.Front, base_); } else AroundGates(k, l, r, -1.6f, zb, zc, s0, base_); k.Sweep(l, r, -1.6f, zb, A.Stone, Sides.All, ClassicKit.Cornice(15.3f, 1.25f));
            if (near) { for (float x = l; x < r; x += 0.40f) b.Box(x, x + 0.22f, 15.42f, 15.57f, -1.82f, -1.6f, A.Stone, 0f, MeshBuilder.Skip.PosZ | MeshBuilder.Skip.PosY); for (float z = -1.6f; z < zb; z += 0.40f) b.Box(g > 0 ? r : l - 0.22f, g > 0 ? r + 0.22f : l, 15.42f, 15.57f, z, z + 0.22f, A.Stone, 0f, MeshBuilder.Skip.PosY); }
            b.Quad(V(l, 16.3f, -1.6f), V(r, 16.3f, -1.6f), V(r, 16.3f, zb), V(l, 16.3f, zb), V(0, 1, 0), Mat.Concrete);
            foreach (var (o, y0, y1) in new[] { (1.0f, 16.25f, 18.15f), (2.0f, 18.2f, 19.85f) })
            {
                float a = l + o, d = r - o, z0 = -1.6f + o, z1 = zb - o; k.On(0, z0); k.Wall(a, d, y0, y1, null, 0f, A.Block, A.Block); k.On(1, z1); k.Wall(-d, -a, y0, y1, null, 0f, A.Block, A.Block); k.On(2, d); k.Wall(z0, z1, y0, y1, null, 0f, A.Block, A.Block); k.On(3, a); k.Wall(-z1, -z0, y0, y1, null, 0f, A.Block, A.Block);
                k.Plan(); k.Sweep(a, d, z0, z1, A.Stone, Sides.All, ClassicKit.Coping.At(y1, 1.1f)); b.Quad(V(a - 0.1f, y1 + 0.28f, z0 - 0.1f), V(d + 0.1f, y1 + 0.28f, z0 - 0.1f), V(d + 0.1f, y1 + 0.28f, z1 + 0.1f), V(a - 0.1f, y1 + 0.28f, z1 + 0.1f), V(0, 1, 0), Mat.Concrete);
            }
        }

        /// <summary>A lamp on a wall: a tall box of glass behind bars of bronze.</summary>
        static void Sconce(ClassicKit k, float x, float y)
        {
            MeshBuilder b = k.B; b.Box(x - 0.24f, x + 0.24f, y, y + 1.9f, -0.42f, -0.08f, Mat.LedSoft); foreach (float h in new[] { y - 0.2f, y + 1.9f }) { b.Box(x - 0.34f, x + 0.34f, h, h + 0.12f, -0.52f, 0f, A.Bronze); b.Box(x - 0.26f, x + 0.26f, h - 0.1f, h + 0.22f, -0.43f, 0f, A.Bronze); }
            if (!k.Near) return; foreach (float o in new[] { -0.25f, -0.08f, 0.08f, 0.25f }) b.Box(x + o - 0.018f, x + o + 0.018f, y - 0.1f, y + 1.95f, -0.46f, -0.42f, A.Bronze, 0f, MeshBuilder.Skip.PosZ); foreach (int g in new[] { -1, 1 }) foreach (float o in new[] { -0.38f, -0.2f }) b.Box(x + g * 0.25f - 0.02f, x + g * 0.25f + 0.02f, y - 0.1f, y + 1.95f, o - 0.018f, o + 0.018f, A.Bronze);
        }

        /// <summary>A low wing beside the hall: windows between flat pilasters, a cornice and a parapet with panels.</summary>
        static void LowWing(ClassicKit k, int g, float from, float len, float down, float z0 = 3f, float z1 = 29f, ClassicForm c = null)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float l = g > 0 ? from : -from - len, r = g > 0 ? from + len : -from, step; int n = Math.Max(1, (int)MathF.Round((len - 1.2f) / 4.6f)); step = (len - 1.2f) / n; const int m = 5; float deep = (z1 - z0 - 1.2f) / m; int no = 0;
            void Row(int to, float off, float a, float d, int count, float st) => Storeys(k, to, off, a, d, count, st, down, ref no);
            bool gates = c != null && c.Turn != 0 && g == c.GateEnd; Row(0, z0, l, r, n, step); if (gates) EndWithGates(k, g, g > 0 ? r : l, c.GateMid, z0, z1, down, ref no); else Row(g > 0 ? 2 : 3, g > 0 ? r : l, g > 0 ? z0 : -z1, g > 0 ? z1 : -z0, m, deep); Row(1, z1, -r, -l, n, step);
            k.Plan(); Sides s = Sides.Front | Sides.Back | (g > 0 ? Sides.Right : Sides.Left); if (gates) AroundGates(k, l, r, z0, z1, c.GateMid, s, Foot(down)); else k.Sweep(l, r, z0, z1, A.Stone, s, Foot(down)); k.Sweep(l, r, z0, z1, A.Stone, s, new Moulding(0.02f, 7.0f).Out(0.10f).Up(7.12f).Out(0.12f).Up(7.27f).Ovolo(0.17f, 7.34f).Out(0.04f).Up(7.45f)); k.Sweep(l, r, z0, z1, A.Stone, s, ClassicKit.Cornice(7.45f, 0.95f));
            float a0 = g > 0 ? l : l + 0.3f, a1 = g > 0 ? r - 0.3f : r; float y = 8.2f, y9 = 9.1f, yr = 8.24f; b.Box(a0, a1, y, y9, z0 + 0.3f, z0 + 0.6f, A.Stone); b.Box(a0, a1, y, y9, z1 - 0.6f, z1 - 0.3f, A.Stone); b.Box(g > 0 ? a1 - 0.3f : a0, g > 0 ? a1 : a0 + 0.3f, y, y9, z0 + 0.6f, z1 - 0.6f, A.Stone); k.Sweep(a0, a1, z0 + 0.3f, z1 - 0.3f, A.Stone, s, ClassicKit.Coping.At(9.05f, 0.8f));
            if (gates) { RoofWithLight(k, c, l, r, z0, z1, g); return; }
            b.Quad(V(l, yr, z0), V(r, yr, z0), V(r, yr, z1), V(l, yr, z1), V(0, 1, 0), Mat.Concrete); k.Skylight(false, (l + r) / 2f, z0 + 5f, z1 - 7f, yr, 1.5f, 1.1f, true);
        }

        /// <summary>The openings of the wall towards the trains: the gates, and windows over them from "Upper" on.</summary>
        const float Upper = 6.9f;
        static IEnumerable<Hole> Openings(ClassicKit k, float[] bays) => bays.SelectMany(x => new[] { new Hole(x - 2.15f, x + 2.15f, Sill(k, x), 4.7f), new Hole(x - 2.15f, x + 2.15f, Upper, 12.3f) });
        /// <summary>Where the opening of a bay in that wall begins: at the floor where one goes through.</summary>
        static float Sill(ClassicKit k, float x) => k.Gated == null || k.Gated(x) ? F : F + 1.35f;

        /// <summary>The wall towards the tracks: the gates below, windows over them.</summary>
        static void Rear(ClassicKit k, ClassicForm c, float e, float down)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float[] bays = BaysOf(c); const float gate = 4.7f, upper = Upper; var holes = Openings(k, bays).ToArray();
            k.On(1, Back); k.Wall(-e - 0.1f, e + 0.1f, F, 13.4f, holes, Back - Z1, A.Block, A.Stone); foreach (float x in bays) k.Surround(x - 2.15f, x + 2.15f, upper, 12.3f, true, 0.26f); foreach (float x in bays) { k.On(1, 29.1f); k.Window(x - 2.15f, x + 2.15f, upper, 12.3f, 3, near ? 2 : 1, 6, true, true); }
            foreach (float x in bays) if (Sill(k, x) > F) { k.On(1, 29.1f); k.Window(-x - 2.15f, -x + 2.15f, Sill(k, x), 4.7f, 3, near ? 2 : 1, 4, true, true); k.On(1, Back); k.Surround(-x - 2.15f, -x + 2.15f, Sill(k, x), 4.7f, true, 0.2f); }
            if (far) { k.On(1, 29.2f); foreach (float x in bays) if (Sill(k, x) <= F) b.Quad(V(x - 2.15f, F, 0), V(x + 2.15f, F, 0), V(x + 2.15f, gate, 0), V(x - 2.15f, gate, 0), V(0, 0, -1), Mat.PaneLit); }
            else { k.On(1, Back); foreach (float x in Piers(c)) { b.Box(x - 0.5f, x + 0.5f, F, 13.3f, -0.14f, 0f, A.Stone, near ? 0.02f : 0f, MeshBuilder.Skip.PosZ); if (near) for (int i = 0; i < 3; i++) b.Box(x - 0.36f + i * 0.27f, x - 0.18f + i * 0.27f, 7.2f, 12.9f, -0.2f, -0.14f, A.Stone, 0.03f, MeshBuilder.Skip.PosZ); } }
            RearTop(k, e); if (c.Turn == 0) return;
            // nothing stands before it: a foot, and what the solid ends leave open beside that
            k.Plan(); k.Sweep(-e, e, Back - 0.5f, Back, A.Stone, Sides.Back, Foot(down)); foreach (int g in new[] { -1, 1 }) { k.On(g > 0 ? 3 : 2, g * e); if (g > 0) k.Wall(-30.4f, -Back, down, F, null, 0f, A.Block, A.Block); else k.Wall(Back, 30.4f, down, F, null, 0f, A.Block, A.Block); }
        }

        /// <summary>What is over that wall: a beam, a cornice and the back of the parapet.</summary>
        static void RearTop(ClassicKit k, float e)
        {
            MeshBuilder b = k.B;
            k.Plan(); b.Box(-e, e, 13.3f, 19.06f, 28.7f, Back - 0.05f, A.Stone, 0f, MeshBuilder.Skip.NegY); k.Sweep(-e, e, 28.7f, Back, A.Stone, Sides.Back, new Moulding(0f, 13.3f).Out(0.06f).Up(13.6f).Out(0.09f).Up(13.95f).Ovolo(0.18f, 14.08f).Out(0.03f).Up(15.0f)); k.Sweep(-e, e, 28.7f, Back, A.Stone, Sides.Back, ClassicKit.Cornice(15.0f, 1.2f)); k.On(1, Back - 0.02f); k.Wall(-e, e, 15.95f, 18.85f, null, 0f, A.Block, A.Block); k.Plan(); k.Sweep(-e, e, 28.7f, 29.58f, A.Stone, Sides.Front | Sides.Back, ClassicKit.Coping.At(18.8f, 1f));
        }

        // ---------------------------------------------------------------- the hall

        /// <summary>The rooms inside: nothing of it is there from far away.</summary>
        /// <param name="gates">The number over each gate; 0 = none.</param>
        public static void Room(ClassicKit k, ClassicForm c, Func<int, int> gates)
        {
            if (k.Far) return; if (c.Grand) { GrandRoom(k, c, gates); return; } MeshBuilder b = k.B; bool near = k.Near; float S = (c.Bays - 7) * 3.1f, X = 25f + S; float[] bays = BaysOf(c), piers = Piers(c); k.Plan();
            // floor: light marble (from the face of the wall on: before it is the porch, and two floors in one place flicker), a dark border, a figure in every bay
            b.UVOrigin = new Vector2(-3.1f, Mid - 3.1f); b.Quad(V(-X, F, Z0 - 0.9f), V(X, F, Z0 - 0.9f), V(X, F, Back), V(-X, F, Back), V(0, 1, 0), A.Marble);
            void Ring(float x0, float x1, float z0, float z1, float w, float y) { k.Flat(x0, x1, z0, z0 + w, y, A.DarkMarble); k.Flat(x0, x1, z1 - w, z1, y, A.DarkMarble); k.Flat(x0, x0 + w, z0 + w, z1 - w, y, A.DarkMarble); k.Flat(x1 - w, x1, z0 + w, z1 - w, y, A.DarkMarble); }
            const float up = F + 0.006f; Ring(-X + 0.9f, X - 0.9f, Z0 + 0.9f, Z1 - 0.9f, 0.55f, up); if (near) Ring(-X + 1.75f, X - 1.75f, Z0 + 1.75f, Z1 - 1.75f, 0.12f, up);
            foreach (float x in bays) foreach (float z in new[] { Mid - 6.15f, Mid, Mid + 6.15f })
            {
                Ring(x - 2.55f, x + 2.55f, z - 2.55f, z + 2.55f, 0.2f, up); Vector3 n = V(0, 1, 0); Vector3 P(int q, float d) => V(x + (q % 4 == 0 ? -d : q % 4 == 2 ? d : 0f), up, z + (q % 4 == 1 ? -d : q % 4 == 3 ? d : 0f)); for (int q = 0; q < 4; q++) k.Strip(P(q, 1.55f), P(q + 1, 1.55f), P(q + 1, 1.2f), P(q, 1.2f), n, A.DarkMarble, q * 1.7f, 0f, 0.32f);
                float s = 0.62f; b.Quad(V(x - s, up, z), V(x, up, z - s), V(x + s, up, z), V(x, up, z + s), n, n, n, n, A.In(A.DarkMarble, 0.1f, 0f), A.In(A.DarkMarble, 0.24f, 0f), A.In(A.DarkMarble, 0.24f, 1f), A.In(A.DarkMarble, 0.1f, 1f), A.Art);
            }

            // the long walls: openings where the windows and gates are, pilasters between them
            var tall = bays.Select(x => new Hole(x - 2.15f, x + 2.15f, F, 12.3f)); var two = Openings(k, bays);
            k.On(1, Z0); k.Wall(-X, X, F, 16f, tall, 0f, A.Travertine, A.Travertine); k.On(0, Z1); k.Wall(-X, X, F, 16f, two, 0f, A.Travertine, A.Travertine);
            foreach (int to in new[] { 1, 0 })
            {
                float off = to == 1 ? Z0 : Z1; k.On(to, off); foreach (float x in piers.Append(-21.7f - S).Append(21.7f + S)) Pilaster(k, x);
                float at = -X; foreach (float x in bays.Select(q => q - 2.15f).Append(X)) { if (x - at > 0.1f) { k.Solid(at + 0.008f, x - 0.008f, F, 0.75f, -0.14f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); k.Solid(at + 0.008f, x - 0.008f, 0.75f, 1.35f, -0.10f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); b.Box(at, x, 1.35f, 1.45f, -0.15f, 0f, A.Travertine, near ? 0.02f : 0f, MeshBuilder.Skip.PosZ); } at = x + 4.3f; }
                Crown(k, X, near);
            }
            foreach (int g in new[] { -1, 1 }) if (c.Turn != 0 && g == c.GateEnd) ShortWithPassage(k, c, g, X, near); else Short(k, g, X, Mid, (Z1 - Z0) / 2f, near);
            Ceil(k, X); foreach (float x in bays.Where((_, i) => i % 2 == 0)) foreach (float z in new[] { Z0 + 5.7f, Z1 - 5.7f }) Lantern(k, x, z);
            // so that the ceiling is not lost in the dark at night
            foreach (float x in bays.Where((_, i) => i % 2 == 1)) k.B.Lamp(V(x, 11f, Mid), -1.2f);
            for (int i = 0; i < bays.Length; i++) if (Sill(k, bays[i]) <= F) GateOf(k, bays[i], gates(i)); else { k.On(0, Z1); k.Surround(bays[i] - 2.15f, bays[i] + 2.15f, Sill(k, bays[i]) + (c.Turn != 0 ? 0.012f : 0f) /* above the sill of the wall */, 4.7f, true, 0.24f, A.Travertine); }
            Furnish(k, c, X, bays, piers); if (c.Turn != 0) Passage(k, c, X, !k.Open, c.GateEnd);
        }

        /// <summary>A short end of the hall, 2h wide round mid.</summary>
        /// <param name="rows">The rows of columns that end at this wall, in the frame of the plan; null = there are none, and the hall is one room.</param>
        static void Short(ClassicKit k, int g, float X, float mid, float h, bool near, float[] rows = null)
        {
            MeshBuilder b = k.B;
            // the short ends: a clock, a panelled door, reliefs of the sun
            k.On(g > 0 ? 3 : 2, g * X, 0f); b.X = Matrix4x4.CreateTranslation(g > 0 ? -mid : mid, 0f, 0f) * b.X; b.UVOrigin = new Vector2(0f, F); k.Wall(-h, h, F, 16f, null, 0f, A.Travertine, A.Travertine); Crown(k, h, near);
            k.Solid(-h, h, F, 0.75f, -0.14f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); k.Solid(-h, h, 0.75f, 1.35f, -0.10f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); b.Box(-h, h, 1.35f, 1.45f, -0.15f, 0f, A.Travertine, 0f, MeshBuilder.Skip.PosZ); if (rows == null) foreach (int s in new[] { -1, 1 }) Pilaster(k, s * 5.4f); else foreach (float z in rows) Pilaster(k, g > 0 ? mid - z : z - mid);
            // where rows of columns end: all of this in the nave nearest to the middle, and a sun in each of the others
            if (rows != null)
            {
                var naves = new List<(float M, float Half)>(); float at = -h; foreach (float z in rows.Select(z => g > 0 ? mid - z : z - mid).Append(h).OrderBy(z => z)) { naves.Add(((at + z) / 2f, (z - at) / 2f)); at = z; } float door = naves.OrderBy(n => MathF.Abs(n.M) + (n.M < 0f ? 0.01f : 0f)).First().M;
                foreach (var (m, _) in naves) if (m != door) { k.Cell(V(m, 5.0f, -0.03f), 3.4f, 3.4f, V(0, 0, -1), A.Sun); Panel(k, m, 6.7f, 1.84f, 1.84f, 0.16f, 0.12f, A.Bronze); } b.X = Matrix4x4.CreateTranslation(door, 0f, 0f) * b.X;
            }
            b.Box(-2.0f, 2.0f, F, 4.6f, -0.22f, 0f, A.Bronze, near ? 0.04f : 0f, MeshBuilder.Skip.PosZ); k.Solid(-1.6f, 1.6f, F, 3.4f, -0.27f, -0.2f, A.Wood, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); if (near) for (int i = 0; i < 4; i++) { float x = -1.2f + i * 0.8f; Panel(b, x, 1.2f, 0.32f, 0.55f, -0.27f, A.Walnut); Panel(b, x, 2.6f, 0.32f, 0.7f, -0.27f, A.Walnut); }
            k.Cell(V(0f, 3.55f, -0.235f), 3.2f, 0.8f, V(0, 0, -1), g > 0 ? A.Cafe : A.Tickets); b.X = Matrix4x4.CreateTranslation(0f, 0f, -0.05f) * b.X; k.Clock(0f, 9.4f, 1.25f); if (near) for (int i = 0; i < 24; i++) { float a = i * MathF.PI / 12f; Vector3 d = V(MathF.Sin(a), MathF.Cos(a), 0f), o = V(0f, 9.4f, -0.03f); b.Beam(o + d * 1.40f, o + d * (i % 2 == 0 ? 1.88f : 1.69f), 0.10f, 0.11f, A.Gold, 0.03f, 0.04f, V(0, 0, -1), chamfer: 0.012f); }
            if (rows == null) foreach (int s in new[] { -1, 1 }) { k.Cell(V(s * 8.4f, 5.4f, -0.03f), 2.6f, 2.6f, V(0, 0, -1), A.Sun); Panel(k, s * 8.4f, 6.7f, 1.42f, 1.42f, 0.14f, 0.10f, A.Bronze); }
        }

        static void Panel(MeshBuilder b, float x, float y, float hx, float hy, float z, Mat m) { const float w = 0.05f; b.Box(x - hx, x + hx, y + hy - w, y + hy, z - 0.03f, z, m, 0f, MeshBuilder.Skip.PosZ); b.Box(x - hx, x + hx, y - hy, y - hy + w, z - 0.03f, z, m, 0f, MeshBuilder.Skip.PosZ); b.Box(x - hx, x - hx + w, y - hy, y + hy, z - 0.03f, z, m, 0f, MeshBuilder.Skip.PosZ); b.Box(x + hx - w, x + hx, y - hy, y + hy, z - 0.03f, z, m, 0f, MeshBuilder.Skip.PosZ); }

        /// <summary>A flat column on a wall inside, with ribs and a gilded head.</summary>
        static void Pilaster(ClassicKit k, float x)
        {
            MeshBuilder b = k.B; bool near = k.Near; const MeshBuilder.Skip s = MeshBuilder.Skip.PosZ; k.Solid(x - 0.78f, x + 0.78f, F, 1.35f, -0.42f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | s); b.Box(x - 0.80f, x + 0.80f, 1.35f, 1.55f, -0.45f, 0f, A.Travertine, near ? 0.03f : 0f, s); b.Box(x - 0.68f, x + 0.68f, 1.55f, 12.1f, -0.24f, 0f, A.Travertine, 0f, s); if (!near) { b.Box(x - 0.75f, x + 0.75f, 12.1f, 13.3f, -0.4f, 0f, A.Travertine, 0f, s); return; }
            for (int i = 0; i < 5; i++) { float a = x - 0.66f + i * 0.268f; b.Box(a, a + 0.20f, 1.6f, 11.9f, -0.32f, -0.24f, A.Travertine, 0.045f, s); }
            for (int i = -2; i <= 2; i++) { float q = i * 0.27f; b.Extrude(new[] { new Vector2(0f, 11.7f), new Vector2(-0.36f, 11.7f), new Vector2(-0.40f, 12.3f), new Vector2(-0.52f, 12.75f - 0.08f * Math.Abs(i)), new Vector2(-0.46f, 12.95f), new Vector2(0f, 12.95f) }, x + q - 0.09f, x + q + 0.09f, true, i % 2 == 0 ? A.Gold : A.Travertine); }
            b.Box(x - 0.78f, x + 0.78f, 12.95f, 13.3f, -0.5f, 0f, A.Travertine, 0.03f, s);
        }

        /// <summary>What goes round the hall under the ceiling, on the wall of the frame.</summary>
        static void Crown(ClassicKit k, float half, bool near)
        {
            MeshBuilder b = k.B; const MeshBuilder.Skip s = MeshBuilder.Skip.PosZ; b.Box(-half, half, 13.3f, 14.1f, -0.5f, 0f, A.Travertine, 0f, s); b.Box(-half, half, 14.1f, 14.2f, -0.60f, 0f, A.Gold, 0f, s); Vector3 n = V(0, 0, -1); k.Strip(V(-half, 14.2f, -0.52f), V(half, 14.2f, -0.52f), V(half, 15.0f, -0.52f), V(-half, 15.0f, -0.52f), n, A.Frieze, -half);
            b.Box(-half, half, 15.0f, 15.15f, -0.75f, 0f, A.Cream, 0f, s); b.Box(-half, half, 15.15f, 15.45f, -1.05f, 0f, A.Cream, near ? 0.05f : 0f, s); if (near) b.Box(-half, half, 15.45f, 15.55f, -1.12f, -0.95f, A.Gold);
            // behind it light, on a hollow that leads up to the ceiling
            b.Quad(V(-half + 1f, 15.47f, -0.8f), V(half - 1f, 15.47f, -0.8f), V(half - 1f, 15.47f, -0.45f), V(-half + 1f, 15.47f, -0.45f), V(0, 1, 0), Mat.LedSoft); int m = near ? 6 : 2; Vector2 Q(int i) { float a = i * MathF.PI / 2f / m; return new Vector2(-0.3f - 0.75f * (1f - MathF.Cos(a)), 15.5f + 1.5f * MathF.Sin(a)); }
            for (int i = 0; i < m; i++) { Vector2 p = Q(i), q = Q(i + 1); b.Quad(V(-half, p.Y, p.X), V(half, p.Y, p.X), V(half, q.Y, q.X), V(-half, q.Y, q.X), Vector3.Normalize(V(0f, q.X - p.X, -(q.Y - p.Y))), A.Cream); }
        }

        /// <summary>The ceiling: deep coffers, each a sun on red under two steps of cream and gold. lit: glass in place of the suns, through which light comes.</summary>
        static void Ceil(ClassicKit k, float X, float Z0 = ClassicHall.Z0, float Z1 = ClassicHall.Z1, bool lit = false)
        {
            MeshBuilder b = k.B; k.Plan(); float x0 = -X + 0.95f, z0 = Z0 + 0.95f, wide = 2f * (X - 0.95f), deep = Z1 - Z0 - 1.9f; int nx = (int)MathF.Round(wide / 3.0f), nz = Math.Max(3, (int)MathF.Round(deep / 3.1f)); float cw = wide / nx, cd = deep / nz; Vector3 dn = V(0, -1, 0);
            void Sun(float a, float c, float e, float f, float y) { if (lit) { b.Quad(V(a, y, e), V(c, y, e), V(c, y, f), V(a, y, f), dn, Mat.LedSoft); return; } b.Quad(V(a, y, e), V(c, y, e), V(c, y, f), V(a, y, f), dn, dn, dn, dn, A.In(A.Coffer, 0, 0), A.In(A.Coffer, 1, 0), A.In(A.Coffer, 1, 1), A.In(A.Coffer, 0, 1), A.Art); }
            if (!k.Near) { for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) { float a = x0 + i * cw, e = z0 + j * cd; Sun(a + 0.45f, a + cw - 0.45f, e + 0.45f, e + cd - 0.45f, Ceiling + 0.02f); } b.Quad(V(-X, Ceiling + 0.05f, Z0), V(X, Ceiling + 0.05f, Z0), V(X, Ceiling + 0.05f, Z1), V(-X, Ceiling + 0.05f, Z1), dn, A.Cream); return; }
            // beams both ways, once each, and inside every field two rings that step up
            for (int i = 0; i <= nx; i++) { float x = x0 + i * cw; b.Box(x - 0.24f, x + 0.24f, Ceiling, Ceiling + 0.36f, z0, z0 + deep, A.Cream, 0f, MeshBuilder.Skip.PosY); } for (int j = 0; j <= nz; j++) { float z = z0 + j * cd; for (int i = 0; i < nx; i++) b.Box(x0 + i * cw + 0.24f, x0 + (i + 1) * cw - 0.24f, Ceiling, Ceiling + 0.36f, z - 0.24f, z + 0.24f, A.Cream, 0f, MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegX | MeshBuilder.Skip.PosX); }
            void Step(float a, float c, float e, float f, float w, float y0, float y1, Mat m)
            {
                float a1 = a + w, c1 = c - w, e1 = e + w, f1 = f - w; b.Quad(V(a, y0, e), V(c, y0, e), V(c1, y0, e1), V(a1, y0, e1), dn, m); b.Quad(V(a, y0, f), V(c, y0, f), V(c1, y0, f1), V(a1, y0, f1), dn, m); b.Quad(V(a, y0, e), V(a, y0, f), V(a1, y0, f1), V(a1, y0, e1), dn, m); b.Quad(V(c, y0, e), V(c, y0, f), V(c1, y0, f1), V(c1, y0, e1), dn, m);
                b.Quad(V(a1, y0, e1), V(c1, y0, e1), V(c1, y1, e1), V(a1, y1, e1), V(0, 0, 1), m); b.Quad(V(a1, y0, f1), V(c1, y0, f1), V(c1, y1, f1), V(a1, y1, f1), V(0, 0, -1), m); b.Quad(V(a1, y0, e1), V(a1, y0, f1), V(a1, y1, f1), V(a1, y1, e1), V(1, 0, 0), m); b.Quad(V(c1, y0, e1), V(c1, y0, f1), V(c1, y1, f1), V(c1, y1, e1), V(-1, 0, 0), m);
            }
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                float a = x0 + i * cw + 0.24f, c = a + cw - 0.48f, e = z0 + j * cd + 0.24f, f = e + cd - 0.48f, y = Ceiling;
                Step(a, c, e, f, 0.06f, y + 0.30f, y + 0.36f, A.Gold); Step(a + 0.06f, c - 0.06f, e + 0.06f, f - 0.06f, 0.20f, y + 0.36f, y + 0.68f, A.Cream); Step(a + 0.26f, c - 0.26f, e + 0.26f, f - 0.26f, 0.06f, y + 0.62f, y + 0.68f, A.Gold); Step(a + 0.32f, c - 0.32f, e + 0.32f, f - 0.32f, 0.14f, y + 0.68f, y + 1.0f, A.Teal);
                Sun(a + 0.46f, c - 0.46f, e + 0.46f, f - 0.46f, y + 1.0f); if (lit) { foreach (float o in new[] { 1f / 3f, 2f / 3f }) { float u = a + 0.46f + (c - a - 0.92f) * o, w = e + 0.46f + (f - e - 0.92f) * o; b.Box(u - 0.035f, u + 0.035f, y + 0.93f, y + 0.99f, e + 0.46f, f - 0.46f, A.Bronze, 0f, MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegZ | MeshBuilder.Skip.PosZ); b.Box(a + 0.46f, c - 0.46f, y + 0.935f, y + 0.985f, w - 0.035f, w + 0.035f, A.Bronze, 0f, MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegX | MeshBuilder.Skip.PosX); } } else b.Sphere(V((a + c) / 2f, y + 0.97f, (e + f) / 2f), 0.14f, A.Gold, 8, 4, V(1f, 0.6f, 1f));
            }
        }

        /// <summary>A tall lantern of glass and bronze on a long rod.</summary>
        static void Lantern(ClassicKit k, float x, float z, float power = 2.6f, float ceiling = Ceiling + 0.4f)
        {
            MeshBuilder b = k.B; k.Plan(); const float y = 7.4f, h = 2.7f, r = 0.52f; b.Cylinder(V(x, y + h + 0.5f, z), V(x, ceiling, z), 0.03f, A.Bronze, -1, 6, false); b.Cylinder(V(x, y, z), V(x, y + h, z), r, Mat.LedSoft, -1, 8, false); b.Cylinder(V(x, y - 0.55f, z), V(x, y - 0.05f, z), r * 0.55f, Mat.LedSoft, r * 0.68f, 8);
            foreach (var (a, c, r0, r1) in new[] { (y - 0.62f, y - 0.55f, 0.20f, 0.36f), (y - 0.10f, y, 0.62f, 0.62f), (y + h, y + h + 0.12f, 0.62f, 0.62f), (y + h + 0.12f, y + h + 0.5f, 0.46f, 0.10f) }) b.Cylinder(V(x, a, z), V(x, c, z), r0, A.Bronze, r1, 8); if (k.Near) { foreach (float v in new[] { y + 0.85f, y + 1.8f }) b.Cylinder(V(x, v, z), V(x, v + 0.07f, z), 0.56f, A.Gold, -1, 8); for (int i = 0; i < 8; i++) { float a = i * MathF.PI / 4f; Vector3 d = V(MathF.Cos(a), 0, MathF.Sin(a)) * 0.545f; b.Beam(V(x, y, z) + d, V(x, y + h, z) + d, 0.05f, 0.05f, A.Bronze, caps: false, chamfer: 0f); } }
            b.Lamp(V(x, y - 0.7f, z), power, true);
        }

        /// <summary>The way through the wall to the trains: a frame of bronze with its number, and the machines behind it.</summary>
        static void GateOf(ClassicKit k, float x, int number, float wall = Z1, float w = 2.15f, int machines = 4, float every = 1.05f, float beyond = 1.2f, int to = 0, float zc = 0f)
        {
            MeshBuilder b = k.B; bool near = k.Near; k.On(to, wall, to == 0 ? x : to == 3 ? zc - x : zc + x); float v = near ? 0.03f : 0f, o = w + 0.15f, sun = w * 0.6744f; b.Box(-w - 0.3f, w + 0.3f, 4.7f, 5.0f, -0.32f, 0.05f, A.Bronze, v); foreach (int g in new[] { -1, 1 }) { b.Box(g * o - 0.15f, g * o + 0.15f, F, 4.7f, -0.26f, 0.05f, A.Bronze, v); k.Cell(V(g * sun, 5.12f, -0.03f), 1.3f, 1.3f, V(0, 0, -1), A.Sun); Panel(k, g * sun, 5.77f, 0.74f, 0.74f, 0.09f, 0.08f, A.Bronze); }
            b.Box(-0.62f, 0.62f, 5.0f, 6.0f, -0.28f, 0f, A.Bronze, v, MeshBuilder.Skip.PosZ); if (number > 0 && number < 9) k.Cell(V(0f, 5.08f, -0.285f), 0.84f, 0.84f, V(0, 0, -1), A.Numbers, (number - 1) / 8f + 0.004f, number / 8f - 0.004f); if (near) for (int i = 0; i < 5; i++) b.Box(-0.52f + i * 0.22f, -0.36f + i * 0.22f, 6.0f, 6.30f - 0.05f * Math.Abs(i - 2), -0.22f, 0f, A.Gold, 0.02f, MeshBuilder.Skip.PosZ);
            for (int i = 0; i < machines; i++) { float q = (i - (machines - 1) / 2f) * every; b.Box(q - 0.13f, q + 0.13f, F, F + 0.98f, beyond, beyond + 1.5f, A.Bronze, v); b.Box(q - 0.14f, q + 0.14f, F + 0.98f, F + 1.03f, beyond, beyond + 1.5f, A.Gold, 0f); }
        }

        static void Furnish(ClassicKit k, ClassicForm c, float X, float[] bays, float[] piers)
        {
            MeshBuilder b = k.B; bool near = k.Near; k.Plan(); float v = near ? 0.03f : 0f;
            // in the middle a round desk with a clock on a post
            Desk(k, 0f, Mid);
            // two rows of benches back to back, on one side only: a hall, not a waiting room
            foreach (float x in Pick(bays, c, 1)) Benches(k, x, Mid);
            foreach (float x in Pick(bays, c, 2)) Cafe(k, x, Mid);
            // screens on the pilasters beside the gates, boards of departures over the hall
            for (int i = 0; i < piers.Length; i++) { k.On(0, Z1, piers[i]); int n = i % 4; b.Box(-0.52f, 0.52f, 1.75f, 3.85f, -0.52f, -0.30f, A.Bronze, v); k.Cell(V(0f, 1.82f, -0.525f), 0.92f, 1.96f, V(0, 0, -1), A.Screens, n / 4f + 0.002f, (n + 1) / 4f - 0.002f); }
            foreach (float x in Pick(bays, c, 2).Append(-Pick(bays, c, 2)[0]).Distinct())
            {
                k.Plan(); b.Box(x - 2.0f, x + 2.0f, 6.9f, 9.0f, 25.9f, 26.15f, A.Bronze, v); k.Cell(V(x, 7.0f, 25.895f), 3.8f, 1.9f, V(0, 0, -1), A.Led); foreach (int g in new[] { -1, 1 }) b.Cylinder(V(x + g * 1.6f, 9.0f, 26.02f), V(x + g * 1.6f, Ceiling + 0.2f, 26.02f), 0.02f, A.Bronze, -1, 5, false); k.Cell(V(x, 7.0f, 26.155f), 3.8f, 1.9f, V(0, 0, 1), A.Board);
            }
        }

        /// <summary>A round desk with a clock on a post.</summary>
        static void Desk(ClassicKit k, float x, float z)
        {
            MeshBuilder b = k.B; bool near = k.Near; k.Plan(); float v = near ? 0.03f : 0f;
            for (int i = 0; i < 8; i++) { Matrix4x4 was = b.X; b.X = Matrix4x4.CreateRotationY(i * MathF.PI / 4f) * Matrix4x4.CreateTranslation(x, 0f, z) * was; const float r = 1.85f, h = 0.767f; k.Solid(-h, h, F, F + 0.18f, -r - 0.04f, -r + 0.12f, A.DarkMarble); k.Solid(-h, h, F + 0.18f, F + 1.02f, -r, -r + 0.12f, A.Wood); b.Box(-h - 0.03f, h + 0.03f, F + 1.02f, F + 1.08f, -r - 0.10f, -r + 0.32f, A.Bronze); b.X = was; }
            k.Solid(x - 0.45f, x + 0.45f, F, F + 2.3f, z - 0.45f, z + 0.45f, A.Wood); b.Box(x - 0.55f, x + 0.55f, F + 2.3f, F + 2.42f, z - 0.55f, z + 0.55f, A.Bronze, v); b.Cylinder(V(x, F + 2.42f, z), V(x, F + 3.0f, z), 0.10f, A.Gold, 0.07f, 10); b.Box(x - 0.42f, x + 0.42f, F + 3.0f, F + 3.84f, z - 0.24f, z + 0.24f, A.Bronze, v); foreach (int g in new[] { 0, 1 }) { k.On(g, g == 0 ? z - 0.26f : z + 0.26f); k.Clock(g == 0 ? x : -x, F + 3.42f, 0.33f); } k.Plan();
        }

        /// <summary>Two benches back to back.</summary>
        static void Benches(ClassicKit k, float x, float mid)
        {
            MeshBuilder b = k.B; bool near = k.Near; k.Plan();
            foreach (int g in new[] { -1, 1 })
            {
                float z = mid + g * 0.02f; void Z(float x0, float x1, float y0, float y1, float o0, float o1, Mat m, float q) => b.Box(x0, x1, F + y0, F + y1, MathF.Min(z + g * o0, z + g * o1), MathF.Max(z + g * o0, z + g * o1), m, near ? q : 0f); Z(x - 1.9f, x + 1.9f, 0.10f, 0.40f, 0f, 0.62f, A.Walnut, 0.02f); Z(x - 1.9f, x + 1.9f, 0.40f, 0.47f, 0.02f, 0.66f, A.Leather, 0.03f); Z(x - 1.9f, x + 1.9f, 0.47f, 1.12f, 0f, 0.09f, A.Leather, 0.03f); foreach (float q in new[] { -1.95f, 1.85f }) k.Solid(x + q, x + q + 0.10f, F, F + 1.22f, MathF.Min(z, z + g * 0.70f), MathF.Max(z, z + g * 0.70f), A.Wood);
            }
        }

        /// <summary>A cafe with a few tables.</summary>
        static void Cafe(ClassicKit k, float x, float mid)
        {
            MeshBuilder b = k.B; bool near = k.Near; k.Plan(); float v = near ? 0.03f : 0f;
            foreach (int g in new[] { -1, 1 }) { k.Solid(x - 2.6f, x + 2.6f, F, F + 0.9f, mid + g * 2.4f - 0.09f, mid + g * 2.4f + 0.09f, A.Wood); b.Box(x - 2.65f, x + 2.65f, F + 0.9f, F + 0.96f, mid + g * 2.4f - 0.14f, mid + g * 2.4f + 0.14f, A.Bronze, 0f); }
            k.Solid(x - 0.9f, x + 0.9f, F, F + 1.06f, mid - 0.7f, mid + 0.7f, A.Wood); b.Box(x - 0.98f, x + 0.98f, F + 1.06f, F + 1.12f, mid - 0.78f, mid + 0.78f, A.Stone, 0f); foreach (float q in new[] { -0.85f, 0.85f }) foreach (float w in new[] { -0.65f, 0.65f }) b.Box(x + q - 0.03f, x + q + 0.03f, F + 1.1f, F + 2.5f, mid + w - 0.03f, mid + w + 0.03f, A.Bronze); b.Box(x - 1.05f, x + 1.05f, F + 2.5f, F + 2.95f, mid - 0.85f, mid + 0.85f, A.Bronze, v); foreach (int g in new[] { -1, 1 }) k.Cell(V(x, F + 2.52f, mid + g * 0.855f), 1.64f, 0.41f, V(0, 0, g), A.Cafe); b.Lamp(V(x, F + 2.45f, mid), 0.7f);
            if (near) foreach (int g in new[] { -1, 1 }) foreach (float q in new[] { -1.9f, 1.9f }) { float z = mid + g * 1.55f; b.Cylinder(V(x + q, F, z), V(x + q, F + 0.72f, z), 0.04f, A.Bronze, -1, 6); b.Cylinder(V(x + q, F + 0.72f, z), V(x + q, F + 0.76f, z), 0.36f, A.Stone, -1, 14); foreach (int s in new[] { -1, 1 }) { b.Box(x + q + s * 0.62f - 0.19f, x + q + s * 0.62f + 0.19f, F + 0.42f, F + 0.47f, z - 0.19f, z + 0.19f, A.Leather, 0.02f); b.Box(x + q + s * 0.80f - 0.02f, x + q + s * 0.80f + 0.02f, F, F + 0.88f, z - 0.18f, z + 0.18f, A.Walnut); b.Box(x + q + s * 0.45f - 0.02f, x + q + s * 0.45f + 0.02f, F, F + 0.42f, z - 0.17f, z + 0.17f, A.Walnut); } }
        }

        /// <summary>The bays on the left where the benches are (1), and on the right the cafe (2): further from the middle in a larger hall, and more of them.</summary>
        static float[] Pick(float[] bays, ClassicForm c, int what)
        {
            int m = c.Bays / 2; var r = new List<float>(); if (what == 1) { r.Add(bays[m - 2] + 0.9f); if (c.Bays > 9) r.Add(bays[m - 4]); if (c.Bays > 15) { r.Add(bays[m + 5]); r.Add(bays[m - 7]); } } else { r.Add(bays[m + 2]); if (c.Bays > 15) r.Add(bays[m - 6]); } return r.ToArray();
        }
    }
}
