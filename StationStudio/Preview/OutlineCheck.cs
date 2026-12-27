using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using StationStudio;

/// <summary>"outline": the closed line around every station of a folder: is it simple, does it hold all of the station, and how much more than that?</summary>
static class OutlineCheck
{
    public static void Run(string folder, string svg)
    {
        var lines = new List<string>(); int bad = 0; var pictures = new List<(string, Vector2[], Vector2[])>(); object key = new object();
        Parallel.ForEach(Directory.GetFiles(folder, "*Shape*.txt"), new ParallelOptions { MaxDegreeOfParallelism = 12 }, file =>
        {
            StationShape s; try { s = StationShape.Parse(File.ReadAllText(file)); } catch (Exception e) { lock (key) lines.Add("cannot be read " + Path.GetFileName(file) + " " + e.Message); return; }
            if (!s.Works) return; var clock = Stopwatch.StartNew(); var foot = new Crossing.Footing(s); long a = clock.ElapsedMilliseconds; Vector2[] r = Outline.Of(s); long b = clock.ElapsedMilliseconds - a;
            int missed = foot.High.Keys.Count(c => !Near(r, new Vector2(c.Item1 + 0.5f, c.Item2 + 0.5f))); bool simple = Outline.Simple(r); float area = Outline.Area(r); int below = 0, under = 0;
            if (s.Cross != null) foreach (var o in s.Cross.Lower.Bent is Alignment l ? Enumerable.Range(0, 40).Select(i => StationShape.ToMap(l, l.Map(new Vector3(0f, 0f, l.Z0 + (l.Z1 - l.Z0) * (i + 0.5f) / 40f)))) : null) { under++; if (Near(r, new Vector2(o.X, o.Z))) below++; }
            if (s.Cross != null)
            {
                // the lower station by itself; and how many cells of 8 m beside the two get free that the box around them took
                Vector2[] l2 = Outline.Of(s.Cross.Lower); bool good = l2 != null && l2.Length >= 3 && Outline.Simple(l2) && Outline.Area(l2) < area; if (!good) lock (key) bad++;
                var w2 = new Walkways(s); float c2 = MathF.Cos(w2.Heading), n2 = MathF.Sin(w2.Heading); Vector2 Own(Vector2 p) { Vector2 d = p - new Vector2(w2.Origin.X, w2.Origin.Z); return new Vector2(d.X * c2 - d.Y * n2, d.X * n2 + d.Y * c2); }
                Vector2[] u = r.Select(Own).ToArray(), g = l2.Select(Own).ToArray(); int all = 0, high = 0, ground = 0;
                for (float x = u.Min(p => p.X) + 4f; x < u.Max(p => p.X); x += 8f) for (float z = u.Min(p => p.Y) + 4f; z < u.Max(p => p.Y); z += 8f) { all++; if (Outline.Inside(g, new Vector2(x, z))) ground++; else if (Outline.Inside(u, new Vector2(x, z))) high++; }
                lock (key) lines.Add($"{Path.GetFileNameWithoutExtension(file).Split(' ').Last()} crossing: lower one good {good}; of {all} cells in the box {ground} on the lower station, {high} under the upper one, {all - ground - high} free");
            }
            var walk = new Walkways(s); Vector2 T(Vector2 p) { Vector2 d = p - new Vector2(walk.Origin.X, walk.Origin.Z); float c = MathF.Cos(walk.Heading), n = MathF.Sin(walk.Heading); return new Vector2(d.X * c - d.Y * n, d.X * n + d.Y * c); }
            var turned = r.Select(T).ToArray(); float box = (turned.Max(p => p.X) - turned.Min(p => p.X)) * (turned.Max(p => p.Y) - turned.Min(p => p.Y));
            lock (key) { if (!simple || missed > 0 || !(area > 0f) || below < under) bad++; lines.Add($"{Path.GetFileNameWithoutExtension(file).Split(' ').Last()} corners {r.Length,3} simple {simple} missed {missed} area {area:0} cells {foot.High.Count} box {box:0} ({area / box:0%}){(under > 0 ? $" lower {below}/{under}" : "")} {a}+{b} ms"); pictures.Add((lines[^1], r, null)); }
        });
        foreach (string l in lines.OrderBy(l => l)) Console.WriteLine(l); Console.WriteLine($"{pictures.Count} stations, {bad} wrong");
        var o = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1500' height='1500'>"); int k = 0;
        foreach (var (name, r, _) in pictures.OrderBy(p => !p.Item1.Contains("lower")).ThenBy(p => p.Item1).Take(25))
        {
            float x0 = r.Min(p => p.X), y0 = r.Min(p => p.Y), size = MathF.Max(r.Max(p => p.X) - x0, r.Max(p => p.Y) - y0) / 280f; int cx = k % 5 * 300 + 10, cy = k / 5 * 300 + 10; k++;
            o.Append($"<polygon fill='#9cc3dd' stroke='#234' points='{string.Join(" ", r.Select(p => FormattableString.Invariant($"{cx + (p.X - x0) / size:0.0},{cy + 280 - (p.Y - y0) / size:0.0}")))}'/><text x='{cx}' y='{cy + 8}' font-size='11'>{name.Split(' ')[0]}</text>");
        }
        File.WriteAllText(svg, "<body style='margin:0;background:#fff'>" + o + "</svg>");
    }

    static bool Near(Vector2[] r, Vector2 p)
    {
        if (Outline.Inside(r, p)) return true; for (int i = 0; i < r.Length; i++) { Vector2 a = r[i], d = r[(i + 1) % r.Length] - a; float t = Math.Clamp(Vector2.Dot(p - a, d) / MathF.Max(1e-6f, d.LengthSquared()), 0f, 1f); if (Vector2.Distance(p, a + d * t) < 1.4f) return true; } return false;
    }
}
