using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The stair of a platform inside the building of an elevated station: it folds back and forth in a shaft beside the lift,
    /// from the hall on the ground through the floors above to the platform. Along the track: the way in from the street, the
    /// lift, the shaft; people start and arrive at its far end. Two lanes side by side, up on the first, on on the second.
    /// People walk here, so none of it may change once stations of this kind are in a save.
    /// </summary>
    public sealed class Well
    {
        /// <summary>Half its width; where the lanes are; its middle from the outer edge of a side platform.</summary>
        public const float Half = 1.24f, Lane = 0.62f, FromEdge = 1.86f;
        /// <summary>The near landings, from the last step to the end of the shaft.</summary>
        public const float Near = -0.05f, End = 1.25f, Land = 1.3f;
        /// <summary>What else moves for it: the lift, the middle of the way in and half its width, the columns under the tracks.</summary>
        public const float LiftZ = 2.65f, GateZ = 6.9f, GateHalf = 1.95f, Column0 = -5.5f, Column1 = 3.6f;
        const float Riser = 0.165f, Tread = 0.30f;

        public struct Flight
        {
            public int Risers; public float Y0, Y1;     // level
            public float Far;                           // its end away from the lift; the other one is at Near
            /// <summary>+1 = towards the lift, on the first lane; -1 = back, on the second.</summary>
            public int Dir;
            public float Run => (Risers - 1) * Tread;
            public float From => Dir > 0 ? Far : Near;
            public float To => Dir > 0 ? Near : Far;
        }

        public readonly Flight[] Flights;
        public readonly float R, Low, High; internal int Steps { get { int n = 0; foreach (Flight f in Flights) n += f.Risers; return n; } }
        /// <summary>Where it arrives on the platform; from here to End the platform is open.</summary>
        public float Top => Flights[Flights.Length - 1].Far;
        /// <summary>The far end of the shaft.</summary>
        public readonly float Far;

        /// <summary>The landing at the floor between two tracks that cross: after which flight, and its height. -1 = there is none.</summary>
        public readonly int Door = -1; public float Stop => Flights[Door].Y1;

        /// <summary>Its place along the track, and which way it lies there: +1 = as the one in the middle, -1 = turned round. One of those further out begins on the side of the gates.</summary>
        public readonly float At; public readonly int Side = 1;
        /// <summary>From its own measures to those of the station, along the track.</summary>
        public float Z(float own) => At + Side * own;
        /// <summary>The part of it over which the platform is open.</summary>
        public (float A, float B) Mouth => Side > 0 ? (At + Top, At + End) : (At - End, At - Top);

        /// <summary>The one in the middle, and in a longer hall those further out.</summary>
        public static List<Well> All(StationSpec s)
        {
            var r = new List<Well> { new Well(s) }; if (s.Wells != null) foreach (float at in s.Wells) r.Add(new Well(s, null, at)); return r;
        }

        /// <summary>
        /// Where a hall that is so much longer than usual has further stairs, one on either side of the middle; null = it is too short. People cross
        /// under the tracks at their feet, halfway between two rows of the columns in the hall (12.5 m from the middle and every 7.3 m from there).
        /// </summary>
        public static float[] Further(float extra)
        {
            float end = Viaduct.End(extra), best = 0f; for (int k = 0; k < 6; k++) { float at = 16.15f + 7.3f * k + Viaduct.RowZ; if (Room(extra, at) && (best == 0f || MathF.Abs(at - 0.62f * end) < MathF.Abs(best - 0.62f * end))) best = at; }
            return best == 0f ? null : new[] { best, -best };
        }
        /// <summary>Is there room for one so far from the middle: beyond the gates, and before the shops at the end?</summary>
        public static bool Room(float extra, float at) => MathF.Abs(at) >= 22f && MathF.Abs(at) + End + 2.4f <= Viaduct.End(extra) - 8.4f;

        public Well(StationSpec s) : this(s, s.MidFloor) { }

        /// <summary>One that begins on another floor and lies as asked, see Cross.Descent.</summary>
        internal Well(StationSpec s, float floor, float at, int side, int steps) : this(s, null, at, side, floor, steps) { }

        public Well(StationSpec s, float? mid, float away = 0f) : this(s, mid, away, away < 0f ? -1 : 1, s.Floor) { }

        Well(StationSpec s, float? mid, float away, int lies, float floor, int steps = 0)
        {
            At = away; Side = lies;
            if (mid != null)
            {
                // two stairs, one on the other; each folds as often as it has to and arrives at the far end
                Low = s.Floor; float at = -5f; int all = 0; int[] f = null; for (int i = 0; i < 12; i++) { float rise = s.PlatformTop + s.Line.Rise(at) - s.Floor; int m = Math.Max(all, (int)MathF.Ceiling(rise / Riser - 1e-3f)); f = Split(m, rise / m, mid.Value - s.Floor, Pair(s, rise / m), out Door); float next = Near - (f[f.Length - 1] - 1) * Tread; if (m == all && MathF.Abs(next - at) < 1e-4f) break; all = m; at = next; }
                High = s.PlatformTop + s.Line.Rise(at); R = (High - Low) / all; Flights = new Flight[f.Length]; float h = Low, far0 = 0f; for (int i = 0, up = 0; i < f.Length; i++) { up += f[i]; float to = i == f.Length - 1 ? High : Low + up * R; Flights[i] = new Flight { Risers = f[i], Y0 = h, Y1 = to, Far = Near - (f[i] - 1) * Tread, Dir = i % 2 == 0 ? 1 : -1 }; h = to; far0 = MathF.Min(far0, Flights[i].Far); } Far = far0 - Land; return;
            }
            Low = floor; float z = -5f; int n = 0, k = 2, pair = 0; Alignment line = s.Line;
            for (int i = 0; i < 12; i++)        // how high the platform is depends on where it arrives
            {
                float rise = s.PlatformTop + line.Rise(Z(z)) - floor; int m = steps > 0 ? steps : Math.Max(n, (int)MathF.Ceiling(rise / Riser - 1e-3f));
                k = Math.Max(2, 2 * (int)MathF.Ceiling(m / 34f)); if (k > 2 && m / k < 11) k -= 2;      // short flights would leave no headroom under the platform
                pair = Pair(s, rise / m); int[] f = Folds(m, k, pair); float next = Near - (f[k - 1] - 1) * Tread; if (m == n && MathF.Abs(next - z) < 1e-4f) break; n = m; z = next;
            }
            High = s.PlatformTop + line.Rise(Z(z)); R = (High - Low) / n; Flights = new Flight[k]; int[] folds = Folds(n, k, pair); float y = Low, far = 0f;
            for (int i = 0; i < k; i++)
            {
                int f = folds[i]; float to = i == k - 1 ? High : y + f * R;
                Flights[i] = new Flight { Risers = f, Y0 = y, Y1 = to, Far = Near - (f - 1) * Tread, Dir = i % 2 == 0 ? 1 : -1 }; y = to; far = MathF.Min(far, Flights[i].Far);
            }
            Far = k > 2 ? far - Land : far;
        }

        /// <summary>Risers of each flight up to the middle floor and on from there. The last two are never short: they pass under the platform's edge.</summary>
        static int[] Split(int n, float r, float mid, int pair, out int door)
        {
            int low = (int)MathF.Ceiling(mid / r - 1e-3f), high = n - low; if (low < 22 || high < 22) throw new ArgumentException("no room for a floor between"); const int most = 19; var f = new List<int>();
            void Add(int risers, int k) { for (int i = 0; i < k; i++) { int q = risers / (k - i); risers -= q; f.Add(q); } } int Folds(int risers) => Math.Max(2, 2 * (int)Math.Ceiling(risers / (2.0 * most)));
            Add(low, Folds(low)); door = f.Count - 1; int k1 = Folds(high); if (pair > 0) f.AddRange(Well.Folds(high, k1, pair)); else if (k1 > 2 && high / k1 < 11) { Add(high - 22, k1 - 2); f.Add(11); f.Add(11); } else Add(high, k1); return f.ToArray();
        }

        /// <summary>The risers of k flights, as even as possible; pair: the last two have at least so many between them, so that one can stand on the landing below them.</summary>
        static int[] Folds(int n, int k, int pair)
        {
            var f = new int[k]; int left = n; for (int i = 0; i < k; i++) { f[i] = left / (k - i); left -= f[i]; } if (k == 2 || f[k - 2] + f[k - 1] >= pair) return f;
            left = n - pair; for (int i = 0; i < k - 2; i++) { f[i] = left / (k - 2 - i); left -= f[i]; } f[k - 2] = pair / 2; f[k - 1] = pair - pair / 2; return f;
        }

        /// <summary>A higher platform has a thicker edge, under which that landing is; 0 = the usual one, which is not looked at.</summary>
        static int Pair(StationSpec s, float r) => s.Dress.Classic == null && !(s.Dress.Top > 0.45f) ? 0 /* those of subways without a height of their own are higher than usual, too, and must stay as they were made */ : (int)MathF.Ceiling((s.PlatformTop + 2.98f) / r - 1e-3f);

        /// <summary>The landing after flight i: where along the track.</summary>
        public (float Z0, float Z1) Landing(int i)
        {
            if (Flights[i].Dir > 0) return (Near, End); float z = MathF.Min(Flights[i].Far, Flights[i + 1].Far); return (z - Land, z);
        }

        /// <summary>Its middle across the station.</summary>
        public static float Middle(Layout.Platform p) => p.Island ? p.Middle : p.Left >= 0 ? p.X1 - FromEdge : p.X0 + FromEdge;
        /// <summary>The middle of a lane across the station: -1 the first, +1 the second.</summary>
        public static float LaneX(Layout.Platform p, int lane) => Middle(p) + (p.Island || p.Left >= 0 ? lane : -lane) * Lane;
    }

    public static partial class ModernStation
    {
        readonly struct Hole { public readonly float X0, X1, Z0, Z1; public Hole(float x0, float x1, float z0, float z1) { X0 = x0; X1 = x1; Z0 = z0; Z1 = z1; } }

        /// <summary>What floors and ceilings leave open for the shafts.</summary>
        static List<Hole> Shafts(StationSpec s)
        {
            var r = new List<Hole>(); if (!s.Inside) return r; const float e = 0.06f;
            foreach (Well w in Well.All(s)) foreach (Layout.Platform p in s.Plan.Platforms) { float x = Well.Middle(p), a = w.Z(w.Far - e), c = w.Z(Well.End + e); r.Add(new Hole(x - Well.Half - e, x + Well.Half + e, MathF.Min(a, c), MathF.Max(a, c))); }
            if (s.Rising is Rising up) { float high = HallTop(s, out _, out _), from = MathF.Max(up.Foot, up.Foot + (high - 2.4f - up.Low) / Rising.Slope); foreach (Layout.Platform p in s.Plan.Platforms) { float x = Well.Middle(p); r.Add(new Hole(x - Rising.Half - e, x + Rising.Half + e, from, up.Top + e)); } }
            return r;
        }

        /// <summary>A level surface with holes in it.</summary>
        static void Sheet(MeshBuilder b, float x0, float x1, float z0, float z1, float y, Vector3 n, Mat m, List<Hole> holes)
        {
            var cuts = new List<float> { z0, z1 }; foreach (Hole h in holes) foreach (float z in new[] { h.Z0, h.Z1 }) if (z > z0 + 0.005f && z < z1 - 0.005f) cuts.Add(z); cuts.Sort();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], c = cuts[i + 1], x = x0; if (c - a < 0.005f) continue;
                foreach (Hole h in holes.Where(h => h.Z0 < c - 0.002f && h.Z1 > a + 0.002f && h.X1 > x0 && h.X0 < x1).OrderBy(h => h.X0)) { Part(x, h.X0); x = MathF.Max(x, h.X1); } Part(x, x1);
                void Part(float p, float q) { if (q - p > 0.01f) b.Quad(P(p, y, a), P(q, y, a), P(q, y, c), P(p, y, c), n, m); }
            }
        }

        /// <summary>A light line along the track on a ceiling, broken where a shaft goes through.</summary>
        static void LightLine(MeshBuilder b, float x, float half, float y, float z0, float z1, List<Hole> holes)
        {
            void Part(float p, float q) { if (q - p > 0.3f) b.Quad(P(x - half, y, p), P(x + half, y, p), P(x + half, y, q), P(x - half, y, q), -Vector3.UnitY, Mat.LedWarm); }
            float z = z0; foreach (Hole h in holes.Where(h => h.X0 < x + half + 0.1f && h.X1 > x - half - 0.1f).OrderBy(h => h.Z0)) { Part(z, h.Z0 - 0.15f); z = MathF.Max(z, h.Z1 + 0.15f); } Part(z, z1);
        }

        /// <summary>The edge of a hole, seen through the glass of the shaft.</summary>
        static void Ring(MeshBuilder b, Hole h, float y0, float y1)
        {
            const float e = 0.07f; b.Box(h.X0 - e, h.X0, y0, y1, h.Z0 - e, h.Z1 + e, Mat.SteelWhite); b.Box(h.X1, h.X1 + e, y0, y1, h.Z0 - e, h.Z1 + e, Mat.SteelWhite);
            b.Box(h.X0, h.X1, y0, y1, h.Z0 - e, h.Z0, Mat.SteelWhite); b.Box(h.X0, h.X1, y0, y1, h.Z1, h.Z1 + e, Mat.SteelWhite);
        }

        /// <summary>Closed walls round a hole from one height to another.</summary>
        static void Shaft(MeshBuilder b, Hole h, float y0, float y1)
        {
            const float e = 0.066f, i = 0.004f; if (y1 - y0 < 0.1f) return; b.Box(h.X0 - e, h.X0 - i, y0, y1, h.Z0 - e, h.Z1 + e, Mat.Panel); b.Box(h.X1 + i, h.X1 + e, y0, y1, h.Z0 - e, h.Z1 + e, Mat.Panel); b.Box(h.X0 - i, h.X1 + i, y0, y1, h.Z0 - e, h.Z0 - i, Mat.Panel); b.Box(h.X0 - i, h.X1 + i, y0, y1, h.Z1 + i, h.Z1 + e, Mat.Panel);      // a little inside the edging of the floors, so that the two are never in one plane
        }

        /// <summary>One of the stairs further out: moved there, and turned round on the other side of the middle.</summary>
        static void FoldAt(MeshBuilder b, StationSpec s, Well w, float cx, float ceiling, bool bare = false)
        {
            Matrix4x4 was = b.X; b.X = (w.Side < 0 ? s_Round : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(cx, 0f, w.At) * was; Fold(b, s, w, 0f, ceiling, bare); b.X = was;
        }

        /// <summary>One stair with its shaft; cx = its middle in the frame set, the second lane on the positive side. ceiling: of the hall. bare: it stands in the open, without a shaft of glass round it.</summary>
        static void Fold(MeshBuilder b, StationSpec s, Well w, float cx, float ceiling, bool bare = false)
        {
            float w0 = cx - Well.Half, w1 = cx + Well.Half, low = w.Low; float under(float z) => Viaduct.Under + s.Line.Rise(w.Z(z));
            b.Level = true;
            for (int i = 0; i < w.Flights.Length; i++)
            {
                Well.Flight f = w.Flights[i]; float x0 = f.Dir > 0 ? w0 + 0.05f : cx + 0.03f, x1 = f.Dir > 0 ? cx - 0.03f : w1 - 0.05f, run = f.Run, rise = f.Y1 - f.Y0; int dir = f.Dir;
                float Z(float t) => f.From + dir * t; float Y(float t) => f.Y0 + rise * t / run;
                if (b.Lod == 2) b.Quad(P(x0, f.Y0, Z(0)), P(x1, f.Y0, Z(0)), P(x1, f.Y1, Z(run)), P(x0, f.Y1, Z(run)), Vector3.UnitY, Mat.StairTread);
                else for (int m = 1; m < f.Risers; m++)
                {
                    float y = f.Y0 + m * w.R, a = (m - 1) * 0.3f, e = m * 0.3f; b.Box(x0, x1, y - w.R - 0.02f, y, Z(a), Z(e), Mat.StairTread, 0f);
                    b.Box(x0 + 0.02f, x1 - 0.02f, y - 0.035f, y + 0.004f, Z(a - 0.004f), Z(a + 0.045f), m == 1 ? Mat.WhiteLine : Mat.NosingDark, 0f);
                }
                { float at = Z(run - 0.006f); b.Quad(P(x0, f.Y1 - w.R, at), P(x1, f.Y1 - w.R, at), P(x1, f.Y1, at), P(x0, f.Y1, at), P(0, 0, -dir), Mat.StairTread); }       // the last riser
                b.Quad(P(x0, f.Y0 - 0.30f, Z(0)), P(x1, f.Y0 - 0.30f, Z(0)), P(x1, f.Y1 - 0.36f, Z(run)), P(x0, f.Y1 - 0.36f, Z(run)), -Vector3.UnitY, Mat.Panel);
                foreach (float x in new[] { x0, x1 })
                {
                    var side = new List<Vector2> { Q(Z(0), f.Y0 + 0.24f), Q(Z(run), f.Y1 + 0.06f), Q(Z(run), f.Y1 - 0.40f) }; if (i == 0) { side.Add(Q(Z(0.75f), low - 0.02f)); side.Add(Q(Z(0), low - 0.02f)); } else side.Add(Q(Z(0), f.Y0 - 0.34f));
                    b.Extrude(side, x - 0.02f, x + 0.02f, true, Mat.SteelWhite); float o = x == x0 ? 1f : -1f;
                    b.Quad(P(x, f.Y0 + 0.26f, Z(0)), P(x, f.Y1 + 0.10f, Z(run)), P(x, f.Y1 + 0.98f, Z(run)), P(x, f.Y0 + 1.06f, Z(0)), P(-o, 0, 0), Mat.Glass);
                    b.Tube(new List<Vector3> { P(x + o * 0.05f, f.Y0 + 0.92f, Z(-0.2f)), P(x + o * 0.05f, f.Y0 + 1.02f, Z(0)), P(x + o * 0.05f, f.Y1 + 0.92f, Z(run)), P(x + o * 0.05f, f.Y1 + 0.92f, Z(run + 0.2f)) }, 0.021f, Mat.Stainless, 8);
                    for (float t = 0.05f; t < run; t += 1.45f) b.Beam(P(x, Y(t) + 0.1f, Z(t)), P(x, Y(t) + 1.02f, Z(t)), 0.045f, 0.03f, Mat.SteelWhite);
                }
                if (i + 1 == w.Flights.Length) continue;
                var (z0, z1) = w.Landing(i); float yl = f.Y1; b.Box(w0, w1, yl - 0.20f, yl, z0, z1, Mat.StairTread);
                if (dir < 0) foreach (Well.Flight g in new[] { f, w.Flights[i + 1] }) if (g.Far > z1 + 0.01f) b.Box(g.Dir > 0 ? w0 : cx, g.Dir > 0 ? cx : w1, yl - 0.20f, yl, z1, g.Far, Mat.StairTread);
                if (i == w.Door && z0 > w.Far + 0.01f) { b.Box(w0, w1, yl - 0.20f, yl, w.Far - 0.08f, z0, Mat.StairTread); foreach (float x in new[] { w0 + 0.04f, w1 - 0.04f }) Guard(b, P(x, yl, w.Far + 0.04f), P(x, yl, z0 + 0.04f)); } else if (i == w.Door) b.Box(w0, w1, yl - 0.20f, yl, w.Far - 0.08f, z0, Mat.StairTread);
                float end = dir > 0 ? z1 - 0.04f : z0 + 0.04f; if (i != w.Door) Guard(b, P(w0 + 0.04f, yl, end), P(w1 - 0.04f, yl, end)); foreach (float x in new[] { w0 + 0.04f, w1 - 0.04f }) Guard(b, P(x, yl, z0 + 0.04f), P(x, yl, z1 - 0.04f));
                if (yl - low > 2.5f) { float zm = (z0 + z1) / 2f; b.Quad(P(cx - 0.8f, yl - 0.212f, zm - 0.06f), P(cx + 0.8f, yl - 0.212f, zm - 0.06f), P(cx + 0.8f, yl - 0.212f, zm + 0.06f), P(cx - 0.8f, yl - 0.212f, zm + 0.06f), -Vector3.UnitY, Mat.LedWarm); b.Lamp(P(cx, yl - 0.35f, zm), 0.75f, true); }
            }
            Below(b, w, w0, cx, w1);
            // the shaft: posts from the hall's floor, glass from its ceiling to the platform
            const float e0 = 0.02f; float za = w.Far - e0, zb = Well.End + e0, xa = w0 - e0, xb = w1 + e0;
            foreach (float x in new[] { xa, xb }) foreach (float z in new[] { za, zb }) b.Beam(P(x, low, z), P(x, under(z) + 0.03f, z), 0.11f, 0.11f, Mat.SteelWhite);
            int parts = Math.Max(2, (int)MathF.Round((zb - za) / 1.5f)); float step = (zb - za) / parts;
            if (!bare) foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? xa : xb;
                for (int i = 0; i < parts; i++)
                {
                    float p = za + i * step, q = p + step; b.Quad(P(x, ceiling, p), P(x, ceiling, q), P(x, under(q), q), P(x, under(p), p), P(g, 0, 0), Mat.Glass);
                    if (i > 0) b.Beam(P(x, ceiling, p), P(x, under(p) + 0.03f, p), 0.05f, 0.06f, Mat.SteelWhite);
                }
                float z = g < 0 ? za : zb, sill = w.Door >= 0 && g < 0 ? w.Stop : float.NaN, lintel = sill + 2.35f;
                foreach (var (p, q) in float.IsNaN(sill) ? new[] { (ceiling, under(z)) } : new[] { (ceiling, sill - 0.2f), (lintel, under(z)) }) { if (q - p < 0.02f) continue; b.Quad(P(xa, p, z), P(xb, p, z), P(xb, q, z), P(xa, q, z), P(0, 0, g), Mat.Glass); b.Beam(P(cx, p, z), P(cx, q + (q == under(z) ? 0.03f : 0f), z), 0.05f, 0.06f, Mat.SteelWhite); }
                if (!float.IsNaN(sill)) b.Beam(P(xa, lintel, z), P(xb, lintel, z), 0.10f, 0.10f, Mat.SteelWhite, caps: false);
                int bars = Math.Max(1, (int)MathF.Round((under(0f) - ceiling) / 2.4f));
                for (int i = 0; i <= bars; i++) { float u = i / (float)bars; float Bar(float at) => ceiling + (under(at) - 0.04f - ceiling) * u; b.Beam(P(x, Bar(za), za), P(x, Bar(zb), zb), 0.06f, 0.08f, Mat.SteelWhite, caps: false); if (!(Bar(z) > sill - 0.05f && Bar(z) < lintel)) b.Beam(P(xa, Bar(z), z), P(xb, Bar(z), z), 0.06f, 0.08f, Mat.SteelWhite, caps: false); }
            }
            b.Level = false;
            ExitDown(b, P(cx, s.PlatformTop + 2.42f, w.Top - 0.35f), 2.5f, 0.5f);
        }

        /// <summary>Stores where the lower end of the stair is too low to walk under.</summary>
        static void Below(MeshBuilder b, Well w, float w0, float cx, float w1)
        {
            const float room = 2.1f; float low = w.Low - 0.3f; bool open = true;
            for (int i = 0; i < 2 && open; i++)
            {
                Well.Flight f = w.Flights[i]; float x0 = i == 0 ? w0 + 0.026f : cx + 0.046f, x1 = i == 0 ? cx - 0.046f : w1 - 0.026f, run = f.Run; float Z(float t) => f.From + f.Dir * t; float Y(float t) => f.Y0 + (f.Y1 - f.Y0) * t / run - 0.33f;
                float a = i == 0 ? 0.8f : 0f, full = run; if (Y(run) > w.Low + room) { full = a; while (full < run && Y(full) < w.Low + room) full += 0.1f; open = false; }
                if (full > a + 0.05f)
                {
                    foreach (float x in new[] { x0, x1 }) b.Quad(P(x, low, Z(a)), P(x, low, Z(full)), P(x, Y(full) + 0.04f, Z(full)), P(x, Y(a) + 0.04f, Z(a)), P(x == x0 ? -1 : 1, 0, 0), Mat.Panel);
                    b.Quad(P(x0, low, Z(full + 0.004f)), P(x1, low, Z(full + 0.004f)), P(x1, Y(full) + 0.04f, Z(full + 0.004f)), P(x0, Y(full) + 0.04f, Z(full + 0.004f)), P(0, 0, f.Dir), Mat.Panel);
                }
                if (i > 0) break; float y = f.Y1 - 0.18f; if (y > w.Low + room) break;
                foreach (float x in new[] { w0 + 0.03f, w1 - 0.03f }) b.Quad(P(x, low, Well.Near), P(x, low, Well.End - 0.03f), P(x, y, Well.End - 0.03f), P(x, y, Well.Near), P(x < cx ? -1 : 1, 0, 0), Mat.Panel);
                b.Quad(P(w0 + 0.03f, low, Well.End - 0.03f), P(w1 - 0.03f, low, Well.End - 0.03f), P(w1 - 0.03f, y, Well.End - 0.03f), P(w0 + 0.03f, y, Well.End - 0.03f), P(0, 0, 1), Mat.Panel);
                b.Quad(P(w0 + 0.03f, low, Well.Near), P(w1 - 0.03f, low, Well.Near), P(w1 - 0.03f, y, Well.Near), P(w0 + 0.03f, y, Well.Near), P(0, 0, -1), Mat.Panel);
                open = true;
            }
        }
    }
}
