using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The same station somewhere else. A station is made for one piece of track, but other mods can pick it up together with its tracks and put it down again. Nearly everything
    /// about it is seen from its line; places on the map are only where that line lies and looks, the track itself and the ways to other stations. So a copy with those moved is
    /// exact: nothing is measured or rounded again, as it would be with a record of the new track. It is for looking at what is there now and never becomes a record.
    /// </summary>
    internal sealed class Mover
    {
        readonly Vector3 _from, _to; readonly float _cos, _sin; readonly Dictionary<Alignment, Alignment> _lines = new Dictionary<Alignment, Alignment>();
        public readonly float Turn;

        public Mover(Vector3 from, Vector3 to, float turn) { _from = from; _to = to; Turn = turn; _cos = MathF.Cos(turn); _sin = MathF.Sin(turn); }

        public Vector3 At(Vector3 p) { p -= _from; return _to + new Vector3(p.X * _cos + p.Z * _sin, p.Y, -p.X * _sin + p.Z * _cos); }
        public Vector3[] At(Vector3[] all) => Array.ConvertAll(all, At);

        /// <summary>What was one line before is one line afterwards.</summary>
        public Alignment Of(Alignment line)
        {
            if (line == null) return null; if (!_lines.TryGetValue(line, out Alignment r)) _lines[line] = r = line.Moved(this); return r;
        }
    }

    public sealed partial class Alignment
    {
        internal Alignment Moved(Mover m)
        {
            if (_x == null) return this; var a = (Alignment)MemberwiseClone(); a.Origin = m.At(Origin); a.Heading = MathF.IEEERemainder(Heading + m.Turn, 2f * MathF.PI); return a;
        }
    }

    public sealed partial class StationSpec
    {
        internal StationSpec Moved(Mover m)
        {
            var s = (StationSpec)MemberwiseClone(); s.Track = m.Of(Track); if (Links != null) s.Links = StationShape.Moved(Links, m); return s;
        }
    }

    public sealed partial class Cross
    {
        /// <summary>For the upper station, which is a copy already.</summary>
        internal Cross Moved(Mover m, StationShape upper)
        {
            var c = (Cross)MemberwiseClone(); StationShape low = Lower.Moved(m);
            c.Kept = new Record { Lower = low, Door = Kept.Door, Mid = Kept.Mid, Wrap = Kept.Wrap, Far = Kept.Far, Ending = Kept.Ending, Lobby = Kept.Lobby, Clear = Kept.Clear, Down = Kept.Down, Rear = Kept.Rear }; c.Kept.Stairs.AddRange(Kept.Stairs); c.Kept.Without.AddRange(Kept.Without); c.Kept.Gates.AddRange(Kept.Gates); c.Kept.Bridges.AddRange(Kept.Bridges);
            c._upper = upper; c._up = m.Of(_up); c._low = m.Of(_low); c._above = new Survey(upper.Line); c._under = new Survey(low.Line); low.Spec.Under = c; return c;
        }
    }

    public sealed partial class StationShape
    {
        public sealed partial class Section
        {
            internal Section Moved(Mover m) { var s = (Section)MemberwiseClone(); s.Line = m.Of(Line); s.Spec = Spec.Moved(m); return s; }
        }

        string _place;
        /// <summary>Is this a copy at another place than the one the station was made for?</summary>
        public bool IsMoved => _place != null;
        /// <summary>The name, and for a copy at another place that place, too: for what is remembered of stations as they stand on the map.</summary>
        public string Key => _place == null ? Name : Name + _place;

        internal static IReadOnlyList<Vector3[]> Moved(IReadOnlyList<Vector3[]> ways, Mover m) { var r = new List<Vector3[]>(); foreach (Vector3[] w in ways) r.Add(m.At(w)); return r; }

        /// <summary>The station after it was moved: what was at "from" is at "to" then, and all of it is turned round that by so much (radians, positive to the right).</summary>
        public StationShape Moved(Vector3 from, Vector3 to, float turn) => Moved(new Mover(from, to, turn));

        internal StationShape Moved(Mover m)
        {
            var s = (StationShape)MemberwiseClone(); s.Line = m.Of(Line); s.Track = m.At(Track); if (Links != null) s.Links = Moved(Links, m); if (Passages != null) s.Passages = Moved(Passages, m);
            s.Sections = new List<Section>(); foreach (Section o in Sections) s.Sections.Add(o.Moved(m));
            if (Cross != null) { s.Cross = Cross.Moved(m, s); s.Spec.Cross = s.Cross; }
            s._place = string.Format(CultureInfo.InvariantCulture, " at {0:0.00} {1:0.00} {2:0.00} {3:0.0000}", s.Line.Origin.X, s.Line.Origin.Y, s.Line.Origin.Z, s.Line.Heading); return s;
        }
    }
}
