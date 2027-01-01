using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// One building round two tracks that cross: from the hall under the upper track over the lower platforms and beyond them, and along the lower track
    /// on both sides of the viaduct as far as the stairs go, so that seen from above it has the shape of a cross. The lower tracks leave it through
    /// openings under a lintel. On the other side of the lower tracks it has a second hall with gates and a way out (Far).
    /// Stairs and ways are those of a crossing station without it (Cross); only the far hall adds one.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>A part along the lower track, from the edge of the upper platforms outwards. In the frame of the lower station.</summary>
        public sealed class Wing
        {
            public int Side, Dir; public float End; public bool Stairs; /* the platforms end before the edge: there is only an end wall, under what is above */ public bool Short;
            internal float From; internal float[] At;
            /// <summary>Where it begins, along a line x of the lower station: the edge may run askew.</summary>
            public float Edge(float x) { float t = Math.Clamp(x - From, 0f, At.Length - 1.001f); int i = (int)t; return At[i] + (At[i + 1] - At[i]) * (t - i); }
            /// <summary>The same, where it has begun nowhere yet.</summary>
            public float Inner(float x0, float x1) { float r = Edge(x0); for (float x = x0; x < x1; x += 0.5f) r = Dir < 0 ? MathF.Max(r, Edge(x)) : MathF.Min(r, Edge(x)); return Dir < 0 ? MathF.Max(r, Edge(x1)) : MathF.Min(r, Edge(x1)); }
            /// <summary>The place nearest to its end where it has begun everywhere between two lines.</summary>
            public float Whole(float x0, float x1) { float r = Edge(x0); for (float x = x0; x < x1; x += 0.5f) r = Dir > 0 ? MathF.Max(r, Edge(x)) : MathF.Min(r, Edge(x)); return Dir > 0 ? MathF.Max(r, Edge(x1)) : MathF.Min(r, Edge(x1)); }
        }

        /// <summary>The whole of it in the frame of the lower station; heights are level ones from its track in the middle.</summary>
        public sealed class Cover
        {
            public float X0, X1;                    // the walls beside the lower platforms
            public float Base, Sill, Lintel;        // their foot, where the glass begins, and the openings for the tracks
            public float Ceiling, Top;              // of the wings
            public float Middle;                    // the underside of what lies over the part between them
            /// <summary>The underside of the flat roof round the hall, which goes on along these walls, and the floor of the storey over the lower tracks; not a number: there is none.</summary>
            public float Eaves = float.NaN, Storey = float.NaN;
            /// <summary>Where the lower tracks are elevated too: the floor of the hall and the underside of its roof, and where the room under the lower platforms is open to it; see ModernStation.WrapBase.</summary>
            public float Ground = float.NaN, Low = float.NaN, Open0 = float.MaxValue, Open1 = float.MinValue;
            /// <summary>That room is as long as the walls over it at the longer side of an edge that runs askew.</summary>
            public float Base0 => Whole ? MathF.Min(Z0, Least) : Z0; public float Base1 => Whole ? MathF.Max(Z1, Most) : Z1; internal bool Whole; /* not in version 0.92.0 */
            public readonly Wing[] Wings = new Wing[2];     // towards the start of the lower track, and towards its end
            public int Near;                        // on which side of the lower tracks the hall is
            public float Hall0 = float.MaxValue, Hall1 = float.MinValue;    // where the near wall is open to the hall
            public float Z0 => Wings[0].End; public float Z1 => Wings[1].End;
            internal float Last0, Last1;            // the ends of the lower platforms
            /// <summary>How far the wall along a line x goes towards that end: under what is above up to its edge, which may run askew, but not beyond the platforms.</summary>
            public float Wall(int dir, float x) { Wing w = Wings[dir > 0 ? 1 : 0]; return w.Short ? w.End : dir > 0 ? MathF.Max(w.End, MathF.Min(w.Edge(x), Last1)) : MathF.Min(w.End, MathF.Max(w.Edge(x), Last0)); }
            public float Least => MathF.Min(Wall(-1, X0), Wall(-1, X1)); public float Most => MathF.Max(Wall(1, X0), Wall(1, X1));
            /// <summary>Where the near wall is open to a way with walls of its own.</summary>
            public float Way0 = float.MaxValue, Way1 = float.MinValue;
            /// <summary>Is the way from the hall inside of it? Else it has walls of its own, as without the building.</summary>
            public bool Joined;
            public Wing Of(int side) => Wings[0].Side == side ? Wings[0] : Wings[1];
        }

        /// <summary>From the back of the platform to the wall beside it.</summary>
        public const float WallOff = 0.45f;
        const float LintelHigh = 7.2f, WingBeyond = 3.0f;

        public Cover Around { get; private set; }
        /// <summary>The upper station.</summary>
        internal StationSpec Over => _upper.Spec;

        /// <summary>What was found to fit when the station was planned is not refused later for a few centimetres: by numbers with two decimals in the record, or after it was relocated.</summary>
        const float Give = 0.25f;

        /// <summary>Why the building does not fit, when it is planned; null when it does. Stricter than what is asked of a record.</summary>
        public string WrapRefused() => WrapOf(out string why, 0f) == null ? why : null;

        Cover WrapOf(out string why, float give)
        {
            int far0 = give > 0f ? 80 : 76;
            why = "no stairs"; if (Stairs.Length == 0 || Lower.Bridge != 0f) return null; Layout plan = Lower.Plan; StationSpec low = Lower.Spec; var o = new Cover { Whole = Kept.Clear, Last0 = Lower.Spec.Z0 + 0.45f, Last1 = Lower.Spec.Z1 - 0.45f };
            o.X0 = plan.LeftSide ? plan.Platforms[0].X0 - WallOff : plan.Tracks[0] - 3.2f; o.X1 = plan.RightSide ? plan.Platforms[plan.Platforms.Length - 1].X1 + WallOff : plan.Tracks[plan.Tracks.Length - 1] + 3.2f;
            // how far a place is beyond the edge of what is above: its platforms, or its tracks where there is no platform on that side
            Layout above = _upper.Plan; float Past(Vector3 p, int side) { if (Middle != null || (side > 0 ? above.RightSide : above.LeftSide)) return BeyondUpper(p, side, out _); _above.Locate(p, out float x, out _, out float z, 500f); return side * (x - above.At(above.Tracks[side > 0 ? above.Tracks.Length - 1 : 0], Math.Clamp(z, _up.Z0, _up.Z1))) - Viaduct.DeckEdge - 0.1f; }
            float centre = float.NaN, best = float.MaxValue; for (float z = low.Z0; z <= low.Z1; z += 1f) { _above.Locate(Low((o.X0 + o.X1) / 2f, 0f, z), out float x, out _, out float at, 500f); if (at > _up.Z0 && at < _up.Z1 && MathF.Abs(x) < best) { best = MathF.Abs(x); centre = z; } } why = "not over the platforms"; if (float.IsNaN(centre)) return null;
            foreach (int dir in new[] { -1, 1 })
            {
                int side = Past(Low((o.X0 + o.X1) / 2f, 0f, centre + dir * 3f), 1) > Past(Low((o.X0 + o.X1) / 2f, 0f, centre - dir * 3f), 1) ? 1 : -1; int n = (int)MathF.Ceiling(o.X1 - o.X0) + 3; var w = new Wing { Side = side, Dir = dir, From = o.X0 - 1f, At = new float[n] };
                float beyond = Middle != null ? 0.24f : 0.02f; for (int i = 0; i < n; i++)
                {
                    float x = w.From + i, z = centre; int k = 0; for (; k < far0 && Past(Low(x, 0f, z), side) < beyond; k++) z += dir; if (k == far0) { why = "too flat"; return null; }
                    // where the lines cross askew the middle may lie beyond the edge already
                    if (k == 0) for (; k < 80 && Past(Low(x, 0f, z), side) >= beyond; k++) z -= dir; float a = z - dir, c = z + (k == 0 ? 0f : dir); if (Past(Low(x, 0f, z), side) >= beyond) c = z; else a = z;
                    for (int m = 0; m < 14; m++) { float h = (a + c) / 2f; if (Past(Low(x, 0f, h), side) < beyond) a = h; else c = h; } w.At[i] = c;
                }
                float end = w.Whole(o.X0, o.X1) + dir * 0.5f; foreach (Stair s in Stairs) if (s.Side == side) { w.Stairs = true; float f = s.Z(s.Length + WingBeyond); end = dir > 0 ? MathF.Max(end, f) : MathF.Min(end, f); } /* nothing to cover there: the viaduct is the roof, and the end is open */ if (!w.Stairs) end = w.Inner(o.X0, o.X1); 
                // the platforms end under what is above
                float last = (dir > 0 ? low.Z1 : low.Z0) - dir * 0.45f; if (dir * end > dir * last && !w.Stairs && dir * last > dir * centre + (give > 0f ? 0.5f : 2f) /* the middle is found in steps of a metre */) { end = last; w.Short = true; }
                if (dir > 0 && Kept.Ending is EndHall hall) { o.Wings[1] = w; if (o.Wings[0] == null || (why = EndFits(o, hall, give)) != null) return null; w.Short = false; end = low.Z1 + ModernStation.HeadGap; }
                w.End = MathF.Round(end, 2);
                why = "the lower platforms end before it"; if (!(dir > 0 && Kept.Ending != null) && dir * w.End > (dir > 0 ? low.Z1 : -low.Z0) - 0.4f + give) return null; o.Wings[dir > 0 ? 1 : 0] = w;
            }
            why = "both the same"; if (o.Wings[0].Side == o.Wings[1].Side) return null;
            // heights
            float r0 = float.MaxValue, r1 = float.MinValue; for (float z = o.Least; z < o.Most; z += 2f) { r0 = MathF.Min(r0, _low.Rise(z)); r1 = MathF.Max(r1, _low.Rise(z)); } o.Base = r0 - 1.8f; o.Sill = r1 + low.PlatformTop + 1.0f; o.Lintel = r1 + LintelHigh; float up = _up.Origin.Y - _low.Origin.Y;
            float g0 = float.MaxValue, g1 = float.MinValue; foreach (Wing w in o.Wings) foreach (float x in new[] { o.X0, o.X1 }) { BeyondUpper(Low(x, 0f, w.Edge(x)), 1, out float g); g0 = MathF.Min(g0, g); g1 = MathF.Max(g1, g); }
            if (Middle != null) { o.Ceiling = MathF.Min(RoomLevel + 2.95f, up + ModernStation.LowestDeck(_up, Middle.Z0, Middle.Z1) - 0.34f); o.Middle = RoomLevel - 0.05f - Girder; }
            else { float high = float.MinValue, y = float.MinValue; foreach (Stair s in Stairs) high = MathF.Max(high, MathF.Max(s.High0, s.High1)); for (float g = g0; g <= g1; g += 1f) y = MathF.Max(y, _up.Rise(g)); o.Ceiling = high + 2.45f; o.Middle = up + Viaduct.Under + y + 0.05f; }
            if (Middle != null && ModernStation.NextStorey(_up, Middle) is float next && next - Middle.Level > 2.9f) o.Ceiling = up + next + 0.30f - 0.34f;      // its upper edge is that of the storeys beside it
            o.Top = o.Ceiling + 0.34f; why = "too low"; if (o.Ceiling < o.Lintel + 1.2f - give || o.Middle < o.Lintel - 0.6f - give) return null;
            // its own gates and footbridges stand beyond it
            why = "gates or a footbridge in the way"; float reach = ModernStation.GateHalf + 1f - give; if (Kept.Gates.Exists(e => e.Z > o.Wall(-1, e.Side < 0 ? o.X0 : o.X1) - reach && e.Z < o.Wall(1, e.Side < 0 ? o.X0 : o.X1) + reach)) return null; foreach (Span q in Kept.Bridges) { var (a, c) = ModernStation.BridgeStrip(low, q); if (a < o.Most + 0.5f - give && c > o.Least - 0.5f + give) return null; }
            _under.Locate(Up(0f, 0f, 0f), out float near, out _, out _, 500f); o.Near = MathF.Sign(near); o.Joined = Door != null && MathF.Min(Door.In, Door.Out) > 0.2f - ModernStation.UpperWall(_upper.Plan, -1) && MathF.Max(Door.In, Door.Out) < ModernStation.UpperWall(_upper.Plan, 1) - 0.2f; if (o.Joined)
            {
                float line = o.Near > 0 ? o.X1 : o.X0, a = -ModernStation.UpperWall(_upper.Plan, -1), c = ModernStation.UpperWall(_upper.Plan, 1);
                for (float z = o.Wings[0].Edge(line) - 6f; z <= o.Wings[1].Edge(line) + 6f; z += 0.05f) { _above.Locate(Low(line, 0f, z), out float x, out _, out float v, 500f); if (Kept.Clear) x = InPlan(_upper.Plan, x, v); if (x > a && x < c) { o.Hall0 = MathF.Min(o.Hall0, z); o.Hall1 = MathF.Max(o.Hall1, z); } }
                why = "the lower platforms end beside the hall"; if (o.Wings[0].Short && o.Hall0 < o.Z0 + 0.5f - give || o.Wings[1].Short && o.Hall1 > o.Z1 - 0.5f + give) return null;
            }
            else if (Door != null)
            {
                // the way may cross the wall askew: all of its thickness
                float line = o.Near > 0 ? o.X1 : o.X0, a = MathF.Min(Door.In, Door.Out) - 0.3f, c = MathF.Max(Door.In, Door.Out) + 0.3f; foreach (float off in new[] { -0.3f, 0.45f }) for (float z = Door.Gap0 - 8f; z <= Door.Gap1 + 8f; z += 0.05f) { _above.Locate(Low(line + o.Near * off, 0f, z), out float x, out _, out float v, 500f); if (Kept.Clear) x = InPlan(_upper.Plan, x, v); if (x > a && x < c) { o.Way0 = MathF.Min(o.Way0, z); o.Way1 = MathF.Max(o.Way1, z); } }
                o.Way0 = MathF.Min(o.Way0, Door.Gap0 - 0.45f); o.Way1 = MathF.Max(o.Way1, Door.Gap1 + 0.45f);
            }
            if (Kept.Far is Entry far)
            {
                why = "the far hall"; if (far.Side == o.Near || !far.Hall || !(far.Side > 0 ? plan.RightSide : plan.LeftSide) || !(far.Street > -ModernStation.GateLow(low.PlatformTop) - 0.02f && far.Street < low.PlatformTop + 0.17f) || !FarFits(o, far.Z, give)) return null;
            }
            float slack = Kept.Lobby != null ? give : 0f /* without it, it is no reason to refuse */, roof = ModernStation.HallTop(_upper.Spec, out _, out bool tight); if (Middle != null) o.Storey = RoomLevel - 0.05f; if (!tight && up + roof > o.Sill + 2.2f - slack && up + roof + 1.8f < o.Middle + slack) o.Eaves = up + roof - 0.04f;
            if (Lower.Raised != null)
            {
                o.Joined = true; o.Eaves = float.NaN; o.Hall0 = float.MaxValue; o.Hall1 = float.MinValue; o.Base = r0 + Viaduct.DeckUnder; o.Ground = up + _upper.Floor; o.Low = up + roof - 0.04f; why = "no room below"; if (o.Base - o.Ground < 3.2f - give) return null;
                _under.Locate(Up(0f, 0f, 10f), out float ahead, out _, out _, 500f); _along = MathF.Abs(ahead) < MathF.Abs(near) ? 1 : -1; float line = o.Near > 0 ? o.X1 : o.X0, a = -ModernStation.UpperWall(_upper.Plan, -1), c = ModernStation.UpperWall(_upper.Plan, 1);
                for (float z = o.Wings[0].Edge(line) - 6f; z <= o.Wings[1].Edge(line) + 6f; z += 0.05f) { _above.Locate(Low(line, 0f, z), out float x, out _, out float v, 500f); if (Kept.Clear) x = InPlan(_upper.Plan, x, v); if (x > a && x < c) { o.Open0 = MathF.Min(o.Open0, z); o.Open1 = MathF.Max(o.Open1, z); } }
                if (Kept.Clear) { o.Open0 = MathF.Max(o.Open0, o.Base0); o.Open1 = MathF.Min(o.Open1, o.Base1); }      // askew the hall is wider than the room
            }
            why = null; return o;
        }

        /// <summary>Where the middle of the upper station comes to the far wall, along the lower track.</summary>
        float FarAt(Cover o) { float x = o.Near > 0 ? o.X0 : o.X1; return (o.Wings[0].Edge(x) + o.Wings[1].Edge(x)) / 2f; }

        bool FarFits(Cover o, float z, float give) => MathF.Abs(z - FarAt(o)) < 6f + give && z - ModernStation.FarHalf > o.Z0 + 1f - give && z + ModernStation.FarHalf < o.Z1 - 1f + give;

        /// <summary>The far hall when the ground before it is so high; null when there is no platform on that side.</summary>
        public Entry? FarFor(float street, float reach = Entry.Usual) { if (Around == null || Lower.Raised != null || !(Around.Near < 0 ? Lower.Plan.RightSide : Lower.Plan.LeftSide)) return null; var e = new Entry(-Around.Near, FarAt(Around), street, reach, false, true); return FarFits(Around, e.Z, 0f) ? e : (Entry?)null; }

        /// <summary>Is a place of the upper station in the far hall or on the steps and the square before it? No column there.</summary>
        public bool InFar(float x, float z, float more)
        {
            if (Kept.Lobby != null) return InLobby(x, z, more); if (Kept.Far == null || !_under.Locate(Up(x, 0f, z), out float across, out _, out float along, 500f)) return false; return InFarBelow(across, along, more);
        }

        /// <summary>The same for a place of the lower station.</summary>
        public bool InFarBelow(float across, float along, float more) { if (Kept.Lobby != null) return InLobby(StationShape.ToMap(Lower.Bent, Lower.Bent.Map(new Vector3(InPlan(Lower.Plan, across, along), 0f, along))), more); if (!(Kept.Far is Entry e)) return false; float back = e.Side * Lower.Plan.At(BackOf(e.Side), Math.Clamp(along, _low.Z0, _low.Z1)); return MathF.Abs(along - e.Z) < ModernStation.FarHalf + more && e.Side * across > back - 0.5f && e.Side * across < back + Deep(Lower.Spec, e, e.Reach) + more; }

        string WrapText() => !Kept.Wrap ? "" : " wrap" + (Kept.Far is Entry e ? string.Format(CultureInfo.InvariantCulture, " far:{0}:{1:0.##}:{2:0.##}:{3:0.##}", e.Side > 0 ? "right" : "left", e.Z, e.Street, e.Reach) : "") + (Kept.Ending is EndHall h ? string.Format(CultureInfo.InvariantCulture, " end:{0:0.##}:{1:0.##}", h.Street, h.Reach) : "") + LobbyText() + (Kept.Clear ? " clear" : "") + DownText();

        static void ParseWrap(Record r, ref string[] w)
        {
            int at = Array.IndexOf(w, "wrap"); if (at < 0) return; r.Wrap = true;
            foreach (string p in w.Skip(at + 1))
            {
                string[] q = p.Split(':'); if (p == "clear") { if (r.Clear) throw new InvalidDataException("cross"); r.Clear = true; continue; } if (q[0] == "down") { if (r.Down != null) throw new InvalidDataException("cross"); r.Down = ParseDown(q); continue; } if (q[0] == "lobby") { if (r.Lobby != null) throw new InvalidDataException("cross"); r.Lobby = ParseLobby(q); continue; } bool far = q[0] == "far"; int first = far ? 2 : 1; if (far ? q.Length != 5 || r.Far != null || r.Ending != null || q[1] != "right" && q[1] != "left" : q[0] != "end" || q.Length != 3 || r.Ending != null) throw new InvalidDataException("cross");
                float[] v = new float[q.Length - first]; for (int i = 0; i < v.Length; i++) if (!float.TryParse(q[i + first], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) throw new InvalidDataException("cross"); float reach = v[v.Length - 1]; if (!(reach >= Entry.Least && reach <= Entry.Usual)) throw new InvalidDataException("cross");
                if (far) r.Far = new Entry(q[1] == "right" ? 1 : -1, v[0], v[1], reach, false, true); else r.Ending = new EndHall(v[0], reach);
            }
            w = w.Take(at).ToArray();
        }

        /// <summary>Places in the map so far outside of the walls beside the lower platforms, at the height of the track there; "high": only where a wing goes up beside the viaduct.</summary>
        public List<Vector3> BesideWalls(float off, bool high)
        {
            var r = new List<Vector3>(); Cover o = Around; foreach (int g in new[] { -1, 1 }) for (float z = o.Wall(-1, g < 0 ? o.X0 : o.X1); z < o.Wall(1, g < 0 ? o.X0 : o.X1) + 1.5f; z += 1.5f)
            {
                float wall = g < 0 ? o.X0 : o.X1, at = MathF.Min(z, o.Wall(1, wall)); if (high && at > o.Wings[0].Edge(wall) - 2f && at < o.Wings[1].Edge(wall) + 2f) continue;
                if (!high && g == o.Near && at > MathF.Min(o.Hall0, o.Way0) - 1f && at < MathF.Max(o.Hall1, o.Way1) + 1f) continue; r.Add(Low(wall + g * off, 0f, at));
            } return r;
        }

        /// <summary>Between the hall and the lower platforms, in the frame of the upper station; along it as far as it goes on both sides.</summary>
        public (float X0, float X1, float Z0, float Z1) HallSpan() { float x0 = -ModernStation.UpperWall(_upper.Plan, -1), x1 = ModernStation.UpperWall(_upper.Plan, 1), a = Towards * Viaduct.End(_upper.Extra), p = Reaches(x0, 0f), q = Reaches(x1, 0f); return (x0, x1, MathF.Min(a, MathF.Min(p, q)), MathF.Max(a, MathF.Max(p, q))); }

        /// <summary>Is a place of the upper station on the hall's side of the lower platforms?</summary>
        public bool BeforeLower(float x, float z) { int e = Towards; return e * z < e * Reaches(x, 0f) + 0.7f; }

        /// <summary>Places in the map all over it, at the height of the hall's floor.</summary>
        public List<Vector3> HallOver()
        {
            var r = new List<Vector3>(); if (!Around.Joined) return r; var (x0, x1, _, _) = HallSpan(); int e = Towards, n = (int)MathF.Ceiling((x1 - x0) / 1.5f);
            for (int i = 0; i <= n; i++) { float x = x0 + (x1 - x0) * i / n, to = e * Reaches(x, 0.8f); for (float z = Viaduct.End(_upper.Extra) + 0.5f; z < to; z += 1.5f) { Vector3 p = Up(x, 0f, e * z); p.Y = _up.Origin.Y + _upper.Floor; r.Add(p); } } return r;
        }

        /// <summary>Which way along the upper track the hall is joined to the rest of the building.</summary>
        public int Towards => Middle?.End ?? Door?.End ?? (Around != null && !float.IsNaN(Around.Ground) ? _along : 0); int _along;

        /// <summary>Where a line x of the upper station comes so near to the back of the platform beside the hall. In the frame of the upper station.</summary>
        public float Reaches(float x, float before)
        {
            Layout under = Lower.Plan; int to = Around.Near; Layout.Platform o = to > 0 ? under.Platforms[under.Platforms.Length - 1] : under.Platforms[0]; float edge = to > 0 ? (under.RightSide ? o.X1 : Around.X1 - WallOff) : under.LeftSide ? o.X0 : Around.X0 + WallOff;
            float Before(float z) { _under.Locate(Up(x, 0f, z), out float across, out _, out float at, 500f); return to * (across - under.At(edge, Math.Clamp(at, _low.Z0, _low.Z1))); }
            int e = Towards; float a = e * Viaduct.End(_upper.Extra), c = a; for (int i = 0; i < 120 && Before(c) > before; i++) c += e; a = c - e; for (int k = 0; k < 14; k++) { float m = (a + c) / 2f; if (Before(m) > before) a = m; else c = m; } return c;
        }
    }
}
