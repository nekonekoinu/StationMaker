using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

static class LayoutCheck
{
    /// <summary>"-6,6" with an optional ":never" for the platforms outside, and "~3" when the tracks on either side of the middle run apart: 3 m farther out at the end and 3 m nearer at the start; "~~3": 3 m farther out at both ends.</summary>
    public static Layout Parse(string t, float half = 62)
    {
        int bend = t.LastIndexOf('~'); if (bend >= 0)
        {
            bool late = t[bend + 1] == '^'; if (late) t = t.Remove(bend + 1, 1); float by = float.Parse(t[(bend + 1)..]); bool both = t[bend - 1] == '~'; var flat = Parse(t[..(both ? bend - 1 : bend)]); int n = 2 * Math.Max(1, (int)MathF.Round(half / 8)); 
            return new Layout(flat.Tracks, flat.LeftSide, flat.RightSide, new Spread(half, flat.Tracks.Select(x => Enumerable.Range(0, n + 1).Select(i => { float u = 2f * i / n - 1; return MathF.Round(1000 * (x > 0 ? 1 : x < 0 ? -1 : 0) * by * (late ? MathF.Pow(MathF.Max(0, u * half - half + 40) / 40, 2) : both ? u * u : u)) / 1000; }).ToArray()).ToArray()), flat.Room);
        }
        var p = t.Split(':'); bool o = p.Length < 2 || !p[1].StartsWith("never"); float room = t.EndsWith("+") ? Layout.UsualRoom : 0f;
        return Layout.Choose(p[0].Split(',').Select(float.Parse).ToArray(), o, null, room, p.Length > 1 && p[1].StartsWith("left"), p.Length > 1 && p[1].StartsWith("both"));
    }

    /// <summary>What is put beside the squares in turn; COURT=1 looks only at the places for buses.</summary>
    static readonly int[] Beside = Environment.GetEnvironmentVariable("COURT") != null ? new[] { 26, 27, 28 } : Mall.Squares;

