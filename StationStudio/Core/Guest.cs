using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace StationStudio
{
    /// <summary>
    /// A whole station somebody made as a building of the game, for straight elevated tracks: where people walk and wait and where trains stop in it,
    /// seen from halfway along its tracks (z along them, y = 0 on them) as if it stood on straight ones. A station keeps all of this in its record: the
    /// ways are in the save, so they must stay as they are whatever becomes of that building. The model itself is always taken from the game, see Whole.
    /// </summary>
    public sealed class Guest
    {
        /// <summary>The name of the building in the game.</summary>
        public readonly string Asset;
        /// <summary>How its model lies.</summary>
        public readonly Whole.Seat Seat;
        /// <summary>Half the length of the model along the track; its ground, from the track; from there up to Low it is made higher or lower to reach the ground there is.</summary>
        public readonly float Half, Ground, Low;
        public readonly List<Walkways.Place> Stops = new List<Walkways.Place>();
        public readonly List<Vector3[]> Waiting = new List<Vector3[]>();
        public readonly List<Walkways.Way> Ways = new List<Walkways.Way>();
        /// <summary>Where the ways come to the ground, and to which side along the track they go there.</summary>
        public readonly List<(Vector3 P, int Way)> Exits = new List<(Vector3, int)>();

        /// <summary>The station is so much longer than the model.</summary>
        public const float More = 2f;
        /// <summary>The ground may lie so much higher or lower than that of the model.</summary>
        public const float Give = 2.5f;
        /// <summary>From the lot's inner edge to an exit, at least and at most.</summary>
        const float Near = 0.6f, Far = 7f;

        public Guest(string asset, Whole.Seat seat, float half, float ground, float low)
        {
            Asset = asset; Seat = seat; Half = half; Ground = ground; Low = low;
            if (string.IsNullOrWhiteSpace(asset) || asset.Length > 200 || asset.IndexOf('\n') >= 0 || !(half >= 10f && half <= 400f) || !(ground < -3f && ground >= -60f) || !(low > ground + 0.5f && low <= 0f)) throw new ArgumentException("guest");
        }

        public float Length => MathF.Ceiling(2f * Half + More);

        /// <summary>The same place where the ground lies at this height.</summary>
        public Vector3 Fit(Vector3 p, float ground) { p.Y += (ground - Ground) * MathF.Max(0f, MathF.Min(1f, (Low - p.Y) / (Low - Ground))); return p; }

        /// <summary>The exits on a side of the track, the one with the lot first.</summary>
        public List<(Vector3 P, int Way)> On(int side) { var r = Exits.FindAll(e => e.P.X * side > 0f); r.Sort((a, b) => MathF.Abs(a.P.Z) != MathF.Abs(b.P.Z) ? MathF.Abs(a.P.Z).CompareTo(MathF.Abs(b.P.Z)) : a.P.Z.CompareTo(b.P.Z)); return r; }

        /// <summary>How far from the track the columns of Over would stand (half a metre inside the lot) for its exits to be on the lots; empty when they are too far apart.</summary>
        public (float Least, float Most) Reach(int side)
        {
            float least = float.MinValue, most = float.MaxValue; foreach (var e in On(side)) { float x = MathF.Abs(e.P.X); least = MathF.Max(least, x - Far - Over.Lot); most = MathF.Min(most, x - Near - Over.Lot); }
            return (MathF.Ceiling(least * 10f) / 10f, MathF.Floor(most * 10f) / 10f);
        }

        /// <summary>The middle of the square before an exit, along the track.</summary>
        public static float SquareZ((Vector3 P, int Way) exit) => exit.P.Z + exit.Way * 2.5f;

        // ---------------------------------------------------------------- the record

        static string N(float v) { v = MathF.Round(v * 100f) / 100f; return (v == 0f ? 0f : v).ToString("0.##", CultureInfo.InvariantCulture); }
        static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        static string N(Vector3 p) => N(p.X) + " " + N(p.Y) + " " + N(p.Z);

        public IEnumerable<string> ToLines()
        {
            yield return "guest " + Seat.Quarters.ToString(CultureInfo.InvariantCulture) + " " + N(Seat.Height) + " " + N(Seat.Beside) + " " + N(Seat.Along) + " " + N(Half) + " " + N(Ground) + " " + N(Low) + " " + Asset;
            foreach (Walkways.Place p in Stops) yield return (p.Subway ? "halts " : "halt ") + N(p.P) + " " + N(p.Heading);
            foreach (Vector3[] a in Waiting) yield return "wait " + string.Join(" ", Array.ConvertAll(a, N));
            foreach (Walkways.Way w in Ways) yield return "walk " + w.From.ToString(CultureInfo.InvariantCulture) + " " + w.To.ToString(CultureInfo.InvariantCulture) + " " + N(w.A) + " " + N(w.B) + " " + N(w.C) + " " + N(w.D);
            foreach (var e in Exits) yield return "exit " + (e.Way > 0 ? "1 " : "-1 ") + N(e.P);
        }

        public static Guest Parse(string[] lines, ref int at)
        {
            string[] w = lines[at++].Split(new[] { ' ' }, 9); if (w.Length != 9) throw new InvalidDataException("line " + at);
            var g = new Guest(w[8], new Whole.Seat(int.Parse(w[1], NumberStyles.None, CultureInfo.InvariantCulture), F(w[2]), F(w[3]), F(w[4])), F(w[5]), F(w[6]), F(w[7]));
            for (; at < lines.Length; at++)
            {
                string l = lines[at]; int gap = l.IndexOf(' '); string word = gap < 0 ? "" : l.Substring(0, gap); if (word != "halt" && word != "halts" && word != "wait" && word != "walk" && word != "exit") break;
                float[] v = Array.ConvertAll(l.Substring(gap + 1).Split(' '), F); Vector3 P(int i) => new Vector3(v[i], v[i + 1], v[i + 2]); void Need(bool fine) { if (!fine) throw new InvalidDataException("a line of the guest: " + l); }
                if (word == "halt" || word == "halts") { Need(v.Length == 4); g.Stops.Add(new Walkways.Place { P = P(0), Heading = v[3], Subway = word == "halts" }); }
                else if (word == "wait") { Need(v.Length >= 9 && v.Length % 3 == 0); var a = new Vector3[v.Length / 3]; for (int i = 0; i < a.Length; i++) a[i] = P(3 * i); g.Waiting.Add(a); }
                else if (word == "walk") { Need(v.Length == 14 && v[0] >= 0f && v[1] >= 0f); g.Ways.Add(new Walkways.Way { From = (int)v[0], To = (int)v[1], A = P(2), B = P(5), C = P(8), D = P(11) }); }
                else { Need(v.Length == 4 && (v[0] == 1f || v[0] == -1f)); g.Exits.Add((P(1), (int)v[0])); }
            }
            return g;
        }

        /// <summary>What a station with it cannot do without; "" = all is there.</summary>
        public string Lacks()
        {
            var r = new List<string>(); if (Stops.Count == 0) r.Add("no stop for trains"); if (Waiting.Count == 0) r.Add("no area to wait in"); if (Ways.Count == 0) r.Add("no way for people"); if (Exits.Count == 0) r.Add("no way that comes to the ground");
            foreach (int side in new[] { 1, -1 }) if (On(side).Count > 0) { var (a, b) = Reach(side); if (a > b) r.Add("its exits on one side are not equally far from the track"); }
            return string.Join(", ", r);
        }

        // ---------------------------------------------------------------- measuring

        /// <summary>A way for people in the building, in its own frame. Ends with the same number meet; Down: the end lies on the ground.</summary>
        public struct Step { public Vector3 A, B, C, D; public int From, To; public bool DownA, DownD; }

        /// <summary>
        /// Looks at a building of the game that is a station: the bounds of its model, its tracks (one line, level, along one side of it), ways, areas to wait in and stops, all in
        /// its own frame. Throws, with what is wrong with it in words, when it cannot be used.
        /// </summary>
        public static Guest Of(string asset, Vector3 min, Vector3 max, List<(Vector3 A, Vector3 D)> tracks, List<Step> ways, List<Vector3[]> waiting, List<(Vector3 P, float Heading, bool Subway)> stops)
        {
            if (tracks.Count == 0) throw new InvalidDataException("it has no track of its own"); float x = 0f, z = 0f, low = float.MaxValue, high = float.MinValue, y = 0f; foreach (var t in tracks) { x += MathF.Abs(t.D.X - t.A.X); z += MathF.Abs(t.D.Z - t.A.Z); low = MathF.Min(low, MathF.Min(t.A.Y, t.D.Y)); high = MathF.Max(high, MathF.Max(t.A.Y, t.D.Y)); y += t.A.Y + t.D.Y; }
            if (high - low > 0.3f) throw new InvalidDataException("its tracks are not level"); if (MathF.Min(x, z) > 0.02f * MathF.Max(x, z)) throw new InvalidDataException("its tracks are not straight"); y /= 2f * tracks.Count; if (y < 4f) throw new InvalidDataException($"its tracks are only {y:0.0} m above the ground; only elevated stations can be used so far");
            var turn = new Whole.Seat(x > z ? 1 : 0, 0f, 0f, 0f); float least = float.MaxValue, most = float.MinValue; foreach (var t in tracks) foreach (Vector3 p in new[] { t.A, t.D }) { float b = turn.Turn(p).X; least = MathF.Min(least, b); most = MathF.Max(most, b); }
            if (most - least > 0.6f) throw new InvalidDataException("it has several tracks beside each other; only stations at one line of tracks can be used so far");
            Vector3 u = turn.Turn(min), v = turn.Turn(max); float z0 = MathF.Min(u.Z, v.Z), z1 = MathF.Max(u.Z, v.Z); var seat = new Whole.Seat(turn.Quarters, R(y), R((least + most) / 2f), R((z0 + z1) / 2f));
            float floor = 0f; foreach (Step w in ways) foreach (Vector3 p in new[] { w.A, w.D }) if (p.Y > 3f && p.Y < y - 1f) floor = MathF.Min(floor, p.Y - y); floor = MathF.Min(floor == 0f ? -1.5f : floor - 1.5f, -0.5f); if (floor < 1f - y) floor = 1f - y;
            var g = new Guest(asset, seat, MathF.Ceiling((z1 - z0) * 5f) / 10f, R(-y), R(floor)); float Head(float h) { Vector3 d = seat.Turn(new Vector3(MathF.Sin(h), 0f, MathF.Cos(h))); return MathF.Atan2(d.X, d.Z); }
            foreach (var p in stops) g.Stops.Add(new Walkways.Place { P = seat.Place(p.P), Heading = Head(p.Heading), Subway = p.Subway }); foreach (Vector3[] a in waiting) if (a.Length >= 3) g.Waiting.Add(Array.ConvertAll(a, seat.Place));
            // where the ends of several ways meet they need not be exactly in one place
            var at = new Dictionary<int, (Vector3 Sum, int Count, bool Down)>(); void Add(int n, Vector3 p, bool down) { at.TryGetValue(n, out var o); at[n] = (o.Sum + p, o.Count + 1, o.Down || down); }
            var used = ways.FindAll(w => Vector3.Distance(w.A, w.D) > 0.1f && w.From != w.To); foreach (Step w in used) { Add(w.From, w.A, w.DownA); Add(w.To, w.D, w.DownD); } var name = new Dictionary<int, int>(); int Name(int n) { if (!name.TryGetValue(n, out int k)) name[n] = k = name.Count; return k; } Vector3 At(int n) => seat.Place(at[n].Sum / at[n].Count);
            foreach (Step w in used)
            {
                Vector3 a = At(w.From), d = At(w.To), b = seat.Place(w.B) + a - seat.Place(w.A), c = seat.Place(w.C) + d - seat.Place(w.D); g.Ways.Add(new Walkways.Way { A = a, B = b, C = c, D = d, From = Name(w.From), To = Name(w.To) });
                foreach (var (n, from) in new[] { (w.From, d), (w.To, a) }) if (at[n].Down && at[n].Count == 1) { Vector3 p = At(n); g.Exits.Add((p, MathF.Abs(p.Z - from.Z) > 0.5f ? MathF.Sign(p.Z - from.Z) : p.Z >= 0f ? 1 : -1)); }
            }
            string lacks = g.Lacks(); if (lacks.Length > 0) throw new InvalidDataException(lacks); int lineNo = 0; var lines = new List<string>(g.ToLines()); return Parse(lines.ToArray(), ref lineNo);       // as it will be read back
        }

        static float R(float v) => MathF.Round(v * 100f) / 100f;
    }

    public sealed partial class StationSpec
    {
        /// <summary>The station is a building of the game that is bent along the tracks; null = made here.</summary>
        public Guest Guest;
    }

    public sealed partial class Walkways
    {
        /// <summary>Everything of a guest, laid along the tracks.</summary>
        void Lodge(StationSpec s)
        {
            Guest g = s.Guest; float Street(float z) => s.Over.Street - _line.Rise(z); Vector3 On(Vector3 p) => M3(g.Fit(p, Street(p.Z))); Vector3 M3(Vector3 p) => M(p.X, p.Y, p.Z);
            foreach (Place p in g.Stops) { Vector3 d = On(p.P + new Vector3(MathF.Sin(p.Heading), 0f, MathF.Cos(p.Heading))) - On(p.P); Stops.Add(new Place { P = On(p.P), Heading = MathF.Atan2(d.X, d.Z), Subway = s.Subway != null && Array.IndexOf(s.Subway, true) >= 0 }); /* of the tracks there are */ }
            foreach (Vector3[] a in g.Waiting)
            {
                var r = new List<Vector3>(); for (int i = 0; i < a.Length; i++) { Vector3 p = a[i], q = a[(i + 1) % a.Length]; int n = _line.Straight ? 1 : Math.Max(1, (int)MathF.Ceiling(MathF.Abs(q.Z - p.Z) / 6f)); for (int k = 0; k < n; k++) r.Add(On(Vector3.Lerp(p, q, k / (float)n))); }
                Waiting.Add(r.ToArray());
            }
            int nodes = 0;
            foreach (Way w in g.Ways)
            {
                // a curve through the places at a third and at two thirds of it
                Vector3 At(float t) { float u = 1f - t; return On(w.A * (u * u * u) + w.B * (3f * u * u * t) + w.C * (3f * u * t * t) + w.D * (t * t * t)); }
                Vector3 a = On(w.A), p = At(1f / 3f), q = At(2f / 3f), d = On(w.D);
                Ways.Add(new Way { A = a, B = (-5f * a + 18f * p - 9f * q + 2f * d) / 6f, C = (2f * a - 9f * p + 18f * q - 5f * d) / 6f, D = d, From = w.From, To = w.To }); nodes = Math.Max(nodes, Math.Max(w.From, w.To) + 1);
            }
            _nodes = nodes;
            // a square before each exit, and from it a path to the road; the lot is that of the first, then comes the other side
            var exits = new List<(Vector3 P, int Way)>(); List<(Vector3 P, int Way)> own = g.On(Front), other = Back ? g.On(-Front) : new List<(Vector3, int)>(); exits.Add(own[0]); if (other.Count > 0) exits.Add(other[0]); exits.AddRange(own.GetRange(1, own.Count - 1)); if (other.Count > 1) exits.AddRange(other.GetRange(1, other.Count - 1));
            for (int i = 0; i < exits.Count; i++)
            {
                var (e, way) = exits[i]; int side = e.X > 0f ? 1 : -1; float r = s.Over.Reach(side) + Over.Lot, deep = LotDepth * 8f, x = MathF.Abs(e.X), z0 = e.Z - way * 0.7f, z1 = e.Z + way * 5f, z = e.Z + way * 1.6f;
                Vector3 G(float d, float at) => M(side * d, Street(at), at); float lo = MathF.Min(z0, z1), hi = MathF.Max(z0, z1);
                Squares.Add(new[] { G(r + 0.3f, lo), G(r + 0.3f, hi), G(r + deep - 0.3f, hi), G(r + deep - 0.3f, lo) });
                Vector3 p = G(MathF.Max(r + 2.4f, x), z), q = G(r, z); if (i == 0) p.Y = q.Y = 0f; Paths.Add(new Ground { A = p, B = Vector3.Lerp(p, q, 1f / 3f), C = Vector3.Lerp(p, q, 2f / 3f), D = q, Level = true });
                if (i == 0) foreach (float t in new[] { 2.2f, 4.2f }) Doors.Add(At(side * MathF.Min(r + deep - 1.2f, x + 1f), Street(e.Z + way * t), e.Z + way * t, -side));
            }
        }
    }
}
