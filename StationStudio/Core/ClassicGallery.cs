using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;
using Hole = StationStudio.ClassicKit.Hole;
using Skip = StationStudio.MeshBuilder.Skip;

namespace StationStudio
{
    /// <summary>
    /// The back of a grand hall that stands right at a platform (Cross.Rear): five ways out of the great hall with steps in the wall, and behind each wing a gallery as high as the
    /// platform, with a door in every bay. In metres, x and z as everywhere in the building.
    /// </summary>
    static partial class ClassicHall
    {
        /// <summary>The gallery: its long wall on the inner side, and from its other one to the face of the wing; its ceiling. Half of the way into it from the great hall, and how high that is.</summary>
        internal const float GalleryIn = CourtZ1 + 0.9f, GalleryOut = 1.45f, GalleryWay = 2.6f; const float GalleryHigh = 5.7f, RearHead = 4.7f;
        /// <summary>Where that way is, along the great hall: in its last bay.</summary>
        internal static float GalleryAt => SideAt(SideBays - 1);
        const float RearStep = 0.30f;
        /// <summary>So far beside the middle of the great openings people walk: between two of the gates, and through one half of the door.</summary>
        internal const float RearAside = 0.98f;

        static bool RearWay(ClassicKit k, float x) { if (k.Rear == null) return false; int i = Array.IndexOf(s_Five, x); return i >= 0 && k.Rear.Doors[i].Open; }
        static bool HasGallery(ClassicKit k, int g) => k.Rear != null && !float.IsNaN(k.Rear.Gallery(g));
        /// <summary>By how much a door of that wing is higher than the hall's floor; not a number: it is shut.</summary>
        static Func<float, float> RearLift(ClassicKit k, int g) => k.Rear == null ? (Func<float, float>)null : x => { foreach (Cross.RearDoor d in k.Rear.Doors) if (d.Wing == g && d.Open && MathF.Abs(d.X - x) < 0.1f) return k.Rear.Gallery(g); return float.NaN; };

        /// <summary>The platform behind that wing, over the floor.</summary>
        static float RearLevel(ClassicKit k, int g) => k.Rear == null ? 0f : HasGallery(k, g) ? k.Rear.Gallery(g) : k.Rear.Doors[g > 0 ? 4 : 0].High;

        /// <summary>From the foot of a wall to where its steps begin, and how many there are.</summary>
        internal static float RearSteps(float high, float deep, out int n) { n = (int)MathF.Ceiling(MathF.Abs(high) / 0.17f - 0.05f); return n == 0 ? deep : MathF.Max(0f, MathF.Min(0.3f, deep - 0.15f - n * RearStep)); }

        /// <summary>Steps in an opening through a wall, 2w wide and so deep, in the frame of its inner face: up (or down) by "high". And its ceiling with a lamp.</summary>
        static void WallSteps(ClassicKit k, float w, float deep, float high, float top)
        {
            MeshBuilder b = k.B; float from = RearSteps(high, deep, out int n); b.UVOrigin = new Vector2(-w, 0f); void Flat(float y, float z0, float z1, Mat m) { if (z1 - z0 > 0.004f) b.Quad(V(-w, y, z0), V(w, y, z0), V(w, y, z1), V(-w, y, z1), V(0, 1, 0), m); }
            if (k.Far) { b.Quad(V(-w, F, 0f), V(w, F, 0f), V(w, F + high, deep), V(-w, F + high, deep), V(0, 1, 0), A.Marble); return; }
            Flat(F, 0f, n == 0 ? deep : from, A.Marble); float r = n == 0 ? 0f : high / n; for (int i = 1; i <= n; i++)
            {
                float z = from + (i - 1) * RearStep, y0 = F + (i - 1) * r, y1 = F + i * r; b.Quad(V(-w, MathF.Min(y0, y1), z), V(w, MathF.Min(y0, y1), z), V(w, MathF.Max(y0, y1), z), V(-w, MathF.Max(y0, y1), z), V(0, 0, r > 0f ? -1 : 1), A.Travertine); Flat(y1, z, i == n ? deep : z + RearStep, i == n ? A.Marble : A.Travertine);
                if (k.Near) { float y = MathF.Max(y0, y1); b.Box(-w + 0.04f, w - 0.04f, y - 0.03f, y + 0.004f, r > 0f ? z - 0.008f : z - 0.05f, r > 0f ? z + 0.05f : z + 0.008f, A.Bronze, 0f, Skip.NegY | Skip.NegX | Skip.PosX); }
            }
            b.UVOrigin = Vector2.Zero; if (n > 1) foreach (int g in new[] { -1, 1 }) { float x = g * (w - 0.1f), z1 = from + (n - 1) * RearStep; var p = new List<Vector3>(); if (from > 0.12f) p.Add(V(x, F + 0.92f, from - 0.1f)); p.Add(V(x, F + 0.92f, from)); p.Add(V(x, F + high + 0.92f, z1)); p.Add(V(x, F + high + 0.92f, MathF.Min(deep - 0.05f, z1 + 0.3f))); b.Tube(p, 0.024f, A.Gold, k.Near ? 8 : 5); }
            float mid = deep / 2f; b.Box(-0.55f, 0.55f, top - 0.07f, top, mid - 0.55f, mid + 0.55f, A.Bronze, 0f, Skip.PosY); b.Box(-0.46f, 0.46f, top - 0.11f, top - 0.07f, mid - 0.46f, mid + 0.46f, Mat.LedSoft, 0f, Skip.PosY); b.Lamp(V(0f, top - 0.35f, mid), 1.1f, true);
        }

