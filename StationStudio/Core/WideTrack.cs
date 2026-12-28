using System;
using System.Collections.Generic;

namespace StationStudio
{
    /// <summary>
    /// A net with more than a double track of which a station serves some. At the ends of the station, where trains change over, the game makes rails from every
    /// track to every other one: with four of them sixteen, across each other. Those that no train needs that stops here are taken away.
    /// </summary>
    public sealed class WideTrack
    {
        private const float Same = 0.6f;

        public readonly List<float> At;         // metres to the right of its middle line, from left to right
        private readonly bool[] m_Served;       // a platform is there
        private readonly bool[] m_Split;        // a platform lies between this one and the next

        public WideTrack(List<float> at) { At = at; m_Served = new bool[at.Count]; m_Split = new bool[at.Count]; }

        /// <summary>Has this track, counted from the left, a platform? Not asked by its place, which others may count from another line.</summary>
        public bool Serves(int track) => m_Served[track];

        public void Serve(float at) { int i = Find(At, at); if (i >= 0) m_Served[i] = true; }
        public void Split(float at) { int i = Find(At, at); if (i >= 0) m_Split[i] = true; }

        public static int Find(List<float> all, float at)
        {
            int best = -1;
            for (int i = 0; i < all.Count; i++) if (MathF.Abs(all[i] - at) < Same && (best < 0 || MathF.Abs(all[i] - at) < MathF.Abs(all[best] - at))) best = i;
            return best;
        }

        /// <summary>
        /// Is there use for rails from the track at "mine" to the one at "its" of the net that goes on behind the station? From a track with a platform to the ones next to it and to the
        /// nearest that runs the other way, but never through a platform. "beyond", "ways": that net, seen in the direction of this one.
        /// </summary>
        public bool Needs(float mine, float its, List<float> beyond, List<int> ways)
        {
            int i = Find(At, mine), on = Find(beyond, mine), to = Find(beyond, its);
            if (i < 0 || on < 0 || to < 0 || on == to) return true;     // not laid out alike: as the game has it
            if (!m_Served[i]) return false;
            bool Through(float x) { for (int k = 0; k + 1 < At.Count; k++) if (m_Split[k] && (At[k] + At[k + 1]) / 2f is float middle && mine < middle != x < middle) return true; return false; }
            if (Through(its)) return false;
            if (MathF.Abs(to - on) == 1) return true;
            int nearest = -1;
            for (int k = 0; k < beyond.Count; k++)
                if (k != on && (ways[k] == 0 || ways[k] != ways[on]) && !Through(beyond[k]) && (nearest < 0 || MathF.Abs(beyond[k] - mine) < MathF.Abs(beyond[nearest] - mine))) nearest = k;
            return to == nearest;
        }
    }
}
