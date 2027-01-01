using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

/// <summary>
/// "seams &lt;folder&gt;": are the walls of one building round two tracks that cross closed, from the top of its hall up to the viaduct? Looks straight at the long walls
/// and at the end beside the shops, every 0.1 m, and tells where there is nothing in the line of the wall: up to 0.98.0 a corner was open where the tracks cross askew. Not over the lower tracks: there the building is open to its parts along them.
/// </summary>
static class SeamCheck
{
    public static int Run(string folder)
    {
        var files = Directory.GetFiles(folder, "*.txt").OrderBy(f => f).ToArray(); var said = new string[files.Length]; int seen = 0, bad = 0, lobbies = 0, askew = 0;
        System.Threading.Tasks.Parallel.For(0, files.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 5 }, i =>
        {
            StationShape s; try { s = StationShape.Parse(File.ReadAllText(files[i])); } catch (Exception e) when (e is InvalidDataException || e is ArgumentException || e is FormatException) { return; }
            // a crossing in two parts: the same as one building
            if (s.Cross != null && s.Cross.Around == null) { var lines = s.ToText().Replace("\r", "").Split('\n'); int at = Array.FindIndex(lines, t => t.StartsWith("cross ")); lines[at] += " wrap clear"; try { s = StationShape.Parse(string.Join("\n", lines)); } catch (Exception e) when (e is InvalidDataException || e is ArgumentException) { return; } }
            if (s.Cross?.Around == null || s.Cross.Kept.Ending != null) return; System.Threading.Interlocked.Increment(ref seen); if (s.Cross.Kept.Lobby != null && Skew(s) > 0.02f) System.Threading.Interlocked.Increment(ref askew); if (s.Cross.Kept.Lobby != null) System.Threading.Interlocked.Increment(ref lobbies);
            // the same with a building that goes on up to the shops
            if (s.Cross.Kept.Lobby == null && Longer(s) is StationShape more) { s = more; if (Environment.GetEnvironmentVariable("KEEP") is string keep) File.WriteAllText(Path.Combine(keep, Path.GetFileName(files[i])), s.ToText()); System.Threading.Interlocked.Increment(ref lobbies); if (Skew(s) > 0.02f) System.Threading.Interlocked.Increment(ref askew); }
            // where the track rises and falls again beside the piece of wall that fills the corner
            if (Environment.GetEnvironmentVariable("SHOW") == "rise" && s.Cross.Kept.Lobby != null) foreach (float x in new[] { s.Cross.Left0, s.Cross.Right1 }) { float a = s.Cross.Beyond(x, 0.05f), c = s.Cross.LobbyStart, ends = MathF.Max(s.Line.Rise(a), s.Line.Rise(c)), most = ends; for (int k = 1; k < 40; k++) most = MathF.Max(most, s.Line.Rise(a + (c - a) * k / 40f)); if (most - ends > 0.04f || Environment.GetEnvironmentVariable("ALL") != null) Console.WriteLine($"rise {most - ends:0.00} over {MathF.Abs(c - a):0.0} m, {a:0.0} to {c:0.0}, {s.Line.Rise(a):0.00} {s.Line.Rise(c):0.00}: {Path.GetFileName(files[i])}"); }
            var found = Holes(s); if (found.Count == 0) return; System.Threading.Interlocked.Increment(ref bad); said[i] = $"{Path.GetFileNameWithoutExtension(files[i])}: {string.Join("; ", found)}";
        });
        foreach (string t in said) if (t != null) Console.WriteLine(t); Console.WriteLine($"{seen} buildings round a crossing, {lobbies} up to the shops ({askew} of them askew), {bad} with a hole"); return bad;
    }

    static StationShape Longer(StationShape s)
    {
        float least = s.Cross.LobbyLeast; if (float.IsNaN(least) || s.Cross.Towards == 0) return null; var lines = s.ToText().Replace("\r", "").Split('\n'); int at = Array.FindIndex(lines, t => t.StartsWith("cross ")); string own = lines[at];
        foreach (float more in new[] { 0.3f, 4f }) foreach (string doors in new[] { "0:3:0:3", "0:3:0:0", "0:0:0:3", "0:0:0:0" }) { lines[at] = own + FormattableString.Invariant($" lobby:{least + s.Cross.Towards * more:0.##}:{doors}"); try { return StationShape.Parse(string.Join("\n", lines)); } catch (Exception e) when (e is InvalidDataException || e is ArgumentException) { } }
        return null;
    }

    static float Skew(StationShape s) { Cross c = s.Cross; return MathF.Max(MathF.Abs(c.LobbyStart - c.Beyond(c.Left0, 0.35f)), MathF.Abs(c.LobbyStart - c.Beyond(c.Right1, 0.35f))); }

    static List<string> Holes(StationShape s)
    {
        Cross c = s.Cross; int e = c.Towards; var r = new List<string>(); var m = ModernStation.Build(s, 0); var tree = new Bvh(m);
        // from one place to another as the station bends; heights are level ones, as those of the building
        (Vector3, Vector3) Between(Vector3 p, Vector3 q) { Vector3 At(Vector3 v) { v.Y -= s.Bent.Rise(v.Z); return s.Bent.Map(v); } Vector3 o = At(p), d = At(q) - o; d /= d.Length(); return (o, d + new Vector3(0.0001f, 0.0001f, 0.0001f)); }
        float low = s.Spec.Floor + 6.5f, hall = e * Viaduct.End(s.Extra), to = c.Kept.Lobby is Cross.Lobby l ? l.To : c.Middle != null ? c.Middle.Last : float.NaN;
        // what there is in the line of the wall: from 0.6 m before it to 0.9 m behind it
        void Look(string name, float a0, float a1, float from, Func<float, float> high, Func<float, float, (Vector3 O, Vector3 D)> ray)
        {
            // a hole has something over it and something under it: beside a narrow viaduct the walls end at the roof. And it is more than a line, as there is one beside the bars of a window
            const float step = 0.1037f; int open = 0; Vector3 p0 = new(float.MaxValue), p1 = new(float.MinValue); var column = new List<(int, Vector3)>(); var last = new HashSet<int>();
            for (float a = MathF.Min(a0, a1) + 0.12f; a < MathF.Max(a0, a1) - 0.1f; a += step)
            {
                column.Clear(); var now = new HashSet<int>(); bool under = false; int row = 0;
                for (float y = from; y < high(a) + 0.8f; y += step, row++)
                {
                    var (o, d) = ray(a, y); if (!tree.Hit(o, d, 1.5f, out _, out _, out _, out _)) { if (under) column.Add((row, o)); continue; }
                    under = true; if (column.Count > 1) foreach (var (n, p) in column) { now.Add(n); if (!last.Contains(n)) continue; open++; p0 = Vector3.Min(p0, p); p1 = Vector3.Max(p1, p); } column.Clear();
                }
                last = now;
            }
            if (open > 5) r.Add($"{name} {open * step * step:0.0} m2 at {p0:0.0} to {p1:0.0}");
        }
        float Deck(float x, float z) => (s.Plan.Tracks.Any(t => MathF.Abs(x - t) < Viaduct.DeckEdge) ? Viaduct.DeckUnder - 0.8f : Viaduct.Under) + s.Line.Rise(z) - 0.12f; float x0 = c.Left0, x1 = c.Right1;
        foreach (int g in new[] { -1, 1 })
        {
            float x = g > 0 ? x1 : x0; (Vector3, Vector3) Ray(float z, float y) => Between(new Vector3(x + g * 0.6f, y, z), new Vector3(x - g * 0.9f, y, z)); string side = g > 0 ? "right" : "left"; float near = c.Reaches(x, 0.45f); float High(float z) => Deck(x, z);
            if (e * (near - hall) > 0.3f) Look($"{side} wall of the hall", hall, near, low, High, Ray); if (float.IsNaN(to)) continue;
            float past = c.Beyond(x, 0.05f); if (c.Kept.Lobby != null && e * (to - past) > 0.3f) Look($"{side} wall beyond", past, to, low, High, Ray);
        }
        if (c.Kept.Lobby != null) Look("end", x0, x1, low, _ => Viaduct.DeckUnder + s.Line.Rise(to) - 0.12f, (x, y) => Between(new Vector3(x, y, to + e * 0.6f), new Vector3(x, y, to - e * 0.9f)));
        return r;
    }
}
