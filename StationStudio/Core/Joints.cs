using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Two tracks of the game that meet at a node do not always end there: when one is laid on from a few metres before the end of another, both keep
    /// their length and overlap (seen: 1.2 to 6.2 m). Following them one after the other the line would go back at every such place, and what is built
    /// along it would lie there two or three times over itself. Here one of the two is cut off where the other one ends.
    /// </summary>
    public static class Joints
    {
        const float Least = 0.02f, Most = 30f, Aside = 0.5f, Rest = 0.3f;

        /// <summary>points: four for each cubic curve, one curve after the other. Returns how many places were put right.</summary>
        public static int Unfold(List<Vector3> points)
        {
            int n = 0;
            for (int c = 4; c + 3 < points.Count; c += 4)
            {
                Vector3 end = points[c - 1], start = points[c]; float over = Along(end - start, Way(points, c - 4, 1f)); if (over < Least || over > Most || Off(end - start, Way(points, c - 4, 1f)) > Aside) continue;
                // the longer one gives way
                bool next = Long(points, c) >= Long(points, c - 4); if (!Cut(points, next ? c : c - 4, next, next ? end : start) && !Cut(points, next ? c - 4 : c, !next, next ? start : end)) continue; n++;
            }
            // what is left of a very short one
            for (int c = 0; c + 3 < points.Count && points.Count > 4;) { if (Long(points, c) < Rest && n > 0) points.RemoveRange(c, 4); else c += 4; }
            return n;
        }

        /// <summary>Cuts one curve off where it passes a place: its beginning (first) or its end.</summary>
        static bool Cut(List<Vector3> p, int c, bool first, Vector3 at)
        {
            Vector3 way = Way(p, c, first ? 0f : 1f); float Past(float t) => Along(Point(p, c, t) - at, way);
            // Past grows along the curve: from behind the place to beyond it
            if (Past(0f) >= 0f || Past(1f) <= 0f) return false; float lo = 0f, hi = 1f; if (first) { hi = 0f; while (hi < 1f && Past(hi) < 0f) { lo = hi; hi = MathF.Min(1f, hi + 0.02f); } } else { lo = 1f; while (lo > 0f && Past(lo) > 0f) { hi = lo; lo = MathF.Max(0f, lo - 0.02f); } }
            for (int i = 0; i < 24; i++) { float m = (lo + hi) / 2f; if (Past(m) < 0f) lo = m; else hi = m; } float t = (lo + hi) / 2f; if (Off(Point(p, c, t) - at, way) > Aside) return false;
            Vector3 a = p[c], b = p[c + 1], d = p[c + 2], e = p[c + 3], ab = Vector3.Lerp(a, b, t), bd = Vector3.Lerp(b, d, t), de = Vector3.Lerp(d, e, t), l = Vector3.Lerp(ab, bd, t), r = Vector3.Lerp(bd, de, t), q = Vector3.Lerp(l, r, t);
            if (first) { p[c] = q; p[c + 1] = r; p[c + 2] = de; } else { p[c + 1] = ab; p[c + 2] = l; p[c + 3] = q; } return true;
        }

        static float Long(List<Vector3> p, int c) { float sum = 0f; Vector3 last = p[c]; for (int i = 1; i <= 16; i++) { Vector3 q = Point(p, c, i / 16f); sum += Vector3.Distance(last, q); last = q; } return sum; }
        static Vector3 Point(List<Vector3> p, int c, float t) { float u = 1f - t; return p[c] * (u * u * u) + p[c + 1] * (3f * u * u * t) + p[c + 2] * (3f * u * t * t) + p[c + 3] * (t * t * t); }
        /// <summary>The way it goes at an end, level.</summary>
        static Vector3 Way(List<Vector3> p, int c, float t) { Vector3 d = t < 0.5f ? Point(p, c, 0.05f) - p[c] : p[c + 3] - Point(p, c, 0.95f); d.Y = 0f; float l = d.Length(); return l < 1e-5f ? Vector3.Zero : d / l; }
        static float Along(Vector3 v, Vector3 way) => v.X * way.X + v.Z * way.Z;
        static float Off(Vector3 v, Vector3 way) => MathF.Abs(v.X * way.Z - v.Z * way.X);
    }
}
