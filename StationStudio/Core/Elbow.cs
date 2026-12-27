using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// How much room people have beside the lines they walk on. The game spreads them over the whole width of a lane, up to half of it to
    /// either side of its middle; on a stair behind glass they came through the pane (0.40.3). Only the width of a lane follows from this,
    /// never where it is, so stations in a save stay as they are.
    /// </summary>
    public static class Elbow
    {
        const float Most = 1.6f, Low = 0.5f, High = 1.7f, Piece = 0.5f, Cell = 1f;
        /// <summary>A rail in the middle of a stair is right on the line; people pass on either side of it.</summary>
        const float Rail = 0.16f;

        struct Chord { public Vector2 At, Along; public float Length, Y, Slope; public int Way; }

        /// <summary>For each way: 1, 2 or 3 m, as wide as the game has lanes for people.</summary>
        public static int[] Widths(Mesh m, Walkways w) => Array.ConvertAll(Rooms(m, w), r => r >= 1.45f ? 3 : r >= 0.95f ? 2 : 1);

        /// <summary>For each way: from its line to the nearest thing on either side between hip and head, no more than 1.6 m.</summary>
        public static float[] Rooms(Mesh m, Walkways w)
        {
            var room = new float[w.Ways.Count]; Array.Fill(room, Most); var chords = new List<Chord>(); var cells = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < w.Ways.Count; i++)
            {
                Walkways.Way p = w.Ways[i]; int n = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(p.A, p.D) / Piece)); Vector3 a = w.ToModel(p.A);
                for (int k = 1; k <= n; k++)
                {
                    float t = k / (float)n, u = 1f - t; Vector3 c = w.ToModel(p.A * (u * u * u) + p.B * (3f * u * u * t) + p.C * (3f * u * t * t) + p.D * (t * t * t)); var d = new Vector2(c.X - a.X, c.Z - a.Z); float l = d.Length();
                    if (l > 0.01f)
                    {
                        chords.Add(new Chord { At = new Vector2(a.X, a.Z), Along = d / l, Length = l, Y = a.Y, Slope = (c.Y - a.Y) / l, Way = i });
                        for (int x = Of(MathF.Min(a.X, c.X) - Most); x <= Of(MathF.Max(a.X, c.X) + Most); x++) for (int z = Of(MathF.Min(a.Z, c.Z) - Most); z <= Of(MathF.Max(a.Z, c.Z) + Most); z++)
                            { if (!cells.TryGetValue((x, z), out var list)) cells[(x, z)] = list = new List<int>(); list.Add(chords.Count - 1); }
                    }
                    a = c;
                }
            }
            var seen = new int[chords.Count]; var shape = new Vector3[8]; var next = new Vector3[8];
            for (int k = 0; k < m.Triangles; k++)
            {
                Vector3 a = m.V[k * 3].P, b = m.V[k * 3 + 1].P, c = m.V[k * 3 + 2].P; float y0 = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), y1 = MathF.Max(a.Y, MathF.Max(b.Y, c.Y)), high = y1 - y0;
                if (high < 0.004f && MathF.Abs(Vector3.Cross(b - a, c - a).Y) > 0.05f) continue;        // floors
                int x1 = Of(MathF.Max(a.X, MathF.Max(b.X, c.X))), z0 = Of(MathF.Min(a.Z, MathF.Min(b.Z, c.Z))), z1 = Of(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)));
                for (int x = Of(MathF.Min(a.X, MathF.Min(b.X, c.X))); x <= x1; x++) for (int z = z0; z <= z1; z++)
                {
                    if (!cells.TryGetValue((x, z), out var list)) continue;
                    foreach (int i in list)
                    {
                        if (seen[i] == k + 1) continue; seen[i] = k + 1; Chord q = chords[i]; float fall = MathF.Abs(q.Slope) * q.Length; if (y1 < q.Y + Low - fall || y0 > q.Y + High + fall) continue;
                        // as seen from the chord: along it, over it, beside it
                        Vector3 In(Vector3 p) { var d = new Vector2(p.X, p.Z) - q.At; float s = Vector2.Dot(d, q.Along); return new Vector3(s, p.Y - q.Y - q.Slope * s, d.X * q.Along.Y - d.Y * q.Along.X); }
                        shape[0] = In(a); shape[1] = In(b); shape[2] = In(c); int n = 3;
                        n = Cut(shape, n, next, 0, q.Length); n = Cut(next, n, shape, 1, q.Length); n = Cut(shape, n, next, 2, 0f); n = Cut(next, n, shape, 3, 0f); if (n == 0) continue;
                        float lo = float.MaxValue, hi = float.MinValue; for (int j = 0; j < n; j++) { lo = MathF.Min(lo, shape[j].Z); hi = MathF.Max(hi, shape[j].Z); }
                        if (lo > -Rail && hi < Rail) continue; float near = lo > 0f ? lo : hi < 0f ? -hi : 0f; if (near < room[q.Way]) room[q.Way] = near;
                    }
                }
            }
            return room;
        }

        static int Of(float v) => (int)MathF.Floor(v / Cell);

        /// <summary>How far a point is inside of one side of the space beside a chord: its beginning, its end, the hip, the head.
        /// Not a function that is handed over: those were nine tenths of all the memory a station took to make, eight million pieces, and
        /// in the game every piece has to wait for the other threads (up to 0.70.3: 23 stations took as long side by side as one after the other).</summary>
        static float Inside(Vector3 v, int side, float length) => side == 0 ? v.X : side == 1 ? length - v.X : side == 2 ? v.Y - Low : High - v.Y;

        /// <summary>What of a convex shape lies inside of this side.</summary>
        static int Cut(Vector3[] from, int n, Vector3[] to, int side, float length)
        {
            int r = 0; for (int i = 0; i < n; i++)
            {
                Vector3 p = from[i], q = from[(i + 1) % n]; float a = Inside(p, side, length), b = Inside(q, side, length); if (a >= 0f) to[r++] = p; if (a >= 0f != b >= 0f && r < to.Length) to[r++] = Vector3.Lerp(p, q, a / (a - b));
            }
            return r;
        }
    }
}
