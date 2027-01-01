using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    // The classic hall over tracks in a cutting: the ground is right under its floor. It lies along the tracks, without a storey below; one goes in
    // between the columns, over steps as wide as they are.
    public sealed partial class GrandHall
    {
        /// <summary>The tracks lie in a cutting.</summary>
        public readonly bool Dug;
        /// <summary>By how much its stairs to the platforms are longer than usual.</summary>
        public readonly float Longer;
        /// <summary>From the head to the foot of a stair so high, see Flight.</summary>
        static float FlightEnd(float rise) => ((int)MathF.Ceiling(rise / 0.165f) - 1) * 0.3f + 1.2f;
        /// <summary>The highest the steps before it may be.</summary>
        public const float MostSteps = 4.6f;
        const float Tread = 0.34f, Rest = 1.5f; const int Unbroken = 14;

        static int Risers(float rise) => Math.Max(1, (int)MathF.Ceiling(rise / 0.16f - 1e-3f));
        /// <summary>How far steps of this height go out from the porch.</summary>
        public static float Run(float rise) { int n = Risers(rise); return (n - 1) * Tread + (n > Unbroken ? Rest : 0f); }
        /// <summary>The steps from the porch down, the ground last: how far out each one begins and ends, and its height under the porch.</summary>
        public static IEnumerable<(float From, float To, float Down)> Steps(float rise)
        {
            int n = Risers(rise); float at = 0f; for (int i = 1; i < n; i++) { float to = at + Tread + (n > Unbroken && i == n / 2 ? Rest : 0f); yield return (at, to, rise * i / n); at = to; } yield return (at, at, rise);
        }

        /// <summary>What a cutting needs before its building: the steps, with a little room at their foot.</summary>
        static float Before2(float rise) => rise > 0f ? Run(rise) + 0.8f : 0f;
        /// <summary>How high its floor is over the ground where people come in; 0 = it is not over a cutting.</summary>
        public static float RiseOf(Cut cut, float floor, float street, float streetBack, bool back) => cut == null ? 0f : MathF.Max(0.02f, MathF.Max(floor - street, back ? floor - streetBack : 0f));

        /// <summary>The middle of the way along the great hall, from the doors to the stairs.</summary>
        public float Lobby => RoomX - 2.2f;
        public float Rise(int side) => Floor - Ground(side);
    }

    public sealed partial class Walkways
    {
        /// <summary>From the square up the steps, through the doors in the middle and along the hall to the row before the stairs. Gives the ends of that row.</summary>
        void OverSteps(GrandHall g, int side, Func<float, float, float, Vector3> T, Action<int, int, Vector3, Vector3> go, List<(float Z, int N)> rows)
        {
            float low = g.Ground(side), y = g.Floor, face = g.Face(side), rise = y - low, run = GrandHall.Run(rise); int door = Node(), foot = Node(), at = foot; Vector3 last = T(side * (face + run + 0.5f), low, 0f);
            go(door, foot, T(side * (SquareX0 + 0.9f), low, 0f), last); Square(side);
            // up in one piece, or in three round the landing
            var steps = GrandHall.Steps(rise).ToList(); var corners = new List<(float O, float Down)>(); foreach (var (from, to, down) in steps) if (to - from > 1f) { corners.Add((to, down)); corners.Add((from, down)); } corners.Add((0f, 0f));
            foreach (var (o, down) in corners) { int n = Node(); Vector3 p = T(side * (face + o), y - down, 0f); go(at, n, last, p); at = n; last = p; }
            int inner = Node(); Vector3 mid = T(side * g.Lobby, y, 0f); go(at, inner, last, mid);
            var all = new List<(float Z, int N)>(rows) { (0f, inner) }; all.Sort((a, b) => a.Z.CompareTo(b.Z)); for (int i = 1; i < all.Count; i++) go(all[i - 1].N, all[i].N, T(side * g.Lobby, y, all[i - 1].Z), T(side * g.Lobby, y, all[i].Z));
        }
    }

    static partial class ClassicHall
    {
        /// <summary>The way in of a plain back: the bays in the middle.</summary>
        static bool Middle(float x) => MathF.Abs(x) < 7f;

        /// <summary>Steps of stone before a front between two blocks with lamps. k: the frame of the front; from: where they begin, as z in it; half: how wide on either side; low: the ground.</summary>
        public static void StepsDown(ClassicKit k, float from, float half, float low, float block)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float rise = F - low, run = GrandHall.Run(rise); k.Plan(); const float wide = 1.5f; float bev = near ? 0.03f : 0f;
            if (far) { b.Quad(V(-half, F, from), V(half, F, from), V(half, low, from - run - 0.3f), V(-half, low, from - run - 0.3f), Vector3.Normalize(V(0, 1, -0.5f)), Mat.StairTread); }
            else
            {
                float before = 0f; foreach (var (a, c, down) in GrandHall.Steps(rise))
                {
                    b.Quad(V(-half, F - down - (a == c ? 0.4f : 0f), from - a), V(half, F - down - (a == c ? 0.4f : 0f), from - a), V(half, F - before, from - a), V(-half, F - before, from - a), V(0, 0, -1), Mat.StairTread);
                    if (near) b.Box(-half + 0.02f, half - 0.02f, F - before - 0.03f, F - before + 0.004f, from - a - 0.004f, from - a + 0.05f, Mat.NosingDark, 0f, MeshBuilder.Skip.NegX | MeshBuilder.Skip.PosX | MeshBuilder.Skip.NegY);
                    if (c > a) b.Quad(V(-half, F - down, from - a), V(half, F - down, from - a), V(half, F - down, from - c), V(-half, F - down, from - c), V(0, 1, 0), Mat.StairTread); before = down;
                }
            }
            if (block > 0f) b.Quad(V(-half, F, from), V(half, F, from), V(half, F, block), V(-half, F, block), V(0, 1, 0), Mat.StairTread);      // up to the wall, where no porch is
            // the blocks at both ends: high beside the upper half, lower beside the rest
            float turn = run * 0.5f + 0.3f, mid = F - rise * 0.5f + 0.16f; bool two = rise > 1.2f; float end = run + 0.45f; if (!two) { turn = end; }
            foreach (int g in new[] { -1, 1 })
            {
                float l = MathF.Min(g * half, g * (half + wide)), r = l + wide; void Block(float z0, float z1, float top) { b.Box(l, r, low - 0.6f, top - 0.22f, z0, z1, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY | MeshBuilder.Skip.PosZ); b.Box(l - 0.08f, r + 0.08f, top - 0.22f, top, z0 - 0.08f, z1, A.Stone, bev, MeshBuilder.Skip.PosZ); }
                Block(from - turn, block, F + 0.12f); if (two) Block(from - end, from - turn, mid); if (far) continue;
                float x = (l + r) / 2f, z = from - turn + 0.75f; const float y = F + 0.12f; b.Box(x - 0.36f, x + 0.36f, y, y + 0.5f, z - 0.36f, z + 0.36f, A.Stone, bev, MeshBuilder.Skip.NegY); b.Cylinder(V(x, y + 0.5f, z), V(x, y + 2.5f, z), 0.09f, A.Bronze, 0.07f, 10); b.Cylinder(V(x, y + 0.5f, z), V(x, y + 0.72f, z), 0.24f, A.Bronze, 0.1f, 12); b.Cylinder(V(x, y + 2.5f, z), V(x, y + 2.58f, z), 0.28f, A.Bronze, -1, 12); b.Sphere(V(x, y + 2.84f, z), 0.27f, Mat.LedSoft, near ? 12 : 8, near ? 6 : 4, V(1f, 1f, 1f)); b.Lamp(V(x, y + 2.9f, z), 0.9f);
            }
            if (far || rise < 0.7f) return;
            // rails for the hand, beside the bay in the middle and farther out
            foreach (float x in half > 12f ? new[] { -15.5f, -9.3f, -3.1f, 3.1f, 9.3f, 15.5f } : new[] { -3.1f, 3.1f })
            {
                if (MathF.Abs(x) > half - 1f) continue; var path = new List<Vector3> { V(x, F + 0.9f, from + 0.35f), V(x, F + 0.9f, from) }; foreach (var (a, c, down) in GrandHall.Steps(rise)) if (c - a > 1f) { path.Add(V(x, F - down + 0.9f, from - a)); path.Add(V(x, F - down + 0.9f, from - c)); } path.Add(V(x, low + 0.9f, from - run)); path.Add(V(x, low + 0.9f, from - run - 0.35f));
                b.Tube(path, 0.028f, A.Bronze, 8); for (int i = 0; i + 1 < path.Count; i++) { int n = Math.Max(1, (int)MathF.Round((path[i + 1] - path[i]).Length() / 1.6f)); for (int j = i == 0 ? 0 : 1; j <= n; j++) { Vector3 p = Vector3.Lerp(path[i], path[i + 1], j / (float)n); b.Cylinder(p - V(0, 0.95f, 0), p, 0.02f, A.Bronze, -1, 6, false); } }
            }
        }
    }
}
