using System;
using System.Collections.Generic;
using System.Linq;

namespace StationStudio
{
    /// <summary>
    /// Where two nets of several tracks are joined that are not of the same kind, the game takes the place for a junction and makes rails from every track to every
    /// other one that trains could go on along: across each other, four of them on both sides give up to sixteen. This tells which of them it takes for every track
    /// to go on without one crossing another.
    /// </summary>
    public static class Straight
    {
        /// <summary>The tracks of one of the nets at the joint, from left to right as seen on the way to it.</summary>
        public sealed class Arm
        {
            /// <summary>Metres to the right of the line the net was laid along, with which nets meet; it need not be in the middle of its tracks.</summary>
            public readonly float[] At;
            /// <summary>1 = trains come to the joint on it, -1 = they leave it, 0 = both.</summary>
            public readonly int[] Ways;

            public Arm(IEnumerable<(float At, int Way)> tracks)
            {
                var t = tracks.OrderBy(x => x.At).ToArray();
                At = t.Select(x => x.At).ToArray(); Ways = t.Select(x => x.Way).ToArray();
            }
        }

        /// <summary>Rails the game made between two of the arms, whichever way trains go on them.</summary>
        public readonly struct Rail
        {
            public readonly int Arm, Track, Other, OtherTrack;
            public Rail(int arm, int track, int other, int otherTrack) { Arm = arm; Track = track; Other = other; OtherTrack = otherTrack; }
        }

        private const double Served = 1e6, BothWays = 10, Each = 1;

        /// <summary>For every one of the rails whether it stays. No track that had rails is left without any.</summary>
        public static bool[] Keep(IReadOnlyList<Arm> arms, IReadOnlyList<Rail> rails)
        {
            var keep = new bool[rails.Count];
            for (int a = 0; a < arms.Count; a++)
                for (int b = a + 1; b < arms.Count; b++)
                {
                    int w = arms[b].At.Length;
                    var made = new int[arms[a].At.Length, w];       // seen from a: the tracks of b are the other way round
                    int any = 0;
                    for (int r = 0; r < rails.Count; r++)
                    {
                        Rail x = rails[r];
                        if (x.Arm == a && x.Other == b) made[x.Track, w - 1 - x.OtherTrack] = ++any;
                        else if (x.Arm == b && x.Other == a) made[x.OtherTrack, w - 1 - x.Track] = ++any;
                    }
                    if (any == 0) continue;
                    HashSet<(int, int)> pairs = Pairs(arms[a].At, arms[a].Ways, arms[b].At.Select(x => -x).Reverse().ToArray(), arms[b].Ways.Select(x => -x).Reverse().ToArray(), (i, j) => made[i, j] > 0);
                    for (int r = 0; r < rails.Count; r++)
                    {
                        Rail x = rails[r];
                        if (x.Arm == a && x.Other == b) keep[r] = pairs.Contains((x.Track, w - 1 - x.OtherTrack));
                        else if (x.Arm == b && x.Other == a) keep[r] = pairs.Contains((x.OtherTrack, w - 1 - x.Track));
                    }
                }

            // where the ways on both sides are not in the same order some have to cross
            var served = new HashSet<(int, int)>(); var there = new HashSet<(int, int)>();
            for (int r = 0; r < rails.Count; r++)
                foreach (var t in new[] { (rails[r].Arm, rails[r].Track), (rails[r].Other, rails[r].OtherTrack) }) { there.Add(t); if (keep[r]) served.Add(t); }
            foreach (var t in there.OrderBy(x => x.Item1).ThenBy(x => x.Item2))
            {
                if (served.Contains(t)) continue;
                int best = -1; float least = 0f;
                for (int r = 0; r < rails.Count; r++)
                {
                    Rail x = rails[r];
                    var from = (x.Arm, x.Track); var to = (x.Other, x.OtherTrack);
                    if (from != t && to != t) continue;
                    float aside = MathF.Abs(arms[x.Arm].At[x.Track] + arms[x.Other].At[x.OtherTrack]) - (served.Contains(from == t ? to : from) ? 0f : 1000f);
                    if (best < 0 || aside < least) { best = r; least = aside; }
                }
                keep[best] = true; served.Add((rails[best].Arm, rails[best].Track)); served.Add((rails[best].Other, rails[best].OtherTrack));
            }
            return keep;
        }

