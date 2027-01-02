using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using StationStudio.Preview;

namespace StationStudio
{
    /// <summary>The lines of light in the roofs of the plugins: below the boards over them at every width, as far as they are in the model.</summary>
    static class LineCheck
    {
        public static void Run()
        {
            int bad = 0, seen = 0; double slowest = 0;
            foreach (Recipe r in Recipe.All)
                foreach (CanopyKit k in new[] { r.SideRoof, r.IslandRoof })
                {
                    if (k?.Roof == null) continue;
                    for (int lod = 0; lod < k.Roof.Lods.Length; lod++)
                    {
                        var own = Gaps(k, k.Roof.Lods[lod], k.Width); if (own.Count == 0) continue;
                        for (float w = k.Island ? 5f : 3.4f; w < 12.05f; w += 0.1f)
                        {
                            var clock = System.Diagnostics.Stopwatch.StartNew(); Glb g = k.RoofFor(lod, w); slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
                            var now = Gaps(k, g, w); seen++; if (now.Count != own.Count) { bad++; Console.WriteLine($"{r.Id} {(k.Island ? "island" : "side")} lod {lod} {w:0.0} m: {now.Count} of {own.Count} faces under a board"); continue; }
                            float off = 0f; for (int i = 0; i < own.Count; i++) off = MathF.Max(off, MathF.Abs(now[i] - own[i])); if (off > 0.002f) { bad++; Console.WriteLine($"{r.Id} {(k.Island ? "island" : "side")} lod {lod} {w:0.0} m: {off * 100f:0.0} cm off"); }
                        }
                        Console.WriteLine($"{r.Id} {(k.Island ? "island" : "side")} lod {lod}: {own.Count} faces, {own.Min() * 100f:0.0} to {own.Max() * 100f:0.0} cm under the boards in the model, {k.Roof.Lods[lod].V.Count / 3} triangles");
                    }
                }
            Console.WriteLine($"{(bad == 0 ? "ok" : "FAIL")}: {seen} roofs, {bad} wrong, the slowest made in {slowest:0.0} ms");
        }

