using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using StationStudio;

/// <summary>"moved [folder with records]": a copy at another place is the same station there: seen from its building nothing differs, and on the map everything is where the move takes it.</summary>
static class MovedCheck
{
    public static void Run(string folder)
    {
        string[] files = Directory.GetFiles(folder); var bad = new ConcurrentBag<string>(); int done = 0, crossed = 0, linked = 0, columns = 0; float worst = 0f, worstMap = 0f, worstMesh = 0f; object gate = new object();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 12 }, file =>
        {
            string name = Path.GetFileNameWithoutExtension(file); StationShape s; try { s = StationShape.Parse(File.ReadAllText(file)); } catch { return; }
            int seed = 0; foreach (char ch in name) seed = seed * 31 + ch; var random = new Random(seed); float text = 0f, map = 0f, mesh = 0f;
            for (int k = 0; k < 3; k++)
            {
                float turn = k == 0 ? 0f : (float)(random.NextDouble() * 6.0 - 3.0), c = MathF.Cos(turn), n = MathF.Sin(turn);
                var from = s.Works ? new Walkways(s).Origin : s.Line.Origin; Vector3 to = from + new Vector3((float)random.NextDouble() * 900f - 450f, (float)random.NextDouble() * 30f - 15f, (float)random.NextDouble() * 900f - 450f);
                Vector3 Go(Vector3 p) { p -= from; return to + new Vector3(p.X * c + p.Z * n, p.Y, -p.X * n + p.Z * c); }
                StationShape o = s.Moved(from, to, turn); void Fail(string why) => bad.Add($"{name} (turn {turn:0.00}): {why}");
                if (o.Name != s.Name || !o.IsMoved || s.IsMoved || o.Key == s.Key || s.Key != s.Name) Fail("name");
                void Far(ref float most, Vector3 a, Vector3 b, float allowed, string what) { float d = Vector3.Distance(a, b); most = MathF.Max(most, d); if (d > allowed) Fail($"{what} {d:0.000} m off"); }
                if (o.Track.Length != s.Track.Length) Fail("track"); for (int i = 0; i < s.Track.Length; i++) Far(ref map, Go(s.Track[i]), o.Track[i], 0.005f, "track");
                for (int i = 0; i < (s.Links?.Count ?? 0); i++) for (int j = 0; j < s.Links![i].Length; j++) Far(ref map, Go(s.Links[i][j]), o.Links[i][j], 0.005f, "link");
                for (int i = 0; i < (s.Passages?.Count ?? 0); i++) for (int j = 0; j < s.Passages![i].Length; j++) Far(ref map, Go(s.Passages[i][j]), o.Passages[i][j], 0.005f, "covered way of its own");
                for (int i = 0; i < s.Sections.Count; i++) for (float z = s.Sections[i].Line.Z0; z <= s.Sections[i].Line.Z1; z += 7f)
                {
                    Alignment a = s.Sections[i].Bent, b = o.Sections[i].Bent; var p = new Vector3(5f, 1f, z); Far(ref map, Go(StationShape.ToMap(a, a.Map(p))), StationShape.ToMap(b, b.Map(p)), 0.005f, "line");
                    a = s.Sections[i].Spec.Line; b = o.Sections[i].Spec.Line; Far(ref map, Go(StationShape.ToMap(a, a.Map(p))), StationShape.ToMap(b, b.Map(p)), 0.005f, "line of the spec");
                }
                if (!s.Works) continue;
                Walkways u = new Walkways(s), v = new Walkways(o); Far(ref map, to, v.Origin, 0.005f, "building"); if (MathF.Abs(MathF.IEEERemainder(v.Heading - u.Heading - turn, 2f * MathF.PI)) > 1e-4f) Fail("heading");
                void Same(List<Vector3[]> a, List<Vector3[]> b, string what) { if (a.Count != b.Count) { Fail(what + ": other number"); return; } for (int i = 0; i < a.Count; i++) for (int j = 0; j < a[i].Length; j++) { Far(ref text, a[i][j], b[i][j], 0.01f, what); Far(ref map, Go(u.ToMap(a[i][j])), v.ToMap(b[i][j]), 0.01f, what); } }
                Same(u.Waiting, v.Waiting, "platforms"); Same(u.Squares, v.Squares, "squares"); Same(u.Pits, v.Pits, "pits");
                Same(u.Ways.ConvertAll(w => new[] { w.A, w.B, w.C, w.D }), v.Ways.ConvertAll(w => new[] { w.A, w.B, w.C, w.D }), "ways"); Same(u.Paths.ConvertAll(w => new[] { w.A, w.B, w.C, w.D }), v.Paths.ConvertAll(w => new[] { w.A, w.B, w.C, w.D }), "paths");
                Same(u.Stops.ConvertAll(p => new[] { p.P }), v.Stops.ConvertAll(p => new[] { p.P }), "stops"); Same(u.Doors.ConvertAll(p => new[] { p.P }), v.Doors.ConvertAll(p => new[] { p.P }), "doors");
                List<Post> e = ModernStation.PostsOf(s), f = ModernStation.PostsOf(o); if (e.Count != f.Count) Fail("columns"); else for (int i = 0; i < e.Count; i++) { Far(ref map, Go(e[i].At), f[i].At, 0.01f, "column"); if (e[i].Kind != f[i].Kind) Fail("kind of a column"); }
                if (k == 1) lock (gate) { columns += e.Count; if (s.Cross != null) crossed++; if (s.Links != null) linked++; }
                if (s.Cross != null)
                {
                    if (o.Cross.Lower.Spec.Under != o.Cross || o.Spec.Cross != o.Cross || o.Cross.Lower == s.Cross.Lower) Fail("cross"); Alignment a = s.Cross.Lower.Bent, b = o.Cross.Lower.Bent;
                    for (float z = a.Z0; z <= a.Z1; z += 7f) Far(ref map, Go(StationShape.ToMap(a, a.Map(new Vector3(3f, 0f, z)))), StationShape.ToMap(b, b.Map(new Vector3(3f, 0f, z))), 0.005f, "lower line");
                    if (s.Cross.Lower.Line.Origin != StationShape.Parse(s.ToText()).Cross.Lower.Line.Origin) Fail("the first one was changed");
                }
                if (k == 2)
                {
                    StationStudio.Mesh g = ModernStation.Build(s, 2), h = ModernStation.Build(o, 2); if (g.V.Count != h.V.Count) Fail($"model: {g.V.Count} and {h.V.Count} corners"); else for (int i = 0; i < g.V.Count; i++) Far(ref mesh, g.V[i].P, h.V[i].P, 0.02f, Environment.GetEnvironmentVariable("SHOW") != null ? $"model {g.M[i / 3]} at {g.V[i].P:0.00}, lower {(s.Cross == null ? default : s.Cross.Lower.FromMap(StationShape.ToMap(s.Line, g.V[i].P))):0.00}" : "model");
                    Vector2[] p = Outline.Of(s), q = Outline.Of(o); if ((p == null) != (q == null)) Fail("outline");
                }
            }
            lock (gate) { done++; worst = MathF.Max(worst, text); worstMap = MathF.Max(worstMap, map); worstMesh = MathF.Max(worstMesh, mesh); }
        });
        Console.WriteLine($"{done} of {files.Length} records, {crossed} cross, {linked} with ways to others, {columns} columns: most {worst * 1000f:0.0} mm off seen from the building, {worstMap * 1000f:0.0} mm on the map, {worstMesh * 1000f:0.0} mm in the models");
        foreach (string s in bad.GroupBy(b => b).Select(b => b.Key).OrderBy(b => b).Take(30)) Console.WriteLine("  " + s); Console.WriteLine($"{bad.Count} wrong");
    }
}
