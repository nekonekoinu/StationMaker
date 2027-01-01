using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>"grounds [file or folder ...]": is the ground made level (LevelGround) under every floor that lies right on it?</summary>
static class GroundCheck
{
    public static void Run(string[] args)
    {
        var files = args.SelectMany(a => Directory.Exists(a) ? Directory.GetFiles(a, "*.txt") : new[] { a }).ToList(); int bad = 0, with = 0, without = 0; var sizes = new HashSet<(int, int)>();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
        {
            string text = File.ReadAllText(f); if (!text.StartsWith("station") && !text.Contains("\ntrack")) return; StationShape shape; try { shape = StationShape.Parse(text); } catch (Exception e) { lock (sizes) Console.WriteLine($"{Path.GetFileName(f)}: no record ({e.Message})"); return; }
            List<LevelGround> all = ModernStation.GroundsOf(shape); string said = ""; bool wrong = false;
            foreach (LevelGround g in all) { lock (sizes) sizes.Add((g.HalfX, g.HalfZ)); if (!float.IsFinite(g.At.X + g.At.Y + g.At.Z + g.Heading) || g.HalfX > 1500 || g.HalfZ > 1500) { wrong = true; said += " strange size"; } said += $" {g.HalfX / 5f:0.0}x{g.HalfZ / 5f:0.0}@{g.At.Y - shape.Line.Origin.Y:0.00}"; }
            foreach (StationShape.Section o in shape.Sections)
            {
                StationSpec s = o.Spec; if (o.Bare || o.Gate || !(o.Elevated || s.Grand != null) || all.Count == 0) continue; Mesh m = ModernStation.Build(s, 0); float worst = 0f; Vector3 at = default; float area = 0f, off = 0f;
                for (int i = 0; i < m.Triangles; i++)
                {
                    Vector3 p = m.V[i * 3].P, q = m.V[i * 3 + 1].P, r = m.V[i * 3 + 2].P, n = Vector3.Cross(q - p, r - p); if (n.Y < 1e-5f || n.Y < n.Length() * .98f) continue; Vector3 c = (p + q + r) / 3f; float foot = s.Line.Rise(0f);
                    if (o.Elevated ? MathF.Abs(c.Y - s.Floor - foot) > .05f : !(MathF.Abs(c.Y - s.Grand.Ground(1) - .16f) < .05f && GrandHall.Seen(s.Line, c).X > s.Grand.Outer + 1.5f || MathF.Abs(c.Y - s.Grand.Ground(-1) - .16f) < .05f && GrandHall.Seen(s.Line, c).X < -s.Grand.Outer - 1.5f)) continue;
                    foreach (Vector3 v in new[] { c, p * .9f + c * .1f, q * .9f + c * .1f, r * .9f + c * .1f })
                    {
                        Vector3 w = StationShape.ToMap(s.Line, v); float d = all.Where(g => MathF.Abs(g.At.Y - w.Y) < .3f).Select(g => Out(g, w)).DefaultIfEmpty(99f).Min(); if (d > worst) { worst = d; at = v; } if (d > .3f) off += n.Length() / 8f;
                    }
                    area += n.Length() / 2f;
                }
                if (area < 20f || worst > .3f) { said += $" | floors {area:0} m2, {off:0} m2 beside it, up to {worst:0.0} m at {at.X:0.0},{at.Y:0.0},{at.Z:0.0}"; wrong |= area < 20f || off > area * .025f; }
            }
            lock (sizes) { if (all.Count > 0) with++; else without++; if (wrong) bad++; if (all.Count > 0 || wrong) Console.WriteLine($"{(wrong ? "FAIL " : "")}{Path.GetFileName(f)}:{said}"); }
        });
        Console.WriteLine($"{with} stations level the ground, {without} do not; {sizes.Count} sizes; {bad} wrong");
    }

    static float Out(LevelGround g, Vector3 p)
    {
        float x = p.X - g.At.X, z = p.Z - g.At.Z, s = MathF.Sin(g.Heading), c = MathF.Cos(g.Heading); return MathF.Max(0f, MathF.Max(MathF.Abs(x * c - z * s) - g.HalfX / 10f, MathF.Abs(x * s + z * c) - g.HalfZ / 10f));
    }
}
