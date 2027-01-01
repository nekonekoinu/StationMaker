using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>
    /// One roof over everything and a footbridge. The arched roof of a modern station is as high as the bridge: it ends before the stairs and
    /// begins again beyond the bridge, with glass in the ends. That of a classic station is low. It goes through, the bridge lies over it, and
    /// every stair comes down through an opening with a raised edge and a girder along both sides.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>A length of the roof with platforms under it: between its ends, where it was before it went on to the ends of the platforms, its ribs, and where columns stand in the middle of islands.</summary>
        readonly struct Piece
        {
            public readonly float Z0, Z1, Wall0, Wall1, Every, Post0, Post1; public readonly float[] At;
            /// <param name="cut">The side on which it ends before a footbridge; 0 = none.</param>
            public Piece(StationSpec s, float z0, float z1, float[] at, int cut)
            {
                if (at == null) { float bay = Bays(s, z0, z1, out int bays); at = new float[bays + 1]; for (int i = 0; i <= bays; i++) at[i] = z0 + 1f + i * bay; }
                // unlike the canopies it goes on to the ends of the platforms; everything on them, and the gates, stay where they are
                Wall0 = z0; Wall1 = z1; var ribs = new List<float>(at);
                if (s.From == null && cut >= 0 && z0 < 0f && z0 - s.Z0 > 1.5f) { float end = s.Z0 + 0.5f, first = ribs[0]; foreach (float z in Further(s, first, end + 1f)) ribs.Insert(0, z); z0 = end; }
                if (s.To == null && cut <= 0 && !s.Head && z1 > 0f && s.Z1 - z1 > 1.5f) { float end = s.Z1 - 0.5f, last = ribs[ribs.Count - 1]; foreach (float z in Further(s, last, end - 1f)) ribs.Add(z); z1 = end; }
                Every = at.Length > 1 ? at[1] - at[0] : 8f; // no column before the foot of a stair: the girder there goes from side to side
                int stair = cut > 0 && z1 > 0f ? 1 : cut < 0 && z0 < 0f ? -1 : 0; if (at.Length < 3) stair = 0; Post0 = at[stair < 0 ? 1 : 0] - 0.01f; Post1 = at[at.Length - (stair > 0 ? 2 : 1)] + 0.01f; Z0 = z0; Z1 = z1; At = ribs.ToArray();
            }
            /// <summary>The ribs from the last one under the old roof to the new end: as far apart as the others, but for the openings in the backs of the platforms, see Cross. No column stands there.</summary>
            static List<float> Further(StationSpec s, float from, float to)
            {
                var r = new List<float>(); int g = to < from ? -1 : 1; void Fill(float a, float c) { int k = Math.Max(1, (int)MathF.Round(g * (c - a) / s.Bay)); for (int i = 1; i <= k; i++) r.Add(a + (c - a) * i / k); }
                if (s.Cross != null)
                    foreach (var (near, far) in s.Cross.Gaps(1).Concat(s.Cross.Gaps(-1)).Select(o => g > 0 ? (o.A - 0.5f, o.C + 0.5f) : (o.C + 0.5f, o.A - 0.5f)).OrderBy(o => g * o.Item1))
                    {
                        if (g * (far - from) <= 0f || g * (near - to) >= 0f) continue;
                        if (r.Count > 0 && r[r.Count - 1] == from && g * (from - near) > 0f) r.RemoveAt(r.Count - 1);      // on the other side another one begins before this one ends
                        if (g * (near - from) > 0.5f) Fill(from, near); if (g * (far - to) >= 0f) return r;      // the rest hangs from that one
                        r.Add(from = far);
                    }
                if (r.Count == 0 || g * (to - from) > 0.5f) Fill(from, to); return r;
            }
        }

        /// <summary>Where the stairs of the footbridge go through a low roof. T is the way down a stair from the bridge, Z = G * (Far - T).</summary>
        sealed class Wells
        {
            public readonly int G; public readonly float Far, M, Rise, Run, Top, Low; public readonly float[] X;
            /// <summary>Half of an opening: just beyond the posts of a stair. The girders beside it.</summary>
            public const float Half = 1.47f, Beside = Half + 0.11f;
            public Wells(StationSpec s)
            {
                BridgeStairs(s, out G, out _, out Far); M = MathF.Abs(s.Bridge); X = s.Plan.Platforms.Select(p => p.StairX).ToArray();
                // the roof of a stair, as in Stair
                Run = BridgeRun(s) + 1.3f; Top = s.Floor + 2.95f; Low = s.PlatformTop + 2.70f; Rise = (Top - Low) / Run;
            }
            /// <summary>How far down the top of its roof is at this height.</summary>
            public float Down(float y) => Math.Clamp((Top + 0.23f - y) / Rise, 0f, Run);
            /// <summary>The opening ends where the roof of the stair goes through the other.</summary>
            public float End => Down(ShedDeck + 0.14f);
            /// <summary>Is a stair in the way of a girder across, between these heights?</summary>
            public bool Blocks(float z, float y) { float t = Far - G * z; return t > -0.1f && t < Down(y) + 0.1f; }
            public (float Z0, float Z1) Span(float t0, float t1) { float a = G * (Far - t0), c = G * (Far - t1); return (MathF.Min(a, c), MathF.Max(a, c)); }
        }

        /// <summary>The roof of a station with a footbridge.</summary>
        static void RoofAndBridge(MeshBuilder b, StationSpec s, float z0, float z1, Func<Layout.Platform, float> gate)
        {
            int g = MathF.Sign(s.Bridge); bool past = Past(s, out float p0, out float p1);
            if (s.Dress.Classic == null) { GreatRoof(b, s, z0, z1, null, gate, g); if (past) GreatRoof(b, s, p0, p1, null, null, -g); return; }
            var on = new List<Piece> { new Piece(s, z0, z1, null, g) }; if (past) on.Insert(g > 0 ? 1 : 0, new Piece(s, p0, p1, null, -g));
            var w = new Wells(s); var ribs = new List<float>(); foreach (Piece o in on) ribs.AddRange(o.At); float last = g > 0 ? on[0].At.Max() : -on[on.Count - 1].At.Min(), under = w.M - BridgeHalf + 0.35f;
            // on over the stairs: every 5 to 6 m, one of them under the bridge beside its columns
            int n = Math.Max(1, (int)MathF.Ceiling((under - last) / 6f)); for (int i = 1; i <= n; i++) ribs.Add(g * (last + (under - last) * i / n));
            z0 = on[0].Z0; z1 = on[on.Count - 1].Z1; if (!past) { float end = (g > 0 ? s.To : s.From) != null ? s.Roof(g, GateSide - 1f) : (g > 0 ? s.Z1 : -s.Z0) - 0.5f; end = MathF.Max(end, w.M + BridgeHalf); if (g > 0) z1 = end; else z0 = -end; ribs.Add(g * MathF.Max(end - 1f, w.M + BridgeHalf - 0.35f)); }
            ribs.Sort(); ClassicShed(b, s, z0, z1, ribs.ToArray(), on, gate, w);
        }

        /// <summary>What closes the roof round the stairs: a raised edge over it, and girders below, from the last whole one across to that under the bridge.</summary>
        static void RoundWells(ClassicKit k, StationSpec s, Wells w, float[] at)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; var (a, c) = w.Span(0f, w.End); float t1 = w.Far - at.Select(z => w.G * z).Where(z => !w.Blocks(w.G * z, ShedLow) && z < w.Far).DefaultIfEmpty(w.Far - w.End).Max(); var (l, r) = w.Span(-0.35f, t1);
            foreach (float x in w.X)
            {
                var (q0, q1) = w.Span(w.End - 0.02f, w.End + 0.12f); b.Box(x - Wells.Half - 0.13f, x + Wells.Half + 0.13f, ShedDeck - 0.03f, ShedDeck + 0.50f, q0, q1, A.Cream, near ? 0.015f : 0f);
            }
            foreach (float x in w.X) foreach (int g in new[] { -1, 1 })
            {
                float e = x + g * Wells.Half; b.Box(MathF.Min(e, e + g * 0.13f), MathF.Max(e, e + g * 0.13f), ShedDeck - 0.03f, ShedDeck + 0.50f, a, c, A.Cream, near ? 0.015f : 0f); if (far) continue;
                float m = x + g * Wells.Beside; b.Box(m - 0.03f, m + 0.03f, ShedLow + 0.06f, ShedDeck, l, r, A.Steel); foreach (float y in new[] { ShedLow + 0.02f, ShedDeck - 0.09f }) b.Box(m - 0.10f, m + 0.10f, y, y + 0.08f, l, r, A.Steel);
                if (near) { float o = m + g * 0.034f; k.Strip(P(o, ShedLow + 0.13f, l), P(o, ShedLow + 0.13f, r), P(o, ShedDeck - 0.11f, r), P(o, ShedDeck - 0.11f, l), P(g, 0, 0), A.Plate, l); }
            }
        }
    }
}
