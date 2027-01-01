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

    /// <summary>How far along the upper line the lower one crosses.</summary>
    [ThreadStatic] static float t_HighAt; static float s_HighAt => t_HighAt > 0 ? t_HighAt : 140;

    /// <summary>The two as the tool makes them; null and why when it cannot be.</summary>
    public static StationShape Make(string look, string low, string high, float turn, float up, float extra, float lowRadius, float highRadius, float lowSlope, float highSlope, bool flip, bool back, out string note, out StationShape plain, Dress dress = null, float lowLength = 220)
    {
        note = ""; plain = null; var lp = LayoutCheck.Parse(low, lowLength / 2); float raise = float.Parse(Environment.GetEnvironmentVariable("RAISED") ?? "0", System.Globalization.CultureInfo.InvariantCulture); float t = turn * MathF.PI / 180, floor = -.4f - up - raise; var plan0 = LayoutCheck.Parse(high, 140); Posts posts = dress?.Posts; float wider = posts?.More ?? 0; bool outside = plan0.LeftSide || plan0.RightSide; float bridge = outside || up > Cross.RoomNeeds + .5f || !ModernStation.BridgeFits(lp, lp.RightSide ? 1 : -1, false) ? 0 : ModernStation.BridgeAt(.45f, false);
        var lowLine = Environment.GetEnvironmentVariable("SHORT") is string cut ? Line(lowLength / 2 + float.Parse(cut), 0, 500, lowLength / 2, lowRadius, lowSlope) : Line(lowLength, 0, 500, lowLength / 2, lowRadius, lowSlope); var line = Line(280, t, 500 + up, s_HighAt, highRadius, highSlope); StationShape Under(int side) => new StationShape(look, lowLine, side, false, plan: lp, gates: (-.4f, -.4f), bridge: raise > 0 ? 0 : bridge, shut: true, raised: raise > 0 ? Viaduct.Rows(new StationSpec { From = -lowLength / 2, To = lowLine.Count > 0 && Environment.GetEnvironmentVariable("SHORT") is string cut1 ? float.Parse(cut1) : lowLength / 2, Raised = true, Dress = new Dress { Posts = dress?.Posts } }).Select(_ => -raise - .4f).ToArray() : null, dress: dress == null ? null : new Dress { Doors = dress.Doors, Moving = dress.Moving, Posts = raise > 0 ? dress.Posts : null, Classic = dress.Classic });
        var first = Under(lp.RightSide ? 1 : -1); var taken = new Crossing.Footing(first); var its = new Survey(first.Line); var last = Crossing.Why.None; float most = 0; string lack = "no place"; /* a place chosen by the player, that much farther away than the nearest one */ float off = float.Parse(Environment.GetEnvironmentVariable("OFF") ?? "0"), firstFit = float.NaN;
        for (float d = 20; d <= 80; d += 2) foreach (int g in flip ? new[] { 1, -1 } : new[] { -1, 1 })
        {
            float at = g * d; var plan = plan0.Moved(at, extra); if (plan == null) continue; var probe = new Alignment(line, 140 + at); its.Locate(probe.Origin, out float x, out _, out _, 300); int side = MathF.Sign(x); if (!(side > 0 ? lp.RightSide : lp.LeftSide)) continue; var a = Under(side);
            bool Rails(Vector3 p) => its.Locate(p, out float u, out _, out float v, 300) && lp.Tracks.Any(q => MathF.Abs(u - a.Plan.At(q, v)) < 2.6f + wider); bool ends = Environment.GetEnvironmentVariable("HIGHEND") != null && ModernStation.HighEndFits(plan); float[] ground = Viaduct.Rows(new StationSpec { From = -140 - at, To = 140 - at, Extra = extra, Dress = new Dress { Posts = posts }, HighEnd = ends }).Select(z => plan.Platforms.Any(q => Rails(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q, posts), floor, z)))) || taken.Covers(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q, posts), floor, z))), Crossing.Beside + wider)) ? float.NaN : floor).ToArray(); StationShape b;
            StationShape Upper(Cross.Record c) => new StationShape(look, line, 1, back, plan: plan, floor: floor, ground: ground, inside: true, extra: extra, at: at, cross: c, dress: dress, highEnd: ends); try { b = Upper(null); } catch (ArgumentException) { continue; }
            last = Crossing.Look(b, a, s => ReferenceEquals(s, a) ? taken : new Crossing.Footing(s), out most); if (last != Crossing.Why.None) { lack = last + " " + most; continue; } var r = Cross.Between(b, a); if (off > 0 && r != null && (r.Mid != 0 || r.Door != 0)) { if (float.IsNaN(firstFit)) firstFit = d; if (d < firstFit + off) continue; } else if (r == null || r.Door == 0 && raise == 0) { lack = r == null ? "a platform is not reached" : "no way from the hall"; continue; }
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

    /// <summary>The same with one building round both tracks; null and why when there cannot be one.</summary>
    public static StationShape Wrapped(StationShape c, out string note)
    {
        note = ""; var lines = c.ToText().Split('\n'); int at = Array.FindIndex(lines, l => l.StartsWith("cross ")); lines[at] += " wrap clear"; StationShape r; try { r = StationShape.Parse(string.Join("\n", lines)); } catch (Exception e) { note = "no building round it: " + e.Message; return null; }
        if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || r.Cross.Around == null) throw new Exception("the building is lost in the record"); var o = r.Cross.Around; if (Environment.GetEnvironmentVariable("FAR") is string street && r.Cross.FarFor(float.Parse(street)) is Cross.Entry far) { lines[at] += FormattableString.Invariant($" far:{(far.Side > 0 ? "right" : "left")}:{far.Z:0.##}:{far.Street:0.##}:{far.Reach:0.##}"); r = StationShape.Parse(string.Join("\n", lines)); if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || r.Cross.Kept.Far == null) throw new Exception("the far hall is lost in the record"); }
        if (Environment.GetEnvironmentVariable("END") is string before) { if (!(r.Cross.EndFor(float.Parse(before)) is Cross.EndHall end)) { note = "no hall at the end"; return null; } lines[at] += FormattableString.Invariant($" end:{end.Street:0.##}:{end.Reach:0.##}"); r = StationShape.Parse(string.Join("\n", lines)); if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || r.Cross.Kept.Ending == null) throw new Exception("the hall at the end is lost in the record"); o = r.Cross.Around; }
        bool high2 = r.Cross.Lower.Raised != null; if (Environment.GetEnvironmentVariable("LOBBY") != null && (high2 || r.Cross.Kept.Far != null && r.Cross.Middle != null && !float.IsNaN(o.Eaves)))
        {
            float first = r.Cross.LobbyLeast, onStreet = r.Cross.Kept.Far?.Street ?? 0; string DOORS = Environment.GetEnvironmentVariable("DOORS"); int e = r.Cross.Towards; if (!float.IsNaN(first)) { string was = lines[at]; lines[at] += FormattableString.Invariant($" lobby:{first + e * (r.Name.Length % 2 + (at * 7 + (int)(MathF.Abs(first) * 10)) % 9):0.##}:{onStreet}:{(DOORS == "0" ? 0 : 3)}:{onStreet - .1f:0.##}:{(e > 0 && DOORS != "0" ? "2.5" : "0")}"); try { r = StationShape.Parse(string.Join("\n", lines)); if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || r.Cross.Kept.Lobby == null) throw new Exception("the lobby is lost in the record"); o = r.Cross.Around; note += "LOBBY "; } catch (ArgumentException x) { lines[at] = was; note += "[" + x.Message + "] "; } }
        }
        if (high2 && Environment.GetEnvironmentVariable("DOWN") != "0") { if (r.Cross.DownFor() is Cross.Descent d) { lines = r.ToText().Split('\n'); lines[at] += FormattableString.Invariant($" down:{d.At:0.##}:{(d.Side > 0 ? "on" : "back")}:{d.Steps}"); r = StationShape.Parse(string.Join("\n", lines)); if (r.ToText() != StationShape.Parse(r.ToText()).ToText() || !r.Cross.HasDown) throw new Exception("the stairs to the ground are lost in the record"); o = r.Cross.Around; note += $"DOWN {d.At:0.0} {d.Side} "; } else note += "[no stairs to the ground] "; }
        if (r.Dress != null && r.Dress.Shops && (high2 || r.Cross.Kept.Far != null)) { var shut = ModernStation.ShopBays(r.Spec).Where(b => r.Cross.Fills(b.Z0, b.Z1) || Enumerable.Range(0, 9).Any(i => Enumerable.Range(0, 5).Any(k => r.Cross.InFar(-12 + 3 * i, b.Z0 + (b.Z1 - b.Z0) * k / 4, 1f)))).Select(b => b.Number).ToList(); if (shut.Count > 0) { r.Dress.Closed.UnionWith(shut); r = StationShape.Parse(r.ToText()); } }
        note += $"building {o.X0:0.0} to {o.X1:0.0}, {o.Z0:0.0} to {o.Z1:0.0}, sill {o.Sill:0.0} lintel {o.Lintel:0.0} middle {o.Middle:0.0} ceiling {o.Ceiling:0.0}, near {o.Near}{string.Concat(o.Wings.Select(w => $" [{w.Edge(o.X0):0.0} {w.Edge(o.X1):0.0} {(w.Short ? "short" : w.Stairs ? "stairs" : "-")}]"))}{(r.Cross.Kept.Far is Cross.Entry fe ? $" far {fe.Z:0.0}" : "")}{(Environment.GetEnvironmentVariable("SHOW") != null ? string.Concat(r.Cross.Stairs.Select(t => $" <p{t.Platform} side {t.Side} x {t.X0:0.0} {t.X1:0.0}: {t.Z(0f):0.0} to {t.Z(t.Length):0.0}>")) : "")}, {(o.Joined ? $"hall {o.Hall0:0.0} to {o.Hall1:0.0}" : r.Cross.Door == null ? "no door" : $"way {o.Way0:0.0} to {o.Way1:0.0}, door {r.Cross.Door.In:0.0} {r.Cross.Door.Out:0.0} gap {r.Cross.Door.Gap0:0.0} {r.Cross.Door.Gap1:0.0}")}"; return r;
    }

    /// <summary>"crossroof": the great roof over the upper platforms, for many places of the crossing along them: nobody walks through a column or glass, and nothing of it stands in the openings of the stairs.</summary>
    public static void Roofs()
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture; var jobs = new List<(float At, float Turn, string Low, string High, float Up, int Kind)>(); int k = 0;
        foreach (float at in new[] { 20f, 23.6f, 28f, 33f, 40f, 52f, 75f, 140f, 210f, 236f, 248f, 256.4f, 262f }) foreach (float turn in new[] { 90f, 65f, -60f }) foreach (string high in new[] { "-2,2", "-6,6", "0" }) foreach (int kind in new[] { 0, 1, 2 }) { k++; jobs.Add((at, turn, k % 4 == 0 ? "-10,-6,6,10" : "-2,2", high, k % 2 == 0 ? 10f : 13f, kind)); }
        if (Environment.GetEnvironmentVariable("PART") is string part) jobs = jobs.Where((_, n) => n % 4 == int.Parse(part)).ToList(); var said = new string[jobs.Count]; int made = 0, stairs = 0;
        System.Threading.Tasks.Parallel.For(0, jobs.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 2 }, i =>
        {
            var j = jobs[i]; t_HighAt = j.At; Dress Of(bool roof) => new Dress { Roof = roof, Classic = j.Kind == 2 ? new ClassicForm { Bays = 7, Wings = true } : null }; StationShape c, plain; string name = FormattableString.Invariant($"{j.Low} under {j.High} at {j.At}, {j.Turn} deg, {j.Up} m, {(j.Kind == 2 ? "classic" : j.Kind == 1 ? "modern, one building" : "modern")}");
            try
            {
                c = Make(j.Kind == 2 ? "classic" : "modern", j.Low, j.High, j.Turn, j.Up, 0, 0, 0, 0, 0, i % 2 == 0, true, out string note, out _, Of(false)); if (c == null) return; if (j.Kind == 1 && Wrapped(c, out _) is StationShape one) c = one;
                plain = StationShape.Parse(c.ToText()); var lines = c.ToText().Split('\n').ToList(); int d = lines.FindIndex(l => l.StartsWith("dress")), x = lines.FindIndex(l => l.StartsWith("cross ") || l == "high end"); if (d < 0 || d > x) lines.Insert(x, "dress roof"); else lines[d] = "dress roof" + lines[d].Substring(5);
                c = StationShape.Parse(string.Join("\n", lines)); if (!c.Dress.Roof || c.Cross.Lower.Dress != null && c.Cross.Lower.Dress.Roof || c.ToText() != StationShape.Parse(c.ToText()).ToText()) throw new Exception("the roof is lost in the record, or the lower one has it");
            }
            catch (Exception e) { said[i] = $"FAIL {name}: {e.Message}"; return; }
            System.Threading.Interlocked.Increment(ref made); System.Threading.Interlocked.Add(ref stairs, c.Cross.Stairs.Count()); if (Environment.GetEnvironmentVariable("KEEP") is string keep) System.IO.File.WriteAllText(System.IO.Path.Combine(keep, FormattableString.Invariant($"{j.At}_{j.Turn}_{j.High}_{j.Kind}.txt")), c.ToText()); var bad = new List<string>();
            var without = new List<string>(); var with = new List<string>(); Mesh m0 = ModernStation.Build(plain, 0), m1 = ModernStation.Build(c, 0); LayoutCheck.Hits(plain, m0, without); LayoutCheck.Hits(c, m1, with); if (with.Count > without.Count) bad.Add($"{with.Count - without.Count} more ways through something, e.g. {with.First(w => !without.Contains(w))}");
            // what stands in an opening, from the floor to over the heads
            int In(Mesh m, out Vector3 where)
            {
                int n = 0; where = default; float y0 = c.Spec.PlatformTop + 0.15f, y1 = c.Spec.PlatformTop + 2.1f;
                foreach (int side in new[] { -1, 1 }) foreach (var (a, b) in c.Cross.Gaps(side))
                {
                    float back = side > 0 ? c.Plan.Platforms[^1].X1 : c.Plan.Platforms[0].X0, x0 = MathF.Min(back, back - side * 0.4f), x1 = MathF.Max(back, back - side * 0.4f);
                    for (int t = 0; t < m.Triangles; t++) { Vector3 p = m.V[t * 3].P, q = m.V[t * 3 + 1].P, r = m.V[t * 3 + 2].P, lo = Vector3.Min(p, Vector3.Min(q, r)), hi = Vector3.Max(p, Vector3.Max(q, r)); if (hi.X > x0 && lo.X < x1 && hi.Y > y0 && lo.Y < y1 && hi.Z > a + 0.1f && lo.Z < b - 0.1f) { n++; where = (p + q + r) / 3; } }
                }
                return n;
            }
            int was = In(m0, out _), now = In(m1, out Vector3 spot); if (now > was) bad.Add($"{now - was} more faces in the openings, near {spot.X:0.0} {spot.Y:0.0} {spot.Z:0.0}");
            said[i] = bad.Count == 0 ? null : $"FAIL {name}: {string.Join("; ", bad)}";
        });
        foreach (string t in said) if (t != null) Console.WriteLine(t); Console.WriteLine($"{made} of {jobs.Count} stations, {stairs} stairs, {said.Count(t => t != null)} wrong");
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
            var c = Make(Environment.GetEnvironmentVariable("CLASSIC") != null ? "classic" : i % 3 == 0 ? "modern-dark" : "modern", j.Low, j.High, j.Turn, j.Up, j.Extra, j.LowR, j.HighR, j.LowS, j.HighS, j.Flip, j.Back, out string note, out var plain, Environment.GetEnvironmentVariable("CLASSIC") is string bays ? new Dress { Classic = new ClassicForm { Bays = int.Parse(bays), Wings = i % 3 == 0, High = i % 2 == 0 }, Moving = i % 4 == 0 ? 1 : 0, Posts = LayoutCheck.Stand(i) } : i % 4 == 0 ? new Dress { Doors = true, Moving = i % 8 == 0 ? 1 : -1, Shops = true, Posts = LayoutCheck.Stand(i) } : LayoutCheck.Stand(i) is Posts stand ? new Dress { Posts = stand } : null); if (c == null) { text[at] = $"none {j.Name}: {note}"; return; } System.Threading.Interlocked.Increment(ref fits); if (c.Cross.Lower.Raised == null && (i % 5 < 3 && Environment.GetEnvironmentVariable("WRAP") == null) || c.Cross.Lower.Raised == null && Environment.GetEnvironmentVariable("GATES") != null) { c = WithGates(c, 1 + i % 4, i * 3, i % 2 == 0 ? -.4f : MathF.Max(-.9f, -ModernStation.GateLow(c.Cross.Lower.Spec.PlatformTop)), out string gates); note += gates; }
            if (Environment.GetEnvironmentVariable("WRAP") != null) { var round = Wrapped(c, out string wrapped); if (round == null) { text[at] = $"none {j.Name}: {note}, {wrapped}"; System.Threading.Interlocked.Decrement(ref fits); return; } c = round; note += ", " + wrapped; } bool all1 = c.Cross.Around != null; if (Environment.GetEnvironmentVariable("KEEP") is string keep) System.IO.File.WriteAllText(System.IO.Path.Combine(keep, $"Shape {j.Name.Split(':')[0]} {c.Name.Split(' ').Last()}.txt"), c.ToText());
            var again = StationShape.Parse(c.ToText()); if (again.Name != c.Name || again.ToText() != c.ToText()) e.Add("the record comes back different"); var w = new Walkways(c); var w2 = new Walkways(again); if (w2.Ways.Count != w.Ways.Count || w.Ways.Zip(w2.Ways).Any(p => Vector3.Distance(p.First.D, p.Second.D) > .001f)) e.Add("other ways after reading");
            var under = c.Cross.Lower; int stops = c.Plan.Stops + under.Plan.Stops; if (w.Stops.Count != stops) e.Add($"{w.Stops.Count} stops for {stops} tracks"); if (w.Waiting.Count != c.Plan.Platforms.Length + under.Plan.Platforms.Length) e.Add("waiting areas"); int ownGates = c.Cross.Entries.Count() + (c.Cross.Kept.Lobby is Cross.Lobby lb ? (lb.Opens(1) ? 1 : 0) + (lb.Opens(-1) ? 1 : 0) - (under.Raised != null ? 0 : 1) : 0) + (c.Cross.Kept.Ending != null ? 1 : 0); if (w.Squares.Count != (c.Back ? 2 : 1) + ownGates || w.Paths.Count != w.Squares.Count) e.Add("squares"); foreach (var stop in w.Stops) if (!w.Waiting.Any(a => MathF.Abs(a[0].Y - stop.P.Y) < 4f && Passage.Inside(a, stop.P, .1f))) e.Add("a stop outside the waiting areas");
            // everything is joined: by common nodes, or where two ways end in the same area
            var ends = new List<(int Node, Vector3 P)>(); foreach (var q in w.Ways) { ends.Add((q.From, q.A)); ends.Add((q.To, q.D)); } foreach (var g in ends.GroupBy(x => x.Node)) if (g.Any(x => Vector3.Distance(x.P, g.First().P) > .03f)) e.Add($"node {g.Key} is in two places, {g.Max(x => Vector3.Distance(x.P, g.First().P)):0.00} m");
            int count = ends.Max(x => x.Node) + 1, areas = w.Waiting.Count + w.Squares.Count; var on = Enumerable.Range(0, count + areas).ToArray(); int Root(int a) { while (on[a] != a) a = on[a]; return a; } foreach (var q in w.Ways) on[Root(q.From)] = Root(q.To);
            var all = w.Waiting.Concat(w.Squares).ToArray(); foreach (var g in ends.GroupBy(x => x.Node)) { if (g.Count() > 1) continue; bool any = false; for (int a = 0; a < areas; a++) { float y = all[a].OrderBy(v => Vector3.Distance(v, g.First().P)).First().Y; if (MathF.Abs(y - g.First().P.Y) < 1f && Passage.Inside(all[a], g.First().P, .05f)) { on[Root(g.Key)] = Root(count + a); any = true; } } if (!any) e.Add($"a way ends nowhere at {c.FromMap(w.ToMap(g.First().P))}"); }
            for (int a = 1; a < w.Squares.Count; a++) if (Root(count + w.Waiting.Count + a) != Root(count + w.Waiting.Count)) e.Add($"square {a} is not joined to the first");
            for (int a = 0; a < w.Waiting.Count; a++) if (Root(count + a) != Root(count + w.Waiting.Count)) e.Add($"platform area {a} is not joined to the square"); foreach (var a in w.Waiting) for (int m = 0; m < a.Length; m++) if (Vector3.Distance(a[m], a[(m + 1) % a.Length]) < .001f) e.Add("two equal corners of an area");
            // the paving: beside the lower platforms as well, never on them or on a track
            if (under.Raised != null && under.Dress?.Posts is Posts legs && !legs.None)
            {
                // what the game stands under the lower platforms
                var set = ModernStation.PostsOf(c); float[] rows = Viaduct.Rows(under.Spec); int want = 0, miss = 0; for (int r = 0; r < rows.Length; r++) if (!float.IsNaN(under.Raised[r])) foreach (Layout.Platform q in under.Plan.Platforms) { Vector3 p = StationShape.ToMap(under.Bent, under.Bent.Map(new Vector3(Crossing.ColumnX(q, legs), 0f, rows[r]))); want++; if (!set.Exists(o => (o.At.X - p.X) * (o.At.X - p.X) + (o.At.Z - p.Z) * (o.At.Z - p.Z) < 1f)) miss++; }
                if (want == 0 || miss > 0) e.Add($"{miss} of {want} columns under the lower platforms are missing");
            }
            { var strips = w.Frontage(c); if (strips.Count < (under.Raised != null ? 1 : 3)) e.Add($"{strips.Count} paved strips"); var up = new Survey(c.Line); var lo = new Survey(under.Line); foreach (var poly in strips) { if (poly.Any(p => !float.IsFinite(p.LengthSquared())) || Folded(poly)) e.Add($"invalid paving {strips.IndexOf(poly)} of {strips.Count}, {poly.Length} corners"); }
              foreach (var poly in strips.Skip(c.Back ? 2 : 1)) foreach (var p in poly) { var m = w.ToMap(p); if (lo.Locate(m, out float x, out _, out float z, 60) && (under.Plan.Platforms.Any(o => x > under.Plan.At(o.X0, z) + .3f && x < under.Plan.At(o.X1, z) - .3f) || under.Plan.Tracks.Any(q => MathF.Abs(x - under.Plan.At(q, z)) < 1.8f))) { e.Add("paving on the lower platforms"); if (show) Console.WriteLine($"strip {strips.IndexOf(poly)} of {strips.Count}, {poly.Length} corners, lower {x:0.0} {z:0.0}, here {c.FromMap(m):0.0}"); } if (up.Locate(m, out x, out _, out z, 60) && MathF.Abs(z) < Viaduct.End(c.Extra) && MathF.Abs(x) < Viaduct.HallX(c.Plan)) e.Add("paving in the hall"); } }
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
                    if (door != null && z > door.Gap0 - .5f && z < door.Gap1 + .5f || c.Cross.Entries.Any(g => g.Side == side && MathF.Abs(g.Z - z) < g.Half + .4f)) continue;
                    bool there = false; foreach (float up in new[] { 1.2f, 1.5f, 1.8f }) for (float o = -.45f; o <= (all1 ? .5f : .2f); o += .1f) there |= solid.ContainsKey(Cell(StationShape.ToMap(under.Line, under.Bent.Map(new Vector3(back + side * o, under.Spec.PlatformTop + up, z))))); if (there) run = 0; else if (++run > 2) { bare++; if (float.IsNaN(first)) first = z; }
                }
                if (bare > 0) e.Add($"{bare * .5f:0.0} m without glass behind platform {side}, from {first:0.0}");
            }
            // a roof over the lower platforms wherever an ordinary station has one, or a stair in its place
            {
                var tops = new HashSet<(int, int)>(); for (int n = 0; n < mesh.V.Count; n += 3) foreach (var p in Points(StationShape.ToMap(c.Line, mesh.V[n].P), StationShape.ToMap(c.Line, mesh.V[n + 1].P), StationShape.ToMap(c.Line, mesh.V[n + 2].P), .4f)) if (its.Locate(p, out _, out float y, out _) && y > 2.3f && y < (all1 ? 30f : 10f)) tops.Add(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)));
                int bare = 0; float where0 = 0; var gone = new List<string>(); for (float z = under.Spec.Z0 + 18; z < under.Spec.Z1 - 18; z += 1f) foreach (var o in under.Plan.Platforms) { var p = StationShape.ToMap(under.Line, under.Bent.Map(new Vector3(o.StairX, 0, z))); own.Locate(p, out float ax, out _, out _, 500f); if (all1 && c.Plan.Tracks.Any(t => MathF.Abs(t - ax) < Viaduct.DeckEdge)) continue; if (!tops.Contains(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)))) { bare++; where0 = z; gone.Add($"{Array.IndexOf(under.Plan.Platforms, o)}:{z:0}"); } }
                if (bare > 3 * under.Plan.Platforms.Length) e.Add($"{bare} m of the lower platforms without a roof, near {where0:0}" + (show ? " " + string.Join(" ", gone) : "")); else if (show && bare > 0) note += $", no roof at {string.Join(" ", gone)}";
            }
            if (hitLow > 0) e.Add($"{hitLow} points in the way of the lower trains, {what} {c.FromMap(where)}"); if (hitUp > 0) e.Add($"{hitUp} points in the way of the upper trains, {what} {c.FromMap(where)}");
            if ((c.Dress?.Moving ?? 0) != 0) BeltCheck.Run(c, mesh, e); else if (mesh.Belts.Count > 0) e.Add("escalators nobody asked for"); if (mesh.Belts.Count > 0) note += $", {mesh.Belts.Count} escalators"; var rails = mesh.Belts.SelectMany(b => b.Middle.Select(v => StationShape.ToMap(c.Line, v))).ToArray();      // people walk beside its rail, which is in the middle of the stair as on others
            bool Rail((Mat M, Vector3 P) h) => h.M is Mat.Rubber or Mat.Glass or Mat.Stainless && rails.Any(r => MathF.Abs(r.Y - h.P.Y) < 1.3f && new Vector2(r.X - h.P.X, r.Z - h.P.Z).Length() < .75f);
            bool Gated(Vector3 p) => under.Raised != null && c.Cross.Kept.Lobby != null && its.Locate(p, out float px, out _, out float pz, 60) && MathF.Abs(pz - c.Cross.WayThrough) < 1.2f && MathF.Abs(MathF.Abs(px - (c.Cross.Around.Near > 0 ? c.Cross.Around.X0 : c.Cross.Around.X1)) - 1.95f) < 1.6f || c.Cross.Entries.Any(g => its.Locate(p, out _, out _, out float z, 60) && MathF.Abs(z - g.Z) < .8f) || c.Cross.Kept.Ending != null && c.Cross.InEnd(p, 0f) && Vector3.Distance(p with { Y = 0 }, c.Cross.EndAt(ModernStation.EndRoom + 2.4f, 0f) with { Y = 0 }) < 2f;     // the lane between two gates is as narrow as in other stations
            bool BridgeRail((Mat M, Vector3 P) h, Vector3 p, Vector3 a) => (h.M == Mat.Stainless || c.Dress?.Classic != null && h.M == Mat.Paint1) && Aside(h.P - p, a) < .12f && c.Cross.Kept.Bridges.Any(o => its.Locate(p, out _, out _, out float z, 60) && ModernStation.BridgeStrip(under.Spec, o) is var t && z > t.A && z < t.C);      // in the middle of its stairs, as in other stations
            int inWay = 0, holes = 0; var seen = new Dictionary<string, int>(); for (int n = 0; n < w.Ways.Count; n++)
            {
                var q = w.Ways[n]; int s = 2 + (int)(Vector3.Distance(q.A, q.D) / .2f); Vector3 dir = q.D - q.A; dir.Y = 0; if (dir.Length() < .01f) continue; dir /= dir.Length(); var aside = new Vector3(-dir.Z, 0, dir.X);
                for (int u = 0; u <= s; u++)
                {
                    Vector3 p = w.ToMap(Vector3.Lerp(q.A, q.D, u / (float)s)), a = w.ToMap(aside) - w.ToMap(default); bool floor = false; for (float y = -.5f; y <= .45f; y += .1f) foreach (float o in new[] { 0f, .15f }) floor |= solid.ContainsKey(Cell(p + a * o + new Vector3(0, y, 0))); if (!floor && u > 0 && u < s && n >= old && !(its.Locate(p, out _, out float height, out _, 60) && height < .2f) /* that is the ground */) { holes++; stopAt = p; }
                    foreach (float o in new[] { -.28f, 0f, .28f }) for (float y = .62f; y < 1.9f; y += .2f) if (solid.TryGetValue(Cell(p + a * o + new Vector3(0, y, 0)), out var hit) && !((n < old || under.Bridge != 0) && (before.Contains(Cell(p + a * o + new Vector3(0, y, 0))) )) && Aside(hit.Item2 - p, a) < (n >= old && Gated(p) ? .3f : hit.Item1 == Mat.Stainless || hit.Item1 == Mat.Paint1 && c.Dress?.Classic != null ? .4f : .45f) && !Rail(hit) && !BridgeRail(hit, p, a)) { inWay++; string key = $"{hit.Item1} {Aside(hit.Item2 - p, a):0.00} m aside, {hit.Item2.Y - p.Y:0.00} up, way {n} {(show ? $"{q.A:0.0}-{q.D:0.0}" : "")} at {c.FromMap(hit.Item2):0.0} / {under.FromMap(hit.Item2):0.0}"; seen[key] = seen.GetValueOrDefault(key) + 1; }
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
