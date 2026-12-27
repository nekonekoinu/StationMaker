using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Makes a model for a greater distance out of a fine one, so that whoever brings a building need not do it: edges are drawn together one after the
    /// other, those first whose loss is seen least (after Garland and Heckbert, "Surface Simplification Using Quadric Error Metrics"). Corners only
    /// move to places where there was one, and pictures stay where they are on the faces.
    /// </summary>
    public static class Fewer
    {
        struct Quadric
        {
            double a, b, c, d, e, f, g, h, i, j;    // xx xy xz xw yy yz yw zz zw ww
            public void Add(double x, double y, double z, double w, double by) { a += by * x * x; b += by * x * y; c += by * x * z; d += by * x * w; e += by * y * y; f += by * y * z; g += by * y * w; h += by * z * z; i += by * z * w; j += by * w * w; }
            public void Add(in Quadric q) { a += q.a; b += q.b; c += q.c; d += q.d; e += q.e; f += q.f; g += q.g; h += q.h; i += q.i; j += q.j; }
            public double At(Vector3 p) { double x = p.X, y = p.Y, z = p.Z; return Math.Max(0, a * x * x + 2 * b * x * y + 2 * c * x * z + 2 * d * x + e * y * y + 2 * f * y * z + 2 * g * y + h * z * z + 2 * i * z + j); }
        }

        struct Corner { public int P; public Vector3 N; public Vector2 UV; }

        /// <summary>v: three per triangle; s: what each triangle is made of, faces of different kinds keep their border.</summary>
        public static void Make(IReadOnlyList<Vtx> v, IReadOnlyList<int> s, int target, List<Vtx> outV, List<int> outS)
        {
            var places = new List<Vector3>(); var known = new Dictionary<(int, int, int), int>(); var corners = new Corner[v.Count]; var kind = new List<int>(s); var alive = new List<int>(s.Count);
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i].P; var key = ((int)MathF.Round(p.X * 2000f), (int)MathF.Round(p.Y * 2000f), (int)MathF.Round(p.Z * 2000f)); if (!known.TryGetValue(key, out int id)) { known[key] = id = places.Count; places.Add(p); }
                corners[i] = new Corner { P = id, N = v[i].N, UV = v[i].UV };
            }
            var q = new Quadric[places.Count]; var edges = new Dictionary<(int, int), (int Tri, int Count, bool Border)>();
            for (int t = 0; t < s.Count; t++)
            {
                int a = corners[t * 3].P, b = corners[t * 3 + 1].P, c = corners[t * 3 + 2].P; if (a == b || b == c || a == c) continue; Vector3 n = Vector3.Cross(places[b] - places[a], places[c] - places[a]); float area = n.Length(); if (area < 1e-9f) continue; n /= area; alive.Add(t);
                double w = -Vector3.Dot(n, places[a]); foreach (int k in new[] { a, b, c }) q[k].Add(n.X, n.Y, n.Z, w, area);
                for (int j = 0; j < 3; j++)
                {
                    Corner x = corners[t * 3 + j], y = corners[t * 3 + (j + 1) % 3]; var key = x.P < y.P ? (x.P, y.P) : (y.P, x.P); if (!edges.TryGetValue(key, out var e)) { edges[key] = (t, 1, false); continue; }
                    edges[key] = (e.Tri, e.Count + 1, e.Border || kind[e.Tri] != kind[t]);
                }
            }
            // where a surface ends, or another material begins, the line itself counts
            foreach (var e in edges)
            {
                if (e.Value.Count > 1 && !e.Value.Border) continue; Vector3 a = places[e.Key.Item1], b = places[e.Key.Item2], d = b - a; int t = e.Value.Tri * 3; Vector3 n = Vector3.Cross(places[corners[t + 1].P] - places[corners[t].P], places[corners[t + 2].P] - places[corners[t].P]), o = Vector3.Cross(d, n); if (o.LengthSquared() < 1e-16f) continue; o = Vector3.Normalize(o);
                double w = -Vector3.Dot(o, a), by = d.LengthSquared() * 2; q[e.Key.Item1].Add(o.X, o.Y, o.Z, w, by); q[e.Key.Item2].Add(o.X, o.Y, o.Z, w, by);
            }
            var at = new List<int>[places.Count]; var touched = new bool[places.Count]; var order = new List<(double Cost, int From, int To)>(); var seen = new HashSet<(int, int)>(); int left = alive.Count, wide = 1;
            for (int pass = 0; pass < 400 && left > target; pass++)
            {
                for (int i = 0; i < at.Length; i++) { at[i]?.Clear(); touched[i] = false; } order.Clear(); seen.Clear();
                foreach (int t in alive) for (int j = 0; j < 3; j++) (at[corners[t * 3 + j].P] ??= new List<int>(8)).Add(t);
                foreach (int t in alive) for (int j = 0; j < 3; j++)
                {
                    int a = corners[t * 3 + j].P, b = corners[t * 3 + (j + 1) % 3].P; if (!seen.Add(a < b ? (a, b) : (b, a))) continue; Quadric sum = q[a]; sum.Add(q[b]); double there = sum.At(places[b]), here = sum.At(places[a]); float far = (places[a] - places[b]).LengthSquared();
                    // among those that lose nothing the short ones first
                    order.Add((there + 1e-7 * far, a, b)); order.Add((here + 1e-7 * far, b, a));
                }
                order.Sort((x, y) => { int c = x.Cost.CompareTo(y.Cost); if (c != 0) return c; c = x.From.CompareTo(y.From); return c != 0 ? c : x.To.CompareTo(y.To); }); int done = 0, most = Math.Max(8, order.Count / 12);
                // the dear ones wait for a later round, when nothing cheap is left
                double limit = order[Math.Min(order.Count - 1, most * wide)].Cost;
                foreach (var (cost, from, to) in order)
                {
                    if (left <= target || done >= most || cost > limit) break; if (touched[from] || touched[to] || !Fits(from, to)) continue;
                    Collapse(from, to); done++;
                }
                alive.RemoveAll(t => corners[t * 3].P == corners[t * 3 + 1].P || corners[t * 3 + 1].P == corners[t * 3 + 2].P || corners[t * 3].P == corners[t * 3 + 2].P); left = alive.Count; if (done > most / 8) wide = 1; else if (most * wide < order.Count) wide *= 2; else if (done == 0) break;
            }
            foreach (int t in alive) { for (int j = 0; j < 3; j++) { Corner c = corners[t * 3 + j]; outV.Add(new Vtx { P = places[c.P], N = c.N, UV = c.UV }); } outS.Add(kind[t]); }

            bool Fits(int from, int to)
            {
                _map.Clear();
                foreach (int t in at[from]) if (Has(t, to)) { int i = Of(t, from), j = Of(t, to); _map.Add((kind[t], corners[i], corners[j])); }
                foreach (int t in at[from])
                {
                    if (Has(t, to)) continue; int i = Of(t, from), a = corners[t * 3 + (i - t * 3 + 1) % 3].P, b = corners[t * 3 + (i - t * 3 + 2) % 3].P;
                    Vector3 was = Vector3.Cross(places[a] - places[from], places[b] - places[from]), now = Vector3.Cross(places[a] - places[to], places[b] - places[to]); if (was.LengthSquared() > 1e-14f && Vector3.Dot(was, now) < 0.3f * was.Length() * now.Length()) return false;
                    if (!Mapped(t, i, out _)) { foreach (var m in _map) if (m.Kind == kind[t]) return false; /* across a seam of the picture */ }
                }
                return true;
            }
            bool Has(int t, int p) => corners[t * 3].P == p || corners[t * 3 + 1].P == p || corners[t * 3 + 2].P == p;
            int Of(int t, int p) => corners[t * 3].P == p ? t * 3 : corners[t * 3 + 1].P == p ? t * 3 + 1 : t * 3 + 2;
            bool Mapped(int t, int i, out Corner to)
            {
                float best = float.MaxValue; to = default; foreach (var m in _map) if (m.Kind == kind[t] && (m.From.UV - corners[i].UV).LengthSquared() < 1e-6f) { float d = (m.From.N - corners[i].N).LengthSquared(); if (d < best) { best = d; to = m.To; } }
                return best < float.MaxValue;
            }
            void Collapse(int from, int to)
            {
                foreach (int t in at[from])
                {
                    int i = Of(t, from); for (int j = 0; j < 3; j++) touched[corners[t * 3 + j].P] = true; if (Has(t, to)) { left--; corners[i].P = to; continue; }
                    // a hard edge stays one: the face keeps the way it looks
                    if (Mapped(t, i, out Corner c)) corners[i] = new Corner { P = to, UV = c.UV, N = Vector3.Dot(c.N, corners[i].N) > 0.7f ? c.N : corners[i].N }; else corners[i].P = to;
                }
                q[to].Add(q[from]); touched[from] = touched[to] = true; foreach (int t in at[to]) for (int j = 0; j < 3; j++) touched[corners[t * 3 + j].P] = true;
            }
        }

        [ThreadStatic] static List<(int Kind, Corner From, Corner To)> _lines;
        static List<(int Kind, Corner From, Corner To)> _map => _lines ??= new List<(int, Corner, Corner)>();
    }
}
