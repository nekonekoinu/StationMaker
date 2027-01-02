using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

/// <summary>Stations over each other: how high they are, and whether what Crossing allows really has room.</summary>
static class CrossCheck
{
    public static void Heights()
    {
        foreach (string look in new[] { "modern", "modern-dark" }) foreach (string tracks in new[] { "-2,2", "-6,6", "-10,-6,6,10" }) foreach (float floor in new[] { 8.4f, -12f })
        {
            var spec = new StationSpec { Length = 160, Track = new Alignment(FreeCheck.Drive(160, _ => 0, _ => 0)), Floor = floor, Plan = LayoutCheck.Parse(tracks, 80), Look = Recipe.Get(look), Inside = floor < 0 };
            Mesh m = ModernStation.Build(spec, 0); float hall = 0, rest = 0, reach = 0, low = 0; for (int i = 0; i < m.V.Count; i++) { var p = m.V[i].P; float z = MathF.Abs(p.Z); if (z > 30) { rest = MathF.Max(rest, p.Y); if (m.M[i / 3] != Mat.Concrete) low = MathF.Min(low, p.Y); } else hall = MathF.Max(hall, p.Y); if (p.Y > 7.2f) reach = MathF.Max(reach, z); }
            Console.WriteLine($"{look} {tracks} {floor}: {hall:0.00} at the hall, {rest:0.00} elsewhere, over 7.2 m up to {reach:0.0} m from the hall, lowest {low:0.00}, hall end {spec.HallEnd:0.0}");
        }
    }
}

static class CrossRun
{
    static Vector3 Map(StationShape s, Vector3 p) => StationShape.ToMap(s.Line, p);

