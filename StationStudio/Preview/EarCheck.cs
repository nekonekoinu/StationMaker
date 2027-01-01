using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using StationStudio;

/// <summary>
/// "ears &lt;folder&gt;...": how often the game would find no surface for an outline people wait on, for the station standing anywhere on the map and turned anyhow. It cuts off one corner after
/// the other; corners in one line with their neighbours go by what the numbers are rounded to. This does the same with numbers as coarse as the game's.
/// </summary>
static class EarCheck
{
    /// <summary>Only stations along the axes of the map.</summary>
    static readonly bool Square = Environment.GetEnvironmentVariable("SQUARE") != null;

    static Vector2 N(Vector2 v) { float l = v.Length(); return l > 1e-12f ? v / l : default; }

    /// <summary>The corners as the game takes them, drawn in by 10 cm; "left": the outline goes round to the left.</summary>
    static Vector2[] Inner(Vector2[] p, bool left)
    {
        int n = p.Length; var r = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 back = N(p[(i + n - 1) % n] - p[i]), on = N(p[(i + 1) % n] - p[i]), side = left ? new(-back.Y, back.X) : new(back.Y, -back.X);
            float turn = MathF.Acos(Math.Clamp(Vector2.Dot(back, on), -1, 1)), tan = MathF.Tan(turn * .5f); if (!(tan < .001f)) side += back * (MathF.Sign(Vector2.Dot(side, on)) / tan); r[i] = p[i] - side * .1f;
        }
        return r;
    }

    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - b.X * a.Y;

    static bool In(Vector2 a, Vector2 b, Vector2 c, Vector2 p) { float x = Cross(c - b, p - b), y = Cross(b - a, p - a), z = Cross(a - c, p - c); return x >= 0 && y >= 0 && z >= 0; }

    /// <summary>Does it find a surface?</summary>
    public static bool Works(Vector2[] outline)
    {
        int n = outline.Length; float size = 0; for (int i = 0; i < n; i++) { Vector2 a = outline[(i + n - 1) % n] - outline[0], b = outline[i] - outline[0]; size += Cross(a, b); }
        Vector2[] p = Inner(outline, size > 0); if (size <= 0) Array.Reverse(p); int[] next = new int[n], skip = new int[n], prev = new int[n]; for (int i = 0; i < n; i++) { next[i] = skip[i] = (i + 1) % n; prev[i] = (i + n - 1) % n; }
        int left = n, tries = 2 * n, last = n - 2, at = n - 1;
        while (left > 2)
        {
            if (tries-- <= 0) return false; int mid = next[at], end = next[mid]; bool ear = Cross(p[mid] - p[at], p[end] - p[at]) >= float.Epsilon;
            // all corners count where there are more than twenty, also those that were cut off
            if (ear && n > 20) { for (int i = 0; i < n && ear; i++) ear = i == at || i == mid || i == end || !In(p[at], p[mid], p[end], p[i]); }
            else if (ear) { int i = next[end]; for (int k = 3; k < left && ear; k++, i = next[i]) ear = !In(p[at], p[mid], p[end], p[i]); }
            if (ear)
            {
                if (skip[at] == next[at]) skip[at] = skip[mid]; next[at] = next[mid]; prev[end] = at;
                if (last != prev[at]) { skip[last] = prev[at]; skip[prev[at]] = at; }
                last = at; tries = 2 * --left;
            }
            at = skip[at];
        }
        return true;
    }

    /// <summary>The share of places and directions where it does not. "first": with which corner the outline begins.</summary>
    public static float Fails(Vector3[] a, int times, float reach, int first = 0, int seed = 1)
    {
        var rnd = new Random(seed); int bad = 0; var p = new Vector2[a.Length];
        for (int t = 0; t < times; t++)
        {
            float w = (float)rnd.NextDouble() * MathF.Tau; if (Square) w = rnd.Next(4) * MathF.PI / 2; float c = MathF.Cos(w), s = MathF.Sin(w), x = ((float)rnd.NextDouble() * 2 - 1) * reach, z = ((float)rnd.NextDouble() * 2 - 1) * reach;
            for (int i = 0; i < p.Length; i++) { Vector3 v = a[(i + first) % p.Length]; p[i] = new((float)(x + (float)(c * v.X + s * v.Z)), (float)(z + (float)(c * v.Z - s * v.X))); }
            if (!Works(p)) bad++;
        }
        return bad / (float)times;
    }

    /// <summary>For "survey": an outline that only goes out and back again somewhere, and one with many corners in a line, have a surface once the corners not needed are gone, and are where they were.</summary>
    public static void Few(Action<bool, string> expect)
    {
        foreach (int place in new[] { 1, 2, 5, 9 })
        {
            var a = new List<Vector3>(); for (int i = 0; i <= 8; i++) a.Add(new(4, 1 + i * .1f, i * 11)); for (int i = 8; i >= 0; i--) a.Add(new(-4, 1 + i * .1f, i * 11)); Vector3[] good = a.ToArray();
            Vector3 d = Vector3.Normalize(a[place] - a[place - 1]), mid = new(0, 0, 44); d = new Vector3(d.Z, 0, -d.X) * 4; if (Vector3.Dot(d, a[place] - mid) < 0) d = -d; a.Insert(place + 1, a[place]); a.Insert(place + 1, a[place] + d); Vector3[] bad = a.ToArray(), q = Corners.Plain(bad, .02f);
            expect(Fails(bad, 50, 6000) > .9f, $"an outline that goes out and back at corner {place} has no surface"); expect(q.Length == 4 && Fails(q, 200, 6000) == 0, $"with {q.Length} of its {bad.Length} corners it has one");
            expect(good.Where((_, i) => i is 0 or 8 or 9 or 17).All(c => q.Any(o => Vector3.Distance(o, c) < .001f)), "and its ends are where they were");
        }
    }

    public static void Run(string[] args)
    {
        int times = args.Contains("many") ? 2000 : 200; var all = new List<(float Share, string What)>(); int plainBad = 0, corners = 0;
        foreach (string file in args.Where(a => a != "many").SelectMany(f => File.Exists(f) ? new[] { f } : Directory.GetFiles(f, "*.txt")))
        {
            StationShape r; try { r = StationShape.Parse(File.ReadAllText(file)); } catch { continue; } if (!r.Works) continue; var w = new Walkways(r);
            for (int i = 0; i < w.Waiting.Count; i++) { var simple = Corners.Plain(w.Waiting[i], .02f); corners += simple.Length; if (Fails(simple, times, 6000) > 0) { plainBad++; Console.WriteLine($"plain, {simple.Length} corners, fails {Fails(simple, times, 6000):P1}: {Path.GetFileNameWithoutExtension(file)} {i}"); } float f = Fails(w.Waiting[i], times, 6000); all.Add((f, $"{Path.GetFileNameWithoutExtension(file)}: place to wait {i}, {w.Waiting[i].Length} corners: {f:P1} at one place or another; plain: {string.Join(" ", new[] { .02f, .05f }.Select(o => { var q = Corners.Plain(w.Waiting[i], o); return $"{q.Length} corners {Fails(q, times, 6000):P1} {AreaCheck.Wrong(q)}"; }))}")); }
        }
        foreach (var x in all.Where(x => x.Share > 0).OrderByDescending(x => x.Share).Take(25)) Console.WriteLine(x.What); Console.WriteLine($"{all.Count} places to wait, {all.Count(x => x.Share > 0)} of them fail somewhere, {all.Average(x => x.Share):P2} on average; of the plain ones, {corners / (float)all.Count:0.0} corners, {plainBad} fail");
    }
}
