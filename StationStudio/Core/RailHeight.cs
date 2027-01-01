using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Where two tracks meet on a slope that changes there, the game takes the edge off the bend: the rails lie higher or lower at the node than the line of
    /// the nets does, by a third of a metre and more, and come back to it over the next 80 m or so. The longer the tracks are, the more. A survey along the
    /// line of the nets does not find such tracks at its own height; here it is told how high the rails really lie.
    /// </summary>
    public sealed partial class Survey
    {
        /// <summary>Rails farther from the line than this belong to another track; and how much a station leaves alone.</summary>
        public const float MostRise = 2f, Level = 0.05f;
        /// <summary>The most a station whose line stays may be away from its rails before it stands, see Allow.</summary>
        public const float MostAllowed = 1f;

        float[] _rise;      // the rails over the line at every cut, where that is allowed for; else null

        float RiseAt(int cut) => _rise == null ? 0f : _rise[cut];

        /// <summary>How far the rails of the net along the line lie above it, at every cut. Null when there are too few to tell. "own": as for Tracks.</summary>
        public float[] Rails(float own)
        {
            int n = _cuts.Length, none = 0; var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                float[] up = _hits[i].Where(h => h.Id >= 0 && MathF.Abs(h.X) < MathF.Max(2f, own) + 0.5f && MathF.Abs(h.Up) < MostRise).Select(h => h.Up).OrderBy(u => u).ToArray();
                if (up.Length == 0) { r[i] = float.NaN; none++; } else r[i] = (up[(up.Length - 1) / 2] + up[up.Length / 2]) / 2f;
            }
            if (none > 0.1f * n) return null;
            for (int i = 0; i < n; i++)
            {
                if (!float.IsNaN(r[i])) continue;
                int a = i - 1, b = i; while (b < n && float.IsNaN(r[b])) b++;
                r[i] = a < 0 ? r[b] : b == n ? r[a] : r[a] + (r[b] - r[a]) / (b - a);
            }
            return r;
        }

        /// <summary>The same survey once more, to change it.</summary>
        public Survey Again() => new Survey(Line, _lanes) { Extra = Extra, Laid = Laid };

        /// <summary>The same tracks seen from a line that lies on the rails, and that line; null when they lie on this one already.</summary>
        public Survey OnRails(float own, out List<Vector3> curves)
        {
            curves = null; float[] up = Rails(own); if (up == null || up.All(u => MathF.Abs(u) < Level)) return null;
            int n = _cuts.Length; float first = _cuts[0].Z, step = _cuts[1].Z - first; var y = new float[n]; for (int i = 0; i < n; i++) y[i] = _cuts[i].P.Y + up[i];
            float Slope(int i) => (y[Math.Min(n - 1, i + 1)] - y[Math.Max(0, i - 1)]) / (Math.Min(n - 1, i + 1) - Math.Max(0, i - 1));
            float High(float z)
            {
                float f = (z - first) / step; if (f <= 0f) return y[0] + Slope(0) * f; if (f >= n - 1) return y[n - 1] + Slope(n - 1) * (f - n + 1);
                int i = Math.Min((int)f, n - 2); float t = f - i, u = 1f - t; return y[i] * (1f + 2f * t) * u * u + Slope(i) * t * u * u + y[i + 1] * (1f + 2f * u) * t * t - Slope(i + 1) * u * t * t;
            }
            curves = StationShape.Beside(Line, 0f, -Line.Length / 2f, Line.Length / 2f); float from = Line.Z0, piece = Line.Length / (curves.Count / 4);
            for (int c = 0; c < curves.Count; c += 4)
            {
                float a = from + piece * (c / 4), b = a + piece, ya = High(a), yb = High(b); const float d = 0.25f;
                float sa = (High(a + d) - High(a - d)) / (2f * d) * piece / 3f, sb = (High(b + d) - High(b - d)) / (2f * d) * piece / 3f;
                float[] at = { ya, ya + sa, yb - sb, yb }; for (int k = 0; k < 4; k++) { Vector3 p = curves[c + k]; p.Y = at[k]; curves[c + k] = p; }
            }
            return new Survey(new Alignment(curves), _lanes) { Extra = Extra, Laid = Laid };
        }

        /// <summary>
        /// The line stays where it is, but its tracks are looked for where their rails are. For tracks that are given a node at the ends of the station: they
        /// are shorter then, and the rails lie nearly on the line again. False when they are too far from it, or on it already.
        /// </summary>
        public bool Allow(float own)
        {
            float[] up = Rails(own); if (up == null || up.All(u => MathF.Abs(u) < Level) || up.Any(u => MathF.Abs(u) > MostAllowed)) return false;
            _rise = up; return true;
        }

        /// <summary>For another line along these tracks.</summary>
        float[] RiseFor(Survey other)
        {
            if (_rise == null) return null; float first = _cuts[0].Z, step = _cuts[1].Z - first; int n = _cuts.Length;
            return other._cuts.Select(c => { float f = Math.Clamp((c.Z - other.Line.Mid + Line.Mid - first) / step, 0f, n - 1); int i = Math.Min((int)f, n - 2); return _rise[i] + (_rise[i + 1] - _rise[i]) * (f - i); }).ToArray();
        }
    }
}
