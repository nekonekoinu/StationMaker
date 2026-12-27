using System;
using System.Collections.Generic;

namespace StationStudio
{
    /// <summary>
    /// A station on a slope: at one place its tracks lie on the ground, at another high over it. How it is divided into sections when its ways in are
    /// known: halls under the tracks, those beside or over tracks on the ground, and between or beyond them platforms on columns
    /// without a way in (Bare) where the ground falls away. All places are counted from halfway along the station.
    /// </summary>
    public static class Slope
    {
        /// <summary>So far below the track the ground may be before the platforms stand on columns; at most so far where a way in needs its room.</summary>
        public const float Falls = 2.5f, Most = 4.2f;
        /// <summary>A shorter piece on columns is not worth it.</summary>
        public const float Least = 12f;

        public struct Way
        {
            public float At; public bool Under;
            /// <summary>Metres of platform it needs, towards the start and towards the end.</summary>
            public float Down, Up;
        }

        public struct Part
        {
            public float At, From, To;
            /// <summary>Number of the way in; -1: none, on columns.</summary>
            public int Way;
            /// <summary>For those on the ground: how far down the walls of the platforms go.</summary>
            public float Wall;
        }

        static float Round(float v) => MathF.Round(v * 10f) / 10f;

        /// <summary>"ways" in order along the station; "depth": how far below the track the ground is. "steep": the number of a way in that has ground too far below the track, or -1.</summary>
        public static List<Part> Divide(IReadOnlyList<Way> ways, float z0, float z1, Func<float, float> depth, out int steep)
        {
            steep = -1; var r = new List<Part>();
            void Bare(float a, float b) => r.Add(new Part { From = a, To = b, At = Round((a + b) / 2f), Way = -1 });
            for (int i = 0; i <= ways.Count; i++)
            {
                // the stretch before this way in: from the one before it, or from the start of the station
                bool first = i == 0, last = i == ways.Count; float a = first ? z0 : ways[i - 1].At + ways[i - 1].Up, b = last ? z1 : ways[i].At - ways[i].Down;
                bool underA = !first && ways[i - 1].Under, underB = !last && ways[i].Under; float cut = last ? z1 : first ? z0 : Round(underA == underB ? (a + b) / 2f : underA ? b : a), next = cut;
                if (!underA && !underB && b - a >= Least)
                {
                    float low = float.NaN, high = float.NaN; int n = Math.Max(1, (int)MathF.Ceiling(b - a));
                    for (int k = 0; k <= n; k++) { float z = a + (b - a) * k / n; if (depth(z) <= Falls) continue; if (float.IsNaN(low)) low = z; high = z; }
                    if (!float.IsNaN(low))
                    {
                        // a little earlier than it is needed, and as long as it has to be
                        low = MathF.Max(a, low - 1f); high = MathF.Min(b, high + 1f); if (first) low = a; if (last) high = b;
                        if (high - low < Least) { float more = (Least - (high - low)) / 2f; low -= more; high += more; if (low < a) { high += a - low; low = a; } if (high > b) { low -= high - b; high = b; } }
                        cut = first ? z0 : MathF.Ceiling(low * 10f - 0.01f) / 10f; next = last ? z1 : MathF.Floor(high * 10f + 0.01f) / 10f;
                    }
                }
                if (!first) { Part p = r[r.Count - 1]; p.To = cut; r[r.Count - 1] = p; }
                if (next > cut) Bare(cut, next);
                if (!last) r.Add(new Part { At = ways[i].At, From = next, Way = i });
            }
            for (int i = 0; i < r.Count; i++)
            {
                Part p = r[i]; if (p.Way < 0 || ways[p.Way].Under) continue; float worst = 0f;
                for (float z = p.From; z < p.To + 1f; z += 1f) worst = MathF.Max(worst, depth(MathF.Min(z, p.To)));
                if (worst > Most && steep < 0) steep = p.Way; p.Wall = MathF.Min(StationShape.DeepestWall, MathF.Max(0.5f, MathF.Ceiling((worst + 0.3f) * 2f) / 2f)); r[i] = p;
            }
            return r;
        }
    }
}