        /// <summary>The five ways out of the great hall to the platform.</summary>
        static void RearWays(ClassicKit k, ClassicForm c)
        {
            MeshBuilder b = k.B; const float w = GrandGate; for (int i = 0; i < s_Five.Length; i++)
            {
                Cross.RearDoor d = k.Rear.Doors[i]; if (!d.Open) continue; float x = s_Five[i], y = F + d.High; k.On(0, RoomEnd, x); WallSteps(k, w, c.Back - RoomEnd, d.High, RearHead); if (k.Far) continue;
                // towards the platform: a frame of stone, in it one of bronze with glass over the way, and four leaves that stand open
                k.On(1, c.Back, x); k.Surround(-w, w, y, RearHead, false, 0.26f); const float z = 0.42f; float rail = MathF.Min(y + 2.3f, RearHead - 0.3f); b.Box(-w, w, rail, rail + 0.08f, z - 0.05f, z + 0.05f, A.Bronze); b.Box(-w, w, RearHead - 0.06f, RearHead, z - 0.05f, z + 0.05f, A.Bronze, 0f, Skip.PosY); b.Quad(V(-w, rail + 0.08f, z), V(w, rail + 0.08f, z), V(w, RearHead - 0.06f, z), V(-w, RearHead - 0.06f, z), V(0, 0, -1), Mat.Glass);
                foreach (float q in new[] { -w + 0.045f, 0f, w - 0.045f }) b.Box(q - 0.045f, q + 0.045f, y, RearHead - 0.06f, z - 0.055f, z + 0.055f, A.Bronze, 0f, Skip.NegY); if (k.Near) for (int j = 1; j < 8; j++) if (j != 4) { float q = -w + j * w / 4f; b.Box(q - 0.015f, q + 0.015f, rail + 0.08f, RearHead - 0.06f, z - 0.03f, z + 0.03f, A.Bronze, 0f, Skip.PosY | Skip.NegY); }
                foreach (float q in new[] { -w + 0.12f, -0.075f, 0.075f, w - 0.12f }) { b.Box(q - 0.02f, q + 0.02f, y + 0.02f, rail - 0.02f, z + 0.07f, z + 0.09f, A.Bronze); b.Box(q - 0.02f, q + 0.02f, y + 0.02f, y + 0.3f, z + 0.09f, z + 0.92f, A.Bronze, 0f, Skip.NegZ); b.Box(q - 0.02f, q + 0.02f, rail - 0.1f, rail - 0.02f, z + 0.09f, z + 0.92f, A.Bronze, 0f, Skip.NegZ); foreach (int g in new[] { -1, 1 }) b.Quad(V(q + g * 0.008f, y + 0.3f, z + 0.09f), V(q + g * 0.008f, y + 0.3f, z + 0.92f), V(q + g * 0.008f, rail - 0.1f, z + 0.92f), V(q + g * 0.008f, rail - 0.1f, z + 0.09f), V(g, 0, 0), Mat.Glass); }
            }
            k.Plan();
        }

