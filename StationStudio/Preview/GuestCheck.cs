using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

/// <summary>guest raw.txt model.bin: a station of another maker on tracks of several kinds: is its record read back, do the ways lie on its floors after the bending as they did before, does every exit lead to every platform?</summary>
static class GuestCheck
{
    public static Guest Read(string raw, string bin)
    {
        var tracks = new List<(Vector3, Vector3)>(); var ways = new List<Guest.Step>(); var areas = new List<Vector3[]>(); var stops = new List<(Vector3, float, bool)>(); Vector3 lo = new(1e9f), hi = new(-1e9f); foreach (var b in WholeView.Read(bin)) foreach (var p in b.V) { lo = Vector3.Min(lo, p.P); hi = Vector3.Max(hi, p.P); }
        foreach (string l in File.ReadAllLines(raw))
        {
            string[] w = l.Split(' '); float[] v = w.Skip(1).Select(float.Parse).ToArray(); Vector3 P(int i) => new(v[i], v[i + 1], v[i + 2]);
            if (w[0] == "track") tracks.Add((P(0), P(3))); else if (w[0] == "way") ways.Add(new Guest.Step { From = (int)v[0], To = (int)v[1], DownA = v[2] > 0, DownD = v[3] > 0, A = P(4), B = P(7), C = P(10), D = P(13) });
            else if (w[0] == "area") areas.Add(Enumerable.Range(0, v.Length / 3).Select(i => P(3 * i)).ToArray()); else if (w[0] == "stop") stops.Add((P(0), v[3], true));
        }
        return Guest.Of("NacCQstation02", lo, hi, tracks, ways, areas, stops);
    }

    static List<Vector3> Track(float length, float radius, float slope)
    {
        var r = new List<Vector3>(); float at = 0, h = 0; Vector3 p = new(1000, 600, -500); int n = (int)MathF.Ceiling(length / 20); float d = length / n; Vector3 Dir(float a) => new(MathF.Sin(a), slope, MathF.Cos(a));
        for (int i = 0; i < n; i++) { float next = radius == 0 ? h : h + d / radius; Vector3 a = p, e = p; int m = 200; for (int k = 0; k < m; k++) e += Dir(h + (next - h) * (k + .5f) / m) * (d / m); r.Add(a); r.Add(a + Dir(h) * (d / 3)); r.Add(e - Dir(next) * (d / 3)); r.Add(e); p = e; h = next; at += d; }
        return r;
    }

    public static StationShape Shape(Guest g, float radius, float slope, float street, float reach, int front = 1) { var t = Track(g.Length, radius, slope); return new StationShape("modern", t, front, true, -(-street - 10f > 5 ? 9.5f : 5f), Layout.Double, inside: true, subway: new[] { true, true }, over: new Over(street, reach, reach), guest: g); }

    /// <summary>Heights of the ways over the model's triangles under them, in the frame of the station.</summary>
    static List<float> Gaps(StationShape s, List<Whole.Body> model)
    {
        var w = new Walkways(s); var tri = new Dictionary<(int, int), List<(Vector3, Vector3, Vector3)>>(); foreach (var b in model) for (int i = 0; i < b.I.Count; i += 3) { var (p, q, r) = (b.V[b.I[i]].P, b.V[b.I[i + 1]].P, b.V[b.I[i + 2]].P); for (int x = (int)MathF.Floor(MathF.Min(p.X, MathF.Min(q.X, r.X))); x <= MathF.Max(p.X, MathF.Max(q.X, r.X)); x++) for (int z = (int)MathF.Floor(MathF.Min(p.Z, MathF.Min(q.Z, r.Z))); z <= MathF.Max(p.Z, MathF.Max(q.Z, r.Z)); z++) { if (!tri.TryGetValue((x, z), out var l)) tri[(x, z)] = l = new(); l.Add((p, q, r)); } }
        var gaps = new List<float>();
        foreach (var way in w.Ways) for (float t = .1f; t < 1; t += .1f)
        {
            float u = 1 - t; Vector3 o = w.ToModel(way.A * (u * u * u) + way.B * (3 * u * u * t) + way.C * (3 * u * t * t) + way.D * (t * t * t)); float best = float.NaN;
            if (tri.TryGetValue(((int)MathF.Floor(o.X), (int)MathF.Floor(o.Z)), out var l)) foreach (var (p, q, r) in l)
            {
                float d = (q.Z - r.Z) * (p.X - r.X) + (r.X - q.X) * (p.Z - r.Z); if (MathF.Abs(d) < 1e-7f) continue; float a = ((q.Z - r.Z) * (o.X - r.X) + (r.X - q.X) * (o.Z - r.Z)) / d, b = ((r.Z - p.Z) * (o.X - r.X) + (p.X - r.X) * (o.Z - r.Z)) / d, c = 1 - a - b; if (a < 0 || b < 0 || c < 0) continue;
                float gap = o.Y - (p.Y * a + q.Y * b + r.Y * c); if (gap < -.9f || gap > 1.2f) continue; if (float.IsNaN(best) || MathF.Abs(gap) < MathF.Abs(best)) best = gap;
            }
            gaps.Add(best);
        }
        return gaps;
    }

