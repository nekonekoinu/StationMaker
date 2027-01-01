using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Stations on a slope whose first way in is where the tracks lie on the ground, alone or with others there and under the high tracks.</summary>
static class SlopeCheck
{
    static readonly string Only = Environment.GetEnvironmentVariable("ONLY");
    static readonly int Part = Array.IndexOf(new[] { "0", "1", "2" }, Environment.GetCommandLineArgs().ElementAtOrDefault(2));
    public enum Way { Gates, House, Hall, Under }

    /// <summary>How far below the track the ground is: down to the end, a valley in the middle, a hill in the middle, or low all along.</summary>
    public static Func<float, float> Ground(int kind, float half, float deep) => kind switch
    {
        0 => z => Math.Clamp((z + half * .45f) / (half * .7f), 0, 1) * deep,
        1 => z => Math.Clamp(1.25f - MathF.Abs(z) / (half * .5f), 0, 1) * deep,
        2 => z => Math.Clamp((MathF.Abs(z) - half * .3f) / (half * .45f), 0, 1) * deep,
        _ => z => Math.Clamp((z + half * .3f) / (half * .9f), 0, 1) * 3.4f,
    };

    /// <summary>null: it does not fit; "why" says so.</summary>
    public static StationShape Make(string look, List<Vector3> bz, Layout plan, Func<float, float> depth, (Way Kind, float At, int Front, bool Back)[] ways, float bridge, bool inside, float extra, Dress dress, out string why, int tower = 0, Ahead ahead = null)
    {
        why = ""; float half = new Alignment(bz).Length / 2f; ClassicForm form = dress?.Classic; float top = form?.Top ?? .45f; bool both = plan.RightSide && plan.LeftSide;
        (float, float) Room(int n) { var (kind, at, _, _) = ways[n]; if (kind == Way.Under) { float h = inside ? Viaduct.End(extra) + 3f : new Viaduct(new StationSpec { Floor = -depth(at), Plan = plan, Extra = extra }).Needs + 1f; return (h, h); } if (kind == Way.Hall && form != null) { float h = (form.Along && GrandHall.CanLie(plan, form) ? form.Ends : 19.8f) + 7f; return (h, h); } if (kind == Way.Hall) { float h = ModernStation.LeastSide(new StationSpec { Extra = extra, Plan = plan }); return (h, h); } float s = kind == Way.House ? ModernStation.SideOf(ahead) : ModernStation.GateSide, b = ModernStation.BridgeReach(top, false); return n != 0 || bridge == 0f ? (s, s) : bridge < 0f ? (b, s) : (s, b); }
        var order = Enumerable.Range(0, ways.Length).OrderBy(n => ways[n].At).ToArray(); var list = order.Select(n => new Slope.Way { At = ways[n].At, Under = ways[n].Kind == Way.Under, Down = Room(n).Item1, Up = Room(n).Item2 }).ToList();
        for (int i = 0; i < list.Count; i++) if (list[i].At - list[i].Down < (i == 0 ? -half : list[i - 1].At + list[i - 1].Up) || i == list.Count - 1 && list[i].At + list[i].Up > half) { why = "no room"; return null; }
        List<Slope.Part> parts = Slope.Divide(list, -half, half, depth, out int steep); if (steep >= 0) { why = "steep"; return null; }
        float Street(float z) => MathF.Max(-ModernStation.GateLow(top), -depth(z)); int main = parts.FindIndex(p => p.Way >= 0 && order[p.Way] == 0); var here = plan.Moved(ways[0].At, extra); if (here == null) { why = "tracks"; return null; }
        float[] Feet(Slope.Part p, bool bare) { float a = p.From - p.At, c = p.To - p.At; float[] rows = Viaduct.Rows(new StationSpec { From = a, To = c, Extra = extra, Bare = bare, Dress = dress ?? StationSpec.Plain }); return rows.Select((z, k) => k == 2 && rows.Length > 5 ? float.NaN : -depth(p.At + z)).ToArray(); }
        var line = new Alignment(bz, half + ways[0].At); var more = new List<StationShape.Hall>(); foreach (var p in parts)
        {
            if (p.Way < 0) { more.Add(new() { Bare = true, Floor = -Viaduct.Least, At = p.At, Ground = Feet(p, true) }); continue; } int n = order[p.Way]; if (n == 0) continue; var (kind, at, front, back) = ways[n]; bool gate = kind is Way.Gates or Way.House;
            more.Add(new() { At = at, Gate = gate, House = kind == Way.House, Front = front, Back = back, Depth = Walkways.FullDepth, Floor = kind == Way.Under ? -depth(at) : StationSpec.UsualFloor, Street = gate ? Street(at) : 0f, StreetBack = gate ? Street(at) : 0f, Wall = p.Wall, Ground = kind == Way.Under ? Feet(p, false) : null });
        }
        if (form != null && ways[0].Kind == Way.Hall) here = GrandHall.Fit(here, form);
        bool g0 = ways[0].Kind != Way.Hall; return new StationShape(look, bz, ways[0].Front, ways[0].Back, StationSpec.UsualFloor, here, Walkways.FullDepth, null, inside, extra, ways[0].At, more, parts.Skip(1).Select(p => p.From).ToArray(), dress: dress, bridge: bridge, gates: g0 ? (Street(ways[0].At), Street(ways[0].At)) : null, house: ways[0].Kind == Way.House, wall: parts[main].Wall, tower: g0 ? 0 : tower, ahead: ahead);
    }