        /// <summary>A plinth over the platform from a to d along a face: the foot of the wall itself is hidden behind that.</summary>
        static void RearFoot(ClassicKit k, float a, float d, float y) { a = MathF.Max(a, -k.Rear.X1); d = MathF.Min(d, -k.Rear.X0); if (d - a > 0.05f) k.B.Box(a, d, y - 0.06f, y + 0.34f, -0.13f, 0f, A.Stone, k.Near ? 0.02f : 0f, Skip.PosZ | Skip.NegY); }

        /// <summary>A row of ticket gates before an opening, in the frame of its face.</summary>
        static void GatesBefore(ClassicKit k, int count, float every)
        {
            for (int i = 0; i < count; i++) { float q = (i - (count - 1) / 2f) * every; k.B.Box(q - 0.13f, q + 0.13f, F, F + 0.98f, -1.65f, -0.15f, A.Bronze, k.Near ? 0.03f : 0f, Skip.NegY); k.B.Box(q - 0.14f, q + 0.14f, F + 0.98f, F + 1.03f, -1.65f, -0.15f, A.Gold, 0f); }
        }

        /// <summary>The way from the great hall into the gallery behind wing g: a frame, gates, and the steps in the wall. The wall of the hall has its opening already, as deep as "into".</summary>
        static void GalleryDoor(ClassicKit k, int g, float into)
        {
            MeshBuilder b = k.B; int to = g > 0 ? 3 : 2; float off = g * RoomHalf, deep = BlockHalf - RoomHalf, high = k.Rear.Gallery(g); const float w = GalleryWay; k.On(to, off, GalleryAt); if (!k.Far) k.Surround(-w, w, F, RearHead, false, 0.2f, A.Travertine); GatesBefore(k, 5, 1.04f); WallSteps(k, w, deep, high, RearHead);
            if (into < deep) { foreach (int s in new[] { -1, 1 }) b.Quad(V(s * w, F, into), V(s * w, F, deep), V(s * w, RearHead, deep), V(s * w, RearHead, into), V(-s, 0, 0), A.Travertine); b.Quad(V(-w, RearHead, into), V(w, RearHead, into), V(w, RearHead, deep), V(-w, RearHead, deep), V(0, -1, 0), A.Travertine); }
            if (!k.Far && k.Rear.Number > 0 && k.Rear.Number < 9) { b.Box(-0.5f, 0.5f, RearHead - 0.98f, RearHead - 0.02f, 0.10f, 0.22f, A.Bronze, k.Near ? 0.02f : 0f); k.Cell(V(0f, RearHead - 0.92f, 0.095f), 0.84f, 0.84f, V(0, 0, -1), A.Numbers, (k.Rear.Number - 1) / 8f + 0.004f, k.Rear.Number / 8f - 0.004f); }
        }

