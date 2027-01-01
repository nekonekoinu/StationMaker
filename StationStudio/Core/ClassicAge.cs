using System;
using System.Collections.Generic;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>
    /// What the years did to the stone and iron under a classic station: soot under what stands out over a wall, damp at its foot, rust that ran
    /// down from the rivets. The walls of the house have the same from ClassicKit.Wall; this is for faces of any outline, flat or round.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>A corner of a face of stone. U: metres along the face, so that the joints of round and of slanting stone fit too.</summary>
        readonly struct Edge3
        {
            public readonly Vector3 P, N; public readonly float U;
            public Edge3(Vector3 p, Vector3 n, float u) { P = p; N = n; U = u; }
            public static Edge3 Mix(Edge3 a, Edge3 b, float t) => new Edge3(Vector3.Lerp(a.P, b.P, t), Vector3.Lerp(a.N, b.N, t), a.U + (b.U - a.U) * t);
        }

        /// <summary>Which part of the picture a length of wall begins with, in whole stones: two piers side by side do not get the same stains.</summary>
        static float Shift(float along, int k = 0) { uint h = unchecked((uint)(int)MathF.Round(along * 4f) * 2654435761u + (uint)(k * 40503)); h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return h % 4u * 0.25f; }

        /// <summary>
        /// A face of old stone with its corners in order, seen from one side and not hollow. foot: from where the ground splashes it; eaves: under
        /// what it ends; either may be not a number. Both keep to the courses, which are counted from the height of the rails as those of Block are.
        /// size: how much smaller the stones are than usual; origin: the height their courses are counted from.
        /// </summary>
        static void Aged(MeshBuilder b, float foot, float eaves, float shift, float size, float origin, params Edge3[] face)
        {
            float course = A.Course / size, five = course * 5f, low = float.MaxValue, high = float.MinValue; foreach (Edge3 e in face) { low = MathF.Min(low, e.P.Y); high = MathF.Max(high, e.P.Y); } if (high - low < 0.002f) return;
            int Row(float y, bool up) => (int)(up ? MathF.Ceiling((y - origin) / course - 0.02f) : MathF.Floor((y - origin) / course + 0.02f)); static bool Even(int row) => ((row % 5) + 5) % 5 % 2 == 0;
            bool wet = !float.IsNaN(foot), black = !float.IsNaN(eaves); int f = wet ? Row(foot, false) : 0, e0 = black ? Row(eaves, true) - 5 : 0; if (wet && black) e0 = Math.Max(e0, f + 2);      // a low wall keeps both, each with less of it
            float wetFrom = origin + f * course, wetTo = wet ? black ? MathF.Min(wetFrom + five, origin + e0 * course) : wetFrom + five : 0f, blackFrom = origin + e0 * course;
            // the joints of the lowest course of a band lie over the middle of the stones below it
            float aside = Even(e0 - 1) ? 0.125f : 0f, asideWet = Even(f - 1) ? 0.125f : 0f;
            void Cut(float from, float to, A.Band? band, float start, float off)
            {
                if (MathF.Min(to, high) - MathF.Max(from, low) < 0.002f) return; var cut = new List<Edge3>(face); if (from > low) cut = Clip(cut, from, true); if (to < high) cut = Clip(cut, to, false); if (cut.Count < 3) return;
                Vector2 T(Edge3 v) => band is A.Band w ? A.In(w, v.U * size / w.Wide + off + shift, Math.Clamp((v.P.Y - start) * size / w.High, 0f, 1f)) : new Vector2(v.U * size, (v.P.Y - origin) * size); Mat m = band == null ? A.Block : A.Art;
                for (int i = 1; i + 1 < cut.Count; i += 2) { Edge3 p = cut[0], q = cut[i], r = cut[i + 1], s = i + 2 < cut.Count ? cut[i + 2] : p; if (i + 2 < cut.Count) b.Quad(p.P, q.P, r.P, s.P, p.N, q.N, r.N, s.N, T(p), T(q), T(r), T(s), m); else b.Tri(p.P, q.P, r.P, p.N, q.N, r.N, T(p), T(q), T(r), m); }
            }
            float end = black ? blackFrom : float.MaxValue; if (wet) { Cut(float.MinValue, wetFrom, null, 0f, 0f); Cut(wetFrom, wetTo, A.Foot, wetFrom, asideWet); Cut(wetTo, end, null, 0f, 0f); } else Cut(float.MinValue, end, null, 0f, 0f);
            if (black) Cut(blackFrom, float.MaxValue, A.Eaves, blackFrom, aside);
        }

        /// <summary>What of an outline is above y, or below it.</summary>
        static List<Edge3> Clip(List<Edge3> face, float y, bool above)
        {
            var r = new List<Edge3>(face.Count + 1); bool In(Edge3 e) => above ? e.P.Y >= y : e.P.Y <= y;
            for (int i = 0; i < face.Count; i++) { Edge3 a = face[i], c = face[(i + 1) % face.Count]; bool p = In(a), q = In(c); if (p) r.Add(a); if (p != q) { float d = c.P.Y - a.P.Y; if (MathF.Abs(d) > 1e-5f) r.Add(Edge3.Mix(a, c, (y - a.P.Y) / d)); } }
            return r;
        }

        /// <summary>The same for a flat face that looks along x or z.</summary>
        static void Aged(MeshBuilder b, Vector3 n, float foot, float eaves, float shift, Vector3 p, Vector3 q, Vector3 r, Vector3 s)
        {
            Edge3 E(Vector3 v) => new Edge3(v, n, MathF.Abs(n.X) > MathF.Abs(n.Z) ? v.Z : v.X); Aged(b, foot, eaves, shift, 1f, 0f, E(p), E(q), E(r), E(s));
        }

        /// <summary>The upright sides of a block of old stone; top: what closes it, if that is seen.</summary>
        static void AgedBox(MeshBuilder b, float x0, float x1, float y0, float y1, float z0, float z1, float foot, float eaves, float shift, MeshBuilder.Skip skip = MeshBuilder.Skip.None, bool top = true)
        {
            bool No(MeshBuilder.Skip s) => (skip & s) != 0;
            if (!No(MeshBuilder.Skip.NegZ)) Aged(b, -Vector3.UnitZ, foot, eaves, shift, P(x0, y0, z0), P(x1, y0, z0), P(x1, y1, z0), P(x0, y1, z0)); if (!No(MeshBuilder.Skip.PosZ)) Aged(b, Vector3.UnitZ, foot, eaves, shift + 0.5f, P(x0, y0, z1), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1));
            if (!No(MeshBuilder.Skip.NegX)) Aged(b, -Vector3.UnitX, foot, eaves, shift + 0.25f, P(x0, y0, z0), P(x0, y0, z1), P(x0, y1, z1), P(x0, y1, z0)); if (!No(MeshBuilder.Skip.PosX)) Aged(b, Vector3.UnitX, foot, eaves, shift + 0.75f, P(x1, y0, z0), P(x1, y0, z1), P(x1, y1, z1), P(x1, y1, z0));
            if (top) b.Quad(P(x0, y1, z0), P(x1, y1, z0), P(x1, y1, z1), P(x0, y1, z1), Vector3.UnitY, A.Block);
        }

        /// <summary>A round shaft of old stone, a little thinner at its top. Its picture goes round one half and comes back on the other, so that it has no edge.</summary>
        static void AgedShaft(MeshBuilder b, float x, float z, float y0, float y1, float r0, float r1, int seg, float foot, float eaves, float shift)
        {
            seg = Math.Max(4, seg / 2 * 2); int half = seg / 2; float way = MathF.PI * r0; int stones = Math.Max(1, (int)MathF.Round(way / 1.2f)); float size = stones * A.Length / way, lean = (r0 - r1) / (y1 - y0);
            Edge3 At(int i, float y, float r) { float t = 2f * MathF.PI * i / seg; var d = P(MathF.Sin(t), 0f, MathF.Cos(t)); int k = i <= half ? i : seg - i; return new Edge3(P(x, y, z) + d * r, Vector3.Normalize(d + P(0f, lean, 0f)), way * k / half); }
            for (int i = 0; i < seg; i++) Aged(b, foot, eaves, shift, size, y0, At(i, y0, r0), At(i + 1, y0, r0), At(i + 1, y1, r1), At(i, y1, r1));
        }

        /// <summary>A plate of iron with the rust that ran down it, p-q along its lower edge: the field between the rows of rivets, drawn out to the height of the plate.</summary>
        static void Rusty(MeshBuilder b, Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 n, float from)
        {
            float u0 = Shift(from, 7) + from * 0.37f, u1 = u0 + (q - p).Length() / A.Plate.Wide; b.Quad(p, q, r, s, n, n, n, n, A.In(A.Plate, u0, 0.34f), A.In(A.Plate, u1, 0.34f), A.In(A.Plate, u1, 0.66f), A.In(A.Plate, u0, 0.66f), A.Art);
        }
    }
}
