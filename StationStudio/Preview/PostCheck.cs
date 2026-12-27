using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using StationStudio;

namespace StationStudio.Preview;

/// <summary>"posts": the columns that are things of their own stand exactly where the station's model would have them, and each looks as it would there.</summary>
static class PostCheck
{
    public static void Run()
    {
        int bad = 0, all = 0, kinds = 0; var names = new HashSet<string>();
        string[] lines = { "straight", "R300", "R-300", "480 m" }, plans = { "-2,2", "-10,-6,6,10", "-10,0,10", "0:right+", "0:left+", "-19,-15,-5,5,15,19", "-7,7~0.6", "-22,-12,-2,2,12,22" };
        for (int i = 0; i < 96; i++)
        {
            string l = lines[i % 4], p = plans[i / 4 % 8]; var bz = LayoutCheck.Curves(l); float half = new Alignment(bz).Length / 2; var plan = LayoutCheck.Parse(p, half); if (plan == null) { Console.WriteLine("none " + p); continue; }
            var posts = new Posts(Posts.Steps[(i / 32 * 2 + i) % 3], (i / 32 * 2 + i / 4) % 4, (i / 3 + i) % 2 == 1); float floor = new[] { -6.3f, -10f, -14.9f, -19.95f }[(i + i / 8) % 4], extra = l == "R-300" ? 0f : new[] { 0f, 15f }[i / 8 % 2]; bool inside = i % 5 != 0; var line = new Alignment(bz);
            var ground = Viaduct.Rows(line.Z0, line.Z1, extra, posts).Select((z, k) => k == 2 ? float.NaN : floor + MathF.Sin(z / 17) * .8f).ToArray(); StationShape shape;
            try { shape = new StationShape(i % 3 == 0 ? "modern-dark" : "modern", bz, 1, true, floor, plan, ground: ground, inside: inside, extra: extra, dress: new Dress { Posts = posts, Shops = i % 2 == 0, Let = i % 4 == 0 }); } catch (ArgumentException x) { Console.WriteLine($"FAIL {i} {p} {l}: {x.Message}"); bad++; continue; }
            var again = StationShape.Parse(shape.ToText()); if (again.ToText() != shape.ToText() || again.Name != shape.Name) { Console.WriteLine($"FAIL {i}: the record reads back differently"); bad++; }
            ModernStation.ShowApart = false; var bare = ModernStation.Build(shape, 0); ModernStation.ShowApart = true; var full = ModernStation.Build(shape, 0); ModernStation.ShowApart = false;
            if (shape.Dress.Let) { var b2 = shape.Dress; b2.Let = false; ModernStation.ShowApart = false; bare = ModernStation.Build(shape, 0); ModernStation.ShowApart = true; full = ModernStation.Build(shape, 0); ModernStation.ShowApart = false; b2.Let = true; }
            // the triangles only the full one has
            (int, int, int, int, int, int) Key(Mesh m, int t) { Vector3 c = (m.V[t * 3].P + m.V[t * 3 + 1].P + m.V[t * 3 + 2].P) / 3, n = m.V[t * 3].P; return ((int)MathF.Round(c.X * 500), (int)MathF.Round(c.Y * 500), (int)MathF.Round(c.Z * 500), (int)MathF.Round(n.X * 500), (int)MathF.Round(n.Y * 500), (int)MathF.Round(n.Z * 500)); }
            var there = new Dictionary<(int, int, int, int, int, int), int>(); for (int t = 0; t < bare.Triangles; t++) { var k = Key(bare, t); there[k] = there.GetValueOrDefault(k) + 1; }
            var only = new List<Vector3>(); int extraTris = 0; for (int t = 0; t < full.Triangles; t++) { var k = Key(full, t); if (there.GetValueOrDefault(k) > 0) { there[k]--; continue; } extraTris++; for (int j = 0; j < 3; j++) only.Add(StationShape.ToMap(shape.Spec.Line, full.V[t * 3 + j].P)); }
            var own = new List<Vector3>(); int ownTris = 0; var set = ModernStation.PostsOf(again); foreach (Post q in set)
            {
                names.Add(q.Kind); var m = ModernStation.BuildPost(q, Recipe.Get(shape.Template), 0); ownTris += m.Triangles; float c = MathF.Cos(q.Heading), s = MathF.Sin(q.Heading);
                foreach (Vtx v in m.V) own.Add(q.At + new Vector3(v.P.X * c + v.P.Z * s, v.P.Y, -v.P.X * s + v.P.Z * c));
                for (int t = 0; t < m.Triangles; t++) if (Vector3.Dot(Vector3.Cross(m.V[t * 3 + 1].P - m.V[t * 3].P, m.V[t * 3 + 2].P - m.V[t * 3].P), m.V[t * 3].N) < 0) { Console.WriteLine($"FAIL {i}: a triangle of {q.Kind} looks inwards"); bad++; break; }
                for (int lod = 1; lod < 3; lod++) if (GameModel.From(ModernStation.BuildPost(q, Recipe.Get(shape.Template), lod)).Indices == 0) { Console.WriteLine($"FAIL {i}: {q.Kind} has nothing in LOD{lod}"); bad++; }
            }
            // every corner of one near a corner of the other
            float Far(List<Vector3> a, List<Vector3> b) { var cells = new Dictionary<(int, int), List<Vector3>>(); foreach (Vector3 q in b) { var k = ((int)MathF.Floor(q.X / 2), (int)MathF.Floor(q.Z / 2)); if (!cells.TryGetValue(k, out var c)) cells[k] = c = new(); c.Add(q); } float worst = 0; foreach (Vector3 q in a.Distinct()) { float best = 9; int x = (int)MathF.Floor(q.X / 2), z = (int)MathF.Floor(q.Z / 2); for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (cells.TryGetValue((x + dx, z + dz), out var c)) foreach (Vector3 r in c) best = MathF.Min(best, Vector3.Distance(q, r)); worst = MathF.Max(worst, best); } return worst; }
            float f1 = Far(only, own), f2 = Far(own, only); all += set.Count; float most = posts.More > 0f ? .17f : .09f; /* there it is bent with the track, here it is not */ bool ok = extraTris == ownTris && f1 < most && f2 < most && set.Count > 0; if (!ok) bad++;
            if (!ok || i % 16 == 0) Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {i} {p} {l} {posts.ToText()} floor {floor} +{extra}: {set.Count} columns of {set.Select(q => q.Kind).Distinct().Count()} kinds, {extraTris} / {ownTris} triangles, off by {f1:0.000} / {f2:0.000} m");
        }
        kinds = names.Count; Console.WriteLine($"{all} columns of {kinds} kinds, {bad} bad");
    }
}
