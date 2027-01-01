using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using StationStudio;

/// <summary>"areas &lt;folder&gt;...": are the outlines people wait and walk in simple ones? The game makes no surface of one that crosses itself, and nobody gets to the trains there.</summary>
static class AreaCheck
{
    /// <summary>Where an outline crosses or touches itself, or has next to no width; null: nowhere.</summary>
    public static string Wrong(Vector3[] a)
    {
        int n = a.Length; if (n < 3) return "fewer than three corners"; float area = 0;
        Vector2 P(int i) => new(a[i % n].X, a[i % n].Z); static float C(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
        for (int i = 0; i < n; i++) { area += C(P(i), P(i + 1)) / 2; if (Vector2.Distance(P(i), P(i + 1)) < .02f) return $"two equal corners at {a[i]}"; }
        if (MathF.Abs(area) < 1) return $"{MathF.Abs(area):0.0} m²";
        for (int i = 0; i < n; i++)
            for (int k = i + 1; k < n; k++)
            {
                Vector2 p = P(i), q = P(i + 1), r = P(k), s = P(k + 1);
                if (k == i + 1 || i == 0 && k == n - 1)
                {
                    // back along itself
                    Vector2 u = k == i + 1 ? p - q : q - p, v = k == i + 1 ? s - r : r - s; if (Vector2.Dot(Vector2.Normalize(u), Vector2.Normalize(v)) > .99995f) return $"goes back along itself at {a[k == i + 1 ? k : 0]}"; continue;
                }
                float Off(Vector2 x, Vector2 b, Vector2 c) { var d = c - b; float t = Math.Clamp(Vector2.Dot(x - b, d) / MathF.Max(1e-9f, d.LengthSquared()), 0, 1); return Vector2.Distance(x, b + t * d); }
                bool cross = C(q - p, r - p) * C(q - p, s - p) < 0 && C(s - r, p - r) * C(s - r, q - r) < 0;
                if (cross || MathF.Min(MathF.Min(Off(p, r, s), Off(q, r, s)), MathF.Min(Off(r, p, q), Off(s, p, q))) < .02f) return $"{(cross ? "crosses" : "touches")} itself between {a[i]} -> {a[(i + 1) % n]} and {a[k]} -> {a[(k + 1) % n]}";
            }
        return null;
    }

    public static IEnumerable<string> Of(Walkways w)
    {
        for (int i = 0; i < w.Waiting.Count; i++) if (Wrong(w.Waiting[i]) is string e) yield return $"place to wait {i}: {e}";
        for (int i = 0; i < w.Squares.Count; i++) if (Wrong(w.Squares[i]) is string e) yield return $"square {i}: {e}";
    }

    public static void Show(string file)
    {
        var w = new Walkways(StationShape.Parse(File.ReadAllText(file))); foreach (var (a, i) in w.Waiting.Concat(w.Squares).Select((a, i) => (a, i))) { Console.WriteLine($"area {i}, {a.Length} corners"); foreach (var v in a) Console.WriteLine($"  {v.X:0.000} {v.Y:0.000} {v.Z:0.000}"); }
    }

    public static int Run(string[] folders)
    {
        int n = 0, bad = 0;
        foreach (string file in folders.SelectMany(f => File.Exists(f) ? new[] { f } : Directory.GetFiles(f, "*.txt")))
        {
            StationShape r; try { r = StationShape.Parse(File.ReadAllText(file)); } catch { continue; } if (!r.Works) continue;
            n++; var e = Of(new Walkways(r)).ToList(); if (e.Count == 0) continue;
            bad++; Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)}: {string.Join("; ", e)}");
        }
        Console.WriteLine($"{n} stations, {bad} with outlines the game cannot use"); return bad > 0 ? 1 : 0;
    }
}