        /// <summary>The gallery behind wing g: shops on one side, doors to the platform on the other. Drawn as if its floor were that of the hall.</summary>
        static void Gallery(ClassicKit low, ClassicForm c, int g)
        {
            if (!HasGallery(low, g)) return; float lift = low.Rear.Gallery(g); ClassicKit k = low.Lifted(lift); MeshBuilder b = k.B; bool near = k.Near; if (k.Far) return; const float H = GalleryHigh, door = 1.3f, high = F + 3.1f, w = 2.6f, top = 4.3f, up = F + 0.006f; const Skip wall = Skip.PosZ;
            float x0 = BlockHalf, x1 = c.Half - 1.1f, zi = GalleryIn, zo = c.Back - GalleryOut, l = x1 - x0, a = MathF.Min(g * x0, g * x1), d = MathF.Max(g * x0, g * x1), v = near ? 0.03f : 0f; Cross.RearDoor[] doors = low.Rear.Doors.Where(o => o.Wing == g && o.Open).OrderBy(o => o.X).ToArray();
            void Crowned(float p, float q) { b.Box(p, q, H - 0.9f, H - 0.8f, -0.2f, 0f, A.Gold, 0f, wall); k.Strip(V(p, H - 0.8f, -0.14f), V(q, H - 0.8f, -0.14f), V(q, H - 0.24f, -0.14f), V(p, H - 0.24f, -0.14f), V(0, 0, -1), A.Frieze, p); b.Box(p, q, H - 0.24f, H, -0.32f, 0f, A.Cream, 0f, wall | Skip.PosY); }
            k.Plan(); b.UVOrigin = new Vector2(-3.1f, zi); b.Quad(V(a, F, zi), V(d, F, zi), V(d, F, zo), V(a, F, zo), V(0, 1, 0), A.Marble); b.UVOrigin = Vector2.Zero; Ring(k, a + 0.8f, d - 0.8f, zi + 0.8f, zo - 0.8f, 0.4f, up);
            // the long wall with the shops
            int shops = Math.Max(1, (int)(l / 8.2f)); float each = l / shops; k.On(1, zi); float p0 = MathF.Min(-a, -d), p1 = MathF.Max(-a, -d); var at = Enumerable.Range(0, shops).Select(i => p0 + (i + 0.5f) * each).ToArray(); k.Wall(p0, p1, F, H, at.Select(x => new Hole(x - w, x + w, F, top)), 0f, A.Travertine, A.Travertine); float s0 = p0; foreach (float x in at) { Dado(k, s0, x - w - 0.2f, near); s0 = x + w + 0.2f; } Dado(k, s0, p1, near); Crowned(p0 + 0.3f, p1 - 0.3f);
            for (int i = 0; i < shops; i++) { Shop(k, at[i], w, top, (i * 2 + (g > 0 ? 1 : 4)) % 9 + 1); if (i == 0) continue; float x = p0 + i * each; b.Box(x - 0.42f, x + 0.42f, 1.45f, H - 0.9f, -0.14f, 0f, A.Travertine, v, wall); if (!near) continue; b.Box(x - 0.34f, x + 0.34f, 2.0f, 3.8f, -0.2f, -0.14f, A.Bronze, 0f, wall); k.Cell(V(x, 2.08f, -0.205f), 0.6f, 1.27f, V(0, 0, -1), A.Screens, (i % 4) / 4f + 0.002f, (i % 4 + 1) / 4f - 0.002f); }
            // the one with the doors, and seats between them
            k.On(0, zo); k.Wall(a, d, F, H, doors.Select(o => new Hole(o.X - door, o.X + door, F, high)), 0f, A.Travertine, A.Travertine); s0 = a; foreach (Cross.RearDoor o in doors) { Dado(k, s0, o.X - door - 0.18f, near); s0 = o.X + door + 0.18f; } Dado(k, s0, d, near); Crowned(a + 0.3f, d - 0.3f);
            foreach (Cross.RearDoor o in doors)
            {
                k.On(0, zo, o.X); k.Surround(-door, door, F, high, false, 0.18f, A.Travertine); float deep = GalleryOut - (o.Half > 2.2f ? 0f : Forward) - 0.72f; b.Quad(V(-door, F, 0f), V(door, F, 0f), V(door, F, deep), V(-door, F, deep), V(0, 1, 0), A.Marble); b.Quad(V(-door, high, 0f), V(door, high, 0f), V(door, high, deep), V(-door, high, deep), V(0, -1, 0), A.Travertine); foreach (int s in new[] { -1, 1 }) b.Quad(V(s * door, F, 0f), V(s * door, F, deep), V(s * door, high, deep), V(s * door, high, 0f), V(-s, 0, 0), A.Travertine);
            }
            k.On(0, zo); float free = a + 0.6f; foreach (float to in doors.Select(o => o.X - door - 0.5f).Append(d - 0.6f)) { int seats = (int)((to - free) / 2.7f); for (int i = 0; i < seats; i++) WallSeat(k, free + (to - free) * (i + 0.5f) / seats, i); int next = Array.FindIndex(doors, o => o.X - door - 0.5f == to); if (next >= 0) free = doors[next].X + door + 0.5f; }
            // its ends: the way in from the great hall, and a clock over a picture
            int end = g > 0 ? 2 : 3; float u0 = MathF.Min(Along(end, zi), Along(end, zo)), u1 = MathF.Max(Along(end, zi), Along(end, zo)), uc = Along(end, GalleryAt); k.On(end, g * x0); k.Wall(u0, u1, F, H, new[] { new Hole(uc - GalleryWay, uc + GalleryWay, F, RearHead - lift) }, 0f, A.Travertine, A.Travertine); Dado(k, u0, uc - GalleryWay - 0.05f, near); Dado(k, uc + GalleryWay + 0.05f, u1, near); Crowned(u0, u1);
            k.On(end ^ 1, g * x1); u0 = MathF.Min(Along(end ^ 1, zi), Along(end ^ 1, zo)); u1 = MathF.Max(Along(end ^ 1, zi), Along(end ^ 1, zo)); k.Wall(u0, u1, F, H, null, 0f, A.Travertine, A.Travertine); Dado(k, u0, u1, near); Crowned(u0, u1); float um = (u0 + u1) / 2f; b.Box(um - 1.8f, um + 1.8f, 1.75f, 3.55f, -0.12f, 0f, A.Bronze, v, wall); k.Cell(V(um, 1.85f, -0.125f), 3.3f, 1.6f, V(0, 0, -1), A.Led);
            // the ceiling: flat fields between ribs, a lamp in every second of them
            k.Plan(); b.Quad(V(a, H, zi), V(d, H, zi), V(d, H, zo), V(a, H, zo), V(0, -1, 0), A.Cream); int fields = Math.Max(2, 2 * (int)MathF.Round(l / 8.2f)); float zm = (zi + zo) / 2f; for (int i = 0; i < fields; i++) { float p = a + l * i / fields, q = a + l * (i + 1) / fields; if (near) Frame(b, p + 0.35f, q - 0.35f, zi + 0.9f, zo - 0.9f, 0.14f, H - 0.09f, H, A.Gold); if (i > 0) b.Box(p - 0.16f, p + 0.16f, H - 0.2f, H, zi + 0.32f, zo - 0.32f, A.Cream, 0f, Skip.PosY); float x = (p + q) / 2f; b.Box(x - 0.6f, x + 0.6f, H - 0.14f, H, zm - 0.6f, zm + 0.6f, A.Bronze, v, Skip.PosY); b.Box(x - 0.5f, x + 0.5f, H - 0.19f, H - 0.14f, zm - 0.5f, zm + 0.5f, Mat.LedSoft, 0f, Skip.PosY); if (i % 2 == 0) b.Lamp(V(x, H - 0.6f, zm), 2.2f, true); }
            // a board with the next trains, across the gallery
            { float x = g * (x0 + l * 0.42f), y = H - 1.95f; k.On(end, x, zm); b.Box(-1.75f, 1.75f, y, y + 1.5f, -0.1f, 0.1f, A.Bronze, v); k.Cell(V(0f, y + 0.06f, -0.105f), 3.3f, 1.4f, V(0, 0, -1), A.Led); k.Cell(V(0f, y + 0.06f, 0.105f), 3.3f, 1.4f, V(0, 0, 1), A.Board); foreach (int s in new[] { -1, 1 }) b.Cylinder(V(s * 1.5f, y + 1.5f, 0f), V(s * 1.5f, H, 0f), 0.02f, A.Bronze, -1, 5, false); } low.Plan();
        }

