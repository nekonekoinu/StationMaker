using System;

namespace StationStudio
{
    /// <summary>
    /// How far each track strays from its place in the layout along the station, for tracks that do not run quite beside each
    /// other: samples evenly spread from one end of the station to the other, metres to the right, joined by smooth curves.
    /// </summary>
    public sealed class Spread
    {
        public readonly float Half;         // half the length of the station
        public readonly float Mid;          // where its middle is, seen from the hall
        public readonly float[][] Off;      // for each track from left to right

        public Spread(float half, float[][] off, float mid = 0f)
        {
            if (!(half > 1f) || off.Length == 0) throw new ArgumentException("spread");
            foreach (float[] o in off) { if (o.Length < 3 || o.Length != off[0].Length) throw new ArgumentException("spread"); foreach (float v in o) if (!(MathF.Abs(v) < 20f)) throw new ArgumentException("spread"); }
            Half = half; Off = off; Mid = mid;
        }

        public float At(int track, float z) => Smooth(Off[track], Half, Mid == 0f ? z : z - Mid);

        /// <summary>The strongest bend, per metre.</summary>
        public float Bend
        {
            get
            {
                float d = 2f * Half / (Off[0].Length - 1), r = 0f;
                foreach (float[] o in Off) for (int i = 1; i + 1 < o.Length; i++) r = MathF.Max(r, 1.5f * MathF.Abs(o[i - 1] - 2f * o[i] + o[i + 1]) / (d * d));
                return r;
            }
        }

        /// <summary>A smooth curve through values evenly spread from -half to half; straight on beyond them.</summary>
        public static float Smooth(float[] v, float half, float z)
        {
            int last = v.Length - 1; float t = (z + half) / (2f * half) * last;
            float Way(int i) => i == 0 ? v[1] - v[0] : i == last ? v[last] - v[last - 1] : (v[i + 1] - v[i - 1]) / 2f;
            if (t <= 0f) return v[0] + t * Way(0); if (t >= last) return v[last] + (t - last) * Way(last);
            int k = Math.Min((int)t, last - 1); float f = t - k, g = 1f - f;
            return v[k] * (g * g * (1f + 2f * f)) + Way(k) * (f * g * g) + v[k + 1] * (f * f * (1f + 2f * g)) - Way(k + 1) * (f * f * g);
        }
    }
}