    /// <summary>"tower": every station gets a building over it, of 3 to 20 storeys.</summary>
    public static bool Towers; public static bool Malls, Shops; static Mall Store(int i, bool head = false) => Shops ? new Mall(3 + i * 5 % 13, i / 2 % 2 == 0 ? 1 : -1, head || i % 3 != 0 ? 3 : 2, way: i % 5 == 0 ? i % 3 * 3.1f : 0f, apart: true) : Malls || Open ? new Mall(Open ? Beside[i % Beside.Length] : 3 + i * 5 % 13, i / 2 % 2 == 0 ? 1 : -1, head ? 3 : Open && Beside[i % Beside.Length] >= 26 ? 3 + i / Beside.Length % 4 : i % 3 != 0 ? 3 : 2, Turns(i) && i / 4 % 2 == 0, Turns(i) ? i % 5 * 1.7f : 0f, Turns(i) ? i % 4 * 2.6f : 0f, Turns(i) || i % 5 == 0 ? i % 3 * 3.1f : 0f) : null; static bool Turns(int i) => Open && Beside[i % Beside.Length] >= Mall.Rotary; static bool Same(Mall a, Mall b) => a == null ? b == null : b != null && a.Storeys == b.Storeys && a.Side == b.Side && a.Deep == b.Deep && a.Left == b.Left && a.Apart == b.Apart && a.ReachLow == b.ReachLow && a.ReachHigh == b.ReachHigh && a.ReachWay == b.ReachWay;
    /// <summary>"subway": stations of the underground, and every third one with ordinary tracks too.</summary>
    public static bool Under; internal static string[] AllPlans => Broad ?? s_Plans; /* WIDE=1: up to 16 tracks and 140 m */ static readonly string[] Broad = Environment.GetEnvironmentVariable("WIDE") == null ? null : new[] { "-31.5,-18.9,-14.7,-2.1,2.1,14.7,18.9,31.5:never", "-39.9,-27.3,-23.1,-10.5,-6.3,6.3,10.5,23.1,27.3,39.9:never+", "-48.3,-35.7,-31.5,-18.9,-14.7,-2.1,2.1,14.7,18.9,31.5,35.7,48.3:never", "-65.1,-52.5,-48.3,-35.7,-31.5,-18.9,-14.7,-2.1,2.1,14.7,18.9,31.5,35.7,48.3,52.5,65.1:never", "-65.1,-52.5,-48.3,-35.7,-31.5,-18.9,-14.7,-2.1,2.1,14.7,18.9,31.5,35.7,48.3,52.5,65.1:never~2", "-48.3,-35.7,-31.5,-18.9,-14.7,-2.1,2.1,14.7,18.9,31.5,35.7,48.3:never~~3", "-68,-52,-48,-32,-28,-12,-8,8,12,28,32,48,52,68:never", "-52.1,-42.4,-38.6,-28.9,-25.1,-15.4,-11.6,-1.9,1.9,11.6,15.4,25.1,28.9,38.6,42.4,52.1:never+", "-70,-56,-52,-38,-34,-20,-16,-2,2,16,20,34,38,52,56,70:never", "-34,-30,-18,-14,-2,2,14,18,30,34", "-31.5,-27.3,-23.1,-18.9,-14.7,-10.5,-6.3,-2.1,2.1,6.3,10.5,14.7,18.9,23.1,27.3,31.5", "-55,-40,-36,-21,-17,-2,2,17,21,36,40,55" }; internal static bool[] Kinds(int i, Layout p) => Under ? p.Tracks.Select((_, k) => i % 3 != 1 || k % 2 == 0).ToArray() : null;
    /// <summary>"road": halls over a road.</summary>
    public static bool Road; /* "WALK=1": on its pavements, or on one of them */ static readonly bool s_Walk = Environment.GetEnvironmentVariable("WALK") != null;
    static Over Above(int i, bool inside, float floor, Layout p)
    {
        if (!s_Walk) return OffRoad(i, inside, floor, p); if (!Road || !inside || Over.NearestWalk(p) + 4f > Over.Widest) return null;
        float n = MathF.Ceiling(Over.NearestWalk(p) * 10f) / 10f, a = n + new[] { .5f, 1.3f, 4f }[i % 3], c = MathF.Min(Over.Widest, n + new[] { 3f, .5f, .7f }[i % 3]), wa = new[] { 3.5f, 5f, 4.5f, 7f, 3.5f }[i % 5], wc = new[] { 3.5f, 0f, 4.5f, 6f, 3.3f, 0f, 5.5f }[i % 7];
        if (!Over.Room(a, wa, p)) wa = 5f; if (wc > 0f && !Over.Room(c, wc, p)) wc = 5f; return new Over(floor - new[] { 6.2f, 8.3f, 11f, 14f }[i % 4], a, c, wa, wc);
    }
    static Over OffRoad(int i, bool inside, float floor, Layout p) => Road && inside && Over.Nearest(p) + 4f <= Over.Widest ? new Over(floor - new[] { 6.2f, 8.3f, 11f, 14f }[i % 4], Over.Nearest(p) + new[] { 0f, 1.3f, 4f }[i % 3], MathF.Min(Over.Widest, Over.Nearest(p) + new[] { 6f, 0f, .7f }[i % 3])) : null;
    /// <summary>"small": nothing but gates.</summary>
    /// <summary>"bridge": such stations with a footbridge, and with platforms between the tracks.</summary>
    public static bool Bridged; static float Crossed(int i, Alignment l, Layout p) { if (!Bridged) return 0f; float at = ModernStation.BridgeAt(Under && Array.IndexOf(Kinds(i, p), false) < 0 ? StationSpec.SubwayTop : .45f), r = l.Z1 - ModernStation.BridgeHalf - 1.5f, q = -l.Z0 - ModernStation.BridgeHalf - 1.5f; int g = i % 2 == 0 ? 1 : -1; if ((g > 0 ? r : q) < at) g = -g; return (g > 0 ? r : q) < at ? float.NaN : g * MathF.Min(at + (i % 4 == 0 ? 6f : 0f), g > 0 ? r : q); }
    public static bool Small; static (float, float)? Low(int i) => Small ? (new[] { -.3f, Under ? -.8f : -1.1f, .3f, 0f, -.75f }[i % 5], new[] { 0f, -.6f, Under ? -.7f : -1.2f }[i % 3]) : null;
    static float Shallow(int i, string look, Layout p) { float d = Walkways.LeastDepth; foreach (int g in new[] { 1, -1 }) if (g > 0 ? p.RightSide : p.LeftSide) d = MathF.Max(d, Walkways.GateRoom(new StationSpec { PlatformTop = Under ? StationSpec.SubwayTop : .45f, Plan = p, Look = Recipe.Get(look) }, g, Low(i).Value.Item2)); return MathF.Min(Walkways.FullDepth, MathF.Ceiling(d * 10) / 10); }
    /// <summary>"dress": everything that can be added to the looks, in turns. "plaza": something else than a store beside the square.</summary>
    public static bool Dressed, Open, Moving; static Dress Add(int i, Layout p, bool high, bool over) { var d = Looks(i, p, high, over); if (high && !over && Stand(i) is Posts q) (d ??= new Dress()).Posts = q; return d; }
    /// <summary>POSTS=1: the columns are things of their own, of all kinds in turns; POSTS=15:thick or 15:thick:round: of this kind. With STORE=1 the models show them.</summary>
    static readonly string s_Posts = Environment.GetEnvironmentVariable("POSTS"); public static Posts Stand(int i) => s_Posts == null ? null : s_Posts == "1" ? new Posts(Posts.Steps[i % 4], (i / 4 + i) % 4, i / 2 % 2 == 1) : Posts.Parse("posts:" + s_Posts);
    static Dress Looks(int i, Layout p, bool high, bool over)
    {
        int moving = !Moving ? 0 : (i + i / 2) % 2 == 0 ? 1 : -1; if (!Dressed) return Moving ? new Dress { Moving = moving } : null; var d = new Dress { Roof = !Cutting && i % 4 != 1 && !(Towers && high) && !Small && ModernStation.RoofWidth(p) <= ModernStation.WidestRoof, Doors = i % 3 != 1, Shops = high && !over && i % 5 != 2, Moving = moving }; if (d.Shops && i % 3 == 0) { d.Closed.Add(2); d.Closed.Add(5); } return d;
    }
    /// <summary>ONLY="-10,0,10~2 R-300 modern" looks at these alone.</summary>
    static readonly string Only = Environment.GetEnvironmentVariable("ONLY");

