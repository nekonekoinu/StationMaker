using System;
using System.Collections.Generic;
using System.Linq;

namespace StationStudio.Preview;

/// <summary>Joints of nets with several tracks: which of the game's rails stay.</summary>
static class StraightCheck
{
    // tracks as "b 4.0 a", seen on the way on through the joint: b comes against, a goes along, t both
    static (float[] At, int[] Ways) Net(string s)
    {
        string[] w = s.Split(' '); var at = new List<float> { 0f }; var ways = new List<int>();
        for (int i = 0; i < w.Length; i++) if (i % 2 == 0) ways.Add(w[i] == "a" ? 1 : w[i] == "b" ? -1 : 0); else at.Add(at[^1] + float.Parse(w[i], System.Globalization.CultureInfo.InvariantCulture));
        // from the line it is laid along: the track in the middle, or the middle of the gap there, whatever the other gaps are; see TrackKind.Parts
        int c = at.Count; float m = c % 2 == 1 ? at[c / 2] : (at[c / 2 - 1] + at[c / 2]) / 2; return (at.Select(x => x - m).ToArray(), ways.ToArray());
    }

    /// <summary>As the game has them: from every track trains come on to every one of another arm that they leave on; once where both go both ways.</summary>
    static List<Straight.Rail> All(List<Straight.Arm> arms)
    {
        var r = new List<Straight.Rail>();
        for (int a = 0; a < arms.Count; a++) for (int b = 0; b < arms.Count; b++) for (int i = 0; a != b && i < arms[a].At.Length; i++) for (int j = 0; j < arms[b].At.Length; j++)
            if (arms[a].Ways[i] >= 0 && arms[b].Ways[j] <= 0 && !(arms[a].Ways[i] == 0 && arms[b].Ways[j] == 0 && a > b)) r.Add(new Straight.Rail(a, i, b, j));
        return r;
    }

    static List<Straight.Arm> Two(string left, string right)
    {
        var (la, lw) = Net(left); var (ra, rw) = Net(right);
        return new List<Straight.Arm> { new(la.Zip(lw)), new(ra.Zip(rw).Select(x => (-x.First, -x.Second))) };
    }

    /// <summary>"1-1 2-2": pairs of tracks, counted from the left on both sides.</summary>
    static string Kept(List<Straight.Arm> arms, out int of)
    {
        var rails = All(arms); of = rails.Count; bool[] k = Straight.Keep(arms, rails); int w = arms[1].At.Length;
        return string.Join(" ", rails.Where((_, i) => k[i]).Select(r => r.Arm == 0 ? (r.Track + 1, w - r.OtherTrack) : (r.OtherTrack + 1, w - r.Track)).Distinct().OrderBy(x => x).Select(x => x.Item1 + "-" + x.Item2));
    }