        /// <summary>The same in whole stations whose tracks run apart, where the width changes along the platform: no line may be above a board.</summary>
        public static void Parting()
        {
            // no steeper than Survey allows: 0.1 m per metre beside the hall, 0.26 farther out
            string[] plans = { "-4.95,4.95:never", "-6,6:never", "-5.95,5.95:never~2.25", "-5.95,5.95:never~-2.25", "-6,6:never~1", "-5.95,5.95:never~~2.2", "-14,-10,0,10,14~1.5", "-4.95,4.95~0.4", "-8,8:never~3", "-9.5,9.5~2.5", "-9,9:never~-3", "-8.5,8.5:never~4@35", "-9,9:never~4@50", "-7,7~~5@40", "-18,-14,0,14,18~5@50" };
            var told = new string[plans.Length * 3];
            System.Threading.Tasks.Parallel.For(0, told.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
            {
                string name = plans[i / 3]; int lod = i % 3; float half = 50f; Layout plan; try { half = name.Contains('@') ? float.Parse(name[(name.IndexOf('@') + 1)..]) : 50f; plan = LayoutCheck.Parse(name.Split('@')[0], half); if (plan == null) { told[i] = name + ": no such station"; return; } } catch (Exception e) { told[i] = $"{name}: {e.Message}"; return; }
                var m = ModernStation.Build(new StationSpec { Plan = plan, Length = half * 2f, Track = new Alignment(FreeCheck.Drive((int)(half * 2f), _ => 0, _ => 0)), Floor = 10f, Look = Recipe.Get("station-maker.looks.timber") }, lod);
                var boards = new Dictionary<int, List<int>>(); var lines = new List<int>();
                for (int t = 0; t < m.Triangles; t++)
                {
                    if (m.V[t * 3].N.Y > -0.3f) continue; if (m.M[t] == Mat.LedWarm) lines.Add(t); if (m.M[t] != Mat.Wood) continue;
                    float z0 = MathF.Min(m.V[t * 3].P.Z, MathF.Min(m.V[t * 3 + 1].P.Z, m.V[t * 3 + 2].P.Z)), z1 = MathF.Max(m.V[t * 3].P.Z, MathF.Max(m.V[t * 3 + 1].P.Z, m.V[t * 3 + 2].P.Z));
                    for (int z = (int)MathF.Floor(z0); z <= (int)MathF.Floor(z1); z++) { if (!boards.TryGetValue(z, out var l)) boards[z] = l = new List<int>(); l.Add(t); }
                }
                float least = float.MaxValue, most = float.MinValue; int hidden = 0, places = 0; float low = float.MaxValue, high = float.MinValue;
                foreach (int t in lines)
                    foreach (var (u, v) in new[] { (0.33f, 0.33f), (0.96f, 0.02f), (0.02f, 0.96f), (0.02f, 0.02f), (0.48f, 0.48f), (0.48f, 0.04f), (0.04f, 0.48f) })
                    {
                        Vector3 p = m.V[t * 3].P * u + m.V[t * 3 + 1].P * v + m.V[t * 3 + 2].P * (1f - u - v); if (p.Y < 3f || !boards.TryGetValue((int)MathF.Floor(p.Z), out var near)) continue; float gap = float.MaxValue;
                        foreach (int k in near)
                        {
                            Vector3 a = m.V[k * 3].P, b = m.V[k * 3 + 1].P, c = m.V[k * 3 + 2].P; float d = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z); if (MathF.Abs(d) < 1e-7f) continue;
                            float e = ((p.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (p.Z - a.Z)) / d, f = ((b.X - a.X) * (p.Z - a.Z) - (p.X - a.X) * (b.Z - a.Z)) / d; if (e < 0f || f < 0f || e + f > 1f) continue; float g = a.Y + e * (b.Y - a.Y) + f * (c.Y - a.Y) - p.Y; if (MathF.Abs(g) < MathF.Abs(gap)) gap = g;
                        }
                        if (MathF.Abs(gap) > 0.15f) continue; places++; least = MathF.Min(least, gap); most = MathF.Max(most, gap); if (gap < 0.002f) { hidden++; low = MathF.Min(low, p.Y); high = MathF.Max(high, p.Y); }
                    }
                told[i] = $"{(hidden == 0 && places > 0 ? "ok  " : "FAIL")} {name} lod {lod}: {lines.Count} faces, {places} places, {least * 1000f:0.0} to {most * 1000f:0.0} mm under the boards, {hidden} hidden{(hidden > 0 ? $" at heights of {low:0.0} to {high:0.0} m" : "")}";
            });
            foreach (string t in told) Console.WriteLine(t);
        }

        /// <summary>From the middle of each glowing face that looks down to the board over it, where the roof is this wide.</summary>
        static List<float> Gaps(CanopyKit k, Glb g, float width)
        {
            Vector3 At(int i) { Vector3 p = g.V[i].P; return new Vector3(k.Across(p.X, width, out _), p.Y, p.Z); }
            var r = new List<float>();
            for (int t = 0; t < g.M.Count; t++)
            {
                if (g.M[t] != Mat.LedWarm && g.M[t] != Mat.LedWhite || g.V[t * 3].N.Y > -0.3f) continue; Vector3 m = (At(t * 3) + At(t * 3 + 1) + At(t * 3 + 2)) / 3f; float least = float.MaxValue;
                for (int i = 0; i < g.M.Count; i++)
                {
                    if (g.M[i] == Mat.LedWarm || g.M[i] == Mat.LedWhite || g.V[i * 3].N.Y > -0.3f) continue; Vector3 a = At(i * 3), b = At(i * 3 + 1), c = At(i * 3 + 2);
                    float d = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z); if (MathF.Abs(d) < 1e-7f) continue; float u = ((m.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (m.Z - a.Z)) / d, v = ((b.X - a.X) * (m.Z - a.Z) - (m.X - a.X) * (b.Z - a.Z)) / d; if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
                    float gap = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y) - m.Y; if (MathF.Abs(gap) < MathF.Abs(least)) least = gap;
                }
                if (MathF.Abs(least) < 0.3f) r.Add(least);
            }
            return r;
        }
    }
}
