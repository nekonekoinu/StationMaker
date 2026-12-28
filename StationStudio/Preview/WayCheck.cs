using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

/// <summary>"walkways": covered ways between two squares at every distance, and whether a new station is seen to stand on one.</summary>
static class WayCheck
{
    public static void Run()
    {
        int laid = 0, bad = 0, none = 0, missed = 0; var random = new Random(5);
        for (int k = 0; k < 60000; k++)
        {
            float gap = k < 20000 ? 4f + k * 0.0002f : 2f + (float)random.NextDouble() * 40f, aside = k % 3 == 0 ? 0f : (float)random.NextDouble() * 12f - 6f, turn = k % 5 == 0 ? (float)random.NextDouble() * 6f : 0f, other = k % 2 == 0 ? 0f : (float)random.NextDouble() * 1.6f - 0.8f;
            Vector3 T(float x, float z) => new Vector3(x * MathF.Cos(turn) + z * MathF.Sin(turn) + 812.37f, 500f, -x * MathF.Sin(turn) + z * MathF.Cos(turn) - 311.91f);
            var a = new[] { T(0, -8), T(12, -8), T(12, 8), T(0, 8) }; Vector3 U(float x, float z) => T(18 + gap + x * MathF.Cos(other) - z * MathF.Sin(other), aside + x * MathF.Sin(other) + z * MathF.Cos(other)); var b = new[] { U(-6, -8), U(6, -8), U(6, 8), U(-6, 8) }; bool any = false;
            foreach (var way in Passage.Ways(a, b).Take(24))
            {
                var p = Passage.Lay(way, a, b, _ => 500f); if (p == null) continue; laid++; any = true;
                bool Ok(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
                if (p.Length < 2 || Passage.Ring(p).Any(v => !Ok(v.X) || !Ok(v.Y)) || Passage.Places(p, a, b).Any(v => !Ok(v.X)) || Enumerable.Range(1, p.Length - 1).Any(i => Vector3.Distance(p[i], p[i - 1]) < 0.09f)) bad++;
                // every corner of the model is on it
                if (k % 200 == 0) { var ring = Passage.Ring(p, Passage.Half); foreach (var v in ring) if (!Passage.Beside(p, new Vector3(v.X, 500f, v.Y), 0.05f)) { missed++; break; } }
            }
            if (!any) none++;
        }
        Console.WriteLine($"{laid} ways, {bad} bad, {none} of 60000 pairs without one, {missed} that do not reach their own corners");
        var s = new StationShape("modern", new List<Vector3> { new Vector3(0, 500, -120), new Vector3(0, 500, -40), new Vector3(0, 500, 40), new Vector3(0, 500, 120) }, 1, true, plan: LayoutCheck.Parse("-2,2", 120), floor: 8.4f); var line = s.Line; var foot = new Crossing.Footing(s); int wrong = 0;
        Vector3 M(float x, float y, float z) => StationShape.ToMap(line, new Vector3(x, y, z)); var sum = "";
        void Say(string what, bool want, params Vector3[] way) { bool is_ = Passage.Hit(new[] { way }, foot); if (is_ != want) { wrong++; sum += " " + what; } }
        foreach (float shift in new[] { 0f, 0.1f, 0.35f, 0.5f, 0.77f })
        {
            Say("along the platform", true, M(6 + shift, 0.06f, -48), M(6 + shift, 0.06f, -32)); Say("over the tracks", true, M(-20, 0.06f, -40 + shift), M(20, 0.06f, -40 + shift));
            Say("beside it", false, M(26 + shift, 0.06f, -100), M(26 + shift, 0.06f, -40)); Say("deep below", false, M(-20, -8f, -40 + shift), M(20, -8f, -40 + shift)); Say("past its end", false, M(-20, 0.06f, 140 + shift), M(20, 0.06f, 140 + shift));
        }
        Console.WriteLine($"{wrong} wrong about standing on one{sum}");
    }
}
