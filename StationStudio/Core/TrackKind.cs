using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace StationStudio
{
    /// <summary>Which way trains go on a track of a net: along the net, against it, or both ways.</summary>
    public enum TrackWay { Along, Against, Both }

    /// <summary>
    /// Several tracks that are laid as one net: which way trains go on each and how far apart they are. The name of the prefab says all of it, so that a city that
    /// was saved with such tracks needs nothing else to have them again. How a name is written must never change.
    /// </summary>
    public sealed class TrackKind : IEquatable<TrackKind>
    {
        public const string Prefix = "StationDisplay Track ";
        public const int Fewest = 2, Most = 6;
        /// <summary>From the middle of a track to that of the next, in tenths of a metre: a track is 4 m wide.</summary>
        public const int Nearest = 40, Farthest = 200;
        /// <summary>From the middle of the outermost track to that of the other: on a viaduct wider than High the ballast reaches far beyond the game's widest pillar, which carries 33 m.</summary>
        public const int Widest = 600, High = 400;

        public readonly bool Subway;
        /// <summary>From left to right where traffic keeps to the right; the game turns the whole net round where it keeps to the left.</summary>
        public readonly TrackWay[] Ways;
        /// <summary>Tenths of a metre, one fewer than tracks.</summary>
        public readonly int[] Gaps;

        public TrackKind(bool subway, TrackWay[] ways, int[] gaps)
        {
            if (ways.Length < Fewest || ways.Length > Most || gaps.Length != ways.Length - 1) throw new ArgumentException("not a number of tracks that can be laid as one");
            if (gaps.Any(g => g < Nearest || g > Farthest) || gaps.Sum() > Widest) throw new ArgumentException("not as far apart as tracks can be");
            Subway = subway; Ways = ways; Gaps = gaps;
        }

        public int Count => Ways.Length;
        public int Width => Gaps.Sum();

        // ------------------------------------------------------------ the name

        private const string Train = "train", Underground = "subway", Letters = "abt";

        public string Name
        {
            get
            {
                var t = new List<string> { Subway ? Underground : Train };
                for (int i = 0; i < Count; i++) { if (i > 0) t.Add((Gaps[i - 1] / 10) + "." + (Gaps[i - 1] % 10)); t.Add(Letters[(int)Ways[i]].ToString()); }
                return Prefix + string.Join(" ", t);
            }
        }

        /// <summary>Null when the name is not one that this version would give.</summary>
        public static TrackKind Read(string name)
        {
            if (name == null || !name.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            string[] w = name.Substring(Prefix.Length).Split(' ');
            if (w.Length < 2 * Fewest || w.Length > 2 * Most || w.Length % 2 != 0 || w[0] != Train && w[0] != Underground) return null;
            var ways = new TrackWay[w.Length / 2]; var gaps = new int[ways.Length - 1];
            for (int i = 1; i < w.Length; i++)
            {
                if (i % 2 == 1) { int k = w[i].Length == 1 ? Letters.IndexOf(w[i][0]) : -1; if (k < 0) return null; ways[i / 2] = (TrackWay)k; continue; }
                if (!decimal.TryParse(w[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal m) || m > 1000m) return null;
                gaps[i / 2 - 1] = (int)Math.Round(m * 10m);
            }
            try { var r = new TrackKind(w[0] == Underground, ways, gaps); return r.Name == name ? r : null; } catch (ArgumentException) { return null; }
        }

        // ------------------------------------------------------------ what it is put together from

        /// <summary>A part across the net, from left to right: a track, or a strip without one between two tracks.</summary>
        public readonly struct Part
        {
            public readonly bool Track, Middle;
            public readonly TrackWay Way;
            public readonly int Wide;       // of a strip, tenths of a metre; 0 = nothing between two tracks at the net's middle
            public Part(TrackWay way, bool middle) { Track = true; Way = way; Middle = middle; Wide = Nearest; }
            public Part(int wide, bool middle) { Track = false; Way = TrackWay.Along; Middle = middle; Wide = wide; }
        }

        /// <summary>One of them, and only one, is the middle: there the game divides the net where it branches.</summary>
        public List<Part> Parts()
        {
            var r = new List<Part>();
            for (int i = 0; i < Count; i++)
            {
                if (i > 0) { bool middle = Count % 2 == 0 && i == Count / 2; if (Gaps[i - 1] > Nearest || middle) r.Add(new Part(Gaps[i - 1] - Nearest, middle)); }
                r.Add(new Part(Ways[i], Count % 2 == 1 && i == Count / 2));
            }
            return r;
        }

        /// <summary>Widths of the strips, without those of no width.</summary>
        public IEnumerable<int> Strips() => Gaps.Select(g => g - Nearest).Where(g => g > 0).Distinct();

        /// <summary>The game's pieces are 4 m wide. A strip is made of one or three of them, stretched or pressed together as little as can be; always of an odd number, as the middle one of a branch has its point in the middle.</summary>
        public static int PiecesOf(int wide) => wide > 69 ? 3 : 1;

        // ------------------------------------------------------------ making one, changing it

        /// <summary>How the ways are set for all tracks at once: one half each way, every other one, all both ways, all the same way.</summary>
        public const int Halves = 0, Turns = 1, Free = 2, Same = 3;

        public static TrackWay[] WaysOf(int count, int pattern)
        {
            var r = new TrackWay[count];
            for (int i = 0; i < count; i++)
                r[i] = pattern == Free ? TrackWay.Both : pattern == Same ? TrackWay.Along : pattern == Turns ? (i % 2 == 0 ? TrackWay.Against : TrackWay.Along)
                    : count % 2 == 1 && i == count / 2 ? TrackWay.Both : i < count / 2 ? TrackWay.Against : TrackWay.Along;
            return r;
        }

        /// <summary>Which of the four it is; -1 = none of them.</summary>
        public int Pattern { get { for (int p = 0; p <= Same; p++) if (WaysOf(Count, p).SequenceEqual(Ways)) return p; return -1; } }

        /// <summary>What the menu starts with: four side by side.</summary>
        public static TrackKind Usual(bool subway) => new TrackKind(subway, WaysOf(4, Halves), new[] { Nearest, Nearest, Nearest });

        public TrackKind As(bool subway) => new TrackKind(subway, Ways, Gaps);
        public TrackKind WithWays(int pattern) => new TrackKind(Subway, WaysOf(Count, pattern), Gaps);

        /// <summary>The next way for one track.</summary>
        public TrackKind Turn(int i)
        {
            if (i < 0 || i >= Count) return this;
            var w = (TrackWay[])Ways.Clone(); w[i] = (TrackWay)(((int)w[i] + 1) % 3);
            return new TrackKind(Subway, w, Gaps);
        }

        /// <summary>More tracks come at the right-hand side as far apart as the last ones, as long as there is room; the ways stay set as they were where they followed one of the patterns.</summary>
        public TrackKind WithCount(int count)
        {
            count = Math.Max(Fewest, Math.Min(Most, count)); if (count == Count) return this;
            int p = Pattern; if (p < 0) p = Halves;
            var g = new int[count - 1]; for (int i = 0; i < g.Length; i++) g[i] = i < Gaps.Length ? Gaps[i] : Nearest;
            Fit(g); return new TrackKind(Subway, WaysOf(count, p), g);
        }

        /// <summary>i = -1: all of them.</summary>
        public TrackKind WithGap(int i, int gap)
        {
            var g = (int[])Gaps.Clone(); gap = Math.Max(Nearest, Math.Min(Farthest, gap));
            if (i < 0) { gap = Math.Min(gap, Widest / g.Length); for (int k = 0; k < g.Length; k++) g[k] = gap; }
            else if (i < g.Length) g[i] = Math.Min(gap, Widest - (g.Sum() - g[i])); else return this;
            return new TrackKind(Subway, Ways, g);
        }

        /// <summary>Takes from the widest gaps what is too much; there is always enough, as five of the narrowest are a third of what there may be.</summary>
        private static void Fit(int[] g) { while (g.Sum() > Widest) { int k = Array.IndexOf(g, g.Max()); g[k] = Math.Max(Nearest, g[k] - (g.Sum() - Widest)); } }

        /// <summary>As it lies on the ground from left to right, seen along the net.</summary>
        public (TrackWay[] Ways, int[] Gaps) Seen(bool lefthand)
        {
            if (!lefthand) return (Ways, Gaps);
            return (Enumerable.Reverse(Ways).ToArray(), Enumerable.Reverse(Gaps).ToArray());
        }

        public bool Equals(TrackKind o) => o != null && o.Name == Name;
        public override bool Equals(object o) => Equals(o as TrackKind);
        public override int GetHashCode() => Name.GetHashCode();
    }
}
