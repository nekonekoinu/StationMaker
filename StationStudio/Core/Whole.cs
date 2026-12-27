using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A station made elsewhere for straight track, all in one piece, laid along tracks that bend. Its own frame has the track along
    /// one of its axes at some height; Seat turns it into that of our stations (z along the track, y = 0 on the track).
    /// </summary>
    public static class Whole
    {
        public struct Point { public Vector3 P, N; public Vector4 T; public Vector2 UV; }

        /// <summary>One material of a model.</summary>
        public sealed class Body { public readonly List<Point> V = new List<Point>(); public readonly List<int> I = new List<int>(); }

        /// <summary>Where the track is in the model: so many quarter turns from z, that high, so far beside the middle.</summary>
        public readonly struct Seat
        {
            public readonly int Quarters; public readonly float Height, Beside, Along;
            public Seat(int quarters, float height, float beside, float along) { Quarters = (quarters % 4 + 4) % 4; Height = height; Beside = beside; Along = along; }
            public Vector3 Turn(Vector3 v) => Quarters == 0 ? v : Quarters == 1 ? new Vector3(-v.Z, v.Y, v.X) : Quarters == 2 ? new Vector3(-v.X, v.Y, -v.Z) : new Vector3(v.Z, v.Y, -v.X);
            public Vector3 Place(Vector3 p) { p = Turn(p); return new Vector3(p.X - Beside, p.Y - Height, p.Z - Along); }
        }

        /// <summary>Cuts the long triangles every so many metres along the track and lays all of it along the line. Points that need no cutting stay shared.</summary>
        public static Body Bend(Body b, Seat seat, Alignment a, float step, Func<Vector3, Vector3> fit = null)
        {
            var r = new Body(); var place = new List<Point>(b.V.Count);
            foreach (Point p in b.V) { Point q = p; q.P = seat.Place(p.P); q.N = seat.Turn(p.N); Vector3 t = seat.Turn(new Vector3(p.T.X, p.T.Y, p.T.Z)); q.T = new Vector4(t, p.T.W); place.Add(q); }
            if (a.Straight) step = float.MaxValue;
            var cuts = new Dictionary<(int, int, int), int>(); var poly = new List<int>(12); var below = new List<int>(12); var above = new List<int>(12);
            int Between(int i, int j, int plane)
            {
                if (i > j) (i, j) = (j, i); if (cuts.TryGetValue((i, j, plane), out int k)) return k;
                Point u = place[i], v = place[j]; float z = plane * step, f = (z - u.P.Z) / (v.P.Z - u.P.Z);
                var c = new Point { P = Vector3.Lerp(u.P, v.P, f), N = Vector3.Lerp(u.N, v.N, f), T = new Vector4(Vector3.Lerp(new Vector3(u.T.X, u.T.Y, u.T.Z), new Vector3(v.T.X, v.T.Y, v.T.Z), f), u.T.W), UV = Vector2.Lerp(u.UV, v.UV, f) };
                c.P.Z = z; if (c.N.LengthSquared() > 1e-8f) c.N = Vector3.Normalize(c.N); else c.N = u.N; place.Add(c); return cuts[(i, j, plane)] = place.Count - 1;
            }
            void Fan(List<int> p) { for (int i = 1; i + 1 < p.Count; i++) if (p[0] != p[i] && p[i] != p[i + 1] && p[0] != p[i + 1]) { r.I.Add(p[0]); r.I.Add(p[i]); r.I.Add(p[i + 1]); } }
            for (int t = 0; t + 2 < b.I.Count; t += 3)
            {
                poly.Clear(); poly.Add(b.I[t]); poly.Add(b.I[t + 1]); poly.Add(b.I[t + 2]);
                float lo = MathF.Min(place[poly[0]].P.Z, MathF.Min(place[poly[1]].P.Z, place[poly[2]].P.Z)), hi = MathF.Max(place[poly[0]].P.Z, MathF.Max(place[poly[1]].P.Z, place[poly[2]].P.Z));
                // small ones that only just reach over a cut stay whole
                if (hi - lo > step * 0.5f)
                    for (int k = (int)MathF.Floor(lo / step) + 1; k * step < hi - 0.01f && poly.Count >= 3; k++)
                    {
                        float z = k * step; if (z < lo + 0.01f) continue; below.Clear(); above.Clear();
                        for (int i = 0; i < poly.Count; i++)
                        {
                            int u = poly[i], v = poly[(i + 1) % poly.Count]; float zu = place[u].P.Z - z, zv = place[v].P.Z - z;
                            if (zu <= 0f) below.Add(u); if (zu >= 0f) above.Add(u); if (zu * zv < 0f) { int c = Between(u, v, k); below.Add(c); above.Add(c); }
                        }
                        Fan(below); (poly, above) = (above, poly);
                    }
                Fan(poly);
            }
            foreach (Point p in place)
            {
                Point q = p; q.P = a.Map(fit == null ? p.P : fit(p.P)); q.N = a.MapNormal(p.N, p.P.Z); Vector3 d = Along(a, new Vector3(p.T.X, p.T.Y, p.T.Z), p.P.Z);
                d -= q.N * Vector3.Dot(d, q.N); q.T = d.LengthSquared() > 1e-8f ? new Vector4(Vector3.Normalize(d), p.T.W) : p.T; r.V.Add(q);
            }
            return r;
        }

        /// <summary>A direction in the frame of the station, on the track that bends.</summary>
        public static Vector3 Along(Alignment a, Vector3 d, float z) => (a.Plain(new Vector3(0f, 0f, z) + d * 0.1f) - a.Plain(new Vector3(0f, 0f, z))) * 10f;
    }
}
