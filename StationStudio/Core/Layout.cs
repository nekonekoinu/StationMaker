using System;
using System.Collections.Generic;
using System.Linq;

namespace StationStudio
{
    /// <summary>
    /// Where the tracks lie and where platforms stand between and beside them, across the station. x = metres to the right of
    /// the station's own line. Together with the heights this decides where people walk, so it is kept in the record of a
    /// station and never depends on a recipe (which only says what things look like).
    /// </summary>
    public sealed partial class Layout
    {
        public const float TrackToEdge = 1.65f, SideWidth = 5.6f, IslandMin = 6.3f, IslandMax = 16f;
        /// <summary>Distance between two tracks that leaves room for a platform between them.</summary>
        public const float GapMin = IslandMin + 2f * TrackToEdge, GapMax = IslandMax + 2f * TrackToEdge;
        /// <summary>Tracks nearer than this cannot run beside each other.</summary>
        public const float Closest = 3.4f;
        public const int MostTracks = 16;
        const float DoubleOuter = 3.65f + SideWidth;    // the outer edge of the platforms of an ordinary double track

        /// <summary>One platform from X0 to X1. Left, Right: the track at that edge, -1 = none (its back is there).</summary>
        public readonly struct Platform
        {
            public readonly float X0, X1; public readonly int Left, Right;
            public Platform(float x0, float x1, int left, int right) { X0 = x0; X1 = x1; Left = left; Right = right; }
            public bool Island => Left >= 0 && Right >= 0;
            public float Width => X1 - X0;
            public float Middle => (X0 + X1) / 2f;
            /// <summary>Middle of its stairs, lift and the opening in the concourse wall.</summary>
            /// <summary>How far from its edge passengers and trains meet: 1.6 m, on a narrow island less, so that it is clear of the stairs' sides.</summary>
            public float Stop => Island ? Math.Min(1.6f, Width / 2f - 1.9f) : 1.6f;
            public float StairX => Island ? Middle : Left >= 0 ? X1 - 1.75f : X0 + 1.75f;
        }

        public readonly float[] Tracks;         // from left to right
        public readonly bool LeftSide, RightSide;   // platforms outside the outermost tracks
        public readonly Platform[] Platforms;   // from left to right

        /// <summary>Where tracks do not run quite beside each other; null = every track keeps its place all along. The places above are those in the middle of the station.</summary>
        public readonly Spread Spread;

        /// <summary>Metres everything beside the station is farther out where nothing but a track is on that side: the square to the street must be clear of the
        /// track's own width. 0 in stations made up to 0.8.5, whose ways are in the save.</summary>
        public readonly float Room;
        public const float UsualRoom = 1f;

        public static readonly Layout Double = new Layout(new[] { -2f, 2f }, true, true);

        public Layout(IEnumerable<float> tracks, bool leftSide, bool rightSide, Spread spread = null, float room = 0f)
        {
            if (!(room >= 0f && room <= 5f)) throw new ArgumentException("room"); Room = leftSide && rightSide ? 0f : room;
            Tracks = tracks.OrderBy(x => x).ToArray(); LeftSide = leftSide; RightSide = rightSide;
            if (Tracks.Length < 1 || Tracks.Length > MostTracks || Tracks.Length == 1 && !leftSide && !rightSide) throw new ArgumentException("the number of tracks");
            if (spread != null && spread.Off.Length != Tracks.Length) throw new ArgumentException("spread"); Spread = spread;
            var p = new List<Platform>(); int last = Tracks.Length - 1;
            if (leftSide) p.Add(new Platform(Tracks[0] - TrackToEdge - SideWidth, Tracks[0] - TrackToEdge, -1, 0));
            int served = leftSide ? 0 : -1;     // the last track that has its platform: never one on both sides of a track, but of a single one that is wanted so
            for (int i = 0; i < last; i++)
            {
                float gap = Tracks[i + 1] - Tracks[i]; if (!(gap >= Closest && gap <= GapMax + 0.01f)) throw new ArgumentException("the distance between tracks");
                if (gap >= GapMin - 0.01f && served < i && !(rightSide && i + 1 == last)) { p.Add(new Platform(Tracks[i] + TrackToEdge, Tracks[i + 1] - TrackToEdge, i, i + 1)); served = i + 1; }
            }
            if (rightSide) p.Add(new Platform(Tracks[last] + TrackToEdge, Tracks[last] + TrackToEdge + SideWidth, last, -1));
            if (p.Count == 0) throw new ArgumentException("no room for a platform");
            Platforms = p.ToArray(); _between = new bool[Tracks.Length]; foreach (Platform q in Platforms) if (q.Island) _between[q.Left] = true;
        }