    public static int Run(bool tell)
    {
        int bad = 0, n = 0; void Must(bool ok, string what) { n++; if (!ok) { bad++; if (bad < 30) Console.WriteLine("FAIL " + what); } }
        foreach (var (l, r, want) in new[] {
            ("b 4.0 a 9.9 b 4.0 a", "b 4.0 a 4.0 b 4.0 a", "1-1 2-2 3-3 4-4"),       // the picture the player sent
            ("b 4.0 b 9.9 a 4.0 a", "b 4.0 b 4.0 a 4.0 a", "1-1 2-2 3-3 4-4"),
            ("t 4.0 t 9.9 t 4.0 t", "t 4.0 t 4.0 t 4.0 t", "1-1 2-2 3-3 4-4"),
            ("t 4.0 t 4.0 t 4.0 t", "b 4.0 b 4.0 a 4.0 a", "1-1 2-2 3-3 4-4"),
            ("b 4.0 b 4.0 a 4.0 a", "b 4.0 a", "1-1 2-1 3-2 4-2"),
            ("b 4.0 a", "b 4.0 b 4.0 a 4.0 a", "1-1 1-2 2-3 2-4"),
            ("b 4.0 t 4.0 a", "b 4.0 b 4.0 a 4.0 a", "1-1 2-2 2-3 3-4"),            // the one in the middle can be used both ways
            ("t 4.0 t 4.0 t 4.0 t", "b 4.0 a", "1-1 2-1 3-2 4-2"),
            ("t", "b 4.0 b 4.0 a 4.0 a", "1-1 1-2 1-3 1-4"),
            ("b 4.0 a", "b 9.6 a", "1-1 2-2"),
            ("a 4.0 a", "a 4.0 a 4.0 a", "1-1 1-2 2-3|1-1 2-2 2-3"),
        })
        { string got = Kept(Two(l, r), out int of); if (tell) Console.WriteLine($"{l}  >  {r}: {got}  (of {of})"); Must(want.Split('|').Contains(got), $"{l} > {r}: {got}, not {want}"); }
        { string got = Kept(Two("b 4.0 b 4.0 a 4.0 a", "b 4.0 a 4.0 b 4.0 a"), out int of); if (tell) Console.WriteLine($"another order: {got}  (of {of})"); }

        var rnd = new Random(7); int crossing = 0, alike = 0, junctions = 0;
        for (int k = 0; k < 30000; k++)
        {
            string Any() { int c = rnd.Next(1, 7), p = rnd.Next(5); return string.Join(" ", Enumerable.Range(0, c).Select(i => (i > 0 ? (rnd.Next(2) == 0 ? "4.0 " : (4 + rnd.Next(120) / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ") : "") + (p == 0 ? "t" : p == 1 ? (i % 2 == 0 ? "b" : "a") : p == 2 ? (i < c / 2 ? "b" : "a") : p == 3 ? "a" : "abt"[rnd.Next(3)].ToString()))); }
            string l = Any(), r = Any(); var arms = Two(l, r); bool three = rnd.Next(4) == 0;
            if (three) { var (at, w) = Net(Any()); arms.Add(new(at.Zip(w))); junctions++; }
            var rails = All(arms); if (rails.Count == 0) continue;
            bool[] keep = Straight.Keep(arms, rails);
            // no track without rails that had some
            foreach (var t in rails.SelectMany(x => new[] { (x.Arm, x.Track), (x.Other, x.OtherTrack) }).Distinct())
                Must(rails.Where((_, i) => keep[i]).Any(x => (x.Arm, x.Track) == t || (x.Other, x.OtherTrack) == t), $"track {t} is left alone: {l} > {r}{(three ? " and a third" : "")}");
            Must(Straight.Keep(arms, rails).SequenceEqual(keep), "the same again");
            // the same for whoever looks from the other side
            if (three) continue;
            var turned = new List<Straight.Arm> { arms[1], arms[0] }; var back = rails.Select(x => new Straight.Rail(1 - x.Arm, x.Track, 1 - x.Other, x.OtherTrack)).ToList();
            Must(Straight.Keep(turned, back).Count(x => x) == keep.Count(x => x), $"as many from the other side: {l} > {r}");
            int wide = arms[1].At.Length; var pairs = rails.Where((_, i) => keep[i]).Select(x => x.Arm == 0 ? (A: x.Track, B: wide - 1 - x.OtherTrack) : (A: x.OtherTrack, B: wide - 1 - x.Track)).ToList();
            bool cross = pairs.Any(p => pairs.Any(q => p.A < q.A && p.B > q.B));
            var lw = Net(l).Ways; var rw = Net(r).Ways;
            if (lw.SequenceEqual(rw)) { alike++; Must(pairs.Count == lw.Length && pairs.All(p => p.A == p.B), $"alike, so straight on: {l} > {r}"); }
            // ways in halves on both sides, or all the same: never across
            bool Halves(int[] w) { int f = Array.FindIndex(w, x => x == 1); return !w.Contains(0) && w.Contains(1) && w.Contains(-1) && w.Skip(f).All(x => x == 1); }
            if (Halves(lw) && Halves(rw) || lw.All(x => x == 1) && rw.All(x => x == 1) || lw.All(x => x == 0) || rw.All(x => x == 0)) Must(!cross, $"needless crossing: {l} > {r}");
            if (cross) crossing++;
        }
        // the ends of stations: the tracks under the platforms can be used both ways there
        int ends = 0;
        for (int k = 0; k < 20000; k++)
        {
            string Any() { int c = rnd.Next(1, 7), p = rnd.Next(5); return string.Join(" ", Enumerable.Range(0, c).Select(i => (i > 0 ? (rnd.Next(2) == 0 ? "4.0 " : (4 + rnd.Next(120) / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ") : "") + (p == 0 ? "t" : p == 1 ? (i < c / 2 ? "b" : "a") : p == 2 ? (i % 2 == 0 ? "b" : "a") : p == 3 ? "a" : "abt"[rnd.Next(3)].ToString()))); }
            string l = Any(), r = Any(); var laid = Two(l, r); var now = new List<Straight.Arm> { new(laid[0].At.Select(x => (x, 0))), laid[1] }; int station = rnd.Next(2); if (station == 1) { laid.Reverse(); now.Reverse(); }
            var rails = All(now); var stops = laid[station].At.Select(_ => rnd.Next(3) > 0).ToArray(); bool[] keep = StationEnd.Keep(laid, rails, station, i => stops[i]), plain = Straight.Keep(laid, rails);
            string what = $"{l} > {r}, platforms at {string.Join("", stops.Select(x => x ? 1 : 0))}"; (int I, int O) Of(Straight.Rail x) => x.Arm == station ? (x.Track, x.OtherTrack) : (x.OtherTrack, x.Track);
            Must(rails.Select((_, i) => !plain[i] || keep[i]).All(x => x), "goes on as at any joint: " + what);
            foreach (var t in rails.SelectMany(x => new[] { (x.Arm, x.Track), (x.Other, x.OtherTrack) }).Distinct()) Must(rails.Where((_, i) => keep[i]).Any(x => (x.Arm, x.Track) == t || (x.Other, x.OtherTrack) == t), $"track {t} is left alone at the end of a station: {what}");
            for (int i = 0; i < stops.Length; i++)
            {
                var on = rails.Where((x, n2) => keep[n2] && Of(x).I == i).Select(x => laid[1 - station].Ways[Of(x).O]).ToList(); int more = rails.Where((x, n2) => keep[n2] && !plain[n2] && Of(x).I == i).Count();
                if (stops[i]) foreach (int w in new[] { 1, -1 }) if (laid[1 - station].Ways.Any(x => x == 0 || x == w)) Must(on.Any(x => x == 0 || x == w), $"trains {(w > 0 ? "come" : "leave")} at track {i + 1}: {what}");
                Must(StationEnd.Stuck(laid, rails.Where((_, n2) => keep[n2]).ToList(), station, i2 => stops[i2]).Count == 0, "trains are stuck: " + what);
                Must(more <= (stops[i] ? 1 : 0), $"{more} more rails than needed at track {i + 1}: {what}");
            }
            ends++;
        }
        foreach (var (l, r, on, want) in new[] {
            ("b 4.0 a", "b 4.0 b 4.0 a 4.0 a", "11", "1-1 1-2 1-3 2-2 2-3 2-4"), ("b 9.9 a", "b 4.0 a", "11", "1-1 1-2 2-1 2-2"),
            ("a 4.0 b 9.9 a 4.0 b 4.0 a 4.0 b", "a 4.0 b 9.9 a 4.0 b", "111001", ""),       // the picture the player sent: platforms on four of six, dead end behind them
            ("b 4.0 a 9.9 b 4.0 a 4.0 b 4.0 a", "b 4.0 a 9.9 b 4.0 a", "110011", ""), ("b 4.0 a 4.0 b 4.0 a", "b 4.0 a 9.9 b 4.0 a", "1001", "1-1 1-2 2-2 3-3 4-3 4-4") })
        {
            var laid = Two(l, r); var now = new List<Straight.Arm> { new(laid[0].At.Select(x => (x, 0))), laid[1] }; var rails = All(now); bool[] k2 = StationEnd.Keep(laid, rails, 0, i => on[i] == '1'); int w = laid[1].At.Length;
            string got = string.Join(" ", rails.Where((_, i) => k2[i]).Select(x => x.Arm == 0 ? (x.Track + 1, w - x.OtherTrack) : (x.OtherTrack + 1, w - x.Track)).Distinct().OrderBy(x => x).Select(x => x.Item1 + "-" + x.Item2));
            var plain = Straight.Keep(laid, rails); int stuck = StationEnd.Stuck(laid, rails.Where((_, i) => plain[i]).ToList(), 0, i => on[i] == '1').Count;
            if (tell) Console.WriteLine($"end of a station {l}  >  {r}: {got}  (of {rails.Count}; {stuck} tracks stuck without those to go back on)"); if (want != "") Must(got == want, $"end of a station {l} > {r}: {got}, not {want}");
        }
        Must(StationEnd.Alike(Two("b 4.0 a", "b 4.0 a")[0], Two("b 4.0 a", "b 4.0 a")[1]) && !StationEnd.Alike(Two("b 4.0 a 9.9 b", "b 9.9 a 4.0 b")[0], Two("b 4.0 a 9.9 b", "b 9.9 a 4.0 b")[1]), "alike or not");
        { var d = Dress.Parse("doors through"); Must(d.Through && d.Any && d.ToText() == "doors through" && !Dress.Parse("doors").Through, "the word in the record"); }
        // crossovers
        foreach (var (net, want) in new[] { ("b 4.0 b 4.0 a 4.0 a", "1-2 3-4"), ("b 4.0 a 4.0 b 4.0 a", "1-3 2-4"), ("b 4.0 t 4.0 a", "1-2 2-3"), ("t 4.0 t 4.0 t", "1-2 2-3"), ("b 4.0 a", ""), ("a 4.0 a", "1-2"), ("a 4.0 t 4.0 a", "1-2 2-3"), ("b 4.0 b 4.0 b 4.0 a 4.0 a 4.0 a", "1-2 2-3 4-5 5-6") })
        { string got = string.Join(" ", Crossover.Choices(Net(net).Ways).Select(p => $"{p.A + 1}-{p.B + 1}")); if (tell) Console.WriteLine($"to change between in {net}: {got}"); Must(got == want, $"{net}: {got}, not {want}"); }
        for (int k = 0; k < 20000; k++)
        {
            int c = rnd.Next(2, 7); var ways = Enumerable.Range(0, c).Select(_ => rnd.Next(3) - 1).ToArray(); var at = Enumerable.Range(0, c).Select(i => i * 4f - (c - 1) * 2f).ToArray();
            string said = string.Join("", ways.Select(w => w == 0 ? "t" : w > 0 ? "a" : "b"));
            var arms = new List<Straight.Arm> { new(at.Zip(ways)), new(at.Zip(ways).Select(x => (-x.First, -x.Second))) }; int first = rnd.Next(2); if (first == 1) arms.Reverse();
            var choices = Crossover.Choices(ways); var pairs = choices.Where(_ => rnd.Next(3) > 0).ToList(); int shape = rnd.Next(1, 4); var rails = All(arms);
            bool[] keep = Crossover.Keep(arms, rails, first, shape, pairs)!;
            var got = rails.Where((_, i) => keep[i]).Select(x => x.Arm == first ? (From: x.Track, To: c - 1 - x.OtherTrack) : (From: x.OtherTrack, To: c - 1 - x.Track)).Distinct().ToHashSet();
            var want = Enumerable.Range(0, c).Select(i => (From: i, To: i)).Concat(pairs.SelectMany(p => new[] { (p.A, p.B, S: 1), (p.B, p.A, S: 2) }).Where(p => (shape & p.S) != 0).Select(p => (From: p.Item1, To: p.Item2))).ToHashSet();
            Must(got.SetEquals(want), $"crossover {said} shape {shape} pairs {string.Join(" ", pairs)}: {string.Join(" ", got)}");
            // whoever can change at all has somebody to change to, and all that go the same way can be reached
            for (int i = 0; i < c; i++) Must(choices.Any(p => p.A == i || p.B == i) == Enumerable.Range(0, c).Any(j => j != i && Crossover.Can(ways[i], ways[j])), $"track {i} of {said}");
            foreach (int d in new[] { 1, -1 })
            {
                var with = Enumerable.Range(0, c).Where(i => ways[i] == 0 || ways[i] == d).ToList(); if (with.Count < 2) continue;
                var seen = new HashSet<int> { with[0] }; bool more = true;
                while (more) { more = false; foreach (var (a, b) in choices) if (with.Contains(a) && with.Contains(b) && seen.Contains(a) != seen.Contains(b)) { seen.Add(a); seen.Add(b); more = true; } }
                Must(seen.Count == with.Count, $"not all of one direction can be reached: {said}");
            }
        }
        Console.WriteLine($"joints of tracks: {n - bad}/{n}; {alike} alike, {junctions} with three arms, {crossing} where the ways are in another order and some have to cross");
        return bad == 0 ? 0 : 1;
    }
}
