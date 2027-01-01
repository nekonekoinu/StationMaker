using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>One station over another: whether there is room between them.</summary>
    public static class Crossing
    {
        public enum Why { /* nothing in the way */ None, /* at nearly the same height */ Same, /* the upper tracks would hit the lower station */ Low, /* the upper station's hall, stairs or square is on the lower one */ Hall, /* a column of the upper one is */ Column }

        /// <summary>Tracks this much apart are no crossing.</summary>
        public const float Least = 6f;
        /// <summary>Two that become one station have to be this much apart: tracks 10 m up with a little for uneven ground.</summary>
        public const float Joined = 9.5f;
        /// <summary>The game's own viaduct reaches so far down from the tracks.</summary>
        public const float Deck = -Viaduct.DeckUnder + 0.15f;

        /// <summary>Every square metre a station covers, with the highest point there, in map coordinates; and its squares.</summary>
        public sealed class Footing
        {
            public readonly Dictionary<int, Vector3> High = new Dictionary<int, Vector3>();
            public readonly List<Vector3[]> Squares = new List<Vector3[]>();
            /// <summary>At which heights there is something, not only the highest: one bit for every 75 cm, from 24 m under the tracks.</summary>
            readonly Dictionary<int, ulong> _levels = new Dictionary<int, ulong>(); readonly float _lowest; readonly int _x, _z;
            /// <summary>A square metre of the map, counted from the station: many are looked up, and a pair of numbers takes the game long to look up.</summary>
            int Cell(int x, int z) => unchecked((x - _x) << 16 | (z - _z) & 0xffff);
            /// <summary>The square metres where something is, in the map.</summary>
            public IEnumerable<(int X, int Z)> Cells() { foreach (int k in High.Keys) yield return (_x + (k >> 16), _z + (short)k); }

            /// <param name="below">Only what is lower than this in the map: for walking under what is higher.</param>
            public Footing(StationShape s, float below = float.MaxValue)
            {
                Mesh m = ModernStation.Build(s, 1, true); Alignment line = s.Line; _lowest = line.Origin.Y - 24f; _x = (int)MathF.Floor(line.Origin.X); _z = (int)MathF.Floor(line.Origin.Z); float c = MathF.Cos(line.Heading), n = MathF.Sin(line.Heading);
                void Put(Vector3 p) { Vector3 q = line.Origin + new Vector3(p.X * c + p.Z * n, p.Y, -p.X * n + p.Z * c); if (q.Y > below) return; int k = Cell((int)MathF.Floor(q.X), (int)MathF.Floor(q.Z)); if (!High.TryGetValue(k, out Vector3 o) || o.Y < q.Y) High[k] = q; int level = (int)MathF.Floor((q.Y - _lowest) / 0.75f); if (level >= 0 && level < 64) { _levels.TryGetValue(k, out ulong all); _levels[k] = all | 1UL << level; } }
                for (int i = 0; i < m.V.Count; i += 3)
                {
                    Vector3 a = m.V[i].P, b = m.V[i + 1].P, d = m.V[i + 2].P; float size = MathF.Max((a - b).Length(), MathF.Max((b - d).Length(), (d - a).Length())); if (size < 0.9f) { Put(a); Put(b); Put(d); continue; }
                    int k = Math.Min(60, 1 + (int)(size / 0.9f)); for (int u = 0; u <= k; u++) for (int v = 0; v <= k - u; v++) Put(a + (b - a) * (u / (float)k) + (d - a) * (v / (float)k));
                }
                if (s.Works) { var w = new Walkways(s); foreach (Vector3[] a in w.Squares) Squares.Add(Array.ConvertAll(a, w.ToMap)); }
            }

            /// <summary>Is a place on the ground taken, or nearer to something than "more"? What ends well below it does not count.</summary>
            public bool Covers(Vector3 p, float more)
            {
                int r = (int)MathF.Ceiling(more), x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
                for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) if (High.TryGetValue(Cell(x + i, z + j), out Vector3 q) && q.Y > p.Y - 3f && Away(p.X, x + i) < more && Away(p.Z, z + j) < more) return true;
                foreach (Vector3[] a in Squares) if (MathF.Abs(a[0].Y - p.Y) < Least && Passage.Inside(a, p, more)) return true; return false;
            }
            /// <summary>Can nobody walk here any more: something of the station is at the height of people, or a square of it?</summary>
            public bool Shuts(Vector3 p)
            {
                if (_levels.TryGetValue(Cell((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)), out ulong all))
                    for (int i = Math.Max(0, (int)MathF.Floor((p.Y - 1f - _lowest) / 0.75f)); i < 64 && _lowest + i * 0.75f < p.Y + 3.4f; i++) if ((all >> i & 1UL) != 0UL) return true;
                foreach (Vector3[] a in Squares) if (MathF.Abs(a[0].Y - p.Y) < Least && Passage.Inside(a, p)) return true; return false;
            }
            /// <summary>Does something of the station stand here, from what one steps over up?</summary>
            public bool Stands(Vector3 p, float more) => Highest(p, more) > p.Y + 0.7f;

            /// <summary>The highest thing of the station here, or far below everything.</summary>
            public float Highest(Vector3 p, float more)
            {
                float top = float.MinValue;
                int r = (int)MathF.Ceiling(more), x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
                for (int i = -r; i <= r; i++) for (int j = -r; j <= r; j++) if (High.TryGetValue(Cell(x + i, z + j), out Vector3 q) && Away(p.X, x + i) < more && Away(p.Z, z + j) < more) top = MathF.Max(top, q.Y); return top;
            }
            static float Away(float p, int cell) => MathF.Max(0f, MathF.Max(cell - p, p - cell - 1f));
        }

        /// <summary>Is a place on a station's platforms or tracks, seen from above? "up": from its tracks.</summary>
        public static bool On(StationShape s, Survey line, Vector3 p, float more, out float up)
            => line.Locate(p, out float x, out up, out float z, more, Reach(s, more)) && MathF.Abs(x) < Survey.Half(s.Plan, z) + more;

        /// <summary>What is much farther from the line than its edge is off the station: most places looked at are.</summary>
        static float Reach(StationShape s, float more) => s.Plan.Spread == null ? Survey.Half(s.Plan) + 2f * MathF.Max(more, 0f) + 12f : float.MaxValue;

        /// <summary>"ours" is about to be built, "other" stands. "more": by how much the tracks are too near to each other. "foot": where a station is, kept by the caller.</summary>
        /// <param name="rear">the back of our hall is to be right at the platform of the other</param>
        public static Why Look(StationShape ours, StationShape other, Func<StationShape, Footing> foot, out float more, bool rear = false)
        {
            more = 0f; Alignment a = ours.Line, b = other.Line; float dx = b.Origin.X - a.Origin.X, dz = b.Origin.Z - a.Origin.Z;
            if (MathF.Sqrt(dx * dx + dz * dz) > (a.Length + b.Length) / 2f + MathF.Abs(a.Mid) + MathF.Abs(b.Mid) + 120f + ours.Plan.Shift + other.Plan.Shift) return Why.None;
            Survey its = new Survey(b), own = new Survey(a); float low = float.MaxValue, high = float.MinValue; int n = Math.Max(1, (int)MathF.Ceiling(a.Length / 2.5f)); float near = Reach(other, -0.25f) + 1f;
            for (int i = 0; i <= n; i++)
            {
                float z = a.Z0 + a.Length * i / n, half = Survey.Half(ours.Plan, z); if (its.Away(StationShape.ToMap(a, a.Map(new Vector3(0f, 0f, z)))) > near + half) continue; int parts = Math.Max(2, (int)MathF.Ceiling(half / 9.5f));
                for (int k = -parts; k <= parts; k++) if (On(other, its, StationShape.ToMap(a, a.Map(new Vector3(half * k / parts, 0f, z))), -0.25f, out float up)) { low = MathF.Min(low, up); high = MathF.Max(high, up); }
            }
            if (high < low) return Below(ours, other, foot) ?? Below(other, ours, foot) ?? Why.None;
            if (low < Least && high > -Least) return Why.Same;
            bool over = low > 0f; StationShape top = over ? ours : other, under = over ? other : ours; Survey above = over ? own : its;
            float worst = 0f; foreach (Vector3 p in foot(under).High.Values) if (On(top, above, p, 0.3f, out float d)) worst = MathF.Max(worst, d + Deck);
            if (under.Shut) worst = MathF.Max(worst, Joined - MathF.Min(MathF.Abs(low), MathF.Abs(high)));      // the game's wires pass between the two
            if (worst > 0f) { more = worst; return Why.Low; }
            return Below(top, under, foot, rear) ?? Why.None;
        }

        /// <summary>What an elevated station has on the ground, on the platforms or tracks of another one?</summary>
        static Why? Below(StationShape top, StationShape under, Func<StationShape, Footing> foot, bool rear = false)
        {
            if (!top.AnyElevated) return null; var near = new Survey(under.Line); bool any = false;
            foreach (StationShape.Section o in top.Sections) for (float z = o.Line.Z0; z <= o.Line.Z1 && !any; z += 8f) any = On(under, near, StationShape.ToMap(o.Line, o.Line.Map(new Vector3(0f, 0f, z))), 60f, out _);
            if (!any) return null; Footing taken = foot(under);
            if (top.Raised != null && top.Spec.Dress.Posts?.None != true)
            {
                // the lower one of two crossing stations that are both elevated: nothing but its columns comes down
                Alignment own = top.Bent; List<Vector3> stone = ModernStation.StoneSpots(top.Spec); if (stone != null) foreach (Vector3 q in stone) { Vector3 p = own.Map(new Vector3(q.X, 0f, q.Z)); p.Y = q.Y; if (taken.Covers(StationShape.ToMap(own, p), 0.2f)) return Why.Column; } float[] rows = Viaduct.Rows(top.Spec); Posts posts = top.Spec.Dress.Posts;
                for (int i = 0; i < rows.Length; i++) if (!float.IsNaN(top.Raised[i])) foreach (Layout.Platform q in top.Plan.Platforms)
                {
                    Vector3 p = own.Map(new Vector3(ColumnX(q, posts), 0f, rows[i])); p.Y = top.Raised[i]; if (taken.Covers(StationShape.ToMap(own, p), 0.11f + (posts ?? Posts.Usual).Along)) return Why.Column;
                }
            }
            foreach (StationShape.Section o in top.Sections)
            {
                if (!o.High) continue; float half = Viaduct.HallX(o.Plan) + 0.5f, end = Viaduct.End(o.Spec.Extra) + 0.5f; Alignment own = o.Bent;
                if (o.Bare) end = -1f; else if (!o.Spec.Inside) foreach (Viaduct.Climb c in new Viaduct(o.Spec).Stairs) end = MathF.Max(end, MathF.Min(c.Top, c.Foot + 14f));      // people walk under what is higher
                Vector3 Ground(float x, float y, float z) { Vector3 p = own.Map(new Vector3(x, 0f, z)); p.Y = y; return StationShape.ToMap(own, p); }
                for (float z = -end; z <= end; z += 1.5f) for (float x = -half; x <= half; x += 1.5f) if (taken.Covers(Ground(x, o.Floor, z), 0.3f)) return Why.Hall;
                if (o.Spec.Over != null)
                {
                    Over r = o.Spec.Over; foreach (int side in new[] { 1, -1 }) { bool walk = r.OnWalk(side); float to = walk ? r.Edge(side) : r.Reach(side) + (side == o.Front || o.Back ? 8.5f : 0.8f), low = Over.SquareZ(o.Floor, r.Street) - (walk ? 2f : 8f); for (float z = side == o.Front || o.Back ? low : -8f; z <= (walk ? Over.LiftEnd : 9f); z += 1.5f) for (float x = r.Reach(side) - 0.8f; x <= to; x += 1.5f) if (taken.Covers(Ground(side * x, r.Street, z), 0.3f)) return Why.Hall; }
                }
                else if (o.Spec.Toward != 0) { var door = new EndDoor(o.Spec); for (float x = -8f; x <= 8f; x += 1.6f) for (float d = 0f; d <= EndDoor.Reach; d += 1.6f) if (taken.Covers(Ground(door.X + x, o.Floor, door.Side * (door.End + d)), 0.3f)) return Why.Hall; }
                if (o.Spec.Over == null && !o.Bare) foreach (int side in new[] { o.Front, -o.Front }) { if (!o.Spec.Exit(side) || ModernStation.IsTurned(o.Spec, side) /* below */) continue; for (float z = Walkways.SquareZ0(true, o.Spec.Extra); z <= Walkways.SquareZ1(true, o.Spec.Extra); z += 1.6f) for (float d = 0f; d <= 8f; d += 1.6f) if (taken.Covers(Ground(side * (o.Plan.SquareX0 + o.Spec.Aside(side) + d), o.Floor, z), 0.3f)) return Why.Hall; }
                if (o.Spec.Flank is Flank flank) foreach (Vector3 p in flank.Places(own, rear)) { Vector3 q = p; q.Y = o.Floor; if (taken.Covers(StationShape.ToMap(own, q), 0.3f)) return Why.Hall; }
                List<Vector3> stones = ModernStation.StoneSpots(o.Spec); if (stones != null) foreach (Vector3 q in stones) if (taken.Covers(Ground(q.X, q.Y, q.Z), 0.2f)) return Why.Column; if (o.Spec.Over != null && stones != null) continue;
                float[] rows = Viaduct.Rows(o.Spec);
                for (int i = 0; i < rows.Length; i++) if (!float.IsNaN(o.Ground[i])) foreach (Layout.Platform q in o.Plan.Platforms) if (taken.Covers(Ground(ColumnX(q, o.Spec.Dress.Posts), o.Ground[i], rows[i]), 0.11f + (o.Spec.Dress.Posts ?? Posts.Usual).Along)) return Why.Column;
            }
            return null;
        }

        /// <summary>Where the columns of an elevated platform stand.</summary>
        public static float ColumnX(Layout.Platform q, Posts posts = null)
        {
            float edge = q.Island ? q.Middle : q.Left >= 0 ? q.X1 : q.X0; if (q.Island || posts == null || posts.More == 0f) return edge; return edge + (q.Left >= 0 ? 1f : -1f) * (0.25f - posts.Side);     // slim ones are near enough to the edge
        }
        /// <summary>A new column keeps so far away from another station.</summary>
        public const float Beside = 0.9f;
    }
}