        /// <summary>
        /// Islands wherever there is room, from the left, each track with one platform at most; then platforms outside for the
        /// outermost tracks still without one, unless the player wants none there. A single track gets one platform, or two when both are wanted. Null when none fits.
        /// </summary>
        /// <param name="leftOnly">A single track: its platform is on the left.</param>
        public static Layout Choose(IReadOnlyList<float> tracks, bool outside, Spread spread = null, float room = 0f, bool leftOnly = false, bool both = false)
        {
            var t = tracks.OrderBy(x => x).ToArray(); int n = t.Length; bool Wide(int i) => t[i + 1] - t[i] >= GapMin - 0.01f;
            if (n == 1) return new Layout(t, leftOnly || both, !leftOnly || both, spread, room); if (n < 1 || n > MostTracks) return null; for (int i = 0; i < n - 1; i++) if (t[i + 1] - t[i] < Closest || t[i + 1] - t[i] > GapMax + 0.01f) return null;
            bool left = outside && !Wide(0), any = left; int served = left ? 0 : -1;
            for (int i = 0; i < n - 1; i++) if (Wide(i) && served < i) { served = i + 1; any = true; }
            bool right = outside && served < n - 1; if (!any && !right) return null;
            return new Layout(t, left, right, spread, room);
        }

        /// <summary>The ordinary double track with a platform on either side: exactly the station of the first versions.</summary>
        public bool Classic => Spread == null && Broad == 0f && LeftSide && RightSide && Tracks.Length == 2 && Tracks[0] == -2f && Tracks[1] == 2f;

        /// <summary>
        /// The same tracks and platforms seen from another hall, so many metres nearer to the end of the station than the one they are given for (or than its middle). Null when
        /// the tracks are too near to each other there, or too far apart, or their distance changes too quickly for the hall and its stairs.
        /// </summary>
        /// <param name="within">A hall under the tracks with its stairs in the building: none of them reaches beyond it.</param>
        public Layout Moved(float at, float extra, bool check = true, bool within = false)
        {
            if (at == 0f || Spread == null) return this; int n = Tracks.Length; var place = new float[n]; var off = new float[n][];
            for (int t = 0; t < n; t++)
            {
                place[t] = MathF.Round((Tracks[t] + Spread.At(t, at)) * 100f) / 100f; float by = Tracks[t] - place[t];
                off[t] = Array.ConvertAll(Spread.Off[t], v => MathF.Round((v + by) * 1000f) / 1000f);
            }
            for (int t = 0; t + 1 < n; t++)
            {
                if (!check) break; float gap = place[t + 1] - place[t]; if (gap < Closest || gap > GapMax + 0.01f) return null; if (!_between[t]) continue; if (gap < GapMin - 0.01f) return null;
                float Gap(float z) => Tracks[t + 1] + Spread.At(t + 1, at + z) - Tracks[t] - Spread.At(t, at + z);
                float stairs = within ? Viaduct.End(extra) + 3f : Survey.StairReach + extra, reach = MathF.Min(stairs + 7f, Spread.Half - MathF.Abs(at - Spread.Mid)); for (float z = -reach; z + 4f <= reach; z += 4f) if (MathF.Abs(Gap(z + 4f) - Gap(z)) > 4f * Survey.HallTurn || MathF.Abs(z) < stairs && Gap(z) < Survey.StairGap) return null;
            }
            var r = new Layout(place, LeftSide, RightSide, new Spread(Spread.Half, off, Spread.Mid - at), Room); if (r.Platforms.Length != Platforms.Length) return null;
            for (int i = 0; i < Platforms.Length; i++) if (r.Platforms[i].Left != Platforms[i].Left || r.Platforms[i].Right != Platforms[i].Right) return null;
            return r;
        }

        /// <summary>The same for a hall across the end of the tracks, which needs no room for stairs: only the platforms have to be there. Null when the tracks are too near to each other there or too far apart.</summary>
        public Layout ToHead(float at)
        {
            if (Spread != null) for (int t = 0; t + 1 < Tracks.Length; t++)
            {
                float gap = Tracks[t + 1] + Spread.At(t + 1, at) - Tracks[t] - Spread.At(t, at); if (gap < Closest + 0.02f || gap > GapMax - 0.02f || _between[t] != (gap >= GapMin) || MathF.Abs(gap - GapMin) < 0.02f && _between[t] == false) return null;
            }
            return Moved(at, 0f, false);
        }

