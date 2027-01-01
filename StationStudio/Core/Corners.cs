using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>The corners of areas on the ground or on a platform.</summary>
    public static class Corners
    {
        /// <summary>
        /// Which corners an outline cannot do without: not those within so many metres of the line between the ones that stay, nor ends where it only goes out and back again.
        /// The game cuts a surface out of an outline corner by corner, and with many of them in one line it depends on how the numbers are rounded whether it gets to an end.
        /// </summary>
        public static int[] Needed(Vector3[] a, float off)
        {
            var p = new List<Vector3>(a); var at = new List<int>(a.Length); for (int i = 0; i < a.Length; i++) at.Add(i);
            // out and back again
            for (int i = 0; p.Count > 3 && i < p.Count; i++)
            {
                int n = p.Count; Vector3 back = p[(i + n - 1) % n] - p[i], on = p[(i + 1) % n] - p[i]; back.Y = on.Y = 0f; float u = back.Length(), v = on.Length();
                if (v >= 0.01f && u >= 0.01f && (Vector3.Dot(back, on) <= 0f || MathF.Abs(back.X * on.Z - back.Z * on.X) / MathF.Max(u, v) > 0.01f)) continue;
                p.RemoveAt(i); at.RemoveAt(i); i = Math.Max(-1, i - 2);
            }
            if (p.Count < 4) return at.ToArray();
            // the two corners farthest from each other stay, and between them what is needed
            int first = 0, second = 0; float far = -1f;
            for (int i = 0; i < p.Count; i++) { float d = Vector3.DistanceSquared(p[0], p[i]); if (d > far) { far = d; first = i; } }
            far = -1f; for (int i = 0; i < p.Count; i++) { float d = Vector3.DistanceSquared(p[first], p[i]); if (d > far) { far = d; second = i; } }
            if (first > second) (first, second) = (second, first);
            var keep = new bool[p.Count]; keep[first] = keep[second] = true; Between(p, first, second, off, keep); Between(p, second, first + p.Count, off, keep);
            var r = new List<int>(); for (int i = 0; i < p.Count; i++) if (keep[i]) r.Add(at[i]);
            return r.Count < 3 ? at.ToArray() : r.ToArray();
        }

        /// <summary>The outline of only those.</summary>
        public static Vector3[] Plain(Vector3[] a, float off) => Array.ConvertAll(Needed(a, off), i => a[i]);

        private static void Between(List<Vector3> p, int from, int to, float off, bool[] keep)
        {
            int n = p.Count, worst = -1; float most = off; Vector3 a = p[from % n], way = p[to % n] - a; float all = MathF.Max(1e-9f, way.LengthSquared());
            for (int i = from + 1; i < to; i++) { Vector3 o = p[i % n] - a; float d = Vector3.Distance(o, way * Math.Clamp(Vector3.Dot(o, way) / all, 0f, 1f)); if (d > most) { most = d; worst = i; } }
            if (worst < 0) return; keep[worst % n] = true; Between(p, from, worst, off, keep); Between(p, worst, to, off, keep);
        }
    }
}
