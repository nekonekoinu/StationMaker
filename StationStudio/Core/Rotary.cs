using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A place beside the square where buses and taxis drive in from the street (Mall.Rotary): one lane that leaves the street, passes the
    /// bus stop and goes back to it, and a bay for taxis, so that those that wait stand in nobody's way. The lanes are real, see Walkways.Turn.
    /// Places are told as X = metres from the end where one drives in, and Y = metres from the front edge of the lot towards the station.
    /// Where traffic keeps left all of it is seen in a mirror; so people always get on and off on the side of the station.
    /// </summary>
    public sealed class Rotary
    {
        /// <summary>Half a lane, the height of the pavement, and the length of the whole along the street.</summary>
        public const float Half = 1.75f, Kerb = 0.12f, Wide = 47f;
        /// <summary>Along the lane: where it runs straight, the bus stop, the fork, the bay with the taxi stand, and where both are one again.</summary>
        public const float First = 8.5f, Bus = 18.6f, Fork = 21f, Bay0 = 26.5f, Taxi = 30.4f, Bay1 = 32.6f, Join = 39.5f;
        /// <summary>Buses need the lane to end as near to the street as this.</summary>
        public const float Spare = 2f;

        public struct Lane { public Vector2 A, B, C, D; public int From, To; }

        public readonly bool Left, Island;
        /// <summary>From the front of the lot: the middle of the lane, that of the bay, and the back of the pavement.</summary>
        public readonly float Through, Bay, Back;
        public readonly Lane[] Lanes;
        readonly float _x0, _x1, _front, _in, _out; readonly List<Vector2> _kerb, _inner; readonly Vector2 _start, _end;

        static Vector2 V(float x, float y) => new Vector2(x, y);

        /// <summary>Where it is on a lot: from X0 to X1 along the street, the front of the lot, the back of the pavement; how far the street is at the ends with smaller and with larger x.</summary>
        public struct Room { public float X0, X1, Front, Rear, Low, High; public bool Left, Island; }

        static Room In(Mall m, StationSpec s)
        {
            if (m == null || m.Storeys != Mall.Rotary) throw new ArgumentException("rotary"); m.Place(s, out float x0, out float x1, out float z0, out _);
            int lot = s.Head ? ModernStation.HeadLot : m.Deep; return new Room { X0 = x0, X1 = x1, Front = lot * 4f, Rear = z0, Low = m.ReachLow, High = m.ReachHigh, Left = m.Left, Island = lot == 3 && !s.Head };     // with room before the lanes there is an island of green
        }

        public Rotary(StationSpec s) : this(s.Mall, s) { }
        public Rotary(Mall m, StationSpec s) : this(In(m, s)) { }
        public Rotary(Room o)
        {
            _x0 = o.X0; _x1 = o.X1; _front = o.Front; Back = _front - o.Rear; Left = o.Left; Island = o.Island;
            Through = Island ? 9f : 2.5f; Bay = Through + 3.2f; _in = Left ? o.High : o.Low; _out = Left ? o.Low : o.High;
            Leg(_in, First, out Vector2 e, out Vector2 e1, out Vector2 e2); Leg(_out, Wide - Join, out Vector2 f, out Vector2 f1, out Vector2 f2); Vector2 M(Vector2 p) => V(Wide - p.X, p.Y);
            Vector2 a = V(First, Through), n = V(Fork, Through), y = V(Bay1, Bay), j = V(Join, Through);
            Lane Straight(Vector2 p, Vector2 q, int from, int to) => new Lane { A = p, B = Vector2.Lerp(p, q, 1f / 3f), C = Vector2.Lerp(p, q, 2f / 3f), D = q, From = from, To = to };
            Lanes = new[]
            {
                new Lane { A = e, B = e1, C = e2, D = a, From = 0, To = 1 }, Straight(a, n, 1, 2), Straight(n, j, 2, 4),
                // into the bay in one long curve: where lanes part, the game's junctions take up some metres of each
                new Lane { A = n, B = V(Fork + 3.2f, Through), C = V(Bay0 - 0.5f, Bay), D = y, From = 2, To = 3 }, new Lane { A = y, B = V((Bay1 + Join) / 2f, Bay), C = V((Bay1 + Join) / 2f, Through), D = j, From = 3, To = 4 },
                new Lane { A = j, B = M(f2), C = M(f1), D = M(f), From = 4, To = 5 },
            };
            _start = Vector2.Normalize(e - e1); _end = Vector2.Normalize(M(f) - M(f1));

            var main = new List<Vector2>(); const int steps = 10; for (int i = 0; i <= steps; i++) main.Add(On(Lanes[0], i / (float)steps)); for (int i = 0; i <= steps; i++) main.Add(On(Lanes[5], i / (float)steps));
            _inner = Offset(main, -Half); List<Vector2> own = Offset(main, Half); _kerb = own.GetRange(0, steps + 1);
            // taxis swing out: the bay begins a little before their lane does
            _kerb.Add(V(Fork - 0.3f, Through + Half)); _kerb.Add(V(Bay0 - 0.8f, Bay + Half)); _kerb.Add(V(Bay1 + 0.8f, Bay + Half)); _kerb.Add(V(Join + 0.3f, Through + Half)); _kerb.AddRange(own.GetRange(steps + 2, steps));
        }

        /// <summary>The curve from the street to where the lane runs straight; with little room it leaves the street at an angle.</summary>
        void Leg(float reach, float run, out Vector2 foot, out Vector2 near, out Vector2 far)
        {
            float end = -MathF.Max(0f, reach - Spare), deep = Through - end, slant = Math.Clamp((5f - deep) / 2.5f, 0f, 1f), turn = slant * 35f * MathF.PI / 180f; foot = V(2.3f - 0.2f * slant, end);
            near = foot + V(MathF.Sin(turn), MathF.Cos(turn)) * (0.55f * deep / MathF.Cos(turn)); far = V(run - 0.55f * (run - foot.X), Through);
        }

        /// <summary>The taxi stand: on the lane into the bay, near its end.</summary>
        public Vector2 Stand() { float a = 0f, c = 1f; for (int i = 0; i < 24; i++) { float t = (a + c) / 2f; if (On(Lanes[3], t).X < Taxi) a = t; else c = t; } return On(Lanes[3], a); }

        public static Vector2 On(Lane l, float t) { float u = 1f - t; return l.A * (u * u * u) + l.B * (3f * u * u * t) + l.C * (3f * u * t * t) + l.D * (t * t * t); }

        /// <summary>A line beside another, "by" metres towards the station.</summary>
        static List<Vector2> Offset(List<Vector2> p, float by)
        {
            var r = new List<Vector2>(); Vector2 Side(int i) { Vector2 t = Vector2.Normalize(p[i + 1] - p[i]); return V(-t.Y, t.X); }
            for (int i = 0; i < p.Count; i++) { Vector2 a = Side(Math.Max(0, i - 1)), c = Side(Math.Min(p.Count - 2, i)), n = Vector2.Normalize(a + c); r.Add(p[i] + n * (by / MathF.Max(0.5f, Vector2.Dot(n, a)))); }
            return r;
        }

        /// <summary>In the frame of the lot.</summary>
        public Vector3 At(Vector2 p, float y = 0f) => new Vector3(Left ? _x1 - p.X : _x0 + p.X, y, _front - p.Y);
        public Vector3 At(float x, float y, float high = 0f) => At(V(x, y), high);
        /// <summary>Which way one drives past the station, 1 = to the right as seen from it.</summary>
        public int Way => Left ? -1 : 1;

        /// <summary>What is paved for the wheels, right up to the street.</summary>
        public Vector2[] Street()
        {
            Vector2 To(Vector2 p, Vector2 d, float reach) { float far = (p.Y + reach + 0.3f) / MathF.Max(0.3f, -d.Y); return p + d * MathF.Max(0f, far); }
            var r = new List<Vector2> { To(_kerb[0], _start, _in) }; r.AddRange(_kerb); r.Add(To(_kerb[_kerb.Count - 1], _end, _out)); r.Add(To(_inner[_inner.Count - 1], _end, _out)); for (int i = _inner.Count - 1; i >= 0; i--) r.Add(_inner[i]); r.Add(To(_inner[0], _start, _in));
            for (int i = r.Count - 1; i > 0; i--) if (Vector2.Distance(r[i], r[i - 1]) < 0.05f) r.RemoveAt(i); return r.ToArray();
        }

        /// <summary>The pavement on the side of the station, so far behind the kerb and between two places along the street.</summary>
        public Vector2[] Pavement(float behind, float low, float high)
        {
            List<Vector2> r = behind == 0f ? new List<Vector2>(_kerb) : Offset(_kerb, behind); float back = Back - MathF.Min(behind, 0.3f), least = MathF.Max(1.5f, Through * 0.55f);
            r.RemoveAll(p => p.X < low + 0.05f || p.X > high - 0.05f || p.Y < least); Vector2 a = r[0], c = r[r.Count - 1]; r.Add(V(high, c.Y)); r.Add(V(high, back)); r.Add(V(low, back)); r.Add(V(low, a.Y)); return r.ToArray();
        }

        /// <summary>Between the lanes and the street; null when there is no room for it.</summary>
        public Vector2[] Green(float inside)
        {
            if (!Island) return null; List<Vector2> r = Offset(_inner, -inside); float edge = 0.35f + inside; r.RemoveAll(p => p.Y < edge + 0.05f); Vector2 a = r[0], c = r[r.Count - 1]; r.Add(V(c.X, edge)); r.Add(V(a.X, edge)); return r.ToArray();
        }

        public static bool Inside(IReadOnlyList<Vector3> area, Vector3 p, float margin)
        {
            bool At(float x, float z) { bool r = false; for (int i = 0, j = area.Count - 1; i < area.Count; j = i++) if (area[i].Z > z != area[j].Z > z && x < (area[j].X - area[i].X) * (z - area[i].Z) / (area[j].Z - area[i].Z) + area[i].X) r = !r; return r; }
            for (int k = 0; k < 12; k++) if (!At(p.X + margin * MathF.Cos(k * 0.5236f), p.Z + margin * MathF.Sin(k * 0.5236f))) return false; return At(p.X, p.Z);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>Lanes for buses and taxis between numbered nodes, one way from A to D; their stops; what is paved for them; the pavement people wait on.</summary>
        public readonly List<Way> Drives = new List<Way>();
        public readonly List<Place> Buses = new List<Place>(), Taxis = new List<Place>();
        public readonly List<Vector3[]> Streets = new List<Vector3[]>(), Kerbs = new List<Vector3[]>();
        /// <summary>White lines on the street, whole and broken, and a taxi's sign on the ground that is read from behind (Heading: the way one drives).</summary>
        public readonly List<(Vector3 A, Vector3 B, bool Broken)> Lines = new List<(Vector3, Vector3, bool)>();
        public readonly List<Place> Marks = new List<Place>();

        void Turn(StationSpec s)
        {
            if (_mall != null && _mall.Storeys == Mall.Rotary) Turn(new Rotary(s), _mall.Side); else if (_mall != null && _mall.IsForecourt) Turn(s, new Forecourt(_mall, s, this));
        }

        /// <summary>side: where the lanes are seen from the square, 1 = at larger x.</summary>
        void Turn(Rotary r, int side)
        {
            foreach (Rotary.Lane l in r.Lanes) Drives.Add(new Way { A = r.At(l.A), B = r.At(l.B), C = r.At(l.C), D = r.At(l.D), From = l.From, To = l.To });
            float ahead = r.Way * MathF.PI / 2f; Buses.Add(new Place { P = r.At(Rotary.Bus, r.Through), Heading = 0f }); Taxis.Add(new Place { P = r.At(r.Stand()), Heading = 0f });
            Streets.Add(Array.ConvertAll(r.Street(), p => r.At(p))); Kerbs.Add(Array.ConvertAll(r.Pavement(0.35f, 1.2f, Rotary.Wide - 1.2f), p => r.At(p, Rotary.Kerb)));
            float edge = r.Through - Rotary.Half + 0.18f, bay = (r.Through + r.Bay) / 2f; Lines.Add((r.At(Rotary.First + 0.6f, edge), r.At(Rotary.Join - 0.6f, edge), false)); Lines.Add((r.At(Rotary.Bay0 - 1.6f, bay), r.At(Rotary.Bay1 + 1.6f, bay), true));
            Marks.Add(new Place { P = r.At(Rotary.Bay0 + 1.6f, r.Bay), Heading = ahead });

            // from the square onto the pavement
            bool first = side > 0 != r.Left; float at = first ? 1.9f : Rotary.Wide - 1.9f, near = r.Island ? 14f : 6.5f, x = -float.MaxValue; foreach (Vector3 p in Squares[0]) x = MathF.Max(x, side * p.X); x = side * (x - 1.1f);
            for (int i = 0; i < 24; i++)
                for (int k = 0; k <= 12; k++)
                {
                    float y = near + (i % 2 == 0 ? i : -i - 1) * 0.25f; Vector3 d = r.At(at, y, Rotary.Kerb), a = new Vector3(x, 0f, d.Z + k * 0.5f); if (!Rotary.Inside(Kerbs[0], d, 0.3f) || !Rotary.Inside(Squares[0], a, 0.3f)) continue;
                    Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = Node(), To = Node() }); ToBuses = true; return;
                }
        }

        /// <summary>People can walk from the square to the buses.</summary>
        public bool ToBuses { get; private set; }
    }

    public static partial class ModernStation
    {
        static readonly Vector4 SignBus = new Vector4(1024, 1920, 256, 128), SignTaxi = new Vector4(1280, 1920, 256, 128);

        /// <summary>The pavement with roofs over the bus stop and the taxi stand, and what is green. The street itself is the game's own surface.</summary>
        static void Turning(MeshBuilder b, Rotary r, int side)
        {
            const float y = Rotary.Kerb; bool first = side > 0 != r.Left; float lo = first ? -0.5f : 0.1f, hi = Rotary.Wide + (first ? -0.1f : 0.5f), kerb = r.Through + Rotary.Half, bay = r.Bay + Rotary.Half;
            Vector3[] Lot(Vector2[] p) => Array.ConvertAll(p, q => r.At(q));
            void Bx(float x0, float x1, float d0, float d1, float y0, float y1, Mat m, float bevel = 0f) { Vector3 p = r.At(x0, d0), q = r.At(x1, d1); b.Box(MathF.Min(p.X, q.X), MathF.Max(p.X, q.X), y0, y1, MathF.Min(p.Z, q.Z), MathF.Max(p.Z, q.Z), m, bevel); }
            void Flat(float x0, float x1, float d0, float d1, float h, Mat m, int up = 1) { Vector3 p = r.At(x0, d0, h), q = r.At(x1, d1, h); b.Quad(p, P(q.X, h, p.Z), q, P(p.X, h, q.Z), Vector3.UnitY * up, m); }

            b.Plate(Lot(r.Pavement(0f, lo, hi)), -0.9f, y, Mat.Concrete, Mat.Concrete); b.Plate(Lot(r.Pavement(0.24f, lo, hi)), y + 0.004f, y + 0.004f, Mat.Paver, Mat.Paver);
            // a line of another stone every few metres, and blocks one feels underfoot along the places where people get on
            if (b.Lod < 2) for (float x = lo + 4.1f; x < hi - 1f; x += 4f) Flat(x - 0.16f, x + 0.16f, bay + 0.9f, r.Back, y + 0.009f, Mat.Coping);
            if (b.Lod < 2) { Flat(Rotary.Bus - 8.6f, Rotary.Bus + 1.6f, kerb + 0.42f, kerb + 0.72f, y + 0.012f, Mat.Tactile); Flat(Rotary.Bay0 - 0.4f, Rotary.Bay1 + 0.4f, bay + 0.42f, bay + 0.72f, y + 0.012f, Mat.Tactile); }
            // where the square ends its paving goes up to the pavement
            { float a = first ? lo : hi, e = first ? lo - 0.9f : hi + 0.9f, m = r.Island ? 14f : MathF.Min(6.5f, r.Back - 2.2f); Vector3 p = r.At(a, m - 1.6f, y + 0.004f), q = r.At(a, m + 1.6f, y + 0.004f), u = r.At(e, m + 1.6f, 0.01f), v = r.At(e, m - 1.6f, 0.01f); b.Quad(p, q, u, v, Vector3.UnitY, Mat.Coping); }

            Shelter(Rotary.First + 1.6f, Rotary.Bus + 1.4f, kerb + 0.35f, MathF.Min(kerb + 2.9f, r.Back - 0.3f), SignBus, r.Back - kerb > 5f);
            Shelter(Rotary.Bay0 - 0.3f, Rotary.Bay1 + 0.3f, bay + 0.30f, MathF.Min(bay + 2.7f, r.Back - 0.15f), SignTaxi, r.Back - bay > 5f);
            Flag(Rotary.Bus + 2.2f, kerb + 0.55f, SignBus); Flag(Rotary.Bay1 + 0.9f, bay + 0.55f, SignTaxi);

            // a roof held from behind, glass and a bench under it, its name on the edge to the street
            void Shelter(float x0, float x1, float d0, float d1, Vector4 name, bool glass)
            {
                const float high = 2.75f; float post = d1 - 0.16f; int n = Math.Max(2, (int)MathF.Round((x1 - x0) / 3.1f)); float Rise(float d) => y + high + 0.30f * (d1 - d) / (d1 - d0);
                Vector3 c0 = r.At(x0, d1, Rise(d1)), c1 = r.At(x1, d1, Rise(d1)), c2 = r.At(x1, d0, Rise(d0)), c3 = r.At(x0, d0, Rise(d0)), thick = P(0f, 0.13f, 0f); Vector3 up = Vector3.Normalize(Vector3.Cross(c3 - c0, c1 - c0)); if (up.Y < 0f) up = -up;
                b.SwapUV = false; b.Quad(c0, c1, c2, c3, -up, Mat.Wood); b.SwapUV = true; b.Quad(c0 + thick, c1 + thick, c2 + thick, c3 + thick, up, Mat.RoofMetal); b.SwapUV = false;
                foreach (var (p, q, m) in new[] { (c0, c1, -Vector3.UnitZ), (c3, c2, Vector3.UnitZ), (c0, c3, P(-r.Way, 0f, 0f)), (c1, c2, P(r.Way, 0f, 0f)) }) b.Quad(p - P(0f, 0.03f, 0f), q - P(0f, 0.03f, 0f), q + thick * 1.25f, p + thick * 1.25f, m, Mat.SteelWhite);
                for (int i = 0; i <= n; i++)
                {
                    float x = x0 + 0.25f + (x1 - x0 - 0.5f) * i / n; Bx(x - 0.05f, x + 0.05f, post - 0.05f, post + 0.05f, y, Rise(post), Mat.SteelDark); b.Beam(r.At(x, post, Rise(post) - 0.10f), r.At(x, d0 + 0.25f, Rise(d0 + 0.25f) - 0.06f), 0.06f, 0.12f, Mat.SteelDark, 0.05f, 0.06f);
                    if (glass && i < n) { float z = x0 + 0.25f + (x1 - x0 - 0.5f) * (i + 1) / n; Vector3 g0 = r.At(x + 0.09f, post, y + 0.30f), g1 = r.At(z - 0.09f, post, y + 0.30f), t = P(0f, 1.85f, 0f); b.Quad(g0, g1, g1 + t, g0 + t, Vector3.UnitZ, Mat.Glass); Bx(x, z, post - 0.025f, post + 0.025f, y + 0.24f, y + 0.30f, Mat.SteelDark); Bx(x, z, post - 0.025f, post + 0.025f, y + 2.15f, y + 2.20f, Mat.SteelDark); }
                }
                if (b.Lod < 2) for (int i = 0; i < n; i++) { float x = x0 + 0.25f + (x1 - x0 - 0.5f) * (i + 0.5f) / n; if (d1 - d0 > 1.9f && (i % 2 == 0 || n < 3)) { Vector3 p = r.At(x - 1.05f, post - 0.55f), q = r.At(x + 1.05f, post - 0.12f); Vector3 at = (p + q) / 2f; b.Thing(Walkways.Bench, P(at.X, y, at.Z), Vector3.UnitZ); } }
                float m0 = (d0 + d1) / 2f, l = Rise(m0) - 0.05f; Bx(x0 + 0.4f, x1 - 0.4f, m0 - 0.06f, m0 + 0.06f, l, l + 0.05f, Mat.SteelDark); Flat(x0 + 0.42f, x1 - 0.42f, m0 - 0.04f, m0 + 0.04f, l - 0.004f, Mat.LedWarm, -1); b.LampRow(r.At(x0 + 0.5f, m0, l - 0.2f), r.At(x1 - 0.5f, m0, l - 0.2f), 4.5f, 1.0f);
                float mid = (x0 + x1) / 2f, h = Rise(d0) + 0.16f; Bx(mid - 0.72f, mid + 0.72f, d0 + 0.02f, d0 + 0.10f, h, h + 0.74f, Mat.SteelDark, 0.01f); b.SignFace(r.At(mid, d0 + 0.012f, h + 0.37f), Vector3.UnitZ, 1.36f, 0.68f, name);
            }

            void Flag(float x, float d, Vector4 name)
            {
                Bx(x - 0.04f, x + 0.04f, d - 0.04f, d + 0.04f, y, y + 3.0f, Mat.SteelDark); Bx(x - 0.035f, x + 0.035f, d + 0.04f, d + 1.04f, y + 2.42f, y + 2.94f, Mat.SteelDark, 0.01f);
                foreach (int g in new[] { -1, 1 }) b.SignFace(r.At(x, d + 0.54f, y + 2.68f) + P(g * 0.039f, 0f, 0f), P(g, 0f, 0f), 0.96f, 0.48f, name);
            }

            // trees and light
            void Pit(float x, float d, int seed) { Vector3 p = r.At(x, d); TreePit(b, p.X, p.Z, y, seed); }
            if (r.Back - bay > 9f)
            {
                // a terminus: the pavement is a square of its own
                int n = 5; for (int k = 0; k < 2; k++) for (int i = 0; i < n; i++) { if (k == 0 && i == n / 2) continue; Vector3 p = r.At((i + 0.5f) * Rotary.Wide / n, k == 0 ? bay + 5.4f : r.Back - 3.2f); TreeSeat(b, p.X, p.Z, 1.45f, y, i + k * 7 + 41); }
                for (int i = 1; i < n; i++) Mast(b, r.At(i * Rotary.Wide / n, i % 2 == 0 ? bay + 5.4f : r.Back - 3.2f, y));
            }
            else
            {
                float back = r.Back - 1.35f; foreach (float x in new[] { 8.5f, 14.8f, 21.4f }) Pit(x, back, (int)x + 3); Pit(41.8f, MathF.Min(back, bay + 1.2f), 57); if (r.Island) Pit(35.8f, back, 31);
                foreach (float x in new[] { 5.2f, 23.6f, 38.9f }) Mast(b, r.At(x, x > 20f && x < 30f ? back : MathF.Min(back, bay + 0.6f), y));
            }
            Vector2[] green = r.Green(0f);
            if (green != null)
            {
                b.Plate(Lot(green), -0.9f, 0.16f, Mat.Coping, Mat.Concrete); b.Plate(Lot(r.Green(0.32f)), 0.16f, 0.24f, Mat.Leaf, Mat.Leaf); foreach (var (x, d) in new[] { (9.6f, 3.0f), (15.2f, 4.2f), (31.8f, 4.2f), (37.4f, 3.0f) }) { SmallTree(b, r.At(x, d, 0.22f), (int)x * 5); for (int i = 0; i < 2; i++) SmallBush(b, r.At(x + 2.0f + i * 1.5f, d, 0.22f), i); }
                Dial(r.At(Rotary.Wide / 2f, 3.6f, 0.2f));
            }
            else if (b.Lod < 2)
            {
                // a narrow kerb with posts between the lane and the street
                Bx(Rotary.First + 1.6f, Rotary.Join - 1.6f, 0.12f, 0.56f, -0.9f, 0.13f, Mat.Concrete, 0.02f); for (float x = Rotary.First + 2.2f; x < Rotary.Join - 1.9f; x += 2.55f) { Vector3 p = r.At(x, 0.34f, 0.12f); b.Cylinder(p, p + P(0f, 0.78f, 0f), 0.055f, Mat.SteelDark, 0.055f, 12); b.Cylinder(p + P(0f, 0.62f, 0f), p + P(0f, 0.70f, 0f), 0.058f, Mat.SteelWhite, 0.058f, 12, false); }
            }

            // a clock with four faces, on a ring one can sit on
            void Dial(Vector3 foot)
            {
                b.Cylinder(foot, foot + P(0f, 0.36f, 0f), 1.0f, Mat.Coping, 1.0f, 28); b.Cylinder(foot + P(0f, 0.36f, 0f), foot + P(0f, 0.43f, 0f), 1.12f, Mat.Wood, 1.12f, 32); b.Box(foot.X - 0.11f, foot.X + 0.11f, foot.Y + 0.3f, foot.Y + 4.3f, foot.Z - 0.11f, foot.Z + 0.11f, Mat.SteelDark, 0.015f);
                Vector3 c = foot + P(0f, 4.75f, 0f); const float h = 0.52f; b.Box(c.X - h, c.X + h, c.Y - h, c.Y + h, c.Z - h, c.Z + h, Mat.SteelDark, 0.04f); foreach (Vector3 n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ }) b.SignFace(c + n * (h + 0.006f), n, 0.88f, 0.88f, Clock);
                foreach (int g in new[] { -1, 1 }) b.Lamp(foot + P(0f, 3.4f, g * 0.6f), 1.0f);
            }
        }
    }
}
