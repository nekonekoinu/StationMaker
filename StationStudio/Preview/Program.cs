using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

// "plugin <folder>...": can the game use them? With PLUGIN=<folder> their looks can be named like the program's own.
if (Environment.GetEnvironmentVariable("USE") is string use) ModernStation.ShownUse = int.Parse(use);
if (args[0] == "sample") { SampleModels.Run(args[1]); return; }     // "sample <folder>": the usual look as models for a plugin
if (args.Length > 1 && args[0] == "weigh")
{
    // how much a station in a city is to draw, near by and from far away
    foreach (string f in args.Skip(1)) { StationShape o = StationShape.Parse(File.ReadAllText(f)); for (int k = 0; k < 2; k++) { StationShape s = k == 0 ? o : Rising.Best((w, r) => new StationShape(o.Template, o.Track, o.Front, o.Back, o.Floor, o.Plan, o.Depth, o.Ground, true, o.Extra, dress: o.Dress, wells: w, rising: r), o.Extra, true, out _); var m = new[] { 0, 1, 2 }.Select(l => ModernStation.Build(s, l)).ToArray(); Console.WriteLine($"{Path.GetFileName(f)} {(k == 0 ? "as it is" : "built anew")}: {string.Join(" / ", m.Select(q => q.Triangles))} triangles, {m[0].Lamps.Count} lamps, {m[0].Belts.Count} belts; {string.Join(", ", m[0].M.GroupBy(q => q).OrderByDescending(q => q.Count()).Take(7).Select(q => q.Key + " " + q.Count()))}"); if (o.Extra == 0f || !o.Inside) break; } }
    return;
}
if (args.Length > 0 && args[0] == "rising")
{
    // which halls get escalators right up to the platforms, how high the track may be, and where their stairs are
    foreach (float extra in new[] { 0f, 7.5f, 15f, 30f, 52.5f }) foreach (float slope in new[] { 0f, .015f })
    {
        var line = FreeCheck.Drive(260, _ => 0, _ => slope); string row = ""; for (float h = 5f; h <= 20.01f; h += 1f) { StationShape s = Rising.Best((w, r) => new StationShape("modern", line, 1, true, -h, Layout.Double, inside: true, extra: extra, wells: w, rising: r), extra, true, out bool can); row += $" {h:0}:" + (can ? $"{s.Sections[0].Spec.Rising.Top:0.0}" : "-") + (s.Wells == null ? "" : "/" + string.Join(",", s.Wells.Select(w => w.ToString("0.00")))); }
        Console.WriteLine($"hall {15 + 2 * extra:0} m, slope {slope * 100:0.0}%:{row}");
    }
    return;
}
if (args[0] == "grounds") { GroundCheck.Run(args.Skip(1).ToArray()); return; }
if (args[0] == "undersides") { UndersideCheck.Run(); return; }
if (args[0] == "flicker") { FlickerCheck.Run(args.Skip(1).ToArray()); return; }
if (args[0] == "plugin") { Environment.ExitCode = PluginCheck.Run(args.Skip(1)); return; }
if (Environment.GetEnvironmentVariable("PLUGIN") is string plug) { var read = Plugin.Read(plug, own: plug.EndsWith("StationDisplayProto/looks")); foreach (string trouble in read.Troubles) Console.WriteLine(trouble); Recipe.Take(new[] { read }); }
if (args[0] == "lines") { LineCheck.Run(); LineCheck.Parting(); return; }
LayoutCheck.Towers = args.Contains("tower"); LayoutCheck.Malls = args.Contains("mall"); LayoutCheck.Shops = args.Contains("store"); ModernStation.ShowApart = Environment.GetEnvironmentVariable("STORE") == "1"; LayoutCheck.Classic = args.Contains("classic"); LayoutCheck.Under = args.Contains("subway"); LayoutCheck.Single = args.Contains("single"); LayoutCheck.Small = args.Contains("small") || args.Contains("bridge"); LayoutCheck.Bridged = args.Contains("bridge"); LayoutCheck.Road = args.Contains("road"); LayoutCheck.Dressed = args.Contains("dress"); LayoutCheck.Open = args.Contains("plaza"); LayoutCheck.Cutting = args.Contains("cut"); LayoutCheck.Moving = args.Contains("moving"); if (args[0] != "digest") ModernStation.StillSteps = true;
if (args[0] == "classicbake") { GameTextures.BakeClassic(args[1], args[2]); return; }     // "classicbake <folder of the drawings> <out-file>": the pictures of the classic building
// "bake": writes the material pictures for the game.  usage: bake <signs.raw> <out-file>
// The words are drawn in again when the mod starts; what is baked is for a computer without the fonts.
if (args[0] == "bake") { var sheet = SignArt.Sheet(File.ReadAllBytes(args[1])); SignArt.Atlas(sheet, "ja-JP", SignArt.FontsFor("ja-JP", "C:/Windows/Fonts")); var px = sheet.Px[..(2048 * 2048 * 3)]; GameTextures.Bake(args[2], px); return; }
// "layouts": stations of other shapes than the ordinary one: sound models, room for the trains, ways nobody bumps into something on
LayoutCheck.Housed = args.Contains("beside");
if (args[0] == "layouts") { LayoutCheck.Run(false, args.Contains("long"), args.Contains("aside"), args.Contains("three") ? 3 : args.Contains("two") ? 2 : 1, args.Contains("gate")); return; }     // "layouts long": with longer halls
// "elevated": the same for stations on elevated tracks
if (args[0] == "elevated") { LayoutCheck.Run(true, args.Contains("long"), args.Contains("aside"), args.Contains("three") ? 3 : args.Contains("two") ? 2 : 1, args.Contains("gate")); return; }     // "aside": the hall is not halfway
if (args[0] == "glare") { LampCheck.Run(); return; }
if (args[0] == "guest") { Console.WriteLine(GuestCheck.Run(args[1], args[2]) ? "all ok" : "FAILED"); return; }
if (args[0] == "heights") { CrossCheck.Heights(); return; }
if (args[0] == "hubs") { CrossRun.Hubs(); return; }
if (args[0] == "alike") { SpeedCheck.Alike(args[1]); return; }
if (args[0] == "locate") { SpeedCheck.Locate(args[1]); return; }
if (args[0] == "speed") { SpeedCheck.Run(args[1]); return; }
if (args[0] == "crossone") { CrossOne.Run(); return; }
if (args[0] == "crossroof") { CrossOne.Roofs(); return; }
if (args[0] == "grandcross") { GrandCross.Run(args); return; }
if (args[0] == "inbox")     // "inbox <record> x0 x1 y0 y1 z0 z1": what is in there, by its bounds, in the frame of the station
{
    var ib = StationShape.Parse(System.IO.File.ReadAllText(args[1])); var iv = args.Skip(2).Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); var im = ModernStation.Build(ib, 0); var seen = new HashSet<string>();
    for (int n = 0; n < im.V.Count; n += 3) { var q = Enumerable.Range(0, 3).Select(i => ib.FromMap(StationShape.ToMap(ib.Line, im.V[n + i].P))).ToArray(); if (q.Min(p => p.X) < iv[1] && q.Max(p => p.X) > iv[0] && q.Min(p => p.Y) < iv[3] && q.Max(p => p.Y) > iv[2] && q.Min(p => p.Z) < iv[5] && q.Max(p => p.Z) > iv[4]) seen.Add($"{im.M[n / 3]} {string.Join(" ", q.Select(p => $"{p:0.00}"))}"); }
    foreach (var o in ModernStation.PostsOf(ib)) Console.WriteLine($"post {ib.FromMap(o.At):0.00}");
    foreach (var x in seen.Take(400)) Console.WriteLine(x); return;
}
if (args[0] == "near")     // "near <record> x y z r": what of the station is there, by material, with its extent
{
    var ns = StationShape.Parse(System.IO.File.ReadAllText(args[1])); var nm = ModernStation.Build(ns, 0); var nv = args.Skip(2).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); for (int n = 0; n + 2 < nm.V.Count; n += 3) { var q = Enumerable.Range(0, 3).Select(k => nm.V[n + k].P).ToArray(); var c0 = (q[0] + q[1] + q[2]) / 3; if (System.Numerics.Vector3.Distance(c0, new(nv[0], nv[1], nv[2])) < nv[3]) Console.WriteLine($"{nm.M[n / 3]} {q[0]:0.0} {q[1]:0.0} {q[2]:0.0}"); } return;
}
if (args[0] == "down")     // "down <record> <new record>": with stairs from its lower platforms to the ground
{
    var ds = System.IO.File.ReadAllText(args[1]).Replace("\r", "").Split('\n'); int dc = Array.FindIndex(ds, x => x.StartsWith("cross ")); var dc0 = StationShape.Parse(string.Join("\n", ds)).Cross; dc0.DownFor(); var watch = System.Diagnostics.Stopwatch.StartNew(); var dd = dc0.DownFor(); Console.WriteLine($"{watch.Elapsed.TotalMilliseconds:0.0} ms"); Console.WriteLine(dd == null ? "no room" : $"at {dd.Value.At} {dd.Value.Side}"); if (dd != null) ds[dc] += FormattableString.Invariant($" down:{dd.Value.At:0.##}:{(dd.Value.Side > 0 ? "on" : "back")}:{dd.Value.Steps}"); var dn = StationShape.Parse(string.Join("\n", ds)); System.IO.File.WriteAllText(args[2], dn.ToText()); if (args.Length > 3) { var dw = new Walkways(dn); foreach (var q in dw.Ways.Skip(int.Parse(args[3]))) Console.WriteLine($"{q.From}-{q.To} {dn.FromMap(dw.ToMap(q.A)):0.0} {dn.FromMap(dw.ToMap(q.D)):0.0}"); } return;
}
if (args[0] == "lobby")     // "lobby <record> <new record>": the building of that crossing goes on up to the nearest shop it can reach
{
    var lb = StationShape.Parse(System.IO.File.ReadAllText(args[1])); var lc = lb.Cross; int le = lc.Towards; bool ra = lc.Lower.Raised != null; Console.WriteLine($"end {le}, at least {lc.LobbyLeast:0.0}, eaves {lc.Around.Eaves:0.00}");
    foreach (var y in ModernStation.ShopBays(lb.Spec).OrderBy(y => le * y.Z0)) { float near = le > 0 ? y.Z0 : y.Z1; Console.WriteLine($"bay {y.Number}: {y.Z0:0.0} to {y.Z1:0.0}{(lb.Dress.Closed.Contains(y.Number) ? " closed" : "")}"); if (le * near - .47f < le * lc.LobbyLeast) continue; float street = ra ? 0 : lc.Kept.Far.Value.Street, reach = ra ? 0 : 3; var ls = lb.ToText().Split('\n'); int at = Array.FindIndex(ls, x => x.StartsWith("cross ")); ls[at] += FormattableString.Invariant($" lobby:{near - le * .47f:0.##}:{street}:{reach}:{street}:{reach}"); lb.Dress.Closed.Clear(); foreach (var o in ModernStation.ShopBays(lb.Spec)) if (le * o.Z0 > -Viaduct.End(lb.Extra) && le * (o.Z0 + o.Z1) / 2 < le * near) lb.Dress.Closed.Add(o.Number); int d = Array.FindIndex(ls, x => x.StartsWith("dress ")); ls[d] = System.Text.RegularExpressions.Regex.Replace(ls[d], "shops[^ ]*", "shops" + string.Concat(lb.Dress.Closed.OrderBy(v => v).Select((v, i) => (i == 0 ? ":" : ",") + v))); System.IO.File.WriteAllText(args[2], string.Join("\n", ls)); Console.WriteLine(ls[d]); Console.WriteLine(ls[at]); StationShape.Parse(string.Join("\n", ls)); return; }
    return;
}
if (args[0] == "bridges") { CrossOne.Bridges(args[1]); return; }     // "bridges <folder>": where the footbridges of the recorded stations are, and where they would be now
if (args[0] == "areasof") { AreaCheck.Show(args[1]); return; }     // "areasof <record>": their corners
if (args[0] == "ears") { EarCheck.Run(args.Skip(1).ToArray()); return; }
if (args[0] == "areas") { Environment.ExitCode = AreaCheck.Run(args.Skip(1).ToArray()); return; }
if (args[0] == "seams") { Environment.ExitCode = SeamCheck.Run(args[1]); return; }
if (args[0] == "scatter") { ScatterCheck.Run(args[1]); return; }
if (args[0] == "posts") { PostCheck.Run(); return; }
if (args[0] == "walkways") { WayCheck.Run(); return; }
if (args[0] == "moved") { MovedCheck.Run(args[1]); return; }
if (args[0] == "slopes") { SlopeCheck.Run(); return; }
if (args[0] == "cross") { CrossRun.Run(); return; }
// "houses [two|three] [dress] [subway] [b]": gates and station houses as the first way in; b: the other half of the cases
if (args[0] == "houses") { HouseCheck.Run(args.Contains("three") ? 3 : args.Contains("two") ? 2 : 1, args.Contains("b")); return; }
if (args[0] == "heads") { LayoutCheck.Heads(args.Contains("two") ? 1 : 0); return; }     // "heads": stations at the end of the tracks
if (args[0] == "rows") { RowCheck.Run(args[1]); return; }
if (args[0] == "room") { RoomCheck.Show(args[1]); return; }     // "room <folder>": how near walls are to where people walk
if (args[0] == "survey") { SurveyCheck.Run(); return; }
if (args[0] == "narrow") { NarrowCheck.Run(args[1]); return; }
if (args[0] == "ease") { EaseCheck.Run(args.Skip(1).ToArray()); return; }
if (args[0] == "straight") { Environment.ExitCode = StraightCheck.Run(args.Contains("tell")); return; }
if (args[0] == "stops") { Environment.ExitCode = StopCheck.Run(args.Skip(1).ToArray()); return; }     // "stops <folder of records>...": trains that do not stop halfway
if (args[0] == "kinds") { Environment.ExitCode = KindCheck.Run(args.Skip(1).ToArray()); return; }
if (args[0] == "saves") { Environment.ExitCode = SaveCheck.Run(args[1], args[2], args.Skip(3).ToArray()); return; }     // "saves <folder of the game> <folder of records> <city.cok>..."
// "digest": fingerprints of ordinary stations (all but the signs) and of their ways, to see that a change of the program leaves them alone
// "faces <record> [lod]": the faces of one station as text, a line each, to see where two versions of the program differ
if (args[0] == "faces")
{
    var m = ModernStation.Build(StationShape.Parse(File.ReadAllText(args[1])).Spec, args.Length > 2 ? int.Parse(args[2]) : 0); var o = new System.Text.StringBuilder();
    for (int k = 0; k < m.Triangles; k++) { o.Append(m.M[k]); for (int j = k * 3; j < k * 3 + 3; j++) { var v = m.V[j]; o.Append(FormattableString.Invariant($" {v.P.X:0.000},{v.P.Y:0.000},{v.P.Z:0.000}/{v.UV.X:0.0000},{v.UV.Y:0.0000}")); } o.Append('\n'); }
    Console.Write(o); return;
}
// "piers [folder]": are the columns the game knows of inside the stone of a classic viaduct, and the letters in a record read as they were written?
if (args[0] == "hits")     // "hits <folder>...": what people would walk through in every recorded classic or crossing station, and which trains
{
    foreach (string t in args.Skip(1).SelectMany(d => Directory.GetFiles(d, "*.txt")).AsParallel().AsOrdered().WithDegreeOfParallelism(6).Select(f =>
    {
        StationShape shape; try { shape = StationShape.Parse(File.ReadAllText(f)); } catch (Exception x) { return Path.GetFileName(f) + " unread " + x.Message; } if (shape.Dress?.Classic == null && shape.Cross == null) return null; var e = new List<string>(); LayoutCheck.Hits(shape, ModernStation.Build(shape, 0), e);
        return Path.GetFileName(f) + ": " + (e.Count == 0 ? "ok" : e.Count + " " + string.Join("; ", e.Take(4)));
    })) if (t != null) Console.WriteLine(t); return;
}
if (args[0] == "piers")
{
    int bad = 0, done = 0; var two = new Layout(new[] { -2f, 2f }, true, true);
    foreach (int step in new[] { 10, 15, 20 }) foreach (int size in new[] { 0, 1, 2, 3 }) foreach (bool round in new[] { false, true }) foreach (float extra in new[] { 0f, 15f, 30f, 52.5f }) foreach (float len in new[] { 120f, 163f, 240f, 480f })
    {
        Posts kind; try { kind = new Posts(step, size, round); } catch { continue; }
        foreach (bool bare in new[] { false, true })
        {
            var s = new StationSpec { Length = len, Plan = two, Extra = extra, Bare = bare, Floor = -12f, Dress = new Dress { Posts = kind, Classic = ClassicForm.Parse("classic:7") } }; float[] rows = Viaduct.Rows(s), at = ModernStation.PierPlaces(s, rows); float half = ModernStation.PierThick(kind) / 2f, end = MathF.Max(.4f, kind.Along + .06f);
            for (int i = 0; i < rows.Length; i++) { float z = Math.Clamp(rows[i], s.Z0 + end, s.Last - end); done++; if (MathF.Abs(z - at[i]) + kind.Along > half + .001f) { if (bad++ < 12) Console.WriteLine($"step {step} size {size} round {round} extra {extra} length {len} bare {bare}: column at {z:0.00} ({kind.Along:0.00}), pier at {at[i]:0.00} ({half:0.00})"); } }
        }
    }
    Console.WriteLine($"{done} columns, {bad} outside the stone"); int read = 0, off = 0;
    for (int f = 0; f < 8; f++) foreach (float y in new[] { -19.9f, -4.2f, 0f, 3.1f }) { float back = StationSpec.Apart(StationSpec.With(y, (Footings)f), out Footings g); read++; if (MathF.Abs(back - y) > .001f || g != (Footings)f) { off++; Console.WriteLine($"{y} {(Footings)f} -> {back} {g}"); } }
    Console.WriteLine($"{read} heights with letters, {off} wrong"); return;
}
// "shapes <folder>": the fingerprint of the shape of each station on record, to see which ones a change of the program touches
if (args[0] == "shapes")
{
    bool body = Environment.GetEnvironmentVariable("BODY") != null;     /* only where everything is, not its pictures */ var files = Directory.GetFiles(args[1], "*.txt"); var told = new string[files.Length];
    System.Threading.Tasks.Parallel.For(0, files.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
    {
        var r = StationShape.Parse(File.ReadAllText(files[i])); told[i] = r.Name + (r.Works ? "" : " does not work"); if (!r.Works) return;
        for (int l = 0; l < 3; l++) { var m = ModernStation.Build(r.Spec, l); ulong h = 0; for (int k = 0; k < m.Triangles; k++) { ulong t = 14695981039346656037UL; for (int j = k * 3; j < k * 3 + 3; j++) { var v = m.V[j]; foreach (float f in new[] { v.P.X, v.P.Y, v.P.Z, v.N.X, v.N.Y, v.N.Z, body ? 0 : v.UV.X, body ? 0 : v.UV.Y, body && m.M[k].ToString() == "TrackWall" ? (float)Mat.Concrete : body && m.M[k] == Mat.Print ? 0 : (float)m.M[k] }) t = unchecked((t ^ (uint)BitConverter.SingleToInt32Bits(f == 0 ? 0 : f)) * 1099511628211UL); } h = unchecked(h + t); } told[i] += $" {m.Triangles}:{h:x16}"; }
    });
    foreach (string t in told) Console.WriteLine(t); return;
}
if (args[0] == "outline") { OutlineCheck.Run(args[1], args[2]); return; }
if (args[0] == "digest")
{
    var cases = new (string, StationSpec)[] { ("plain", new StationSpec()), ("low", new StationSpec { Floor = 7.2f }), ("curve", new StationSpec { Radius = 300, Slope = .015f }), ("left", new StationSpec { Radius = -200, Length = 90 }), ("S", new StationSpec { Track = FreeCheck.Example("S"), Length = 420 }), ("long", new StationSpec { Track = FreeCheck.Example("long"), Length = 480 }) };
    foreach (var (n, sp) in cases)
    {
        ulong H(IEnumerable<float> v) { ulong h = 14695981039346656037UL; foreach (float f in v) h = unchecked((h ^ (uint)BitConverter.SingleToInt32Bits(f == 0 ? 0 : f)) * 1099511628211UL); return h; }
        string t = n;
        for (int l = 0; l < 3; l++) { var m = ModernStation.Build(sp, l); t += $" {Enumerable.Range(0, m.Triangles).Where(k => m.M[k] != Mat.Sign).Aggregate(0UL, (z, k) => unchecked(z + Enumerable.Range(k * 3, 3).Select(i => H(new[] { m.V[i].P.X, m.V[i].P.Y, m.V[i].P.Z, m.V[i].N.X, m.V[i].N.Y, m.V[i].N.Z, m.V[i].UV.X, m.V[i].UV.Y, (float)m.M[k] })).Aggregate(0UL, (p, q) => unchecked(p * 31 + q)))):x16}/{m.Lamps.Aggregate(0UL, (z, q) => unchecked(z + H(new[] { q.P.X, q.P.Y, q.P.Z, q.Power }))):x16}"; }
        foreach (int front in new[] { 1, -1 }) { var w = new Walkways(sp, front, true); IEnumerable<float> F(Vector3 v) => new[] { v.X, v.Y, v.Z }; t += $" ways {H(w.Ways.SelectMany(q => F(q.A).Concat(F(q.B)).Concat(F(q.C)).Concat(F(q.D)).Append(q.From).Append(q.To)).Concat(w.Stops.Concat(w.Doors).SelectMany(q => F(q.P).Append(q.Heading))).Concat(w.Waiting.Concat(w.Squares).SelectMany(q => q.SelectMany(F))).Concat(w.Paths.SelectMany(q => F(q.A).Concat(F(q.D)))).Concat(F(w.Origin)).Concat(F(w.ModelAt))):x16}"; }
        Console.WriteLine(t);
    }
    return;
}
// "signs <signs.raw> <out-folder>": the atlas and a name plate in every language, as pictures; and how long drawing takes
if (args[0] == "signs")
{
    var names = new Dictionary<string, string> { ["ja-JP"] = "高輪ゲートウェイ駅", ["en-US"] = "King's Cross St. Pancras International", ["de-DE"] = "Köln Hauptbahnhof", ["ko-KR"] = "서울", ["ru-RU"] = "Екатеринбург", ["zh-HANS"] = "广州南站", ["fr-FR"] = "品川 / Paris" };
    foreach (string l in SignArt.Languages)
    {
        var t = Stopwatch.StartNew(); var f = SignArt.FontsFor(l, "C:/Windows/Fonts"); long t0 = t.ElapsedMilliseconds; var c = SignArt.Sheet(File.ReadAllBytes(args[1])); SignArt.Atlas(c, l, f); long t1 = t.ElapsedMilliseconds; var d = Dxt1.WithMips(c, out int mips); long t2 = t.ElapsedMilliseconds;
        var p = SignArt.Plate(names.GetValueOrDefault(l), l, f); var q = Dxt1.WithMips(p, out _); long t3 = t.ElapsedMilliseconds;
        void Save(string n, Canvas v) { var a = new byte[v.H * (v.W * 3 + 1)]; for (int y = 0; y < v.H; y++) Array.Copy(v.Px, y * v.W * 3, a, y * (v.W * 3 + 1) + 1, v.W * 3); Tracer.Png(Path.Combine(args[2], n + ".png"), v.W, v.H, a); }
        Save("atlas_" + l, c); Save("plate_" + l, p); foreach (string o in new[] { names.GetValueOrDefault(l), null }) Save("tablet_" + l + (o == null ? "_none" : ""), SignArt.Plate(o, l, SignArt.SerifsFor(l, "C:/Windows/Fonts"), true, SignArt.PlainFor(l, "C:/Windows/Fonts"))); Console.WriteLine($"{l}: {f.Count} fonts {t0} ms, words {t1 - t0} ms, DXT1 {t2 - t1} ms ({d.Length} bytes, {mips} mips), plate {t3 - t2} ms ({q.Length} bytes)");
    }
    return;
}
// "records <folder>": reads stations made by any version; each must keep its name, or saves lose the station.
// "look": the name differs here; fine if only a last digit 2 and 3 (or 7 and 8) are swapped below, as the game's own runtime rounds halves up
if (args[0] == "records")
{
    foreach (string file in Directory.GetFiles(args[1], "*.txt")) { var r = StationShape.Parse(File.ReadAllText(file)); Console.WriteLine($"{(r.Name == Path.GetFileNameWithoutExtension(file) ? "ok  " : "look")} {r.Name}: works {r.Works}, floor {r.Floor}"); string was = File.ReadAllText(file), now = r.ToText(); if (was != now) foreach (var (x, y) in was.Split('\n').Zip(now.Split('\n'))) if (x != y) Console.WriteLine($"   file {x}\n   here {y}"); }
    var made = StationShape.Parse(File.ReadAllText(Directory.GetFiles(args[1], "*.txt")[0])); var fresh = new StationShape("modern", made.Track, 1, true); var again = StationShape.Parse(fresh.ToText());
    Console.WriteLine($"{(again.Name == fresh.Name && again.Floor == fresh.Floor ? "ok  " : "FAIL")} a new station: floor {again.Floor}, {fresh.ToText().Split('\n')[0]}"); return;
}
// "freecheck": tests stations on free tracks (S-curves, changing radius, hills) and the limits
// "paths <folder>": where the paths to the street begin and end in the map, to compare with the game's log
if (args[0] == "paths")
{
    foreach (string file in Directory.GetFiles(args[1], "*.txt"))
    {
        StationShape r = StationShape.Parse(File.ReadAllText(file)); if (!r.Works) continue; var w = new Walkways(r); Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)}: at {w.Origin}, {r.Sections.Count} sections, back {r.Back}, elevated {r.Elevated}");
        for (int i = 0; i < w.Paths.Count; i++) Console.WriteLine($"  {i}{(i >= (r.Back ? 2 : 1) ? " further" : "")} {w.ToMap(w.Paths[i].A)} -> {w.ToMap(w.Paths[i].D)}{(w.Paths[i].Level ? " level" : "")}");
    }
    return;
}
// "ends <record>": how many ways lead into areas, to compare with the game's log; and those of the gates below
if (args[0] == "ends")
{
    StationShape r = StationShape.Parse(File.ReadAllText(args[1])); var w = new Walkways(r); var times = new Dictionary<int, int>(); foreach (var q in w.Ways) { times[q.From] = times.GetValueOrDefault(q.From) + 1; times[q.To] = times.GetValueOrDefault(q.To) + 1; }
    int into = 0; foreach (var q in w.Ways) { bool a = times[q.From] == 1, d = times[q.To] == 1; if (a || d) { into++; Console.WriteLine($"  {(a ? "from an area " + w.ToMap(q.A) : "")} {(d ? "into an area " + w.ToMap(q.D) : "")}"); } } Console.WriteLine($"{w.Ways.Count} ways, {into} lead into areas, {w.Squares.Count} squares, {w.Waiting.Count} places to wait"); return;
}
// "stopways <record> <height>": the ways next to each stop, and the nearest of those that never go higher than that in the map
if (args[0] == "stopways")
{
    var r = StationShape.Parse(File.ReadAllText(args[1])); var w = new Walkways(r); float top = float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture); float Off(System.Numerics.Vector3 p, Walkways.Way q) { float b = 1e9f; for (int i = 0; i <= 40; i++) { float t = i / 40f, s = 1 - t; b = MathF.Min(b, (s * s * s * q.A + 3 * s * s * t * q.B + 3 * s * t * t * q.C + t * t * t * q.D - p).Length()); } return b; }
    foreach (var s in w.Stops) { Console.WriteLine($"stop {w.ToMap(s.P)}"); foreach (var q in w.Ways.OrderBy(q => Off(s.P, q)).Take(3)) Console.WriteLine($"   {Off(s.P, q):0.0} m: {w.ToMap(q.A)} -> {w.ToMap(q.D)} ({q.From}-{q.To})"); var low = w.Ways.Where(q => MathF.Max(w.ToMap(q.A).Y, w.ToMap(q.D).Y) < top).OrderBy(q => Off(s.P, q)).First(); Console.WriteLine($"   below: {Off(s.P, low):0.0} m: {w.ToMap(low.A)} -> {w.ToMap(low.D)} ({low.From}-{low.To})"); }
    return;
}
if (args[0] == "ways")
{
    // a line for every record and for elevated stations of all plans: it must never change for a station that may be in a save
    string Sum(StationShape r) { if (!r.Works) return "decoration"; var w = new Walkways(r); var t = new System.Text.StringBuilder(); string F(System.Numerics.Vector3 v) => $"{v.X:0.0000} {v.Y:0.0000} {v.Z:0.0000};"; foreach (var q in w.Ways) t.Append(F(q.A)).Append(F(q.B)).Append(F(q.C)).Append(F(q.D)).Append(q.From).Append(' ').Append(q.To); foreach (var a in w.Waiting) foreach (var v in a) t.Append(F(v)); foreach (var a in w.Squares) foreach (var v in a) t.Append(F(v)); foreach (var q in w.Stops) t.Append(F(q.P)).Append(q.Heading.ToString("0.0000")); foreach (var q in w.Doors) t.Append(F(q.P)); t.Append(F(w.Origin)).Append(F(w.ModelAt)); return w.Ways.Count + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(t.ToString())))[..16]; }
    foreach (string file in Directory.GetFiles(args[1], "*.txt")) Console.WriteLine(Path.GetFileNameWithoutExtension(file) + " " + Sum(StationShape.Parse(File.ReadAllText(file))));
    foreach (string p in new[] { "-2,2", "-6,6", "-10,-6,6,10", "-10,-6,6,10:never", "-10,0,10", "-12,-2,2,12", "-8,-4,4,8~1.5" }) foreach (float f in new[] { -5f, -10f, -19.9f }) foreach (float r in new[] { 0f, 300f }) { var a = FreeCheck.Drive(200, _ => r == 0 ? 0 : 1 / r, _ => .01f); Console.WriteLine($"{p} {f} {r} " + Sum(new StationShape("modern", a, 1, true, f, LayoutCheck.Parse(p, new Alignment(a).Length / 2)))); }
    return;
}
if (args[0] == "annex") { AnnexView.Check(); return; }
if (args[0] == "pavingcheck") { FrontageCheck.Records(args[1]); return; }
if (args[0] == "pavingview") { FrontageCheck.Show(args[1], int.Parse(args[2]), int.Parse(args[3]), args.Contains("curve"), args.Contains("before")); return; }
if (args[0] == "courtcheck")
{
    int count = 0, failed = 0;
    void Check(string name, Forecourt f, Walkways w)
    {
        var errors = new List<string>();
        FreeCheck.CheckCourtAccess(f, w, errors);
        if (w.Floors.Any(FreeCheck.Crosses)) errors.Add("paving crosses itself");
        count++;
        if (errors.Count == 0) return;
        failed++;
        Console.WriteLine($"FAIL {name}: {string.Join(", ", errors)}");
    }
    foreach (Annex a in Annex.All.Where(a => a.What == Annex.Kind.Court))
        Check(a.Name, a.Yard(), a.Ways());
    foreach (int kind in Mall.Forecourts)
    foreach (int depth in Enumerable.Range(3, 4))
    foreach (int side in new[] { -1, 1 })
    foreach (bool left in new[] { true, false })
    foreach (var (low, high, path) in new[] { (0f, 0f, 0f), (2f, 2f, 2f), (8.4f, 0f, 3f), (0f, 8.4f, 0f), (6f, 6f, 6f) })
    {
        var yard = new Mall(kind, side, depth, left, low, high, path);
        var sample = new StationSpec { Mall = yard };
        var w = new Walkways(sample, sample.Front, sample.Back);
        Check($"{kind}/{depth}/{side}/{left}/{low}/{high}", new Forecourt(yard, sample, w), w);
    }
    if (args.Length > 1)
        foreach (string file in Directory.GetFiles(args[1], "*.txt"))
        {
            var shape = StationShape.Parse(File.ReadAllText(file));
            if (shape.Mall?.IsForecourt != true) continue;
            var w = new Walkways(shape);
            Check(shape.Name, new Forecourt(shape.Mall, shape.Spec, w), w);
        }
    Console.WriteLine($"Forecourts: {count} checked, {failed} failed.");
    Environment.ExitCode = failed == 0 ? 0 : 1;
    return;
}
if (args[0] == "annexview") { AnnexView.Show(args); return; }
if (args[0] == "freecheck") { FreeCheck.Run(); return; }
// "print": sums of the shown stations' models, to compare with the game's log
if (args[0] == "lamps")
{
    // what each lamp has above and below it: it must hang just under a ceiling and have a floor to light
    foreach (var (r, slope) in new[] { (0f, 0f), (300f, 0f), (300f, .015f), (-250f, 0f) })
    {
        var m = ModernStation.Build(new StationSpec { Radius = r, Slope = slope }); var rows = new List<(float up, float down, float power, bool room, Vector3 p)>();
        foreach (var l in m.Lamps)
        {
            float up = 99, down = 99;
            for (int t = 0; t < m.Triangles; t++)
            {
                Vector3 a = m.V[t * 3].P, b = m.V[t * 3 + 1].P, c = m.V[t * 3 + 2].P; float d = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z); if (MathF.Abs(d) < 1e-9f) continue;
                float u = ((l.P.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (l.P.Z - a.Z)) / d, v = ((b.X - a.X) * (l.P.Z - a.Z) - (l.P.X - a.X) * (b.Z - a.Z)) / d; if (u < 0 || v < 0 || u + v > 1) continue;
                float y = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y) - l.P.Y; if (y >= 0) up = MathF.Min(up, y); else down = MathF.Min(down, -y);
            }
            rows.Add((up, down, l.Power, l.Room, l.P));
        }
        Console.WriteLine($"R{r} slope {slope}: {rows.Count} lamps (480 m: {ModernStation.Build(new StationSpec { Radius = r, Slope = slope, Length = 480f }).Lamps.Count}), up {rows.Min(x => x.up):0.00}..{rows.Max(x => x.up):0.00}, down {rows.Min(x => x.down):0.00}..{rows.Max(x => x.down):0.00}");
        foreach (var x in rows.Where(x => x.up > 0.6f || x.down < 1.9f || x.down > 7f)) Console.WriteLine($"   odd: {x}");
    }
    return;
}
if (args[0] == "print")
{
    foreach (var (r, slope, top) in new[] { (0f, 0f, .45f), (300, 0, .45f), (300, .015f, .45f), (0, 0, 1.1f) }) Console.WriteLine(GameModel.From(ModernStation.Build(new StationSpec { Radius = r, PlatformTop = top, Slope = slope })).Fingerprint());
    return;
}
// "gamecheck": tests the conversion to game meshes (shared vertices, tangents, winding)
if (args[0] == "gamecheck")
{
    foreach (var (r, slope, top) in new[] { (0f, 0f, 1.1f), (300, 0, 1.1f), (300, .015f, 1.1f), (0, 0, .45f), (-150, .02f, 1.0f) }) for (int l = 0; l < 3; l++)
    {
        var src = ModernStation.Build(new StationSpec { Radius = r, PlatformTop = top, Slope = slope }, l); var t = Stopwatch.StartNew(); var g = GameModel.From(src); long ms = t.ElapsedMilliseconds; int badT = 0, flip = 0, orth = 0;
        foreach (var p in g.Parts)
        {
            for (int i = 0; i < p.P.Length; i++) { var v = p.T[i]; var x = new Vector3(v.X, v.Y, v.Z); if (!float.IsFinite(v.X + v.Y + v.Z + v.W + p.UV[i].X + p.N[i].X) || MathF.Abs(x.Length() - 1) > .01f) badT++; if (MathF.Abs(Vector3.Dot(x, p.N[i])) > .02f) orth++; }
            for (int i = 0; i < p.Index.Length; i += 3) { Vector3 a = p.P[p.Index[i]], b = p.P[p.Index[i + 1]], c = p.P[p.Index[i + 2]]; if (Vector3.Dot(Vector3.Cross(b - a, c - a), p.N[p.Index[i]] + p.N[p.Index[i + 1]] + p.N[p.Index[i + 2]]) < 0) flip++; }
        }
        Console.WriteLine($"R={r,5} slope {slope} top {top} LOD{l}: {g.Indices / 3} tris (was {src.Triangles}), {g.Vertices} vertices, area {g.Area:0} m2, bounds {g.Min} {g.Max}, bad tangents {badT}, not square {orth}, flipped {flip}, first part {GameMaterials.Groups[g.Parts[0].Group]}, {ms} ms | " + string.Join(" ", g.Parts.Select(p => GameMaterials.Groups[p.Group] + ":" + p.P.Length)));
    }
    var all = GameMaterials.Models.SelectMany(x => x).OrderBy(x => x); bool once = all.SequenceEqual(Enumerable.Range(0, GameMaterials.Usual)), fits = GameMaterials.Models.All(x => (x.Length + 1) * 3 <= GameMaterials.MaxPieces);
    Console.WriteLine($"every material in exactly one model: {once}; at most {GameMaterials.MaxPieces} pieces per model: {fits}; LEDs first: {GameMaterials.Models[0][0] == GameMaterials.Led}");
    return;
}
// "check": builds the station for many curves and slopes and looks for broken geometry
if (args[0] == "check")
{
    int bad = 0;
    foreach (float r in new[] { 0f, 3000, 1000, 500, 300, 200, 150, -150, -300, -1000 }) foreach (float sl in new[] { 0f, .015f, -.03f }) foreach (float len in new[] { 80f, 124, 220, 480 })
    {
        var s = new StationSpec { Radius = r, Slope = sl, Length = len }; var m = ModernStation.Build(s); var a = new Alignment(r, sl); int nan = 0, flip = 0; float gap = 0, lo = 1e9f, hi = -1e9f;
        for (int i = 0; i < m.Triangles; i++)
        {
            Vtx p = m.V[i * 3], q = m.V[i * 3 + 1], t = m.V[i * 3 + 2]; Vector3 c = Vector3.Cross(q.P - p.P, t.P - p.P); if (!float.IsFinite(c.X + c.Y + c.Z + p.N.X + p.UV.X)) nan++;
            if (Vector3.Dot(c, p.N + q.N + t.N) < 0) flip++;
            foreach (var v in new[] { p, q, t }) { lo = MathF.Min(lo, v.P.Y - sl * 0); hi = MathF.Max(hi, v.P.Y); }
            if (m.M[i] == Mat.Coping && r != 0)   // the platform edge must keep its distance from the track all along
                foreach (var v in new[] { (p.P + q.P) / 2, (q.P + t.P) / 2, (t.P + p.P) / 2 }) { float x = r - MathF.Sign(r) * MathF.Sqrt((v.X - r) * (v.X - r) + v.Z * v.Z), e = MathF.Abs(x); if (e < s.Edge) gap = MathF.Max(gap, s.Edge - e); }
        }
        bool fail = nan > 0 || flip > 0 || gap > .004f; if (fail) bad++;
        if (fail || (sl == 0 && len == 124)) Console.WriteLine($"{(fail ? "FAIL" : "ok  ")} R={r,5} slope={sl} L={len}: {m.Triangles} tris, nan {nan}, flipped {flip}, edge error {gap * 1000:0.0} mm");
    }
    foreach (float r in new[] { 0f, 300 }) Console.WriteLine($"R={r}: " + string.Join(", ", new[] { 0, 1, 2 }.Select(l => { var t = Stopwatch.StartNew(); int n = ModernStation.Build(new StationSpec { Radius = r }, l).Triangles; return $"LOD{l} {n} tris {t.ElapsedMilliseconds} ms"; })));
    Console.WriteLine(bad == 0 ? "all 120 shapes ok" : bad + " shapes failed"); return;
}
// "walls <record>": large upright faces between ground and platforms of an elevated station, by place and material; and its sums as in the game's log
if (args[0] == "walls")
{
    var shape = StationShape.Parse(File.ReadAllText(args[1])); var sp = shape.Spec; Console.WriteLine($"{shape.Name}: straight {sp.Line.Straight}, step {sp.Line.Step}, ground {string.Join(" ", shape.Ground)}");
    for (int l = 0; l < 3; l++)
    {
        var m = ModernStation.Build(sp, l); Console.WriteLine($"LOD{l} {m.Triangles}: " + GameModel.From(m).Fingerprint());
        var sum = new SortedDictionary<string, float>();
        for (int i = 0; i < m.Triangles; i++)
        {
            Vector3 p = m.V[i * 3].P, q = m.V[i * 3 + 1].P, t = m.V[i * 3 + 2].P, n = Vector3.Cross(q - p, t - p); float area = n.Length() / 2; if (area < 0.5f) continue; n = Vector3.Normalize(n); if (MathF.Abs(n.X) < .9f) continue;
            float lo = MathF.Min(p.Y, MathF.Min(q.Y, t.Y)), hi = MathF.Max(p.Y, MathF.Max(q.Y, t.Y)); Vector3 c = (p + q + t) / 3; if (hi > 0f || hi - lo < 1.5f) continue;
            string k = $"{m.M[i],-10} x {MathF.Round(c.X * 2) / 2,6:0.0} z {MathF.Round(c.Z / 10) * 10,5:0}"; sum[k] = sum.GetValueOrDefault(k) + area;
        }
        // where the game would hang its concrete base: edges at height 0 that belong to one upright or level face only
        var edges = new Dictionary<(Vector3, Vector3), int>(); Vector3 R(Vector3 v) => new Vector3(MathF.Round(v.X, 2), MathF.Round(v.Y, 2), MathF.Round(v.Z, 2));
        for (int i = 0; i < m.Triangles; i++) for (int j = 0; j < 3; j++) { Vector3 u = R(m.V[i * 3 + j].P), w = R(m.V[i * 3 + (j + 1) % 3].P); if (MathF.Abs(u.Y) > .011f || MathF.Abs(w.Y) > .011f || (u - w).Length() < 1f) continue; var e = edges.ContainsKey((w, u)) ? (w, u) : (u, w); edges[e] = edges.GetValueOrDefault(e) + 1; }
        foreach (var e in edges.OrderBy(e => e.Key.Item1.Z)) if (MathF.Abs(e.Key.Item1.Z) < 14f) Console.WriteLine($"   edge at the track's height: {e.Key.Item1} - {e.Key.Item2}, {e.Value} faces");
        foreach (var k in sum) Console.WriteLine($"   {k.Key}  {k.Value:0.0} m2");
    }
    return;
}
// usage: out-folder width spp radius view[,view...] [lod]
string dir = args[0]; int W = int.Parse(args[1]), spp = int.Parse(args[2]); float radius = float.Parse(args[3]); var want = args[4].Split(',');
var spec = new StationSpec { Radius = radius, PlatformTop = args.Length > 6 ? float.Parse(args[6]) : 0.45f }; if (args.Length > 7 && args[7] != "-") { spec.Track = FreeCheck.Example(args[7]); if (args[7] != "S") spec.Length = spec.Track.Length; } if (Environment.GetEnvironmentVariable("LEN") is string ln) spec.Length = float.Parse(ln); var al = spec.Line; var sw = Stopwatch.StartNew();
if (args.Length > 10) spec.Plan = LayoutCheck.Parse(args[10], spec.Track != null ? spec.Track.Length / 2 : spec.Length / 2); if (args.Length > 11) spec.Look = Recipe.Get(args[11]); if (args.Length > 12) { spec.Floor = float.Parse(args[12]); spec.Length = MathF.Max(spec.Length, 80); } spec.Inside = args.Length > 13 && args[13] == "inside"; if (args.Length > 14) spec.Extra = float.Parse(args[14]); if (spec.Inside && Environment.GetEnvironmentVariable("WELLS") != null) spec.Wells = Well.Further(spec.Extra);
if (Environment.GetEnvironmentVariable("DRESS") is string dr) spec.Dress = Dress.Parse(dr); int tower = int.Parse(Environment.GetEnvironmentVariable("TOWER") ?? "0"); spec.Tower = tower; spec.TowerApart = Environment.GetEnvironmentVariable("TOWERAPART") == "1"; Mall mall = Environment.GetEnvironmentVariable("MALL") is string q0 ? new Mall(int.Parse(q0.Split(':')[0]), int.Parse(q0.Split(':')[1]), int.Parse(q0.Split(':')[2]), q0.EndsWith(":left"), q0.Split(':').Skip(3).Where(x => x != "left").Select(float.Parse).FirstOrDefault(), q0.Split(':').Skip(3).Where(x => x != "left").Select(float.Parse).FirstOrDefault()) : null; if (ModernStation.ShowApart && mall != null) mall = new Mall(mall.Storeys, mall.Side, mall.Deep, apart: true); spec.Mall = mall;     // storeys of the building over it
if (args.Length > 15)
{
    // 16th: the hall is so many metres nearer to the end, and the ground comes up to the tracks at the start
    float aside = float.Parse(args[15]); spec.Track = al = new Alignment(new[] { new Vector3(0, 0, 0), new Vector3(0, 0, spec.Length / 3), new Vector3(0, 0, spec.Length * 2 / 3), new Vector3(0, 0, spec.Length) }, spec.Length / 2 + aside);
    float up = -spec.Floor - .4f; Surroundings.Slope = z => Math.Clamp((-z - 13f) / (-al.Z0 - 25f), 0, 1) * up;
    float[] rows = Viaduct.Rows(al.Z0, al.Z1, spec.Extra, spec.Dress.Posts); spec.Ground = rows.Select(z => spec.Floor + Surroundings.Slope(z)).ToArray();
}
StationShape several = null, lower = null; Func<float, float> hill = null;
if (args.Length > 16 && args[16].StartsWith("head"))
{
    // 17th: "head:length:street": a terminus
    var q = args[16].Split(':'); float len = float.Parse(q[1]), street = float.Parse(q[2]), at = len / 2 - ModernStation.HeadAt; var line = FreeCheck.Drive((int)len, _ => 0, _ => 0); var pl = LayoutCheck.Parse(args[10], new Alignment(line).Length / 2).Moved(at, 0, false);
    several = new StationShape(spec.Look.Id, line, 1, false, spec.Floor, pl, at: at, head: street, tower: tower, mall: mall, dress: spec.Dress); spec = several.Spec; al = several.Line; Surroundings.Head = street;
}
else if (args.Length > 16 && args[16].StartsWith("slope"))
{
    // 17th: "slope:ground:how deep:length:Kind@place,Kind@place...:bridge:extra": see SlopeCheck; the first way in is on the ground
    var q = args[16].Split(':'); float len = float.Parse(q[3]); var line = FreeCheck.Drive((int)len, _ => 0, _ => 0); float half = new Alignment(line).Length / 2; var pl = LayoutCheck.Parse(args[10], half); var depth = SlopeCheck.Ground(int.Parse(q[1]), half, float.Parse(q[2]));
    var ways = q[4].Split(',').Select((w, i) => (Enum.Parse<SlopeCheck.Way>(w.Split('@')[0]), float.Parse(w.Split('@')[1]), i % 2 == 0 && pl.RightSide || !pl.LeftSide ? 1 : -1, pl.RightSide && pl.LeftSide)).ToArray();
    several = SlopeCheck.Make(spec.Look.Id, line, pl, depth, ways, q.Length > 5 ? float.Parse(q[5]) * ModernStation.BridgeAt(.45f, false) : 0, true, q.Length > 6 ? float.Parse(q[6]) : 0, spec.Dress, out string said, tower); Console.WriteLine(said + " " + string.Join(" | ", several.ToText().Split('\n').Where(t => t.StartsWith("bare") || t.StartsWith("walls") || t.StartsWith("hall") || t.StartsWith("gate") || t.StartsWith("cuts"))));
    spec = several.Spec; al = several.Line; hill = z => depth(z + several.At);
}
else if (args.Length > 16 && args[16].StartsWith("one"))
{
    // 17th: "one:height:degrees:lower tracks:lower radius:upper radius:extra": one station on two tracks, see CrossOne
    var q = args[16].Split(':'); float N(int n) => q.Length > n ? float.Parse(q[n]) : 0; several = CrossOne.Make(spec.Look.Id, q[3], args[10], N(2), N(1), N(6), N(4), N(5), 0, 0, false, true, out string said, out _, spec.Dress); Console.WriteLine(said); if (several == null) return; if (Environment.GetEnvironmentVariable("OWN") is string own1) { several = CrossOne.WithGates(several, int.Parse(own1.Split(',')[0]), int.Parse(own1.Split(',')[1]), -.4f, out string gated); Console.WriteLine(gated); } if (Environment.GetEnvironmentVariable("WRAP") != null) { var round = CrossOne.Wrapped(several, out string wrapped); Console.WriteLine(wrapped); several = round ?? several; } spec = several.Spec; al = several.Line; lower = several.Cross.Lower;
}
else if (args.Length > 16 && args[16].StartsWith("cross"))
{
    // 17th: "cross:height:degrees:aside:lower tracks": an elevated station over one on the ground, joined by a covered way
    var q = args[16].Split(':'); float up = float.Parse(q[1]), turn = float.Parse(q[2]) * MathF.PI / 180, at = float.Parse(q[3]); List<Vector3> Way(float len, float a) { var d = new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * len; var p = -d / 2; return new() { p, p + d / 3, p + d * 2 / 3, p + d }; }
    bool hub = q.Length > 7; if (hub) lower = new StationShape(spec.Look.Id, Way(200, turn).Select(p => p - new Vector3(0, up, 0)).ToList(), 1, true, plan: LayoutCheck.Parse(q[4], 100), depth: 8, gates: (0, 0)); else
    lower = new StationShape(spec.Look.Id, Way(220, turn).Select(p => p - new Vector3(0, up, 0)).ToList(), q.Length > 5 ? int.Parse(q[5]) : 1, true, plan: LayoutCheck.Parse(q[4], 110).Moved(q.Length > 6 ? float.Parse(q[6]) : 60, 0), at: q.Length > 6 ? float.Parse(q[6]) : 60, floor: 8.4f);
    var line = Way(260, 0); var pl = LayoutCheck.Parse(args[10], 130).Moved(at, 0); var probe = new Alignment(line, 130 + at); var foot = new Crossing.Footing(lower); var rows = Viaduct.Rows(-130 - at, 130 - at, 0).Select(z => pl.Platforms.Any(o => foot.Covers(StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(o), -up, z))), Crossing.Beside)) ? float.NaN : -up).ToArray();
    StationShape Upper(Vector3[][] l) { StationShape Make(Hub h) => new StationShape(spec.Look.Id, line, 1, true, -up, pl, ground: rows, inside: true, at: at, links: l, hub: h); var plain = Make(null); if (l == null || !hub) return plain; var h = Hub.Between(plain, lower, new Crossing.Footing(lower)); Console.WriteLine("hub: " + (h?.ToText() ?? "none")); return h == null ? plain : Make(h); } several = Upper(null); var wb = new Walkways(several); var wa = new Walkways(lower);
    Console.WriteLine("crossing: " + Crossing.Look(several, lower, x => new Crossing.Footing(x), out float more) + " " + more); if (hub) foot = new Crossing.Footing(lower, 3f - up); var own0 = new Crossing.Footing(several, hub ? 3f - up : float.MaxValue);
    foreach (var way in (from f in wb.Squares from t in wa.Squares let a = Array.ConvertAll(f, wb.ToMap) let b = Array.ConvertAll(t, wa.ToMap) from w in Passage.Ways(a, b) let laid = Passage.Lay(w, a, b, _ => -up) where laid != null select (laid, a, b)).OrderBy(x => x.laid.Zip(x.laid.Skip(1), Vector3.Distance).Sum()))
        if (Passage.Places(way.laid, way.a, way.b).All(p => !foot.Covers(p, .2f) && !own0.Covers(p, .2f))) { several = Upper(new[] { way.laid }); Console.WriteLine($"way of {way.laid.Length} points"); break; }
    spec = several.Spec; al = several.Line;
}
else if (args.Length > 16)
{
    // 17th: "at:length:second at:second floor[:back]" (floor 99: gates, with the ground at -0.9), a straight station with two halls; the ground slopes when their floors differ
    var q = args[16].Split(':'); float a1 = float.Parse(q[0]), len = float.Parse(q[1]), a2 = float.Parse(q[2]), f2 = float.Parse(q[3]), a0 = -len / 2, a9 = len / 2; bool high = spec.Floor < 0; var line = FreeCheck.Drive((int)len, _ => 0, _ => 0);
    float Need(float f) => f == 99 ? ModernStation.GateSide : f > 0 ? ModernStation.LeastSide(spec) : spec.Inside ? Viaduct.End(spec.Extra) + 3 : new Viaduct(new StationSpec { Floor = f, Plan = spec.Plan, Extra = spec.Extra }).Needs + 1;
    float cut = MathF.Round((a1 + a2) / 2 + (Need(spec.Floor) - Need(f2)) / 2 * MathF.Sign(a2 - a1)); var pl = LayoutCheck.Parse(args[10], new Alignment(line).Length / 2).Moved(a1, spec.Extra);
    if (high && f2 > 0) Surroundings.Slope = z => Math.Clamp((z * MathF.Sign(a2 - a1) - 13f) / (MathF.Abs(a2 - a1) - 40f), 0, 1) * (-spec.Floor - .4f);
    several = new StationShape(spec.Look.Id, line, 1, q.Length > 4, spec.Floor, pl, Walkways.FullDepth, null, spec.Inside, spec.Extra, a1, new List<StationShape.Hall> { new() { At = a2, Front = 1, Back = q.Length > 4, Floor = f2 == 99 ? 8.4f : f2, Gate = f2 == 99, Street = -.9f, StreetBack = -.9f } }, new[] { cut });
    if (high) { var rows = Viaduct.Rows(several.Spec.Z0, several.Spec.Z1, spec.Extra).Select(z => spec.Floor + Surroundings.Slope(z)).ToArray(); several = new StationShape(spec.Look.Id, line, 1, q.Length > 4, spec.Floor, pl, Walkways.FullDepth, rows, spec.Inside, spec.Extra, a1, new List<StationShape.Hall> { new() { At = a2, Front = 1, Back = q.Length > 4, Floor = f2 == 99 ? 8.4f : f2, Gate = f2 == 99, Street = -.9f, StreetBack = -.9f } }, new[] { cut }); }
    spec = new StationSpec { Track = al = several.Line, Length = al.Length, Floor = spec.Floor, Plan = pl, Look = spec.Look, Inside = spec.Inside, Extra = spec.Extra, Ground = spec.Ground }; Console.WriteLine($"cut {cut}, sections {string.Join(" ", several.Sections.Select(o => $"{o.Spec.Z0:0.0}..{o.Spec.Z1:0.0}"))}");
}
if (Environment.GetEnvironmentVariable("SHAPE") is string record) { several = StationShape.Parse(File.ReadAllText(record)); if (Environment.GetEnvironmentVariable("WELLS") != null) { StationShape o = several; several = Rising.Best((w, r) => new StationShape(o.Template, o.Track, o.Front, o.Back, o.Floor, o.Plan, o.Depth, o.Ground, true, o.Extra, dress: o.Dress, wells: w, rising: r), o.Extra, Environment.GetEnvironmentVariable("STILL") == null, out _); } spec = several.Spec; if (args.Length > 11 && args[11] != "-") spec.Look = Recipe.Get(args[11]); al = several.Line; if (Environment.GetEnvironmentVariable("HILL") is string of) { var q = of.Split(':'); var depth = SlopeCheck.Ground(int.Parse(q[0]), new Alignment(several.Track).Length / 2, float.Parse(q[1])); hill = z => depth(z + several.At); } }      // a station as it is in a city; "HILL=kind:how deep": the ground of SlopeCheck
if (Environment.GetEnvironmentVariable("SAVE") is string keep) { File.WriteAllText(keep, several.ToText()); return; }     // the record of what would be drawn
if (Environment.GetEnvironmentVariable("SHOWN") is string sh) ModernStation.Shown = int.Parse(sh);
int lod = args.Length > 5 ? int.Parse(args[5]) : 0; if (Environment.GetEnvironmentVariable("ROAD") is string rd) { var q = rd.Split(':').Select(float.Parse).ToArray(); spec.Over = new Over(spec.Floor - q[0], q[1], q[2], q.Length > 3 ? q[3] : 0f, q.Length > 4 ? q[4] : 0f); } if (Environment.GetEnvironmentVariable("CUT") is string ct)
{
    // "front:back:lean:waves": a cutting, the ground so high beside it, leaning along it and uneven
    var q = ct.Split(':').Select(float.Parse).ToArray(); float back = q.Length > 1 ? q[1] : q[0], lean = q.Length > 2 ? q[2] : 0, wave = q.Length > 3 ? q[3] : 0; float[] Bank(float y) => Enumerable.Range(0, Cut.Count(spec.Length)).Select(i => { float z = Cut.Place(i, spec.Length) + al.Mid; return y + lean * z - al.Rise(z) + wave * MathF.Sin(z / 9f); }).ToArray();
    spec.Street = q[0]; spec.StreetBack = back; spec.Front = 1; spec.Back = true; spec.Cut = new Cut(q[0], back, Bank(q[0]), Bank(back), spec.Length, q.Length > 4 ? (int)q[4] : 0).From(al.Mid); float top = 0; foreach (int g in new[] { 1, -1 }) for (float z = -spec.HallEnd - 14; z <= spec.HallEnd + 14; z += 2) top = MathF.Max(top, spec.Cut.Ground(g, z)); spec.Floor = Cut.FloorOver(top); Console.WriteLine("floor " + spec.Floor);
}
if ((Environment.GetEnvironmentVariable("HALT") ?? Environment.GetEnvironmentVariable("GATES")) is string ht) { /* GATES: with canopies of the usual length; HOUSE: with a station house */ spec.Halt = Environment.GetEnvironmentVariable("HALT") != null; spec.Gate = spec.Lot = true; spec.House = Environment.GetEnvironmentVariable("HOUSE") != null; if (spec.House) spec.Ahead = Environment.GetEnvironmentVariable("AHEAD") is string ah ? Ahead.Parse(ah) : spec.Look.House?.Measures; spec.Street = float.Parse(ht); spec.StreetBack = spec.Street; spec.Back = spec.Plan.Platforms.Length > 1; spec.Front = spec.Plan.RightSide ? 1 : -1; if (Environment.GetEnvironmentVariable("BRIDGE") is string bg) { spec.Bridge = float.Parse(bg); spec.Back &= spec.Plan.LeftSide && spec.Plan.RightSide && Environment.GetEnvironmentVariable("ONEWAY") == null; } } if (Environment.GetEnvironmentVariable("SUBWAY") != null) { spec.Subway = spec.Plan.Tracks.Select(_ => true).ToArray(); spec.PlatformTop = StationSpec.SubwayTop; } Mesh st = several != null ? ModernStation.Build(several, lod) : ModernStation.Build(spec, lod); if (Environment.GetEnvironmentVariable("WHOLE") is string whole) st = WholeView.Make(whole, al); int own = st.Triangles; double gen = sw.Elapsed.TotalMilliseconds;
if (Environment.GetEnvironmentVariable("SCATTER") != "0") Scatter.Apply(st, spec.Look, lod);      // as GameModel.From does
{ var stands = Surroundings.Stands(st); st.V.AddRange(stands.V); st.M.AddRange(stands.M); }
Mesh around = hill != null ? Surroundings.Hill(spec, hill) : spec.Cut != null ? Surroundings.Cutting(spec) : spec.Over != null ? Surroundings.Road(spec) : lower != null ? Surroundings.Plain(spec) : Surroundings.Build(spec, true);
if (lower != null) { void Other(Mesh m) { Vector3 To(Vector3 v) => several.FromMap(StationShape.ToMap(lower.Line, v)); foreach (var v in m.V) around.V.Add(new Vtx { P = To(v.P), N = To(v.N) - To(Vector3.Zero), UV = v.UV }); around.M.AddRange(m.M); foreach (var l in m.Lamps) st.Lamps.Add(new Lamp { P = To(l.P), Power = l.Power, Room = l.Room }); } if (several.Cross == null) Other(ModernStation.Build(lower, lod)); Other(Surroundings.Plain(lower.Spec)); var f = new MeshBuilder(new Alignment()); void G(Vector3[] a, float y, Mat m) => f.Quad(a[0] with { Y = y }, a[1] with { Y = y }, a[2] with { Y = y }, a[3] with { Y = y }, Vector3.UnitY, m); float gy = spec.Floor - .13f; f.Quad(new(-3000, gy, -3000), new(3000, gy, -3000), new(3000, gy, 3000), new(-3000, gy, 3000), Vector3.UnitY, Mat.Grass); foreach (var w in several.Cross != null ? new[] { several } : new[] { several, lower }) { var k = new Walkways(w); foreach (var a in k.Squares) G(Array.ConvertAll(a, p => several.FromMap(k.ToMap(p))), spec.Floor + .01f, Mat.Plaza); } around.V.AddRange(f.Mesh.V); around.M.AddRange(f.Mesh.M); }
st.V.AddRange(around.V); st.M.AddRange(around.M);
var bvh = new Bvh(st); byte[] signs = File.ReadAllBytes(Path.Combine(dir, "signs.raw")); string tongue = args.Length > 8 ? args[8] : "ja-JP"; var fonts = SignArt.FontsFor(tongue, "C:/Windows/Fonts"); { var sheet = SignArt.Sheet(signs); SignArt.Atlas(sheet, tongue, fonts); signs = sheet.Px; } Tracer.Plate = SignArt.Plate(args.Length > 9 ? args[9] : null, tongue, spec.Dress.Classic != null || args.Contains("classic") ? SignArt.SerifsFor(tongue, "C:/Windows/Fonts") : fonts, spec.Dress.Classic != null || args.Contains("classic"), SignArt.PlainFor(tongue, "C:/Windows/Fonts")).Px;
Console.WriteLine($"station {own} triangles in {gen:0} ms; with surroundings {st.Triangles}; ready after {sw.Elapsed.TotalSeconds:0.0} s");
View V(string n, Vector3 e, Vector3 a, float fov, float exp = 1, bool night = false) => new() { Name = n, Eye = al.Map(e), At = al.Map(a), Fov = fov, Exposure = exp, Night = night };
float hp = spec.PlatformTop; Vector3 lk0 = default, lk1 = default, lk2 = default; if (several?.Links != null) { var w = several.Links[0]; Vector3 q(int i) => several.FromMap(w[i]); lk0 = q(4) + new Vector3(0, 1.7f, 0); lk1 = q(w.Length / 2) + new Vector3(0, 1.6f, 0); lk2 = q(w.Length / 3) + new Vector3(-9, 3.5f, 6); }
View L(string n, Vector3 e, Vector3 a, bool night = false) => new() { Name = n, Eye = e, At = a, Fov = 70, Exposure = night ? 5f : 1.1f, Night = night };
float eh0 = 0, eh1 = 0; if (spec.Elevated && !spec.Inside) { var climb = new Viaduct(spec).Stair(1); eh0 = climb.Foot; eh1 = climb.Top; }      // the stairs of an elevated station
float hx = spec.Plan.Platforms[^1].X1; var views = new List<View> {
    V("hs_front", new(hx + 30, 3.4f, 17), new(hx + 4, 2.6f, 0.5f), 52, 1.05f), V("hs_air", new(hx + 34, 19, -32), new(hx + 1, 1.5f, 0), 46, 1.05f), V("hs_low", new(hx + 17, 1.7f, 7.5f), new(hx + 4, 3.0f, -0.5f), 74, 1.1f), V("hs_side", new(hx + 22, 5f, -24), new(hx + 2, 2.4f, -1), 50, 1.05f), V("hs_in", new(hx + 5.6f, 2.15f, -2.6f), new(hx + 1.2f, 2.3f, 3.0f), 82, 1.7f), V("hs_hall", new(hx + 0.4f, 2.15f, -1.4f), new(hx + 6.2f, 3.3f, 1.8f), 84, 1.7f), V("hs_wait", new(hx + 5.4f, 2.15f, -4.6f), new(hx + 1.6f, 1.6f, -8.4f), 84, 1.8f), V("hs_plat", new(spec.Plan.Platforms[^1].X0 + 1.2f, 2.15f, 13), new(hx + 0.6f, 1.8f, 1), 70, 1.4f), V("hs_night", new(hx + 26, 2.6f, 14), new(hx + 4, 2.8f, 0.5f), 54, 5f, true), V("hs_back", new(-34, 15, 30), new(hx, 2, 0), 48, 1.05f), V("hs_far", new(hx + 80, 40, -90), new(hx - 6, 2, 0), 42, 1.05f),
    V("fd_near", new(spec.HallX + 9, spec.Floor + 1.9f, -9), new(spec.HallX, spec.Floor + 1.1f, -1.5f), 62, 1.1f), V("fd_night", new(spec.HallX + 11, spec.Floor + 2.6f, 6), new(spec.HallX, spec.Floor + 1.1f, -2.5f), 62, 5f, true), V("fd_top", new(spec.HallX + 26, spec.Floor + 17, 12), new(spec.HallX, spec.Floor, 12), 70, 1.05f),
    V("hi_front", new(46 + spec.Plan.Shift, spec.Floor + 5, 40), new(3 + spec.Plan.Shift, spec.Floor * .4f, 0), 58, 1.05f), V("hi_street", new(30 + spec.Plan.Shift, spec.Floor + 1.7f, 9), new(8 + spec.Plan.Shift, spec.Floor + 4.2f, -1), 66, 1.2f), V("hi_hall", new(8.6f + spec.Plan.Shift, spec.Floor + 1.9f, 2.2f), new(-5, spec.Floor + 1.5f, -2.5f), 84, 2.2f), V("hi_in", new(-3.5f, spec.Floor + 1.8f, -7.8f), new(5, spec.Floor + 1.6f, 6), 84, 2.2f),
    V("hi_stair", new(spec.Plan.Platforms[^1].StairX, spec.Floor + 1.7f, 7.4f), new(spec.Plan.Platforms[^1].StairX, spec.Floor + 5.5f, 20), 70, 2.0f), V("hi_top", new(spec.Plan.Platforms[^1].StairX - 1.2f, .45f + 1.7f, 34), new(spec.Plan.Platforms[^1].StairX, -.3f, 18), 70, 1.6f), V("hi_plat", new(spec.Plan.Platforms[^1].X0 + 1.6f, .45f + 1.7f, 2), new(spec.Plan.Platforms[^1].X0 + 2.6f, .45f + 1.3f, 40), 70, 1.5f), V("hi_under", new(17, spec.Floor + 1.8f, 38), new(5, spec.Floor + 6f, 16), 70, 1.5f),
    V("in_hall", new(1.5f + spec.Plan.Shift, spec.Floor + 1.7f, -7.6f), new(Well.Middle(spec.Plan.Platforms[^1]), spec.Floor + 2.6f, -1.5f), 74, 1.4f), V("in_gate", new(15 + spec.Plan.Shift, spec.Floor + 1.8f, 10), new(6 + spec.Plan.Shift, spec.Floor + 1.8f, 3), 74, 1.4f), V("in_top", new(Well.Middle(spec.Plan.Platforms[^1]) - 1.5f, 2.4f, -13f), new(Well.Middle(spec.Plan.Platforms[^1]), -.6f, -3), 66, 1.4f), V("in_arrive", new(Well.Middle(spec.Plan.Platforms[^1]) - 1.9f, 2.3f, -8.2f), new(Well.Middle(spec.Plan.Platforms[^1]) + .3f, -.9f, -3), 78, 1.6f), V("in_office", new(3f, spec.Floor + 6.8f, -7.5f), new(6.5f + spec.Plan.Shift, spec.Floor + 6.3f, 1), 80, 1.8f), V("in_up", new(Well.LaneX(spec.Plan.Platforms[^1], -1), spec.Floor + 1.7f, -7.8f), new(Well.LaneX(spec.Plan.Platforms[^1], -1), spec.Floor + 3.4f, 0), 74, 1.8f), V("in_side", new(26 + spec.Plan.Shift, spec.Floor + 8f, -14), new(6 + spec.Plan.Shift, spec.Floor * .55f, -2), 52, 1.1f),
    V("gt_out", new(27 + spec.Plan.Shift, 2.2f, (several?.Sections[^1].At - several?.At ?? 0) + 13), new(11.5f + spec.Plan.Shift, 1.4f, (several?.Sections[^1].At - several?.At ?? 0)), 58, 1.05f), V("gt_in", new(spec.Plan.Platforms[^1].X0 + 1.2f, 2.15f, (several?.Sections[^1].At - several?.At ?? 0) - 6), new(spec.Plan.Platforms[^1].X1 + 2.0f, 1.5f, (several?.Sections[^1].At - several?.At ?? 0) + 1.5f), 74, 1.5f), V("gt_air", new(34 + spec.Plan.Shift, 15, (several?.Sections[^1].At - several?.At ?? 0) - 24), new(8, 1.5f, several?.Sections[^1].At - several?.At ?? 0), 50, 1.05f),
    V("tw_side", new(al.Length * .42f + spec.Plan.Shift, 26, al.Mid - al.Length * .16f), new(0, spec.Floor < 0 ? spec.Floor / 2 : 2, al.Mid), 60, 1.05f), V("tw_seam", new(spec.Plan.Platforms[^1].X0 + 1.7f, .45f + 1.7f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) - 11), new(spec.Plan.Platforms[^1].X0 + 2.2f, .45f + 1.9f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) + 8), 72, 1.4f), V("tw_out", new(30 + spec.Plan.Shift, 9, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) - 14), new(4, 2, several?.Cuts.FirstOrDefault() - several?.At ?? 0), 60, 1.05f), V("tw_two", new(36 + spec.Plan.Shift, 8, (several?.Sections[^1].At - several?.At ?? 0) - 26), new(4, 3, several?.Sections[^1].At - several?.At ?? 0), 62, 1.05f),
    V("bt_crown", new(46, 4 + tower * 4f + 9f, 44), new(0, 4 + tower * 4f - 3f, 0), 46, 1.05f), V("bt_wall", new(40, 10 + tower * 1.6f, 26), new(6, 14 + tower * 1.7f, 0), 44, 1.05f), V("bt_foot", new(40, MathF.Min(spec.Floor, 0) + 2.2f, 34), new(4, 11, 0), 58, 1.05f), V("bt_crownn", new(46, 4 + tower * 4f + 9f, 44), new(0, 4 + tower * 4f - 3f, 0), 46, 5f, true), V("bt_wide", new(150, 30, 190), new(0, 2 + tower * 1.9f, 0), 34, 1.05f),
    V("bt_front", new(62 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 9, 62), new(0, MathF.Min(spec.Floor, 0) + 10 + tower * 1.8f, 0), 62, 1.05f), V("bt_air", new(85 + spec.Plan.Shift, 34 + tower * 3f, -95), new(0, 6 + tower * 1.2f, 0), 48, 1.05f), V("bt_low", new(26 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 1.8f, 24), new(6, MathF.Min(spec.Floor, 0) + 9, -2), 74, 1.1f), V("bt_plat", new(spec.Plan.Platforms[^1].X0 + 1.7f, 2.2f, 34), new(spec.Plan.Platforms[^1].X0 + 1.2f, 4.4f, 4), 70, 1.4f), V("bt_shop", new(34 + spec.Plan.Shift, 14.5f, 16), new(4, 12.5f, 0), 52, 1.05f), V("bt_night", new(62 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 9, 62), new(0, MathF.Min(spec.Floor, 0) + 10 + tower * 1.8f, 0), 62, 5f, true),
    V("cr_plaza", new(62, spec.Floor + 9, 40), new(8, spec.Floor + 7.5f, 14), 62, 1.05f), V("cr_street", new(42, spec.Floor + 1.7f, 14), new(4, spec.Floor + 6.5f, 14), 80, 1.1f), V("cr_in", new(7.5f, spec.Floor + 2.4f, 9.8f), new(-4, spec.Floor + 2.6f, 30), 84, 1.8f), V("cr_plat", new(-7.4f, spec.PlatformTop + 1.7f, 6), new(-3, spec.PlatformTop + 4f, 40), 74, 1.4f), V("cr_dark", new(62, spec.Floor + 9, 40), new(8, spec.Floor + 7.5f, 14), 62, 5f, true), V("cr_train", new(48, spec.Floor + 3.4f, -(several?.At ?? 0) + 9), new(6, spec.Floor + 5.5f, -(several?.At ?? 0) - 6), 64, 1.05f),
    V("cr_air", new(95, 45, 110 - (several?.At ?? 0)), new(0, spec.Floor / 2, 10 - (several?.At ?? 0)), 55, 1.05f), V("cr_low", new(60, spec.Floor + 5, 55 - (several?.At ?? 0)), new(0, spec.Floor * .4f, 0 - (several?.At ?? 0)), 62, 1.05f), V("cr_link", new(24, spec.Floor + 2, 20), new(34, spec.Floor + 1.8f, -10), 72, 1.1f), V("cr_top", new(1, 150, 20 - (several?.At ?? 0)), new(0, 0, 19 - (several?.At ?? 0)), 52, 1.05f), V("cr_night", new(95, 45, 110 - (several?.At ?? 0)), new(0, spec.Floor / 2, 10 - (several?.At ?? 0)), 55, 5f, true),
    V("rd_air", new(75, 22, -85), new(0, spec.Floor, -4), 52, 1.05f), V("rd_low", new(spec.Over?.Right + 14 ?? 0, (spec.Over?.Street ?? 0) + 1.8f, -38), new(4, spec.Floor * .75f, 0), 72, 1.1f), V("rd_road", new(-3, (spec.Over?.Street ?? 0) + 1.6f, -48), new(0, spec.Floor + 1, 0), 66, 1.1f), V("rd_brdg", new(spec.Over?.Right + 1.2f ?? 0, spec.Floor + 1.8f, 8.2f), new(6, spec.Floor + 1.5f, 6), 80, 1.3f), V("rd_stair", new(spec.Over?.Right + 2.2f ?? 0, (spec.Over?.Street ?? 0) + 1.7f, -22), new(spec.Over?.Right + 2.2f ?? 0, spec.Floor - 1, 0), 66, 1.1f), V("rd_front", new(62, spec.Floor + 6, 30), new(4, spec.Floor * .7f, 0), 56, 1.05f), V("rd_night", new(48, (spec.Over?.Street ?? 0) + 3f, -40), new(0, spec.Floor * .75f, 0), 62, 5f, true),
    L("lk_in", lk0, lk1), L("lk_out", lk2, lk1), L("lk_night", lk2, lk1, true),
    // the first platform's stairs: x of its middle, and where they begin
    V("es_foot", new(spec.Plan.Platforms[^1].StairX - 0.9f, spec.PlatformTop + 1.7f, spec.HallEnd + 21f), new(spec.Plan.Platforms[^1].StairX, spec.PlatformTop + 2.6f, spec.HallEnd + 8f), 62, 1.9f), V("es_top", new(spec.Plan.Platforms[^1].StairX - 0.6f, spec.Floor + 1.75f, spec.HallEnd - 3.4f), new(spec.Plan.Platforms[^1].StairX, spec.Floor - 1.2f, spec.HallEnd + 5f), 66, 1.9f), V("es_side", new(spec.Plan.Platforms[^1].StairX - 7.5f, spec.PlatformTop + 4.5f, spec.HallEnd + 12f), new(spec.Plan.Platforms[^1].StairX, spec.PlatformTop + 3.2f, spec.HallEnd + 7f), 60, 1.05f), V("es_near", new(spec.Plan.Platforms[^1].StairX + 0.35f, spec.PlatformTop + 5.4f, spec.HallEnd + 10.2f), new(spec.Plan.Platforms[^1].StairX - 0.9f, spec.PlatformTop + 3.6f, spec.HallEnd + 8f), 70, 1.9f),
    V("eh_foot", new(spec.Plan.Platforms[^1].StairX - 1.2f, spec.Floor + 1.75f, eh0 - 4.5f), new(spec.Plan.Platforms[^1].StairX, spec.Floor + 2.2f, eh0 + 6f), 66, 1.9f), V("eh_top", new(spec.Plan.Platforms[^1].StairX - 0.3f, spec.PlatformTop + 1.75f, eh1 + 4f), new(spec.Plan.Platforms[^1].StairX, spec.PlatformTop - 1.6f, eh1 - 5f), 66, 1.9f), V("eh_side", new(spec.Plan.Platforms[^1].StairX + 9f, spec.Floor + 3f, eh0 + 2f), new(spec.Plan.Platforms[^1].StairX, spec.Floor / 2, eh0 + 8f), 66, 1.1f),
    V("ct_air", new(62 + spec.Plan.Shift, spec.Street + 30, 78), new(2, spec.Street + 1, 8), 56, 1.05f), V("ct_far", new(-70, spec.Street + 34, -95), new(0, spec.Street, -6), 54, 1.05f), V("ct_low", new(30 + spec.Plan.Shift, spec.Street + 1.8f, 42), new(7 + spec.Plan.Shift, spec.Street + 2.4f, 6), 66, 1.1f), V("ct_plat", new(spec.Plan.Platforms[^1].X0 + 1.4f, 2.1f, 46), new(spec.Plan.Platforms[^1].X0 + 3.2f, 2.6f, 20), 72, 1.35f), V("ct_wall", new(spec.Plan.Platforms[^1].X0 + 1.2f, 2.1f, 30), new(Cut.Wall(spec.Plan, 1), 2.8f, 44), 72, 1.35f), V("ct_end", new(-7, spec.Street + 6, spec.Z1 + 34), new(3, 1, spec.Z1 - 24), 58, 1.05f), V("ct_exit", new(24 + spec.Plan.Shift, spec.Street + 2.2f, 27), new(11 + spec.Plan.Shift, spec.Street + 1.6f, 10), 66, 1.15f), V("ct_in", new(-3, 2.1f, spec.Z1 - 6), new(5, 3f, 20), 66, 1.1f), V("ct_back", new(-22, spec.StreetBack + 2f, 26), new(-10, spec.StreetBack + 1.8f, 8), 66, 1.1f), V("ct_night", new(spec.Plan.Platforms[^1].X0 + 1.4f, 2.1f, 58), new(spec.Plan.Platforms[^1].X0 + 3.0f, 2.8f, 30), 72, 2.6f, true),
    V("sl_air", new(105, 46, -70), new(0, -3, 60), 60, 1.05f), V("sl_side", new(70, 4, 40), new(0, -1, 50), 74, 1.05f), V("sl_low", new(38, 3.5f, -26), new(4, 1, 14), 66, 1.05f), V("sl_seam", new(26, -1, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) + 16), new(5, -1.2f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) - 4), 66, 1.1f), V("sl_plat", new(spec.Plan.Platforms[^1].X0 + 1.7f, 2.2f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) - 14), new(spec.Plan.Platforms[^1].X0 + 2.3f, 2.1f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) + 14), 72, 1.4f), V("sl_under", new(15, -5.5f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) + 70), new(4, -2f, (several?.Cuts.FirstOrDefault() - several?.At ?? 0) + 20), 74, 1.2f), V("sl_top", new(1, 170, 45), new(0, 0, 44), 50, 1.05f), V("sl_night", new(105, 46, -70), new(0, -3, 60), 60, 5f, true),
    V("look", new(30.5f, 8.3f, 9.2f), new(8.2f, 7.3f, 1.4f), 50, 1.05f), V("fb_air", new(30 + spec.Plan.Shift, 17, MathF.Sign(spec.Bridge) * 62), new(0 + spec.Plan.Shift, 3, MathF.Sign(spec.Bridge) * 22), 58, 1.05f), V("fb_side", new(34 + spec.Plan.Shift, 4, MathF.Sign(spec.Bridge) * 26), new(0 + spec.Plan.Shift, 5, MathF.Sign(spec.Bridge) * 24), 62, 1.05f), V("fb_low", new(spec.Plan.Platforms[^1].X0 + 1.4f, 2.1f, MathF.Sign(spec.Bridge) * 8), new(spec.Plan.Platforms[^1].X0 + 1.6f, 4.4f, MathF.Sign(spec.Bridge) * 30), 72, 1.2f), V("fb_in", new(spec.Plan.Platforms[0].StairX, 10.0f, spec.Bridge), new(spec.Plan.Platforms[^1].StairX, 9.7f, spec.Bridge), 78, 1.5f),
    V("ro_look", new(63 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 15, spec.Mall?.Side == -1 ? 22 : -4), new(25.5f + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 0.8f, spec.Mall?.Side == -1 ? 31 : -15), 46, 1.05f), V("ro_near", new(38 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 3.2f, spec.Mall?.Side == -1 ? 36 : -30), new(20f + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 1.6f, spec.Mall?.Side == -1 ? 18 : -10), 62, 1.05f), V("pz_look", new(61 + spec.Plan.Shift, 17, 6), new(25.5f + spec.Plan.Shift, 0.8f, -6.5f), 44, 1.05f), V("pz_night", new(47 + spec.Plan.Shift, 11, 12), new(27.5f + spec.Plan.Shift, 1.6f, -13.5f), 52, 5f, true), V("pz_air", new(44 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 13, 14), new(26 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 1, -4), 62, 1.05f), V("pz_low", new(34 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 1.7f, 16), new(26 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 1.6f, -4), 66, 1.1f), V("sh_low", new(20 + spec.Plan.Shift, spec.Floor + 1.7f, 52), new(8 + spec.Plan.Shift, spec.Floor + 2.0f, 36), 66, 1.1f), V("sh_night", new(24 + spec.Plan.Shift, spec.Floor + 1.9f, 56), new(8 + spec.Plan.Shift, spec.Floor + 2.4f, 30), 66, 5f, true),
    V("sh_row", new(spec.Plan.HallX + 30, spec.Floor + 9, spec.HallEnd + 48), new(spec.Plan.HallX - 5, spec.Floor + 5.5f, spec.HallEnd + 20), 58, 1.05f), V("sh_bay", new(spec.Plan.HallX + 15, spec.Floor + 3.2f, spec.HallEnd + 20), new(spec.Plan.HallX - 5, spec.Floor + 5.2f, spec.HallEnd + 21), 70, 1.05f), V("sh_low", new(spec.Plan.HallX + 4.5f, spec.Floor + 1.7f, spec.HallEnd + 34), new(spec.Plan.HallX - 3f, spec.Floor + 2.4f, spec.HallEnd + 24), 66, 1.2f), V("sh_close", new(spec.Plan.HallX + 6.5f, spec.Floor + 1.7f, spec.HallEnd + 12), new(spec.Plan.HallX - 3f, spec.Floor + 1.9f, spec.HallEnd + 17), 60, 1.2f), V("sh_night", new(spec.Plan.HallX + 26, spec.Floor + 7, spec.HallEnd + 44), new(spec.Plan.HallX - 5, spec.Floor + 5.5f, spec.HallEnd + 18), 58, 5f, true),
    V("ml_front", new(78 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 11, 52), new(18, MathF.Min(spec.Floor, 0) + 9, 2), 58, 1.05f), V("ml_air", new(105 + spec.Plan.Shift, 52, 70), new(12, 4, 0), 50, 1.05f), V("ml_corner", new(48 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 1.8f, 30), new(28, MathF.Min(spec.Floor, 0) + 7, 8), 72, 1.1f), V("ml_square", new(20 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 2.2f, 40), new(20, MathF.Min(spec.Floor, 0) + 6, 0), 74, 1.1f), V("ml_night", new(78 + spec.Plan.Shift, MathF.Min(spec.Floor, 0) + 11, 52), new(18, MathF.Min(spec.Floor, 0) + 9, 2), 58, 5f, true), V("ml_back", new(-60, 26, 60), new(14, 8, 0), 50, 1.05f), V("ml_roof", new(60, 44, 34), new(26, 26, 0), 48, 1.05f), V("ml_head", new(70, 9, spec.PlatformEnd + 74), new(12, 11, spec.PlatformEnd + 6), 60, 1.05f),
    V("bt_head", new(48, 7, spec.PlatformEnd + 66), new(0, 8 + tower * 1.8f, spec.PlatformEnd + 6), 62, 1.05f), V("bt_headn", new(48, 7, spec.PlatformEnd + 66), new(0, 8 + tower * 1.8f, spec.PlatformEnd + 6), 62, 5f, true),
    V("hd_front", new(24, 3.2f, spec.PlatformEnd + 46), new(-2, 3.2f, spec.PlatformEnd + 10), 58, 1.05f), V("hd_door", new(-5, 1.7f, spec.PlatformEnd + 30), new(1, 3.4f, spec.PlatformEnd + 12), 66, 1.1f), V("hd_in", new(-spec.Plan.HallX * .45f, 2.3f, spec.PlatformEnd + 13.2f), new(3, 1.9f, spec.PlatformEnd + 2), 82, 1.9f), V("hd_gate", new(1, 2.15f, spec.PlatformEnd - 5), new(1.4f, 2.2f, spec.PlatformEnd + 9), 74, 1.8f), V("hd_plat", new(spec.Plan.Platforms[^1].Middle + .5f, 2.2f, spec.PlatformEnd - 34), new(spec.Plan.Platforms[^1].Middle - 1, 2.0f, spec.PlatformEnd), 66, 1.5f), V("hd_air", new(52 + spec.Plan.Shift, 30, spec.PlatformEnd + 52), new(0, 2, spec.PlatformEnd - 8), 50, 1.05f), V("hd_buf", new(spec.Plan.Platforms[^1].X0 + 1.2f, 2.1f, spec.PlatformEnd - 9), new(spec.Plan.Platforms[^1].X0 - 2.6f, .5f, spec.PlatformEnd - 1.5f), 66, 1.4f), V("hd_night", new(20, 3f, spec.PlatformEnd + 42), new(-1, 3.4f, spec.PlatformEnd + 10), 58, 4.2f, true),
    V("hi_air", new(75 + spec.Plan.Shift, 34, -80), new(0, spec.Floor / 2, -4), 46, 1.05f), V("hi_end", new(28, -1, 74), new(5, -1, 48), 56, 1.05f),
    V("as_side", new(105 + spec.Plan.Shift, 14, -30 + al.Mid), new(0, spec.Floor / 2, al.Mid), 62, 1.05f), V("as_low", new(26 + spec.Plan.Shift, 5, al.Z0 - 14), new(2, -1, al.Z0 + 34), 60, 1.05f), V("as_near", new(34 + spec.Plan.Shift, 6, -44), new(3, spec.Floor / 2, -16), 62, 1.05f),
    V("deck", new(-spec.HallX + 1.2f, spec.Floor + 2.2f, 6.6f), new(3, spec.Floor + 1.0f, -3.4f), 84, 1.9f), V("hall", new(spec.HallX - 2.2f, spec.Floor + 1.9f, 5.8f), new(-6, spec.Floor + 1.2f, -3.2f), 80, 1.9f), V("wideaerial", new(62 + spec.Plan.Shift, 40, -88), new(0, 2.5f, -6), 44, 1.05f), V("widefront", new(38 + spec.Plan.Shift, 5, 44), new(3 + spec.Plan.Shift, 6, 4), 56, 1.05f), V("island", new(spec.Plan.Platforms[spec.Plan.Platforms.Length / 2].Middle + 1.9f, hp + 1.7f, 70), new(spec.Plan.Platforms[spec.Plan.Platforms.Length / 2].Middle + .4f, hp + 1.8f, 38), 66, 1.35f), V("islandfoot", new(spec.Plan.Platforms[spec.Plan.Platforms.Length / 2].Middle + 2.3f, hp + 1.7f, 44), new(spec.Plan.Platforms[spec.Plan.Platforms.Length / 2].Middle + .2f, hp + 2.6f, 20), 66, 1.35f), V("aerial", new(62, 34, -66), new(2, 2.5f, 0), 38, 1.05f), V("wall", new(3.4f, hp + 1.6f, 70.5f), new(7.6f, hp + 1.6f, 74.6f), 62, 1.35f), V("front", new(27f, 7f, 9f), new(8f, spec.Floor + 2.6f, 0), 50, 1.05f), V("longplatform", new(5.2f, hp + 1.65f, 125), new(6.4f, hp + 1.7f, 160), 62, 1.35f), V("wall2", new(4.0f, hp + 1.6f, 74.6f), new(8f, hp + 1.6f, 74.6f), 70, 1.35f), V("longaerial", new(190, 120, -300), new(0, 2, 10), 62, 1.05f), V("platform", new(7.0f, hp + 1.6f, -47), new(5.2f, hp + 1.75f, -20), 62, 1.35f), V("plaza", new(35, 1.9f, 27), new(6, 5.6f, 3), 62, 1.05f),
    V("concourse", new(5.6f, spec.Floor + 1.65f, 6.2f), new(-3.2f, spec.Floor + 1.55f, -4.6f), 74, 1.9f), V("dusk", new(33, 4.2f, 24.5f), new(6, 5.0f, 2), 60, 5.2f, true), V("duskplatform", new(-6.3f, hp + 1.62f, 41), new(-5.2f, hp + 1.8f, 15), 60, 2.6f, true), V("mid", new(95, 48, -130), new(0, 3, 0), 32, 1.05f), V("far", new(230, 120, -330), new(0, 3, 0), 24, 1.05f), V("top", new(20, 95, -1), new(0, 0, 0), 62, 1.0f), V("wires", new(-3, 7.0f, 66), new(1.5f, 6.0f, 45), 62, 1.05f) };
