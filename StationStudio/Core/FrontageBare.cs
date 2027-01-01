using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class Walkways
    {
        /// <summary>
        /// Of the strips beside the station only what is before an entrance: as far as a square reaches along the strip, over its whole
        /// depth. What people walk on between there and a door farther off belongs to it, and what is before a lift. So the way from a door to the street is paved as ever (see ToStreets), and the rest of the ground is left alone.
        /// What lies before the end of the tracks (Facing.End) is no wider than the building there and stays.
        /// </summary>
        public void OnlyEntrances(List<Vector3[]> strips, List<Facing> facing)
        {
            var kept = new List<Vector3[]>(); var sides = new List<Facing>(); List<Vector3> outdoors = Outdoors();
            for (int k = 0; k < strips.Count; k++)
            {
                Vector3[] strip = strips[k];
                if (facing[k] == Facing.End) { kept.Add(strip); sides.Add(Facing.End); continue; }
                int rows = strip.Length / 2; var walked = new List<Vector3>();
                // only what is near the strip, as most of its rows have nothing before them
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                foreach (Vector3 p in strip) { x0 = MathF.Min(x0, p.X); x1 = MathF.Max(x1, p.X); y0 = MathF.Min(y0, p.Z); y1 = MathF.Max(y1, p.Z); }
                bool Near(Vector3[] area) { bool l = true, m = true, n = true, o = true; foreach (Vector3 p in area) { l &= p.X < x0 - 1f; m &= p.X > x1 + 1f; n &= p.Z < y0 - 1f; o &= p.Z > y1 + 1f; } return !(l || m || n || o); }
                List<Vector3[]> squares = Squares.FindAll(Near), lifts = Lifts.FindAll(Near);
                foreach (Vector3 p in outdoors) if (p.X > x0 && p.X < x1 && p.Z > y0 && p.Z < y1 && Passage.Inside(strip, p)) walked.Add(p);
                // (a strip that only touches a square lies between its gates and the platform)
                // the row at a place between two rows, 0 to rows - 1
                (Vector3 A, Vector3 B) Row(float at)
                {
                    int i = Math.Clamp((int)at, 0, rows - 2); float t = at - i;
                    return (Vector3.Lerp(strip[i], strip[i + 1], t), Vector3.Lerp(strip[strip.Length - 1 - i], strip[strip.Length - 2 - i], t));
                }
                bool Before(float at)
                {
                    var (a, b) = Row(at); int n = Math.Max(4, (int)MathF.Ceiling(Vector3.Distance(a, b) / 0.4f));
                    for (int j = 0; j <= n; j++) { Vector3 p = Vector3.Lerp(a, b, (float)j / n); foreach (Vector3[] square in squares) if (Passage.Inside(square, p, 0.35f)) return true; foreach (Vector3[] lift in lifts) if (Passage.Inside(lift, p)) return true; foreach (Vector3 q in walked) if (Passage.Flat(q - p) < 1.6f) return true; }
                    return false;
                }
                float Edge(float off, float on) { for (int n = 0; n < 12; n++) { float m = (off + on) / 2f; if (Before(m)) on = m; else off = m; } return on; }

                // rows are up to 4 m apart in most strips but may be much more: look every metre or so
                float last = rows - 1, longest = 0.1f; for (int i = 0; i + 1 < rows; i++) longest = MathF.Max(longest, Vector3.Distance(strip[i], strip[i + 1]));
                float step = 1f / MathF.Ceiling(longest / 1.5f), from = -1f, before = 0f; int steps = (int)MathF.Round(last / step);
                for (int i = 0; i <= steps; i++)
                {
                    float at = MathF.Min(last, i * step); bool on = Before(at);
                    if (on && from < 0f) from = i == 0 ? 0f : Edge(before, at);
                    if (from >= 0f && (!on || i == steps)) { Keep(from, on ? at : Edge(at, before)); from = -1f; }
                    before = at;
                }

                void Keep(float a, float b)
                {
                    if (b - a < 0.01f) return;
                    // closer together than in a whole strip: OnLevel leaves out what is only one piece long, and here there are few
                    var places = new List<float> { a }; float half = longest > 2.5f ? 0.5f : 1f; for (float i = MathF.Floor(a / half) * half + half; i < b - 0.05f; i += half) if (i > a + 0.05f) places.Add(i); places.Add(b);
                    var part = new Vector3[2 * places.Count];
                    for (int i = 0; i < places.Count; i++) (part[i], part[part.Length - 1 - i]) = Row(places[i]);
                    kept.Add(part); sides.Add(facing[k]);
                }
            }
            strips.Clear(); strips.AddRange(kept); facing.Clear(); facing.AddRange(sides);
        }

        /// <summary>Places a metre apart on all ways that are about as high as a square. Those in a building are among them.</summary>
        public List<Vector3> Outdoors()
        {
            var r = new List<Vector3>();
            foreach (Way q in Ways)
            {
                int n = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(q.A, q.D)));
                for (int i = 0; i <= n; i++)
                {
                    float t = (float)i / n, u = 1f - t; Vector3 p = u * u * u * q.A + 3f * u * u * t * q.B + 3f * u * t * t * q.C + t * t * t * q.D;
                    foreach (Vector3[] square in Squares) if (MathF.Abs(p.Y - square[0].Y) < 0.4f || MathF.Abs(p.Y - square[2].Y) < 0.4f) { r.Add(p); break; }
                }
            }
            return r;
        }
    }
}
