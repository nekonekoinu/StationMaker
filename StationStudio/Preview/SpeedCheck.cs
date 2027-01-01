using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using StationStudio;

/// <summary>"speed &lt;folder&gt;": milliseconds for what the menu does with every place of a crossing station.</summary>
static class SpeedCheck
{
    /// <summary>"alike &lt;folder&gt;": does a lower station stand the same with every size and turn of the classic hall? The mod takes that for granted (Footings.cs).</summary>
    public static void Alike(string folder)
    {
        var form = new System.Text.RegularExpressions.Regex(@"\bclassic:\d+(?::grand)?(?::wings)?(:high)?(?::along)?(?::plain)?(?::right|:left)?"); int bad = 0, all = 0;
        foreach (string f in Directory.GetFiles(folder))
        {
            string text = File.ReadAllText(f); if (!text.Contains("\ncross ") || !text.Contains("classic:")) continue;
            string low = StationShape.Parse(text).Cross.Lower.ToText(); if (!form.IsMatch(low)) { Console.WriteLine("no classic form in it"); continue; }
            Crossing.Footing first = null;
            foreach (string way in new[] { "5$1", "7:wings$1:along", "13:wings$1:along:plain", "19:wings$1", "7:grand:wings$1:along", "7:grand:wings$1:right", "13$1:left" })
            {
                var foot = new Crossing.Footing(StationShape.Parse(form.Replace(low, "classic:" + way))); all++;
                if (first == null) { first = foot; continue; }
                bool same = first.High.Count == foot.High.Count && first.High.All(p => foot.High.TryGetValue(p.Key, out var q) && q == p.Value) && first.Squares.Count == foot.Squares.Count;
                if (!same) { bad++; Console.WriteLine($"{Path.GetFileName(f)} {way}: not the same"); }
            }
        }
        Console.WriteLine($"{all} looked at, {bad} differ");
    }

    /// <summary>"locate &lt;folder&gt;": does Survey.Locate say the same, to the bit, as looking at every cut? And Crossing.On the same as without its short cut?</summary>
    public static void Locate(string folder)
    {
        int all = 0, bad = 0, on = 0; var random = new Random(5);
        foreach (string f in Directory.GetFiles(folder))
        {
            StationShape s; try { s = StationShape.Parse(File.ReadAllText(f)); } catch (Exception) { continue; }
            foreach (Alignment line in new[] { s.Line, s.Bent })
            {
                float half = line.Length / 2f - 1f; int n = Math.Max(2, (int)MathF.Ceiling(2f * half / 4f)); if (n % 2 == 1) n++; var cuts = new List<(System.Numerics.Vector3 P, System.Numerics.Vector3 R, System.Numerics.Vector3 A, float Z)>();
                System.Numerics.Vector3 Map(float x, float z) => StationShape.ToMap(line, line.Map(new System.Numerics.Vector3(x, 0f, z)));
                for (int i = 0; i <= n; i++) { float z = line.Mid + half * (2f * i / n - 1f); var p = Map(0f, z); var r = Map(1f, z) - p; r.Y = 0f; r = System.Numerics.Vector3.Normalize(r); cuts.Add((p, r, new System.Numerics.Vector3(-r.Z, 0f, r.X), z)); }
                bool Old(System.Numerics.Vector3 p, out float x, out float up, out float z, float over)
                {
                    int at = 0; float best = float.MaxValue; for (int i = 0; i < cuts.Count; i++) { float dx = p.X - cuts[i].P.X, dz = p.Z - cuts[i].P.Z, d = dx * dx + dz * dz; if (d < best) { best = d; at = i; } }
                    var c = cuts[at]; z = c.Z + System.Numerics.Vector3.Dot(p - c.P, c.A); x = System.Numerics.Vector3.Dot(p - c.P, c.R); up = p.Y - c.P.Y;
                    for (int i = 0; i < 4; i++) { var q = Map(0f, z); var r = Map(1f, z) - q; r.Y = 0f; r = System.Numerics.Vector3.Normalize(r); float ahead = System.Numerics.Vector3.Dot(p - q, new System.Numerics.Vector3(-r.Z, 0f, r.X)); x = System.Numerics.Vector3.Dot(p - q, r); up = p.Y - q.Y; if (MathF.Abs(ahead) < 0.01f) break; z += ahead; }
                    return MathF.Abs(z - line.Mid) <= line.Length / 2f + over && MathF.Abs(x) < 200f;
                }
                var its = new Survey(line);
                for (int k = 0; k < 1500; k++)
                {
                    float wide = k % 3 == 0 ? 400f : k % 3 == 1 ? 60f : 15f, over = new[] { -0.25f, 0f, 0.3f, 1f, 3f, 60f, 500f }[k % 7]; var p = Map((float)(random.NextDouble() * 2 - 1) * wide, line.Mid + (float)(random.NextDouble() * 2 - 1) * (line.Length * 0.6f + wide / 4f)); p.Y += (float)random.NextDouble() * 20f - 10f; all++;
                    bool was = Old(p, out float x0, out float u0, out float z0, over), now = its.Locate(p, out float x1, out float u1, out float z1, over); int B(float v) => BitConverter.SingleToInt32Bits(v);
                    if (was != now || B(x0) != B(x1) || B(u0) != B(u1) || B(z0) != B(z1)) { if (bad++ < 5) Console.WriteLine($"{Path.GetFileName(f)}: {x0} {z0} but {x1} {z1}"); continue; }
                    if (over > 60f) continue; bool there = was && MathF.Abs(x0) < Survey.Half(s.Plan, z0) + over; if (there) on++; if (Crossing.On(s, its, p, over, out _) != there) { if (bad++ < 5) Console.WriteLine($"{Path.GetFileName(f)}: on {there} at {x0} {z0} over {over}"); }
                }
            }
        }
        Console.WriteLine($"{all} places ({on} on a station), {bad} not the same");
    }

