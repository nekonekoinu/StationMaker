using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class Walkways
    {
        /// <summary>A strip of grass this wide or narrower between the paving and a street is paved as well: behind the station, and beside a road that runs under it.</summary>
        public const float FarGap = 6f, NearGap = 9f;
        const float Tuck = 0.3f;        // under the edge of the pavement, which is drawn over the ground

        /// <summary>Which half of a strip's points is at the station: the first (Right), the second (Left); End: the square before the end of the tracks. Over: a road runs under the station, inside the strips.</summary>
        public enum Facing { Right, Left, RightOver, LeftOver, End }

        /// <summary>
        /// A part of the frontage (as from OnLevel, on the map) with its edges moved to the streets beside it. "toStreet": metres from a place to
        /// the edge of the nearest street, not positive on it. "free": nothing stands there. A row without
        /// a street near by stays as it is, and so does one with a step or a slope before the street.
        /// </summary>
        public static Vector3[] ToStreets(Vector3[] part, Facing facing, Func<Vector3, float> toStreet, Func<Vector3, float> ground, Func<Vector3, bool> free)
        {
            if (facing == Facing.End)
            {
                // its points go around the square: rows from the station to the street instead
                if (part.Length != 4) return part;
                int parts = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(part[0], part[3]) / 4f));
                var turned = new Vector3[2 * parts + 2];
                for (int i = 0; i <= parts; i++) { float t = (float)i / parts; turned[i] = Vector3.Lerp(part[3], part[0], t); turned[turned.Length - 1 - i] = Vector3.Lerp(part[2], part[1], t); }
                part = turned;
            }
            bool left = facing == Facing.Left || facing == Facing.LeftOver, over = facing == Facing.LeftOver || facing == Facing.RightOver;
            int rows = part.Length / 2; var r = (Vector3[])part.Clone();
            for (int i = 0; i < rows; i++)
            {
                int near = left ? part.Length - 1 - i : i, far = part.Length - 1 - near;
                Vector3 across = part[far] - part[near]; across.Y = 0f;
                if (across.LengthSquared() < 0.01f) continue;
                across = Vector3.Normalize(across);
                r[far] = Moved(part[far], across, FarGap);
                if (over) r[near] = Moved(part[near], -across, NearGap);
            }
            return r;

            Vector3 Moved(Vector3 from, Vector3 way, float most)
            {
                float s = 0f, d = toStreet(from);
                if (d <= 0f) return from;       // it is there already
                // the edge is never nearer than d: so many metres can be gone at once
                for (int n = 0; n < 40 && d > 0.02f; n++) { s += MathF.Max(d, 0.05f); if (s > most) return from; d = toStreet(from + way * s); }
                if (d > 0.02f) return from;
                float before = ground(from);
                int steps = Math.Max(1, (int)MathF.Ceiling(s / 1.5f));
                for (int k = 1; k <= steps; k++)
                {
                    Vector3 p = from + way * (s * k / steps); float here = ground(p);
                    if (MathF.Abs(here - before) > MathF.Max(0.25f, Steep * s / steps) || !free(p)) return from;
                    before = here;
                }
                return from + way * (s + Tuck);
            }
        }
    }
}
