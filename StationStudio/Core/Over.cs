using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The hall of an elevated station over a road: it hangs between the road and the viaduct, on beams across the road whose
    /// columns stand beside it. From the gates a bridge leads to a stair and a lift on either pavement.
    /// People walk here, so none of it may change once stations of this kind are in a save.
    /// </summary>
    public sealed class Over
    {
        /// <summary>From the street up to the hall's floor.</summary>
        public const float Least = 6.2f, Most = 14f;
        /// <summary>The farthest the columns may stand from the middle, and how near.</summary>
        public const float Widest = 24f;
        public static float Nearest(Layout plan) => Viaduct.HallX(plan) - 0.6f;
        /// <summary>From the columns to the lot, to the inner side of the stair and to its outer side; where the stair begins, along the track.</summary>
        public const float Lot = 0.5f, Stair0 = 0.9f, Stair1 = 3.6f, Landing1 = 6.0f, Begin = Well.GateZ - 1.75f, BeamZ = 7f;

        /// <summary>Height of the street from the track, in steps of 0.1 m.</summary>
        public readonly float Street;
        /// <summary>The columns from the middle of the track to the right and to the left, both more than zero.</summary>
        public readonly float Right, Left;

        /// <summary>
        /// Width of the pavement on the right and on the left where all of it stands on that: thinner columns along the kerb, the stair right beside them and the
        /// lift at the other end of the bridge, so that nothing reaches beyond the road. 0 = beside the road, as in all records before 0.81.
        /// </summary>
        public readonly float WalkRight, WalkLeft;

        public Over(float street, float right, float left, float walkRight = 0f, float walkLeft = 0f)
        {
            Street = MathF.Round(street * 10f) / 10f; Right = MathF.Round(right * 10f) / 10f; Left = MathF.Round(left * 10f) / 10f; WalkRight = MathF.Round(walkRight * 10f) / 10f; WalkLeft = MathF.Round(walkLeft * 10f) / 10f;
        }

        /// <summary>From the kerb to the middle of the columns on a pavement; the narrowest and the widest pavement that will do; so far beyond the road the lot begins, whose front has to be near its edge.</summary>
        public const float Kerb = 0.45f, LeastWalk = 3.3f, LeastPost = 1.5f /* for columns alone */, MostWalk = 7f, Behind = 1f;
        public float Walk(int side) => side > 0 ? WalkRight : WalkLeft;
        public bool OnWalk(int side) => Walk(side) > 0f;
        /// <summary>The outer edge of the pavement.</summary>
        public float Edge(int side) => Reach(side) - Kerb + Walk(side);
        /// <summary>The inner and the outer side of the stair, and the end of the bridge.</summary>
        public float StairIn(int side) => Reach(side) + (OnWalk(side) ? 0.5f : Stair0);
        public float StairOut(int side) => OnWalk(side) ? StairIn(side) + Math.Clamp(Walk(side) - 2.15f, 1.8f, Stair1 - Stair0) : Reach(side) + Stair1;
        public float BridgeEnd(int side, Layout plan) => OnWalk(side) ? MathF.Max(StairOut(side) + 0.06f, LiftX(side, plan) + 1f) : Reach(side) + Landing1;
        /// <summary>The middle of the lift: on a pavement beyond the bridge, along the kerb but beside the hall.</summary>
        public float LiftX(int side, Layout plan) => OnWalk(side) ? MathF.Max(Reach(side) + 0.9f, Viaduct.HallX(plan) + 1.35f) : Reach(side) + Stair1 + 1.25f;
        public const float LiftZ = Well.GateZ + 1.75f + 1.32f, LiftEnd = LiftZ + 1.3f;
        /// <summary>The columns no nearer than this when the stair stands on the pavement: it goes up beside the hall.</summary>
        public static float NearestWalk(Layout plan) => Viaduct.HallX(plan) - 0.2f;
        /// <summary>Is a pavement as wide as this wide enough for the stair and the lift, with the columns there?</summary>
        public static bool Room(float reach, float walk, Layout plan) => walk >= LeastWalk - 0.01f && walk <= MostWalk + 0.01f && reach >= NearestWalk(plan) - 0.06f && MathF.Max(reach + 2.4f, MathF.Max(reach + 0.9f, Viaduct.HallX(plan) + 1.35f) + 1.15f) <= reach - Kerb + walk + 0.06f;

        public float Reach(int side) => side > 0 ? Right : Left;
        /// <summary>The middle of the lot across the track.</summary>
        public float SquareX(int side) => OnWalk(side) ? Edge(side) + Behind - Walkways.LotDepth * 4f : Reach(side) + Lot + Walkways.LotDepth * 4f;
        /// <summary>The foot of the stairs, along the track (they go down towards its start).</summary>
        public static float FootZ(float floor, float street) => Begin - Walkways.StairRun(floor, street);
        /// <summary>The middle of the lot along the track.</summary>
        public static float SquareZ(float floor, float street) => FootZ(floor, street) - 3f;
        public bool Same(Over o) => o != null && o.Street == Street && o.Right == Right && o.Left == Left && o.WalkRight == WalkRight && o.WalkLeft == WalkLeft;
        public bool Fits(float floor, Layout plan) => floor - Street >= Least - 0.06f && floor - Street <= Most + 0.06f && MathF.Min(Right, Left) >= Nearest(plan) - 0.06f && MathF.Max(Right, Left) <= Widest + 0.06f && (WalkRight == 0f || WalkRight >= LeastPost - 0.01f && WalkRight <= MostWalk + 0.01f) && (WalkLeft == 0f || WalkLeft >= LeastPost - 0.01f && WalkLeft <= MostWalk + 0.01f);
    }

    public sealed partial class Walkways
    {
        public static float StairRun(float top, float bottom) => Steps(top, bottom).End;

        /// <summary>From the gates over the bridge and down to the pavement; returns the node at the outer side of the gates.</summary>
        int FromStreet(StationSpec s, int side)
        {
            Over o = s.Over; float street = o.Street, x = side * (o.StairIn(side) + o.StairOut(side)) / 2f, z0 = Over.Begin; Flight f = Steps(s.Floor, street);
            Vector3 At(float t, float y) => new Vector3(x, y - _line.Rise(z0 - t), z0 - t); Vector3 On(float a, float z) => new Vector3(a, s.Floor - _line.Rise(z), z);
            int outside = Node(), corner = Node(), top = Node(), a1 = Node(), b1 = Node(), c1 = Node(), foot = Node();
            Link(outside, corner, On(side * (Viaduct.HallX(s.Plan) + 0.2f), Well.GateZ), On(x, Well.GateZ)); Link(corner, top, On(x, Well.GateZ), At(0f, s.Floor));
            Link(top, a1, At(0f, s.Floor), At(f.LandingTop, f.LandingY)); Link(a1, b1, At(f.LandingTop, f.LandingY), At(f.LandingBottom, f.LandingY));
            Link(b1, c1, At(f.LandingBottom, f.LandingY), At(f.End, street)); Link(c1, foot, At(f.End, street), At(f.End + 1f, street));
            if (o.OnWalk(side))
            {
                // On the pavement: people walk from the foot of the stair to a path that ends inside it, beyond its middle line, where the game joins it.
                // Nothing is paved, and all of it stays on the road's own ground, so that lots beside the road stay free.
                float edge = o.Edge(side), kerb = edge - o.Walk(side), z1 = z0 - f.End; Vector3 W(float d, float z) => M(side * d, street - _line.Rise(z), z);
                Squares.Add(new[] { W(kerb + 1f, z1 - 5f), W(kerb + 1f, z1 + 0.1f), W(edge - 0.05f, z1 + 0.1f), W(edge - 0.05f, z1 - 5f) }); OnRoad = true;
                Vector3 a = W(edge - 0.25f, z1 - 3f), d = W(kerb + 0.6f, z1 - 3f); a.Y = d.Y = side == Front ? 0f : (a.Y + d.Y) / 2f; Paths.Add(new Ground { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, Level = true });
                return outside;
            }
            // the square lies beyond the foot of the stair, and its path leads to the road, back towards the track
            float r = o.Reach(side) + Over.Lot, deep = LotDepth * 8f, middle = Over.SquareZ(s.Floor, street), first = middle - LotWidth * 4f + 0.3f, last = z0 - f.End + 0.1f;
            Vector3 G(float d, float z) => M(side * d, street - _line.Rise(z), z);
            Squares.Add(new[] { G(r + 0.3f, first), G(r + 0.3f, last), G(r + deep - 0.3f, last), G(r + deep - 0.3f, first) }); if (o.OnWalk(-side)) Floors.Add(Squares[Squares.Count - 1]);
            // the lift to the street stands beside the upper end of the stair, see OverStreet
            float lift = o.LiftX(side, s.Plan), near = lift - 1.1f, far = MathF.Max(lift + 1.1f, r + 1.5f); Lifts.Add(new[] { G(near, last - 1f), G(near, z0 + 1.4f), G(far, z0 + 1.4f), G(far, last - 1f) });
            Vector3 p = G(r + 2.4f, middle - 2.5f), q = G(r, middle - 2.5f); if (side == Front) p.Y = q.Y = 0f; Paths.Add(new Ground { A = p, B = Vector3.Lerp(p, q, 1f / 3f), C = Vector3.Lerp(p, q, 2f / 3f), D = q, Level = true });
            return outside;
        }

        void OverDoors(StationSpec s)
        {
            float middle = Over.SquareZ(s.Floor, s.Over.Street), x = s.Over.SquareX(Front);
            if (s.Over.OnWalk(Front)) { x = s.Over.Edge(Front) - 0.8f; middle += 1.5f; foreach (float z in new[] { middle, middle - 2.5f }) Doors.Add(At(Front * x, s.Over.Street - _line.Rise(z), z, -Front)); return; }
            foreach (float z in new[] { middle - 0.5f, middle - 5f }) Doors.Add(At(Front * x, s.Over.Street - _line.Rise(z), z, -Front));
        }
    }

    public static partial class ModernStation
    {
        /// <summary>What a hall over a road has instead of the ground: a slab on beams and columns, bridges, stairs and lifts.</summary>
        static void OverStreet(MeshBuilder b, StationSpec s)
        {
            Over o = s.Over; Layout plan = s.Plan; float X = Viaduct.HallX(plan), Z = Viaduct.End(s.Extra), f = s.Floor, low = o.Street, under = f - 0.38f; b.X = Matrix4x4.Identity; b.Level = true;
            b.Box(-X - 0.05f, X + 0.05f, under, f + 0.018f, -Z - 0.05f, Z + 0.05f, Mat.Concrete, 0f, MeshBuilder.Skip.PosY);
            foreach (int g in new[] { -1, 1 }) { b.Box(-X - 0.12f, X + 0.12f, under - 0.12f, f + 0.03f, g * (Z + 0.05f), g * (Z + 0.13f), Mat.SteelWhite, 0.01f); b.Box(g * (X + 0.05f), g * (X + 0.13f), under - 0.12f, f + 0.03f, -Z - 0.13f, Z + 0.13f, Mat.SteelWhite, 0.01f); }
            var beams = new List<float> { -Over.BeamZ, Over.BeamZ }; if (s.Extra > 6f) { beams.Add(-Z + 1.5f); beams.Add(Z - 1.5f); }
            foreach (float z in beams)
            {
                if (b.Classic) { StreetBeam(b, o, z, f, low, under); continue; }
                b.Box(-o.Left - (o.OnWalk(-1) ? 0.45f : 0.75f), o.Right + (o.OnWalk(1) ? 0.45f : 0.75f), f - 1.35f, under + 0.01f, z - 0.5f, z + 0.5f, Mat.Concrete, 0.06f);
                foreach (float x in new[] { -o.Left, o.Right }) { float thick = o.OnWalk(x > 0f ? 1 : -1) ? 0.40f : 0.55f; b.Cylinder(P(x, low - 1.5f, z), P(x, f - 1.34f, z), thick, Mat.Concrete, thick, 28); b.Cylinder(P(x, low - 0.2f, z), P(x, low + 1.0f, z), thick + 0.02f, Mat.SteelDark, thick + 0.02f, 28); }
            }
            // light on the road below
            for (float z = -Z + 2f; z < Z; z += 5f) foreach (float x in new[] { -X * 0.5f, X * 0.5f }) if (!beams.Exists(q => MathF.Abs(q - z) < 0.9f)) if (b.Classic) { if (b.Lod < 2) RoofLamp(b, x, under, z); } else LightLine(b, x, 0.08f, under - 0.012f, z - 0.8f, z + 0.8f, new List<Hole>());
            foreach (int g in new[] { -1, 1 })
            {
                if (g != s.Front && !s.Back) continue;
                b.X = g > 0 ? Matrix4x4.Identity : Matrix4x4.CreateScale(-1, 1, 1); float x0 = o.StairIn(g), x1 = o.StairOut(g), end = o.BridgeEnd(g, plan), z0 = Over.Begin, z1 = Well.GateZ + 1.75f, wall = f + 0.02f; bool walk = o.OnWalk(g); float lift = o.LiftX(g, plan);
                b.Box(X, end, under, f + 0.018f, z0, z1, Mat.Concrete, 0f, MeshBuilder.Skip.PosY); b.Quad(P(X, wall, z0), P(end, wall, z0), P(end, wall, z1), P(X, wall, z1), Vector3.UnitY, Mat.FloorTile);
                b.Box(X + 0.1f, end + 0.08f, under - 0.12f, f + 0.03f, z1, z1 + 0.08f, Mat.SteelWhite, 0.01f); b.Box(end, end + 0.08f, under - 0.12f, f + 0.03f, z0 - 0.05f, z1 + 0.08f, Mat.SteelWhite, 0.01f);
                if (!walk) Guard(b, P(X + 0.1f, wall, z1 - 0.06f), P(end - 0.06f, wall, z1 - 0.06f)); else { Guard(b, P(X + 0.1f, wall, z1 - 0.06f), P(lift - 1.02f, wall, z1 - 0.06f)); Guard(b, P(lift + 1.02f, wall, z1 - 0.06f), P(end - 0.06f, wall, z1 - 0.06f)); }
                Guard(b, P(end - 0.06f, wall, z1 - 0.06f), P(end - 0.06f, wall, z0 + 0.1f)); if (x0 - X > 0.4f) Guard(b, P(x0 - 0.08f, wall, z0 + 0.06f), P(X + 0.1f, wall, z0 + 0.06f));
                // a roof over the bridge, from the one over the way in
                float top = f + 3.05f, from = X + 1.9f, eave = walk ? 0.15f : 0.3f; if (end - from > 0.5f)
                {
                    b.Box(from, end + eave, top, top + 0.20f, z0 - 0.35f, z1 + 0.35f, Mat.SteelWhite, 0.02f); b.UVOrigin = Q(from, z0); b.Quad(P(from + 0.05f, top - 0.004f, z0 - 0.3f), P(from + 0.05f, top - 0.004f, z1 + 0.3f), P(end + eave - 0.05f, top - 0.004f, z1 + 0.3f), P(end + eave - 0.05f, top - 0.004f, z0 - 0.3f), -Vector3.UnitY, Mat.Wood); b.UVOrigin = Vector2.Zero;
                    if (!b.Classic) LightAcross(b, (z0 + z1) / 2f, from + 0.4f, end - 0.2f, top - 0.012f); else if (b.Lod < 2) RoofLamp(b, (from + end) / 2f, top - 0.004f, (z0 + z1) / 2f); b.LampRow(P(from + 0.5f, top - 0.1f, (z0 + z1) / 2f), P(end - 0.5f, top - 0.1f, (z0 + z1) / 2f), 4f, 0.8f);
                    if (walk) b.Beam(P(end - 0.08f, f, (z0 + z1) / 2f), P(end - 0.08f, top + 0.02f, (z0 + z1) / 2f), 0.12f, 0.12f, Mat.SteelWhite);
                    else foreach (float x in new[] { MathF.Max(from + 0.3f, x0 - 0.3f), end - 0.1f }) b.Beam(P(x, f, z1 - 0.1f), P(x, top + 0.02f, z1 - 0.1f), 0.12f, 0.12f, Mat.SteelWhite);
                }
                Stair(b, x0, x1, z0, -1, f, low, false); ExitDown(b, P((x0 + x1) / 2f, f + 2.42f, z0 + 0.35f), MathF.Min(2.4f, x1 - x0 - 0.1f), 0.33f);
                if (!walk) LiftTower(b, lift, z0 - 1.25f, low, f);
                else
                {
                    // its doors look at the bridge from the other side; the pavement may be a little lower there than at the foot of the stair
                    b.X = Matrix4x4.CreateScale(g, 1, -1); LiftTower(b, lift, -Over.LiftZ, low, f); b.X = g > 0 ? Matrix4x4.Identity : Matrix4x4.CreateScale(-1, 1, 1);
                    b.Box(lift - 1.13f, lift + 1.13f, low - 0.9f, low + 0.04f, Over.LiftZ - 1.23f, Over.LiftZ + 1.23f, Mat.Concrete, 0.01f);
                }
                // legs of the bridge and of the stair, which stand on the pavement
                if (!walk) b.Cylinder(P(end - 0.5f, low - 1.2f, z1 - 0.5f), P(end - 0.5f, under, z1 - 0.5f), 0.25f, Mat.SteelWhite, 0.25f, 20);
                float rise = f - low; int n = (int)MathF.Ceiling(rise / 0.165f), n1 = n / 2; float step = rise / n, landing = n1 * 0.30f;
                foreach (var (t, y) in new[] { (landing * 0.5f, f - step - (n1 - 1) * step * 0.5f), (landing + 0.6f, f - n1 * step), (landing + 1.2f + landing * 0.5f, f - n1 * step - (n1 - 1) * step * 0.5f) })
                    if (y - low > 1.6f) foreach (float x in new[] { x0 + 0.3f, x1 - 0.3f }) b.Beam(P(x, low - 0.8f, z0 - t), P(x, y - 0.33f, z0 - t), 0.18f, 0.18f, Mat.SteelWhite);
            }
            b.X = Matrix4x4.Identity;
        }

        /// <summary>A lamp under a ceiling: white glass in a frame.</summary>
        static void RoofLamp(MeshBuilder b, float x, float y, float z) { b.Box(x - 0.24f, x + 0.24f, y - 0.10f, y + 0.02f, z - 0.24f, z + 0.24f, ClassicArt.Bronze, 0.015f, MeshBuilder.Skip.PosY); b.Box(x - 0.18f, x + 0.18f, y - 0.15f, y - 0.08f, z - 0.18f, z + 0.18f, Mat.LedSoft, 0.02f, MeshBuilder.Skip.PosY); }

        /// <summary>A line of light across the track.</summary>
        static void LightAcross(MeshBuilder b, float z, float x0, float x1, float y) { if (x1 - x0 > 0.3f) b.Quad(P(x0, y, z - 0.05f), P(x0, y, z + 0.05f), P(x1, y, z + 0.05f), P(x1, y, z - 0.05f), -Vector3.UnitY, Mat.LedWhite); }
    }
}