        readonly bool[] _between;       // an island lies between this track and the next
        const float EdgeZone = TrackToEdge + 1.3f, MiddleZone = 1.55f;

        /// <summary>
        /// How far something at x is moved sideways at z. The edges of platforms go with their tracks and the middle of an island
        /// (stairs, columns, benches) keeps its width as long as there is room; what lies between takes up the change.
        /// even: the whole island changes its width alike, as its roof does.
        /// </summary>
        public float Stray(float x, float z, bool even = false)
        {
            if (Spread == null) return 0f; int last = Tracks.Length - 1;
            if (x <= Tracks[0]) return Spread.At(0, z); if (x >= Tracks[last]) return Spread.At(last, z);
            int i = 0; while (x > Tracks[i + 1]) i++;
            float a = Spread.At(i, z), b = Spread.At(i + 1, z), gap = Tracks[i + 1] - Tracks[i];
            if (!_between[i]) return a + (b - a) * (x - Tracks[i]) / gap;
            float half = gap / 2f, m = Tracks[i] + half, u = MathF.Abs(x - m), now = half + (b - a) / 2f;
            if (even) { const float edge = TrackToEdge - 0.15f; float w = u >= half - edge ? u - half + now : u * (now - edge) / (half - edge); return (a + b) / 2f + (x < m ? u - w : w - u); }
            float c0 = MathF.Min(MiddleZone, half - EdgeZone), e0 = half - EdgeZone, e1 = now - EdgeZone, room = MathF.Min(0.3f, e0 - c0), c1 = e1 >= c0 + room ? c0 : c0 * e1 / (c0 + room);
            float v = u <= c0 ? (c0 > 0f ? u * c1 / c0 : 0f) : u >= e0 ? u - half + now : c1 + (e1 - c1) * (u - c0) / (e0 - c0);
            return (a + b) / 2f + (x < m ? u - v : v - u);
        }

        /// <summary>Where something at x really is at this place along the station, metres from the line.</summary>
        public float At(float x, float z) => x + Stray(x, z);

        /// <summary>How far everything outside the platforms (gates, outside stairs, squares) is farther out than on a double track.</summary>
        public float Shift
        {
            get
            {
                if (Classic) return 0f; if (Broad != 0f) return Wide(0f).Shift + Broad;
                float end = Math.Max(Math.Max(-Tracks[0], Tracks[Tracks.Length - 1]) + TrackToEdge + 0.35f + Room, Math.Max(-Platforms[0].X0, Platforms[Platforms.Length - 1].X1));
                return Math.Max(0f, end - DoubleOuter);
            }
        }

        public float HallX => 13.6f + Shift;            // half width of the concourse across the tracks
        public const float SquareZ = 24f;               // middle of the squares at the foot of the outside stairs
        public float SquareX => 14.4f + Shift;
        public float SquareX0 => SquareX - Walkways.LotDepth * 4f;
        public float SquareX1 => SquareX + Walkways.LotDepth * 4f;

        /// <summary>Platforms are numbered by their tracks, from the right.</summary>
        public int Number(int track) => _before + Tracks.Length - track;
        /// <summary>Of a platform at one track only. The two of a single track have a number each, from the right.</summary>
        public int Number(Platform p) => p.Right >= 0 ? Number(p.Right) + (TwoSided ? 1 : 0) : Number(p.Left);
        /// <summary>One track between two platforms.</summary>
        public bool TwoSided => Tracks.Length == 1 && LeftSide && RightSide;
        int _before;
        /// <summary>The same, but its tracks are numbered on from so many others.</summary>
        public Layout After(int others) { var l = (Layout)MemberwiseClone(); l._before = others; return l; }

        /// <summary>Where the tracks are that have a platform.</summary>
        public float[] ServedTracks => Platforms.SelectMany(p => new[] { p.Left, p.Right }).Where(t => t >= 0).Distinct().Select(t => Tracks[t]).ToArray();

        /// <summary>Tracks that have a platform.</summary>
        public int Served => ServedTracks.Length;

        /// <summary>Places where trains stop: one for each edge of a platform.</summary>
        public int Stops => Platforms.Sum(p => (p.Left >= 0 ? 1 : 0) + (p.Right >= 0 ? 1 : 0));
    }
}
