using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// One station on two tracks that cross: an elevated one, whose record it is, and platforms on the ground under it (Lower), which have no way in
    /// of their own. From the outer edges of the upper platforms covered stairs go down to the lower ones, on both sides of the viaduct, and the
    /// hall under the viaduct opens to the nearer lower platform. People walk here: once such stations are in a save none of it may change.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>What is kept of it: the lower platforms, which stairs there are (lower platform, side of the upper station), and at which aisle of the hall the way to the near platform begins (1 right, -1 left, 0 = there is none).</summary>
        public sealed class Record { /* the hall across the end of the lower tracks */ public EndHall? Ending; /* the building goes on up to the shops there, see Lobby.cs */ public Lobby? Lobby; public StationShape Lower; public List<(int Platform, int Side)> Stairs = new List<(int, int)>(); public int Door; /* the floor between, over the lower track; 0 = none. And those of its legs that are left out */ public float Mid; public List<int> Without = new List<int>(); /* its own ways in from the street */ public List<Entry> Gates = new List<Entry>(); /* over the lower tracks, beside these */ public List<Span> Bridges = new List<Span>(); /* one building round both, see CrossWrap.cs, and its hall on the other side */ public bool Wrap; public Entry? Far; /* the building carries the viaducts: no columns in it or in its walls */ public bool Clear; /* and stairs from the lower platforms to the ground in it, see CrossDown.cs */ public Descent? Down; /* the back of a grand hall along the nearer lower platform: how much it is turned for that, see CrossRear.cs */ public float? Rear; }

        /// <summary>A covered stair, in the frame of the lower station: x across it, z along it. t: metres along the stair from its top.</summary>
        public sealed class Stair
        {
            public int Platform, Side, Dir;             // Dir: down the stair, along the lower track
            public float X0, X1, Start;                 // its sides, where it begins to go down
            public float Edge0, Edge1;                  // where the sides meet the edge of the upper platform
            public float High0, High1, High, Low;       // levels: the upper platform there, the top step, the foot
            public int Steps; public float R, Length;
            /// <summary>Corners of the line people walk on: (t, level).</summary>
            public readonly List<Vector2> Line = new List<Vector2>();
            /// <summary>The opening in the back of the upper platform, along the upper track.</summary>
            public float Gap0, Gap1;
            public float Middle => (X0 + X1) / 2f;
            public float Z(float t) => Start + Dir * t;
            public float Y(float t) { if (t <= 0f) return High; for (int i = 1; i < Line.Count; i++) if (t <= Line[i].X) { Vector2 p = Line[i - 1], q = Line[i]; return q.X - p.X < 1e-4f ? q.Y : p.Y + (q.Y - p.Y) * (t - p.X) / (q.X - p.X); } return Low; }
            /// <summary>The straight line from top to foot, and how far that of the steps goes above and below it.</summary>
            public float Chord(float t) => High + (Low - High) * Math.Clamp(t / Length, 0f, 1f);
            public float Above, Below;
            /// <summary>Its underside.</summary>
            public float Under(float t) => Chord(t) - Below - 0.45f;
            /// <summary>The first place from the top where the underside is less than this over the foot.</summary>
            public float Lower(float than) { float t = 0f; while (t < Length && Under(t) - Low > than) t += 0.1f; return t; }
        }

        /// <summary>The way from the hall to the near platform, in the frame of the upper station; x already with the sign of its side.</summary>
        public sealed class Way
        {
            public int Side, End;                       // of the aisle; +1: the hall ends towards the end of the track there
            public float X, In, Out;                    // where people walk, and the two walls
            public float Hall, ZIn, ZOut, ZX, ZLast;    // from the end of the hall to the edge of the platform along both walls and in the middle; where people are on it
            public float Floor, High;                   // levels of the hall and of the platform
            public int Steps; public float Foot, Head;  // where the steps begin and end
            /// <summary>The opening in the back of the lower platform, along the lower track.</summary>
            public float Gap0, Gap1, At, Last, Ceiling; public int Platform;     // At: where people step on it
        }

        /// <summary>Have its stairs an escalator, and on which side do people keep? See Dress.Moving. Of two stairs from a platform one goes up and the other down.</summary>
        public int Moving => _upper.Dress?.Moving ?? 0;
        public bool GoesUp(Stair s) => s.Side > 0 || !Stairs.Any(o => o.Platform == s.Platform && o.Side > 0);

        public Record Kept { get; private set; } public StationShape Lower => Kept.Lower; public readonly Stair[] Stairs; public readonly Way Door;
        /// <summary>Half the width of a stair, and how far from the upper edge it begins: beyond the gutter.</summary>
        public const float Half = 1.35f, Clear = 1.0f;
        const float Riser = 0.165f, Tread = 0.30f, Landing = 1.5f, FlightRise = 4.0f;

        Alignment _up, _low; Survey _above, _under; StationShape _upper;

        public Cross(StationShape upper, Record kept)
        {
            StationShape own = kept.Lower; if (!own.Shut || own.Raised != null && (kept.Door != 0 || kept.Far != null || kept.Ending != null || kept.Gates.Count > 0 || kept.Bridges.Count > 0) || !upper.Elevated || !upper.Inside || upper.Sections.Count != 1 || upper.Over != null || upper.Tower != 0 || own.Bridge != 0f && kept.Stairs.Count > 0) throw new ArgumentException("cross");
            Kept = new Record { Lower = StationShape.Parse(own.ToText()), Door = kept.Door, Mid = kept.Mid, Wrap = kept.Wrap, Far = kept.Far, Ending = kept.Ending, Lobby = kept.Lobby, Clear = kept.Clear, Down = kept.Down, Rear = kept.Rear }; Kept.Stairs.AddRange(kept.Stairs); Kept.Without.AddRange(kept.Without); Kept.Gates.AddRange(kept.Gates); Kept.Bridges.AddRange(kept.Bridges); CheckEntries(); CheckBridges(); _upper = upper; _up = upper.Bent; _low = Lower.Bent; _above = new Survey(upper.Line); _under = new Survey(Lower.Line);
            if (kept.Mid != 0f) { Middle = RoomOf(kept.Mid) ?? throw new ArgumentException("cross: no floor between"); if (kept.Without.Exists(i => i < 0 || i >= Middle.Legs.Count)) throw new ArgumentException("cross: legs"); } else if (kept.Without.Count > 0) throw new ArgumentException("cross: legs");
            if (kept.Stairs.Distinct().Count() != kept.Stairs.Count) throw new ArgumentException("cross: twice the same stair");
            Stairs = kept.Stairs.Select(p => StairOf(p.Platform, p.Side) ?? throw new ArgumentException("cross: a stair does not fit")).ToArray(); if (kept.Door != 0) Door = DoorOf(kept.Door) ?? throw new ArgumentException("cross: no way to the near platform");
            if (!Reached(Lower, Stairs.Select(t => t.Platform), Door?.Platform ?? -1)) throw new ArgumentException("cross: a platform without a way in");
            if (Kept.Lobby is Lobby l && Middle != null) Middle.To = l.To; if (Kept.Wrap) Around = WrapOf(out string why, Give) ?? throw new ArgumentException("cross: no building round it, " + why); CheckLobby(Give); CheckDown(Give); CheckRear(Give);
        }

        static bool Reached(StationShape lower, IEnumerable<int> stairs, int door)
        {
            var on = new HashSet<int>(stairs); if (door >= 0) on.Add(door); return on.Count > 0 && (lower.Bridge != 0f || on.Count == lower.Plan.Platforms.Length);
        }

        /// <summary>For looking at what is possible; not a station yet.</summary>
        Cross(StationShape upper, StationShape lower) { Kept = new Record { Lower = lower }; _upper = upper; _up = upper.Bent; _low = lower.Bent; _above = new Survey(upper.Line); _under = new Survey(lower.Line); }

        /// <summary>All stairs that fit and the way from the hall. Null when a lower platform could not be reached. "door": may the way from the hall be there?</summary>
        public static Record Between(StationShape upper, StationShape lower, Func<Way, bool> door = null)
        {
            var c = new Cross(upper, lower); c.Middle = c.RoomOf(null); if (c.Middle != null) { Record high = c.Joined(door); if (high != null && high.Stairs.Count > 0) /* else that floor would lead nowhere */ { high.Mid = c.Middle.Wanted; return high; } c.Middle = null; c.Kept.Stairs.Clear(); c.Kept.Door = 0; }
            return c.Joined(door);
        }

        Record Joined(Func<Way, bool> door)
        {
            Cross c = this; StationShape upper = _upper, lower = Lower; Record r = Kept; if (lower.Bridge == 0f) for (int i = 0; i < lower.Plan.Platforms.Length; i++) foreach (int side in new[] { 1, -1 }) if (c.StairOf(i, side) != null) r.Stairs.Add((i, side));
            Way best = null; foreach (int side in upper.Back ? new[] { upper.Front, -upper.Front } : new[] { upper.Front }) { Way w = c.DoorOf(side); if (w != null && (door == null || door(w)) && (best == null || MathF.Abs(w.ZX) < MathF.Abs(best.ZX) - 1f)) best = w; }
            // without a stair that place is only good for its own platform
            if (best != null) r.Door = best.Side; return Reached(lower, r.Stairs.Select(p => p.Platform), best?.Platform ?? -1) ? r : null;
        }

        /// <summary>Is the upper viaduct so low over the lower tracks there that the beams for the overhead wires would reach into it? The wires themselves pass below.</summary>
        public bool OverWires(float z)
        {
            Layout plan = Lower.Plan; const float beam = 8.15f; float x0 = plan.LeftSide ? plan.Platforms[0].X0 : plan.Tracks[0] - 2.8f, x1 = plan.RightSide ? plan.Platforms[plan.Platforms.Length - 1].X1 : plan.Tracks[plan.Tracks.Length - 1] + 2.8f;
            for (float x = x0; x <= x1; x += 0.5f) if (Crossing.On(_upper, _above, Low(x, beam, z), 0.45f, out float d) && d + Crossing.Deck > 0f) return true; return false;
        }

        Vector3 Low(float x, float y, float z) => StationShape.ToMap(_low, _low.Map(new Vector3(x, y, z)));
        Vector3 Up(float x, float y, float z) => StationShape.ToMap(_up, _up.Map(new Vector3(x, y, z)));

        /// <summary>How far a place in the map is beyond the outer edge of the upper platform on that side.</summary>
        float BeyondUpper(Vector3 p, int side, out float z) { _above.Locate(p, out float x, out _, out z, 500f); if (Middle != null) return side * x - (side > 0 ? Middle.X1 : -Middle.X0); Layout plan = _upper.Plan; return side * (x - plan.At(side > 0 ? plan.Platforms[plan.Platforms.Length - 1].X1 : plan.Platforms[0].X0, Math.Clamp(z, _up.Z0, _up.Z1))); }

        readonly Dictionary<int, float> _meets = new Dictionary<int, float>();
        /// <summary>Where the middle of the upper track passes over the stairs of a lower platform: asked for on both sides, with and without a floor between.</summary>
        float Meets(int platform, float stair, StationSpec low)
        {
            if (_meets.TryGetValue(platform, out float from)) return from; from = float.NaN; float best = float.MaxValue;
            for (float z = low.Z0; z <= low.Z1; z += 1f) if (_above.Locate(Low(stair, 0f, z), out float x, out _, out float at, 0f, 12f) && at > _up.Z0 && at < _up.Z1 && MathF.Abs(x) < best) { best = MathF.Abs(x); from = z; }
            return _meets[platform] = best > 1f ? float.NaN : from;
        }

        Stair StairOf(int platform, int side)
        {
            Layout plan = _upper.Plan; if (platform < 0 || platform >= Lower.Plan.Platforms.Length || side != 1 && side != -1 || Middle == null && !(side > 0 ? plan.RightSide : plan.LeftSide)) return null;
            Layout.Platform o = Lower.Plan.Platforms[platform]; StationSpec low = Lower.Spec, up = _upper.Spec; var s = new Stair { Platform = platform, Side = side, X0 = o.StairX - Half, X1 = o.StairX + Half };
            // the lower platform goes on under the edge of the upper one: from the place under its middle outwards
            float from = Meets(platform, o.StairX, low); if (float.IsNaN(from)) return null; s.Dir = BeyondUpper(Low(o.StairX, 0f, from + 1f), side, out _) > BeyondUpper(Low(o.StairX, 0f, from - 1f), side, out _) ? 1 : -1;
            float Where(float x, float beyond)
            {
                float z = from; int i = 0; for (; i < 400 && BeyondUpper(Low(x, 0f, z), side, out _) < beyond; i++) z += s.Dir * 0.25f; if (i == 400) return float.NaN;
                float a = z - s.Dir * 0.25f; for (int k = 0; k < 12; k++) { float m = (a + z) / 2f; if (BeyondUpper(Low(x, 0f, m), side, out _) < beyond) a = m; else z = m; } return MathF.Round(z, 3);
            }
            s.Edge0 = Where(s.X0, -0.02f); s.Edge1 = Where(s.X1, -0.02f); float b0 = Where(s.X0, Clear), b1 = Where(s.X1, Clear); if (float.IsNaN(s.Edge0 + s.Edge1 + b0 + b1)) return null; s.Start = s.Dir > 0 ? MathF.Max(b0, b1) : MathF.Min(b0, b1);
            if (MathF.Abs(s.Edge0 - s.Edge1) > 5f || s.Dir * (s.Start - s.Edge0) > 9f || s.Dir * (s.Start - s.Edge1) > 9f) return null;       // they cross too flatly
            BeyondUpper(Low(s.X0, 0f, s.Edge0), side, out float g0); BeyondUpper(Low(s.X1, 0f, s.Edge1), side, out float g1); s.Gap0 = MathF.Min(g0, g1) - 0.1f; s.Gap1 = MathF.Max(g0, g1) + 0.1f;
            if (Middle != null) { float a = MathF.Min(Middle.End * s.Gap0, Middle.End * s.Gap1), c = MathF.Max(Middle.End * s.Gap0, Middle.End * s.Gap1); if (a < Viaduct.End(up.Extra) + 0.3f || c > Middle.End * Middle.Last - 1.8f) return null; }
            else if (s.Gap0 < up.Wait0 + 1.5f || s.Gap1 > up.Wait1 - 1.5f) return null; var well = new Well(up); if (Middle == null && s.Gap1 > well.Far - 1.2f && s.Gap0 < Well.LiftZ + 2.8f) return null;
            float y0 = _low.Origin.Y; float Level(float g) => _up.Origin.Y + up.PlatformTop + _up.Rise(g) - y0; s.High0 = Level(g0); s.High1 = Level(g1); if (Middle != null) s.High0 = s.High1 = RoomLevel; s.High = (s.High0 + s.High1) / 2f;
            // how low the platform is depends on where the stair arrives
            float length = 25f; int n = 0, k0 = 0; for (int i = 0; i < 12; i++)
            {
                float rise = s.High - low.PlatformTop - _low.Rise(s.Z(length)); if (!(rise > 3f)) return null; int m = Math.Max(n, (int)MathF.Ceiling(rise / Riser - 1e-3f)); k0 = Math.Max(2, (int)MathF.Ceiling(rise / FlightRise)); float next = (m - k0) * Tread + (k0 - 1) * Landing; if (m == n && MathF.Abs(next - length) < 1e-4f) break; n = m; length = next;
            }
            s.Steps = n; s.Length = length; s.Low = low.PlatformTop + _low.Rise(s.Z(length)); s.R = (s.High - s.Low) / n; float t = 0f, y = s.High; int left = n; s.Line.Add(new Vector2(0f, y));
            for (int j = 0; j < k0; j++) { int f = left / (k0 - j); left -= f; t += (f - 1) * Tread; y -= f * s.R; s.Line.Add(new Vector2(t, y)); if (j < k0 - 1) { t += Landing; s.Line.Add(new Vector2(t, y)); } } s.Line[s.Line.Count - 1] = new Vector2(length, s.Low);
            foreach (Vector2 q in s.Line) { s.Above = MathF.Max(s.Above, q.Y - s.Chord(q.X)); s.Below = MathF.Max(s.Below, s.Chord(q.X) - q.Y); }
            float foot = s.Z(length + 3.2f); return foot > low.Wait1 || foot < low.Wait0 ? null : s;
        }

        Way DoorOf(int side)
        {
            Layout plan = _upper.Plan, under = Lower.Plan; StationSpec up = _upper.Spec, low = Lower.Spec; if (side != _upper.Front && !_upper.Back || Lower.Raised != null) return null;
            if (!_under.Locate(Up(0f, 0f, 0f), out float near, out _, out _, 500f)) return null; int to = MathF.Sign(near); if (to == 0 || !(to > 0 ? under.RightSide : under.LeftSide)) return null;
            var w = new Way { Side = side, Platform = to > 0 ? under.Platforms.Length - 1 : 0, Floor = up.Floor }; Layout.Platform o = under.Platforms[w.Platform]; float edge = to > 0 ? o.X1 : o.X0;
            float Before(float x, float z, out float at) { _under.Locate(Up(x, 0f, z), out float across, out _, out at, 500f); return to * (across - under.At(edge, Math.Clamp(at, _low.Z0, _low.Z1))); }
            float end = Viaduct.End(up.Extra); w.End = Before(0f, end, out _) < Before(0f, -end, out _) ? 1 : -1; w.Hall = w.End * end;
            float aisle = Viaduct.Aisle(plan, side), wide = MathF.Min(aisle + 4.3f, Viaduct.HallX(plan) - 0.5f); foreach (float x in plan.Tracks) if (side * x > aisle) wide = MathF.Min(wide, side * x - 0.5f); w.X = side * aisle; w.In = side * (aisle - 0.85f); w.Out = side * MathF.Max(wide, aisle + 0.85f);
            float Where(float x, float before, out float at)
            {
                float z = w.Hall; at = 0f; int i = 0; for (; i < 300 && Before(x, z, out at) > before; i++) z += w.End * 0.25f; if (i == 0 || i == 300) return float.NaN;
                float a = z - w.End * 0.25f; for (int k = 0; k < 12; k++) { float m = (a + z) / 2f; if (Before(x, m, out _) > before) a = m; else z = m; } Before(x, z, out at); return MathF.Round(z, 3);
            }
            w.ZIn = Where(w.In, 0f, out float a0); w.ZOut = Where(w.Out, 0f, out float a1); w.ZX = Where(w.X, 0f, out float a2); w.ZLast = Where(w.X, -1.7f, out float a3); if (float.IsNaN(w.ZIn + w.ZOut + w.ZX + w.ZLast) || MathF.Abs(w.ZIn - w.ZOut) > 9f || MathF.Abs(w.ZLast - w.ZX) > 5f) return null;
            w.Gap0 = MathF.Min(a0, a1); w.Gap1 = MathF.Max(a0, a1); w.At = a2; w.Last = a3; if (w.Gap0 < low.Wait0 + 1f || w.Gap1 > low.Wait1 - 1f || w.End * w.ZX > (w.End > 0 ? up.Z1 : -up.Z0) - 1f) return null;
            w.High = _low.Origin.Y + low.PlatformTop + _low.Rise(a2) - _up.Origin.Y; float rise = w.High - (w.Floor + 0.02f); w.Steps = MathF.Abs(rise) < 0.04f ? 0 : (int)MathF.Ceiling(MathF.Abs(rise) / Riser - 1e-3f); if (w.Steps > 14) return null;
            // the ceiling is that of the hall, but never above the tracks over it
            float top = MathF.Max(w.High, w.Floor), roof = MathF.Min(ModernStation.HallTop(up, out _, out _), top + 3.2f); for (float z = w.End * w.Hall; z < w.End * w.ZX + 4f; z += 2f) roof = MathF.Min(roof, Viaduct.DeckUnder + _up.Rise(w.End * z) - 0.3f); w.Ceiling = roof; if (roof - top < 2.35f) return null;
            w.Head = w.End * (MathF.Min(w.End * w.ZIn, w.End * w.ZOut) - 0.55f); w.Foot = w.Head - w.End * Math.Max(0, w.Steps - 1) * Tread; return w.End * (w.Foot - w.Hall) < 0.6f ? null : w;
        }

        // ------------------------------------------------------------ in the record

        public string[] ToLines()
        {
            string[] own = Lower.ToText().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); return new[] { string.Format(CultureInfo.InvariantCulture, "cross {0} door {1} stairs {2}", own.Length, Kept.Door > 0 ? "right" : Kept.Door < 0 ? "left" : "none", Kept.Stairs.Count == 0 ? "none" : string.Join(" ", Kept.Stairs.Select(p => string.Format(CultureInfo.InvariantCulture, "{0}:{1}", p.Platform, p.Side > 0 ? "right" : "left")))) + (Kept.Mid == 0f ? "" : string.Format(CultureInfo.InvariantCulture, " mid {0}", Kept.Mid) + string.Concat(Kept.Without.Select(i => string.Format(CultureInfo.InvariantCulture, " {0}", i)))) + EntriesText() + BridgesText() + RearText() + WrapText() }.Concat(own).ToArray();
        }

        public static Record Parse(string[] lines, ref int at)
        {
            string[] w = lines[at++].Split(' '); if (w.Length < 6 || w[0] != "cross" || w[2] != "door" || w[4] != "stairs" || !int.TryParse(w[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 6 || at + count > lines.Length) throw new InvalidDataException("cross");
            int Hand(string s) => s == "right" ? 1 : s == "left" ? -1 : throw new InvalidDataException("cross"); var r = new Record { Door = w[3] == "none" ? 0 : Hand(w[3]) };
            ParseWrap(r, ref w); ParseRear(r, ref w); ParseBridges(r, ref w); ParseEntries(r, ref w); int mid = Array.IndexOf(w, "mid"); if (mid > 0) { if (mid + 1 >= w.Length || !float.TryParse(w[mid + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out r.Mid) || !(r.Mid > 1f)) throw new InvalidDataException("cross"); foreach (string p in w.Skip(mid + 2)) r.Without.Add(int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture)); w = w.Take(mid).ToArray(); if (w.Length < 6) throw new InvalidDataException("cross"); }
            if (w[5] != "none") foreach (string p in w.Skip(5)) { string[] q = p.Split(':'); if (q.Length != 2) throw new InvalidDataException("cross"); r.Stairs.Add((int.Parse(q[0], NumberStyles.None, CultureInfo.InvariantCulture), Hand(q[1]))); }
            if (lines.Skip(at).Take(count).Any(l => l.StartsWith("cross ", StringComparison.Ordinal))) throw new InvalidDataException("cross");      // the lower one has none of its own
            r.Lower = StationShape.Parse(string.Join("\n", lines.Skip(at).Take(count))); at += count; return r;
        }

        // ------------------------------------------------------------ for the models

        /// <summary>Openings in the backs of the upper platforms on that side, along the upper track.</summary>
        public List<(float A, float C)> Gaps(int side) => Middle != null ? new List<(float, float)>() : Stairs.Where(s => s.Side == side).Select(s => (s.Gap0, s.Gap1)).OrderBy(g => g.Item1).ToList();

        /// <summary>What lies between a and c without these pieces.</summary>
        public static IEnumerable<(float A, float C)> Without(float a, float c, IEnumerable<(float A, float C)> pieces)
        {
            if (pieces != null) foreach (var (p, q) in pieces.OrderBy(g => g.A)) { if (q <= a || p >= c) continue; if (p > a) yield return (a, p); a = MathF.Max(a, q); } if (c > a) yield return (a, c);
        }
    }
}
