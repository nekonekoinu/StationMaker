using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A house of its own that is added to a station later, with the game's own list of upgrades: a place for buses and taxis, or the way
    /// down to an underground. They are the same for all stations. Everything is in the frame of the building: the origin is the middle of
    /// the lot, x to the right, y up from the ground, z to the front, where the street is.
    /// </summary>
    public sealed class Annex
    {
        /// <summary>Bus is the small place as it was made up to 0.32: it stays for the cities that have it and is not offered any more. Court is what followed it.</summary>
        public enum Kind { Bus, Subway, Court }

        /// <summary>The names are in saves: they must never change.</summary>
        public static readonly Annex[] All =
        {
            new Annex(Kind.Bus, false, "StationDisplayProto Annex Bus", 7, 3), new Annex(Kind.Bus, true, "StationDisplayProto Annex Bus Left", 7, 3), new Annex(Kind.Subway, false, "StationDisplayProto Annex Subway", 4, 2),
            new Annex(Kind.Court, false, "StationDisplayProto Annex Court", 10, 4), new Annex(Kind.Court, true, "StationDisplayProto Annex Court Left", 10, 4), new Annex(Kind.Court, false, "StationDisplayProto Annex Court Small", 9, 3), new Annex(Kind.Court, true, "StationDisplayProto Annex Court Small Left", 9, 3),
        };

        public readonly Kind What; public readonly string Name;
        /// <summary>For traffic that keeps left; only of what looks different then.</summary>
        public readonly bool Left;
        /// <summary>The lot in cells of 8 m.</summary>
        public readonly int Wide, Deep;
        public float HalfX => Wide * 4f;
        public float HalfZ => Deep * 4f;

        Annex(Kind what, bool left, string name, int wide, int deep) { What = what; Left = left; Name = name; Wide = wide; Deep = deep; }

        // ---------------------------------------------------------------- the place for buses and taxis: the lanes at larger x, beside them a square

        internal const float SquareX0 = -27.7f, SquareX1 = -20.03f, SquareZ = -6.6f, LanesX = -19.5f, Rear = -7.6f;
        public Rotary Lanes() => new Rotary(new Rotary.Room { X0 = LanesX, X1 = LanesX + Rotary.Wide, Front = HalfZ, Rear = Rear, Left = Left, Island = true });

        // ---------------------------------------------------------------- the place for buses and taxis since 0.34: a forecourt as beside a station

        /// <summary>The strip of grass behind all; the square beside the lanes is two cells wide.</summary>
        internal const float Hedge = 1.6f;
        internal static float HallDeep(Annex a) => a.Deep > 3 ? 5.6f : 4.6f;
        /// <summary>Length of the forecourt along the street.</summary>
        internal float Run => (Wide - 2) * 8f - 1f;
        public Forecourt Yard() => new Forecourt(this);

        // ---------------------------------------------------------------- the way down
        // Told as T = metres from the top step along the stair, which goes towards smaller x, and U = metres aside of the way people take, to larger z.

        /// <summary>x of the top step; steps; how deep it goes.</summary>
        public const float Top = 4.2f, Rise = 0.165f, Going = 0.30f; public const int Steps = 38;
        public const float Depth = Steps * Rise, Foot = (Steps - 1) * Going;
        /// <summary>Between the walls; up to U = Edge there are stairs, from there on two escalators, with the way between them.</summary>
        public const float U0 = -3.0f, U1 = 1.25f, Edge = -1.15f, Wall = 0.25f;
        /// <summary>From here on there is ground above the stair again; the end of the passage at its foot.</summary>
        public const float Shut = 8.0f, End = 16.6f;
        /// <summary>The platform, as in the game's own stations of the underground: everything down there is where it is in those.</summary>
        public const float Rails = -20f, Platform = -19f, Half = 100f;

        static Vector3 At(float t, float y, float u) => new Vector3(Top - t, y, u);

        /// <summary>The way down the stair, half a step before the first and after the last.</summary>
        public Vector3 Begin => At(-0.15f, 0f, 0f);
        public Vector3 Bottom => At(Foot + 0.15f, -Depth, 0f);
        /// <summary>The game joins these to each other without a way that can be seen: at the foot of the stair, and on the platform.</summary>
        public Vector3[] Meets()
        {
            float x = Bottom.X - 0.6f; return new[] { new Vector3(x, -Depth + 0.1f, 2f), new Vector3(x, -Depth + 0.1f, -4f), new Vector3(x, Platform, 2.5f), new Vector3(x, Platform, -2.5f) };
        }
        public Vector3 TrackA => new Vector3(Half, Rails, 0f);
        public Vector3 TrackB => new Vector3(-Half, Rails, 0f);
        /// <summary>Where trains stop, one on each side of the platform.</summary>
        public Vector3[] Halts() => new[] { new Vector3(0f, Rails, -3.5f), new Vector3(0f, Rails, 3.5f) };

        public Walkways Ways() => new Walkways(this);
        public Mesh Build(int lod) => ModernStation.Build(this, lod);
    }

    public sealed partial class Walkways
    {
        /// <summary>What is paved, when it is not just the squares.</summary>
        public readonly List<Vector3[]> Floors = new List<Vector3[]>();

        /// <summary>What an annex needs of all this: squares, the way to the street, lanes. Its model is made in the building's frame.</summary>
        public Walkways(Annex a)
        {
            Front = 1; LotW = a.Wide; LotD = a.Deep; _line = new Alignment(); float z = a.HalfZ;
            void Door(float x, float y) => Doors.Add(new Place { P = new Vector3(x, 0f, y), Heading = 0f });
            void Out(float x) { Vector3 p = new Vector3(x, 0f, z - 2.4f), q = new Vector3(x, 0f, z); Paths.Add(new Ground { A = p, B = Vector3.Lerp(p, q, 1f / 3f), C = Vector3.Lerp(p, q, 2f / 3f), D = q, Level = true }); }
            Vector3[] Area(params float[] p) { var r = new Vector3[p.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = new Vector3(p[i * 2], 0f, p[i * 2 + 1]); return r; }
            if (a.What == Annex.Kind.Bus)
            {
                float x0 = Annex.SquareX0, x1 = Annex.SquareX1, m = (x0 + x1) / 2f; Squares.Add(Area(x0, Annex.SquareZ, x0, z - 0.1f, x1, z - 0.1f, x1, Annex.SquareZ)); Out(m); Turn(a.Lanes(), 1);
                Door(m - 1.6f, Annex.SquareZ + 1.2f); Door(m + 1.6f, Annex.SquareZ + 1.2f); Door(m + 1.8f, z - 1.2f);
            }
            else if (a.What == Annex.Kind.Court)
            {
                Forecourt f = a.Yard(); float x0 = f.Square - 7.6f, x1 = -0.4f, back = f.Back - Annex.HallDeep(a) - 0.1f; Vector3 A(float x, float y) => f.At(x, y); Squares.Add(new[] { A(x0, back), A(x0, 0.1f), A(x1, 0.1f), A(x1, back) }); Out(A(f.Square, 0f).X); Turn(null, f);
                void At(float x, float y) { Vector3 p = A(x, y); Door(p.X, p.Z); } At(f.Square - 1.7f, back - 0.9f); At(f.Square + 1.7f, back - 0.9f); At(f.Square + 1.6f, 1.3f);
            }
            else
            {
                // before the entrance and along the street; the areas that are seen leave out the hole in the ground
                float x = a.HalfX - 0.4f, top = Annex.Top, u0 = Annex.U0 - Annex.Wall / 2f, u1 = Annex.U1 + Annex.Wall / 2f, end = top - Annex.Shut - Annex.Wall / 2f, l = a.HalfX - 0.1f, f = z - 0.1f;
                // people walk before the entrance only: a seat at the street belongs to the nearest way, and passers-by sit down only where that is the street's own
                Squares.Add(Area(top - 0.25f, u0, top - 0.25f, z - 0.4f, x, z - 0.4f, x, u0)); Out(9f);
                foreach (var (a0, a1) in new[] { (-4.1f, 2.45f), (2.5f, 9.1f) }) { Vector3 p = new Vector3(a0, 0f, -z + 0.75f), q = new Vector3(a1, 0f, -z + 0.75f); Strips.Add(new Strip { Name = Hedge, A = p, B = Vector3.Lerp(p, q, 1f / 3f), C = Vector3.Lerp(p, q, 2f / 3f), D = q }); }
                Floors.Add(Area(-l, u1, -l, f, l, f, l, u0, top, u0, top, u1)); Floors.Add(Area(-l, -f, -l, u1, end, u1, end, u0, l, u0, l, -f)); Pits.Add(Area(end, u0, end, u1, top, u1, top, u0));
                Door(top + 0.9f, z - 1.4f); Door(top + 5.4f, 0f); Door(12.5f, z - 1.2f); Door(13.4f, 3.2f);
            }
        }
    }

    public static partial class ModernStation
    {
        static readonly Vector4 SignSubway = new Vector4(1536, 1920, 512, 128);

        public static Mesh Build(Annex a, int lod)
        {
            var b = new MeshBuilder(new Alignment(), lod); if (a.What == Annex.Kind.Bus) BusPlace(b, a); else if (a.What == Annex.Kind.Court) Court(b, a); else SubwayEntrance(b, a); return b.Mesh;
        }

        // ---------------------------------------------------------------- buses and taxis

        /// <summary>The lanes and their roofs as beside a station's square; a square of its own with a waiting room, and a hedge with trees behind all.</summary>
        static void BusPlace(MeshBuilder b, Annex a)
        {
            Rotary r = a.Lanes(); Turning(b, r, 1); float x0 = Annex.SquareX0, x1 = Annex.SquareX1, back = -a.HalfZ + 0.35f, front = a.HalfZ;
            WaitingRoom(b, x0 + 0.1f, x1 - 0.1f, back + 0.1f, Annex.SquareZ - 0.4f);
            // trees and a long bench along the side of the square
            foreach (float z in new[] { -1.8f, 4.2f }) TreeSeat(b, x0 + 1.35f, z, 1.15f, 0f, (int)z + 9); Mast(b, P(x0 + 0.7f, 0f, 1.2f)); Mast(b, P(x0 + 0.7f, 0f, 8.6f));
            // behind the lanes: grass with an edge of stone, a hedge along the back
            float g0 = x1 + 0.9f, g1 = a.HalfX - 0.45f, near = Annex.Rear - 0.1f; Slab(b, g0, g1, back, near, -0.5f, 0.14f, Mat.Coping, 0.02f); Slab(b, g0 + 0.18f, g1 - 0.18f, back + 0.18f, near - 0.18f, 0.12f, 0.17f, Mat.Leaf); Slab(b, g0 + 0.4f, g1 - 0.4f, back + 0.35f, back + 1.25f, 0.15f, 1.15f, Mat.Leaf, 0.09f);
            int n = 7; for (int i = 0; i < n; i++) SmallTree(b, P(g0 + (g1 - g0) * (i + 0.5f) / n, 0.15f, back + 2.35f), i + 71);
            for (int i = 0; i < n - 1; i++) SmallBush(b, P(g0 + (g1 - g0) * (i + 1f) / n, 0.15f, back + 2.6f), i);
            _ = front;
        }

        /// <summary>A small house of glass and wood, open to the front.</summary>
        static void WaitingRoom(MeshBuilder b, float x0, float x1, float z0, float z1)
        {
            const float floor = 0.10f, under = 2.95f; float cx = (x0 + x1) / 2f, wide = x1 - x0; Slab(b, x0, x1, z0, z1, -0.5f, floor, Mat.Coping, 0.02f); b.Quad(P(x0 + 0.2f, floor + 0.004f, z0 + 0.2f), P(x1 - 0.2f, floor + 0.004f, z0 + 0.2f), P(x1 - 0.2f, floor + 0.004f, z1 - 0.15f), P(x0 + 0.2f, floor + 0.004f, z1 - 0.15f), Vector3.UnitY, Mat.FloorTile);
            // its roof reaches out over the square
            float e0 = z0 + 0.05f, e1 = z1 + 1.1f, h0 = under - 0.15f, h1 = under + 0.35f, r0 = x0 - 0.05f, r1 = x1 + 0.05f; float Under(float z) => h0 + (h1 - h0) * (z - e0) / (e1 - e0); Vector3 up = Vector3.Normalize(P(0f, e1 - e0, -(h1 - h0)));
            b.Quad(P(r0, h0, e0), P(r1, h0, e0), P(r1, h1, e1), P(r0, h1, e1), -up, Mat.Wood); b.SwapUV = true; b.Quad(P(r0, h0 + 0.2f, e0), P(r1, h0 + 0.2f, e0), P(r1, h1 + 0.2f, e1), P(r0, h1 + 0.2f, e1), up, Mat.RoofMetal); b.SwapUV = false;
            b.Quad(P(r0, h1 - 0.02f, e1), P(r1, h1 - 0.02f, e1), P(r1, h1 + 0.23f, e1), P(r0, h1 + 0.23f, e1), Vector3.UnitZ, Mat.SteelWhite); b.Quad(P(r0, h0 - 0.02f, e0), P(r1, h0 - 0.02f, e0), P(r1, h0 + 0.23f, e0), P(r0, h0 + 0.23f, e0), -Vector3.UnitZ, Mat.SteelWhite);
            foreach (float x in new[] { r0, r1 }) b.Quad(P(x, h0 - 0.02f, e0), P(x, h1 - 0.02f, e1), P(x, h1 + 0.23f, e1), P(x, h0 + 0.23f, e0), P(x < cx ? -1f : 1f, 0f, 0f), Mat.SteelWhite);
            // the wall behind of wood, the sides of glass
            float w = z0 + 0.25f; b.SwapUV = true; Slab(b, x0 + 0.12f, x1 - 0.12f, w - 0.08f, w + 0.08f, floor, Under(w), Mat.Wood); b.SwapUV = false;
            foreach (float x in new[] { x0 + 0.16f, x1 - 0.16f })
            {
                int n = 2; for (int i = 0; i <= n; i++) { float z = w + (z1 - 0.25f - w) * i / n; b.Box(x - 0.05f, x + 0.05f, floor, Under(z), z - 0.05f, z + 0.05f, Mat.SteelDark); if (i == n) continue; float q = w + (z1 - 0.25f - w) * (i + 1) / n; b.Quad(P(x, floor + 0.1f, z + 0.07f), P(x, floor + 0.1f, q - 0.07f), P(x, Under(q) - 0.05f, q - 0.07f), P(x, Under(z) - 0.05f, z + 0.07f), P(x < cx ? -1f : 1f, 0f, 0f), Mat.Glass); }
            }
            foreach (float z in new[] { w + 0.55f, w + 2.0f }) Benches(b, P(x0 + 0.6f, floor, z), P(cx + 0.9f, floor, z), Vector3.UnitZ);
            if (b.Lod < 2) { Matrix4x4 was = b.X; b.X = Matrix4x4.CreateRotationY(MathF.PI / 2f) * Matrix4x4.CreateTranslation(0f, floor, w + 0.48f) * was; VendingMachine(b, 0f, 0f, x1 - 0.95f); b.X = was; }
            // lines of light under the roof
            foreach (float z in new[] { w + 1.2f, z1 + 0.4f }) { float y = Under(z) - 0.05f; b.Box(x0 + 0.5f, x1 - 0.5f, y, y + 0.05f, z - 0.06f, z + 0.06f, Mat.SteelDark); b.Quad(P(x0 + 0.52f, y - 0.004f, z - 0.04f), P(x1 - 0.52f, y - 0.004f, z - 0.04f), P(x1 - 0.52f, y - 0.004f, z + 0.04f), P(x0 + 0.52f, y - 0.004f, z + 0.04f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(x0 + 0.6f, y - 0.2f, z), P(x1 - 0.6f, y - 0.2f, z), wide / 2f, 1.0f); }
        }

        static void Court(MeshBuilder b, Annex a)
        {
            Forecourt f = a.Yard(); Turning(b, f, a.Ways()); Vector3 p = f.At(f.Square - 7.4f, f.Back - 0.1f), q = f.At(-0.7f, f.Back - Annex.HallDeep(a)); WaitingHall(b, MathF.Min(p.X, q.X), MathF.Max(p.X, q.X), p.Z, q.Z, a.Left ? -1 : 1);
        }

        /// <summary>A hall of glass under a flat roof that reaches out over the square: seats, machines for tickets and drinks, a desk. g: where the buses are.</summary>
        static void WaitingHall(MeshBuilder b, float x0, float x1, float z0, float z1, int g)
        {
            const float floor = 0.10f, high = 3.55f, thick = 0.34f; float cx = (x0 + x1) / 2f; Vector3 Z = Vector3.UnitZ;
            Slab(b, x0, x1, z0, z1, -0.5f, floor, Mat.Coping, 0.02f); b.UVOrigin = Q(x0, z0); b.Quad(P(x0 + 0.25f, floor + 0.004f, z0 + 0.25f), P(x1 - 0.25f, floor + 0.004f, z0 + 0.25f), P(x1 - 0.25f, floor + 0.004f, z1 - 0.18f), P(x0 + 0.25f, floor + 0.004f, z1 - 0.18f), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero;
            // the roof: wood below, a dark edge with a line of light
            float r0 = x0 - 0.12f, r1 = x1 + 0.12f, e0 = z0, e1 = z1 + 1.9f, top = high + thick; b.Quad(P(r0, high, e0), P(r1, high, e0), P(r1, high, e1), P(r0, high, e1), -Vector3.UnitY, Mat.Wood); b.Quad(P(r0 + 0.2f, top - 0.06f, e0 + 0.2f), P(r1 - 0.2f, top - 0.06f, e0 + 0.2f), P(r1 - 0.2f, top - 0.06f, e1 - 0.2f), P(r0 + 0.2f, top - 0.06f, e1 - 0.2f), Vector3.UnitY, Mat.RoofMetal);
            b.Box(r0, r1, high - 0.03f, top, e1 - 0.2f, e1, Mat.SteelDark, 0.012f); b.Box(r0, r1, high - 0.03f, top, e0, e0 + 0.2f, Mat.SteelDark, 0.012f); foreach (float x in new[] { r0, r1 - 0.2f }) b.Box(x, x + 0.2f, high - 0.03f, top, e0 + 0.2f, e1 - 0.2f, Mat.SteelDark, 0.012f);
            b.Quad(P(r0 + 0.25f, high - 0.035f, e1 - 0.13f), P(r1 - 0.25f, high - 0.035f, e1 - 0.13f), P(r1 - 0.25f, high - 0.035f, e1 - 0.07f), P(r0 + 0.25f, high - 0.035f, e1 - 0.07f), -Vector3.UnitY, Mat.LedWarm); if (b.Lod < 2) { b.Box(cx - 3.2f, cx - 0.8f, top - 0.06f, top + 0.75f, e0 + 0.9f, e0 + 2.3f, Mat.Louvre, 0.02f); b.Box(cx + 0.2f, cx + 1.7f, top - 0.06f, top + 0.55f, e0 + 0.9f, e0 + 2.1f, Mat.SteelWhite, 0.02f); }
            // the wall behind: stone at its ends, wood between them
            float w = z0 + 0.28f, end = 1.1f; foreach (float x in new[] { x0 + 0.1f, x1 - 0.1f - end }) b.Box(x, x + end, floor, high, w - 0.14f, w + 0.14f, Mat.CladStone, 0.012f); b.SwapUV = true; b.Box(x0 + 0.1f + end, x1 - 0.1f - end, floor, high, w - 0.08f, w + 0.08f, Mat.Wood); b.SwapUV = false;
            // glass at the sides and in front, with two wide ways in
            void Panes(Vector3 a, Vector3 c, int n, Func<int, bool> open)
            {
                Vector3 d = c - a, m = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, d)); const float head = 2.75f; for (int i = 0; i <= n; i++) { Vector3 p = a + d * (i / (float)n); b.Box(p.X - 0.04f, p.X + 0.04f, floor, high, p.Z - 0.04f, p.Z + 0.04f, Mat.SteelDark, 0.008f); if (i == n) break; Vector3 q = a + d * ((i + 1f) / n), s = Vector3.Normalize(d) * 0.05f; void Bar(float y, float h) => b.Beam(P(p.X, y, p.Z), P(q.X, y, q.Z), 0.06f, h, Mat.SteelDark, caps: false, chamfer: 0f);
                    Vector3 u = p + s, v = q - s; void Pane(float y0, float y1) => b.Quad(P(u.X, y0, u.Z), P(v.X, y0, v.Z), P(v.X, y1, v.Z), P(u.X, y1, u.Z), m, Mat.Glass); Pane(head + 0.05f, high - 0.04f); Bar(head, 0.09f); if (open(i)) continue; Pane(floor + 0.14f, head - 0.05f); Bar(floor + 0.07f, 0.13f); if (b.Lod < 2) Bar(1.05f, 0.035f); }
            }
            float front = z1 - 0.16f, s0 = x0 + 0.18f, s1 = x1 - 0.18f; int across = 9; Panes(P(s0, 0f, front), P(s1, 0f, front), across, i => i == 3 || i == 5); foreach (float x in new[] { s0, s1 }) Panes(P(x, 0f, w + 0.14f), P(x, 0f, front), 3, i => false);
            // slim columns under the front edge
            for (int i = 0; i < 4; i++) { float x = s0 + 0.25f + (s1 - s0 - 0.5f) * i / 3f; b.Cylinder(P(x, 0f, e1 - 0.42f), P(x, high, e1 - 0.42f), 0.075f, Mat.SteelWhite, 0.075f, b.Lod == 0 ? 16 : 8); }
            // its sign over the ways in, and one that stands out from the roof
            b.Box(cx - 1.75f, cx + 1.75f, high - 0.72f, high - 0.04f, e1 - 0.75f, e1 - 0.63f, Mat.SteelDark, 0.01f); foreach (int k in new[] { -1, 1 }) { float z = k > 0 ? e1 - 0.624f : e1 - 0.756f; b.SignFace(P(cx - 0.82f, high - 0.38f, z), Z * k, 1.24f, 0.62f, k > 0 ? SignBus : SignTaxi); b.SignFace(P(cx + 0.82f, high - 0.38f, z), Z * k, 1.24f, 0.62f, k > 0 ? SignTaxi : SignBus); }
            // seats in rows, machines and posters along the wall, the desk at the far end
            if (b.Lod < 2)
            {
                float side = g > 0 ? x0 : x1; float X(float d) => side + g * d; void Seats(float a, float c, float z) => Benches(b, P(X(a), floor, z), P(X(c), floor, z), Vector3.UnitZ); Seats(1.4f, 5.0f, w + 0.55f); Seats(1.4f, 4.4f, w + 2.1f); Seats(9.6f, 12.4f, w + 2.1f);
                Matrix4x4 was = b.X; foreach (float d in new[] { 10.2f, 11.4f, 12.6f }) { b.X = Matrix4x4.CreateRotationY(MathF.PI / 2f) * Matrix4x4.CreateTranslation(X(d), floor, w + 0.55f) * was; VendingMachine(b, 0f, 0f, 0f); } b.X = was;
                b.SignFace(P(X(6.4f), 1.75f, w + 0.086f), Z, 0.9f, 1.3f, Poster1); b.SignFace(P(X(7.6f), 1.75f, w + 0.086f), Z, 0.9f, 1.3f, Poster2); b.SignFace(P(X(8.9f), 1.95f, w + 0.086f), Z, 1.0f, 1.0f, Clock);
            }
            foreach (float z in new[] { w + 1.35f, front - 0.9f, e1 - 1.15f }) { b.Quad(P(x0 + 0.7f, high - 0.006f, z - 0.035f), P(x1 - 0.7f, high - 0.006f, z - 0.035f), P(x1 - 0.7f, high - 0.006f, z + 0.035f), P(x0 + 0.7f, high - 0.006f, z + 0.035f), -Vector3.UnitY, Mat.LedWarm); }
            foreach (float z in new[] { w + 1.35f, e1 - 1.15f }) b.LampRow(P(x0 + 1f, high - 0.3f, z), P(x1 - 1f, high - 0.3f, z), 4.5f, 0.8f);
        }

        // ---------------------------------------------------------------- the way down to the underground

        /// <summary>The stair in its shaft under a roof that rises to those who come; a lift beside it, bicycles and trees.</summary>
        static void SubwayEntrance(MeshBuilder b, Annex a)
        {
            // from here on x = U and z = T
            b.X = new Matrix4x4(0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, -1f, 0f, 0f, 0f, Annex.Top, 0f, 0f, 1f); Down(b); EntranceRoof(b);
            b.X = Matrix4x4.Identity; float x1 = a.HalfX, z0 = -a.HalfZ, z1 = a.HalfZ;

            // the lift, for show, with a small roof before its door
            LiftTower(b, 11.2f, -5.6f, 0f, 0f);
            // bicycles behind, where the ground above the passage is
            Bicycles(b, null, -15.8f, -4.9f, z0 + 0.5f, -0.6f, 0.01f);
            // trees along the street, with room between them, and before the lift
            foreach (float x in new[] { -13.2f, -7.4f, -1.6f }) TreePit(b, x, 5.2f, 0f, (int)x + 90);
            // benches that look to the street, near enough to its pavement for those who walk there
            foreach (float x in new[] { -10.3f, -4.5f }) { b.Thing(Walkways.Bench, P(x, 0f, 5.2f), Vector3.UnitZ); b.Thing(Walkways.Bin, P(x + 1.55f, 0f, 5.1f), Vector3.UnitZ); Mast(b, P(x, 0f, 4.3f)); }
            TreeSeat(b, 14.1f, 0.6f, 1.25f, 0f, 33); Mast(b, P(14.6f, 0f, 3.4f));
            // trees and flowers before the hedge along the back (Walkways), right of the bicycles
            for (int i = 0; i < 3; i++) SmallTree(b, P(-1.9f + i * 4.4f, 0f, z0 + 2.0f), i + 120); for (int i = 0; i < 2; i++) SmallBush(b, P(0.3f + i * 4.4f, 0f, z0 + 2.0f), 1);

            // a slab with its name, seen from both ways along the street
            float px = 6.6f, pz = z1 - 1.5f; b.Box(px - 0.11f, px + 0.11f, 0f, 3.9f, pz - 0.95f, pz + 0.95f, Mat.SteelDark, 0.02f); foreach (int g in new[] { -1, 1 })
            {
                Vector3 n = P(g, 0f, 0f); b.SignFace(P(px + g * 0.116f, 3.45f, pz), n, 1.76f, 0.44f, SignSubway); b.SignFace(P(px + g * 0.116f, 1.62f, pz), n, 1.5f, 2.18f, Poster2);
                b.Quad(P(px + g * 0.114f, 3.04f, pz - 0.86f), P(px + g * 0.114f, 3.04f, pz + 0.86f), P(px + g * 0.114f, 3.08f, pz + 0.86f), P(px + g * 0.114f, 3.08f, pz - 0.86f), n, Mat.LedWarm);
            }
            b.Lamp(P(px, 3.0f, pz + 1.3f), 0.8f); _ = x1;
        }

        /// <summary>Height of the stair's slope, over the noses of its steps.</summary>
        static float Slope(float t) => -Math.Clamp(t, 0f, Annex.Foot) * Annex.Depth / Annex.Foot;

        static void Down(MeshBuilder b)
        {
            const float u0 = Annex.U0, u1 = Annex.U1, edge = Annex.Edge, wall = Annex.Wall, deep = Annex.Depth, foot = Annex.Foot, end = Annex.End, shut = Annex.Shut, high = 2.75f, rim = 0.45f; float Ceiling(float t) => MathF.Max(Slope(t), -deep) + high; float mid = (u0 + u1) / 2f;
            // steps, with a white one first and last
            if (b.Lod == 2) b.Quad(P(u0, 0f, 0f), P(edge, 0f, 0f), P(edge, -deep, foot), P(u0, -deep, foot), Vector3.UnitY, Mat.StairTread);
            else for (int i = 0; i < Annex.Steps - 1; i++)
            {
                float y = -(i + 1) * Annex.Rise, z = i * Annex.Going; b.Box(u0, edge, y - 0.02f, y + Annex.Rise, z - 0.001f, z, Mat.StairTread); b.Quad(P(u0, y, z), P(edge, y, z), P(edge, y, z + Annex.Going), P(u0, y, z + Annex.Going), Vector3.UnitY, Mat.StairTread);
                b.Box(u0 + 0.06f, edge - 0.02f, y - 0.03f, y + 0.004f, z + Annex.Going - 0.045f, z + Annex.Going + 0.004f, i == 0 || i == Annex.Steps - 2 ? Mat.WhiteLine : Mat.NosingDark);
            }
            // rails for the hand: on the wall, and beside the escalator
            if (b.Lod < 2) foreach (float h in new[] { 0.65f, 0.85f }) { b.Tube(new[] { P(u0 + 0.09f, h, -0.3f), P(u0 + 0.09f, h, 0f), P(u0 + 0.09f, h - deep, foot), P(u0 + 0.09f, h - deep, foot + 0.4f) }, 0.019f, Mat.Stainless, 8); for (float t = 0.6f; t < foot; t += 1.5f) b.Beam(P(u0 + 0.09f, Slope(t) + h - 0.02f, t), P(u0, Slope(t) + h - 0.05f, t), 0.012f, 0.012f, Mat.Stainless, caps: false, chamfer: 0f); }
            // two escalators: people keep to one side, so each carries those who go its way. Where traffic keeps left both run the other way (the mod turns them)
            var line = new[] { Q(0f, 0f), Q(foot, -deep) }; Escalator(b, u1, 1, line, t => t, true); Escalator(b, edge, -1, line, t => t, false);
            // under them
            b.Quad(P(edge, -0.2f, 0f), P(u1, -0.2f, 0f), P(u1, -deep - 0.2f, foot), P(edge, -deep - 0.2f, foot), Vector3.UnitY, Mat.SteelDark); b.Quad(P(edge, -0.25f, 0f), P(u1, -0.25f, 0f), P(u1, 0f, 0f), P(edge, 0f, 0f), Vector3.UnitZ, Mat.Concrete);

            // the floor at the foot, and before the first step
            b.UVOrigin = Q(u0, foot); b.Quad(P(u0, -deep, foot), P(u1, -deep, foot), P(u1, -deep, end), P(u0, -deep, end), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero; b.Quad(P(u0 + 0.05f, -deep + 0.006f, foot + 0.35f), P(edge, -deep + 0.006f, foot + 0.35f), P(edge, -deep + 0.006f, foot + 0.65f), P(u0 + 0.05f, -deep + 0.006f, foot + 0.65f), Vector3.UnitY, Mat.Tactile);
            b.Box(u0 - wall, u1 + wall, -0.35f, 0.012f, -1.5f, 0f, Mat.Coping, 0f); b.Quad(P(u0 + 0.05f, 0.018f, -0.65f), P(edge, 0.018f, -0.65f), P(edge, 0.018f, -0.35f), P(u0 + 0.05f, 0.018f, -0.35f), Vector3.UnitY, Mat.Tactile);

            // walls: tiles below, a line of colour, plaster above; over the ground a rim of stone
            foreach (int g in new[] { -1, 1 })
            {
                float u = g < 0 ? u0 : u1, o = u + g * wall; Vector3 n = P(-g, 0f, 0f); float Low(float t) => Slope(t) - 0.25f; float Up(float t) => t <= shut ? rim : Ceiling(t) + 0.02f;
                foreach (var (t0, t1) in new[] { (0f, shut), (shut, foot), (foot, end) })
                {
                    float y0 = Low(t0), y1 = Low(t1), m0 = Slope(t0) + 1.15f, m1 = Slope(t1) + 1.15f; bool open = t1 <= shut; float h0 = open ? MathF.Min(m0, rim) : m0;
                    if (open)
                    {
                        // the line of colour begins where the wall is high enough for it
                        float k = (1.15f + 0.12f - rim) * foot / deep, yk = Slope(k); b.Quad(P(u, y0, t0), P(u, Low(k), k), P(u, rim, k), P(u, rim, t0), n, Mat.Panel); b.Quad(P(u, Low(k), k), P(u, y1, t1), P(u, m1, t1), P(u, yk + 1.15f, k), n, Mat.Panel);
                        b.Quad(P(u, yk + 1.15f, k), P(u, m1, t1), P(u, m1 + 0.12f, t1), P(u, yk + 1.27f, k), n, Mat.TrainStripe); b.Quad(P(u, yk + 1.27f, k), P(u, m1 + 0.12f, t1), P(u, rim, t1), P(u, rim, k), n, Mat.SteelWhite); _ = h0; continue;
                    }
                    b.Quad(P(u, y0, t0), P(u, y1, t1), P(u, m1, t1), P(u, m0, t0), n, Mat.Panel); b.Quad(P(u, m0, t0), P(u, m1, t1), P(u, m1 + 0.12f, t1), P(u, m0 + 0.12f, t0), n, Mat.TrainStripe); b.Quad(P(u, m0 + 0.12f, t0), P(u, m1 + 0.12f, t1), P(u, Up(t1 == shut ? shut + 0.01f : t1), t1), P(u, Up(t0 == shut ? shut + 0.01f : t0), t0), n, Mat.SteelWhite);
                }
                // its rim above the ground
                b.Box(MathF.Min(u, o), MathF.Max(u, o), -0.6f, rim, 0f, shut + wall, Mat.Concrete, 0.015f); b.Box(MathF.Min(u, o) - 0.03f, MathF.Max(u, o) + 0.03f, rim, rim + 0.05f, -0.03f, shut + wall + 0.03f, Mat.Coping, 0.012f);
            }
            // over the stair where the ground begins again: a beam with the name on it, behind it the ceiling
            float lip = Ceiling(shut); b.Quad(P(u0, lip, shut), P(u1, lip, shut), P(u1, rim, shut), P(u0, rim, shut), -Vector3.UnitZ, Mat.SteelWhite); b.Box(u0 - wall, u1 + wall, -0.6f, rim, shut, shut + wall, Mat.Concrete, 0.015f); b.Box(u0 - wall, u1 + wall, rim, rim + 0.05f, shut - 0.03f, shut + wall + 0.03f, Mat.Coping, 0.012f);
            b.Box(mid - 1.36f, mid + 1.36f, lip + 0.28f, lip + 0.98f, shut - 0.09f, shut, Mat.SteelDark, 0.01f); b.SignFace(P(mid, lip + 0.63f, shut - 0.096f), -Vector3.UnitZ, 2.56f, 0.64f, SignSubway); b.Quad(P(u0 + 0.1f, lip + 0.03f, shut - 0.004f), P(u1 - 0.1f, lip + 0.03f, shut - 0.004f), P(u1 - 0.1f, lip + 0.08f, shut - 0.004f), P(u0 + 0.1f, lip + 0.08f, shut - 0.004f), -Vector3.UnitZ, Mat.LedWhite);
            Vector3 dn = Vector3.Normalize(P(0f, -foot, -deep)); b.Quad(P(u0, lip, shut), P(u1, lip, shut), P(u1, Ceiling(foot), foot), P(u0, Ceiling(foot), foot), dn, Mat.SteelWhite); b.Quad(P(u0, high - deep, foot), P(u1, high - deep, foot), P(u1, high - deep, end), P(u0, high - deep, end), -Vector3.UnitY, Mat.SteelWhite);
            foreach (float u in new[] { mid - 1.05f, mid + 1.05f })
            {
                b.Quad(P(u - 0.06f, lip - 0.01f, shut + 0.3f), P(u + 0.06f, lip - 0.01f, shut + 0.3f), P(u + 0.06f, Ceiling(foot) - 0.01f, foot), P(u - 0.06f, Ceiling(foot) - 0.01f, foot), dn, Mat.LedWhite); b.Quad(P(u - 0.06f, high - deep - 0.01f, foot), P(u + 0.06f, high - deep - 0.01f, foot), P(u + 0.06f, high - deep - 0.01f, end - 0.3f), P(u - 0.06f, high - deep - 0.01f, end - 0.3f), -Vector3.UnitY, Mat.LedWhite);
            }
            b.Lamp(P(mid, lip - 0.35f, shut + 1.2f), 1f, true); b.Lamp(P(mid, high - deep - 0.25f, foot + 1.2f), 1.1f, true); b.Lamp(P(mid, high - deep - 0.25f, foot + 3.9f), 1.1f, true);
            // the end of what one sees: the way to the platforms, with posters on both sides
            b.Quad(P(u0, -deep, end), P(u1, -deep, end), P(u1, high - deep, end), P(u0, high - deep, end), -Vector3.UnitZ, Mat.Panel); b.SignFace(P(mid, 1.95f - deep, end - 0.02f), -Vector3.UnitZ, 3.0f, 0.75f, SignGates); if (b.Lod < 2) foreach (float u in new[] { mid - 1.2f, mid + 1.2f }) b.SignFace(P(u, 0.95f - deep, end - 0.02f), -Vector3.UnitZ, 0.8f, 1.16f, u < mid ? Poster1 : Poster2);
            if (b.Lod < 2) foreach (int g in new[] { -1, 1 }) for (int i = 0; i < 2; i++) { float u = (g < 0 ? u0 : u1) - g * 0.012f; b.SignFace(P(u, 1.35f - deep, foot + 1.6f + i * 2.0f), P(-g, 0f, 0f), 0.9f, 1.3f, (i + g) % 2 == 0 ? Poster2 : Poster1); }
        }

        /// <summary>One sheet, wood below and metal above, that swings up over the first step; slim frames hold it, glass between them.</summary>
        static void EntranceRoof(MeshBuilder b)
        {
            const float a = -2.7f, c = Annex.Shut + 0.75f, wall = Annex.Wall, rim = 0.5f, thick = 0.17f; float u0 = Annex.U0 - wall / 2f, u1 = Annex.U1 + wall / 2f, r0 = u0 - 0.55f, r1 = u1 + 0.55f, mid = (u0 + u1) / 2f; float Under(float t) => 2.55f + 1.25f * MathF.Pow(Math.Clamp((c - t) / (c - a), 0f, 1f), 1.9f);
            int n = b.Lod == 0 ? 18 : b.Lod == 1 ? 9 : 4; var poly = new List<Vector2>(); for (int i = 0; i <= n; i++) { float t = a + (c - a) * i / n; poly.Add(Q(t, Under(t))); } for (int i = n; i >= 0; i--) { float t = a + (c - a) * i / n; poly.Add(Q(t, Under(t) + thick)); }
            b.Extrude(poly, r0, r1, true, i => i < n ? Mat.Wood : i > n && i < poly.Count - 1 ? Mat.RoofMetal : Mat.SteelWhite, Mat.SteelWhite, true);
            // frames
            int k = 5; float first = 0.12f, last = Annex.Shut + wall / 2f; for (int i = 0; i <= k; i++)
            {
                float t = first + (last - first) * i / k; foreach (float u in new[] { u0, u1 }) b.Box(u - 0.05f, u + 0.05f, rim, Under(t) + 0.02f, t - 0.045f, t + 0.045f, Mat.SteelDark); if (b.Lod < 2) b.Box(u0 - 0.05f, u1 + 0.05f, Under(t) - 0.12f, Under(t) + 0.01f, t - 0.04f, t + 0.04f, Mat.SteelDark);
                if (i == k) continue; float q = first + (last - first) * (i + 1) / k;
                foreach (int g in new[] { -1, 1 }) { float u = g < 0 ? u0 : u1; b.Quad(P(u, rim + 0.08f, t + 0.06f), P(u, rim + 0.08f, q - 0.06f), P(u, 2.12f, q - 0.06f), P(u, 2.12f, t + 0.06f), P(g, 0f, 0f), Mat.Glass); foreach (float y in new[] { rim + 0.05f, 2.14f }) b.Box(u - 0.02f, u + 0.02f, y - 0.025f, y + 0.025f, t, q, Mat.SteelDark); }
            }
            // glass behind
            b.Quad(P(u0 + 0.06f, rim + 0.08f, last), P(u1 - 0.06f, rim + 0.08f, last), P(u1 - 0.06f, 2.12f, last), P(u0 + 0.06f, 2.12f, last), Vector3.UnitZ, Mat.Glass); foreach (float y in new[] { rim + 0.05f, 2.14f }) b.Box(u0, u1, y - 0.025f, y + 0.025f, last - 0.02f, last + 0.02f, Mat.SteelDark);
            // two lines of light in the wood
            foreach (float u in new[] { mid - 1.25f, mid + 1.25f })
            {
                int m = b.Lod == 0 ? 12 : 5; float t0 = a + 0.4f, t1 = c - 0.5f; for (int i = 0; i < m; i++) { float p = t0 + (t1 - t0) * i / m, q = t0 + (t1 - t0) * (i + 1) / m; b.Quad(P(u - 0.04f, Under(p) - 0.012f, p), P(u + 0.04f, Under(p) - 0.012f, p), P(u + 0.04f, Under(q) - 0.012f, q), P(u - 0.04f, Under(q) - 0.012f, q), -Vector3.UnitY, Mat.LedWarm); }
                foreach (float t in new[] { -1.3f, 2.2f, 5.6f }) b.Lamp(P(u, Under(t) - 0.35f, t), 1.0f);
            }
            // its name over the first step, on both sides, and on the side of the street
            float s = -1.5f, h = Under(s) - 0.52f; b.Box(mid - 1.62f, mid + 1.62f, h - 0.42f, h + 0.42f, s - 0.07f, s + 0.07f, Mat.SteelDark, 0.012f); foreach (int g in new[] { -1, 1 }) b.SignFace(P(mid, h, s + g * 0.076f), P(0f, 0f, g), 3.08f, 0.77f, SignSubway); foreach (float u in new[] { mid - 1.3f, mid + 1.3f }) b.Box(u - 0.02f, u + 0.02f, h + 0.42f, Under(s) + 0.03f, s - 0.02f, s + 0.02f, Mat.SteelDark);
            float tm = 1.75f, ym = 2.42f; b.Box(u1 + 0.06f, u1 + 0.17f, ym - 0.24f, ym + 0.24f, tm - 0.9f, tm + 0.9f, Mat.SteelDark, 0.01f); b.SignFace(P(u1 + 0.176f, ym, tm), Vector3.UnitX, 1.7f, 0.425f, SignSubway);
        }
    }
}
