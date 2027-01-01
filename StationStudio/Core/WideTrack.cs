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

        /// <summary>The same platforms for another piece of these tracks; "turned": one that was laid the other way round.</summary>
        public WideTrack For(bool turned)
        {
            int n = At.Count; var at = new List<float>(At); if (turned) { at.Reverse(); for (int i = 0; i < n; i++) at[i] = -at[i]; }
            var r = new WideTrack(at);
            for (int i = 0; i < n; i++) { r.m_Served[turned ? n - 1 - i : i] = m_Served[i]; if (i + 1 < n) r.m_Split[turned ? n - 2 - i : i] = m_Split[i]; }
            return r;
        }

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
        /// nearest that runs the other way. "beyond", "ways": the tracks of that net from left to right, seen in the direction of this one. Past a platform, to the other side of it, only where there is no other track for the
        /// way back, and "clear": the rails begin behind the platforms and have room to get there.
        /// </summary>
        public bool Needs(float mine, float its, List<float> beyond, List<int> ways, bool clear = false)
        {
            int i = Find(At, mine), to = Find(beyond, its);
            return i < 0 || to < 0 || Needs(i, to, beyond, ways, clear);
        }

        /// <summary>The same by the numbers of the tracks, from the left.</summary>
        public bool Needs(int i, int to, List<float> beyond, List<int> ways, bool clear)
        {
            float mine = At[i], its = beyond[to]; int on = Find(beyond, mine);
            if (on < 0 || on == to) return true;     // not laid out alike: as the game has it
            if (!m_Served[i]) return false;
            bool Through(float x) { for (int k = 0; k + 1 < At.Count; k++) if (m_Split[k] && (At[k] + At[k + 1]) / 2f is float middle && mine < middle != x < middle) return true; return false; }
            int Back(bool past)
            {
                int nearest = -1;
                for (int k = 0; k < beyond.Count; k++)
                    if (k != on && (ways[k] == 0 || ways[k] != ways[on]) && (past || !Through(beyond[k])) && (nearest < 0 || MathF.Abs(beyond[k] - mine) < MathF.Abs(beyond[nearest] - mine))) nearest = k;
                return nearest;
            }
            if (Through(its)) return clear && ways[on] != 0 && Back(false) < 0 && to == Back(true);
            return MathF.Abs(to - on) == 1 || to == Back(false);
        }

        /// <summary>How far to the side the rails go that lead past a platform, the widest of them; 0: there are none.</summary>
        public float Past(List<float> beyond, List<int> ways)
        {
            float r = 0f;
            for (int i = 0; i < At.Count; i++) for (int k = 0; k < beyond.Count; k++) if (Needs(i, k, beyond, ways, true) && !Needs(i, k, beyond, ways, false)) r = MathF.Max(r, MathF.Abs(beyond[k] - At[i]));
            return r;
        }

        /// <summary>Is there room for rails that go so far to the side in so many metres? No narrower than the game's own between the tracks of a double track.</summary>
        public static bool Fits(float aside, float metres) => metres * metres >= 6.05f * 15f * MathF.Abs(aside);

        /// <summary>
        /// How many pieces of track behind the platforms are to count as the station's, as the next node comes too soon for rails that go so far to the side: trains change over at the far end of these then.
        /// "free": metres from the platforms to the first node; "pieces": how long those behind it are. 0 also when there is no better place.
        /// </summary>
        public static int Further(float free, IReadOnlyList<float> pieces, float aside)
        {
            const float stays = 6f, most = 160f;      // of every piece so much is left as it is
            float want = MathF.Min(Crossover.Longest, 1.1f * Crossover.Least(MathF.Abs(aside))) * 0.75f, along = 0f;
            for (int k = 0; k < pieces.Count && along <= most; along += pieces[k], k++) if ((k == 0 ? free : MathF.Max(0f, pieces[k - 1] - stays)) + MathF.Max(0f, pieces[k] - stays) >= want) return k;
            return 0;
        }
    }
}
