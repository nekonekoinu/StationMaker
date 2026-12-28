using System;
using System.Collections.Generic;

namespace StationStudio
{
    /// <summary>
    /// A stretch of a net of several tracks where trains change from one of its tracks to another. "Along" and "left" are seen from the start of the stretch to its end.
    /// </summary>
    public static class Crossover
    {
        /// <summary>From a track to one farther to the right, and to one farther to the left.</summary>
        public const int ToRight = 1, ToLeft = 2, Both = 3;

        /// <summary>Metres. "Tightest": the radius of the narrowest curve.</summary>
        public const float Longest = 200f, Tightest = 50f;

        /// <summary>The shortest stretch for tracks so far apart, where the tracks themselves bend by so many radians per metre.</summary>
        public static float Least(float aside, float bend = 0f)
        {
            float left = 1f / Tightest - MathF.Abs(bend);
            return left <= 1e-4f ? float.PositiveInfinity : MathF.Sqrt(6.05f * MathF.Max(0f, aside) / left);
        }

        /// <summary>Ways as in Straight.Arm: a train can go on in its direction after changing from one to the other.</summary>
        public static bool Can(int way, int other) => way == 0 || other == 0 || way == other;

        private static bool Goes(int way, int direction) => way == 0 || way == direction;

        /// <summary>Which tracks can be linked: those that trains of one direction can change between, without another one for that direction between them.</summary>
        public static List<(int A, int B)> Choices(IReadOnlyList<int> ways)
        {
            var r = new List<(int, int)>();
            for (int i = 0; i < ways.Count; i++)
                for (int j = i + 1; j < ways.Count; j++)
                {
                    bool next = false;
                    for (int d = -1; d <= 1; d += 2)
                    {
                        bool beside = Goes(ways[i], d) && Goes(ways[j], d);
                        for (int k = i + 1; k < j; k++) beside &= !Goes(ways[k], d);
                        next |= beside;
                    }
                    if (next) r.Add((i, j));
                }
            return r;
        }

        /// <summary>
        /// Which of the rails that the game made in the middle of the stretch stay: every track goes straight on, and those that are linked. "first": the arm on the side of the start.
        /// Where that leaves a track without any, or one direction without a way, because the tracks were changed since, the rails for it stay as well.
        /// Null when the two arms do not have the same number of tracks.
        /// </summary>
        public static bool[] Keep(IReadOnlyList<Straight.Arm> arms, IReadOnlyList<Straight.Rail> rails, int first, int shape, ICollection<(int A, int B)> pairs)
        {
            if (arms.Count != 2 || arms[0].At.Length != arms[1].At.Length) return null;
            int n = arms[0].At.Length;
            var keep = new bool[rails.Count];
            for (int r = 0; r < rails.Count; r++)
            {
                Straight.Rail x = rails[r];
                if (x.Arm == x.Other) continue;
                int from = x.Arm == first ? x.Track : x.OtherTrack, to = n - 1 - (x.Arm == first ? x.OtherTrack : x.Track);      // the other arm is seen the other way round
                keep[r] = from == to || (shape & (from < to ? ToRight : ToLeft)) != 0 && pairs.Contains((Math.Min(from, to), Math.Max(from, to)));
            }
            var left = new HashSet<(int, int)>();
            for (int r = 0; r < rails.Count; r++) if (keep[r]) { left.Add((rails[r].Arm, rails[r].Track)); left.Add((rails[r].Other, rails[r].OtherTrack)); }
            for (int r = 0; r < rails.Count; r++) if (rails[r].Arm != rails[r].Other && (!left.Contains((rails[r].Arm, rails[r].Track)) || !left.Contains((rails[r].Other, rails[r].OtherTrack)))) keep[r] = true;
            // can trains that come to the joint on this arm go on over this rail?
            bool From(int arm, Straight.Rail x) => x.Arm != x.Other && arms[arm].Ways[x.Arm == arm ? x.Track : x.OtherTrack] >= 0 && arms[1 - arm].Ways[x.Arm == arm ? x.OtherTrack : x.Track] <= 0;
            for (int arm = 0; arm < 2; arm++)
            {
                bool any = false;
                for (int r = 0; r < rails.Count; r++) any |= keep[r] && From(arm, rails[r]);
                for (int r = 0; r < rails.Count && !any; r++) keep[r] |= From(arm, rails[r]);
            }
            return keep;
        }
    }
}
