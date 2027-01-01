using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio.Preview;

/// <summary>Lays tracks beside a line as the game would keep them and looks whether the survey finds them again.</summary>
static class SurveyCheck
{
    static int s_Bad;
    static void Say(bool ok, string t) { if (!ok) s_Bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + t); }

    /// <summary>A track whose distance changes along the way, in edges of about 90 m as a player lays them.</summary>
    static IEnumerable<Survey.Lane> LayBent(Alignment a, Func<float, float> x, int id)
    {
        float h = a.Length / 2; var b = StationShape.Beside(a, x, -h - 20, h + 20, 30); for (int i = 0; i < b.Count; i += 4) yield return new() { A = b[i], B = b[i + 1], C = b[i + 2], D = b[i + 3], Id = id + i };
    }

    static IEnumerable<Survey.Lane> Lay(Alignment a, float x, int id, float from = -1e9f, float to = 1e9f, float up = 0, bool backwards = false)
    {
        float h = a.Length / 2; var b = StationShape.Beside(a, x, MathF.Max(from, -h - 20), MathF.Min(to, h + 20), 37);
        for (int i = 0; i < b.Count; i += 4) { Vector3 u = new(0, up, 0); yield return backwards ? new() { A = b[i + 3] + u, B = b[i + 2] + u, C = b[i + 1] + u, D = b[i] + u, Id = id + i } : new() { A = b[i] + u, B = b[i + 1] + u, C = b[i + 2] + u, D = b[i + 3] + u, Id = id + i }; }
    }

    /// <summary>A track whose rails lie higher than the line around one place, as the game lays them over a node between two slopes.</summary>
    static IEnumerable<Survey.Lane> Raised(Alignment a, float x, int id, float peak, float at)
    {
        float h = a.Length / 2 + 20, piece = 4; var b = StationShape.Beside(a, x, -h, h, piece); piece = 2 * h / (b.Count / 4); Vector3 Up(int i, int k) { float d = MathF.Abs(-h + piece * (i / 4 + k / 3f) - at) / 80; return b[i + k] + new Vector3(0, d < 1 ? peak * (1 - d * d) * (1 - d * d) : 0, 0); }
        for (int i = 0; i < b.Count; i += 4) yield return new() { A = Up(i, 0), B = Up(i, 1), C = Up(i, 2), D = Up(i, 3), Id = id + i };
    }

    static string T(IEnumerable<float> v) => string.Join(" ", v.Select(x => x.ToString("0.00")));

    /// <summary>At the end of a station on a net with several tracks: which rails to other tracks stay. "1>2 1>3": from the first track under the platforms to the second and the third behind them.</summary>
    static void Ends(string what, float[] at, int[] ways, float[] served, float[] split, string want, bool clear = false)
    {
        var w = new WideTrack(at.ToList()); foreach (float x in served) w.Serve(x); foreach (float x in split) w.Split(x); var got = new List<string>();
        for (int i = 0; i < at.Length; i++) for (int k = 0; k < at.Length; k++) { bool need = w.Needs(at[i], at[k], at.ToList(), ways.ToList(), clear); if (i == k) { if (!need) got.Add("no way straight on!"); } else if (need) got.Add($"{i + 1}>{k + 1}"); }
        string g = string.Join(" ", got); Say(g == want, $"ends of {what}: {g}" + (g == want ? "" : $", not {want}"));
    }

    public static void Run()
    {
        float[] four = { -6, -2, 2, 6 }, strip = { -9, -5, 5, 9 }, none = { }; int[] pairs = { -1, -1, 1, 1 };
        Ends("four tracks, two each way", four, pairs, new[] { -6f, 6 }, none, "1>2 1>3 4>2 4>3"); Ends("four tracks, in turns", four, new[] { -1, 1, -1, 1 }, new[] { -6f, 6 }, none, "1>2 4>3");
        Ends("four tracks, three one way", four, new[] { -1, -1, -1, 1 }, new[] { -6f, 6 }, none, "1>2 1>4 4>3"); Ends("four tracks, all one way", four, new[] { 1, 1, 1, 1 }, new[] { -6f, 6 }, none, "1>2 4>3");
        Ends("an island between the inner two", strip, pairs, new[] { -5f, 5 }, new[] { -5f }, "2>1 3>4"); Ends("an island and platforms outside", strip, pairs, new[] { -9f, -5, 5, 9 }, new[] { -5f }, "1>2 2>1 3>4 4>3");
        Ends("two tracks with a platform between them", new[] { -5f, 5 }, new[] { -1, 1 }, new[] { -5f, 5 }, new[] { -5f }, ""); Ends("two tracks with a platform between them, and room behind it", new[] { -5f, 5 }, new[] { -1, 1 }, new[] { -5f, 5 }, new[] { -5f }, "1>2 2>1", true); Ends("both ways, with a platform between them", new[] { -5f, 5 }, new[] { 0, 0 }, new[] { -5f, 5 }, new[] { -5f }, "", true);
        Ends("one way, with a platform between them", new[] { -5f, 5 }, new[] { 1, 1 }, new[] { -5f, 5 }, new[] { -5f }, "", true); Ends("an island between the inner two, and room", strip, pairs, new[] { -5f, 5 }, new[] { -5f }, "2>1 2>3 3>2 3>4", true);
        Ends("an island and platforms outside, and room", strip, pairs, new[] { -9f, -5, 5, 9 }, new[] { -5f }, "1>2 1>3 2>1 2>3 3>2 3>4 4>2 4>3", true); Ends("an island between two double tracks, and room", strip, new[] { -1, 1, -1, 1 }, new[] { -5f, 5 }, new[] { -5f }, "2>1 3>4", true);
        Ends("two tracks 6 m apart", new[] { -3f, 3 }, new[] { -1, 1 }, new[] { -3f, 3 }, none, "1>2 2>1"); Ends("three tracks", new[] { -4f, 0, 4 }, new[] { -1, 0, 1 }, new[] { -4f, 4 }, none, "1>2 3>2");
        void Further(string what, float free, float[] pieces, float aside, int want) { int got = WideTrack.Further(free, pieces, aside); Say(got == want, $"{what}: {got} pieces more" + (got == want ? "" : $", not {want}")); }
        EarCheck.Few(Say);
        Further("room behind the platform", 0, new[] { 66f, 66 }, 9.9f, 0); Further("a node 27 m behind it", 0, new[] { 27f, 66, 66 }, 9.9f, 1); Further("a node 27 m behind it, platforms end 30 m before the net does", 30, new[] { 27f, 66 }, 9.9f, 0);
        Further("two short pieces", 0, new[] { 20f, 20, 66 }, 9.9f, 2); Further("short pieces up to a switch", 0, new[] { 20f, 20 }, 9.9f, 0); Further("nothing behind it", 0, new float[0], 9.9f, 0); Further("only one short piece", 0, new[] { 27f }, 9.9f, 0);
        var odd = new WideTrack(new List<float> { -9, -5, 5 }); odd.Serve(-9); odd.Serve(-5); odd.Split(-5); var other = odd.For(true); var back = other.For(true);
        Say(T(other.At) == "-5.00 5.00 9.00" && !other.Serves(0) && other.Serves(1) && other.Serves(2) && T(back.At) == T(odd.At) && back.Serves(0) && !back.Serves(2)
            && other.Needs(1, 0, other.At, new List<int> { 1, -1, -1 }, true) && !other.Needs(1, 0, other.At, new List<int> { 1, -1, -1 }, false), "the tracks of a net laid the other way round");
        var at = new Vector3(-3900, 513, -370);
        var lines = new (string, List<Vector3>)[] { ("straight", FreeCheck.Drive(200, _ => 0, _ => 0, 20, at, .7f)), ("R300", FreeCheck.Drive(240, _ => 1 / 300f, _ => .015f, 20, at, 2.2f)), ("S", FreeCheck.Drive(480, s => MathF.Sin(s / 60) / 200, s => .01f * MathF.Sin(s / 90), 25, at, -1.1f)) };
        foreach (var (n, bz) in lines)
        {
            var a = new Alignment(bz); float h = a.Length / 2;
            void Case(string what, IEnumerable<Survey.Lane> lanes, bool beside, bool outside, float[] want, string platforms, bool blocked = false, float own = 2)
            {
                var s = new Survey(a, lanes.ToList()); var t = s.Tracks(beside, own: own); var curves = bz; var plan = s.Plan(t, outside, ref curves); string got = plan == null ? "none" : string.Join(" ", plan.Platforms.Select(p => (p.Island ? "I" : p.Left >= 0 ? "R" : "L")));
                bool ok = t.Count == want.Length && t.Zip(want).All(p => MathF.Abs(p.First.X - p.Second) < .03f) && got == platforms; float off = 0;
                if (plan != null)
                {
                    // the new line's tracks lie on the tracks that were found
                    var b = new Alignment(curves); for (int i = 0; i < t.Count; i++) for (float z = -h + 3; z < h - 3; z += 7) { var p = StationShape.ToMap(a, a.Map(new(Spread.Smooth(t[i].At, h - 1, z), 0, z))); float best = 9; for (float k = -b.Length / 2; k < b.Length / 2; k += .5f) { var q = StationShape.ToMap(b, b.With(plan).Map(new(plan.Tracks[i], 0, k))); var r = StationShape.ToMap(b, b.With(plan).Map(new(plan.Tracks[i], 0, k + .5f))) - q; float f = Math.Clamp(Vector3.Dot(p - q, r) / r.LengthSquared(), 0, 1); best = MathF.Min(best, Vector3.Distance(p, q + r * f)); } off = MathF.Max(off, best); }
                    if (off > .05f) ok = false; var shape = new StationShape("modern", curves, 1, true, StationSpec.UsualFloor, plan); if (StationShape.Parse(shape.ToText()).Name != shape.Name) ok = false;
                    var again = new Survey(shape.Line, lanes.ToList()); var ids = again.Lanes(plan, plan.Tracks); if (ids.Count == 0 || again.InTheWay(plan) != blocked) ok = false;
                    // the same from a hall that is not in the middle
                    foreach (float by in new[] { 12f, -20f, 30f })
                    {
                        var there = plan.Moved(by, 0f); if (there == null) { what += $" (no hall at {by:0})"; continue; }
                        var moved = new StationShape("modern", curves, 1, true, StationSpec.UsualFloor, there, at: MathF.Abs(by) < h - 10 ? by : 0f); var seen = new Survey(moved.Line, lanes.ToList());
                        if (!seen.Lanes(there, there.Tracks).OrderBy(v => v).SequenceEqual(ids.OrderBy(v => v)) || seen.InTheWay(there) != blocked) { ok = false; what += $" (another view from a hall at {by:0})"; }
                        float far = 0; for (int i = 0; i < there.Tracks.Length; i++) for (float z = -h + 3; z < h - 3; z += 5) far = MathF.Max(far, Vector3.Distance(StationShape.ToMap(moved.Line, moved.Bent.Map(new(there.Tracks[i], 0, z - by))), StationShape.ToMap(shape.Line, shape.Bent.Map(new(plan.Tracks[i], 0, z))))); if (far > .05f) { ok = false; what += $" (tracks {far:0.00} m off from a hall at {by:0})"; }
                    }
                    // the first survey may only be asked again as long as the line has stayed where it was
                    if (plan.Spread == null && s.InTheWay(plan) != blocked) { if (ReferenceEquals(curves, bz)) ok = false; else what += " (seen from the clicked track: in the way)"; }
                }
                Say(ok, $"{n}, {what}{(plan?.Spread != null ? $" (strays up to {plan.Spread.Off.Max(o => o.Max(MathF.Abs)):0.0} m)" : "")}{string.Concat(s.Missed.Select(m => $" [{m.Side} {m.Why} {m.Value:0.0} at {m.Z:0}]"))}: tracks {T(t.Select(r => r.X))} -> {got}, {off * 1000:0} mm off");
            }
            var two = Lay(a, -2, 0).Concat(Lay(a, 2, 1000, backwards: true)); var next = Lay(a, 14, 2000).Concat(Lay(a, 18, 3000, backwards: true));
            Case("a double track", two, true, true, new[] { -2f, 2 }, "L R"); Case("no platforms outside", two, true, false, new[] { -2f, 2 }, "none");
            Case("two double tracks 16 m apart", two.Concat(next), true, true, new[] { -2f, 2, 14, 18 }, "L I R"); Case("the same without the neighbours", two.Concat(next), false, true, new[] { -2f, 2 }, "L R"); Case("the same, islands only", two.Concat(next), true, false, new[] { -2f, 2, 14, 18 }, "I");
            Case("double tracks side by side", two.Concat(Lay(a, 6, 2000)).Concat(Lay(a, 10, 3000)), true, true, new[] { -2f, 2, 6, 10 }, "L R");
            Case("two single tracks 12 m apart", Lay(a, 0, 0).Concat(Lay(a, -12, 1000)), true, true, new[] { -12f, 0 }, "I"); Case("a single track", Lay(a, 0, 0), true, true, new[] { 0f }, "R");
            Case("a neighbour 24 m away", two.Concat(Lay(a, 26, 2000)), true, true, new[] { -2f, 2 }, "L R"); Case("a neighbour 1 m higher", two.Concat(Lay(a, 14, 2000, up: 1)), true, true, new[] { -2f, 2 }, "L R");
            Case("a neighbour that ends halfway", two.Concat(Lay(a, 14, 2000, to: 20)), true, true, new[] { -2f, 2 }, "L R");
            var side = Enumerable.Range(0, 6).SelectMany(i => { float z0 = -h + i * a.Length / 6, z1 = z0 + a.Length / 6; Vector3 P(float z) => StationShape.ToMap(a, a.Map(new(12 + (z + h) * .03f, 0, z))); var p = P(z0); var q = P(z1); return new[] { new Survey.Lane { A = p, B = Vector3.Lerp(p, q, 1 / 3f), C = Vector3.Lerp(p, q, 2 / 3f), D = q, Id = 5000 + i } }; });
            Case("a neighbour that runs away", two.Concat(side), true, true, n != "straight" ? new[] { -2f, 2 } : new[] { -2f, 2, 12 + h * .03f }, n != "straight" ? "L R" : "L I");
            // two double tracks whose distance changes, as in the user's picture: 10 m at one end, more at the other
            float Out(float z) => 14 + 6 * z / (2 * h); float Bow(float z) => 13 + 3 * MathF.Pow(z / h, 2);
            Case("a double track that slowly runs apart", two.Concat(LayBent(a, z => Out(z), 2000)).Concat(LayBent(a, z => Out(z) + 4, 3000)), true, true, new[] { -2f, 2, 14, 18 }, "L I R");
            Case("one that bows out, on the left", two.Concat(LayBent(a, z => -Bow(z), 2000)).Concat(LayBent(a, z => -Bow(z) - 4, 3000)), true, true, new[] { -17f, -13, -2, 2 }, "L I R");
            Case("a double track down to 6.4 m", two.Concat(LayBent(a, z => 13.4f - 5 * z / h, 2000)).Concat(LayBent(a, z => 17.4f - 5 * z / h, 3000)), true, true, new[] { -2f, 2, 13.4f, 17.4f }, "L I R");
            // the user's second picture: 11 m in the middle, and towards one end the tracks close in with a curve of 200 m radius
            float Close(float z) => 13 - MathF.Pow(MathF.Max(0, 42 - (z + h)), 2) / 400;
            Case("a double track that closes in with a curve", two.Concat(LayBent(a, Close, 2000)).Concat(LayBent(a, z => Close(z) + 4, 3000)), true, true, new[] { -2f, 2, 13, 17 }, "L I R");
            Case("one that comes too near", two.Concat(LayBent(a, z => 13 + 8 * z / h, 2000)), true, true, new[] { -2f, 2 }, "L R", true);
            Case("one that turns away at the end", two.Concat(LayBent(a, z => 13 + (z > h - 30 ? (z - h + 30) * .3f : 0), 2000)), true, true, new[] { -2f, 2 }, "L R");
            // nets with several tracks, as players build them with other mods: all of them belong to the station, wanted neighbours or not
            IEnumerable<Survey.Lane> Net(params float[] x) => x.SelectMany((v, i) => Lay(a, v, 1000 * i, backwards: i % 2 == 1));
            Case("four tracks on one net", Net(-6, -2, 2, 6), false, true, new[] { -6f, -2, 2, 6 }, "L R", own: 6); Case("four tracks, no platforms outside", Net(-6, -2, 2, 6), false, false, new[] { -6f, -2, 2, 6 }, "none", own: 6);
            Case("four tracks with a strip of 4 m", Net(-8, -4, 4, 8), false, true, new[] { -8f, -4, 4, 8 }, "L R", own: 8); Case("four tracks with a strip of 6 m", Net(-9, -5, 5, 9), false, true, new[] { -9f, -5, 5, 9 }, "L I R", own: 9); Case("the same, islands only", Net(-9, -5, 5, 9), false, false, new[] { -9f, -5, 5, 9 }, "I", own: 9);
            Case("three tracks on one net", Net(-4, 0, 4), false, true, new[] { -4f, 0, 4 }, "L R", own: 4); Case("six tracks on one net", Net(-10, -6, -2, 2, 6, 10), false, true, new[] { -10f, -6, -2, 2, 6, 10 }, "L R", own: 10);
            Case("two tracks with a strip of 6 m", Net(-5, 5), false, true, new[] { -5f, 5 }, "I", own: 5); Case("three tracks, not in the middle", Net(-5, -1, 3), false, true, new[] { -5f, -1, 3 }, "L R", own: 5); Case("one track, not in the middle", Net(1.5f), false, true, new[] { 1.5f }, "R");
            Case("four tracks and a double track 14 m away", Net(-6, -2, 2, 6).Concat(Lay(a, 20, 7000)).Concat(Lay(a, 24, 8000)), true, true, new[] { -6f, -2, 2, 6, 20, 24 }, "L I R", own: 6); Case("the same without the neighbours", Net(-6, -2, 2, 6).Concat(Lay(a, 20, 7000)).Concat(Lay(a, 24, 8000)), false, true, new[] { -6f, -2, 2, 6 }, "L R", own: 6);
            // rails that lie off the line of their net over a node between two slopes, see RailHeight.cs
            foreach (float peak in new[] { .2f, .34f, -.34f, .6f, -.6f, .95f, 1.4f }) foreach (float where in new[] { h - 21, 0f, -h + 6 }) foreach (bool more in new[] { false, true })
            {
                var lanes = Raised(a, -2, 0, peak, where).Concat(Raised(a, 2, 1000, peak, where)); if (more) lanes = lanes.Concat(Raised(a, 14, 2000, peak, where)).Concat(Raised(a, 18, 3000, peak, where));
                float[] want = more ? new[] { -2f, 2, 14, 18 } : new[] { -2f, 2 }; var s = new Survey(a, lanes.ToList()); int found = s.Tracks(true).Count; bool far = MathF.Abs(peak) > Survey.Uneven, ok = far ? found == 0 || where != 0f : found == want.Length; string text = $"found {found}";
                bool Right(List<Survey.Run> t) => t.Count == want.Length && t.Zip(want).All(p => MathF.Abs(p.First.X - p.Second) < .03f);
                var on = s.OnRails(2, out var line); if (on == null) ok = false;
                else
                {
                    var b = new Alignment(line); float left = on.Rails(2).Max(MathF.Abs), aside = 0; for (float z = -h; z <= h; z += 1.7f) { Vector3 p = StationShape.ToMap(a, a.Map(new(0, 0, z))), q = StationShape.ToMap(b, b.Map(new(0, 0, z * b.Length / a.Length))); aside = MathF.Max(aside, new Vector2(p.X - q.X, p.Z - q.Z).Length()); }
                    var t = on.Tracks(true); var plan = on.Plan(t, true, ref line); var shape = plan == null ? null : new StationShape("modern", line, plan: plan); if (!Right(t) || left > .02f || aside > .02f || shape == null || StationShape.Parse(shape.ToText()).Name != shape.Name) ok = false; text += $", on the rails {t.Count}, {left * 1000:0} mm off them, {aside * 1000:0} mm aside";
                }
                var kept = s.Again(); bool may = kept.Allow(2); if (may != MathF.Abs(peak) <= Survey.MostAllowed) ok = false; if (may) { var t = kept.Tracks(true); var same = bz; if (!Right(t) || kept.Plan(t, true, ref same) == null) ok = false; text += $", line kept {t.Count}"; }
                if (s.Tracks(true).Count != found) ok = false; Say(ok, $"{n}, rails {peak:0.00} m off at {where:0}, {want.Length} tracks: {text}");
            }
            Say(new Survey(a, Lay(a, -2, 0).Concat(Lay(a, 2, 1000)).ToList()).OnRails(2, out _) == null && !new Survey(a, Lay(a, -2, 0).Concat(Lay(a, 2, 1000)).ToList()).Allow(2), $"{n}: rails on the line, nothing to do");
            // the fence beside an island station leaves room for a track that comes near, and only there
            {
                var apart = Lay(a, -6, 0).Concat(Lay(a, 6, 1000)).ToList(); var isle = new Layout(new[] { -6f, 6 }, false, false, null, Layout.UsualRoom); Say(new Survey(a, apart).Open(isle).Count == 0, $"{n}: a fence all along");
                var gaps = new Survey(a, apart.Concat(Lay(a, 9.6f, 2000, 20))).Open(isle); Say(gaps.Count == 1 && gaps[0].Side == 1 && gaps[0].From >= 5 && gaps[0].From <= 22 && gaps[0].To >= h - 5, $"{n}: no fence where a track is, {string.Join(" ", gaps.Select(g => g.Side + ":" + g.From + ":" + g.To))}");
                Say(new Survey(a, apart.Concat(Lay(a, 13f, 2000, 20))).Open(isle).Count == 0, $"{n}: a track farther out"); Say(new Survey(a, apart.Concat(Lay(a, 9.6f, 2000))).Open(Layout.Double).Count == 0, $"{n}: platforms outside, no fence");
                var d = new Dress { Doors = true }; d.Open.AddRange(gaps); d.Open.Add(new Dress.Gap(-1, -20, -3)); Say(Dress.Parse(d.ToText()).ToText() == d.ToText(), $"{n}: {d.ToText()}");
            }
            // one cutting behind the ends, or earth between the tracks
            {
                var isle = new Layout(new[] { -6f, 6 }, false, false, null, Layout.UsualRoom); Vector3 On(float x, float z) => StationShape.ToMap(a, a.Map(new(x, 0, z)));
                Survey.Lane S(float x0, float x1, float z0, float z1, int id) => new() { A = On(x0, z0), B = On(x0, z0 + (z1 - z0) / 3), C = On(x1, z1 - (z1 - z0) / 3), D = On(x1, z1), Id = id };
                IEnumerable<Survey.Lane> Two(int left, int right, float from, float to) => new[] { S(-6, -6, from, to, left), S(6, 6, from, to, right) }; float m = a.Z1 + .5f;
                void Is(string what, ulong want, IEnumerable<Survey.Lane> lanes, IEnumerable<Survey.Lane> laid = null) { var (p, q) = new Survey(a, lanes.ToList()) { Laid = laid?.ToList() }.Together(isle); Say(q == want && p == 0, $"{n}: behind the end, {what}: {p} {q}"); }
                Is("one net", 1, Two(5, 5, m - 9, m + 20)); Is("two nets", 0, Two(5, 6, m - 9, m + 20)); Is("nothing", 0, Two(5, 5, m - 20, m)); Is("a joint that will be another", 1, Two(5, 5, m - 20, m), Two(7, 7, m - 8, m + 8));
                foreach (float aside in new[] { 1f, 2, 4, -4 }) { var joint = new[] { S(-6, -6, m - 8, m + 8, 7), S(6, 6 + aside, m - 8, m + 8, 7) }; Is($"a joint where one goes {aside} m aside", 1, Two(5, 5, m - 20, m), joint); Is($"two joints, one goes {aside} m aside", 0, Two(5, 6, m - 20, m), new[] { joint[0], S(6, 6 + aside, m - 8, m + 8, 8) }); }
                { var (p, q) = new Survey(a, new[] { S(-2, 2.3f, m - 24, m + 3, 5), S(2, 2, m - 24, m + 20, 6) }.ToList()).Together(Layout.Double); Say(p == 0 && q == 0, $"{n}: behind the end, a track that comes over to another net: {p} {q}"); }
                { var close = new Layout(new[] { -2.5f, 2.5f }, true, true); var (p, q) = new Survey(a, Lay(a, -2.5f, 5, a.Z1 - 27).Concat(Lay(a, 2.5f, 900, a.Z1 - 27)).ToList()).Together(close); Say(p == 0 && q == 0, $"{n}: behind the end, two nets that begin 27 m before it: {p} {q}"); }
                Is("a net across", 0, Two(5, 5, m - 20, m), new[] { S(-12, 4, m - 4, m + 12, 9), S(-1, 15, m - 4, m + 12, 9) });
            }
            // the way back from the map, and stations on each other
            var sv = new Survey(a); float worst = 0; foreach (float x in new[] { -30f, -4, 0, 7, 30 }) for (float z = -h; z <= h; z += 3.3f) { bool f = sv.Locate(StationShape.ToMap(a, a.Map(new(x, 1.5f, z))), out float gx, out float up, out float gz, .5f); worst = MathF.Max(worst, f ? MathF.Max(MathF.Abs(gx - x), MathF.Max(MathF.Abs(gz - z), MathF.Abs(up - 1.5f))) : 9); }
            Say(worst < .05f, $"{n}: places found again within {worst * 1000:0} mm"); Say(!sv.Locate(StationShape.ToMap(a, a.Map(new(0, 0, h + 5))), out _, out _, out _), $"{n}: beyond the end");
            Alignment Part(float x, float z0, float z1) => new(StationShape.Beside(a, x, z0, z1)); var w = Layout.Double; var isl = Layout.Choose(new[] { -6f, 6 }, true);
            Say(Survey.Overlap(Part(0, -h, 10), w, Part(0, 0, h), w), $"{n}: overlapping stations"); Say(!Survey.Overlap(Part(0, -h, -1), w, Part(0, 1, h), w), $"{n}: one after the other"); Say(!Survey.Overlap(Part(0, -h, h), w, Part(20, -h, h), w), $"{n}: side by side, 20 m"); Say(Survey.Overlap(Part(0, -h, h), w, Part(12, -h, h), isl), $"{n}: side by side, 12 m");
        }
        Console.WriteLine(s_Bad == 0 ? "all ok" : s_Bad + " FAILED");
    }
}
