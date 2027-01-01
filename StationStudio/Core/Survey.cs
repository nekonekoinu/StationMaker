using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Finds which tracks run beside a line and how far from it, by looking across the line every few metres.
    /// Sideways distances are positive to the right, as everywhere in the generator.
    /// </summary>
    public sealed partial class Survey
    {
        /// <summary>One lane of track in map coordinates, a cubic Bezier curve; Id is whatever the caller wants back; below 0: a track that cannot be used, only stood on.</summary>
        public struct Lane { public Vector3 A, B, C, D; public int Id; }
        public struct Hit { public float X, Up; public int Id; }

        /// <summary>One track followed from end to end: how far to the right it lies at every cut.</summary>
        public sealed class Run
        {
            public readonly float[] At;
            public Run(float[] at) { At = at; }
            public float X => At[At.Length / 2];        // in the middle, where trains stop
            public float Mean => At.Average();
        }

        /// <summary>Why a track beside the station is not taken in.</summary>
        public enum Why { Higher, Ends, TooWide, TooNarrow, Turns, /* more than a station may have; Value = how many are left out on that side */ TooMany }
        /// <summary>Side: 1 right, -1 left. Value in metres: the height, or the distance between the middles of the tracks. Z: where along the station.</summary>
        public struct Miss { public int Side; public Why Why; public float Value, Z; }

        struct Cut { public Vector3 P, Right, Ahead; public float Z; }

        /// <summary>From one cut to the next a track may leave its way by this much, and it may lie this much higher or lower than the line.</summary>
        public const float Wander = 0.35f, Uneven = 0.3f;
        /// <summary>Distances between two tracks with an island between them: beside its stairs, and at least and at most elsewhere. In the middle Layout.GapMin and GapMax hold.</summary>
        public const float StairGap = 9f, LeastGap = 6f, MostGap = 26f;
        public const float StairReach = 27f, HallTurn = 0.1f;
        const float Steady = 0.06f, MostTurn = 0.26f;    // how fast the distance between two tracks may change, metres per metre
        const float Reach = 160f;
        /// <summary>From the middle of the first to that of the last track of a station; and what was the most up to 0.56.0, which still holds for the two of a crossing.</summary>
        public const float Widest = 140f, ForCrossing = 56f; public const int TracksForCrossing = 8;

        public readonly Alignment Line;
        /// <summary>How much longer than usual the hall in the middle is at either end: the stairs are farther out then.</summary>
        public float Extra;
        /// <summary>The nearest track on either side that Tracks left out, and why.</summary>
        public readonly List<Miss> Missed = new List<Miss>();
        /// <summary>How many tracks the net along the line has, when those alone are more, or lie farther apart, than was allowed; else 0. A platform would stand on the others.</summary>
        public int TooManyOwn { get; private set; }
        /// <summary>Where along the line one of its own tracks could not be followed any farther, the nearest such place to the middle; else not a number.</summary>
        public float Lost { get; private set; } = float.NaN;
        /// <summary>The lanes as they are now, where some of the others are as they will be once the station is there, or left out (Site.Look); null = no different. For what is behind its ends, see Together.</summary>
        public IReadOnlyList<Lane> Laid;
        readonly Cut[] _cuts; readonly List<Hit>[] _hits; readonly List<Lane> _lanes; readonly float _half;
        const int Part = 8; readonly Vector3[] _parts;      // the middle (X and Y, seen from above) of every eight cuts and how far they reach from it
        readonly Vector2 _first, _to; readonly float _whole, _cos, _sin;

        public Survey(Alignment line, IEnumerable<Lane> lanes = null, float every = 4f)
        {
            Line = line; float half = _half = line.Length / 2f - 1f; int n = Math.Max(2, (int)MathF.Ceiling(2f * half / every)); if (n % 2 == 1) n++;    // one in the middle
            _cuts = new Cut[n + 1]; _hits = new List<Hit>[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float z = line.Mid + half * (2f * i / n - 1f); Vector3 p = StationShape.ToMap(line, line.Map(new Vector3(0f, 0f, z))), r = StationShape.ToMap(line, line.Map(new Vector3(1f, 0f, z))) - p; r.Y = 0f; r = Vector3.Normalize(r);
                _cuts[i] = new Cut { P = p, Right = r, Ahead = new Vector3(-r.Z, 0f, r.X), Z = z }; _hits[i] = new List<Hit>();
            }
            _parts = new Vector3[n / Part + 1];
            for (int b = 0; b < _parts.Length; b++)
            {
                int from = b * Part, to = Math.Min(n, from + Part - 1); var o = new Vector2((_cuts[from].P.X + _cuts[to].P.X) / 2f, (_cuts[from].P.Z + _cuts[to].P.Z) / 2f); float most = 0f;
                for (int i = from; i <= to; i++) most = MathF.Max(most, Vector2.Distance(o, new Vector2(_cuts[i].P.X, _cuts[i].P.Z))); _parts[b] = new Vector3(o.X, o.Y, most + 0.05f);
            }
            _first = new Vector2(_cuts[0].P.X, _cuts[0].P.Z); _to = new Vector2(_cuts[n].P.X, _cuts[n].P.Z) - _first; _whole = _to.LengthSquared();
            _cos = MathF.Cos(line.Heading); _sin = MathF.Sin(line.Heading);
            _lanes = lanes?.ToList(); if (lanes == null) return;
            foreach (Lane l in _lanes) for (int i = 0; i <= n; i++) if (Cross(l, _cuts[i], out Hit h)) _hits[i].Add(h);
        }

        public int Cuts => _cuts.Length;
        public IReadOnlyList<Hit> At(int cut) => _hits[cut];

        static Vector3 On(in Lane l, float t) { float u = 1f - t; return l.A * (u * u * u) + l.B * (3f * u * u * t) + l.C * (3f * u * t * t) + l.D * (t * t * t); }

        /// <summary>Where a lane that runs along crosses the cut; one that only slants over does not count.</summary>
        static bool Cross(in Lane l, in Cut c, out Hit h, bool slanting = false)
        {
            h = default; float a = Vector3.Dot(l.A - c.P, c.Ahead), d = Vector3.Dot(l.D - c.P, c.Ahead); if (a * d > 0f || a == d) return false;
            float t0 = 0f, t1 = 1f; for (int i = 0; i < 16; i++) { float m = (t0 + t1) / 2f, v = Vector3.Dot(On(l, m) - c.P, c.Ahead); if (v * a > 0f) t0 = m; else t1 = m; }
            float t = (t0 + t1) / 2f; Vector3 q = On(l, t) - c.P; float x = Vector3.Dot(q, c.Right); if (MathF.Abs(x) > Reach) return false;
            Vector3 w = On(l, MathF.Min(1f, t + 0.02f)) - On(l, MathF.Max(0f, t - 0.02f)); w.Y = 0f; if (!slanting && MathF.Abs(Vector3.Dot(w, c.Ahead)) < 0.96f * w.Length()) return false;
            h = new Hit { X = x, Up = q.Y, Id = l.Id }; return true;
        }

        /// <summary>Follows the track that is at this distance in the middle to both ends; null when it ends, or is missing in the middle.</summary>
        Run Follow(float start, out float gone)
        {
            gone = float.NaN;
            int n = _cuts.Length, mid = n / 2, missing = 0; var at = new float[n]; at[mid] = start;
            foreach (int dir in new[] { -1, 1 })
            {
                float x = start, way = 0f; int lost = 0;
                for (int i = mid + dir; i >= 0 && i < n; i += dir)
                {
                    bool first = i == mid + dir; float best = first ? 0.8f : Wander, to = x + way, found = float.NaN;
                    foreach (Hit h in _hits[i]) if (h.Id >= 0 && MathF.Abs(h.Up - RiseAt(i)) < Uneven && MathF.Abs(h.X - to) < best) { best = MathF.Abs(h.X - to); found = h.X; }
                    if (float.IsNaN(found)) { if (lost == 0 || missing == 0) gone = _cuts[i].Z; if (first || ++lost > 2) return null; missing++; found = to; } else lost = 0;
                    way = found - x; x = at[i] = found;
                }
            }
            return missing > 0.05f * n ? null : new Run(at);
        }

        /// <summary>Can these two be tracks next to each other in one station?</summary>
        bool Fit(Run a, Run b, int side, out Miss miss)
        {
            int n = _cuts.Length; float gap = b.X - a.X; bool island = gap >= Layout.GapMin - 0.01f; Miss m = default;
            bool Bad(Why w, float v, float z) { m = new Miss { Side = side, Why = w, Value = v, Z = z }; return true; }
            bool bad = gap > Layout.GapMax + 0.01f ? Bad(Why.TooWide, gap, 0f) : gap < Layout.Closest && Bad(Why.TooNarrow, gap, 0f);
            float worst = 0f, step = _cuts[1].Z - _cuts[0].Z;
            for (int i = 0; i < n && gap <= Layout.GapMax + 0.01f && gap >= Layout.Closest; i++)
            {
                float g = b.At[i] - a.At[i], z = _cuts[i].Z, least = !island ? Layout.Closest - 0.1f : MathF.Abs(z) < StairReach + Extra ? StairGap : LeastGap;
                float over = MathF.Max(least - g, g - MostGap); if (over > worst) { worst = over; bad = Bad(g < least ? Why.TooNarrow : Why.TooWide, g, z); }
                if (!bad && i > 0 && MathF.Abs(g - (b.At[i - 1] - a.At[i - 1])) > step * (MathF.Abs(z) < 34f + Extra ? HallTurn : MostTurn)) bad = Bad(Why.Turns, g, z);
            }
            miss = m; return !bad;
        }

        /// <summary>
        /// The tracks a station on this line takes in, from left to right: its own (at most half a metre farther away than "own") and, if
        /// wanted, those beside them as long as the next one is neither too close nor too far for a platform in between.
        /// Empty when the line has no track of its own.
        /// </summary>
        /// <param name="most">At most so many of them, so far from the first to the last: those farthest from the own one are left out.</param>
        /// <param name="own">From the line to the outermost track of the net it runs along; 2 m for a double track, more for nets with several tracks.</param>
        public List<Run> Tracks(bool neighbours, int most = Layout.MostTracks, float widest = Widest, float own = 2f)
        {
            Missed.Clear(); TooManyOwn = 0; Lost = float.NaN; var all = new List<Run>(); int mid = _cuts.Length / 2;
            foreach (float start in _hits[mid].Where(h => h.Id >= 0 && MathF.Abs(h.Up - RiseAt(mid)) < Uneven).Select(h => h.X).OrderBy(x => x)) { if (all.Any(o => MathF.Abs(o.X - start) < 0.5f)) continue; Run f = Follow(start, out float gone); if (f != null) all.Add(f); else if (MathF.Abs(start) < MathF.Max(2f, own) + 0.5f && !(MathF.Abs(gone - Line.Mid) >= MathF.Abs(Lost - Line.Mid))) Lost = gone; }
            var r = all.Where(t => MathF.Abs(t.X) < MathF.Max(2f, own) + 0.5f).ToList(); if (r.Count == 0 || !neighbours && r.Count <= 2) return r;
            if (r.Count > 2 && (r.Count > most || r[r.Count - 1].X - r[0].X > widest + 0.01f)) TooManyOwn = r.Count;
            for (int side = -1; side <= 1 && neighbours; side += 2)
            {
                bool told = false;
                foreach (Run x in side > 0 ? all : Enumerable.Reverse(all))
                {
                    Run end = side > 0 ? r[r.Count - 1] : r[0]; if ((x.X - end.X) * side <= 0.01f) continue;
                    if (!Fit(side > 0 ? end : x, side > 0 ? x : end, side, out Miss miss)) { if (MathF.Abs(x.X - end.X) < MostGap) Missed.Add(miss); told = true; break; }
                    if (side > 0) r.Add(x); else r.Insert(0, x);
                }
                if (told) continue;
                // one that is there in the middle but could not be followed
                float from = side > 0 ? r[r.Count - 1].X : r[0].X;
                foreach (Hit h in _hits[mid].Where(h => h.Id >= 0 && MathF.Abs(h.Up) < 4f && (h.X - from) * side > Layout.Closest && (h.X - from) * side < Layout.GapMax).OrderBy(h => MathF.Abs(h.X - from)).Take(1))
                    Missed.Add(MathF.Abs(h.Up - RiseAt(mid)) >= Uneven ? new Miss { Side = side, Why = Why.Higher, Value = h.Up - RiseAt(mid) } : new Miss { Side = side, Why = Why.Ends, Value = MathF.Abs(h.X - from) });
            }
            int left = 0, right = 0; while (r.Count > 1 && (r.Count > most || r[r.Count - 1].X - r[0].X > widest + 0.01f)) if (r[r.Count - 1].X > -r[0].X) { r.RemoveAt(r.Count - 1); right++; } else { r.RemoveAt(0); left++; }
            if (left > 0) { Missed.RemoveAll(m => m.Side < 0); Missed.Add(new Miss { Side = -1, Why = Why.TooMany, Value = left }); } if (right > 0) { Missed.RemoveAll(m => m.Side > 0); Missed.Add(new Miss { Side = 1, Why = Why.TooMany, Value = right }); }
            return r;
        }

        /// <summary>Tracks that the station would stand on: on its platforms, but not one of its own.</summary>
        public bool InTheWay(Layout plan) => InTheWay(plan, out _, out _);

        /// <summary>z: where along the station that is, the middle of all such places. outer: only platforms outside are concerned.</summary>
        public bool InTheWay(Layout plan, out float z0, out bool outer)
        {
            float from = float.MaxValue, to = float.MinValue; outer = true;
            for (int i = 0; i < _hits.Length; i++) foreach (Hit h in _hits[i])
            {
                float z = _cuts[i].Z; if (MathF.Abs(h.Up) > 4f || plan.Tracks.Any(t => MathF.Abs(plan.At(t, z) - h.X) < 0.6f)) continue;
                foreach (Layout.Platform p in plan.Platforms) if (h.X > plan.At(p.X0, z) - 1.5f && h.X < plan.At(p.X1, z) + 1.5f) { from = MathF.Min(from, z); to = MathF.Max(to, z); if (p.Island) outer = false; }
            }
            z0 = (from + to) / 2f; return from <= to;
        }

        /// <summary>Where a track that is not one of the station's own would run through the fence beside its outermost track (ModernStation.TrackFence).</summary>
        public List<Dress.Gap> Open(Layout plan)
        {
            var r = new List<Dress.Gap>(); float step = _cuts[1].Z - _cuts[0].Z;
            foreach (int side in new[] { -1, 1 })
            {
                if (side > 0 ? plan.RightSide : plan.LeftSide) continue; float own = side > 0 ? plan.Tracks[plan.Tracks.Length - 1] : plan.Tracks[0]; int from = int.MaxValue, to = 0;
                for (int i = 0; i < _hits.Length; i++)
                {
                    float z = _cuts[i].Z, x = plan.At(own, z) + side * ModernStation.TrackFenceX; bool near = false;
                    foreach (Hit h in _hits[i]) if (MathF.Abs(h.Up) < 4f && MathF.Abs(h.X - x) < ModernStation.TrackFenceClear && !plan.Tracks.Any(t => MathF.Abs(plan.At(t, z) - h.X) < 0.6f)) near = true;
                    if (!near) continue; int a = (int)MathF.Floor(z - Line.Mid - step), c = (int)MathF.Ceiling(z - Line.Mid + step);
                    if (from != int.MaxValue && a > to) { r.Add(new Dress.Gap(side, from, to)); from = int.MaxValue; }
                    if (from == int.MaxValue) from = a; to = c;
                }
                if (from != int.MaxValue) r.Add(new Dress.Gap(side, from, to));
            }
            return r;
        }

        /// <summary>Between which tracks of the station there is one cutting behind its start and behind its end, as in Cut.Near and Cut.Far: both go on there in the same net.</summary>
        public (ulong Near, ulong Far) Together(Layout plan)
        {
            const float behind = 1.5f; ulong End(int g)
            {
                float z = g > 0 ? Line.Z1 + behind : Line.Z0 - behind; Vector3 p = StationShape.ToMap(Line, Line.Map(new Vector3(0f, 0f, z))), right = StationShape.ToMap(Line, Line.Map(new Vector3(1f, 0f, z))) - p; right.Y = 0f; right = Vector3.Normalize(right);
                var c = new Cut { P = p, Right = right, Ahead = new Vector3(-right.Z, 0f, right.X), Z = z }; var on = new HashSet<int>[plan.Tracks.Length]; for (int i = 0; i < on.Length; i++) on[i] = new HashSet<int>();
                if ((Laid ?? _lanes) is { } lanes) foreach (Lane l in lanes) if (l.Id >= 0 && Cross(l, c, out Hit h, true) && MathF.Abs(h.Up) < 1f)
                {
                    // over a node behind the end a track may already be on its way to the side: there it is known by where it comes from
                    int i = -1; if (Inside(g * Vector3.Dot(l.A - l.D, c.Ahead) < 0f ? l.A : l.D, z, out float x, out float at) && g * (z - at) < 30f) i = Of(x, at);
                    if (i < 0 && Cross(l, c, out _)) i = Of(h.X, z); if (i >= 0) on[i].Add(h.Id);
                }
                int Of(float x, float at) => Array.FindIndex(plan.Tracks, t => MathF.Abs(plan.At(t, at) - x) < 0.6f);
                // where a place near z is, seen from the line
                bool Inside(Vector3 place, float near, out float x, out float at)
                {
                    at = near; x = 0f;
                    for (int k = 0; k < 4; k++) { Vector3 o = StationShape.ToMap(Line, Line.Map(new Vector3(0f, 0f, at))), side = StationShape.ToMap(Line, Line.Map(new Vector3(1f, 0f, at))) - o; side.Y = 0f; side = Vector3.Normalize(side); o = place - o; x = Vector3.Dot(o, side); float on2 = Vector3.Dot(o, new Vector3(-side.Z, 0f, side.X)); if (k == 3) return MathF.Abs(on2) < 0.5f; at += on2; }
                    return false;
                }
                ulong r = 0; for (int i = 0; i + 1 < on.Length && i < 64; i++) if (on[i].Overlaps(on[i + 1])) r |= 1UL << i; return r;
            }
            return (End(-1), End(1));
        }

        /// <summary>The caller's lane that is this track where trains stop, halfway along the station, or as near to there as there is one; -1 = none.</summary>
        public int LaneInMiddle(Layout plan, float track)
        {
            // rather one that goes on beside the platform than a joint, or one that only crosses there
            int mid = _cuts.Length / 2, other = -1; HashSet<int> along = Lanes(plan, new[] { track });
            for (int k = 0; k <= mid; k++) foreach (int i in k == 0 ? new[] { mid } : new[] { mid - k, mid + k })
            {
                if (i < 0 || i >= _cuts.Length) continue; int id = -1, passing = -1; float best = 1f, near = 1f, x = plan.At(track, _cuts[i].Z);
                foreach (Hit h in _hits[i])
                {
                    if (h.Id < 0 || MathF.Abs(h.Up) >= 2f) continue; float far = MathF.Abs(x - h.X);
                    if (along.Contains(h.Id)) { if (far < best) { best = far; id = h.Id; } } else if (far < near) { near = far; passing = h.Id; }
                }
                if (id >= 0) return id; if (other < 0) other = passing;
            }
            return other;
        }

        /// <summary>The caller's lanes that belong to one of these tracks at three places or more: one that only reaches in by a few metres does not count.</summary>
        public HashSet<int> Lanes(Layout plan, IReadOnlyList<float> tracks)
        {
            var seen = new Dictionary<int, HashSet<int>>();
            for (int i = 0; i < _hits.Length; i++) foreach (Hit h in _hits[i]) if (h.Id >= 0 && MathF.Abs(h.Up) < 2f && tracks.Any(t => MathF.Abs(plan.At(t, _cuts[i].Z) - h.X) < 1f)) { if (!seen.TryGetValue(h.Id, out var s)) seen[h.Id] = s = new HashSet<int>(); s.Add(i); }
            return new HashSet<int>(seen.Where(s => s.Value.Count >= 3).Select(s => s.Key));
        }

        /// <summary>Where a place on the map is, seen from the line. False when it lies beyond the ends (by more than "over") or far away.</summary>
        /// <param name="reach">A place farther than this from every cut is "false" at once, and where it is remains open.</param>
        public bool Locate(Vector3 p, out float x, out float up, out float z, float over = 0f, float reach = float.MaxValue)
        {
            int at = Nearest(p, out float away); if (away > reach) { x = up = z = 0f; return false; }
            ref readonly Cut c = ref _cuts[at]; z = c.Z + Vector3.Dot(p - c.P, c.Ahead); x = Vector3.Dot(p - c.P, c.Right); up = p.Y - c.P.Y;
            for (int i = 0; i < 4; i++)
            {
                Vector3 q = ToMap(Line.Map(new Vector3(0f, 0f, z))), r = ToMap(Line.Map(new Vector3(1f, 0f, z))) - q; r.Y = 0f; r = Vector3.Normalize(r);
                float ahead = Vector3.Dot(p - q, new Vector3(-r.Z, 0f, r.X)); x = Vector3.Dot(p - q, r); up = p.Y - q.Y; if (MathF.Abs(ahead) < 0.01f) break; z += ahead;
            }
            return MathF.Abs(z - Line.Mid) <= Line.Length / 2f + over && MathF.Abs(x) < 200f;
        }

        /// <summary>As StationShape.ToMap, which works the direction out anew every time.</summary>
        Vector3 ToMap(Vector3 p) => Line.Origin + new Vector3(p.X * _cos + p.Z * _sin, p.Y, -p.X * _sin + p.Z * _cos);

        /// <summary>How far a place is from the nearest cut, seen from above.</summary>
        public float Away(Vector3 p) { Nearest(p, out float away); return away; }

        /// <summary>The first one of the nearest cuts. Eight at a time are passed over when they are all farther away than one already known.</summary>
        int Nearest(Vector3 p, out float away)
        {
            Cut[] cuts = _cuts; int last = cuts.Length - 1, at = 0; float px = p.X, pz = p.Z, best = float.MaxValue;
            // about there, if the line is not too bent
            float t = _whole > 1f ? ((px - _first.X) * _to.X + (pz - _first.Y) * _to.Y) / _whole : 0f; int guess = !(t > 0f) ? 0 : t >= 1f ? last : (int)(t * last + 0.5f);
            float dx = px - cuts[guess].P.X, dz = pz - cuts[guess].P.Z, known = MathF.Sqrt(dx * dx + dz * dz) + 0.05f;
            for (int b = 0; b < _parts.Length; b++)
            {
                Vector3 o = _parts[b]; dx = px - o.X; dz = pz - o.Y; float most = known + o.Z; if (dx * dx + dz * dz > most * most) continue;
                for (int i = b * Part, end = Math.Min(last, i + Part - 1); i <= end; i++) { ref readonly Vector3 q = ref cuts[i].P; dx = px - q.X; dz = pz - q.Z; float d = dx * dx + dz * dz; if (d < best) { best = d; at = i; } }
            }
            away = MathF.Sqrt(best); return at;
        }

        /// <summary>Would the platforms of two stations lie on each other?</summary>
        public static bool Overlap(Alignment a, Layout pa, Alignment b, Layout pb)
        {
            float da = b.Origin.X - a.Origin.X, dz = b.Origin.Z - a.Origin.Z; if (MathF.Sqrt(da * da + dz * dz) > (a.Length + b.Length) / 2f + MathF.Abs(a.Mid) + MathF.Abs(b.Mid) + 120f + pa.Shift + pb.Shift) return false;
            var s = new Survey(b); int n = Math.Max(1, (int)MathF.Ceiling(a.Length / 5f));
            for (int i = 0; i <= n; i++)
            {
                float z = a.Mid + a.Length * (i / (float)n - 0.5f);
                if (s.Locate(StationShape.ToMap(a, a.Map(new Vector3(0f, 0f, z))), out float x, out float up, out float at, -1f) && MathF.Abs(x) < Half(pa, z) + Half(pb, at) - 0.5f && MathF.Abs(up) < 10f) return true;
            }
            return false;
        }

        /// <summary>From the middle to the outer edge of the outermost platform or track.</summary>
        public static float Half(Layout p, float z = 0f) { float h = 9.25f + p.Shift - p.Broad; return p.Spread == null ? h : MathF.Max(-p.At(-h, z), p.At(h, z)); }

        /// <summary>
        /// The line and the layout of a station for these tracks (as Tracks gives them). The line of the game's curve is kept when
        /// it is already in the middle; otherwise a new one is made in the middle of all tracks. Where the tracks do not run quite
        /// beside each other, the layout knows how far they stray. Null when there is no place for a platform.
        /// </summary>
        public Layout Plan(IReadOnlyList<Run> tracks, bool outside, ref List<Vector3> curves, bool left = false, bool both = false)
        {
            if (tracks.Count < 1) return null; Run first = tracks[0], last = tracks[tracks.Count - 1];
            if (tracks.Any(t => { float mean = t.Mean; return t.At.Any(v => MathF.Abs(v - mean) > Steady); })) return Straying(tracks, outside, ref curves, left, both);
            float middle = (first.Mean + last.Mean) / 2f; bool keep = MathF.Abs(middle) < 0.05f; if (keep) middle = 0f;
            var at = tracks.Select(x => MathF.Round((x.Mean - middle) * 100f) / 100f).ToArray();
            if (at.Length == 1) at[0] = 0f;     // the line is made to lie on it, and never "-0"
            bool ordinary = at.Length == 2 && MathF.Abs(at[0] + 2f) < 0.25f && MathF.Abs(at[1] - 2f) < 0.25f;
            Layout plan = !ordinary ? Layout.Choose(at, outside, null, Layout.UsualRoom, left, both) : outside ? Layout.Double : null;
            if (plan != null && !keep) curves = StationShape.Beside(Line, middle, -Line.Length / 2f, Line.Length / 2f); return plan;
        }

        Layout Straying(IReadOnlyList<Run> tracks, bool outside, ref List<Vector3> curves, bool left, bool both)
        {
            int n = _cuts.Length; float[] a = tracks[0].At, b = tracks[tracks.Count - 1].At, middle = new float[n]; for (int i = 0; i < n; i++) middle[i] = (a[i] + b[i]) / 2f; middle = Easing.Middle(Line, middle, _half);
            Survey s = this; IReadOnlyList<Run> runs = tracks; List<Vector3> line = curves;
            if (middle.Any(m => MathF.Abs(m) > 0.02f))
            {
                // a line of its own in the middle between the outermost tracks, and the tracks as seen from there
                line = StationShape.Beside(Line, z => Spread.Smooth(middle, _half, z), -Line.Length / 2f, Line.Length / 2f); s = new Survey(new Alignment(line), _lanes) { Laid = Laid }; s._rise = RiseFor(s);
                var again = new List<Run>(); int mid = s._cuts.Length / 2;
                foreach (Run t in tracks)
                {
                    float want = t.X - middle[n / 2], best = 0.4f, at = float.NaN; foreach (Hit h in s._hits[mid]) if (h.Id >= 0 && MathF.Abs(h.Up - s.RiseAt(mid)) < Uneven && MathF.Abs(h.X - want) < best) { best = MathF.Abs(h.X - want); at = h.X; }
                    Run f = float.IsNaN(at) ? null : s.Follow(at, out _); if (f == null) return null; again.Add(f);
                }
                runs = again;
            }
            float half = s.Line.Length / 2f; int k = 2 * Math.Max(1, (int)MathF.Round(half / 8f)); var place = new float[runs.Count]; var off = new float[runs.Count][];
            for (int t = 0; t < runs.Count; t++)
            {
                place[t] = MathF.Round(runs[t].X * 100f) / 100f; off[t] = new float[k + 1];
                for (int i = 0; i <= k; i++) off[t][i] = MathF.Round((Spread.Smooth(runs[t].At, s._half, half * (2f * i / k - 1f)) - place[t]) * 1000f) / 1000f;
            }
            Layout plan = Layout.Choose(place, outside, new Spread(half, off), Layout.UsualRoom, left, both); if (plan != null) curves = line; return plan;
        }
    }
}
