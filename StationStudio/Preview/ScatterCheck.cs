using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>"scatter folder": Scatter must not change what a station looks like without its pictures, and not make models much larger.</summary>
static class ScatterCheck
{
    public static void Run(string folder)
    {
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => { try { return File.ReadLines(f).FirstOrDefault()?.StartsWith("StationShape") == true; } catch (IOException) { return false; } }).OrderBy(f => f).ToArray();
        var said = new List<string>(); var extra = new Dictionary<string, long>(); int bad = 0, done = 0; var sum = new long[3, 4]; double most = 0; string worst = "";
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
        {
            StationShape s; try { s = StationShape.Parse(File.ReadAllText(f)); } catch (Exception) { return; }
            for (int l = 0; l < 3; l++)
            {
                Mesh Make() => ModernStation.Build(s, l); Mesh a = Make(), b = Make(); var e = new List<string>(); int n = a.Triangles; Scatter.Apply(b, s.Spec.Look, l);
                double[] Areas(Mesh m) { var r = new double[(int)Mat.Count]; for (int t = 0; t < m.Triangles; t++) r[(int)m.M[t]] += Vector3.Cross(m.V[t * 3 + 1].P - m.V[t * 3].P, m.V[t * 3 + 2].P - m.V[t * 3].P).Length() / 2; return r; }
                double[] x = Areas(a), y = Areas(b); for (int i = 0; i < x.Length; i++) if (Math.Abs(x[i] - y[i]) > .02 + x[i] * 1e-4) e.Add($"{(Mat)i} {x[i]:0.00} -> {y[i]:0.00} m2");
                int flip = 0, nan = 0, scale = 0; for (int t = 0; t < b.Triangles; t++)
                {
                    Vtx p = b.V[t * 3], q = b.V[t * 3 + 1], r = b.V[t * 3 + 2]; Vector3 c = Vector3.Cross(q.P - p.P, r.P - p.P); if (!float.IsFinite(c.X + c.Y + c.Z + p.UV.X + p.UV.Y + q.UV.X + q.UV.Y + r.UV.X + r.UV.Y + p.N.X)) nan++; if (c.LengthSquared() > 1e-10f && Vector3.Dot(c, p.N + q.N + r.N) < 0) { if (flip++ == 0) e.Add($"{b.M[t]} {p.P} {q.P} {r.P} n {p.N} {q.N} {r.N} area {c.Length() / 2}"); }
                    // a picture must be neither stretched nor torn: the corners are still as far apart in it as they are in the model
                    if (b.M[t] is Mat.RoofMetal or Mat.Paver or Mat.Coping or Mat.Tactile or Mat.Concrete && c.Length() > .02f) { Vector2 d = q.UV - p.UV, g = r.UV - p.UV; float uv = MathF.Abs(d.X * g.Y - d.Y * g.X); if (uv > c.Length() * 1.6f) scale++; }
                }
                int flip0 = 0, scale0 = 0; for (int t = 0; t < n; t++) { Vtx p = a.V[t * 3], q = a.V[t * 3 + 1], r = a.V[t * 3 + 2]; Vector3 c = Vector3.Cross(q.P - p.P, r.P - p.P); if (c.LengthSquared() > 1e-10f && Vector3.Dot(c, p.N + q.N + r.N) < 0) flip0++; if (a.M[t] is Mat.RoofMetal or Mat.Paver or Mat.Coping or Mat.Tactile or Mat.Concrete && c.Length() > .02f) { Vector2 d = q.UV - p.UV, g = r.UV - p.UV; if (MathF.Abs(d.X * g.Y - d.Y * g.X) > c.Length() * 1.6f) scale0++; } }
                if (nan > 0) e.Add($"{nan} not a number"); if (flip > flip0) e.Add($"{flip} turned over, {flip0} before"); if (scale > scale0 * 40 + 0 && scale0 == 0) e.Add($"{scale} stretched");
                GameModel with = GameModel.From(Make(), s.Spec.Look, l); GameModel plain = GameModel.From(Make(), s.Spec.Look, -1);
                Interlocked.Add(ref sum[l, 0], plain.Vertices); Interlocked.Add(ref sum[l, 1], with.Vertices); Interlocked.Add(ref sum[l, 2], plain.Indices / 3); Interlocked.Add(ref sum[l, 3], with.Indices / 3);
                foreach (var g in with.Parts) foreach (var t in g.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) { e.Add("tangents"); break; }
                lock (said) { for (int t = n; t < b.Triangles; t++) { string k = $"LOD{l} {b.M[t]}"; extra[k] = extra.GetValueOrDefault(k) + 1; } double more = with.Vertices / (double)plain.Vertices; if (more > most) { most = more; worst = $"{Path.GetFileName(f)} LOD{l} {plain.Vertices} -> {with.Vertices}"; } if (e.Count > 0) { bad++; said.Add($"FAIL {Path.GetFileName(f)} LOD{l}: {string.Join("; ", e)}"); } }
            }
            Interlocked.Increment(ref done);
        });
        foreach (var g in extra.OrderByDescending(g => g.Value).Take(8)) Console.WriteLine($"  {g.Key}: {g.Value} more triangles"); foreach (string x in said.Take(20)) Console.WriteLine(x); for (int l = 0; l < 3; l++) Console.WriteLine($"LOD{l}: corners {sum[l, 0]} -> {sum[l, 1]} ({sum[l, 1] * 100.0 / Math.Max(1, sum[l, 0]) - 100:0.0} % more), triangles {sum[l, 2]} -> {sum[l, 3]}"); Console.WriteLine($"{done} stations, {bad} bad; most: x{most:0.00} {worst}");
    }
}