        /// <summary>Which track of one net goes on to which of the other, both seen in the same direction. As many tracks as can be go on, no two of them across each other.</summary>
        private static HashSet<(int, int)> Pairs(float[] a, int[] goA, float[] b, int[] goB, Func<int, int, bool> can)
        {
            var r = new HashSet<(int, int)>();
            int Ways(int i, int j) => (goA[i] >= 0 && goB[j] >= 0 ? 1 : 0) | (goA[i] <= 0 && goB[j] <= 0 ? 2 : 0);
            if (a.Length == b.Length && Enumerable.Range(0, a.Length).All(i => can(i, i)))
            {
                // unless there would be no way left at all in one of the directions
                int all = 0, straight = 0;
                for (int i = 0; i < a.Length; i++) { straight |= Ways(i, i); for (int j = 0; j < b.Length; j++) if (can(i, j)) all |= Ways(i, j); }
                if (straight == all) { for (int i = 0; i < a.Length; i++) r.Add((i, i)); return r; }
            }

            // The best chain of pairs of which each lies to the right of the one before, on one of the sides at least. What counts of those before is the last one,
            // and which ways its two tracks have been given so far: 1 = along, 2 = against.
            double More(int go, int had, int has) => (had == 0 ? Served : 0) + (go == 0 && had != 3 && (had | has) == 3 ? BothWays : 0);
            var cells = new List<(int I, int J)>();
            for (int i = 0; i < a.Length; i++) for (int j = 0; j < b.Length; j++) if (can(i, j) && Ways(i, j) != 0) cells.Add((i, j));
            var best = new double[cells.Count, 4, 4]; var from = new (int Cell, int X, int Y)[cells.Count, 4, 4];
            for (int c = 0; c < cells.Count; c++) for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) best[c, x, y] = double.NegativeInfinity;
            double top = double.NegativeInfinity; (int Cell, int X, int Y) end = (-1, 0, 0);
            for (int c = 0; c < cells.Count; c++)
            {
                var (i, j) = cells[c]; int ways = Ways(i, j);
                double own = -Each - (a[i] - b[j]) * (a[i] - b[j]);
                void Try(double before, int hadI, int hadJ, (int, int, int) at)
                {
                    double v = before + own + More(goA[i], hadI, ways) + More(goB[j], hadJ, ways);
                    if (v > best[c, hadI | ways, hadJ | ways]) { best[c, hadI | ways, hadJ | ways] = v; from[c, hadI | ways, hadJ | ways] = at; }
                }
                Try(0, 0, 0, (-1, 0, 0));
                for (int p = 0; p < c; p++)
                {
                    var (pi, pj) = cells[p]; if (pi > i || pj > j) continue;
                    for (int x = 1; x < 4; x++) for (int y = 1; y < 4; y++) if (!double.IsNegativeInfinity(best[p, x, y])) Try(best[p, x, y], pi == i ? x : 0, pj == j ? y : 0, (p, x, y));
                }
                for (int x = 1; x < 4; x++) for (int y = 1; y < 4; y++) if (best[c, x, y] > top) { top = best[c, x, y]; end = (c, x, y); }
            }
            while (end.Cell >= 0) { r.Add(cells[end.Cell]); end = from[end.Cell, end.X, end.Y]; }
            // a direction there was a way for must not go lost: rather one that crosses another
            int could = 0, had = 0;
            foreach (var (i, j) in cells) could |= Ways(i, j);
            foreach (var (i, j) in r) had |= Ways(i, j);
            for (int way = 1; way <= 2; way++)
            {
                if ((could & ~had & way) == 0) continue;
                var next = cells.Where(c => (Ways(c.I, c.J) & way) != 0).OrderBy(c => MathF.Abs(a[c.I] - b[c.J])).First();
                r.Add(next); had |= Ways(next.I, next.J);
            }
            return r;
        }
    }
}