    /// <summary>A straight line of a given heading through a place of the map, "at" metres from its start.</summary>
    static List<Vector3> Line(float len, float turn, float y, float at)
    {
        var d = new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)); Vector3 a = new Vector3(3000, y, -2000) - d * at, b = a + d * len; return new() { a, Vector3.Lerp(a, b, 1 / 3f), Vector3.Lerp(a, b, 2 / 3f), b };
    }

    /// <summary>The highest (or lowest) point of a station in every square metre.</summary>
    static Dictionary<(int, int), float> Raster(StationShape s, bool top)
    {
        var m = ModernStation.Build(s, 0); var r = new Dictionary<(int, int), float>(); void Put(Vector3 q) { var p = Map(s, q); var k = ((int)MathF.Floor(p.X * 2), (int)MathF.Floor(p.Z * 2)); if (!r.TryGetValue(k, out float o) || (top ? p.Y > o : p.Y < o)) r[k] = p.Y; }
        for (int i = 0; i < m.V.Count; i += 3) { Vector3 a = m.V[i].P, b = m.V[i + 1].P, c = m.V[i + 2].P; int n = 1 + (int)(MathF.Max((a - b).Length(), MathF.Max((b - c).Length(), (a - c).Length())) / .4f); for (int u = 0; u <= n; u++) for (int v = 0; v <= n - u; v++) Put(a + (b - a) * (u / (float)n) + (c - a) * (v / (float)n)); }
        if (!top) { var line = s.Line; foreach (float t in s.Plan.Tracks) for (float z = line.Z0; z <= line.Z1; z += .4f) for (float x = -Viaduct.DeckEdge; x <= Viaduct.DeckEdge; x += .4f) Put(line.Map(new Vector3(t + x, Viaduct.DeckUnder, z))); }
        return r;
    }

    /// <summary>The heights at which there is something of the station, 0.2 m each, for every square of 0.25 m.</summary>
    static Dictionary<(int, int, int), Mat> Solid(StationShape s)
    {
        var m = ModernStation.Build(s, 0); var r = new Dictionary<(int, int, int), Mat>();
        for (int i = 0; i < m.V.Count; i += 3) { Vector3 a = Map(s, m.V[i].P), b = Map(s, m.V[i + 1].P), c = Map(s, m.V[i + 2].P); int n = 1 + (int)(MathF.Max((a - b).Length(), MathF.Max((b - c).Length(), (a - c).Length())) / .24f); n = Math.Min(n, 400); for (int u = 0; u <= n; u++) for (int v = 0; v <= n - u; v++) r[Cell(a + (b - a) * (u / (float)n) + (c - a) * (v / (float)n))] = m.M[i / 3]; }
        return r;
    }
    static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X * 4), (int)MathF.Floor(p.Y * 5), (int)MathF.Floor(p.Z * 4));

    public static void Run()
    {
        int bad = 0, fits = 0; var seen = new Dictionary<Crossing.Why, int>(); var jobs = new List<(string, float, float, float, string, string, int)>();
        foreach (string low in new[] { "-2,2", "-6,6", "-10,-6,6,10" }) foreach (string high in new[] { "-5,5", "-2,2" }) foreach (float turn in new[] { 90f, 60f, -40f }) foreach (float up in new[] { 5.5f, 9f, 10.9f, 13f, 18f }) foreach (float at in new[] { 0f, 60f }) jobs.Add(($"{low} under {high} at {turn}, {up} m, {at} m aside", turn, up, at, low, high, jobs.Count));
        var text = new string[jobs.Count]; var why = new Crossing.Why[jobs.Count];
        System.Threading.Tasks.Parallel.For(0, jobs.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            var (name, turn, up, at, low, high, k) = jobs[i]; var e = new List<string>();
            var a = new StationShape(k % 2 == 0 ? "modern" : "modern-dark", Line(200, 0, 500, 100 + (k % 3 == 0 ? 0 : 55)), k % 4 < 2 ? 1 : -1, true, plan: LayoutCheck.Parse(low, 100), floor: 8.4f);
            // the upper one: its hall as far from the crossing as "at" says, no columns where Look finds the lower one
            float t = turn * MathF.PI / 180; var line = Line(260, t, 500 + up, 130); var plan = LayoutCheck.Parse(high, 130); var taken = new Crossing.Footing(a); if (at != 0) plan = plan.Moved(at, 0) ?? plan; if (up < Viaduct.Least) return;
            float[] rows = Viaduct.Rows(-130 - at, 130 - at, 0); var probe = new Alignment(line, 130 + at); float[] ground = rows.Select(z => plan.Platforms.Any(q => taken.Covers(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q), -up, z))), Crossing.Beside)) ? float.NaN : -up).ToArray();
            var b = new StationShape("modern", line, 1, true, plan: plan, floor: -up, ground: ground, inside: true, at: at); var tops = new Dictionary<string, Crossing.Footing>(); Crossing.Footing Tops(StationShape s) => tops.TryGetValue(s.Name, out var l) ? l : tops[s.Name] = new Crossing.Footing(s);
            why[i] = Crossing.Look(b, a, Tops, out float more); var back = Crossing.Look(a, b, Tops, out float more2); if (back != why[i]) e.Add($"{why[i]} one way, {back} the other");
            // does it really fit? The upper station's lowest parts over the lower one's highest ones
            var under = Raster(a, true); var over = Raster(b, false); int hit = 0; float worst = 0; foreach (var (c, y) in under) if (over.TryGetValue(c, out float o) && o < y) { hit++; worst = MathF.Max(worst, y - o); }
            if (why[i] == Crossing.Why.None && hit > 0) e.Add($"{hit} places where they touch, by up to {worst:0.00} m"); if (why[i] == Crossing.Why.Low && hit == 0 && more > 1.2f) e.Add($"refused for {more:0.00} m though there is room");
            // the covered way: ends in both squares, walkable
            if (why[i] == Crossing.Why.None)
            {
                var wa = new Walkways(a); var wb = new Walkways(b); int n = 0;
                foreach (var p in wb.Squares) foreach (var q in wa.Squares)
                {
                    var from = Array.ConvertAll(p, wb.ToMap); var to = Array.ConvertAll(q, wa.ToMap); var ways = Passage.Ways(from, to); foreach (var way in ways.Take(3))
                    {
                        var laid = Passage.Lay(way, from, to, v => 500 + .3f * MathF.Sin(v.X / 25)); if (laid == null) continue; n++;
                        if (!Passage.Inside(from, laid[0]) || !Passage.Inside(to, laid[^1])) e.Add("a covered way does not end in the squares");
                        if (n > 2) continue; var c = new StationShape("modern", line, 1, true, plan: plan, floor: -up, ground: ground, inside: true, at: at, links: new[] { laid }); var again = StationShape.Parse(c.ToText()); if (again.Name != c.Name || again.Links?.Count != 1) e.Add("the record loses the way");
                        var wc = new Walkways(c); var first = wc.ToMap(wc.Ways[wc.OwnWays].A); var last = wc.ToMap(wc.Ways[^1].D); if (Vector3.Distance(first, laid[0]) > .02f || Vector3.Distance(last, laid[^1]) > .02f) e.Add("the way is elsewhere");
                        for (int l = 0; l < 3; l++) { var with = ModernStation.Build(c, l); var without = ModernStation.Build(b, l); if (with.Triangles <= without.Triangles) e.Add("no covered way to be seen"); if (with.V.Any(v => !float.IsFinite(v.P.X + v.P.Y + v.P.Z + v.N.X + v.N.Y + v.N.Z))) e.Add("not a number"); var near = with.V.Skip(without.V.Count).Select(v => Map(c, v.P)); if (near.Any(v => laid.Zip(laid.Skip(1), (x, y) => Vector3.Distance(v, x + (y - x) * Math.Clamp(Vector3.Dot(v - x, y - x) / (y - x).LengthSquared(), 0, 1))).Min() > 4.2f)) e.Add("the covered way is not where its ways are"); }
                        Own(c, b, e);
                    }
                }
                if (n == 0) e.Add("no way between the stations");
            }
            text[i] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {name}: {why[i]} {(why[i] == Crossing.Why.Low ? more.ToString("0.00") : "")} {string.Join("; ", e.Distinct())}";
        });
        for (int i = 0; i < jobs.Count; i++) { if (text[i] == null) continue; if (text[i].StartsWith("FAIL")) bad++; if (why[i] == Crossing.Why.None) fits++; seen[why[i]] = seen.GetValueOrDefault(why[i]) + 1; Console.WriteLine(text[i]); }
        Console.WriteLine($"{(bad == 0 ? "all" : bad + " bad of")} {jobs.Count} crossings ok, {string.Join(", ", seen.Select(p => p.Key + " " + p.Value))}");
    }

    /// <summary>The covered ways as things of their own look and lie the same as built into the station, and the station is as without them.</summary>
    static void Own(StationShape linked, StationShape bare, List<string> e)
    {
        var o = StationShape.Parse(linked.ToText().Replace("\nlink ", "\npassage ")); if (o.Passages?.Count != linked.Links.Count || o.Links != null) { e.Add("the record loses the covered way of its own"); return; }
        if (StationShape.Parse(o.ToText()).Name != o.Name || o.Name == linked.Name || o.Name == bare.Name) e.Add("the name with a covered way of its own"); if (new Walkways(o).Ways.Count != new Walkways(bare).Ways.Count) e.Add("the ways of the station with a covered way of its own");
        for (int l = 0; l < 3; l++)
        {
            var with = ModernStation.Build(linked, l); var without = ModernStation.Build(bare, l); var station = ModernStation.Build(o, l); if (station.V.Count != without.V.Count) e.Add("the station differs"); int at = with.V.Count, all = 0; for (int i = 0; i < o.Passages.Count; i++) all += ModernStation.BuildPassage(o, i, l).V.Count; at -= all; int lamps = 0; float off = 0, far = 0;
            if (all != with.V.Count - without.V.Count) { e.Add($"a covered way of its own has {all} corners, not {with.V.Count - without.V.Count}"); continue; }
            var sorted = with.V.Select(v => Map(linked, v.P)).ToList(); var place = new HashSet<(int, int, int)>(); foreach (var p in sorted) for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) place.Add(((int)MathF.Round(p.X * 50) + x, (int)MathF.Round(p.Y * 50) + y, (int)MathF.Round(p.Z * 50) + z));
            for (int i = 0; i < o.Passages.Count; i++) { var m = ModernStation.BuildPassage(o, i, l); lamps += m.Lamps.Count; var mid = Passage.Middle(o.Passages[i]); foreach (var v in m.V) { var p = v.P + mid; if (!place.Contains(((int)MathF.Round(p.X * 50), (int)MathF.Round(p.Y * 50), (int)MathF.Round(p.Z * 50)))) { off++; far = MathF.Max(far, sorted.Min(q => Vector3.Distance(p, q))); } } }
            if (far > 0.06f /* what the way through the building's and the model's coordinates loses */) e.Add($"{off} corners of a covered way of its own are elsewhere, up to {far:0.000} m"); if (with.Lamps.Count - without.Lamps.Count != lamps) e.Add("lamps of a covered way of its own");
        }
        foreach (var way in o.Passages)
        {
            var ring = Passage.Ring(way); foreach (var p in way) if (!Passage.Beside(way, p, -1.4f)) e.Add("a place on the way is not on it");
            for (int i = 0; i < ring.Length; i++) for (int j = i + 2; j < ring.Length; j++) { if (i == 0 && j == ring.Length - 1) continue; Vector2 a = ring[i], b = ring[i + 1], c = ring[j], d = ring[(j + 1) % ring.Length]; float S(Vector2 x, Vector2 y, Vector2 z) => (y.X - x.X) * (z.Y - x.Y) - (y.Y - x.Y) * (z.X - x.X); if (S(a, b, c) * S(a, b, d) < 0 && S(c, d, a) * S(c, d, b) < 0) { e.Add("the ground of a covered way crosses itself"); i = j = ring.Length; } }
        }
    }

    /// <summary>One building round two stations that cross, for many heights, angles and tracks.</summary>
    public static void Hubs()
    {
        var jobs = new List<(string Name, string Low, string High, float Turn, float Up, float Extra, bool Bridge, bool Flip, bool Inside)>(); int k0 = 0;
        foreach (string low in (Environment.GetEnvironmentVariable("LOW") ?? "-2,2 0 -6,6 -10,-6,6,10").Split(' ')) foreach (string high in (Environment.GetEnvironmentVariable("HIGH") ?? "-2,2 -5,5").Split(' ')) foreach (float turn in new[] { 90f, 70f, 50f, -60f, -110f }) foreach (float up in new[] { 11f, 14f, 19f }) { k0++; jobs.Add(($"{low} under {high} at {turn}, {up} m", low, high, turn, up, k0 % 3 == 0 ? 15 : 0, k0 % 2 == 0, k0 % 4 < 2, k0 % 5 != 0)); }
        var text = new string[jobs.Count]; int fits = 0;
        System.Threading.Tasks.Parallel.For(0, jobs.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            var j = jobs[i]; var e = new List<string>(); string note = "";
            var lp = LayoutCheck.Parse(j.Low, 100); float bridge = j.Bridge && lp.Platforms.Length > 1 ? ModernStation.BridgeAt(StationSpec.UsualTop, false) : 0; StationShape a;
            try { a = new StationShape("modern", Line(200, 0, 500, 100), lp.RightSide ? 1 : -1, lp.RightSide && lp.LeftSide, plan: lp, depth: 8, gates: (-.4f, -.4f), bridge: bridge); } catch (ArgumentException x) { text[i] = "skip " + j.Name + ": " + x.Message; return; }
            float t = j.Turn * MathF.PI / 180, floor = -.4f - j.Up; var line = Line(280, t, 500 + j.Up, 140); var plan0 = LayoutCheck.Parse(j.High, 140); var taken = new Crossing.Footing(a); StationShape b = null; Hub hub = null; Vector3[] way = null; float best = 0, level = 500 + j.Up + floor; int tries = 0; Crossing.Footing mine = null, its = new Crossing.Footing(a, level + 3); Walkways wb = null, wa = new Walkways(a); Crossing.Why last = 0; float most = 0;
            for (float d = 20; d <= 74 && hub == null; d += 2) foreach (int g in j.Flip ? new[] { 1, -1 } : new[] { -1, 1 })
            {
                float at = g * d; var plan = plan0.Moved(at, j.Extra); if (plan == null) continue; var probe = new Alignment(line, 140 + at); if (!Hub.Faces(a, probe.Origin)) continue; float half = Viaduct.HallX(plan), end = Viaduct.End(j.Extra); bool hit = false; for (float z = -end; z <= end; z += 2) for (float x = -half; x <= half; x += 2) hit |= taken.Covers(StationShape.ToMap(probe, probe.Map(new Vector3(x, floor, z))), 1f); if (hit) continue;
                float[] ground = Viaduct.Rows(-140 - at, 140 - at, j.Extra).Select(z => plan.Platforms.Any(q => taken.Covers(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q), floor, z))), Crossing.Beside)) ? float.NaN : floor).ToArray();
                try { b = new StationShape(i % 2 == 0 ? "modern" : "modern-dark", line, 1, true, plan: plan, floor: floor, ground: ground, inside: true, extra: j.Extra, at: at); } catch (ArgumentException) { continue; }
                last = Crossing.Look(b, a, x => ReferenceEquals(x, a) ? taken : new Crossing.Footing(x), out most); if (last != Crossing.Why.None) continue; hub = Hub.Between(b, a, taken); if (hub == null) continue; note = $"hall {at:0} m aside";
                // the way between them, as in Pairs.cs
    mine = new Crossing.Footing(b, level + 3); wb = new Walkways(b); float best0 = float.MaxValue;
            foreach (var s in wb.Squares) foreach (var q in wa.Squares) { var from = Array.ConvertAll(s, wb.ToMap); var to = Array.ConvertAll(q, wa.ToMap); foreach (var w in Passage.Ways(from, to)) { var laid = Passage.Lay(w, from, to, _ => level); if (laid == null) continue; float len = laid.Zip(laid.Skip(1), Vector3.Distance).Sum(); if (len >= best0 || Passage.Places(laid, from, to, Hub.HalfWay).Any(p => mine.Covers(p, .2f) || its.Covers(p, .2f))) { if (Environment.GetEnvironmentVariable("SHOW") == "1" && len < best0) { Vector3 bad0 = Passage.Places(laid, from, to, Hub.HalfWay).First(p => mine.Covers(p, .2f) || its.Covers(p, .2f)); note += $" [{len:0} m {(mine.Covers(bad0, .2f) ? "upper" : "")}{(its.Covers(bad0, .2f) ? "lower" : "")} at {a.FromMap(bad0):0.0}]"; } continue; } best0 = len; way = laid; } } if (way == null && d < 74) { hub = null; tries++; continue; } best = best0; break;
            }
            if (hub == null) { text[i] = $"none {j.Name}: {last} {most:0.0}"; return; } System.Threading.Interlocked.Increment(ref fits);
            if (way == null && Environment.GetEnvironmentVariable("SHOW") == "2") { var map = new System.Text.StringBuilder(); for (int z = 26; z >= -26; z--) { for (int x = 6; x < 60; x++) { Vector3 q = StationShape.ToMap(a.Line, a.Line.Map(new Vector3(x, level - 500, z))); q.Y = level; bool l = its.Covers(q, .05f), u = mine.Covers(q, .05f); map.Append(l && u ? 'X' : l ? 'l' : u ? 'u' : wb.Squares.Any(s => Passage.Inside(Array.ConvertAll(s, wb.ToMap), q)) ? 'S' : wa.Squares.Any(s => Passage.Inside(Array.ConvertAll(s, wa.ToMap), q)) ? 's' : '.'); } map.Append($" {z}\n"); } note += "\n" + map; }
            if (way == null) { text[i] = $"FAIL {j.Name}: no way, {note}"; return; } note += $"{(tries > 0 ? $" ({tries} places without a way)" : "")}, way {best:0} m, {hub.To - hub.From:0} m long";
            var c = new StationShape(b.Template, line, 1, true, plan: b.Plan, floor: floor, ground: b.Ground, inside: true, extra: j.Extra, at: b.At, links: new[] { way }, hub: hub); var again = StationShape.Parse(c.ToText()); if (again.Name != c.Name || again.Hub == null) e.Add("the record loses the building");
            // the building alone: not in the lower station, its tracks or on anybody's way
            var under = Solid(a); var own = new Survey(a.Line); var wc = new Walkways(c); var walks = new List<Vector3>(); foreach (var (w, m) in wc.Ways.Select(x => (x, wc)).Concat(wa.Ways.Select(x => (x, wa)))) for (int n = 0; n <= 12; n++) { float u = n / 12f, v = 1 - u; walks.Add(m.ToMap(w.A * (v * v * v) + w.B * (3 * v * v * u) + w.C * (3 * v * u * u) + w.D * (u * u * u))); }
            for (int l = 0; l < 3; l++)
            {
                var plain = ModernStation.Build(b, l); var with = ModernStation.Build(c, l); int from = plain.V.Count; if (with.V.Count <= from) { e.Add("nothing is built"); continue; } if (with.V.Any(v => !float.IsFinite(v.P.X + v.P.Y + v.P.Z + v.N.X + v.N.Y + v.N.Z))) e.Add("not a number"); if (l > 0) continue;
                var touched = new List<(Mat, Mat, int, int, int)>(); int hits = 0, blocks = 0, rails = 0; Vector3 where = default, stop = default;
                for (int n = from; n < with.V.Count; n += 3)
                {
                    Vector3 p0 = Map(c, with.V[n].P), p1 = Map(c, with.V[n + 1].P), p2 = Map(c, with.V[n + 2].P); int m = 1 + (int)(MathF.Max((p0 - p1).Length(), MathF.Max((p1 - p2).Length(), (p0 - p2).Length())) / .25f); m = Math.Min(m, 240);
                    for (int u = 0; u <= m; u++) for (int v = 0; v <= m - u; v++)
                    {
                        Vector3 p = p0 + (p1 - p0) * (u / (float)m) + (p2 - p0) * (v / (float)m); if (p.Y < level + .15f) continue;
                        if (p.Y > level + .6f && under.TryGetValue(Cell(p), out Mat old)) { hits++; where = p; var f = a.FromMap(p); touched.Add((with.M[n / 3], old, (int)MathF.Round(MathF.Abs(f.X)), (int)MathF.Round(f.Y), (int)MathF.Round(f.Z / 5) * 5)); }
                        if (own.Locate(p, out float x, out float up, out _, 60f) && up < 6.3f && a.Plan.Tracks.Any(q => MathF.Abs(x - q) < 2.2f)) { rails++; where = p; }
                        if (p.Y < level + 2.1f) foreach (var q in walks) if (MathF.Abs(q.Y - p.Y) < 2.1f && MathF.Abs(q.X - p.X) < .45f && MathF.Abs(q.Z - p.Z) < .45f && p.Y > q.Y + .2f) { blocks++; stop = p; }
                    }
                }
                Vector3 L(Vector3 p) => c.FromMap(p); if (hits > 0) e.Add($"{hits} points in the lower station, {L(where)}: " + string.Join(" ", touched.GroupBy(q => q).OrderByDescending(q => q.Count()).Take(Environment.GetEnvironmentVariable("SHOW") == "1" ? 14 : 2).Select(q => $"{q.Key}x{q.Count()}"))); if (rails > 0) e.Add($"{rails} points in the way of trains, {L(where)}"); if (blocks > 0) e.Add($"{blocks} points in the way of people, {L(stop)}, seen from the lower station {a.FromMap(stop)}, openings {hub.ToText()}, links {string.Join(" ", way.Select(q => c.FromMap(q).ToString("0")))}");
            }
            text[i] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {j.Name}: {note} {string.Join("; ", e)}";
        });
        int bad = 0; foreach (var s in text) { Console.WriteLine(s); if (s.StartsWith("FAIL")) bad++; } Console.WriteLine($"{(bad == 0 ? "all" : bad + " bad of")} {fits} buildings ok, {jobs.Count} crossings");
    }
}
