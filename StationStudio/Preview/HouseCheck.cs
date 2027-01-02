using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Stations whose first way in is from the street straight onto the platform: gates or a station house, with a footbridge where there are platforms to reach, alone or with further halls.</summary>
static class HouseCheck
{
    static readonly string Only = Environment.GetEnvironmentVariable("ONLY");
    enum Way { Gates, House, Hall }

    /// <summary>With AHEAD set the houses are buildings of a plugin of all sizes, see Ahead; when it names a look, of that look.</summary>
    static readonly string Own = Environment.GetEnvironmentVariable("AHEAD");
    static readonly Ahead[] s_Sizes = { new(9.3f, 7.2f, 1.7f), new(2f, 2f, 0f), new(24.5f, 20f, -7.2f), new(6.4f, 5.2f, 4.4f), new(40f, 12f, -11f), new(3.3f, 3f, .4f) };
    /// <summary>AHEAD=broad: far wider than the tracks are straight.</summary>
    static readonly Ahead[] s_Broad = { new(20f, 40f, 0f), new(18f, 60f, 12f), new(12f, 90f, -30f), new(25f, 110f, 0f), new(30f, 52f, 40f), new(20f, 170f, 45f), new(16f, 30f, -8f) };
    public static Ahead Size(int v) => Own == null ? null : Own == "broad" ? s_Broad[v % s_Broad.Length] : Recipe.Has(Own) && Recipe.Get(Own).House?.Measures is Ahead a ? a : s_Sizes[v % s_Sizes.Length];

    /// <summary>What a way in needs of the platforms, to each side.</summary>
    static (float Down, float Up) Needs(Way w, float bridge, float top, Ahead ahead) { if (w == Way.Hall) { float h = ModernStation.LeastSide(new StationSpec()); return (h, h); } float s = w == Way.House ? ModernStation.SideOf(ahead) : ModernStation.GateSide, b = MathF.Abs(bridge) + ModernStation.BridgeHalf + 1.6f; return (bridge < 0f ? MathF.Max(b, s) : s, bridge > 0f ? MathF.Max(b, s) : s); }

