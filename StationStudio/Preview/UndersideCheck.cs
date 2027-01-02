using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace StationStudio.Preview;

/// <summary>Do walls that are built up to the underside of a viaduct and of its platforms reach it everywhere, also where the tracks part along the station?</summary>
static class UndersideCheck
{
    public static void Run()
    {
        var r = new Random(5); int bad = 0, n = 0, pieces = 0; float worst = 0f; var clock = Stopwatch.StartNew();
        for (int i = 0; i < 4000; i++)
        {
            int k = r.Next(1, 7); var t = new float[k]; for (int j = 1; j < k; j++) t[j] = t[j - 1] + (r.Next(3) == 0 ? 9.6f + 6f * r.NextSingle() : 4f + 3f * r.NextSingle()); float mid = (t[0] + t[k - 1]) / 2f; t = t.Select(x => MathF.Round((x - mid) * 100f) / 100f).ToArray();
            Spread spread = null; if (i % 2 == 0) { var off = new float[k][]; for (int j = 0; j < k; j++) { float a = (r.NextSingle() - 0.5f) * 3f, b = (r.NextSingle() - 0.5f) * 3f; off[j] = new[] { a, a / 2f, 0f, b / 2f, b }; } spread = new Spread(120f, off); }
            Layout plan; try { plan = new Layout(t, r.Next(2) == 0, r.Next(2) == 0, spread); } catch (ArgumentException) { continue; }
            n++; float z = -110f + 220f * r.NextSingle(), x0 = t[0] - 1f - 5f * r.NextSingle(), x1 = t[k - 1] + 1f + 5f * r.NextSingle(); var cuts = new List<float> { x0, x1 }; Viaduct.CutAt(plan, x0, x1, cuts, z); cuts.Sort(); bool fine = true;
            for (int c = 0; c + 1 < cuts.Count; c++)
            {
                float top = Viaduct.Highest(plan, cuts[c], cuts[c + 1], z); pieces++;
                for (int s = 1; s < 60; s++) { float x = cuts[c] + (cuts[c + 1] - cuts[c]) * s / 60f, lack = Viaduct.Beneath(plan, x, z) - top; if (lack > worst) worst = lack; if (lack > 0.03f) { if (fine && bad < 6) Console.WriteLine($"FAIL {plan} z {z:0.0} x {x:0.000} of {cuts[c]:0.000} to {cuts[c + 1]:0.000}: {lack:0.000} m short"); fine = false; } }
            }
            if (!fine) bad++;
        }
        Console.WriteLine($"{n - bad} of {n} layouts ok, {pieces} pieces, at most {worst:0.000} m short, {clock.ElapsedMilliseconds} ms");
    }
}
