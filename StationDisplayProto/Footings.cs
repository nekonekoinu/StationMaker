using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using StationStudio;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // Where a station stands takes by far the longest of all that is worked out for the menu, as its whole mesh is made for it. Of the lower one of two
    // crossing stations it is made beside the game, and used again as long as the station has the same shape.
    public sealed partial class StationToolSystem
    {
        private const int MostMade = 8;
        private readonly Dictionary<string, Task<Crossing.Footing>> m_Made = new Dictionary<string, Task<Crossing.Footing>>();
        private readonly List<string> m_MadeOrder = new List<string>();

        private bool m_NoWait;                  // the player has clicked: what is not there yet is waited for in this frame
        private bool m_Waiting;                 // for that of a lower station: it is not known yet whether there can be one with it

        private static readonly Regex s_Classic = new Regex(@"\bclassic:\d+(?::grand)?(?::wings)?(:high)?(?::along)?(?::plain)?(?::right|:left)?", RegexOptions.CultureInvariant);

        /// <summary>The same for all lower stations that stand alike: they have no hall, so that its size and which way it faces make no difference.</summary>
        internal static string StandsLike(StationShape s) => s.Shut ? s_Classic.Replace(s.ToText(), "classic$1") : s.ToText();

        private Task<Crossing.Footing> Making(StationShape s)
        {
            string key = StandsLike(s);
            if (m_Made.TryGetValue(key, out Task<Crossing.Footing> t)) { m_MadeOrder.Remove(key); m_MadeOrder.Add(key); return t; }
            m_MadeOrder.Remove(key);
            m_MadeOrder.Add(key);
            if (m_MadeOrder.Count > MostMade) { m_Made.Remove(m_MadeOrder[0]); m_MadeOrder.RemoveAt(0); }
            return m_Made[key] = Task.Run(() => new Crossing.Footing(s));
        }

        private Crossing.Footing NewFooting(StationShape s)
        {
            if (s.IsMoved || !s.Shut && !m_Made.ContainsKey(StandsLike(s))) return new Crossing.Footing(s);
            return Making(s).GetAwaiter().GetResult();
        }

        /// <summary>Begins with what is not there yet, for all of them at once. "now": and waits for it.</summary>
        private bool FootingsReady(List<StationShape> all, bool now)
        {
            List<Task<Crossing.Footing>> work = all.Where(s => !m_Footings.ContainsKey(s.Key)).Select(Making).ToList();
            return now || work.TrueForAll(t => t.IsCompleted);
        }

        /// <summary>Still not ready: what was said stays.</summary>
        private bool StillWaiting() => m_Waiting && m_Lowers.Count > 0 && !FootingsReady(m_Lowers, false);
    }
}
