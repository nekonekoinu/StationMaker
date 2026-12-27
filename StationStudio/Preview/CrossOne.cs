using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

/// <summary>One station on two tracks that cross (StationStudio.Cross): for many heights, angles and tracks, whether people can walk everywhere and trains pass.</summary>
static class CrossOne
{
    /// <summary>A line through a place of the map, "at" metres from its start; it may bend and climb.</summary>
    static List<Vector3> Line(float len, float turn, float y, float at, float radius, float slope)
    {
        const int n = 8; var r = new List<Vector3>(); Vector3 P(float s) { float u = s - at, a = radius == 0 ? 0 : u / radius; var p = radius == 0 ? new Vector2(0, u) : new Vector2(radius * (1 - MathF.Cos(a)), radius * MathF.Sin(a)); float c = MathF.Cos(turn), q = MathF.Sin(turn); return new Vector3(3000 + p.X * c + p.Y * q, y + slope * u, -2000 - p.X * q + p.Y * c); }
        Vector3 D(float s) => (P(s + .05f) - P(s - .05f)) / .1f; float h = len / n; for (int i = 0; i < n; i++) { float a = i * h, b = a + h; r.Add(P(a)); r.Add(P(a) + D(a) * h / 3); r.Add(P(b) - D(b) * h / 3); r.Add(P(b)); } return r;
    }

