using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>"flicker [record]": faces of different materials that lie in the same plane and cover each other. The game draws now one and now the other.</summary>
static class FlickerCheck
{
    const float Cell = .1f, Near = .0025f;
    /// <summary>ALL=1: each plane by itself, not only the first of its kind.</summary>
    static readonly bool All = Environment.GetEnvironmentVariable("ALL") != null;

    public static void Run(string[] args)
    {
        var jobs = new List<(string Name, StationSpec S)>(); int bad = 0;
        if (args.Length > 0) { var r = StationShape.Parse(File.ReadAllText(args[0])); var s = r.Spec; if (Environment.GetEnvironmentVariable("UNFOLD") != null) { var points = File.ReadLines(args[0]).Select(l => l.Split(' ')).Where(w => w.Length == 3 && w.All(o => float.TryParse(o, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))).Select(w => new Vector3(N(w[0]), N(w[1]), N(w[2]))).ToList(); float was = new Alignment(points).Length; int n = Joints.Unfold(points); s = r.Spec; s.Track = new Alignment(points); Console.WriteLine($"{n} joints put right, {was:0.00} m -> {s.Track.Length:0.00} m"); s.Length = s.Track.Length; } jobs.Add((Path.GetFileName(args[0]), s)); }
        else foreach (float extra in new[] { 0f, 15f, 30f, 52.5f }) foreach (float slope in new[] { 0f, .015f }) foreach (float floor in new[] { -9.5f, -13.5f, -19.4f }) foreach (string plan in new[] { "-2,2", "0", "-9,-5,5,9" })
        {
            float len = 2 * extra + 130; var line = FreeCheck.Drive((int)len, _ => 0, _ => slope); var track = new Alignment(line); var s = new StationSpec { Track = track, Length = track.Length, Plan = LayoutCheck.Parse(plan, track.Length / 2), Floor = floor, Inside = true, Extra = extra, Back = true };
            s.Wells = Well.Further(extra); if (extra > 0f) { s.RisingAt = Rising.UsualFoot; if (s.Rising is Rising up && s.Wells != null && s.Wells[0] - Well.End < up.Top + 2.8f) s.Wells = new[] { s.Wells[1] }; } jobs.Add(($"{plan} +{extra} {floor} {slope * 100:0.0}%", s));
        }
        for (int shown = 0; shown < (args.Length > 0 ? 12 : 1); shown++)
        {
            if (args.Length > 0) ModernStation.Shown = shown; Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 6 }, j =>
        {
            // with the seed of each station a different one of the twelve kinds; a record is tried with all of them
            string t = One(j.S, out int n); lock (jobs) { if (n > 0) { bad++; Console.WriteLine($"FAIL {j.Name}{(args.Length > 0 ? " kind " + ModernStation.Shown : "")}: {t}"); } }
            });
        }
        Console.WriteLine($"{jobs.Count * (args.Length > 0 ? 12 : 1) - bad} of {jobs.Count * (args.Length > 0 ? 12 : 1)} stations without faces in each other's place");
    }

    static float N(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    static string One(StationSpec s, out int count)
    {
        Mesh m = ModernStation.Build(s, 0); Alignment a = s.Line; var at = new Dictionary<(int, int, int, int), List<(float D, Mat M)>>(); var hits = new Dictionary<string, (int N, Vector3 P)>(); var depth = new Dictionary<string, (float, float)>(); float low = s.Floor + 4.7f;
        for (int i = 0; i < m.Triangles; i++)
        {
            Mat mat = m.M[i]; if (mat == Mat.Glass || mat == Mat.GlassFrit) continue; Vector3 p = m.V[i * 3].P, q = m.V[i * 3 + 1].P, r = m.V[i * 3 + 2].P, n = Vector3.Cross(q - p, r - p); if (n.LengthSquared() < 1e-8f) continue; n = Vector3.Normalize(n);
            if (MathF.Max(p.Y, MathF.Max(q.Y, r.Y)) < low) continue; int axis = MathF.Abs(n.X) > .9995f ? 0 : MathF.Abs(n.Y) > .9995f ? 1 : MathF.Abs(n.Z) > .9995f ? 2 : 3; if (axis == 3) continue;
            Vector2 F(Vector3 v) => axis == 0 ? new(v.Z, v.Y) : axis == 1 ? new(v.X, v.Z) : new(v.X, v.Y); float D(Vector3 v) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z; int sign = (axis == 0 ? n.X : axis == 1 ? n.Y : n.Z) > 0 ? 1 : -1; if (axis == 0 && p.Y < Viaduct.Under && p.X * sign < 0) continue;       // backs of things before a wall
            Vector2 u = F(p), v2 = F(q), w = F(r); int x0 = (int)MathF.Ceiling(MathF.Min(u.X, MathF.Min(v2.X, w.X)) / Cell), x1 = (int)MathF.Floor(MathF.Max(u.X, MathF.Max(v2.X, w.X)) / Cell), y0 = (int)MathF.Ceiling(MathF.Min(u.Y, MathF.Min(v2.Y, w.Y)) / Cell), y1 = (int)MathF.Floor(MathF.Max(u.Y, MathF.Max(v2.Y, w.Y)) / Cell);
            float area = (v2.X - u.X) * (w.Y - u.Y) - (v2.Y - u.Y) * (w.X - u.X); if (MathF.Abs(area) < 1e-6f) continue;
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
            {
                var c = new Vector2(x * Cell, y * Cell); float e0 = ((v2.X - u.X) * (c.Y - u.Y) - (v2.Y - u.Y) * (c.X - u.X)) / area, e1 = ((w.X - v2.X) * (c.Y - v2.Y) - (w.Y - v2.Y) * (c.X - v2.X)) / area, e2 = 1 - e0 - e1; if (e0 < .001f || e1 < .001f || e2 < .001f) continue;
                float d = D(p) * e1 + D(q) * e2 + D(r) * e0; var key = (axis * sign * 2 + (axis == 0 ? sign * 7 : 0), x, y, (int)MathF.Floor(d / .5f)); if (!at.TryGetValue(key, out var list)) at[key] = list = new(2);
                foreach (var o in list) if (o.M != mat && MathF.Abs(o.D - d) < Near) { string k = $"{(axis == 0 ? "x" : axis == 1 ? "y" : "z")}{(sign > 0 ? "+" : "-")} {(o.M < mat ? o.M + "/" + mat : mat + "/" + o.M)}{(All ? $" [{d:0.0}]" : "")}"; float other = o.D; Vector3 place = axis == 0 ? new(d, c.Y, c.X) : axis == 1 ? new(c.X, d, c.Y) : new(c.X, c.Y, d); hits[k] = hits.TryGetValue(k, out var h) ? (h.N + 1, h.P) : (1, place); if (h.N == 0) depth[k] = (other, d); break; }
                list.Add((d, mat));
            }
        }
        count = hits.Values.Count(h => h.N >= (All ? 4 : 70)); return string.Join("; ", hits.Where(h => h.Value.N >= (All ? 4 : 70)).OrderByDescending(h => h.Value.N).Take(All ? 200 : 8).Select(h => $"{h.Key} {h.Value.N * Cell * Cell:0.00} m2 at {h.Value.P.X:0.00} {h.Value.P.Y:0.00} {h.Value.P.Z:0.00} ({depth[h.Key].Item1:0.0000}|{depth[h.Key].Item2:0.0000})"));
    }
}
