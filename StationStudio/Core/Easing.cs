using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The line a station follows is taken from the curves the game keeps for its tracks, one after the other. Where two of them meet they do not always
    /// fit: moved by hand they may turn a few degrees at the joint, bend hard over the last metres, or end beside each other when the two nets have their
    /// tracks at other places. Trains and rails take no notice, but a station along that line would have a kink or a step.
    /// Here such a place is laid anew as one smooth curve, if that stays close to where the track is. A real curve is left as it is.
    /// </summary>
    public static class Easing
    {
        /// <summary>How far aside of the track the new curve may lie, how long a place may be to be taken for a mishap, and the widest step.</summary>
        public const float Aside = 0.35f, Longest = 40f, Step = 8f;
        const float Every = 0.25f, Window = 1f, Seen = 0.05f;
        static readonly float[] s_Calm = { TrackRules.HallMinRadius, 200f, TrackRules.MinRadius }, s_Reach = { 3f, 4f, 6f, 8f, 10f, 13f, 16f, 20f, 25f, 30f, 36f, 43f, 50f };

        struct Spot { public Vector3 P; public float A, G, S, T; public int C; }

        /// <summary>points: four for each cubic curve, one curve after the other. Returns how many places were laid anew.</summary>
        public static int Ease(List<Vector3> points)
        {
            int done = 0; var not = new List<Vector3>();
            for (int turn = 0; turn < 24; turn++)
            {
                List<Spot> s = Spots(points); if (s.Count < 8) break; bool any = false;
                foreach (var (from, to, step, tight) in Bad(s))
                {
                    Vector3 at = s[(from + to) / 2].P; if (not.Any(p => Vector3.Distance(p, at) < 1f)) continue;
                    if (Lay(points, s, from, to, step, tight)) { done++; any = true; break; }
                    not.Add(at);
                }
                if (!any) break;
            }
            return done;
        }

        static List<Spot> Spots(List<Vector3> p)
        {
            var r = new List<Spot>();
            for (int c = 0; c + 3 < p.Count; c += 4)
            {
                float rough = Vector3.Distance(p[c], p[c + 1]) + Vector3.Distance(p[c + 1], p[c + 2]) + Vector3.Distance(p[c + 2], p[c + 3]); if (rough < 1e-3f) continue;
                int n = Math.Max(4, (int)MathF.Ceiling(rough / Every));
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n; Vector3 q = At(p, c, t), d = Way(p, c, t); float level = Level(d); if (level < 1e-4f) continue; float a = MathF.Atan2(d.X, d.Z), at = 0f;
                    if (r.Count > 0) { Spot l = r[r.Count - 1]; while (a - l.A > MathF.PI) a -= 2f * MathF.PI; while (a - l.A < -MathF.PI) a += 2f * MathF.PI; Vector3 e = q - l.P; at = l.S + (l.C == c ? Level(e) : MathF.Max(0f, e.X * MathF.Sin(l.A) + e.Z * MathF.Cos(l.A))); }
                    r.Add(new Spot { P = q, A = a, G = d.Y / level, S = at, T = t, C = c });
                }
            }
            return r;
        }

        /// <summary>Places that are too tight for a hall, or where the line goes aside at once; from and to are spots.</summary>
        static List<(int From, int To, float Step, float Tight)> Bad(List<Spot> s)
        {
            var r = new List<(int, int, float, float)>(); int lo = 0, hi = 0, from = -1, to = -1; float step = 0f, tight = 0f, total = s[s.Count - 1].S;
            for (int i = 0; i < s.Count; i++)
            {
                while (s[lo].S < s[i].S - Window) lo++; while (hi + 1 < s.Count && s[hi + 1].S <= s[i].S + Window) hi++;
                float w = s[hi].S - s[lo].S, k = w < 0.5f ? 0f : MathF.Abs(s[hi].A - s[lo].A) / MathF.Max(w, Window), g = i > 0 && s[i].C != s[i - 1].C ? Off(s[i].P - s[i - 1].P, s[i - 1].A) : 0f;
                if (k * s_Calm[0] <= 1.005f && g <= Seen) continue;
                if (from >= 0 && s[i].S - s[to].S > 4f) { r.Add((from, to, step, tight)); from = -1; }
                if (from < 0) { from = i; step = tight = 0f; } to = i; step = MathF.Max(step, g); tight = MathF.Max(tight, k);
            }
            if (from >= 0) r.Add((from, to, step, tight)); r.RemoveAll(b => s[b.Item2].S - s[b.Item1].S > Longest || b.Item3 > Step); return r;
        }

        static bool Lay(List<Vector3> p, List<Spot> s, int from, int to, float step, float tight)
        {
            float total = s[s.Count - 1].S;
            foreach (float calm in s_Calm)
            {
                if (step <= Seen && tight * calm <= 1.005f) return false;       // as calm as that already
                foreach (float reach in s_Reach)
                {
                    int a = from, b = to; while (a > 0 && s[from].S - s[a].S < reach) a--; while (b + 1 < s.Count && s[b].S - s[to].S < reach) b++;
                    bool first = a == 0, last = b == s.Count - 1; if (first && last) break; float h = Level(s[b].P - s[a].P) / 3f; if (h < 1f) continue;
                    // at the very end of the station the way it goes there may be the mishap: the curve runs out straight then
                    Vector3 p0 = s[a].P, p3 = s[b].P, w0 = Ahead(s[a]) * h, w3 = Ahead(s[b]) * h, p1 = p0 + w0, p2 = p3 - w3;
                    if (first && s[from].S < 3f) { p1 = (p0 + p2) / 2f; p1.Y = p0.Y + w0.Y; } else if (last && total - s[to].S < 3f) { p2 = (p1 + p3) / 2f; p2.Y = p3.Y - w3.Y; }
                    var q = new List<Vector3> { p0, p1, p2, p3 }; if (Tightest(q) * calm > 1f || Away(q, s, a, b) > Aside + step * 0.75f) continue;
                    var r = new List<Vector3>(p.GetRange(0, s[a].C)); if (!first) Part(r, p, s[a].C, 0f, s[a].T); r.AddRange(q); if (!last) Part(r, p, s[b].C, s[b].T, 1f); r.AddRange(p.GetRange(s[b].C + 4, p.Count - s[b].C - 4));
                    p.Clear(); p.AddRange(r); return true;
                }
            }
            return false;
        }

        static float Tightest(List<Vector3> q)
        {
            float r = 0f; for (int i = 0; i <= 40; i++) { float t = i / 40f; Vector3 d = Way(q, 0, t) * 3f, e = 6f * ((1f - t) * (q[2] - 2f * q[1] + q[0]) + t * (q[3] - 2f * q[2] + q[1])); float l = Level(d); if (l < 1e-3f) return 1f; r = MathF.Max(r, MathF.Abs(d.X * e.Z - d.Z * e.X) / (l * l * l)); }
            return r;
        }

        /// <summary>The farthest that the new curve lies aside of the old one between two spots.</summary>
        static float Away(List<Vector3> q, List<Spot> s, int a, int b)
        {
            const int n = 200; var on = new Vector3[n + 1]; for (int i = 0; i <= n; i++) on[i] = At(q, 0, i / (float)n); float r = 0f;
            for (int i = a; i <= b; i++) { float best = float.MaxValue; for (int k = 0; k < n; k++) best = MathF.Min(best, To(s[i].P, on[k], on[k + 1])); r = MathF.Max(r, best); }
            return r;
        }

        static float To(Vector3 p, Vector3 a, Vector3 b) { float dx = b.X - a.X, dz = b.Z - a.Z, l = dx * dx + dz * dz, t = l < 1e-9f ? 0f : Math.Clamp(((p.X - a.X) * dx + (p.Z - a.Z) * dz) / l, 0f, 1f), x = a.X + dx * t - p.X, z = a.Z + dz * t - p.Z; return MathF.Sqrt(x * x + z * z); }

        /// <summary>Adds the part of a curve between two places on it.</summary>
        static void Part(List<Vector3> to, List<Vector3> p, int c, float t0, float t1)
        {
            if (t1 - t0 < 1e-4f) return; float h = (t1 - t0); Vector3 a = At(p, c, t0), b = At(p, c, t1); if (Vector3.Distance(a, b) < 1e-3f) return; to.Add(a); to.Add(a + Way(p, c, t0) * h); to.Add(b - Way(p, c, t1) * h); to.Add(b);
        }

        static Vector3 At(List<Vector3> p, int c, float t) { float u = 1f - t; return p[c] * (u * u * u) + p[c + 1] * (3f * u * u * t) + p[c + 2] * (3f * u * t * t) + p[c + 3] * (t * t * t); }
        /// <summary>A third of the way it goes.</summary>
        static Vector3 Way(List<Vector3> p, int c, float t) { float u = 1f - t; return (p[c + 1] - p[c]) * (u * u) + (p[c + 2] - p[c + 1]) * (2f * u * t) + (p[c + 3] - p[c + 2]) * (t * t); }
        static Vector3 Ahead(in Spot s) => new Vector3(MathF.Sin(s.A), s.G, MathF.Cos(s.A));
        static float Level(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
        static float Off(Vector3 v, float a) => MathF.Abs(v.X * MathF.Cos(a) - v.Z * MathF.Sin(a));

        /// <summary>
        /// The same for the middle between tracks, looked at every so many metres from one end of the line to the other: a little smoother, if that
        /// makes the curve of it easier for a station and nothing moves farther aside than usual.
        /// </summary>
        public static float[] Middle(Alignment line, float[] middle, float half)
        {
            float Tight(float[] m) { var a = new Alignment(StationShape.Beside(line, z => Spread.Smooth(m, half, z), -line.Length / 2f, line.Length / 2f)); float k = 0f; for (float z = a.Z0; z <= a.Z1; z += 0.5f) k = MathF.Max(k, MathF.Abs(a.Curvature(z))); return k; }
            float raw = Tight(middle), own = 0f; for (float z = line.Z0; z <= line.Z1; z += 0.5f) own = MathF.Max(own, MathF.Abs(line.Curvature(z)));
            if (raw * s_Calm[0] <= 1.005f || raw <= own * 1.02f) return middle;
            var tries = new List<(float[] M, float K)>(); var v = (float[])middle.Clone();
            for (int pass = 1; pass <= 64; pass++)
            {
                var w = (float[])v.Clone(); for (int i = 1; i + 1 < v.Length; i++) w[i] = (v[i - 1] + 2f * v[i] + v[i + 1]) / 4f; v = w;
                if (v.Where((x, i) => MathF.Abs(x - middle[i]) > Aside).Any()) break; if ((pass & (pass - 1)) == 0) tries.Add((v, Tight(v)));
            }
            foreach (float calm in s_Calm) { if (raw * calm <= 1.005f) break; foreach (var (m, k) in tries) if (k * calm <= 1.005f) return m; }
            return middle;
        }
    }
}