    /// <summary>The two as the tool makes them; null and why when it cannot be.</summary>
    public static StationShape Make(string look, string low, string high, float turn, float up, float extra, float lowRadius, float highRadius, float lowSlope, float highSlope, bool flip, bool back, out string note, out StationShape plain, Dress dress = null, float lowLength = 220)
    {
        note = ""; plain = null; var lp = LayoutCheck.Parse(low, lowLength / 2); float t = turn * MathF.PI / 180, floor = -.4f - up; var plan0 = LayoutCheck.Parse(high, 140); Posts posts = dress?.Posts; float wider = posts?.More ?? 0; bool outside = plan0.LeftSide || plan0.RightSide; float bridge = outside || up > Cross.RoomNeeds + .5f || !ModernStation.BridgeFits(lp, lp.RightSide ? 1 : -1, false) ? 0 : ModernStation.BridgeAt(.45f, false);
        var lowLine = Line(lowLength, 0, 500, lowLength / 2, lowRadius, lowSlope); var line = Line(280, t, 500 + up, 140, highRadius, highSlope); StationShape Under(int side) => new StationShape(look, lowLine, side, false, plan: lp, gates: (-.4f, -.4f), bridge: bridge, shut: true, dress: dress == null ? null : new Dress { Doors = dress.Doors, Moving = dress.Moving });
        var first = Under(lp.RightSide ? 1 : -1); var taken = new Crossing.Footing(first); var its = new Survey(first.Line); var last = Crossing.Why.None; float most = 0; string lack = "no place"; /* a place chosen by the player, that much farther away than the nearest one */ float off = float.Parse(Environment.GetEnvironmentVariable("OFF") ?? "0"), firstFit = float.NaN;
        for (float d = 20; d <= 80; d += 2) foreach (int g in flip ? new[] { 1, -1 } : new[] { -1, 1 })
        {
            float at = g * d; var plan = plan0.Moved(at, extra); if (plan == null) continue; var probe = new Alignment(line, 140 + at); its.Locate(probe.Origin, out float x, out _, out _, 300); int side = MathF.Sign(x); if (!(side > 0 ? lp.RightSide : lp.LeftSide)) continue; var a = Under(side);
            bool Rails(Vector3 p) => its.Locate(p, out float u, out _, out float v, 300) && lp.Tracks.Any(q => MathF.Abs(u - a.Plan.At(q, v)) < 2.6f + wider); float[] ground = Viaduct.Rows(-140 - at, 140 - at, extra, posts).Select(z => plan.Platforms.Any(q => Rails(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q, posts), floor, z)))) || taken.Covers(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q, posts), floor, z))), Crossing.Beside + wider)) ? float.NaN : floor).ToArray(); StationShape b;
            StationShape Upper(Cross.Record c) => new StationShape(look, line, 1, back, plan: plan, floor: floor, ground: ground, inside: true, extra: extra, at: at, cross: c, dress: dress); try { b = Upper(null); } catch (ArgumentException) { continue; }
            last = Crossing.Look(b, a, s => ReferenceEquals(s, a) ? taken : new Crossing.Footing(s), out most); if (last != Crossing.Why.None) { lack = last + " " + most; continue; } var r = Cross.Between(b, a); if (off > 0 && r != null && (r.Mid != 0 || r.Door != 0)) { if (float.IsNaN(firstFit)) firstFit = d; if (d < firstFit + off) continue; } else if (r == null || r.Door == 0) { lack = r == null ? "a platform is not reached" : "no way from the hall"; continue; }
            note = $"hall {at:0} m aside, {r.Stairs.Count} stairs"; plain = b; if (dress != null && dress.Shops && r.Door != 0) { var way = new Cross(b, r).Door; foreach (var bay in ModernStation.ShopBays(b.Spec)) for (int i = 0; i <= 8; i++) for (int k = 0; k <= 4; k++) if (Crossing.On(a, its, StationShape.ToMap(b.Bent, b.Bent.Map(new Vector3(-12 + 3 * i, 0, bay.Z0 + (bay.Z1 - bay.Z0) * k / 4))), 1f, out _) || MathF.Max(bay.Z0 * way.End, bay.Z1 * way.End) > way.Hall * way.End - 1 && MathF.Min(bay.Z0 * way.End, bay.Z1 * way.End) < way.ZX * way.End + 1) dress.Closed.Add(bay.Number); } return Upper(r);
        }
        note = lack; return null;
    }

    /// <summary>The same station with gates of its own at the lower platforms, as the tool adds them; "many": how many, from place "first" on.</summary>
    public static StationShape WithGates(StationShape c, int many, int first, float street, out string note)
    {
        var places = c.Cross.EntryPlaces(); var foot = new Crossing.Footing(c, c.Cross.Lower.Line.Origin.Y + 5f); var taken = new List<Cross.Entry>(); int free = 0;
        var fine = places.Where(p => p.Room).Select(p => new Cross.Entry(p.Side, p.Z, street)).Where(e => c.Cross.EntryGround(e).All(p => !foot.Covers(p, .3f))).ToList(); free = fine.Count;
        for (int i = 0; i < fine.Count && taken.Count < many; i++) { var e = fine[(first + i * 5) % fine.Count]; if (!taken.Any(o => o.Near(e))) taken.Add(new Cross.Entry(e.Side, e.Z, e.Street, 3f - (first + i) % 5 * .25f, Environment.GetEnvironmentVariable("SLIM") is string slim ? slim != "0" : (first + i) % 2 == 1)); }
        note = $", {free} of {places.Count} places for gates ({places.Count(p => p.Room)} with room), {taken.Count} taken"; if (taken.Count == 0) return c;
        var lines = c.ToText().Split('\n'); int at = Array.FindIndex(lines, l => l.StartsWith("cross ")); lines[at] += " gates " + string.Join(" ", taken.Select(e => FormattableString.Invariant($"{(e.Side > 0 ? "right" : "left")}:{e.Z:0.##}:{e.Street:0.##}{(e.Reach < 3 || e.Slim ? $":{e.Reach.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : "")}{(e.Slim ? ":slim" : "")}")));
        var r = StationShape.Parse(string.Join("\n", lines)); if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || r.Cross.Kept.Gates.Count != taken.Count) throw new Exception("gates are lost in the record"); if (r.Cross.Kept.Gates.Zip(taken).Any(p => p.First.Reach != p.Second.Reach || p.First.Slim != p.Second.Slim)) throw new Exception("the reach is lost in the record"); { var w = new Walkways(r); for (int i = w.Squares.Count - taken.Count; i < w.Squares.Count; i++) if (!Passage.Inside(w.Squares[i], w.Paths[i].A, .1f) || Vector3.Distance(w.Paths[i].A, w.Paths[i].D) < 1.4f) throw new Exception("a path does not begin on its square"); }
        var over = r.Cross.BridgesFor(); note += $", {over.Count} footbridges {string.Join(" ", over.Select(o => $"{o.Z}/{o.Down}"))} for gates at {string.Join(" ", taken.Select(e => $"{e.Z:0}"))}"; if (over.Count == 0 || Environment.GetEnvironmentVariable("NOBRIDGE") != null) return r;
        lines[at] += " bridges " + string.Join(" ", over.Select(o => FormattableString.Invariant($"{o.Z:0.#}:{(o.Down > 0 ? "on" : "back")}"))); r = StationShape.Parse(string.Join("\n", lines)); if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || r.Cross.Kept.Bridges.Count != over.Count) throw new Exception("bridges are lost in the record"); return r;
    }

    public static void Bridges(string folder)
    {
        foreach (string f in System.IO.Directory.GetFiles(folder, "*.txt"))
        {
            string text = System.IO.File.ReadAllText(f); if (!text.Contains("\ncross ") || !text.Contains(" gates ")) continue; StationShape s = StationShape.Parse(text); string Say(IEnumerable<Cross.Span> l) => string.Join(" ", l.Select(o => { var p = ModernStation.BridgeStrip(s.Cross.Lower.Spec, o); return $"{o.Z:0.#}:{(o.Down > 0 ? "on" : "back")} ({p.A:0.0} to {p.C:0.0})"; }));
            Console.WriteLine($"{System.IO.Path.GetFileNameWithoutExtension(f)}: gates {string.Join(" ", s.Cross.Kept.Gates.Select(e => $"{e.Side}:{e.Z:0.0}"))}, platform {s.Cross.Lower.Spec.Wait0:0.0} to {s.Cross.Lower.Spec.Wait1:0.0}, stairs {string.Join(" ", s.Cross.Stairs.Select(t => $"{t.Z(-1):0.0}/{t.Z(t.Length + 1.5f):0.0}"))}; now {Say(s.Cross.Kept.Bridges)}; better {Say(s.Cross.BridgesFor())}");
        }
    }

    static float Aside(Vector3 off, Vector3 a) { off.Y = 0; return MathF.Abs(Vector3.Dot(off, Vector3.Normalize(a))); }
    static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X * 5), (int)MathF.Floor(p.Y * 5), (int)MathF.Floor(p.Z * 5));
    static IEnumerable<Vector3> Points(Vector3 a, Vector3 b, Vector3 c, float step) { int n = 1 + (int)(MathF.Max((a - b).Length(), MathF.Max((b - c).Length(), (a - c).Length())) / step); n = Math.Min(n, 500); for (int u = 0; u <= n; u++) for (int v = 0; v <= n - u; v++) yield return a + (b - a) * (u / (float)n) + (c - a) * (v / (float)n); }

    public static void Run()
    {
        var jobs = new List<(string Name, string Low, string High, float Turn, float Up, float Extra, float LowR, float HighR, float LowS, float HighS, bool Flip, bool Back)>(); int k = 0;
        foreach (string low in (Environment.GetEnvironmentVariable("LOW") ?? "-2,2 0 -10,-6,6,10").Split(' ')) foreach (string high in (Environment.GetEnvironmentVariable("HIGH") ?? "-2,2 0 -6,6").Split(' ')) foreach (float turn in (Environment.GetEnvironmentVariable("TURN") ?? "90,65,48,-60,-105").Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))) foreach (float up in (Environment.GetEnvironmentVariable("UP") ?? "11,14,17.5").Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)))
        {
            k++; float extra = k % 3 == 0 ? 15f : k % 3 == 1 ? 0 : 7.5f, lr = k % 5 == 0 ? 600 : k % 7 == 0 ? -500 : 0, hr = k % 4 == 0 ? -600 : k % 9 == 0 ? 500 : 0, ls = k % 6 == 0 ? .012f : 0, hs = k % 8 == 0 ? -.015f : 0; jobs.Add(($"{k}: {low} under {high}, {turn}°, {up} m, extra {extra}, bends {lr} {hr}, slopes {ls} {hs}", low, high, turn, up, extra, lr, hr, ls, hs, k % 2 == 0, k % 2 == 1));
        }
        if (Environment.GetEnvironmentVariable("ONLY") is string only) jobs = jobs.Where(j => only.Split(',').Contains(j.Name.Split(':')[0])).ToList(); if (Environment.GetEnvironmentVariable("PART") is string part) jobs = jobs.Where((_, n) => n % 3 == int.Parse(part)).ToList(); var text = new string[jobs.Count]; int fits = 0; bool show = Environment.GetEnvironmentVariable("SHOW") != null;
        System.Threading.Tasks.Parallel.For(0, jobs.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, at =>
        {
            var j = jobs[at]; int i = int.Parse(j.Name.Split(':')[0]) - 1; /* the same with ONLY as with all of them */ var e = new List<string>(); try {
            var c = Make(i % 3 == 0 ? "modern-dark" : "modern", j.Low, j.High, j.Turn, j.Up, j.Extra, j.LowR, j.HighR, j.LowS, j.HighS, j.Flip, j.Back, out string note, out var plain, i % 4 == 0 ? new Dress { Doors = true, Moving = i % 8 == 0 ? 1 : -1, Shops = true, Posts = LayoutCheck.Stand(i) } : LayoutCheck.Stand(i) is Posts stand ? new Dress { Posts = stand } : null); if (c == null) { text[at] = $"none {j.Name}: {note}"; return; } System.Threading.Interlocked.Increment(ref fits); if (i % 5 < 3 || Environment.GetEnvironmentVariable("GATES") != null) { c = WithGates(c, 1 + i % 4, i * 3, i % 2 == 0 ? -.4f : -.9f, out string gates); note += gates; }
            var again = StationShape.Parse(c.ToText()); if (again.Name != c.Name || again.ToText() != c.ToText()) e.Add("the record comes back different"); var w = new Walkways(c); var w2 = new Walkways(again); if (w2.Ways.Count != w.Ways.Count || w.Ways.Zip(w2.Ways).Any(p => Vector3.Distance(p.First.D, p.Second.D) > .001f)) e.Add("other ways after reading");
            var under = c.Cross.Lower; int stops = c.Plan.Stops + under.Plan.Stops; if (w.Stops.Count != stops) e.Add($"{w.Stops.Count} stops for {stops} tracks"); if (w.Waiting.Count != c.Plan.Platforms.Length + under.Plan.Platforms.Length) e.Add("waiting areas"); int ownGates = c.Cross.Kept.Gates.Count; if (w.Squares.Count != (c.Back ? 2 : 1) + ownGates || w.Paths.Count != w.Squares.Count) e.Add("squares"); foreach (var stop in w.Stops) if (!w.Waiting.Any(a => MathF.Abs(a[0].Y - stop.P.Y) < 4f && Passage.Inside(a, stop.P, .1f))) e.Add("a stop outside the waiting areas");
            // everything is joined: by common nodes, or where two ways end in the same area
            var ends = new List<(int Node, Vector3 P)>(); foreach (var q in w.Ways) { ends.Add((q.From, q.A)); ends.Add((q.To, q.D)); } foreach (var g in ends.GroupBy(x => x.Node)) if (g.Any(x => Vector3.Distance(x.P, g.First().P) > .03f)) e.Add($"node {g.Key} is in two places, {g.Max(x => Vector3.Distance(x.P, g.First().P)):0.00} m");
            int count = ends.Max(x => x.Node) + 1, areas = w.Waiting.Count + w.Squares.Count; var on = Enumerable.Range(0, count + areas).ToArray(); int Root(int a) { while (on[a] != a) a = on[a]; return a; } foreach (var q in w.Ways) on[Root(q.From)] = Root(q.To);
            var all = w.Waiting.Concat(w.Squares).ToArray(); foreach (var g in ends.GroupBy(x => x.Node)) { if (g.Count() > 1) continue; bool any = false; for (int a = 0; a < areas; a++) { float y = all[a].OrderBy(v => Vector3.Distance(v, g.First().P)).First().Y; if (MathF.Abs(y - g.First().P.Y) < 1f && Passage.Inside(all[a], g.First().P, .05f)) { on[Root(g.Key)] = Root(count + a); any = true; } } if (!any) e.Add($"a way ends nowhere at {c.FromMap(w.ToMap(g.First().P))}"); }
            for (int a = 1; a < w.Squares.Count; a++) if (Root(count + w.Waiting.Count + a) != Root(count + w.Waiting.Count)) e.Add($"square {a} is not joined to the first");
            for (int a = 0; a < w.Waiting.Count; a++) if (Root(count + a) != Root(count + w.Waiting.Count)) e.Add($"platform area {a} is not joined to the square"); foreach (var a in w.Waiting) for (int m = 0; m < a.Length; m++) if (Vector3.Distance(a[m], a[(m + 1) % a.Length]) < .001f) e.Add("two equal corners of an area");
            // the paving: beside the lower platforms as well, never on them or on a track
            { var strips = w.Frontage(c); if (strips.Count < 3) e.Add($"{strips.Count} paved strips"); var up = new Survey(c.Line); var lo = new Survey(under.Line); foreach (var poly in strips) { if (poly.Any(p => !float.IsFinite(p.LengthSquared())) || Folded(poly)) e.Add($"invalid paving {strips.IndexOf(poly)} of {strips.Count}, {poly.Length} corners"); }
              foreach (var poly in strips.Skip(c.Back ? 2 : 1)) foreach (var p in poly) { var m = w.ToMap(p); if (lo.Locate(m, out float x, out _, out float z, 60) && (under.Plan.Platforms.Any(o => x > under.Plan.At(o.X0, z) + .3f && x < under.Plan.At(o.X1, z) - .3f) || under.Plan.Tracks.Any(q => MathF.Abs(x - under.Plan.At(q, z)) < 1.8f))) e.Add("paving on the lower platforms"); if (up.Locate(m, out x, out _, out z, 60) && MathF.Abs(z) < Viaduct.End(c.Extra) && MathF.Abs(x) < Viaduct.HallX(c.Plan)) e.Add("paving in the hall"); } }
            // the model
            for (int l = 0; l < 3; l++) { var m = ModernStation.Build(c, l); if (m.V.Any(v => !float.IsFinite(v.P.X + v.P.Y + v.P.Z + v.N.X + v.N.Y + v.N.Z))) e.Add("not a number"); if (l == 0) note += $", {(c.Cross.Middle == null ? "no floor between" : $"floor {c.Cross.RoomLevel:0.00}, {c.Cross.Middle.Legs.Count} legs")}, {m.Triangles / 1000}k"; }
            int old = new Walkways(plain).Ways.Count; var before = new HashSet<(int, int, int)>(); foreach (var o in new[] { plain, under.Bridge != 0 ? StationShape.Parse(under.ToText()) : null }) { if (o == null) continue; var m = ModernStation.Build(o, 0); for (int n = 0; n < m.V.Count; n += 3) foreach (var p in Points(StationShape.ToMap(o.Line, m.V[n].P), StationShape.ToMap(o.Line, m.V[n + 1].P), StationShape.ToMap(o.Line, m.V[n + 2].P), .19f)) before.Add(Cell(p)); }
            var mesh = ModernStation.Build(c, 0); var solid = new Dictionary<(int, int, int), (Mat, Vector3)>(); var own = new Survey(c.Line); var its = new Survey(under.Line); int hitUp = 0, hitLow = 0; Vector3 where = default; Mat what = default;
            for (int n = 0; n < mesh.V.Count; n += 3)
            {
                Vector3 p0 = StationShape.ToMap(c.Line, mesh.V[n].P), p1 = StationShape.ToMap(c.Line, mesh.V[n + 1].P), p2 = StationShape.ToMap(c.Line, mesh.V[n + 2].P); if (Environment.GetEnvironmentVariable("NEAR") is string near) { var g = near.Split(',').Select(float.Parse).ToArray(); Vector3 mid = c.FromMap((p0 + p1 + p2) / 3); if (Vector3.Distance(mid, new(g[0], g[1], g[2])) < g[3]) Console.WriteLine($"NEAR {mesh.M[n / 3]} {c.FromMap(p0):0.00} {c.FromMap(p1):0.00} {c.FromMap(p2):0.00}"); } foreach (var p in Points(p0, p1, p2, .19f)) solid[Cell(p)] = (mesh.M[n / 3], p);
                foreach (var p in new[] { p0, p1, p2, (p0 + p1 + p2) / 3 }) { if (its.Locate(p, out float x, out float y, out float z) && y > .5f && y < (mesh.M[n / 3] is Mat.SteelWhite or Mat.SteelDark or Mat.Stainless ? 3.9f : 4.3f) && under.Plan.Tracks.Any(q => MathF.Abs(x - under.Plan.At(q, z)) < 1.45f)) { hitLow++; where = p; what = mesh.M[n / 3]; } if (own.Locate(p, out x, out y, out z) && y > .5f && y < (mesh.M[n / 3] is Mat.SteelWhite or Mat.SteelDark or Mat.Stainless ? 3.9f : 4.15f) && c.Plan.Tracks.Any(q => MathF.Abs(x - c.Plan.At(q, z)) < 1.45f)) { hitUp++; where = p; what = mesh.M[n / 3]; } }
            }
            // glass along the whole back of the lower platforms, but for the openings
            foreach (int side in new[] { -1, 1 }) if (side > 0 ? under.Plan.RightSide : under.Plan.LeftSide)
            {
                float back = side > 0 ? under.Plan.Platforms[^1].X1 : under.Plan.Platforms[0].X0, first = float.NaN, run = 0, least = under.Bridge == 0 ? .5f : 200f; int bare = 0; var door = c.Cross.Door is Cross.Way way && way.Platform == (side > 0 ? under.Plan.Platforms.Length - 1 : 0) ? way : null;
                for (float z = under.Spec.Z0 + least; z < under.Spec.Z1 - least; z += .5f)
                {
                    if (door != null && z > door.Gap0 - .5f && z < door.Gap1 + .5f || c.Cross.Kept.Gates.Any(g => g.Side == side && MathF.Abs(g.Z - z) < ModernStation.GateHalf + .4f)) continue;
                    bool there = false; foreach (float up in new[] { 1.2f, 1.5f, 1.8f }) for (float o = -.45f; o <= .2f; o += .1f) there |= solid.ContainsKey(Cell(StationShape.ToMap(under.Line, under.Bent.Map(new Vector3(back + side * o, under.Spec.PlatformTop + up, z))))); if (there) run = 0; else if (++run > 2) { bare++; if (float.IsNaN(first)) first = z; }
                }
                if (bare > 0) e.Add($"{bare * .5f:0.0} m without glass behind platform {side}, from {first:0.0}");
            }
            // a roof over the lower platforms wherever an ordinary station has one, or a stair in its place
            {
                var tops = new HashSet<(int, int)>(); for (int n = 0; n < mesh.V.Count; n += 3) foreach (var p in Points(StationShape.ToMap(c.Line, mesh.V[n].P), StationShape.ToMap(c.Line, mesh.V[n + 1].P), StationShape.ToMap(c.Line, mesh.V[n + 2].P), .4f)) if (its.Locate(p, out _, out float y, out _) && y > 2.3f && y < 10f) tops.Add(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)));
                int bare = 0; float where0 = 0; var gone = new List<string>(); for (float z = under.Spec.Z0 + 18; z < under.Spec.Z1 - 18; z += 1f) foreach (var o in under.Plan.Platforms) { var p = StationShape.ToMap(under.Line, under.Bent.Map(new Vector3(o.StairX, 0, z))); if (!tops.Contains(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)))) { bare++; where0 = z; gone.Add($"{Array.IndexOf(under.Plan.Platforms, o)}:{z:0}"); } }
                if (bare > 3 * under.Plan.Platforms.Length) e.Add($"{bare} m of the lower platforms without a roof, near {where0:0}" + (show ? " " + string.Join(" ", gone) : "")); else if (show && bare > 0) note += $", no roof at {string.Join(" ", gone)}";
            }
            if (hitLow > 0) e.Add($"{hitLow} points in the way of the lower trains, {what} {c.FromMap(where)}"); if (hitUp > 0) e.Add($"{hitUp} points in the way of the upper trains, {what} {c.FromMap(where)}");
            if ((c.Dress?.Moving ?? 0) != 0) BeltCheck.Run(c, mesh, e); else if (mesh.Belts.Count > 0) e.Add("escalators nobody asked for"); if (mesh.Belts.Count > 0) note += $", {mesh.Belts.Count} escalators"; var rails = mesh.Belts.SelectMany(b => b.Middle.Select(v => StationShape.ToMap(c.Line, v))).ToArray();      // people walk beside its rail, which is in the middle of the stair as on others
            bool Rail((Mat M, Vector3 P) h) => h.M is Mat.Rubber or Mat.Glass or Mat.Stainless && rails.Any(r => MathF.Abs(r.Y - h.P.Y) < 1.3f && new Vector2(r.X - h.P.X, r.Z - h.P.Z).Length() < .75f);
            bool Gated(Vector3 p) => c.Cross.Kept.Gates.Any(g => its.Locate(p, out _, out _, out float z, 60) && MathF.Abs(z - g.Z) < .8f);     // the lane between two gates is as narrow as in other stations
            bool BridgeRail((Mat M, Vector3 P) h, Vector3 p, Vector3 a) => h.M == Mat.Stainless && Aside(h.P - p, a) < .12f && c.Cross.Kept.Bridges.Any(o => its.Locate(p, out _, out _, out float z, 60) && ModernStation.BridgeStrip(under.Spec, o) is var t && z > t.A && z < t.C);      // in the middle of its stairs, as in other stations
            int inWay = 0, holes = 0; var seen = new Dictionary<string, int>(); for (int n = 0; n < w.Ways.Count; n++)
            {
                var q = w.Ways[n]; int s = 2 + (int)(Vector3.Distance(q.A, q.D) / .2f); Vector3 dir = q.D - q.A; dir.Y = 0; if (dir.Length() < .01f) continue; dir /= dir.Length(); var aside = new Vector3(-dir.Z, 0, dir.X);
                for (int u = 0; u <= s; u++)
                {
                    Vector3 p = w.ToMap(Vector3.Lerp(q.A, q.D, u / (float)s)), a = w.ToMap(aside) - w.ToMap(default); bool floor = false; for (float y = -.5f; y <= .45f; y += .1f) foreach (float o in new[] { 0f, .15f }) floor |= solid.ContainsKey(Cell(p + a * o + new Vector3(0, y, 0))); if (!floor && u > 0 && u < s && n >= old && !(its.Locate(p, out _, out float height, out _, 60) && height < .2f) /* that is the ground */) { holes++; stopAt = p; }
                    foreach (float o in new[] { -.28f, 0f, .28f }) for (float y = .62f; y < 1.9f; y += .2f) if (solid.TryGetValue(Cell(p + a * o + new Vector3(0, y, 0)), out var hit) && !((n < old || under.Bridge != 0) && (before.Contains(Cell(p + a * o + new Vector3(0, y, 0))) )) && Aside(hit.Item2 - p, a) < (n >= old && Gated(p) ? .3f : hit.Item1 == Mat.Stainless ? .4f : .45f) && !Rail(hit) && !BridgeRail(hit, p, a)) { inWay++; string key = $"{hit.Item1} {Aside(hit.Item2 - p, a):0.00} m aside, {hit.Item2.Y - p.Y:0.00} up, way {n} {(show ? $"{q.A:0.0}-{q.D:0.0}" : "")} at {c.FromMap(hit.Item2):0.0} / {under.FromMap(hit.Item2):0.0}"; seen[key] = seen.GetValueOrDefault(key) + 1; }
                }
            }
            if (inWay > 0) e.Add($"{inWay} points in people's way: " + string.Join(" ", seen.OrderByDescending(x => x.Value).Take(show ? 40 : 2).Select(x => x.Key + "*" + x.Value))); if (holes > 0) e.Add($"{holes} places without a floor, {c.FromMap(stopAt)}");
            text[at] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {j.Name}: {note} {string.Join("; ", e.Distinct())}"; } catch (Exception x) when (!System.Diagnostics.Debugger.IsAttached) { text[at] = $"FAIL {j.Name}: {x.GetType().Name} {x.Message} {(show ? x.StackTrace : "")}"; }
        });
        int bad = 0; foreach (var s in text) { Console.WriteLine(s); if (s.StartsWith("FAIL")) bad++; } Console.WriteLine($"{(bad == 0 ? "all" : bad + " bad of")} {fits} stations ok, {jobs.Count} crossings");
    }
    /// <summary>A strip of quads, point j across from point n - 1 - j: are all of them turned the same way? (FreeCheck.Crosses is fooled by points that lie on one line.)</summary>
    static bool Folded(Vector3[] q) { int n = q.Length, sign = 0; for (int i = 0; i + 1 < n / 2; i++) { var a = q[i + 1] - q[n - 1 - i]; var b = q[n - 2 - i] - q[i]; float s = a.X * b.Z - a.Z * b.X; if (MathF.Abs(s) < .5f || sign != 0 && MathF.Sign(s) != sign) return true; sign = MathF.Sign(s); } return false; }
    [ThreadStatic] static Vector3 stopAt;
}