        /// <summary>A bench of wood at a wall, in the frame of its face, and over every second one a picture.</summary>
        static void WallSeat(ClassicKit k, float x, int no)
        {
            MeshBuilder b = k.B; const float h = 1.05f; b.Box(x - h, x + h, F + 0.40f, F + 0.46f, -0.72f, -0.2f, A.Walnut, k.Near ? 0.015f : 0f); b.Box(x - h, x + h, F + 0.52f, F + 0.92f, -0.24f, -0.18f, A.Walnut, k.Near ? 0.015f : 0f); foreach (int g in new[] { -1, 1 }) b.Box(x + g * (h - 0.12f) - 0.04f, x + g * (h - 0.12f) + 0.04f, F, F + 0.86f, -0.68f, -0.2f, A.Bronze, 0f, Skip.NegY);
            b.Box(x - 0.62f, x + 0.62f, 1.75f, 3.55f, -0.1f, 0f, A.Bronze, k.Near ? 0.02f : 0f, Skip.PosZ); int n = (no + (int)MathF.Abs(x)) % 4; k.Cell(V(x, 1.83f, -0.105f), 1.0f, 1.64f, V(0, 0, -1), A.Screens, n / 4f + 0.002f, (n + 1) / 4f - 0.002f);
        }
    }
}
