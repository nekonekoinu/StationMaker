using System;
using System.Collections.Generic;
using System.Linq;

namespace StationStudio
{
    /// <summary>
    /// The end of a station where its net of tracks meets one that is laid out otherwise. The game makes rails from every track to every other one there. All tracks go on as at
    /// any joint (Straight); besides, a track with a platform gets rails to the nearest one for the other direction, so that trains can come in and go back again on it.
    /// Where both nets are laid out alike, see WideTrack.
    /// </summary>
    public static class StationEnd
    {
        private const float Same = 0.6f;

        /// <summary>Seen from both arms at once: the same number of tracks at the same places.</summary>
        public static bool Alike(Straight.Arm a, Straight.Arm b)
        {
            int n = a.At.Length; if (b.At.Length != n) return false;
            for (int i = 0; i < n; i++) if (MathF.Abs(a.At[i] + b.At[n - 1 - i]) >= Same) return false;
            return true;
        }

        /// <summary>
        /// For every one of the rails whether it stays. "station": which of the two arms is under the platforms; its ways are those it had before trains could use its tracks both ways.
        /// "stops": whether a track of it, counted from the left on the way to the joint, has a platform.
        /// </summary>
        public static bool[] Keep(IReadOnlyList<Straight.Arm> arms, IReadOnlyList<Straight.Rail> rails, int station, Func<int, bool> stops)
        {
            bool[] keep = Straight.Keep(arms, rails); Straight.Arm inner = arms[station], outer = arms[1 - station];
            (int Inner, int Outer) Ends(Straight.Rail r) => r.Arm == station ? (r.Track, r.OtherTrack) : (r.OtherTrack, r.Track);
            for (int i = 0; i < inner.At.Length; i++)
            {
                if (!stops(i)) continue;
                var mine = Enumerable.Range(0, rails.Count).Where(k => Ends(rails[k]).Inner == i).ToList(); var on = mine.Where(k => keep[k]).ToList(); if (on.Count == 0) continue;
                // from where it goes on to, the nearest; of two, the one that is less to the side of the track itself
                float from = outer.At[Ends(rails[on.OrderBy(k => MathF.Abs(inner.At[i] + outer.At[Ends(rails[k]).Outer])).First()]).Outer];
                foreach (int way in new[] { 1, -1 })
                {
                    bool Goes(int k) => outer.Ways[Ends(rails[k]).Outer] is int w && (w == 0 || w == way);
                    if (on.Any(Goes)) continue;
                    var could = mine.Where(Goes).OrderBy(k => MathF.Round(MathF.Abs(outer.At[Ends(rails[k]).Outer] - from), 1)).ThenBy(k => MathF.Abs(inner.At[i] + outer.At[Ends(rails[k]).Outer])).ToList();
                    if (could.Count > 0) keep[could[0]] = true;
                }
            }
            return keep;
        }

        /// <summary>Tracks with a platform on which trains cannot come in, or not go out again, with the rails there are, though the net behind the station has a track for that.</summary>
        public static List<int> Stuck(IReadOnlyList<Straight.Arm> arms, IReadOnlyList<Straight.Rail> rails, int station, Func<int, bool> stops)
        {
            Straight.Arm inner = arms[station], outer = arms[1 - station]; var r = new List<int>();
            for (int i = 0; i < inner.At.Length; i++)
            {
                if (!stops(i)) continue;
                foreach (int way in new[] { 1, -1 })
                    if (outer.Ways.Any(w => w == 0 || w == way) && !rails.Any(x => (x.Arm == station ? x.Track : x.OtherTrack) == i && outer.Ways[x.Arm == station ? x.OtherTrack : x.Track] is int w && (w == 0 || w == way))) { r.Add(i); break; }
            }
            return r;
        }
    }
}
