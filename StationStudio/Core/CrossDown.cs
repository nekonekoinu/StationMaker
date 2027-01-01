using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Two elevated tracks with one building round them: stairs from the lower platforms straight down to the place to wait in on the ground (CrossWait.cs), so that nobody has to go up to the higher
    /// platforms first. The same folded stair as in the hall (Well), at one place along the lower track for all of its platforms.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>Where they are along the lower track, which way they lie, see Well.Side, and how many steps they have: a centimetre more or less of height must not make another stair of them.</summary>
        public readonly struct Descent { public readonly float At; public readonly int Side, Steps; public Descent(float at, int side, int steps) { At = MathF.Round(at, 2); Side = side; Steps = steps; } }

        /// <summary>Null = there are none.</summary>
        internal Well Down { get; private set; } public bool HasDown => Down != null;
        /// <summary>Across the lower station: along this line people come to their feet, and go on to the gates on the far side.</summary>
        internal float DownRow => Down.Z(-Viaduct.RowZ);

        internal Vector3 LowAt(float x, float level, float z) { Vector3 p = Low(x, 0f, z); p.Y = _low.Origin.Y + level; return p; }
        Well WellAt(Descent d) => new Well(Lower.Spec, Around.Ground + 0.016f, d.At, d.Side, d.Steps);

        /// <summary>From a place of the lower station, x in the plan, to the shaft of the nearest of them; 0 = in it.</summary>
        static float Off(Layout plan, Well w, float x, float z)
        {
            float a = w.Z(w.Far), c = w.Z(Well.End), r = float.MaxValue; foreach (Layout.Platform p in plan.Platforms) { float dx = MathF.Max(0f, MathF.Abs(x - Well.Middle(p)) - Well.Half - 0.1f), dz = MathF.Max(0f, MathF.Max(MathF.Min(a, c) - 0.1f - z, z - MathF.Max(a, c) - 0.1f)); r = MathF.Min(r, MathF.Sqrt(dx * dx + dz * dz)); } return r;
        }
        internal float FromDown(float x, float z) => Down == null ? float.MaxValue : Off(Lower.Plan, Down, x, z);

        /// <summary>The places of a way in the map, seen from the lower station: x in the plan, z along it.</summary>
        List<Vector2> InLower(List<Vector3> way) { var r = new List<Vector2>(); foreach (Vector3 p in way) { _under.Locate(p, out float x, out _, out float z, 500f); r.Add(new Vector2(InPlan(Lower.Plan, x, z), z)); } return r; }

        /// <summary>Is there room for them there?</summary>
        bool DownRoom(Well w, float give)
        {
            Cover o = Around; StationSpec low = Lower.Spec; Layout plan = Lower.Plan; float a = w.Z(w.Far), c = w.Z(Well.End), row = w.Z(-Viaduct.RowZ), wall = 0.7f - give; var (m0, m1) = w.Mouth;
            if (MathF.Min(MathF.Min(a, c), row - 0.4f) < o.Base0 + wall || MathF.Max(MathF.Max(a, c), row + 0.4f) > o.Base1 - wall) return false;
            // above: the end where people come up, the ends of the platforms, the feet of the stairs from the upper ones and what carries these
            if (w.Side > 0) m0 -= 2.4f; else m1 += 2.4f; if (m0 < low.Wait0 + 0.8f - give || m1 > low.Wait1 - 0.8f + give) return false;
            // and the ends of the building over the platforms, which may run askew
            foreach (Layout.Platform on in plan.Platforms) foreach (int g in new[] { -1, 1 }) { float p = o.Wall(g, on.X0), q = o.Wall(g, on.X1); if (MathF.Min(p, q) < m1 + 0.5f - give && MathF.Max(p, q) > m0 - 0.5f + give) return false; }
            foreach (Stair s in Stairs) { float p = s.Z(s.Lower(2.5f) - 0.3f), q = s.Z(s.Length + 1.5f); if (MathF.Min(p, q) < m1 - give && MathF.Max(p, q) > m0 + give) return false; if (Middle == null) foreach (float t in ModernStation.Posts(s, low)) if (s.Z(t) > m0 - 0.5f + give && s.Z(t) < m1 + 0.5f - give) return false; }
            return true;
        }

        /// <summary>And for the way through the place past them?</summary>
        bool DownPast(Well w, float give)
        {
            Layout plan = Lower.Plan; foreach (List<Vector3> there in WaitWays(w)) { List<Vector2> way = InLower(there); for (int i = 1; i < way.Count; i++) { int n = Math.Max(1, (int)MathF.Ceiling((way[i] - way[i - 1]).Length() / 0.4f)); for (int k = 0; k <= n; k++) { Vector2 p = Vector2.Lerp(way[i - 1], way[i], k / (float)n); if (Off(plan, w, p.X, p.Y) < 0.75f - give) return false; } } if (!Beside(there, give)) return false; }
            return true;
        }

        /// <summary>Before and beyond that place, is a way far enough from the walls on both sides, which go on along the upper track?</summary>
        bool Beside(List<Vector3> way, float give)
        {
            for (int i = 1; i < way.Count; i++) { int n = Math.Max(1, (int)MathF.Ceiling((way[i] - way[i - 1]).Length() / 0.4f)); for (int k = 0; k <= n; k++) { Vector3 p = Vector3.Lerp(way[i - 1], way[i], k / (float)n); _under.Locate(p, out float x, out _, out float z, 500f); x = InPlan(Lower.Plan, x, z); if (x > Around.X0 && x < Around.X1) continue; _above.Locate(p, out float u, out _, out float v, 500f); if (Towards * v < Viaduct.End(_upper.Extra)) continue; u = InPlan(_upper.Plan, u, v); if (u < Left0 + 0.95f - give || u > Right1 - 0.95f + give) return false; } }
            return true;
        }

        /// <summary>The best place for them; null when there is none.</summary>
        public Descent? DownFor()
        {
            if (!Waits) return null; Descent? r = null; float best = float.MaxValue;
            foreach (int side in new[] { 1, -1 }) for (float at = MathF.Ceiling(Around.Base0); at < Around.Base1; at += 0.25f)
            {
                // the straighter the way to the doors the better, and the nearer to the middle
                Well w = WellAt(new Descent(at, side, 0)); if (!DownRoom(w, 0f)) continue; float row = w.Z(-Viaduct.RowZ), far = MathF.Abs(row - ThroughOf(w)) + MathF.Abs(row - EnterAt(row, Around.Near > 0 ? Around.X1 : Around.X0, -Around.Near)) + 0.3f * MathF.Abs(row - GateAt); if (far < best - 0.01f && DownPast(w, 0f)) { best = far; r = new Descent(at, side, w.Steps); }
            }
            return r;
        }

        /// <summary>A record whose stairs do not fit any more is a station without them: it must never be refused for them.</summary>
        void CheckDown(float give)
        {
            if (!(Kept.Down is Descent d)) return; if (!Waits) return; Well w = WellAt(d); if (DownRoom(w, give) && DownPast(w, give)) Down = w;
        }

        /// <summary>Where people walk from that line to the feet of these stairs, in the map.</summary>
        internal IEnumerable<List<Vector3>> DownFloor()
        {
            if (Down != null) foreach (Layout.Platform p in Lower.Plan.Platforms) { float x = Well.LaneX(p, -Down.Side); yield return new List<Vector3> { LowAt(x, Around.Ground, DownRow), LowAt(x, Around.Ground, Down.Z(Down.Flights[0].From)) }; }
        }

        string DownText() => Kept.Down is Descent d ? string.Format(CultureInfo.InvariantCulture, " down:{0:0.##}:{1}:{2}", d.At, d.Side > 0 ? "on" : "back", d.Steps) : "";
        static Descent ParseDown(string[] q) => q.Length == 4 && int.TryParse(q[3], NumberStyles.None, CultureInfo.InvariantCulture, out int steps) && steps > 0 && steps < 1000 && float.TryParse(q[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float at) && MathF.Abs(at) < 1000f && (q[2] == "on" || q[2] == "back") ? new Descent(at, q[2] == "on" ? 1 : -1, steps) : throw new InvalidDataException("cross");
    }

    public static partial class ModernStation
    {
        /// <summary>What the ceiling over that place leaves open for them. In the frame of the lower station.</summary>
        static List<Hole> DownShafts(StationSpec s)
        {
            var r = new List<Hole>(); const float e = 0.06f; if (s.Under?.Down is Well w) foreach (Layout.Platform p in s.Plan.Platforms) { float x = Well.Middle(p), a = w.Z(w.Far - e), c = w.Z(Well.End + e); r.Add(new Hole(x - Well.Half - e, x + Well.Half + e, MathF.Min(a, c), MathF.Max(a, c))); } return r;
        }

        /// <summary>These stairs. ceiling: of the place below.</summary>
        static void DownStairs(MeshBuilder b, StationSpec s, float ceiling)
        {
            if (!(s.Under?.Down is Well w)) return; Matrix4x4 was = b.X;
            foreach (Layout.Platform p in s.Plan.Platforms) { if (p.Island) b.X = Centre(p); else foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X; FoldAt(b, s, w, p.Island ? 0f : s.Outer - Well.FromEdge, ceiling); } b.X = was;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the way through that place to the feet of these stairs and up to the lower platforms; "at": the node before the stair of each.</summary>
        void DownWays(Cross c, int[] at)
        {
            Well w = c.Down; StationShape low = c.Lower; float floor = c.Around.Ground; Vector3 At(float x, float level, float z) => FromMap(c.LowAt(x, level, z));
            void Go(int a, int d, Vector3 p, Vector3 q) => Ways.Add(new Way { A = p, B = Vector3.Lerp(p, q, 1f / 3f), C = Vector3.Lerp(p, q, 2f / 3f), D = q, From = a, To = d });
            Layout.Platform[] all = low.Plan.Platforms; for (int k = 0; k < all.Length; k++)
            {
                float a = Well.LaneX(all[k], -w.Side), b = Well.LaneX(all[k], w.Side); int foot = Node(); Vector3 On(float x, float y, float d) => At(x, y, w.Z(d)); Go(at[k], foot, At(a, floor, c.DownRow), On(a, floor, w.Flights[0].From));
                for (int i = 0; i < w.Flights.Length; i++)
                {
                    Well.Flight f = w.Flights[i]; float x = f.Dir > 0 ? a : b, y = f.Y1; int next = Node(); Go(foot, next, On(x, i == 0 ? floor : f.Y0, f.From), On(x, y, f.To)); foot = next; if (i + 1 == w.Flights.Length) break;
                    var (z0, z1) = w.Landing(i); float turn = (z0 + z1) / 2f, to = f.Dir > 0 ? b : a; int p = Node(), q = Node(), e = Node(); Go(foot, p, On(x, y, f.To), On(x, y, turn)); Go(p, q, On(x, y, turn), On(to, y, turn)); Go(q, e, On(to, y, turn), On(to, y, w.Flights[i + 1].From)); foot = e;
                }
                float last = w.Z(w.Top - 1f); Go(foot, Node(), On(b, w.High, w.Top), At(b, low.Spec.PlatformTop + low.Bent.Rise(last), last));
            }
        }
    }
}
