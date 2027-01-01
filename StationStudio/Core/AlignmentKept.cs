using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    // The tables of a line take a while, and while a station is looked at the same track is asked for again and again, from the same places or from others.
    // What was worked out last is used again; nothing of it is ever changed once it is here, and stations are built beside each other: under a lock.
    public sealed partial class Alignment
    {
        /// <summary>A place every 10 cm along the curves: the same wherever the middle is.</summary>
        sealed class Sampled { public ulong Key; public Vector3[] Of; public double Long; public bool Done; public readonly List<double> S = new List<double>(); public readonly List<Vector3> P = new List<Vector3>(); public readonly List<float> A = new List<float>(), G = new List<float>(); }

        const int MostSampled = 6, MostKept = 48;
        static readonly LinkedList<Sampled> s_Sampled = new LinkedList<Sampled>();
        static readonly LinkedList<(Alignment Line, Vector3[] Of, ulong Key, float Middle)> s_Kept = new LinkedList<(Alignment, Vector3[], ulong, float)>();

        /// <summary>The same number for the same line; another one may have it, too: ask Same.</summary>
        public int Mark => _x == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_x);
        /// <summary>Does it lead everything to the same places as the other one?</summary>
        public bool Same(Alignment o) => ReferenceEquals(this, o) || _x != null && ReferenceEquals(_x, o._x) && ReferenceEquals(_plan, o._plan) && Same(_start, o._start) && Same(Length, o.Length) && Same(Heading, o.Heading) && Same(Origin.X, o.Origin.X) && Same(Origin.Y, o.Origin.Y) && Same(Origin.Z, o.Origin.Z);

        static ulong KeyOf(IReadOnlyList<Vector3> p)
        {
            ulong h = 14695981039346656037UL; unchecked { for (int i = 0; i < p.Count; i++) { Vector3 v = p[i]; h = (h ^ (uint)BitConverter.SingleToInt32Bits(v.X)) * 1099511628211UL; h = (h ^ (uint)BitConverter.SingleToInt32Bits(v.Y)) * 1099511628211UL; h = (h ^ (uint)BitConverter.SingleToInt32Bits(v.Z)) * 1099511628211UL; } } return h;
        }

        static bool Same(Vector3[] a, IReadOnlyList<Vector3> b) { if (a.Length != b.Count) return false; for (int i = 0; i < a.Length; i++) { Vector3 v = b[i]; if (!Same(a[i].X, v.X) || !Same(a[i].Y, v.Y) || !Same(a[i].Z, v.Z)) return false; } return true; }
        /// <summary>To the bit: minus zero turns the other way than zero.</summary>
        static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
        static Vector3[] Copy(IReadOnlyList<Vector3> p) { var r = new Vector3[p.Count]; for (int i = 0; i < r.Length; i++) r[i] = p[i]; return r; }

        static Alignment Known(IReadOnlyList<Vector3> of, ulong key, float middle)
        {
            lock (s_Kept)
                for (var n = s_Kept.First; n != null; n = n.Next)
                    if (n.Value.Key == key && Same(n.Value.Middle, middle) && Same(n.Value.Of, of)) { s_Kept.Remove(n); s_Kept.AddFirst(n); return n.Value.Line; }
            return null;
        }

        static Sampled SamplesOf(IReadOnlyList<Vector3> of, ulong key)
        {
            lock (s_Sampled)
                for (var n = s_Sampled.First; n != null; n = n.Next)
                    if (n.Value.Key == key && Same(n.Value.Of, of)) { s_Sampled.Remove(n); s_Sampled.AddFirst(n); return n.Value; }
            return new Sampled { Key = key, Of = Copy(of) };
        }

        static void Keep(Sampled s) { lock (s_Sampled) { s_Sampled.AddFirst(s); if (s_Sampled.Count > MostSampled) s_Sampled.RemoveLast(); } }

        /// <summary>A copy is kept: the line itself may be moved together with its station.</summary>
        static void Keep(Alignment a, IReadOnlyList<Vector3> of, ulong key, float middle)
        {
            var line = (Alignment)a.MemberwiseClone(); lock (s_Kept) { s_Kept.AddFirst((line, Copy(of), key, middle)); if (s_Kept.Count > MostKept) s_Kept.RemoveLast(); }
        }
    }
}
