using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>What a track along the platforms of our stations is like at its ends.</summary>
    public struct TrackEnd
    {
        /// <summary>Trains stop on it: it carries the mark, see BothWays.</summary>
        public bool Stops;
        /// <summary>Trains can change over at its ends. One of its stations is enough to want that.</summary>
        public bool Turning;
        /// <summary>How many metres from its start and its end a joint may take, see Site.Free.</summary>
        public float2 Free;

        public static TrackEnd Both(TrackEnd a, TrackEnd b) => new TrackEnd { Stops = a.Stops || b.Stops, Turning = a.Turning || b.Turning, Free = math.min(a.Free, b.Free) };

        public bool Like(TrackEnd o) => Stops == o.Stops && Turning == o.Turning && math.all(math.abs(Free - o.Free) < 1f);
    }
}