if (several?.Cross != null)
{
    var c = several.Cross; var cl = c.Lower.Bent; Vector3 Lw(float x, float y, float z) => StationShape.ToMap(c.Lower.Line, cl.Map(new Vector3(x, y - cl.Rise(z), z))); View X(string n, Vector3 e, Vector3 a, float fov, float exp = 1.1f, bool night = false) => new() { Name = n, Eye = al.Map(several.FromMap(e)), At = al.Map(several.FromMap(a)), Fov = fov, Exposure = exp, Night = night };
    if (c.Stairs.Length > 0)
    {
        var t = c.Stairs.OrderBy(q => q.Middle).Last(); float m = t.Middle; float z(float at) => t.Z(at); float hi = t.High, lo = t.Low; var g = t.Side > 0 ? spec.Plan.Platforms[^1].X1 : spec.Plan.Platforms[0].X0; float gz = (t.Gap0 + t.Gap1) / 2;
        views.Add(X("one_side", Lw(m + 26, lo + 4, z(t.Length * .9f)), Lw(m, lo + 4.5f, z(t.Length * .4f)), 60)); views.Add(X("one_foot", Lw(m - 1.6f, lo + 1.65f, z(t.Length + 9f)), Lw(m, lo + 2.6f, z(t.Length - 3f)), 66, 1.4f)); views.Add(X("one_in", Lw(m, lo + 1.7f, z(t.Length + .2f)), Lw(m, lo + 5f, z(t.Length * .6f)), 70, 1.8f)); views.Add(X("one_down", Lw(m, hi + 1.65f, z(-1.2f)), Lw(m, hi - 1.6f, z(6f)), 72, 1.8f));
        views.Add(X("one_under", Lw(m - 1.4f, lo + 1.65f, z(2f)), Lw(m - .3f, lo + 3f, z(t.Length)), 74, 1.6f)); views.Add(X("one_night", Lw(m + 40, lo + 9, z(t.Length * 1.2f)), Lw(m, lo + 4, z(t.Length * .2f)), 60, 5f, true)); views.Add(V("one_gap", new(g - t.Side * 3.4f, spec.PlatformTop + 1.65f, gz - 7.5f), new(g + t.Side * .6f, spec.PlatformTop + 1.1f, gz), 72, 1.5f)); views.Add(X("one_roof", Lw(m + 30, hi + 16, z(t.Length * 1.1f)), Lw(m - 4, lo + 5, z(3f)), 56));
    }
    { var lp = c.Lower.Plan; float bx = lp.Platforms[^1].X1; views.Add(X("one_behind", Lw(bx + 24, 9, -40), Lw(bx - 1, 1, 12), 66)); views.Add(X("one_all", Lw(bx + 55, 34, -75), Lw(0, 1, 0), 56)); if (spec.HighEnd) { float he = spec.PlatformEnd, ex = spec.Plan.Platforms[^1].X1, hh = spec.PlatformTop, em = spec.Plan.Platforms[^1].Middle; views.Add(V("one_ha", new(ex + 22, 14, he + 26), new(0, 0, he - 6), 60)); views.Add(V("one_hb", new(ex + 14, -7, he + 20), new(0, 0, he - 2), 60)); views.Add(V("one_hi", new(ex - 1.2f, hh + 1.7f, he + 3.4f), new(0, hh + 1.1f, he - 1), 80, 1.5f)); views.Add(V("one_hp", new(em + .9f, hh + 1.7f, he - 13), new(em - 3, hh + 1.4f, he + 4), 70, 1.5f)); } if (c.Kept.Ending != null) { float pe = c.Lower.Spec.PlatformEnd; views.Add(X("one_ea", Lw(bx + 38, 24, pe + 46), Lw(0, 3, pe - 6), 56)); views.Add(X("one_ef", Lw(bx + 6, 2.2f, pe + 30), Lw(0, 3.5f, pe + 6), 62)); views.Add(X("one_ei", Lw(-3.4f, 2.3f, pe + 9.4f), Lw(1.5f, 1.8f, pe - 8), 74, 1.7f)); views.Add(X("one_ep", Lw(bx - 1.6f, 2.2f, pe - 16), Lw(-1, 1.6f, pe + 4), 66, 1.5f)); } }
    if (c.Entries.Any()) { var g = c.Entries.Last(); float bx = g.Side > 0 ? c.Lower.Plan.Platforms[^1].X1 : -c.Lower.Plan.Platforms[0].X0; views.Add(X("one_gate", Lw(g.Side * (bx + 15), 3.6f, g.Z - 12), Lw(g.Side * (bx + 1), 1.8f, g.Z + 1), 60)); views.Add(X("one_gatein", Lw(g.Side * (bx - 3.6f), 2.2f, g.Z - 7.5f), Lw(g.Side * (bx + 1), 1.6f, g.Z), 74, 1.7f)); if (c.Kept.Bridges.Count > 0) { var o = c.Kept.Bridges[0]; float d = o.Down; views.Add(X("one_bridge", Lw(g.Side * (bx + 34), 20f, o.Z + d * 34), Lw(0, 4f, o.Z + d * 6), 50)); views.Add(X("one_bridgein", Lw(g.Side * (bx - 3.2f), 2.2f, o.Z + d * 27), Lw(g.Side * (bx - 1.5f), 4.2f, o.Z + d * 8), 70, 1.7f)); } }
    if (c.Middle is Cross.Room mr) { float fy = mr.Level + 1.7f, fa = mr.End * MathF.Abs(mr.Hall); views.Add(V("one_room", new(mr.X0 + 1.5f, fy + .3f, fa - mr.End * 3f), new(mr.X1 - 2f, fy - .3f, mr.Last), 84, 2f)); views.Add(V("one_back", new(mr.X1 - 1.5f, fy + .3f, mr.Last - mr.End * 1.5f), new(0f, fy - .4f, fa - mr.End * 6f), 84, 2f)); views.Add(V("one_well", new(2f, fy, -mr.End * 3f + 0f), new(0f, fy, mr.Last), 84, 2f)); }
    if (c.Door is Cross.Way w) { float dy = w.Floor - al.Rise(w.Hall); views.Add(V("one_way", new(w.X, w.Floor - al.Rise(w.Hall) + 1.7f, w.Hall - w.End * .5f), new(w.X, w.Floor - al.Rise(w.ZX) + 1.6f, w.ZX), 78, 1.8f)); views.Add(V("one_hall", new(w.X - w.Side * 2.5f, dy + 1.7f, w.Hall - w.End * 9f), new(w.X, dy + 1.7f, w.Hall), 74, 1.8f)); views.Add(V("one_out", new(w.X + w.Side * 22, dy + 3.5f, w.Hall + w.End * 7), new(w.X, dy + 2f, (w.Hall + w.ZX) / 2), 66)); var np = c.Lower.Plan.Platforms[w.Platform]; float ly = c.Lower.Spec.PlatformTop; views.Add(X("one_arrive", Lw(np.Right < 0 ? np.X0 + .8f : np.X1 - .8f, ly + 1.7f, w.At + 8f), Lw(np.Right < 0 ? np.X1 : np.X0, ly + 1.6f, w.At), 72, 1.5f)); }
}
if (spec.Mall?.IsForecourt == true)
{
    // the forecourt, from places told as in Forecourt: along the street, towards the station, up
    var fw = new Walkways(spec, spec.Front, spec.Back); var fc = new Forecourt(spec.Mall, spec, fw); Vector3 On(float x, float y, float h) => al.Map(fw.ToModel(fc.At(x, y, h))); float c = fc.Wide / 2, d = fc.Back;
    void F(string n, Vector3 e, Vector3 a, float fov, bool dark = false) => views.Add(new() { Name = n, Eye = On(e.X, e.Y, e.Z), At = On(a.X, a.Y, a.Z), Fov = fov, Exposure = dark ? 5f : 1.05f, Night = dark });
    F("fc_top", new(c, d / 2 - 1, 105), new(c, d / 2 + 2, 0), 46); F("fc_air", new(c - 34, -34, 30), new(c + 3, d * .6f, 0), 50); F("fc_far", new(c + 62, -46, 46), new(c, d * .6f, 2), 48); F("fc_street", new(c - 16, -9, 2.2f), new(c + 6, d * .8f, 2.4f), 68); F("fc_plat", new(fc.Run0 - 5, fc.Kerb + 2.2f, 1.75f), new(fc.Run1, fc.Kerb + .6f, 1.9f), 70); F("fc_side", new(fc.Run0 - 3, fc.Kerb - 9, 3.0f), new(c + 4, fc.Kerb + 2, 1.7f), 62); F("fc_night", new(c - 24, -20, 14), new(c + 3, d * .6f, 0), 58, true); F("fc_square", new(-22, -2, 4.0f), new(6, d * .85f, 1.5f), 66);
}
Material[] day = null, night = null;
// "OV=x:y:z:x:y:z:angle:exposure:1 at night": from anywhere, in the station's own measures; for the pictures in the menu
if (Environment.GetEnvironmentVariable("OV") is string ov) foreach (string one in ov.Split('|')) { var q = one.Split(':').Select(float.Parse).ToArray(); views.Add(V(ov.Contains('|') ? "ov" + views.Count(w => w.Name.StartsWith("ov")) : "ov", new(q[0], q[1], q[2]), new(q[3], q[4], q[5]), q[6], q.Length > 7 ? q[7] : 1.05f, q.Length > 8 && q[8] > 0f)); }
foreach (var v in views.Where(v => want.Contains(v.Name) || v.Name.StartsWith("ov") && want.Contains("ov") || want[0] == "all"))
{
    var m = v.Night ? night ??= Materials.Make(true, spec.Look) : day ??= Materials.Make(false, spec.Look); double t0 = sw.Elapsed.TotalSeconds; string f = Path.Combine(dir, $"{v.Name}_{(args.Length > 7 && args[7] != "-" ? args[7] : radius == 0 ? "straight" : "R" + radius)}{(lod > 0 ? "_lod" + lod : "")}.png");
    new Tracer(st, bvh, m, signs, v).Render(W, W * 9 / 16, spp, f); Console.WriteLine($"{f}  {sw.Elapsed.TotalSeconds - t0:0.0} s");
}