    public static void Run()
    {
        string[] lines = { "straight", "R300", "480 m" }, plans = Environment.GetEnvironmentVariable("PLANS")?.Split(' ') ?? new[] { "-2,2", "0:right+", "0:left+", "0:both+", "-5.05,5.05", "-7,7", "-8,-4,4,8", "-10,-6,6,10", "-12,-2,2,12", "-19,-15,-5,5,15,19", "-10,0,10", "-6,6:never+", "-7,7~0.6", "-6,-2,2,6", "-4,0,4" };
        var jobs = (from p in plans from l in lines from g in new[] { 0, 1, 2, 3 } from first in new[] { Way.Gates, Way.House, Way.Hall } from other in new[] { 0, 1, 2, 3 } where l != "480 m" || p.Length < 12 select (p, l, g, first, other)).ToList(); var text = new string[jobs.Count]; int bad = 0;
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            string why0 = ""; var (p, l, g, first, other) = jobs[i]; string name = $"{p} {l} ground {g} {first} {other}"; if (LayoutCheck.Classic && (first == Way.Gates || other != 0) || Part >= 0 && i % 3 != Part || Only != null && !Only.Split(',').Contains(i.ToString()) && !name.Contains(Only)) { text[i] = "none"; return; } var bz = LayoutCheck.Curves(l); float half = new Alignment(bz).Length / 2f, deep = new[] { 6f, 9.5f, 14f, 7.4f }[i % 4]; Layout plan = LayoutCheck.Parse(p, half); if (plan == null) { text[i] = "none plan"; return; }
            bool both = plan.RightSide && plan.LeftSide; int front = both || first == Way.Hall ? i % 2 == 0 ? 1 : -1 : plan.RightSide ? 1 : -1; bool back = (both || first == Way.Hall) && i % 3 != 0, inside = i % 5 != 0; if (first != Way.Hall && !plan.RightSide && !plan.LeftSide) { text[i] = "none sides"; return; }
            // on the ground, and for the others: under the high tracks, more gates on the ground
            float low = g switch { 0 => -half * .55f, 1 => -half * .72f, 2 => 0f, _ => -half * .45f }, high = g switch { 0 => half * .5f, 1 => 0f, 2 => half * .82f, _ => half * .5f }; low = MathF.Max(low, -half + 40f); high = MathF.Min(high, half - 14f); low = MathF.Round(low); high = MathF.Round(high);
            var ways = new List<(Way, float, int, bool)> { (first, low, front, back) }; if (other is 1 or 3 && g != 3) ways.Add((Way.Under, high, -front, i % 4 != 1)); if (other is 2 or 3) { if (g != 1 || first == Way.Hall && !both) { text[i] = "none same"; return; } ways.Add((plan.RightSide || plan.LeftSide ? i % 2 == 0 ? Way.Gates : Way.House : Way.Hall, -low, both ? -front : plan.RightSide ? 1 : -1, both && i % 2 == 0)); }
            bool reach = first == Way.Hall || ways.Any(w => w.Item1 == Way.Under) || plan.Platforms.All(q => !q.Island && ((q.Left >= 0 ? 1 : -1) == front || back)); float bridge = first != Way.Hall && plan.Platforms.Length > 1 && (!reach || i % 3 == 0) ? (i % 4 < 2 ? -1 : 1) * ModernStation.BridgeAt(.45f, false) : 0f; float extra = first == Way.Hall && i % 4 == 0 ? 7.5f : 0f;
            var dress = i % 3 == 0 ? null : new Dress { Doors = i % 2 == 0, Shops = i % 5 < 3, Moving = i % 4 == 0 ? 1 : 0, Roof = bridge == 0f && i % 7 == 1 && ModernStation.RoofWidth(plan) <= ModernStation.WidestRoof }; if (LayoutCheck.Stand(i) is Posts stand && ways.Any(w => w.Item1 == Way.Under)) (dress ??= new Dress()).Posts = stand; Ahead size = HouseCheck.Size(i); float top = .45f; if (LayoutCheck.Classic) { ClassicForm f = Fitting(i, bz, half, low, plan, first, front, back, out why0); if (f == null) { text[i] = $"none {i} {name} {why0}"; return; } (dress ??= new Dress()).Classic = f; top = f.Top; dress.Roof = bridge == 0f && i % 7 < 3; size = f.Ahead; if (first == Way.House) { var own = new Alignment(bz, half + low); Layout seen = plan.Moved(low, 0f); if (seen == null) { text[i] = "none tracks"; return; } var s = new StationSpec { PlatformTop = top, Plan = seen, Look = Recipe.Get("classic"), Track = own, Length = own.Length, Gate = true, Ahead = size, Dress = dress }; float off = f.Needs(own.With(seen), seen, front, ModernStation.GateAt(s)); if (float.IsNaN(off)) { text[i] = $"none {i} {name} bends"; return; } size = size.Set(off); } if (bridge != 0f) bridge = MathF.Sign(bridge) * ModernStation.BridgeAt(top, false); extra = 0f; } if (dress != null && !dress.Any) dress = null; var e = new List<string>(); StationShape shape; string why = ""; string look = LayoutCheck.Classic ? "classic" : Recipe.All.ElementAt(i % Recipe.All.Count()).Id;
            try { shape = Make(look, bz, plan, Ground(g, half, deep), ways.ToArray(), bridge, inside, extra, dress, out why, ahead: size); if (shape == null && bridge != 0f) shape = Make(LayoutCheck.Classic ? look : Recipe.Usual, bz, plan, Ground(g, half, deep), ways.ToArray(), -bridge, inside, extra, dress, out why, ahead: size); } catch (ArgumentException x) { text[i] = $"FAIL {i} {name}: {x.Message}"; System.Threading.Interlocked.Increment(ref bad); return; }
            if (shape == null) { text[i] = $"none {i} {name} {why}"; return; }
            if (Environment.GetEnvironmentVariable("RECORDS") is string save) System.IO.File.WriteAllText(System.IO.Path.Combine(save, $"s{i}.txt"), shape.ToText());
            var again = StationShape.Parse(shape.ToText()); if (again.Name != shape.Name || again.ToText() != shape.ToText() || again.Inside != shape.Inside || again.Wall != shape.Wall || again.Sections.Count != shape.Sections.Count || again.Sections.Where((o, n) => o.Bare != shape.Sections[n].Bare || o.Wall != shape.Sections[n].Wall || o.Spec.Inside != shape.Sections[n].Spec.Inside || (o.Ground?.Length ?? 0) != (shape.Sections[n].Ground?.Length ?? 0)).Any()) e.Add("the record reads back differently");
            float gap = 0, lane = 0, step = 0; string w = FreeCheck.Ways(shape, bz, ref gap, ref lane, ref step); if (w.Length > 0) e.Add(w); string has = "";
            var walk = new Walkways(shape); int stops = walk.Stops.Count; if (stops != plan.Stops) e.Add($"{stops} stops for {plan.Stops} edges"); if (walk.Waiting.Count != shape.Sections.Count * plan.Platforms.Length) e.Add($"{walk.Waiting.Count} areas"); Joined(shape, walk, e);
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ModernStation.Build(shape, lod); has += (lod > 0 ? "/" : "") + m.Triangles; int flip = 0, tang = 0;
                for (int t = 0; t < m.Triangles; t++) { Vtx a = m.V[t * 3], b = m.V[t * 3 + 1], c = m.V[t * 3 + 2]; var n = Vector3.Cross(b.P - a.P, c.P - a.P); if (!(Vector3.Dot(n, a.N + b.N + c.N) >= -2e-4f) || !float.IsFinite(n.X + a.UV.X + b.UV.Y)) flip++; }
                var gm = GameModel.From(m); foreach (var q in gm.Parts) foreach (var t in q.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) tang++;
                if (gm.Parts.Count != GameMaterials.Usual) e.Add($"LOD{lod} lacks materials: {gm.Parts.Count}"); if (flip + tang > 0) e.Add($"LOD{lod}: {flip} flipped, {tang} tangents");
                if (lod == 0) { LayoutCheck.Hits(shape, m, e); if (l == "straight") LayoutCheck.Trains(shape.Plan, m, e); Earth(shape, m, Ground(g, half, deep), e); }
            }
            text[i] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {i} {name}: {string.Join(" ", shape.Sections.Select(o => $"{(o.Bare ? "columns" : o.Elevated ? "under" : o.House ? "house" : o.Gate ? "gates" : "hall")}@{o.At:0}[{o.Spec.Z0 + o.At:0}..{o.Spec.Z1 + o.At:0}]{(o.Wall > 0 ? " wall " + o.Wall : "")}"))}, {has} triangles{(e.Count > 0 ? " | " + string.Join("; ", e.Distinct().Take(8)) : "")}"; if (e.Count > 0) System.Threading.Interlocked.Increment(ref bad);
        });
        Console.WriteLine(text.Count(t => t.StartsWith("none")) + " not possible"); foreach (string t in text) if (t.StartsWith("FAIL") || Environment.GetEnvironmentVariable("SHOW") != null && t.Length > 5) Console.WriteLine(t); Console.WriteLine($"{text.Count(t => t.StartsWith("ok"))} of {text.Count(t => !t.StartsWith("none"))} stations on a slope ok");
    }

    /// <summary>"classic": the largest hall that has room there.</summary>
    static ClassicForm Fitting(int i, List<Vector3> bz, float half, float at, Layout plan, Way kind, int front, bool back, out string why)
    {
        why = "too long"; float room = half - MathF.Abs(at); var line = new Alignment(bz, half + at); var f = LayoutCheck.Form(i);
        if (kind == Way.House) { foreach (var c in f.Smaller()) if (ModernStation.SideOf(c.Ahead) <= room) return c; return null; }
        f.Wings = false; f.Along = i / 4 % 4 > 0; f.Plain = i / 4 % 4 == 3; f = f.Over(plan); if (!f.Along || !GrandHall.CanLie(plan, f)) return room > 27f ? f : null; foreach (var c in f.Shorter()) if (c.Ends + 7f <= room && c.Follows(line, 0f)) return c; return null;
    }

    /// <summary>From every square one gets to every platform: along the ways, and over the areas they end in.</summary>
    static void Joined(StationShape shape, Walkways w, List<string> e)
    {
        // nodes and areas as one graph; a way's end belongs to the area it lies in
        var group = new Dictionary<int, int>(); int Find(int a) { while (group.TryGetValue(a, out int b) && b != a) a = b; return a; } void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) group[a] = b; }
        int areas = w.Waiting.Count; int Area(int k) => -1 - k; var squares = w.Squares.Count;
        bool In(Vector3[] a, Vector3 p) { if (MathF.Abs(a[0].Y - p.Y) > 30f) return false; bool r = false; float near = 1e9f; for (int i = 0, j = a.Length - 1; i < a.Length; j = i++) { near = MathF.Min(near, MathF.Abs(a[i].Y - p.Y) + new Vector2(a[i].X - p.X, a[i].Z - p.Z).Length() * .06f); if (a[i].Z > p.Z != a[j].Z > p.Z && p.X < (a[j].X - a[i].X) * (p.Z - a[i].Z) / (a[j].Z - a[i].Z) + a[i].X) r = !r; } return r && near < 1.6f; }
        foreach (var q in w.Ways)
        {
            Join(q.From, q.To); foreach (var (n, p) in new[] { (q.From, q.A), (q.To, q.D) })
            {
                for (int k = 0; k < areas; k++) if (In(w.Waiting[k], p)) Join(n, Area(k)); for (int k = 0; k < squares; k++) if (In(w.Squares[k], p)) Join(n, Area(areas + k));
            }
        }
        // several squares are joined by the city
        for (int k = 1; k < squares; k++) Join(Area(areas), Area(areas + k)); if (squares == 0) { e.Add("no square"); return; }
        for (int k = 0; k < areas; k++) if (Find(Area(k)) != Find(Area(areas))) e.Add($"nobody gets to platform area {k}");
    }

    /// <summary>The walls of the platforms on the ground and the columns reach the ground, and nothing hangs far below it.</summary>
    static void Earth(StationShape shape, Mesh m, Func<float, float> depth, List<string> e)
    {
        float low = 0f; foreach (Vtx v in m.V) low = MathF.Min(low, v.P.Y); float floor = 0f; foreach (var o in shape.Sections) if (o.Ground != null) foreach (float y in o.Ground) if (!float.IsNaN(y)) floor = MathF.Min(floor, y);
        if (low < MathF.Min(floor, -StationShape.DeepestWall) - 4f - 8f * (shape.Line.Slope != 0 ? 1 : 0)) e.Add($"a corner at height {low:0.0}, the ground is at {floor:0.0}");
        foreach (var o in shape.Sections) if (!o.High) for (float z = o.Spec.Z0; z <= o.Spec.Z1; z += 1f) if (depth(z + o.At) > o.Wall) { e.Add($"the wall ends {depth(z + o.At) - o.Wall:0.0} m over the ground"); break; }
        foreach (var o in shape.Sections) if (o.Bare && o.Spec.Z1 - o.Spec.Z0 < Slope.Least - .3f) e.Add("a short piece on columns");
    }
}