    /// <summary>halls: how many. Every plan with a platform beside the tracks, on every line, every look on the straight one.</summary>
    public static void Run(int halls, bool part2)
    {
        string[] names = { "straight", "R300", "R-300", "480 m" }; string[] plans = LayoutCheck.AllPlans.Append("0:right+").Append("0:left+").Append("0:both+").Append("0").Append("0:left").Append("-3.5,3.5").Append("-7,-3,3,7").Append("-2,2~0.6").Distinct().ToArray();
        var jobs = (from p in plans let q = LayoutCheck.Parse(p, 45) where q != null && (q.RightSide || q.LeftSide) from l in names from r in Recipe.All where LayoutCheck.Classic ? r.Classic : Own != null && Recipe.Has(Own) ? r.Id == Own : r.Id == Recipe.Usual || l == "straight" from k in new[] { 0, 1 } select (p, l, r, k)).Where((_, n) => n % 2 == (part2 ? 1 : 0)).ToList(); var text = new string[jobs.Count]; int bad = 0;
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
        {
            var (p, l, r, k) = jobs[i]; if (Only != null && !$"{p} {l} {r.Id} {k}".Contains(Only)) { text[i] = "none"; return; } int v = i * 2 + (part2 ? 1 : 0) + i / 7; ClassicForm form = LayoutCheck.Classic ? LayoutCheck.Form(v) : null; Ahead ahead = form != null ? form.Ahead : Size(v); var bz = LayoutCheck.Curves(l); float half = new Alignment(bz).Length / 2f; Layout plan = LayoutCheck.Parse(p, half); if (plan == null) { text[i] = "none"; return; }
            bool both = plan.RightSide && plan.LeftSide, under = LayoutCheck.Under; bool[] kinds = LayoutCheck.Kinds(v, plan); float top = under && Array.IndexOf(kinds, false) < 0 ? StationSpec.SubwayTop : StationSpec.UsualTop; if (form != null) top = form.Top; float low = -ModernStation.GateLow(top); float Street(int n) => n % 7 == 6 ? top + .15f : MathF.Max(low, new[] { -.2f, -1.2f, .3f, 0f, -.75f, .45f }[n % 6]);
            // the ways in: the first is gates or a house, the others take turns
            var ways = new Way[halls]; var front = new int[halls]; var back = new bool[halls]; var bridge = new float[halls]; for (int n = 0; n < halls; n++)
            {
                ways[n] = n == 0 ? k == 0 ? Way.House : (Way)(v / 2 % 2) : (Way)((v + n) % 3); front[n] = ways[n] == Way.Hall ? (v + n) % 2 == 0 ? 1 : -1 : both ? (v / 2 + n) % 2 == 0 ? 1 : -1 : plan.RightSide ? 1 : -1; back[n] = (both || ways[n] == Way.Hall) && (v + n) % 3 != 0;
            }
            // everybody has to reach every platform: a bridge at the first way in if nothing else does it, and now and then without need
            bool reach = plan.Platforms.All(q => Enumerable.Range(0, halls).Any(n => ways[n] == Way.Hall || !q.Island && ((q.Left >= 0 ? 1 : -1) == front[n] || back[n]))); for (int n = 0; n < halls; n++) if (ways[n] != Way.Hall && plan.Platforms.Length > 1 && (n == 0 && !reach || (v + n) % 4 == 1)) bridge[n] = (v / 3 + n) % 2 == 0 ? ModernStation.BridgeAt(top, false) : -ModernStation.BridgeAt(top, false);
            float Sum(Func<int, (float Down, float Up)> f) => Enumerable.Range(0, halls).Sum(n => f(n).Down + f(n).Up); (float Down, float Up) Need(int n) => Needs(ways[n], bridge[n], top, ahead); if (Sum(Need) > 2 * half - 2f) for (int n = halls - 1; n >= 0; n--) if (reach) bridge[n] = 0f; if (Sum(Need) > 2 * half - 2f) { text[i] = $"none {p} {l}: too short"; return; }
            float spare = (2 * half - Sum(Need)) / (halls + 1), z = -half; var at = new float[halls]; var cuts = new float[halls - 1]; int[] order = Enumerable.Range(0, halls).ToArray(); if (v % 2 == 0) Array.Reverse(order);
            for (int o = 0; o < halls; o++) { int n = order[o]; z += (halls == 1 ? v % 3 * .9f : 1f) * spare + Need(n).Down; at[n] = halls == 1 ? MathF.Round(z) : MathF.Floor(z * 10) / 10; z += Need(n).Up; if (o + 1 < halls) cuts[o] = MathF.Round((z + spare / 2) * 10) / 10; }
            var here = plan.Moved(at[0], 0f); if (here == null || at.Any(a => plan.Moved(a, 0f) == null)) { text[i] = $"none {p} {l}: tracks not beside each other"; return; }
            var others = Enumerable.Range(1, halls - 1).Select(n => new StationShape.Hall { At = at[n], Gate = ways[n] != Way.Hall, House = ways[n] == Way.House, Bridge = bridge[n], Front = front[n], Back = back[n], Depth = Walkways.FullDepth, Street = ways[n] == Way.Hall ? 0 : Street(v + n), StreetBack = ways[n] == Way.Hall ? 0 : Street(v / 2 + n) }).ToList();
            // as the tool does: off from the platform where that bends towards it
            if (form != null && ways.Contains(Way.House)) { float off = 0f; for (int n = 0; n < halls; n++) if (ways[n] == Way.House) { var own = new Alignment(bz, half + at[n]); Layout seen = plan.Moved(at[n], 0f); var s = new StationSpec { PlatformTop = top, Plan = seen, Look = r, Track = own, Length = own.Length, Gate = true, Ahead = ahead, Dress = new Dress { Classic = form } }; off = MathF.Max(off, form.Needs(own.With(seen), seen, front[n], ModernStation.GateAt(s))); } if (float.IsNaN(off)) { text[i] = $"none {p} {l}: bends too much"; return; } ahead = ahead.Set(off); }
            else if (ahead != null && ways.Contains(Way.House)) { float off = 0f; for (int n = 0; n < halls && off >= 0f; n++) if (ways[n] == Way.House) { var own = new Alignment(bz, half + at[n]); Layout seen = plan.Moved(at[n], 0f); var s = new StationSpec { PlatformTop = top, Plan = seen, Look = r, Track = own, Length = own.Length, Gate = true, Ahead = ahead }; off = MathF.Max(off, ahead.Needs(own.With(seen), seen, front[n], ModernStation.GateAt(s), ModernStation.AheadRoom(s))); if (float.IsNaN(off)) off = -1f; } if (!(off >= 0f)) { text[i] = $"none {p} {l}: bends too much for {ahead.Half * 2:0} m"; return; } ahead = ahead.Set(off); }
            float depth = Walkways.FullDepth; if (back[0] && v % 3 == 1) { var s = new StationSpec { PlatformTop = top, Plan = here, Look = r, House = ways[0] == Way.House, Ahead = ahead, Dress = new Dress { Classic = form } }; depth = MathF.Min(depth, MathF.Ceiling(MathF.Max(Walkways.LeastDepth, MathF.Max(Walkways.GateRoom(s, front[0], Street(v)), Walkways.GateRoom(s, -front[0], Street(v / 2)))) * 10) / 10); }
            var dress = LayoutCheck.Dressed ? new Dress { Doors = v % 3 != 1, Roof = bridge.All(q => q == 0f) && ModernStation.RoofWidth(here) <= ModernStation.WidestRoof && v % 5 != 2 } : null; if (form != null) { (dress ??= new Dress()).Classic = form; dress.Roof = bridge.All(q => q == 0f) && v % 5 != 2; } var e = new List<string>(); StationShape shape;
            try { shape = new StationShape(r.Id, bz, front[0], back[0], StationSpec.UsualFloor, here, depth, at: at[0], more: others, cuts: cuts, subway: kinds, dress: dress, bridge: bridge[0], gates: (Street(v), Street(v / 2)), house: ways[0] == Way.House, ahead: ahead); if (Environment.GetEnvironmentVariable("SAVE") is string keep) System.IO.File.WriteAllText(System.IO.Path.Combine(keep, $"{p} {l} {k}.txt".Replace(":", "_").Replace("~", "_")), shape.ToText()); } catch (ArgumentException x) { text[i] = $"FAIL {p} {l} {k}: {x.Message}"; System.Threading.Interlocked.Increment(ref bad); return; }
            var again = StationShape.Parse(shape.ToText()); if (again.Name != shape.Name || again.ToText() != shape.ToText() || again.Gates != shape.Gates || again.House != shape.House || (shape.Ahead == null ? again.Ahead != null : !shape.Ahead.Same(again.Ahead)) || again.Bridge != shape.Bridge || again.Sections.Count != shape.Sections.Count || again.Sections.Where((o, n) => o.House != shape.Sections[n].House || o.Bridge != shape.Sections[n].Bridge || o.Gate != shape.Sections[n].Gate).Any()) e.Add("the record reads back differently");
            float gap = 0, lane = 0, step = 0; string w = FreeCheck.Ways(shape, bz, ref gap, ref lane, ref step); if (w.Length > 0) e.Add(w); string has = "";
            for (int lod = 0; lod < 3; lod++)
            {
                var m = ModernStation.Build(shape, lod); has += (lod > 0 ? "/" : "") + m.Triangles; int flip = 0, tang = 0;
                for (int t = 0; t < m.Triangles; t++) { Vtx a = m.V[t * 3], b = m.V[t * 3 + 1], c = m.V[t * 3 + 2]; var n = Vector3.Cross(b.P - a.P, c.P - a.P); if (!(Vector3.Dot(n, a.N + b.N + c.N) >= -2e-4f) || !float.IsFinite(n.X + a.UV.X + b.UV.Y)) flip++; }
                var g = GameModel.From(m, r, lod); foreach (var q in g.Parts) foreach (var t in q.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) tang++;
                if (g.Parts.Count != GameMaterials.Usual + r.Own) e.Add($"LOD{lod} lacks materials: {g.Parts.Count}"); if (flip + tang > 0) e.Add($"LOD{lod}: {flip} flipped, {tang} tangents");
                if (lod == 0) { has += $" ({m.Lamps.Count} lamps)"; LayoutCheck.Hits(shape, m, e); if (l == "straight") LayoutCheck.Trains(shape.Plan, m, e); Ends(shape, m, e); if (shape.Ahead != null) has += Clear(shape, m, e); }
            }
            string what = string.Join(" ", Enumerable.Range(0, halls).Select(n => $"{ways[n]}{(back[n] ? "+" : "")}{(front[n] > 0 ? ">" : "<")}{(bridge[n] != 0 ? $" bridge {bridge[n]}" : "")} at {at[n]}"));
            text[i] = $"{(e.Count == 0 ? "ok  " : "FAIL")} {p} {l} {r.Id} {k}: {what}, {has} triangles{(e.Count > 0 ? " | " + string.Join("; ", e.Distinct().Take(8)) : "")}"; if (e.Count > 0) System.Threading.Interlocked.Increment(ref bad);
        });
        Console.WriteLine(text.Count(t => t.StartsWith("none")) + " not possible"); foreach (string t in text) if (t.StartsWith("FAIL") || t.Contains(" straight " + (Own != null && Recipe.Has(Own) ? Own : "modern") + " ") && !t.StartsWith("none")) Console.WriteLine(t); Console.WriteLine($"{jobs.Count - bad} of {jobs.Count} stations with gates ok");
    }

    /// <summary>The straight building and the platform behind it: apart everywhere, but not far. Measured on the finished model.</summary>
    static string Clear(StationShape shape, Mesh m, List<string> e)
    {
        string r = ""; foreach (var s in m.Things.Where(t => t.Name == ModernStation.AheadMark))
        {
            Alignment a = shape.Bent; Layout pl = shape.Plan; float near = 99f, far = 0f; Vector3 Flat(float x, float z) { var v = a.Map(new Vector3(x, 0f, z)); v.Y = 0f; return v; } Vector3 at = s.P; at.Y = 0f;
            foreach (int side in new[] { 1, -1 })
            {
                var o = side > 0 ? pl.Platforms[^1] : pl.Platforms[0]; float x = side > 0 ? o.X1 : o.X0; if (side > 0 ? !pl.RightSide : !pl.LeftSide) continue; var points = new List<Vector3>(); for (float z = a.Z0; z <= a.Z1; z += .5f) points.Add(Flat(x, z));
                var mid = points.MinBy(q => Vector3.Distance(q, at)); if (Vector3.Distance(mid, at) > 16f || Vector3.Dot(at - mid, s.D) < 0f || Vector3.Dot(s.D, mid - Flat(0f, 0f)) < 0f && points.Count > 0 && Vector3.Dot(s.D, Flat(side * 50f, 0f) - Flat(0f, 0f)) < 0f) continue;
                var along = new Vector3(-s.D.Z, 0f, s.D.X) * side; foreach (var q in points) { float v = Vector3.Dot(q - at, along), u = -Vector3.Dot(q - at, s.D); if (v < -shape.Ahead.Reach(side, -1) || v > shape.Ahead.Reach(side, 1)) continue; near = MathF.Min(near, u); far = MathF.Max(far, u); }
            }
            if (near > 90f) { e.Add("no platform behind the building"); continue; } if (near < .5f) e.Add($"the building is {near:0.00} m from the platform"); if (far > 17f) e.Add($"the platform is up to {far:0.0} m away"); r += $" [{shape.Ahead.Half * 2:0} m wide, off {shape.Ahead.Off:0.0}, platform {near:0.0} to {far:0.0} m behind]";
        }
        return r;
    }

    /// <summary>Nothing far under the ground or far above the wires and roofs.</summary>
    static void Ends(StationShape shape, Mesh m, List<string> e)
    {
        foreach (Vtx v in m.V) if (!(v.P.Y > -4f) || !(v.P.Y < (shape.Sections.Exists(o => o.Spec.Grand != null) ? 34f /* it stands over the tracks */ : shape.Dress?.Classic is ClassicForm big ? big.Grand ? 42f : 25f : 20f))) { e.Add($"a corner at height {v.P.Y:0.0}"); return; }
    }
}