    public static void Run(string folder)
    {
        foreach (string f in Directory.GetFiles(folder))
        {
            string text = File.ReadAllText(f); if (!text.Contains("\ncross ")) continue;
            var s = StationShape.Parse(text); var low = s.Cross.Lower; Crossing.Footing foot = null; double standing = 0; { var w = Stopwatch.StartNew(); for (int i = 0; i < 3; i++) foot = new Crossing.Footing(low); standing = w.Elapsed.TotalMilliseconds / 3; }
            double Time(string name, Action a) { for (int i = 0; i < 3; i++) a(); var w = Stopwatch.StartNew(); int n = 0; while (w.ElapsedMilliseconds < 300) { a(); n++; } return w.Elapsed.TotalMilliseconds / n; }
            string plain = text.Substring(0, text.IndexOf("\ncross ")) + "\n" + string.Join("\n", s.Track.Select(p => FormattableString.Invariant($"{p.X} {p.Y} {p.Z}"))) + "\n";
            var up = StationShape.Parse(plain); long Bytes(Action a) { a(); long b = GC.GetAllocatedBytesForCurrentThread(); a(); return (GC.GetAllocatedBytesForCurrentThread() - b) / 1024; }
            Console.WriteLine($"   upper alone {Time("", () => StationShape.Parse(plain)):0.000} ms {Bytes(() => StationShape.Parse(plain))} KB; alignment {Time("", () => new Alignment(up.Track)):0.000} ms {Bytes(() => new Alignment(up.Track))} KB; bent {Time("", () => { var x = up.Bent; }):0.000} ms {Bytes(() => { var x = up.Bent; })} KB; survey {Time("", () => new Survey(up.Line)):0.000} ms; rows {Time("", () => Viaduct.Rows(up.Spec)):0.000} ms {Bytes(() => Viaduct.Rows(up.Spec))} KB; text {Time("", () => up.ToText()):0.000} ms; between {Bytes(() => Cross.Between(s, low))} KB; look {Bytes(() => Crossing.Look(s, low, q => foot, out _))} KB; footing {Bytes(() => new Crossing.Footing(low))} KB; stairs {Time("", () => ModernStation.LeastSide(up.Spec)):0.000} ms");
            double parse = Time("parse", () => StationShape.Parse(text)), lower = Time("lower", () => StationShape.Parse(low.ToText())), between = Time("between", () => Cross.Between(s, low)), look = Time("look", () => Crossing.Look(s, low, q => foot, out _));
            Console.WriteLine($"{Path.GetFileName(f)[^20..]} {(text.Contains("classic:") ? "classic" : "modern")}: whole {parse:0.00}, lower {lower:0.00}, between {between:0.00}, look {look:0.00}, footing {standing:0.0} ms");
        }
    }
}