    public static bool Run(string raw, string bin)
    {
        Guest g = Read(raw, bin); foreach (string l in g.ToLines().Where(l => !l.StartsWith("w"))) Console.WriteLine(l); Console.WriteLine($"{g.Ways.Count} ways, {g.Waiting.Count} areas, length {g.Length}, reach {g.Reach(1)} {g.Reach(-1)}");
        bool all = true; List<float> plain = null; var parts = WholeView.Read(bin);
        foreach (var (radius, slope, street, reach) in new[] { (0f, 0f, -20f, 18f), (300f, 0f, -20f, 18f), (-150f, .01f, -20f, 17f), (120f, -.02f, -21.5f, 20f), (-700f, .01f, -18.5f, 22f) })
        foreach (int front in new[] { 1, -1 })
        {
            StationShape s = Shape(g, radius, slope, street, reach, front), t = StationShape.Parse(s.ToText()); var e = new List<string>(); if (t.Name != s.Name || t.ToText() != s.ToText()) e.Add("the record reads back differently"); s = t; g = s.Guest; Alignment al = s.Line;
            var model = parts.Select(b => Whole.Bend(b, g.Seat, al, MathF.Max(1.5f, al.Step), p => g.Fit(p, street - al.Rise(p.Z)))).ToList(); var gaps = Gaps(s, model); if (plain == null) plain = gaps;
            int none = gaps.Count(float.IsNaN), worse = 0; float worst = 0; for (int i = 0; i < gaps.Count; i++) { if (float.IsNaN(gaps[i]) != float.IsNaN(plain[i])) worse++; else if (!float.IsNaN(gaps[i])) worst = MathF.Max(worst, MathF.Abs(gaps[i] - plain[i])); }
            if (worst > .25f || worse > gaps.Count / 50) e.Add("the ways have left the floors");
            var w = new Walkways(s); var next = new Dictionary<int, List<int>>(); foreach (var q in w.Ways) { foreach (var (a, b) in new[] { (q.From, q.To), (q.To, q.From) }) { if (!next.TryGetValue(a, out var l)) next[a] = l = new(); l.Add(b); } }
            var place = new Dictionary<int, Vector3>(); foreach (var q in w.Ways) foreach (var (n, p) in new[] { (q.From, q.A), (q.To, q.D) }) if (place.TryGetValue(n, out var was)) { if (Vector3.Distance(was, p) > .01f) e.Add($"node {n} is torn"); } else place[n] = p;
            bool In(Vector3[] a, Vector3 p) => FreeCheck.Inside(a, p); int fine = 0; foreach (var sq in w.Squares)
            {
                var seen = new HashSet<int>(place.Where(p => In(sq, p.Value) && MathF.Abs(p.Value.Y - sq[0].Y) < 1.5f).Select(p => p.Key)); if (seen.Count == 0) { e.Add("no way begins in a square"); continue; } var go = new Queue<int>(seen); while (go.Count > 0) foreach (int n in next[go.Dequeue()]) if (seen.Add(n)) go.Enqueue(n);
                foreach (var area in w.Waiting) if (seen.Any(n => next[n].Count == 1 && In(area, place[n]) && MathF.Abs(place[n].Y - area.OrderBy(v => Vector3.Distance(v, place[n])).First().Y) < 1f)) fine++; else e.Add("a platform cannot be reached");
            }
            try { for (int l = 0; l < 3; l++) ModernStation.Build(s, l); } catch (Exception x) { e.Add("no plain hall in its place: " + x.Message); }
            foreach (var a in w.Waiting.Concat(w.Squares)) if (FreeCheck.Crosses(a)) e.Add("an area crosses itself"); foreach (var p in w.Stops) if (!w.Waiting.Any(a => In(a, p.P))) e.Add("a stop is not on a platform");
            foreach (var p in w.Paths) { if (Vector3.Distance(p.A, p.D) < 1) e.Add("a short path"); if (!w.Squares.Any(q => In(q, p.A))) e.Add("a path begins outside the squares"); } if (MathF.Abs(w.Paths[0].D.Z - 4f) > .05f || MathF.Abs(w.Paths[0].D.X) > 8) e.Add($"the front path ends at {w.Paths[0].D}, not at the edge of the lot"); foreach (var p in w.Squares[0]) if (MathF.Abs(p.X) > 8.01f || MathF.Abs(p.Z) > 4.01f) e.Add($"the front square leaves the lot: {p}");
            Console.WriteLine($"{(e.Count == 0 ? "ok  " : "FAIL")} curve {radius} m, slope {slope}, street {street}, front {front}: {w.Squares.Count} exits x {w.Waiting.Count} platforms = {fine} connected, floors under the ways differ by {worst:0.00} m at most, {none} of {gaps.Count} places without one ({plain.Count(float.IsNaN)} on straight track), {worse} changed {string.Join("; ", e.Distinct())}"); all &= e.Count == 0;
        }
        return all;
    }
}
