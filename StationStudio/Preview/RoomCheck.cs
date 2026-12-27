using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace StationStudio.Preview;

/// <summary>How far walls, panes and rails are from the lines people walk on: they spread over the width of the lane.</summary>
static class RoomCheck
{
    /// <summary>The nearest thing on either side at the height of hips and shoulders, no farther than 3 m.</summary>
    public static float Beside(Bvh tree, Vector3 p, Vector3 along)
    {
        Vector3 side = Vector3.Normalize(new Vector3(along.Z, 0f, -along.X)); float best = 3f;
        foreach (float h in new[] { 0.75f, 1.2f, 1.6f }) foreach (int g in new[] { -1, 1 }) { float d = best; if (Hit(tree, p + new Vector3(0f, h, 0f), side * g, ref d)) best = MathF.Min(best, d); }
        return best;
    }
    static bool Hit(Bvh tree, Vector3 o, Vector3 d, ref float t) { const float rail = 0.16f; if (!tree.Hit(o + d * rail, d, t, out float at, out _, out _, out _)) return false; t = at + rail; return true; }   /* past the rail in the middle of a stair */

    public static void Show(string folder)
    {
        foreach (string f in Directory.GetFiles(folder, "*.txt").OrderBy(f => f))
        {
            StationShape shape; try { shape = StationShape.Parse(File.ReadAllText(f)); } catch { continue; } if (!shape.Works) continue;
            var w = new Walkways(shape); var tree = new Bvh(ModernStation.Build(shape, 0)); Console.WriteLine($"## {Path.GetFileNameWithoutExtension(f)} {string.Join(" ", File.ReadLines(f).Take(5).Skip(1))}");
            var clock = System.Diagnostics.Stopwatch.StartNew(); float[] rooms = Elbow.Rooms(ModernStation.Build(shape, 0), w); long ms = clock.ElapsedMilliseconds; int more = 0, less = 0; { int i = -1; foreach (var r in Rows(w, tree)) { i++; while (Vector3.Distance(w.Ways[i].A, w.Ways[i].D) < 0.05f) i++; if (rooms[i] > MathF.Min(1.6f, r.Room) + 0.08f) { more++; Console.WriteLine($"MORE {r.Kind} {r.Room:0.00} -> {rooms[i]:0.00} at {r.At:0.0}"); } else if (rooms[i] < MathF.Min(1.6f, r.Room) - 0.08f) less++; } }
            Console.WriteLine($"RUN {ms} ms, {w.Ways.Count} ways, widths {string.Join(" ", Elbow.Widths(ModernStation.Build(shape, 0), w).GroupBy(x => x).OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Count()}"))}, more {more}, less {less}");
            foreach (var g in Rows(w, tree).GroupBy(r => (r.Kind, Room: MathF.Floor(r.Room * 5f) / 5f)).OrderBy(g => g.Key)) if (g.Key.Room < 1.6f) Console.WriteLine($"{g.Key.Kind,-8} {g.Key.Room:0.0} x{g.Count(),-3} e.g. {g.First().At:0.0} {g.First().Length:0.0} m");
        }
    }
    public static IEnumerable<(string Kind, float Room, Vector3 At, float Length)> Rows(Walkways w, Bvh tree)
    {
        var steep = new HashSet<int>(); static bool Steep(Walkways.Way p) => MathF.Abs(p.D.Y - p.A.Y) > 0.12f * Vector3.Distance(p.A, p.D); foreach (var p in w.Ways) if (Steep(p)) { steep.Add(p.From); steep.Add(p.To); }
        foreach (var p in w.Ways)
        {
            float room = 3f, len = Vector3.Distance(p.A, p.D); if (len < 0.05f) continue; Vector3 at = default;
            for (float t = 0.05f; t < 0.96f; t += 0.05f) { Vector3 a = w.ToModel(At(p, t)), b = w.ToModel(At(p, t + 0.02f)); float r = Beside(tree, a, b - a); if (r < room) { room = r; at = a; } }
            yield return (Steep(p) ? "steep" : steep.Contains(p.From) && steep.Contains(p.To) ? "landing" : steep.Contains(p.From) || steep.Contains(p.To) ? "next" : "level", room, at, len);
        }
    }
    static Vector3 At(Walkways.Way p, float t) { float u = 1f - t; return p.A * (u * u * u) + p.B * (3f * u * u * t) + p.C * (3f * u * t * t) + p.D * (t * t * t); }
}

/// <summary>Shops that are let: the station without them and all their parts must together be what the station with them is, in every level of detail.</summary>
static class RowCheck
{
    public static void Run(string folder)
    {
        int n = 0, bad = 0;
        foreach (string f in Directory.GetFiles(folder, "*.txt").OrderBy(f => f))
        {
            string text = File.ReadAllText(f); if (!text.Contains(" shops")) continue; StationShape plain = StationShape.Parse(text), let = StationShape.Parse(Regex.Replace(text, @"(?m)^(dress .*?shops[^ \r\n]*)", "$1 let", RegexOptions.None)); if (!plain.Works || plain.Dress.Let) continue;
            string name = Path.GetFileNameWithoutExtension(f), said = ""; var runs = ModernStation.ShopRuns(let); n++; void Fail(string w) { bad++; Console.WriteLine($"FAIL {name}: {w}"); }
            if (StationShape.Parse(let.ToText()).Name != let.Name || let.Name == plain.Name) Fail("the record");
            if (runs.SelectMany(r => r).Distinct().Count() != runs.Sum(r => r.Length) || runs.Exists(r => r.Length == 0 || r.Length > 5)) Fail("the bays");
            for (int l = 0; l < 3; l++)
            {
                Mesh whole = ModernStation.Build(plain, l), rest = ModernStation.Build(let, l); var parts = runs.ConvertAll(r => ModernStation.BuildShops(let, r, l)); int sum = rest.Triangles + parts.Sum(p => p.Triangles); if (sum != whole.Triangles) Fail($"LOD{l} {sum} triangles, not {whole.Triangles}");
                Vector3 Sum(Mesh m) { double x = 0, y = 0, z = 0; foreach (var v in m.V) { x += v.P.X; y += v.P.Y; z += v.P.Z; } return new((float)x, (float)y, (float)z); } Vector3 d = Sum(whole) - Sum(rest); foreach (var p in parts) d -= Sum(p); if (d.Length() > 0.5f + whole.V.Count * 1e-5f) Fail($"LOD{l} in other places, {d}");
                if (parts.Sum(p => p.Lamps.Count) + rest.Lamps.Count != whole.Lamps.Count || parts.Sum(p => p.Things.Count) + rest.Things.Count != whole.Things.Count) Fail($"LOD{l} lamps"); if (l == 0) said = string.Join(" ", parts.Select(p => p.Triangles / 1000 + "k"));
            }
            var w = new Walkways(let); Console.WriteLine($"{name}: {runs.Count} companies, bays {string.Join(" ", runs.Select(r => r.Length))}, floors {string.Join(" ", runs.Select(r => ModernStation.ShopFloors(let, r)))}, lot {w.LotW} x {w.LotD}, {said}");
        }
        Console.WriteLine($"{n} stations with shops, {bad} failures");
    }
}