    /// <summary>"cut": tracks in a cutting of several depths, the ground beside it level, sloping, uneven or different on both sides.</summary>
    static int s_Doors;
    public static bool Cutting; static Cut Dig(int i, Alignment l, out float floor)
    {
        floor = StationSpec.UsualFloor; if (!Cutting) return null; float s = new[] { 4f, 5.6f, 7.4f, 8.1f, 9f, 11.8f }[i % 6], other = s + (Classic ? new[] { 0f, 0f, -0.4f, 0.4f, 0f } /* the ground is levelled there */ : new[] { 0f, 0f, -1.6f, 0.7f, 0f })[i % 5], lean = i % 4 == 1 ? 0.012f : 0f; int n = Cut.Count(l.Length); var a = new float[n]; var b = new float[n];
        for (int k = 0; k < n; k++) { float z = Cut.Place(k, l.Length) + l.Mid; a[k] = s + lean * z - l.Rise(z) + (i % 7 == 3 ? MathF.Sin(z / 9f) * 0.4f : 0f); b[k] = other + lean * z - l.Rise(z); if (i % 7 == 5 && z > 40f) a[k] = b[k] = MathF.Max(-0.4f, s - (z - 40f) * 0.2f); }
        float high = 0f; foreach (float z in new[] { -22f, -7.6f, 0f, 7.6f, 22f }) high = MathF.Max(high, MathF.Max(s, other) - l.Rise(z)); floor = Cut.FloorOver(high); return new Cut(s, other, a, b, l.Length);
    }

    static int Storeys(int i) => Towers ? 3 + i * 7 % 18 : 0;

    /// <summary>"single": one track only.</summary>
    /* "ASIDE": metres from the middle */ static readonly float s_Aside = float.Parse(Environment.GetEnvironmentVariable("ASIDE") ?? "0"); /* "OLD": as strict with stairs inside the hall as with those outside */ static readonly bool Old = Environment.GetEnvironmentVariable("OLD") != null; static readonly bool Wells = Environment.GetEnvironmentVariable("WELLS") != null; static int s_Rising; /* "TOWARD": the way in is at an end of the hall */ static readonly int s_Toward = Environment.GetEnvironmentVariable("TOWARD") != null ? 1 : 0; /* "FLANKS": and at its sides */ static readonly int s_Flanks = int.Parse(Environment.GetEnvironmentVariable("FLANKS") ?? "0");
    public static bool Single; static string[] Plans => Environment.GetEnvironmentVariable("PLANS") is { } mine ? mine.Split(' ') : Bridged ? AllPlans.Append("-3.5,3.5").Append("-7,-3,3,7").Append("-2,2~0.6").Append("0:both+").Where(p => { var q = Parse(p, 45); return q != null && q.Platforms.Length > 1 && (q.LeftSide || q.RightSide); }).ToArray() : Small ? new[] { "-2,2", "0:right+", "0:left+", "0", "0:both+", "-3.5,3.5", "-7,-3,3,7", "-2,2~0.6" } : Single ? new[] { "0", "0:left", "0:right+", "0:left+", "0:both+" } : AllPlans;
    static readonly string[] s_Plans = { "-2,2", "-5.05,5.05", "-6,6", "-9,9", "-8,-4,4,8", "-10,-6,6,10", "-10,-6,6,10:never", "-10,-6,6,10:never+", "-6,6:never+", "-12,-2,2,12", "-11.6,-2,2,11.6", "-11.5,-2,2,11.5", "-19,-15,-5,5,15,19", "-13,-9,0,9,13", "-22,-12,-2,2,12,22", "-24,-14,-10,0,4,14,24", "-26,-15,-11,-2,2,11,15,26", "-18,-14,-2,2,14,18", "-15,-1,3,15", "-10,0,10", "-10,0,10:never", "-15,-5,5,15", "-8,-4,4,8~1.5", "-8,-4,4,8~~3", "-6,6~0.6", "-6,6~~3", "-5.05,5.05~~-0.6", "-9,-5,5,9~~-0.8", "-11.6,-2,2,11.6~~1", "-10,0,10~2", "-19,-15,-5,5,15,19~~2", "-9,-5,5,9:never~2", "-9,-5,5,9~~-2", "-10,-6,6,10~~-2", "-8.8,-4.8,4.8,8.8~1.8", "-9.5,-5.5,5.5,9.5~^-2.2", "-9.5,-5.5,5.5,9.5~^2.5", "-6,-2,2,6", "-4,0,4", "-10,-6,-2,2,6,10" };

