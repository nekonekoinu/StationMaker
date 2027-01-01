using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The track the station follows. Everything is modelled in track space: x = metres to the right of the
    /// track centre, y = up, z = metres along the track. Map() bends that onto the real curve.
    /// Left-handed, like Unity (x right, y up, z forward).
    /// The middle of the platforms is the origin, looking along +z there.
    /// Heights are added straight up, so columns and walls stay vertical on a slope.
    /// </summary>
    public sealed partial class Alignment
    {
        const float D = 0.25f;          // spacing of the table for free curves
        const float Tolerance = 0.003f; // how far a straight piece may leave the curve

        public readonly float Radius;   // 0 = straight; positive curves to the right (+x). Tightest radius of a free curve
        public readonly float Slope;    // rise per metre along the track; steepest of a free curve
        public readonly float Length;   // of a free curve, measured level
        /// <summary>Free curves only: where the origin lies in the coordinates the curve was given in, and its heading there.</summary>
        public Vector3 Origin { get; private set; } public float Heading { get; private set; }
        /// <summary>The two ends of a free curve and halfway between them, along the track. Zero is where the hall is, usually also halfway.</summary>
        public float Z0 => _start;
        public float Z1 => _start + Length;
        public float Mid => _start + Length / 2f;

        // free curve: position, direction (radians, 0 = +z, positive to the right), height and grade every D metres
        readonly float[] _x, _z, _a, _y, _g; readonly float _start;
        float _bendV;                   // strongest change of grade (or of the way sideways) per metre
        Layout _plan;                   // moves things sideways, see With

        public Alignment(float radius = 0f, float slope = 0f) { Radius = radius; Slope = slope; }

        public bool Straight => _x == null && Radius == 0f && _plan == null;

        /// <summary>The same line for a station whose tracks do not run quite beside each other: Map moves everything along with them.</summary>
        public Alignment With(Layout plan)
        {
            if (plan?.Spread == null) return this;
            var a = (Alignment)MemberwiseClone(); a._plan = plan; a._bendV = MathF.Max(_bendV, plan.Spread.Bend); return a;
        }

        public bool Strays => _plan != null;
        public float Stray(Vector3 p, bool even = false) => _plan == null ? 0f : _plan.Stray(p.X, p.Z, even);

        /// <summary>
        /// Follows any track: a chain of cubic Bezier curves, four points each, end to start, as the game stores its tracks.
        /// "middle" is the distance from the start at which the middle of the station lies; negative = halfway.
        /// </summary>
        public Alignment(IReadOnlyList<Vector3> beziers, float middle = -1f)
        {
            if (beziers.Count == 0 || beziers.Count % 4 != 0) throw new ArgumentException("four points per curve expected");
            ulong key = KeyOf(beziers); Alignment was = Known(beziers, key, middle);
            if (was != null) { Radius = was.Radius; Slope = was.Slope; Length = was.Length; Origin = was.Origin; Heading = was.Heading; _x = was._x; _z = was._z; _a = was._a; _y = was._y; _g = was._g; _start = was._start; _bendV = was._bendV; return; }
            Sampled all = SamplesOf(beziers, key); List<double> s = all.S; List<Vector3> p = all.P; List<float> a = all.A, g = all.G; double dist = all.Long;
            Vector3 o = beziers[0];     // large map coordinates would cost precision
            if (!all.Done) for (int c = 0; c < beziers.Count; c += 4)
            {
                Vector3 b0 = beziers[c] - o, b1 = beziers[c + 1] - o, b2 = beziers[c + 2] - o, b3 = beziers[c + 3] - o;
                float rough = Vector3.Distance(b0, b1) + Vector3.Distance(b1, b2) + Vector3.Distance(b2, b3);
                if (rough < 1e-3f) continue;
                int n = Math.Max(8, (int)MathF.Ceiling(rough / 0.1f));
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n, u = 1f - t;
                    Vector3 q = b0 * (u * u * u) + b1 * (3f * u * u * t) + b2 * (3f * u * t * t) + b3 * (t * t * t);
                    Vector3 d = (b1 - b0) * (u * u) + (b2 - b1) * (2f * u * t) + (b3 - b2) * (t * t);
                    float level = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
                    if (level < 1e-4f) continue;    // a handle of no length: the neighbours give the direction
                    float ang = MathF.Atan2(d.X, d.Z);
                    if (a.Count > 0) { float last = a[a.Count - 1]; while (ang - last > MathF.PI) ang -= 2f * MathF.PI; while (ang - last < -MathF.PI) ang += 2f * MathF.PI; }
                    if (p.Count > 0) { Vector3 e = q - p[p.Count - 1]; dist += Math.Sqrt((double)e.X * e.X + (double)e.Z * e.Z); }
                    s.Add(dist); p.Add(q); a.Add(ang); g.Add(d.Y / level);
                }
            }
            if (dist < 1.0) throw new ArgumentException("the track is too short");
            if (!all.Done) { all.Long = dist; all.Done = true; Keep(all); }
            Length = (float)dist; float mid = middle < 0f ? Length / 2f : middle; _start = -mid;
            int count = (int)MathF.Ceiling(Length / D) + 1; _x = new float[count]; _z = new float[count]; _a = new float[count]; _y = new float[count]; _g = new float[count];
            Vector3 At(double at, out float ang, out float grade)
            {
                int hi = s.BinarySearch(at); if (hi < 0) hi = ~hi; hi = Math.Clamp(hi, 1, s.Count - 1);
                double w = s[hi] - s[hi - 1]; float f = w < 1e-9 ? 0f : (float)((at - s[hi - 1]) / w);
                ang = a[hi - 1] + (a[hi] - a[hi - 1]) * f; grade = g[hi - 1] + (g[hi] - g[hi - 1]) * f; return Vector3.Lerp(p[hi - 1], p[hi], f);
            }
            Vector3 m = At(mid, out float am, out _); Origin = m + o; Heading = am; float ca = MathF.Cos(am), sa = MathF.Sin(am);
            for (int i = 0; i < count; i++)
            {
                Vector3 q = At(Math.Min(i * (double)D, dist), out float ang, out float grade) - m;
                // past the end of the track (the last table row): go on straight
                float over = i * D - Length; if (over > 0f) q += new Vector3(MathF.Sin(ang), grade, MathF.Cos(ang)) * over;
                _x[i] = q.X * ca - q.Z * sa; _z[i] = q.X * sa + q.Z * ca; _a[i] = ang - am; _y[i] = q.Y; _g[i] = grade;
            }
            float bend = 0f, steep = 0f;
            for (int i = 0; i < count; i++) { float k = Curvature(_start + i * D); if (MathF.Abs(k) > MathF.Abs(bend)) bend = k; if (MathF.Abs(_g[i]) > MathF.Abs(steep)) steep = _g[i]; int j = Math.Min(count - 1, i + 4); if (j > i) _bendV = MathF.Max(_bendV, MathF.Abs(_g[j] - _g[i]) / ((j - i) * D)); }
            Radius = MathF.Abs(bend) < 1e-5f ? 0f : 1f / bend; Slope = steep; Keep(this, beziers, key, middle);
        }

        /// <summary>Longest piece along the track that stays within 3 mm of the true curve.</summary>
        public float Step
        {
            get
            {
                float k = MathF.Max(Radius == 0f ? 0f : 1f / MathF.Abs(Radius), _bendV);
                return k < 1e-5f ? (_x == null && _plan == null ? 1000f : 6f) : Math.Clamp(MathF.Sqrt(8f * Tolerance / k), 0.5f, 6f);
            }
        }

        void Row(float z, out int i, out float f, out float over)
        {
            float t = (z - _start) / D; int last = _x.Length - 1; over = 0f;
            if (t <= 0f) { i = 0; f = 0f; over = t * D; return; }
            if (t >= last) { i = last - 1; f = 1f; over = (t - last) * D; return; }
            i = Math.Min((int)t, last - 1); f = t - i;
        }

        static float Mix(float[] v, int i, float f) => v[i] + (v[i + 1] - v[i]) * f;

        /// <summary>Turn per metre at a place along the track, over two metres so that a kink between two curves counts too.</summary>
        public float Curvature(float z)
        {
            if (_x == null) return Radius == 0f ? 0f : 1f / Radius;
            float z0 = MathF.Max(_start, z - 1f), z1 = MathF.Min(_start + Length, z + 1f); Row(z0, out int i, out float f, out _); float a0 = Mix(_a, i, f); Row(z1, out i, out f, out _);
            return z1 - z0 < 0.1f ? 0f : (Mix(_a, i, f) - a0) / (z1 - z0);
        }

        /// <summary>How much higher the track is at z than at the middle of the station.</summary>
        public float Rise(float z) { if (_x == null) return Slope * z; Row(z, out int i, out float f, out float over); return Mix(_y, i, f) + Mix(_g, i, f) * over; }

        public float Grade(float z) { if (_x == null) return Slope; Row(z, out int i, out float f, out _); return Mix(_g, i, f); }

        public Vector3 Map(Vector3 p, bool even = false)
        {
            if (_plan != null) p.X += _plan.Stray(p.X, p.Z, even); return Plain(p);
        }

        /// <summary>Map without moving anything sideways.</summary>
        public Vector3 Plain(Vector3 p)
        {
            if (_x != null)
            {
                Row(p.Z, out int i, out float f, out float over); float g = Mix(_g, i, f), h = Mix(_a, i, f), sin = MathF.Sin(h), cos = MathF.Cos(h);
                return new Vector3(Mix(_x, i, f) + p.X * cos + over * sin, p.Y + Mix(_y, i, f) + g * over, Mix(_z, i, f) - p.X * sin + over * cos);
            }
            float y = p.Y + Slope * p.Z;
            if (Radius == 0f) return new Vector3(p.X, y, p.Z);
            float a = p.Z / Radius, r = Radius - p.X;
            return new Vector3(Radius - r * MathF.Cos(a), y, r * MathF.Sin(a));
        }

        public Vector3 MapNormal(Vector3 n, Vector3 at, bool even = false)
        {
            if (_plan != null)
            {
                const float e = 0.05f; float x = at.X, z = at.Z, wide = 1f + (_plan.Stray(x + e, z, even) - _plan.Stray(x - e, z, even)) / (2f * e), aside = (_plan.Stray(x, z + e, even) - _plan.Stray(x, z - e, even)) / (2f * e);
                float nx = n.X / MathF.Max(wide, 0.05f); n = Vector3.Normalize(new Vector3(nx, n.Y, n.Z - aside * nx));
            }
            return MapNormal(n, at.Z);
        }

        public Vector3 MapNormal(Vector3 n, float z)
        {
            float g = Slope, a = 0f;
            if (_x != null) { Row(z, out int i, out float f, out _); g = Mix(_g, i, f); a = Mix(_a, i, f); }
            else if (Radius != 0f) a = z / Radius;
            if (g != 0f) n = Vector3.Normalize(new Vector3(n.X, n.Y, n.Z - g * n.Y));
            if (a == 0f) return n;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            return new Vector3(n.X * c + n.Z * s, n.Y, -n.X * s + n.Z * c);
        }
    }

    public enum TrackProblem { TooShort, TooLong, TooTight, TooSteep, HallTooTight, HallTooSteep }

    /// <summary>Which tracks a station can be built on. Limits are the range the generator is tested for.</summary>
    public static class TrackRules
    {
        public const float MinLength = 80f, MaxLength = 480f, MinRadius = 150f, MaxSlope = 0.03f;
        /// <summary>Under the concourse (stairs, gates) the track has to be calmer.</summary>
        public const float HallMinRadius = 300f, HallMaxSlope = 0.015f, HallHalf = 8f;

        /// <summary>The tightest curve of the middle of a station of this layout: the platforms on its inner side still need a radius of 100 m. Only stations wider than some 80 m are concerned.</summary>
        public static float Least(Layout plan) => MathF.Max(MinRadius, MathF.Ceiling((Survey.Half(plan) + 100f) / 10f) * 10f);

        /// <summary>Everything that is wrong, with the place (metres from the middle) where it is worst.</summary>
        public static List<(TrackProblem Problem, float At, float Value)> Check(Alignment a, float length, float least = MinRadius)
        {
            var r = new List<(TrackProblem, float, float)>();
            if (length < MinLength - 0.01f) r.Add((TrackProblem.TooShort, 0f, length));
            if (length > MaxLength + 0.01f) r.Add((TrackProblem.TooLong, 0f, length));
            float k = 0f, kz = 0f, g = 0f, gz = 0f, hk = 0f, hkz = 0f, hg = 0f, hgz = 0f; int n = Math.Max(1, (int)MathF.Ceiling(length / 0.5f));
            for (int i = 0; i <= n; i++)
            {
                float z = a.Mid + length * (i / (float)n - 0.5f), c = MathF.Abs(a.Curvature(z)), s = MathF.Abs(a.Grade(z)); bool hall = MathF.Abs(z) <= HallHalf;
                if (c > k) { k = c; kz = z; } if (s > g) { g = s; gz = z; } if (hall && c > hk) { hk = c; hkz = z; } if (hall && s > hg) { hg = s; hgz = z; }
            }
            const float slack = 1.005f; // tracks drawn exactly at the limit
            if (k * least > slack) r.Add((TrackProblem.TooTight, kz, 1f / k)); else if (hk * HallMinRadius > slack) r.Add((TrackProblem.HallTooTight, hkz, 1f / hk));
            if (g > MaxSlope * slack) r.Add((TrackProblem.TooSteep, gz, g)); else if (hg > HallMaxSlope * slack) r.Add((TrackProblem.HallTooSteep, hgz, hg));
            return r;
        }

        /// <summary>From where to where the track is too tight or too steep for a station, or for its hall.</summary>
        public static List<(float From, float To)> Places(Alignment a, float length, float least = MinRadius, bool hall = true)
        {
            const float slack = 1.005f, apart = 4f, wide = 2f; var r = new List<(float From, float To)>(); int n = Math.Max(1, (int)MathF.Ceiling(length / 0.5f));
            for (int i = 0; i <= n; i++)
            {
                float z = a.Mid + length * (i / (float)n - 0.5f), c = MathF.Abs(a.Curvature(z)), s = MathF.Abs(a.Grade(z)); bool under = hall && MathF.Abs(z) <= HallHalf;
                if (c * (under ? MathF.Max(least, HallMinRadius) : least) <= slack && s <= (under ? HallMaxSlope : MaxSlope) * slack) continue;
                if (r.Count > 0 && z - r[r.Count - 1].To < apart) r[r.Count - 1] = (r[r.Count - 1].From, z); else r.Add((z, z));
            }
            for (int i = 0; i < r.Count; i++) { var (from, to) = r[i]; float more = MathF.Max(0f, wide - (to - from)) / 2f; r[i] = (MathF.Max(a.Z0, from - more), MathF.Min(a.Z1, to + more)); }
            return r;
        }
    }
}
