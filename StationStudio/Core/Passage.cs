using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A covered way on the ground from a square of this station to one of another, so that people change trains without going round by the
    /// street. It belongs to the station it was made with; its far end just lies in the other one's square, where the game joins them.
    /// Up to 0.82 it was built into the station (StationShape.Links); since then it is a part of its own that can be taken away (StationShape.Passages).
    /// </summary>
    public static class Passage
    {
        public const float Half = 1.5f, Longest = 120f, Step = 4f, In = 1.6f, Steepest = 0.13f;

        /// <summary>Ways from one area to another, the best first, as corners in map coordinates: out over the middle of one side of the first, straight or round a corner, and in over a side of the other.</summary>
        public static List<Vector3[]> Ways(Vector3[] from, Vector3[] to)
        {
            var r = new List<(float Cost, Vector3[] Way)>(); const float Out = 2.6f;
            List<(Vector3 In, Vector3 Out)> Doors(Vector3[] area)
            {
                var d = new List<(Vector3, Vector3)>(); Vector3 c = Centre(area);
                for (int i = 0; i < area.Length; i++)
                {
                    Vector3 p = area[i], q = area[(i + 1) % area.Length], e = q - p; e.Y = 0f; if (Flat(e) < 2f * Half + 0.6f) continue; e /= Flat(e); var n = new Vector3(-e.Z, 0f, e.X); Vector3 m = (p + q) / 2f; if (Vector3.Dot(m - c, n) < 0f) n = -n;
                    float side = Flat(q - p) / 2f - Half - 0.3f; foreach (float t in side > 2f ? new[] { 0f, -side, side } : new[] { 0f }) { Vector3 at = m + e * t; at.Y = c.Y; d.Add((at - n * In, at + n * Out)); }
                }
                return d;
            }
            Vector3 a0 = Centre(from), b0 = Centre(to); if (Flat(b0 - a0) > Longest + 40f) return new List<Vector3[]>();
            foreach (var (ai, ao) in Doors(from)) foreach (var (bi, bo) in Doors(to))
            {
                float ends = Flat(ai - ao) + Flat(bi - bo), len = Flat(bo - ao); Vector3 d = len > 0.01f ? (bo - ao) / len : Vector3.UnitX; d.Y = 0f; var side = new Vector3(-d.Z, 0f, d.X); var out1 = ao - ai; var out2 = bo - bi;
                // nobody turns on the spot
                bool Sharp(Vector3 u, Vector3 v) => (u.X * v.X + u.Z * v.Z) < -0.35f * Flat(u) * Flat(v);
                void Try(float cost, params Vector3[] mid) { var way = new List<Vector3> { ai, ao }; way.AddRange(mid); way.Add(bo); way.Add(bi); float l = 0f; for (int i = 1; i < way.Count; i++) { l += Flat(way[i] - way[i - 1]); if (i > 1 && Sharp(way[i - 1] - way[i - 2], way[i] - way[i - 1])) return; } if (l <= Longest) r.Add((l + cost, way.ToArray())); }
                Try(0f); if (len < 10f) continue;
                foreach (float off in new[] { 9f, 20f, 34f }) foreach (int g in new[] { -1, 1 }) Try(8f, ao + (bo - ao) / 2f + side * (g * off));
                // round one corner, as streets are laid out: first along the one's direction, then the other's
                float cross = out1.X * out2.Z - out1.Z * out2.X; if (MathF.Abs(cross) > 0.3f * Flat(out1) * Flat(out2)) { float t = ((bo.X - ao.X) * out2.Z - (bo.Z - ao.Z) * out2.X) / cross; Vector3 k = ao + out1 * t; if (t > 0.5f) Try(2f, new Vector3(k.X, (ao.Y + bo.Y) / 2f, k.Z)); }
            }
            r.Sort((x, y) => x.Cost.CompareTo(y.Cost)); return r.ConvertAll(x => x.Way);
        }

        /// <summary>Where the thing of its own stands that such a way is, in map coordinates. It is not turned.</summary>
        public static Vector3 Middle(Vector3[] way) => way[way.Length / 2];

        /// <summary>The ground a way takes, as one closed line seen from above.</summary>
        public static Vector2[] Ring(Vector3[] way, float half = Half + 0.3f)
        {
            int n = way.Length; var r = new Vector2[2 * n];
            for (int i = 0; i < n; i++) { Vector3 e = Aside(way, i) * half; r[i] = new Vector2(way[i].X + e.X, way[i].Z + e.Z); r[2 * n - 1 - i] = new Vector2(way[i].X - e.X, way[i].Z - e.Z); } return r;
        }

        /// <summary>To the right of the way at one of its corners, longer where it bends so that both sides stay parallel.</summary>
        internal static Vector3 Aside(Vector3[] p, int i)
        {
            int n = p.Length; Vector3 d = p[Math.Min(i + 1, n - 1)] - p[Math.Max(i - 1, 0)]; d.Y = 0f; d = Vector3.Normalize(d); var r = new Vector3(d.Z, 0f, -d.X);
            if (i > 0 && i < n - 1) { Vector3 e = p[i + 1] - p[i]; e.Y = 0f; r /= MathF.Max(0.5f, Vector3.Dot(Vector3.Normalize(e), d)); } return r;
        }

        /// <summary>Does a station stand on one of these ways, or so low over it that nobody could walk there?</summary>
        public static bool Hit(IEnumerable<Vector3[]> ways, Crossing.Footing station)
        {
            foreach (Vector3[] way in ways) for (int i = 1; i < way.Length; i++)
            {
                Vector3 a = way[i - 1], d = way[i] - a, left = Aside(way, i - 1) * (Half / 4f), right = Aside(way, i) * (Half / 4f); int n = Math.Max(1, (int)MathF.Ceiling(d.Length() / 0.5f));
                for (int k = 0; k <= n; k++) for (int j = -4; j <= 4; j++) if (station.Shuts(a + d * (k / (float)n) + Vector3.Lerp(left, right, k / (float)n) * j)) return true;
            }
            return false;
        }

        /// <summary>Is a place less than "more" beside the way? "under", "over": as far below and above its floor it still counts.</summary>
        public static bool Beside(Vector3[] way, Vector3 p, float more, float under = 1.5f, float over = 3.2f)
        {
            for (int i = 1; i < way.Length; i++)
            {
                Vector3 a = way[i - 1], e = way[i] - a; float t = Math.Clamp(((p.X - a.X) * e.X + (p.Z - a.Z) * e.Z) / MathF.Max(e.X * e.X + e.Z * e.Z, 1e-6f), 0f, 1f); Vector3 q = p - a - e * t;
                if (q.Y <= -under || q.Y >= over) continue; if (Flat(q) < Half + more) return true;
                // where it bends it reaches farther out than its middle line tells
                if (way.Length < 3 || Flat(q) > 2f * (Half + more)) continue; Vector3 b = way[i], s = Aside(way, i - 1) * (Half + more), t2 = Aside(way, i) * (Half + more); if (Inside(new[] { a - s, a + s, b + t2, b - t2 }, p, 0.1f)) return true;
            }
            return false;
        }

        internal static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
        public static Vector3 Centre(Vector3[] p) { Vector3 s = default; foreach (Vector3 v in p) s += v; return s / p.Length; }

        /// <summary>What has to be free for a covered way: places along it and at both of its edges, but for those in the squares it joins.</summary>
        public static List<Vector3> Places(Vector3[] laid, Vector3[] from, Vector3[] to, float half = Half + 0.5f)
        {
            var r = new List<Vector3>();
            for (int i = 1; i < laid.Length; i++)
            {
                Vector3 a = laid[i - 1], d = laid[i] - a, aside = Vector3.Normalize(new Vector3(-d.Z, 0f, d.X)) * half; int n = Math.Max(1, (int)MathF.Ceiling(d.Length() / 1.5f));
                for (int k = 0; k <= n; k++) for (int j = -1; j <= 1; j++) { Vector3 p = a + d * (k / (float)n) + aside * j; if (!Inside(from, p, 0.6f) && !Inside(to, p, 0.6f)) r.Add(p); }
            }
            return r;
        }

        public static bool Inside(Vector3[] area, Vector3 p, float more = 0f)
        {
            bool r = false; float near = float.MaxValue; for (int i = 0, j = area.Length - 1; i < area.Length; j = i++)
            {
                Vector3 a = area[i], b = area[j]; if (a.Z > p.Z != b.Z > p.Z && p.X < (b.X - a.X) * (p.Z - a.Z) / (b.Z - a.Z) + a.X) r = !r;
                Vector3 e = b - a; e.Y = 0f; float t = Math.Clamp(((p.X - a.X) * e.X + (p.Z - a.Z) * e.Z) / MathF.Max(e.LengthSquared(), 1e-6f), 0f, 1f); near = MathF.Min(near, Flat(p - a - e * t));
            }
            return r || near < more;
        }

        /// <summary>The way in pieces of some four metres on the ground; null when it is too steep. "ground": the height at a place. The ends keep the height of their squares.</summary>
        public static Vector3[] Lay(Vector3[] way, Vector3[] from, Vector3[] to, Func<Vector3, float> ground)
        {
            var p = new List<Vector3> { way[0] }; for (int i = 1; i < way.Length; i++) { int n = Math.Max(1, (int)MathF.Round(Flat(way[i] - way[i - 1]) / Step)); for (int k = 1; k <= n; k++) p.Add(Vector3.Lerp(way[i - 1], way[i], k / (float)n)); }
            int m = p.Count; var y = new float[m]; for (int i = 0; i < m; i++) y[i] = Inside(from, p[i]) ? way[0].Y : Inside(to, p[i]) ? way[way.Length - 1].Y : ground(p[i]) + 0.06f; y[0] = way[0].Y; y[m - 1] = way[way.Length - 1].Y;
            for (int round = 0; round < 3; round++) { var w = (float[])y.Clone(); for (int i = 1; i < m - 1; i++) if (!Inside(from, p[i]) && !Inside(to, p[i])) w[i] = MathF.Max(y[i], (y[i - 1] + y[i] + y[i + 1]) / 3f); y = w; }
            for (int i = 0; i < m; i++) { Vector3 v = p[i]; v.Y = MathF.Round(y[i] * 100f) / 100f; v.X = MathF.Round(v.X * 100f) / 100f; v.Z = MathF.Round(v.Z * 100f) / 100f; p[i] = v; if (i > 0 && MathF.Abs(p[i].Y - p[i - 1].Y) > Steepest * MathF.Max(1f, Flat(p[i] - p[i - 1]))) return null; }
            // two squares just as far apart as both ends reach out: the ends meet, and a way of no length has no direction
            var r = new List<Vector3> { p[0] }; for (int i = 1; i < m; i++) { if (Flat(p[i] - r[r.Count - 1]) >= 0.1f) r.Add(p[i]); else if (i == m - 1 && r.Count > 1) r[r.Count - 1] = p[i]; }
            for (int i = 1; i < r.Count; i++) if (MathF.Abs(r[i].Y - r[i - 1].Y) > Steepest * MathF.Max(1f, Flat(r[i] - r[i - 1]))) return null;
            return r.Count < 2 || Folded(Ring(r.ToArray())) ? null : r.ToArray();
        }

        /// <summary>Does a closed line cross itself? So it is when a way bends twice within a step or so.</summary>
        static bool Folded(Vector2[] ring)
        {
            int n = ring.Length; float S(Vector2 x, Vector2 y, Vector2 z) => (y.X - x.X) * (z.Y - x.Y) - (y.Y - x.Y) * (z.X - x.X);
            for (int i = 0; i < n; i++) for (int j = i + 2; j < n; j++) { if (i == 0 && j == n - 1) continue; Vector2 a = ring[i], b = ring[i + 1], c = ring[j], d = ring[(j + 1) % n]; if (S(a, b, c) * S(a, b, d) < 0f && S(c, d, a) * S(c, d, b) < 0f) return true; }
            return false;
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The covered ways to other stations: paving, slender posts on one side, a light roof.</summary>
        static void AddPassages(Mesh all, StationSpec s, int lod)
        {
            var w = new Walkways(s, s.Front, s.Back); Vector3 To(Vector3 p) => w.ToModel(w.OnLot(p));
            foreach (Vector3[] way in s.Links)
            {
                if (s.Hub != null && way == s.Links[0]) continue;       // indoors, on the floor of the hub
                Mesh one = CoveredWay(Array.ConvertAll(way, To), s.Look, lod); all.V.AddRange(one.V); all.M.AddRange(one.M); all.Lamps.AddRange(one.Lamps);
            }
        }

        /// <summary>One of the covered ways of a station that are things of their own, round Passage.Middle.</summary>
        public static Mesh BuildPassage(StationShape shape, int number, int lod) { Vector3[] way = shape.Passages[number]; Vector3 at = Passage.Middle(way); return CoveredWay(Array.ConvertAll(way, p => p - at), shape.Spec.Look, lod); }

        static Mesh CoveredWay(Vector3[] p, Recipe look, int lod)
        {
            {
                var b = new MeshBuilder(new Alignment(), lod) { Swap = look.Materials }; int n = p.Length; const float half = Passage.Half, high = 2.75f; var side = new Vector3[n]; for (int i = 0; i < n; i++) side[i] = Passage.Aside(p, i);
                Vector3 Up(float y) => P(0, y, 0);
                for (int i = 0; i + 1 < n; i++)
                {
                    Vector3 a = p[i], c = p[i + 1], sa = side[i], sc = side[i + 1], ahead = c - a; Vector3 up = Vector3.Normalize(Vector3.Cross(ahead, sa)); if (up.Y < 0f) up = -up;
                    void Strip(float x0, float x1, float y, Vector3 normal, Mat m) => b.Quad(a + sa * x0 + Up(y), a + sa * x1 + Up(y), c + sc * x1 + Up(y), c + sc * x0 + Up(y), normal, m);
                    void Side(float x, float y0, float y1, Mat m) { Vector3 o = Vector3.Normalize(sa) * MathF.Sign(x); b.Quad(a + sa * x + Up(y0), c + sc * x + Up(y0), c + sc * x + Up(y1), a + sa * x + Up(y1), o, m); }
                    Strip(-half, half, 0.03f, up, Mat.Paver); foreach (int g in new[] { -1, 1 }) { Side(g * half, -0.9f, 0.03f, Mat.Concrete); }
                    if (lod == 0) Strip(-0.15f, 0.15f, 0.038f, up, Mat.Tactile);
                    // roof
                    const float r0 = -half - 0.25f, r1 = half + 0.45f; Strip(r0, r1, high + 0.14f, up, Mat.RoofMetal); Strip(r0, r1, high, -up, Mat.Wood); Side(r0, high - 0.02f, high + 0.17f, Mat.SteelWhite); Side(r1, high - 0.02f, high + 0.17f, Mat.SteelWhite);
                    if (lod < 2) Strip(-0.05f, 0.05f, high - 0.012f, -up, Mat.LedWarm);
                    if (i % 2 == 0) b.Lamp((a + c) / 2f + Up(high - 0.2f), 0.7f);
                }
                foreach (int i in new[] { 0, n - 1 }) { Vector3 o = Vector3.Normalize(p[i] - p[i == 0 ? 1 : n - 2]); b.Quad(p[i] + side[i] * (-half - 0.25f) + Up(high - 0.02f), p[i] + side[i] * (half + 0.45f) + Up(high - 0.02f), p[i] + side[i] * (half + 0.45f) + Up(high + 0.17f), p[i] + side[i] * (-half - 0.25f) + Up(high + 0.17f), o, Mat.SteelWhite); }
                for (int i = 0; i < n; i++)
                {
                    // posts stand at the outer edge, never in the way
                    Vector3 foot = p[i] + side[i] * (half - 0.1f); b.Beam(foot + Up(-0.3f), foot + Up(high + 0.02f), 0.11f, 0.11f, Mat.SteelWhite); if (lod < 2) b.Beam(foot + Up(high - 0.55f), foot - side[i] * 1.1f + Up(high + 0.01f), 0.07f, 0.07f, Mat.SteelWhite);
                }
                return b.Mesh;
            }
        }
    }
}