    public static void Run(bool high = false, bool longer = false, bool aside = false, int halls = 1, bool gate = false)
    {
        var lines = new (string Name, Func<Alignment> Make)[] { ("straight", () => new(FreeCheck.Drive(240, _ => 0, _ => 0))), ("R300", () => new(FreeCheck.Drive(240, _ => 1 / 300f, _ => .015f))), ("R-300", () => new(FreeCheck.Drive(90, _ => -1 / 300f, _ => 0))), ("480 m", () => new(FreeCheck.Drive(480, s => MathF.Sin(s / 60) / 400, _ => 0))) };
        var jobs = (from p in Plans from l in lines from r in Recipe.All where (Classic ? r.Classic : r.Id == Recipe.Usual || l.Name == "straight") && (!high || Fits(p)) from inside in high ? s_Toward != 0 ? new[] { true } : new[] { false, true } : new[] { false } from extra in longer ? (Environment.GetEnvironmentVariable("LONG") ?? "7.5,15").Split(',').Select(float.Parse).ToArray() : new[] { 0f } select (p, l, r, inside, extra)).ToList();
        if (Environment.GetEnvironmentVariable("SHARD")?.Split('/') is { } part) jobs = jobs.Where((_, i) => i % int.Parse(part[1]) == int.Parse(part[0])).ToList();      // "0/4": a quarter of them
        var text = new string[jobs.Count]; int bad = 0;
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            var (p, l, r, inside, extra) = jobs[i]; if (Only != null && !$"{p} {l.Name} {r.Id}".Contains(Only)) { text[i] = "none"; return; } var bz = Curves(l.Name); float at = aside && (!high || l.Name != "R-300") ? (i % 2 == 0 ? 1f : -1f) * MathF.Floor(MathF.Min(new Alignment(bz).Length / 2f - (!high ? 30f + extra : inside ? 12.5f + extra : 58f + extra), s_Aside > 0f ? s_Aside : i % 5 < 3 ? 95f : 21f)) : 0f; if (aside && at == 0f) { text[i] = "none"; return; } var line = new Alignment(bz, new Alignment(bz).Length / 2f + at); var plan = Parse(p, new Alignment(bz).Length / 2)?.Moved(at, extra, true, inside && !Old); if (plan == null) { text[i] = "none"; return; } var e = new List<string>();
            float floor = high ? new[] { -5f, -7.3f, -10f, -14.9f, -19.95f }[l.Name == "R-300" ? i % 3 : (i + i / 5) % 5] : StationSpec.UsualFloor; Cut dug = Dig(i, line, out float raised); if (dug != null) floor = raised; float[] ground = high && i % 3 == 0 ? Viaduct.Rows(line.Z0, line.Z1, extra, Road ? null : Stand(i)).Select((z, k) => k == 3 ? float.NaN : floor + z * .04f).ToArray() : null;
            ClassicForm form = !Classic ? null : high ? FlankForm(i, new Alignment(bz, new Alignment(bz).Length / 2f + at), plan) : OverForm(i, line, plan); if (Classic && form == null) { text[i] = $"none {p} {l.Name}: bends too much"; return; } Dress Worn() { var d = Add(i, plan, high, Above(i, inside, floor, plan) != null); if (form != null) { (d ??= new Dress()).Classic = form; d.Roof |= i % 4 == 0 && !Cutting; } return d; }
            float bridge = Crossed(i, line, plan); if (float.IsNaN(bridge)) { text[i] = $"none {p} {l.Name}: no room for a bridge"; return; }
            StationShape Build(float[] wells, float? rising) { var o = new StationShape(r.Id, bz, Small && !(plan.RightSide && plan.LeftSide) ? plan.RightSide ? 1 : -1 : i % 2 == 0 ? 1 : -1, Small ? plan.RightSide && plan.LeftSide && !(Bridged && i % 3 == 0) : s_Toward == 0 && i % 3 != 0, floor, plan, i % 4 < 2 ? Walkways.FullDepth : Small ? Shallow(i, r.Id, plan) : i % 4 == 2 ? Walkways.LeastDepth : 4.3f, ground, inside, extra, at, tower: Storeys(i), towerApart: Shops && Towers, mall: Store(i), subway: Kinds(i, plan), over: Above(i, inside, floor, plan), halt: Low(i), dress: Worn(), bridge: bridge, cut: dug, wells: wells, rising: rising, toward: s_Toward == 0 ? 0 : i % 2 == 0 ? 1 : -1, flanks: s_Toward == 0 ? 0 : s_Flanks); return halls > 1 ? Several(o, halls, i, gate) : o; }
            var shape = Wells && inside && Above(i, inside, floor, plan) == null ? Rising.Best(Build, extra, i % 5 != 4, out _) : Build(null, null); if (shape == null) { text[i] = "none"; return; } if (shape.RisingAt != null) System.Threading.Interlocked.Increment(ref s_Rising); if (halls == 1 && (extra > 0 || aside)) { var sp = shape.Spec; string no = !high ? (aside ? MathF.Min(-sp.Z0, sp.Z1) < ModernStation.LeastSide(sp) : sp.Length < ModernStation.Least(sp)) ? "too short" : null : !new Viaduct(sp).Fits(sp.Z0, sp.Z1) ? "too short" : ModernStation.Headroom(sp) < 2.2f ? "too low" : null; if (no != null) { text[i] = $"none {p} {l.Name} {floor} +{extra}: {no}"; return; } }
            if (shape.Cut != null && i % 7 != 6) { shape = shape.WithDoors(shape.DoorsThatFit()); System.Threading.Interlocked.Add(ref s_Doors, System.Numerics.BitOperations.PopCount((uint)shape.Cut.Doors)); }
            if (Environment.GetEnvironmentVariable("SAVE") is string keep) System.IO.File.WriteAllText(System.IO.Path.Combine(keep, $"{p} {l.Name}{(inside ? " in" : "")} {(high ? i + (Environment.GetEnvironmentVariable("SHARD") ?? "").Replace("/", "-") : i % 4)}.txt".Replace(":", "_").Replace("~", "_")), shape.ToText());
            var again = StationShape.Parse(shape.ToText());
            if (again.Name != shape.Name || again.ToText() != shape.ToText() || again.Depth != shape.Depth || again.Inside != inside || !Same(again.Mall, shape.Mall) || again.Tower != shape.Tower || again.Extra != extra || again.At != shape.At || again.Plan.Room != plan.Room || !again.Plan.Tracks.SequenceEqual(shape.Plan.Tracks) || (plan.Spread != null && (again.Plan.Spread.Half != shape.Plan.Spread.Half || !again.Plan.Spread.Off.SelectMany(o => o).SequenceEqual(shape.Plan.Spread.Off.SelectMany(o => o)))) || again.Plan.Platforms.Length != plan.Platforms.Length || again.Sections.Count != shape.Sections.Count) e.Add("the record reads back differently");
            float gap = 0, lane = 0, step = 0; string w = FreeCheck.Ways(shape, bz, ref gap, ref lane, ref step); if (w.Length > 0) e.Add(w); if (shape.Cut != null) Opened(shape, e);
            int tris = 0; string more = "";
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ModernStation.Build(shape, lod); if (lod == 0) tris = m.Triangles; int flip = 0, tang = 0;
                for (int k = 0; k < m.Triangles; k++) { Vtx a = m.V[k * 3], b = m.V[k * 3 + 1], c = m.V[k * 3 + 2]; var n = Vector3.Cross(b.P - a.P, c.P - a.P); if (!(Vector3.Dot(n, a.N + b.N + c.N) >= (halls > 1 || shape.Mall != null && shape.Mall.Open ? -2e-4f : 0)) || !float.IsFinite(n.X + a.UV.X + b.UV.Y)) flip++; }
                var g = GameModel.From(m, r, lod); foreach (var q in g.Parts) foreach (var t in q.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) tang++;
                if (g.Parts.Count != GameMaterials.Usual + r.Own) e.Add($"LOD{lod} lacks materials: {g.Parts.Count}"); if (flip + tang > 0) e.Add($"LOD{lod}: {flip} flipped, {tang} tangents");
                if (lod == 0) { more = $", {m.Lamps.Count} lamps" + (Moving ? $", {m.Belts.Count} escalators" : ""); if (Moving) BeltCheck.Run(shape, m, e); Hits(shape, m, e); if (l.Name == "straight") Trains(shape.Plan, m, e); }
            }
            text[i] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {p} {l.Name} {r.Id}{(extra > 0 ? " +" + extra : "")}{(high ? " " + floor + (inside ? " inside" : "") : "")}: {plan.Platforms.Length} platforms, {plan.Served} tracks served, hall {plan.HallX * 2:0.0} m, {tris} triangles{more}{(e.Count > 0 ? " | " + string.Join("; ", e.Distinct().Take(8)) : "")}"; if (e.Count > 0) System.Threading.Interlocked.Increment(ref bad);
        });
        if (Wells) Console.WriteLine(s_Rising + " with escalators right up"); if (longer || aside || halls > 1) Console.WriteLine(text.Count(t => t.StartsWith("none")) + " not possible"); foreach (string t in text) if (t.StartsWith("FAIL") || t.Contains("straight modern:") || Classic && t.StartsWith("ok") && t.Contains("straight")) Console.WriteLine(t); if (Cutting) Console.WriteLine($"{s_Doors} ways in through the front"); Console.WriteLine($"{jobs.Count - bad} of {jobs.Count} layouts ok");
    }

    /// <summary>In a cutting the ground is taken away once over all tracks, up to the nodes behind the ends: twice would bring it back.</summary>
    static void Opened(StationShape shape, List<string> e)
    {
        var ways = new Walkways(shape); var pits = ways.Pits.Select(p => p.Select(ways.ToMap).ToArray()).ToList(); if (pits.Any(FreeCheck.Crosses)) e.Add("the opening in the ground crosses itself");
        int none = 0, twice = 0, beyond = 0;
        bool In(Vector3[] p, Vector3 q) { bool r = false; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) if (p[i].Z > q.Z != p[j].Z > q.Z && q.X < (p[j].X - p[i].X) * (q.Z - p[i].Z) / (p[j].Z - p[i].Z) + p[i].X) r = !r; return r; }
        int At(float x, float z) { Vector3 q = StationShape.ToMap(shape.Line, shape.Spec.Line.Map(new Vector3(x, 0f, z))); return pits.Count(p => In(p, q)); }
        foreach (float t in shape.Plan.Tracks) foreach (float d in new[] { -2.7f, -1f, 0f, 1f, 2.7f })
        {
            for (float z = shape.Line.Z0 - .46f; z < shape.Line.Z1 + .47f; z += .07f) { int n = At(t + d, z); if (n == 0) none++; else if (n > 1) twice++; }
            if (At(t + d, shape.Line.Z0 - .56f) + At(t + d, shape.Line.Z1 + .56f) > 0) beyond++;
        }
        if (none + twice + beyond > 0) e.Add($"ground over the tracks: open nowhere in {none} places, twice in {twice}, beyond the nodes in {beyond}");
    }

    /// <summary>The same station with more halls, as far apart as they fit; every third of the elevated ones gets one over the tracks too.</summary>
    /// <summary>"beside", with "gate": station houses in place of most gates, and a footbridge at one of them.</summary>
    public static bool Housed;
    static StationShape Several(StationShape one, int halls, int i, bool gate = false)
    {
        float low = ModernStation.GateLow(one.Spec.PlatformTop), half = one.Line.Length / 2; float Need(bool high) => !high ? one.Spec.Grand != null ? ModernStation.LeastSide(one.Spec) : ModernStation.LeastSide(new StationSpec { Extra = one.Extra, Floor = one.Cut == null ? StationSpec.UsualFloor : Cut.FloorOver(MathF.Min(Cut.Deepest, MathF.Max(one.Cut.Right.Max(), one.Cut.Left.Max())) + .4f) }) : one.Inside ? Viaduct.End(one.Extra) + 3 : new Viaduct(one.Spec).Needs + 1;
        bool Gate(int k) => gate && k > 0 && (one.Plan.RightSide || one.Plan.LeftSide); if (gate && !Gate(1)) return null;
        bool High(int k) => one.Elevated && !Gate(k) && !(k == halls - 1 && i % 3 == 2); var at = new float[halls]; float top = one.Spec.PlatformTop; bool Bridge(int k) => Housed && k == 1 && i % 4 != 0 && one.Plan.Platforms.Length > 1; float Of(int k) => Gate(k) ? Bridge(k) ? ModernStation.BridgeReach(top, false) : Housed ? ModernStation.HouseSide : ModernStation.GateSide : Need(High(k)); float first = Of(0), last = Of(halls - 1), space = 2 * half - first - last; for (int k = 0; k < halls; k++) at[k] = MathF.Round(-half + first + 1 + (space - 2) * k / (halls - 1)); var cuts = new float[halls - 1];
        for (int k = 0; k + 1 < halls; k++) { float a = Of(k), b = Of(k + 1), room = at[k + 1] - at[k] - a - b; if (room < 0) return null; cuts[k] = MathF.Round(at[k] + a + room / 2); }
        float Deep(float z) { if (one.Cut == null) return StationSpec.UsualFloor; Cut c = one.Cut.From(z); float h = 0f; for (float q = -24f; q <= 24f; q += 2f) h = MathF.Max(h, MathF.Max(c.Ground(1, q), c.Ground(-1, q))); return Cut.FloorOver(h + .4f); }
        if (one.Cut != null) foreach (float z in at) foreach (int g in new[] { -1, 1 }) if (one.Cut.From(z).Ground(g, 0f) > Cut.Deepest) return null;     // that is where the tool stops too
        int main = High(halls - 1) && i % 2 == 0 ? halls - 1 : 0; var plan = one.Plan.Moved(at[main], one.Extra); if (plan == null) return null; for (int k = 0; k < halls; k++) if (one.Plan.Moved(at[k], one.Extra) == null) return null;
        var more = new List<StationShape.Hall>(); for (int k = halls - 1; k >= 0; k--) if (k != main && Gate(k)) { bool both = one.Plan.RightSide && one.Plan.LeftSide; more.Add(new() { Gate = true, House = Housed && (i + k) % 5 != 0, Bridge = Bridge(k) ? ModernStation.BridgeAt(top, false) * (i % 2 == 0 ? 1f : -1f) : 0f, At = at[k], Front = both ? ((i + k) % 2 == 0 ? 1 : -1) : one.Plan.RightSide ? 1 : -1, Back = both && (i + k) % 3 != 0, Depth = Walkways.FullDepth, Street = MathF.Max(-low, new[] { 0f, -.4f, -1.2f, .45f }[(i + k) % 4]), StreetBack = MathF.Max(-low, new[] { -.9f, .2f, -1.2f }[(i + k) % 3]) }); }
            else if (k != main) more.Add(new() { At = at[k], Front = (i + k) % 2 == 0 ? 1 : -1, Back = (i + k) % 3 != 0, Depth = (i + k) % 3 == 1 ? 4.3f : Walkways.FullDepth, Floor = High(k) ? one.Floor : Deep(at[k]), Street = one.Cut?.From(at[k]).Ground((i + k) % 2 == 0 ? 1 : -1, 0f) ?? 0f, StreetBack = one.Cut?.From(at[k]).Ground((i + k) % 2 == 0 ? -1 : 1, 0f) ?? 0f });
        var line = new Alignment(one.Track, half + at[main]); Cut dug = one.Cut == null ? null : new Cut(one.Cut.From(at[main]).Ground(one.Front, 0f), one.Cut.From(at[main]).Ground(-one.Front, 0f), one.Cut.Right, one.Cut.Left, one.Line.Length); return new StationShape(one.Template, one.Track, one.Front, one.Back, dug == null ? one.Floor : Deep(at[main]), plan, one.Depth, null, one.Inside, one.Extra, at[main], more, cuts, tower: one.Tower, mall: one.Mall, subway: one.Subway, dress: one.Dress, cut: dug, wells: one.Wells, rising: one.RisingAt);
    }

    /// <summary>A terminus on every plan and line, alone or with a further hall or gates nearer to the start.</summary>
    public static void Heads(int more)
    {
        var lines = new[] { "straight", "R300", "R-300", "480 m" }; var jobs = (from p in Plans from l in lines from r in Recipe.All where r.Id == Recipe.Usual || l == "straight" select (p, l, r)).ToList(); if (Classic) jobs = (from p in Plans from l in lines select (p, l, Recipe.Get("classic"))).ToList(); var text = new string[jobs.Count]; int bad = 0;
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            var (p, l, r) = jobs[i]; var bz = Curves(l); float half = new Alignment(bz).Length / 2f, at = half - ModernStation.HeadAt; Dress dress(Layout q) { var d = Add(i, q, false, false); if (r.Classic) (d ??= new Dress()).Classic = Form(i); return d; } var flat = Parse(p, half); var plan = flat.ToHead(at); if (plan == null) { text[i] = $"none {p} {l}"; return; } var e = new List<string>();
            float street = new[] { 0f, -.4f, -1.2f, StationShape.TopOf(dress(plan), Kinds(i, plan) is bool[] metro && Array.IndexOf(metro, false) < 0), -2f }[(i + i / 5) % 5]; List<StationShape.Hall> others = null; float[] cuts = null;
            if (more > 0)
            {
                bool gate = i % 2 == 0 && (flat.LeftSide || flat.RightSide); float need = gate ? ModernStation.GateSide : ModernStation.LeastSide(new StationSpec()), to = MathF.Round(-half + need + 1); if (at - to < need + 15f || flat.Moved(to, 0f) == null) { text[i] = $"none {p} {l}"; return; }
                bool both = flat.LeftSide && flat.RightSide; others = new() { new() { At = to, Gate = gate, Front = gate && !flat.RightSide ? -1 : 1, Back = !gate || both, Street = -.3f, StreetBack = .1f } }; cuts = new[] { MathF.Round(to + need + (at - to - need - 14f) / 2f) };
            }
            StationShape shape; try { shape = new StationShape(r.Id, bz, 1, false, StationSpec.UsualFloor, plan, at: at, more: others, cuts: cuts, head: street, tower: Storeys(i), towerApart: Shops && Towers, mall: Store(i, true), subway: Kinds(i, plan), dress: dress(plan)); } catch (ArgumentException x) { text[i] = $"FAIL {p} {l}: {x.Message}"; System.Threading.Interlocked.Increment(ref bad); return; }
            var again = StationShape.Parse(shape.ToText()); if (again.Name != shape.Name || again.ToText() != shape.ToText() || again.Head != shape.Head || !Same(again.Mall, shape.Mall) || again.Tower != shape.Tower || again.Sections.Count != shape.Sections.Count) e.Add("the record reads back differently");
            float gap = 0, lane = 0, step = 0; string w = FreeCheck.Ways(shape, bz, ref gap, ref lane, ref step); if (w.Length > 0) e.Add(w); int tris = 0; string has = "";
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ModernStation.Build(shape, lod); has += (lod > 0 ? "/" : "") + m.Triangles; if (lod == 0) tris = m.Triangles; int flip = 0, tang = 0;
                for (int k = 0; k < m.Triangles; k++) { Vtx a = m.V[k * 3], b = m.V[k * 3 + 1], c = m.V[k * 3 + 2]; var n = Vector3.Cross(b.P - a.P, c.P - a.P); if (!(Vector3.Dot(n, a.N + b.N + c.N) >= -2e-4f) || !float.IsFinite(n.X + a.UV.X + b.UV.Y)) flip++; }
                var g = GameModel.From(m, r, lod); foreach (var q in g.Parts) foreach (var t in q.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) tang++;
                if (g.Parts.Count != GameMaterials.Usual + r.Own) e.Add($"LOD{lod} lacks materials: {g.Parts.Count}"); if (flip + tang > 0) e.Add($"LOD{lod}: {flip} flipped, {tang} tangents");
                if (lod == 0) { has += $", {m.Lamps.Count} lamps"; if (Moving) BeltCheck.Run(shape, m, e); Hits(shape, m, e); if (l == "straight") Trains(shape.Plan, m, e, shape.Spec.Z1 + 2.5f); }
            }
            text[i] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {p} {l} {r.Id} street {street}: {plan.Platforms.Length} platforms, lot {ModernStation.HeadWidth(plan, shape.Dress?.Classic)} cells, {has} triangles{(e.Count > 0 ? " | " + string.Join("; ", e.Distinct().Take(8)) : "")}"; if (e.Count > 0) System.Threading.Interlocked.Increment(ref bad);
        });
        Console.WriteLine(text.Count(t => t.StartsWith("none")) + " not possible"); foreach (string t in text) if (t.StartsWith("FAIL") || t.Contains(" straight modern ") || t.Contains(" straight classic ")) Console.WriteLine(t); Console.WriteLine($"{jobs.Count - bad} of {jobs.Count} termini ok");
    }

    /// <summary>"classic": the classic building in place of all others, in every size.</summary>
    public static bool Classic; static readonly bool s_Grand = Environment.GetEnvironmentVariable("GRAND") == "1";
    static readonly bool s_Turned = Environment.GetEnvironmentVariable("TURN") == "1";
    internal static ClassicForm Form(int i) => s_Grand ? new ClassicForm { Grand = true, Wings = i % 3 > 0, High = i / 2 % 2 > 0, Turn = Quarter(i) } : new ClassicForm { Bays = new[] { 7, 13, 19, 5, 9 }[i % 5], Wings = i % 3 > 0, High = i / 2 % 2 > 0, Turn = Quarter(i) };
    /// <summary>TURN=1: every one looks along the tracks, one way or the other.</summary>
    static int Quarter(int i) => !s_Turned ? 0 : (i / 3 + i / 5) % 2 > 0 ? 1 : -1;

    /// <summary>Beside elevated tracks: as long as the curve lets it be on both sides.</summary>
    static ClassicForm FlankForm(int i, Alignment line, Layout p) { foreach (var f in Form(i).Smaller()) if (!float.IsNaN(Flank.Off(f, line, p, 1)) && !float.IsNaN(Flank.Off(f, line, p, -1))) return f; return null; }

    /// <summary>Over the tracks: across them, along them, with another front behind or without, as long as the curve lets it be.</summary>
    static ClassicForm OverForm(int i, Alignment line, Layout p) { var f = new ClassicForm { Bays = new[] { 7, 13, 19, 5, 9 }[i / 4 % 5], Wings = false, High = i / 2 % 2 > 0, Along = i % 4 > 0 || Cutting, Plain = i % 4 == 3 }; f = f.Over(p); if (Cutting && !GrandHall.CanLie(p, f)) return null; float room = MathF.Min(-line.Z0, line.Z1) - 7f; if (!f.Along || !GrandHall.CanLie(p, f)) return room > 19.8f ? f : null; foreach (var o in f.Shorter()) if (o.Follows(line, 0f) && o.Ends <= room) return o; return null; }

    /// <summary>Islands have to leave room for their stairs between two viaducts.</summary>
    static bool Fits(string p) { var l = Parse(p); return l.Platforms.All(q => !q.Island || q.Width + 2 * Layout.TrackToEdge > 9.89f); }

    internal static List<Vector3> Curves(string n) => n switch { "straight" => FreeCheck.Drive(240, _ => 0, _ => 0), "R300" => FreeCheck.Drive(240, _ => 1 / 300f, _ => .015f), "R-300" => FreeCheck.Drive(90, _ => -1 / 300f, _ => 0), _ => FreeCheck.Drive(480, s => MathF.Sin(s / 60) / 400, _ => 0) };

    /// <summary>Nothing of the station within 1.5 m of the middle of a track up to 5.7 m (the wires hang above).</summary>
    internal static void Trains(Layout plan, Mesh m, List<string> e, float end = float.MaxValue)
    {
        for (int k = 0; k < m.Triangles; k++) foreach (float t in plan.Tracks)
        {
            if (MathF.Min(m.V[k * 3].P.Z, MathF.Min(m.V[k * 3 + 1].P.Z, m.V[k * 3 + 2].P.Z)) > end) break;
            Vector3 By(Vector3 p) => new(p.X - plan.Stray(t, p.Z), p.Y, p.Z);     // as if the track kept its place
            Vector3 a = By(m.V[k * 3].P), b = By(m.V[k * 3 + 1].P), c = By(m.V[k * 3 + 2].P); float x0 = MathF.Min(a.X, MathF.Min(b.X, c.X)), x1 = MathF.Max(a.X, MathF.Max(b.X, c.X)), y0 = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), y1 = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            if (x1 > t - 1.5f && x0 < t + 1.5f && y1 > .15f && y0 < 5.7f) { e.Add($"{m.M[k]} in the way of the train at x {t} (x {x0:0.0}..{x1:0.0}, y {y0:0.0}..{y1:0.0}, z {a.Z:0.0})"); return; }
        }
    }

    /// <summary>Follows every way at waist height and reports what it runs through.</summary>
    internal static void Hits(StationShape shape, Mesh m, List<string> e)
    {
        var w = new Walkways(shape); float ct = MathF.Cos(-w.ModelTurn), st = MathF.Sin(-w.ModelTurn);
        Vector3 Model(Vector3 p) { p -= w.ModelAt; return new Vector3(p.X * ct + p.Z * st, p.Y, -p.X * st + p.Z * ct); }
        var near = Enumerable.Range(0, m.Triangles).Where(k => shape.Sections.Count > 1 || MathF.Abs(m.V[k * 3].P.Z) < 40 + shape.Spec.Extra).ToArray();
        bool classic = Recipe.Get(shape.Template).Classic; float upTo = shape.Head != null ? shape.Spec.PlatformEnd : float.MaxValue; var ends = classic ? w.Ways.Where(q => MathF.Abs(q.A.Y - q.D.Y) > 0.6f).SelectMany(q => new[] { Model(q.A), Model(q.D) }).ToArray() : Array.Empty<Vector3>(); bool Rail(Vector3 p) => ends.Any(q => MathF.Abs(p.X - q.X) + MathF.Abs(p.Z - q.Z) < 0.8f);
        // along the curve, in pieces: in a long hall it is a metre away from the straight line between its ends
        static Vector3 On(Walkways.Way q, float t) { float r = 1 - t; return q.A * (r * r * r) + q.B * (3 * r * r * t) + q.C * (3 * r * t * t) + q.D * (t * t * t); }
        foreach (var (from, to) in w.Ways.SelectMany(q => { int n = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(q.A, q.D) / 12)); return Enumerable.Range(0, n).Select(i => (On(q, i / (float)n), On(q, (i + 1) / (float)n))); }))
        {
            Vector3 up = new(0, 1.0f, 0), a = Model(from) + up, d = Model(to) + up, v = d - a; Vector3 lo = Vector3.Min(a, d), hi = Vector3.Max(a, d);
            foreach (int k in near)
            {
                if (m.M[k] == Mat.Stainless || classic && m.M[k] == Mat.Paint1 && m.V[k * 3].P.Z < upTo && (shape.Head != null || a.Y - d.Y > 0.6f || d.Y - a.Y > 0.6f || Rail(m.V[k * 3].P))) continue;      // the handrail in the middle of a stair and its ends; gates and posts have other parts that would show
                if (shape.Plan.Classic && m.M[k] == Mat.Glass && (!shape.Inside || shape.Sections.Exists(c => !c.Elevated) && MathF.Abs(a.Y - d.Y) < 1f && a.Y > 6f)) continue;                    // grazes the corner of a lift; placed stations keep their ways
                Vector3 p = m.V[k * 3].P, r = m.V[k * 3 + 1].P, s = m.V[k * 3 + 2].P; if (MathF.Max(p.X, MathF.Max(r.X, s.X)) < lo.X - .1f || MathF.Min(p.X, MathF.Min(r.X, s.X)) > hi.X + .1f || MathF.Max(p.Z, MathF.Max(r.Z, s.Z)) < lo.Z - .1f || MathF.Min(p.Z, MathF.Min(r.Z, s.Z)) > hi.Z + .1f) continue;
                Vector3 e1 = r - p, e2 = s - p, h = Vector3.Cross(v, e2); float det = Vector3.Dot(e1, h); if (MathF.Abs(det) < 1e-7f) continue; float f = 1 / det; Vector3 o = a - p; float u = f * Vector3.Dot(o, h); if (u < 0 || u > 1) continue; Vector3 c = Vector3.Cross(o, e1); float x = f * Vector3.Dot(v, c); if (x < 0 || u + x > 1) continue; float t = f * Vector3.Dot(e2, c);
                if (t > 0 && t < 1) { var at = a + v * t; string where = ""; if (shape.Sections.Count > 1) foreach (var sec in shape.Sections) { var g = StationShape.ToMap(shape.Line, at); float z = 0, best = 1e9f; for (float t0 = sec.Spec.Z0; t0 <= sec.Spec.Z1; t0 += .1f) { float dd = Vector3.Distance(StationShape.ToMap(sec.Line, sec.Line.Map(new(0, 0, t0))), g); if (dd < best) { best = dd; z = t0; } } where += $" [hall at {sec.At}: z {z:0.0} of {sec.Spec.Z0:0.0}..{sec.Spec.Z1:0.0}, {best:0.0} away]"; } e.Add($"a way runs through {m.M[k]} at {at.X:0.0} {at.Y:0.0} {at.Z:0.0}{where}"); break; }
            }
        }
    }
}
