using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A forecourt for buses and taxis as large as real ones are (Mall.Forecourts). One lane leaves the street, turns in an arc a bus can
    /// take, runs along the station and turns back to the street. Along the station a second lane beside the kerb is for stopping, so that
    /// others can pass: the game's own terminals are made of the same two lanes. No lane parts from another or joins it, because the game
    /// loses one of two that begin or end in one place. Between the lanes and the street lies an island with trees; paving, grass, trees,
    /// hedges and lights are the game's own and go right up to the walls of the station, only the roofs are made here.
    /// Places are told as X = metres from the end where one drives in, and Y = metres from the front edge of the lot towards the station.
    /// Where traffic keeps left all of it is seen in a mirror; so people always get on and off on the side of the station.
    /// </summary>
    public sealed class Forecourt
    {
        /// <summary>The middle of the lane between street and turn, from the end of the lot; half of the asphalt there; along the station from the middle of the lane to the kerb and to the island; and from there to the line between the two lanes.</summary>
        public const float Leg = 5.6f, HalfLeg = 3.3f, ToKerb = 4.6f, ToIsland = 3.6f, Aside = 1.5f;
        /// <summary>The platform people wait on, over the paving round it; the stones along the lanes.</summary>
        public const float Deck = 0.12f, Stone = 0.16f, StoneHigh = 0.10f;
        /// <summary>Largest arc of the lane, and least length of the straight part.</summary>
        public const float Arc = 12f, LeastRun = 25f;

        public struct Lane { public Vector2 A, B, C, D; public int From, To; public bool Bay; }

        public readonly bool Left;
        /// <summary>Along the street; to the back of the lot's own part; the kerb; the middle of the lane along the station.</summary>
        public readonly float Wide, Back, Kerb, Through;
        /// <summary>Where the lane runs straight, and how deep the platform beside it is.</summary>
        public readonly float Run0, Run1, Platform;
        /// <summary>Places where buses stop, and the one for taxis, along the station.</summary>
        public readonly float[] Buses; public readonly float Taxi;
        public readonly List<Lane> Lanes = new List<Lane>();
        /// <summary>How far the street is from the lot, where one drives in and where one drives out.</summary>
        public readonly float In, Out;
        /// <summary>Both edges of the asphalt, from the street round to the street.</summary>
        public readonly List<Vector2> Outer, Inner;
        /// <summary>Between the lanes and the street, from its front to the lane along the station.</summary>
        public float Island => Through - ToIsland;

        /// <summary>The middle of the square, and how far the street is from there.</summary>
        public readonly float Square, Ahead;
        readonly float _x0, _x1, _front, _near, _far; readonly List<Vector2> _middle = new List<Vector2>(); readonly List<Vector2> _wall; readonly Vector2? _lobby;
        static Vector2 V(float x, float y) => new Vector2(x, y);

        /// <summary>Where it lies on its lot, and what is beside it.</summary>
        struct Site { public float X0, X1, Front, Back, In, Out, Way, Over; public bool Left, First, Joined; public List<Vector2> Wall; public Vector2? Lobby; }

        static Site Beside(Mall m, StationSpec s, Walkways w)
        {
            if (m == null || !m.IsForecourt) throw new ArgumentException("forecourt"); m.Place(s, out float x0, out float x1, out float z0, out _); float front = (s.Head ? ModernStation.HeadLot : m.Deep) * 4f, wide = x1 - x0; bool first = m.Side > 0 != m.Left, joined = !s.Head && w != null; float over = s.Head ? 1.3f : 0.8f;
            if (joined) { over = 0f; foreach (Vector3 p in w.Squares[0]) { float x = m.Left ? x1 - p.X : p.X - x0; over = MathF.Max(over, first ? -x : x - wide); } over += 0.2f; }      // with the square in one piece
            return new Site { X0 = x0, X1 = x1, Front = front, Back = front - z0, Left = m.Left, In = m.Left ? m.ReachHigh : m.ReachLow, Out = m.Left ? m.ReachLow : m.ReachHigh, Way = m.ReachWay, First = first, Joined = joined, Over = over, Wall = w == null || s.Head ? null : m.Wall(s, w) };
        }

        /// <summary>w: the station's ways, for where its walls are; without them the paving ends with the lot.</summary>
        public Forecourt(Mall m, StationSpec s, Walkways w = null) : this(Beside(m, s, w)) { }

        /// <summary>The one that is added later: right on the street, its square at the end where one drives in, a waiting hall behind that.</summary>
        public Forecourt(Annex a) : this(new Site
        {
            X0 = a.Left ? -a.HalfX + 0.5f : a.HalfX - 0.5f - a.Run, X1 = a.Left ? -a.HalfX + 0.5f + a.Run : a.HalfX - 0.5f, Front = a.HalfZ, Back = a.HalfZ * 2f - Annex.Hedge, Left = a.Left, First = true, Joined = true, Over = a.HalfX * 2f - a.Run - 0.7f,
            Lobby = new Vector2(-6.2f, a.HalfZ * 2f - Annex.Hedge - Annex.HallDeep(a) + 0.35f),
        }) { }

        Forecourt(Site at)
        {
            _x0 = at.X0; _x1 = at.X1; _front = at.Front; Left = at.Left; _lobby = at.Lobby;
            Wide = _x1 - _x0; Back = at.Back; float walk = Back < 19f ? 5.5f : Back < 27f ? 8f : Back < 35f ? 10.5f : 13f; Kerb = Back - walk; Through = Kerb - ToKerb; Platform = MathF.Min(3.7f, walk - 1.6f); In = at.In; Out = at.Out;
            bool first = at.First; First = first; Ahead = at.Way > 0f ? at.Way : first ? In : Out; Square = first ? -8.5f : Wide + 8.5f; Joined = at.Joined; _near = first ? at.Over : 0.4f; _far = first ? 0.4f : at.Over;

            float e = -MathF.Max(0f, In - Rotary.Spare), f = -MathF.Max(0f, Out - Rotary.Spare), arc = MathF.Min(Arc, (Wide - 2f * Leg - LeastRun) / 2f), r0 = MathF.Min(arc, Through - e), r1 = MathF.Min(arc, Through - f), a0 = r0, a1 = r1; Run0 = Leg + r0; Run1 = Wide - Leg - r1; int node = 0;
            void Add(Vector2 a, Vector2 b, Vector2 c, Vector2 d, bool bay = false) => Lanes.Add(new Lane { A = a, B = b, C = c, D = d, From = node, To = ++node, Bay = bay }); void Straight(Vector2 a, Vector2 d, bool bay = false) => Add(a, Vector2.Lerp(a, d, 1f / 3f), Vector2.Lerp(a, d, 2f / 3f), d, bay);
            // a leg that would be very short is one piece with the arc
            if (Through - e - a0 < 5.5f) a0 = Through - e; if (Through - f - a1 < 5.5f) a1 = Through - f; const float k = 0.5523f; float v0 = Through - a0, v1 = Through - a1;
            if (v0 > e + 0.1f) Straight(V(Leg, e), V(Leg, v0)); Add(V(Leg, v0), V(Leg, v0 + 0.92f * (a0 - r0) + k * r0), V(Run0 - k * r0, Through), V(Run0, Through));
            Straight(V(Run0, Through + Aside), V(Run1, Through + Aside), true);     // told by the line between its two lanes; the one that goes on is where the arcs end
            float u = Wide - Leg; Add(V(Run1, Through), V(Run1 + k * r1, Through), V(u, v1 + 0.92f * (a1 - r1) + k * r1), V(u, v1)); if (v1 > f + 0.1f) Straight(V(u, v1), V(u, f));

            // the asphalt: along the middle of the lane, wider beside the bay, and at the street with round corners
            const int steps = 12; var share = new List<float>(); void Go(Vector2 p, float t) { if (_middle.Count > 0 && Vector2.Distance(_middle[_middle.Count - 1], p) < 0.02f) return; _middle.Add(p); share.Add(t); }
            Vector2 On(Lane l, float t) => At(l, t); int turn0 = Lanes.FindIndex(l => l.Bay) - 1, turn1 = turn0 + 2; float mouth0 = -In, mouth1 = -Out;
            foreach (float q in Mouth) if (mouth0 + q < v0 - 0.3f) Go(V(Leg, mouth0 + q), 0f); for (int i = 0; i <= steps; i++) { float t = i / (float)steps; Go(On(Lanes[turn0], t), t * t * (3f - 2f * t)); }
            for (int i = 0; i <= steps; i++) { float t = i / (float)steps; Go(On(Lanes[turn1], t), 1f - t * t * (3f - 2f * t)); } for (int i = Mouth.Length - 1; i >= 0; i--) if (mouth1 + Mouth[i] < v1 - 0.3f) Go(V(u, mouth1 + Mouth[i]), 0f);
            float Flare(int i, float r) { Vector2 p = _middle[i]; float d = p.Y + (p.X < Wide / 2f ? In : Out); return share[i] > 0.6f || d >= r ? 0f : r - MathF.Sqrt(MathF.Max(0f, r * r - (r - d) * (r - d))); }
            Outer = Beside(i => HalfLeg + (ToKerb - HalfLeg) * share[i] + Flare(i, 1.8f)); Inner = Beside(i => -HalfLeg - (ToIsland - HalfLeg) * share[i] - Flare(i, 2.6f)); _share = share; _flare = Flare;

            // the last ten metres of the bay are for taxis
            float run = Run1 - Run0; Taxi = Run1 - 3.6f; int n = 1 + Math.Max(0, (int)MathF.Floor((run - 24.1f) / 14.5f)); Buses = new float[n]; for (int i = 0; i < n; i++) Buses[i] = Run0 + 9.5f + (n == 1 ? 0f : i * MathF.Min(18f, (run - 24.1f) / (n - 1)));
            _wall = at.Wall;
        }

        static readonly float[] Mouth = { 0f, 0.12f, 0.4f, 0.85f, 1.4f, 2.0f, 2.6f, 4f }; readonly List<float> _share; readonly Func<int, float, float> _flare;

        List<Vector2> Beside(Func<int, float> by)
        {
            var r = new List<Vector2>(); Vector2 Side(int i) { Vector2 t = Vector2.Normalize(_middle[i + 1] - _middle[i]); return V(-t.Y, t.X); }
            for (int i = 0; i < _middle.Count; i++) { Vector2 a = Side(Math.Max(0, i - 1)), c = Side(Math.Min(_middle.Count - 2, i)); r.Add(_middle[i] + Vector2.Normalize(a + c) * by(i)); } return r;
        }

        /// <summary>The outer edge, so far away from the lanes; the inner one, so far into the island.</summary>
        public List<Vector2> OuterBy(float d) => Beside(i => HalfLeg + (ToKerb - HalfLeg) * _share[i] + _flare(i, 1.8f) + d);
        public List<Vector2> InnerBy(float d) => Beside(i => -HalfLeg - (ToIsland - HalfLeg) * _share[i] - _flare(i, 2.6f) - d);

        public static Vector2 At(Lane l, float t) { float u = 1f - t; return l.A * (u * u * u) + l.B * (3f * u * u * t) + l.C * (3f * u * t * t) + l.D * (t * t * t); }

        /// <summary>In the frame of the lot.</summary>
        public Vector3 At(Vector2 p, float y = 0f) => new Vector3(Left ? _x1 - p.X : _x0 + p.X, y, _front - p.Y);
        public Vector3 At(float x, float y, float high = 0f) => At(V(x, y), high);
        /// <summary>The other way round.</summary>
        public Vector2 Here(Vector3 p) => V(Left ? _x1 - p.X : p.X - _x0, _front - p.Z);
        /// <summary>Added to a station later, not beside one.</summary>
        public bool Lone => _lobby != null;
        /// <summary>Which way one drives past the station, 1 = to the right as seen from it.</summary>
        public int Way => Left ? -1 : 1;
        /// <summary>How a thing has to be turned for its own front to look to larger X and Y.</summary>
        public float Look(float x, float y) => MathF.Atan2(Way * x, -y);
        /// <summary>The edge of the street, seen from the front of the lot: it need not run along it.</summary>
        public float Street(float x)
        {
            if (First ? x < Leg : x > Wide - Leg) { float at = First ? Leg : Wide - Leg, t = Math.Clamp((x - at) / (Square - at), 0f, 1.6f); return -MathF.Max(0f, (First ? In : Out) * (1f - t) + Ahead * t); }
            return -MathF.Max(0f, In + (Out - In) * (x - Leg) / (Wide - 2f * Leg));
        }

        /// <summary>The square lies at the end where one drives in; and its paving is one with that of the forecourt.</summary>
        public readonly bool First, Joined;

        /// <summary>The wall of the station, or as far as the paving goes where there is none.</summary>
        public float Rear(float x)
        {
            const float most = Mall.Behind + 7f; if (_wall == null) return Back; float best = -1f; float q = At(x, 0f).X;
            for (int i = 1; i < _wall.Count; i++) { Vector2 a = _wall[i - 1], c = _wall[i]; if (q < MathF.Min(a.X, c.X) || q > MathF.Max(a.X, c.X) || MathF.Abs(c.X - a.X) < 1e-4f) continue; float z = a.Y + (c.Y - a.Y) * (q - a.X) / (c.X - a.X), v = _front - z; best = best < 0f ? v : MathF.Min(best, v); }
            return best < 0f ? Back + Mall.Behind : Math.Clamp(best, Back - 1f, Back + most);
        }

        /// <summary>What the wheels roll on.</summary>
        public List<Vector2> Asphalt()
        {
            var r = new List<Vector2>(); Vector2 Down(Vector2 p) => V(p.X, p.Y - 0.3f); r.Add(Down(Outer[0])); r.AddRange(Outer); r.Add(Down(Outer[Outer.Count - 1])); r.Add(Down(Inner[Inner.Count - 1])); for (int i = Inner.Count - 1; i >= 0; i--) r.Add(Inner[i]); r.Add(Down(Inner[0])); return r;
        }

        /// <summary>All that is paved for people, the square too, from the street round the lanes to the walls of the station.</summary>
        public List<Vector2> Paving()
        {
            List<Vector2> r = OuterBy(Stone * 0.5f); float a = -_near, c = Wide + _far; r[0] = V(MathF.Max(r[0].X, a + 0.12f), r[0].Y); r[r.Count - 1] = V(MathF.Min(r[r.Count - 1].X, c - 0.12f), r[r.Count - 1].Y);
            r.Add(V(c, Street(c))); int n = (int)MathF.Ceiling((c - a) / 4f); for (int i = 0; i <= n; i++) { float x = c + (a - c) * i / n; r.Add(V(x, Rear(x) + 0.2f)); } r.Add(V(a, Street(a))); return r;
        }

        /// <summary>The island, so far inside its stones. null: too narrow.</summary>
        public List<Vector2> Green(float inside)
        {
            List<Vector2> r = InnerBy(inside); float Edge(float x) => Street(x) + GardenFront + inside; r.RemoveAll(p => p.Y < Edge(p.X) + 0.06f); if (r.Count < 3) return null; Vector2 a = r[0], c = r[r.Count - 1]; r.Add(V(c.X, Edge(c.X))); r.Add(V(a.X, Edge(a.X))); return r;
        }

        /// <summary>Is a place on the island, so far from its edge?</summary>
        public bool OnIsland(Vector2 p, float margin) => Inside(Green(0f), p, margin);
        static bool Inside(List<Vector2> a, Vector2 p, float margin)
        {
            bool In(Vector2 q) { bool r = false; for (int i = 0, j = a.Count - 1; i < a.Count; j = i++) if (a[i].Y > q.Y != a[j].Y > q.Y && q.X < (a[j].X - a[i].X) * (q.Y - a[i].Y) / (a[j].Y - a[i].Y) + a[i].X) r = !r; return r; }
            for (int k = 0; k < 12; k++) if (!In(p + margin * V(MathF.Cos(k * 0.5236f), MathF.Sin(k * 0.5236f)))) return false; return In(p);
        }
        /// <summary>Clear of the asphalt by so much, and off it.</summary>
        public bool Off(Vector2 p, float margin) { List<Vector2> a = Asphalt(); for (int k = 0; k < 12; k++) if (Hit(a, p + margin * V(MathF.Cos(k * 0.5236f), MathF.Sin(k * 0.5236f)))) return false; return !Hit(a, p); }
        static bool Hit(List<Vector2> a, Vector2 q) { bool r = false; for (int i = 0, j = a.Count - 1; i < a.Count; j = i++) if (a[i].Y > q.Y != a[j].Y > q.Y && q.X < (a[j].X - a[i].X) * (q.Y - a[i].Y) / (a[j].Y - a[i].Y) + a[i].X) r = !r; return r; }

        /// <summary>Where the clock stands on the island, and the name of the station; null where there is no room.</summary>
        public Vector2? ClockAt => Island > 7.5f ? V(First ? Run0 + 1.5f : Run1 - 1.5f, Island - 3.4f) : (Vector2?)null;
        public bool Crossings => Through - MathF.Max(Street(Leg), Street(Wide - Leg)) >= 7.5f;
        public float GardenFront => Crossings ? 3.25f : 0.25f;
        public Vector2? NameAt { get { float m = Wide / 2f, d = Street(m) + GardenFront + 0.9f; return Island - d < 1.6f ? (Vector2?)null : V(m, d); } }

        /// <summary>The platform from its beginning to its end; both ends slope down to the paving.</summary>
        public float Deck0 => Run0 - 0.2f;
        public float Deck1 => Run1 + 0.2f;

        /// <summary>From where people come out of the station to the platform there is a roof: the corner of it on the square. null: they come out right beside it.</summary>
        public Vector2? From(Walkways w)
        {
            if (_lobby != null) return _lobby; if (w.Squares.Count == 0) return null; Vector3[] q = w.Squares[0]; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue; foreach (Vector3 p in q) { x0 = MathF.Min(x0, p.X); x1 = MathF.Max(x1, p.X); z0 = MathF.Min(z0, p.Z); }
            Vector3? best = null; void Try(Vector3 p) { if (MathF.Abs(p.Y) < 0.4f && p.X > x0 && p.X < x1 && p.Z > z0 - 2.5f && p.Z < z0 + 9f && (best == null || p.Z > best.Value.Z)) best = p; } for (int i = 0; i < w.OnWays; i++) { Try(w.Ways[i].A); Try(w.Ways[i].D); }
            return best == null ? (Vector2?)null : Here(best.Value);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>A part of the game's own on the ground, and which way it looks.</summary>
        public struct Thing { public string Name; public Vector3 P; public float Heading; }
        /// <summary>A line on the street or a hedge.</summary>
        public struct Strip { public string Name; public Vector3 A, B, C, D; }
        public readonly List<Thing> Things = new List<Thing>(); public readonly List<Strip> Strips = new List<Strip>(); public readonly List<(string Name, Vector3[] Outline)> Covers = new List<(string, Vector3[])>();
        /// <summary>So many of the ways are the station's own, the others lead to the buses; the places those pass.</summary>
        public int OnWays { get; private set; }
        public int ToBusNodes { get; private set; } = 2;

        public const string Lawn = "Grass Surface 01", Hedge = "HedgeLow Placeholder", Tree = "TreeCityRandom01", Bush = "BushCityRandom01", Bloom = "FlowerBushCity01", StreetLight = "StreetlightSingle02", TwinLight = "StreetlightDouble02", ParkLight = "LightpoleParkRandom01",
            Bench = "GardenBenchRandom01", Bin = "Trashbin01", Racks = "BikeRackRandom01", BusSign = "TransportationLogoGround01", TaxiSign = "TaxiLogoGround01", Fountain = "LargeFountain01", Bollard = "BollardRandom01", Zebra = "EU Crosswalk Lane 2", EdgeLine = "EU Highway Edge Line", BayLine = "EU Car Bay Line";
        public static readonly string[] AllThings = { Tree, Bush, Bloom, StreetLight, TwinLight, ParkLight, Bench, Bin, Racks, BusSign, TaxiSign, Fountain, Bollard }, AllStrips = { Hedge, Zebra, EdgeLine, BayLine }, AllCovers = { Lawn };

        /// <summary>s is null for what is added to a station later.</summary>
        void Turn(StationSpec s, Forecourt f)
        {
            bool head = s != null && s.Head, fence = s != null && !s.Head && !s.Elevated;
            OnWays = Ways.Count; const float deck = Forecourt.Deck;
            foreach (Forecourt.Lane l in f.Lanes) Drives.Add(new Way { A = f.At(l.A), B = f.At(l.B), C = f.At(l.C), D = f.At(l.D), From = l.From, To = l.To, Bay = l.Bay });
            float stop = f.Through + 2f * Forecourt.Aside; foreach (float x in f.Buses) Buses.Add(new Place { P = f.At(x, stop) }); Taxis.Add(new Place { P = f.At(f.Taxi, stop) });
            Vector3[] Lot(List<Vector2> p) => p.ConvertAll(q => f.At(q)).ToArray(); Streets.Add(Lot(f.Asphalt())); Floors.Add(Lot(f.Paving())); for (int i = f.Joined ? 1 : 0; i < Squares.Count; i++) Floors.Add(Squares[i]); List<Vector2> green = f.Green(Forecourt.Stone * 0.5f); if (green != null) Covers.Add((Lawn, Lot(green)));
            float d0 = f.Kerb + 0.45f, d1 = f.Kerb + f.Platform - 0.55f; Kerbs.Add(new[] { f.At(f.Deck0 + 0.5f, d0, deck), f.At(f.Deck1 - 0.5f, d0, deck), f.At(f.Deck1 - 0.5f, d1, deck), f.At(f.Deck0 + 0.5f, d1, deck) });

            // what is put first keeps its place
            var taken = new List<(Vector2 At, float R)>(); static float Size(string name) => name == Tree ? 0.95f : name == Fountain ? 6.2f : name == Bush || name == Bloom ? 0.95f : name == Bench ? 1.1f : name == Racks ? 0.45f : 0.3f;
            bool Put(string name, float x, float y, float lx, float ly, float up = 0f) { var at = new Vector2(x, y); float r = Size(name); if (taken.Exists(o => Vector2.Distance(o.At, at) < o.R + r)) return false; taken.Add((at, r)); Things.Add(new Thing { Name = name, P = f.At(x, y, up), Heading = f.Look(lx, ly) }); return true; }
            if (f.ClockAt is Vector2 clock) taken.Add((clock, 1.1f)); if (f.NameAt is Vector2 plate) for (float x = -3.6f; x < 3.7f; x += 0.9f) taken.Add((plate + new Vector2(x, 0f), 0.75f));
            void Run(string name, Vector2 a, Vector2 d) => Strips.Add(new Strip { Name = name, A = f.At(a), B = f.At(Vector2.Lerp(a, d, 1f / 3f)), C = f.At(Vector2.Lerp(a, d, 2f / 3f)), D = f.At(d) }); Vector2 V(float x, float y) => new Vector2(x, y);

            // on the street: the edge of the island, the line of the bay, and where people on the street's own pavement cross
            Run(EdgeLine, V(f.Run0, f.Island + 0.28f), V(f.Run1, f.Island + 0.28f)); Run(BayLine, V(f.Run0 + 0.6f, f.Through + Forecourt.Aside), V(f.Run1 - 0.6f, f.Through + Forecourt.Aside));
            CourtAccess(f);
            foreach (Strip path in CourtWalk)
            {
                Vector2 a = f.Here(path.A), d = f.Here(path.D);
                int steps = (int)MathF.Ceiling(Vector2.Distance(a, d) / 0.6f);
                for (int i = 0; i <= steps; i++) taken.Add((Vector2.Lerp(a, d, (float)i / steps), 0.34f));
            }

            // light over the lanes from the island; on the legs from the outside where they are long
            float edge = f.Island - 0.55f; int lights = Math.Max(2, (int)MathF.Round((f.Run1 - f.Run0) / 12.5f) + 1); var lit = new List<float>(); for (int i = 0; i < lights; i++) { float x = f.Run0 + (f.Run1 - f.Run0) * i / (lights - 1); lit.Add(x); Put(StreetLight, x, edge, 0f, 1f); }
            foreach (bool start in new[] { true, false }) { if (head && start == f.First) continue; float x = start ? 0.7f : f.Wide - 0.7f, from = f.Street(x) + 3.5f, to = f.Through - 5f; for (float y = to; y > from; y -= 13f) Put(StreetLight, x, y, start ? 1f : -1f, 0f); }

            // the island: a hedge round it, trees in rows, flowers by the sign
            float c = f.Wide / 2f, front = f.Street(c) + f.GardenFront + 0.65f, deep = edge - front;
            if (green != null)
            {
                const float in_ = 0.75f; float a = f.Run0 + 1f, e = f.Run1 - 1f, back = f.Island - in_ + 0.02f; for (int i = 0; i + 1 < lights; i++) Run(Hedge, V(MathF.Max(a, lit[i] + 0.5f), back), V(MathF.Min(e, lit[i + 1] - 0.5f), back));     // not where the lights stand
                Vector2 Low(float x) => V(x, f.Street(x) + f.GardenFront + in_); float gap = 5.2f; float l0 = Forecourt.Leg + Forecourt.HalfLeg + 3.4f, l1 = f.Wide - l0; if (deep > 2.4f && c - gap - l0 > 3f) { Run(Hedge, Low(l0), Low(c - gap)); Run(Hedge, Low(c + gap), Low(l1)); }
                bool fountain = deep > 14.5f && !head; float middle = (front + edge) / 2f + 0.8f; if (fountain) Put(Fountain, c, middle, 0f, 1f);
                int rows = deep < 6.5f ? 1 : deep < 12.5f ? 2 : deep < 18f ? 3 : 4; float every = rows == 1 ? 7.5f : 8.2f;
                for (int r = 0; r < rows; r++)
                {
                    float y = rows == 1 ? front + deep * 0.52f : front + 2.4f + (deep - 5.0f) * r / (rows - 1); int n = (int)((f.Wide - 2f * Forecourt.Leg - 8f) / every);
                    for (int i = 0; i <= n; i++)
                    {
                        float x = c + (i - n / 2f) * every + (r % 2 == 1 ? every / 2f : 0f); Vector2 p = V(x, y); if (!f.OnIsland(p, 2.1f) || MathF.Abs(x - c) < (r == 0 ? 6.4f : 2.8f) && (r == 0 || deep > 9f && r == 1) || fountain && Vector2.Distance(p, V(c, middle)) < 9.2f || lit.Exists(q => MathF.Abs(q - x) < 1.7f && MathF.Abs(y - edge) < 2f) || f.ClockAt is Vector2 o && Vector2.Distance(o, p) < 3.2f) continue; Put(Tree, x, y, i % 2 == 0 ? 1f : -1f, r % 2 == 0 ? 0.6f : -0.3f);
                        foreach (int g in new[] { -1, 1 }) { Vector2 q = V(x + g * 2.6f, y + (i % 2 == 0 ? 0.5f : -0.4f)); if (f.OnIsland(q, 1.5f)) Put(g > 0 ? Bush : Bloom, q.X, q.Y, g, i % 3 - 1f); }
                    }
                }
                foreach (float x in new[] { -3.3f, -2.1f, 2.1f, 3.3f }) if (f.OnIsland(V(c + x, front + 1.9f), 0.8f)) Put(Bloom, c + x, front + 1.9f, x, 1f);
                if (fountain) for (int i = 0; i < 12; i++) { float t = (i + 0.5f) * MathF.PI / 6f; Vector2 p = V(c + 7.3f * MathF.Cos(t), middle + 7.3f * MathF.Sin(t)); if (f.OnIsland(p, 1f)) Put(i % 2 == 0 ? Bloom : Bush, p.X, p.Y, MathF.Cos(t), MathF.Sin(t)); }
            }

            // where people walk: signs, seats, light and trees along the station, always clear of the way to the platform
            foreach (float x in f.Buses) Put(BusSign, x + 1.3f, f.Kerb + 0.62f, 0f, -1f, deck); Put(TaxiSign, f.Taxi + 1.6f, f.Kerb + 0.62f, 0f, -1f, deck);
            float open = f.Kerb + f.Platform + 0.4f; bool Free(float x, float y, float r) => s == null ? f.Off(V(x, y), r) : f.Rear(x - 1.5f) > y + r && f.Rear(x) > y + r && f.Rear(x + 1.5f) > y + r && f.Off(V(x, y), r);
            float row = MathF.Max(open + 2.6f, f.Back - 1.6f); int count = (int)((f.Wide - 5f) / 9f);
            for (int i = 0; i <= count; i++)
            {
                float x = 2.5f + (f.Wide - 5f) * i / count; if (Free(x, row, 2.8f)) { Put(Tree, x, row, i % 2 == 0 ? 0.8f : -0.8f, 0.6f); } if (i == count) break; float m = x + (f.Wide - 5f) / count / 2f;
                if (Free(m, row, 1.2f)) { if (i % 3 == 1) Put(ParkLight, m, row, 0f, -1f); else { Put(Bench, m, row, 0f, -1f); Put(Bin, m + 1.7f, row, 0f, -1f); } }
            }
            // racks for bicycles at the far end, away from the square
            float far = f.First ? f.Wide - 0.7f : 0.7f; for (int i = 0; i < 6; i++) { float y = f.Kerb - 1f + i * 1.0f; if (y < row - 2.6f && Free(far, y, 1.0f) && f.Rear(far) > y + 2.4f /* the fence of a platform stands before that line */) Put(Racks, far, y, 0f, 1f); }

            // the square: posts towards the street but for the way in, and light
            if (f.Joined) { for (float x = -7.2f; x < 7.3f; x += 1.6f) if (MathF.Abs(x) > 2.2f) Put(Bollard, f.Square + x, f.Street(f.Square + x) + 0.7f, 0f, 1f); foreach (float x in new[] { -6.2f, 6.2f }) Put(ParkLight, f.Square + x, 5.0f, 0f, 1f); }
            if (s == null)
            {
                // trees with seats on both sides of the way in; grass and a hedge along the back of the lot
                for (float y = 9.2f; y < f.Kerb - 2.6f; y += 7.5f) foreach (int g in new[] { -1, 1 }) { Put(Tree, f.Square + g * 5.6f, y, g, 0.5f); Put(Bench, f.Square + g * 5.6f, y + 2.6f, -g, 0f); Put(g > 0 ? Bloom : Bush, f.Square + g * 5.6f, y - 1.9f, g, 1f); }
                float a = f.Square - 7.6f, e = f.Wide + 0.2f, b0 = f.Back + 0.35f, b1 = f.Back + Annex.Hedge - 0.15f; Covers.Add((Lawn, new[] { f.At(a, b0), f.At(a, b1), f.At(e, b1), f.At(e, b0) })); int n = (int)MathF.Round((e - a) / 8f); for (int i = 0; i < n; i++) Run(Hedge, V(a + 0.3f + (e - a - 0.6f) * i / n, (b0 + b1) / 2f), V(a + 0.3f + (e - a - 0.6f) * (i + 1) / n - 0.02f, (b0 + b1) / 2f));
            }
            // a hedge before the fence of the platforms, not before the hall
            if (fence) { const float piece = 5f; for (float x = 2.5f; x + piece < f.Wide - 2f; x += piece + 0.02f) { float a = f.Rear(x), d = f.Rear(x + piece / 2f), g = f.Rear(x + piece); if (MathF.Abs(a - d) < 0.9f && MathF.Abs(g - d) < 0.9f && MathF.Min(a, g) > row + 3.2f && d < f.Back + 12f) Run(Hedge, V(x, a - 0.75f), V(x + piece, g - 0.75f)); } }

            // from the square onto the platform, along the kerb
            float ahead = f.Kerb + 1.5f; Vector3 end = f.At(f.First ? f.Deck0 + 1.0f : f.Deck1 - 1.0f, ahead, deck); float near = -float.MaxValue; int way = f.First ? -1 : 1; foreach (Vector3 p in Squares[0]) near = MathF.Max(near, -way * f.Here(p).X); Vector2 begin = V(-way * (near - 1.2f), ahead);
            void Go(params Vector3[] line) { int from = Node(); for (int i = 1; i < line.Length; i++) { int to = Node(); Ways.Add(new Way { A = line[i - 1], B = Vector3.Lerp(line[i - 1], line[i], 1f / 3f), C = Vector3.Lerp(line[i - 1], line[i], 2f / 3f), D = line[i], From = from, To = to }); from = to; } ToBuses = true; ToBusNodes = line.Length; }
            for (int i = 0; i < 16 && !ToBuses; i++) { Vector3 q = f.At(V(begin.X, ahead + (i % 2 == 0 ? i : -i - 1) * 0.25f)); if (Rotary.Inside(Squares[0], q, 0.3f)) Go(q, end); }
            // the square ends farther forward: round the corner of the hall
            for (float y = ahead - 4f; y > 0.5f && !ToBuses; y -= 0.25f) { Vector3 q = f.At(V(begin.X, y)); float x = f.First ? 1.55f : f.Wide - 1.55f; if (Rotary.Inside(Squares[0], q, 0.4f)) Go(q, f.At(x, y), f.At(x, ahead), end); }
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The stones along the lanes, the platform, its roof and the roof from the station to it, and the station's name on the island. Everything else there is the game's own.</summary>
        static void Turning(MeshBuilder b, Forecourt f, Walkways w)
        {
            const float deck = Forecourt.Deck, stone = Forecourt.Stone; float k = f.Kerb, s0 = f.Deck0, s1 = f.Deck1, deep = f.Platform;
            void Bx(float x0, float x1, float d0, float d1, float y0, float y1, Mat m, float bevel = 0f) { Vector3 p = f.At(x0, d0), q = f.At(x1, d1); b.Box(MathF.Min(p.X, q.X), MathF.Max(p.X, q.X), y0, y1, MathF.Min(p.Z, q.Z), MathF.Max(p.Z, q.Z), m, bevel); }
            void Flat(float x0, float x1, float d0, float d1, float h, Mat m, int up = 1) { Vector3 p = f.At(x0, d0, h), q = f.At(x1, d1, h); b.Quad(p, P(q.X, h, p.Z), q, P(p.X, h, q.Z), Vector3.UnitY * up, m); }
            void Four(Vector3 a, Vector3 c, Vector3 d, Vector3 e, Mat m) { Vector3 n = Vector3.Normalize(Vector3.Cross(c - a, d - a)); if (n.Y < 0f) n = -n; b.Quad(a, c, d, e, n, m); }

            // a row of stones along an edge, on the side away from the asphalt
            void Stones(List<Vector2> edge, List<Vector2> behind, bool closed = false)
            {
                const float high = Forecourt.StoneHigh, low = -0.35f; int n = closed ? edge.Count : edge.Count - 1;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % edge.Count; Vector2 a = edge[i], c = edge[j], a1 = behind[i], c1 = behind[j]; if (Vector2.Distance(a, c) < 0.02f) continue;
                    Four(f.At(a, high), f.At(c, high), f.At(c1, high), f.At(a1, high), Mat.Coping); void Face(Vector2 p, Vector2 q, Vector2 from) { Vector3 g = f.At((p + q) / 2f) - f.At(from), d = f.At(q) - f.At(p), m = Vector3.Normalize(new Vector3(-d.Z, 0f, d.X)); if (Vector3.Dot(m, g) < 0f) m = -m; b.Quad(f.At(p, low), f.At(q, low), f.At(q, high), f.At(p, high), m, Mat.Concrete); }
                    Face(a, c, (a1 + c1) / 2f); Face(a1, c1, (a + c) / 2f);
                }
            }
            { List<Vector2> a = f.OuterBy(0f), c = f.OuterBy(stone); Stones(a, c); a = f.Green(0f); c = f.Green(stone); if (a != null && c != null && a.Count == c.Count) Stones(a, c, true); }

            // the platform: its edge, a line of blocks one feels underfoot, and slopes down to the paving on the other sides
            const float slope = 0.7f; float back = k + deep; { float a = s0 + slope, e = s1 - slope, d = back - slope; Vector3 A(float x, float y, float h) => f.At(x, y, h); const float g = 0.004f;
                Bx(s0, s1, k, k + 0.32f, -0.35f, deck, Mat.Coping, 0.015f); Flat(a, e, k + 0.32f, d, deck, Mat.Paver); Four(A(a, d, deck), A(e, d, deck), A(s1, back, g), A(s0, back, g), Mat.Paver); Four(A(a, k + 0.32f, deck), A(a, d, deck), A(s0, back, g), A(s0, k + 0.32f, g), Mat.Paver); Four(A(e, k + 0.32f, deck), A(e, d, deck), A(s1, back, g), A(s1, k + 0.32f, g), Mat.Paver);
                if (b.Lod < 2) { Flat(a, e, k + 0.02f, k + 0.12f, deck + 0.004f, Mat.WhiteLine); Flat(a + 0.2f, e - 0.2f, k + 0.72f, k + 1.02f, deck + 0.006f, Mat.Tactile); foreach (float x in f.Buses) Flat(x - 0.15f, x + 0.15f, k + 1.02f, d - 0.1f, deck + 0.006f, Mat.Tactile); } }

            Shelter(); Name(); float c0 = f.Wide / 2f; if (f.ClockAt is Vector2 clock) Clock4(f.At(clock)); if (w.Things.Exists(t => t.Name == Walkways.Fountain)) { Vector3 p = w.Things.Find(t => t.Name == Walkways.Fountain).P; b.Cylinder(p - P(0f, 0.3f, 0f), p + P(0f, 0.05f, 0f), 6.1f, Mat.Coping, 6.1f, 48); }
            if (!f.Joined) Covered(new Vector2(f.First ? -1.5f : f.Wide + 1.5f, 0f), true); else { Vector2? from = f.From(w); if (from != null) Covered(from.Value, false); }

            // A long roof on one row of columns: wood and a line of light over those who wait, glass over the edge where the buses stop.
            void Shelter()
            {
                float x0 = s0 + 0.4f, x1 = s1 - 0.4f, front = k + 0.18f, rear = back + 0.25f, post = back - 0.95f, glass = front + 1.25f; float Rise(float d) => deck + 3.02f + 0.055f * (rear - d); int n = Math.Max(3, (int)MathF.Round((x1 - x0) / 5.2f));
                Plane(x0, x1, glass, rear, 0.15f, Mat.RoofMetal, Mat.Wood); Bx(x0, x1, rear - 0.02f, rear + 0.10f, Rise(rear) - 0.05f, Rise(rear) + 0.20f, Mat.SteelDark, 0.01f); Bx(x0 - 0.02f, x1 + 0.02f, front - 0.05f, front + 0.05f, Rise(front) - 0.06f, Rise(front) + 0.13f, Mat.SteelDark, 0.012f);
                foreach (float x in new[] { x0, x1 }) { Vector3 p = f.At(x, front, Rise(front) + 0.04f), q = f.At(x, rear, Rise(rear) + 0.07f); b.Beam(p, q, 0.07f, 0.24f, Mat.SteelDark); }
                // the glass, between ribs
                Vector3 g0 = f.At(x0, front, Rise(front) + 0.06f), g1 = f.At(x1, front, Rise(front) + 0.06f), g2 = f.At(x1, glass, Rise(glass) + 0.06f), g3 = f.At(x0, glass, Rise(glass) + 0.06f), up = Vector3.Normalize(Vector3.Cross(g3 - g0, g1 - g0)); if (up.Y < 0f) up = -up; b.Quad(g0, g1, g2, g3, up, Mat.GlassFrit); b.Quad(g0 - P(0f, 0.02f, 0f), g1 - P(0f, 0.02f, 0f), g2 - P(0f, 0.02f, 0f), g3 - P(0f, 0.02f, 0f), -up, Mat.GlassFrit);
                int ribs = Math.Max(4, (int)MathF.Round((x1 - x0) / 1.3f)); for (int i = 0; i <= ribs; i++) { float x = x0 + (x1 - x0) * i / ribs; b.Beam(f.At(x, front, Rise(front)), f.At(x, glass, Rise(glass)), 0.045f, 0.09f, Mat.SteelWhite); }
                for (int i = 0; i <= n; i++)
                {
                    float x = x0 + 0.7f + (x1 - x0 - 1.4f) * i / n, top = Rise(post) - 0.02f; Bx(x - 0.16f, x + 0.16f, post - 0.16f, post + 0.16f, deck, deck + 0.05f, Mat.SteelDark, 0.01f); Bx(x - 0.085f, x + 0.085f, post - 0.085f, post + 0.085f, deck, top - 0.12f, Mat.SteelWhite, 0.012f);
                    b.Beam(f.At(x, post, top - 0.14f), f.At(x, front + 0.12f, Rise(front + 0.12f) - 0.05f), 0.10f, 0.26f, Mat.SteelWhite, 0.07f, 0.09f); b.Beam(f.At(x, post, top - 0.14f), f.At(x, rear - 0.10f, Rise(rear - 0.10f) - 0.05f), 0.10f, 0.26f, Mat.SteelWhite, 0.07f, 0.09f); if (i == n) break;
                    // glass behind those who wait, with a seat before every other one
                    float z = x0 + 0.7f + (x1 - x0 - 1.4f) * (i + 1) / n, m = (x + z) / 2f; if (i % 3 != 2) { int panes = 3; for (int j = 0; j < panes; j++) { float p0 = x + 0.16f + (z - x - 0.32f) * j / panes, p1 = x + 0.16f + (z - x - 0.32f) * (j + 1) / panes; Vector3 a = f.At(p0 + 0.03f, post, deck + 0.22f), e = f.At(p1 - 0.03f, post, deck + 0.22f), t = P(0f, 1.95f, 0f); b.Quad(a, e, e + t, a + t, Vector3.UnitZ, Mat.Glass); Bx(p1 - 0.022f, p1 + 0.022f, post - 0.03f, post + 0.03f, deck + 0.16f, deck + 2.2f, Mat.SteelDark); } Bx(x + 0.1f, z - 0.1f, post - 0.03f, post + 0.03f, deck + 0.14f, deck + 0.21f, Mat.SteelDark); Bx(x + 0.1f, z - 0.1f, post - 0.03f, post + 0.03f, deck + 2.17f, deck + 2.23f, Mat.SteelDark); }
                    if (i % 3 == 0) { Vector3 p = f.At(m - 1.5f, post - 0.70f), q = f.At(m + 1.5f, post - 0.22f); Vector3 at = (p + q) / 2f; b.Thing(Walkways.Bench, P(at.X, deck, at.Z), Vector3.UnitZ); }
                }
                float line = (glass + rear) / 2f - 0.2f, l = Rise(line) - 0.03f; Bx(x0 + 0.4f, x1 - 0.4f, line - 0.05f, line + 0.05f, l, l + 0.04f, Mat.SteelDark); Flat(x0 + 0.42f, x1 - 0.42f, line - 0.032f, line + 0.032f, l - 0.004f, Mat.LedWarm, -1); b.LampRow(f.At(x0 + 0.5f, line, l - 0.25f), f.At(x1 - 0.5f, line, l - 0.25f), 6f, 0.9f);
                // what stops where: a board across the way, read from both sides
                void Board(float x, Vector4 name) { float d = k + 1.55f, y = deck + 2.38f; Bx(x - 0.05f, x + 0.05f, d - 0.56f, d + 0.56f, y, y + 0.56f, Mat.SteelDark, 0.01f); foreach (float o in new[] { -0.40f, 0.40f }) Bx(x - 0.015f, x + 0.015f, d + o - 0.015f, d + o + 0.015f, y + 0.5f, Rise(d + o), Mat.SteelDark); foreach (int g in new[] { -1, 1 }) b.SignFace(f.At(x, d, y + 0.28f) + P(g * 0.055f, 0f, 0f), P(g, 0f, 0f), 1.04f, 0.52f, name); }
                foreach (float x in f.Buses) Board(x - 0.6f, SignBus); Board(f.Taxi - 0.4f, SignTaxi);

                void Plane(float a, float c, float d0, float d1, float thick, Mat top, Mat under)
                {
                    Vector3 p0 = f.At(a, d0, Rise(d0)), p1 = f.At(c, d0, Rise(d0)), p2 = f.At(c, d1, Rise(d1)), p3 = f.At(a, d1, Rise(d1)), t = P(0f, thick, 0f), v = Vector3.Normalize(Vector3.Cross(p3 - p0, p1 - p0)); if (v.Y < 0f) v = -v;
                    b.Quad(p0, p1, p2, p3, -v, under); b.SwapUV = true; b.Quad(p0 + t, p1 + t, p2 + t, p3 + t, v, top); b.SwapUV = false; b.Quad(p0, p1, p1 + t, p0 + t, Vector3.UnitZ, Mat.SteelDark);
                }
            }

            // A slim roof from the doors of the station to the platform: out to the line of the platform, then along it.
            void Covered(Vector2 at, bool door)
            {
                const float half = 1.35f, high = 2.95f, thick = 0.16f; float line = k + 1.55f, x = at.X, end = f.First ? s0 + 0.35f : s1 - 0.35f; int g = f.First ? 1 : -1; if (g * (end - x) < 4f) return; float top = MathF.Max(at.Y - 0.2f, line + half);
                void Piece(float a, float c, float d0, float d1, bool along)
                {
                    float x0 = MathF.Min(a, c), x1 = MathF.Max(a, c); if (x1 - x0 < 0.3f || d1 - d0 < 0.3f) return; Bx(x0, x1, d0, d1, high, high + thick, Mat.SteelWhite, 0.02f); Bx(x0 + 0.22f, x1 - 0.22f, d0 + 0.22f, d1 - 0.22f, high + thick, high + thick + 0.07f, Mat.RoofMetal); b.SwapUV = along; Flat(x0 + 0.06f, x1 - 0.06f, d0 + 0.06f, d1 - 0.06f, high - 0.004f, Mat.Wood, -1); b.SwapUV = false;
                    float m = along ? (d0 + d1) / 2f : (x0 + x1) / 2f; if (along) Flat(x0 + 0.3f, x1 - 0.3f, m - 0.03f, m + 0.03f, high - 0.012f, Mat.LedWarm, -1); else Flat(m - 0.03f, m + 0.03f, d0 + 0.3f, d1 - 0.3f, high - 0.012f, Mat.LedWarm, -1);
                }
                float u0 = door ? x : x - g * half, u1 = x + g * half; if (door) Doors(x, line, g); if (top - line > half + 0.6f) Piece(u0, u1, line + half, top, false); Piece(u0, end, line - half, line + half, true);
                // columns along both sides that keep the way free
                void Post(float px, float d) { if (!f.Off(new Vector2(px, d), 0.4f)) return; Bx(px - 0.06f, px + 0.06f, d - 0.06f, d + 0.06f, -0.3f, high, Mat.SteelDark, 0.01f); }
                float length = MathF.Abs(end - u0); int n = Math.Max(2, (int)MathF.Round(length / 4.8f)); for (int i = 0; i <= n; i++) { float px = u0 + g * (0.2f + (length - 0.4f) * i / n); Post(px, line + half - 0.16f); if (i == 0) Post(px, line - half + 0.16f); }
                if (top - line > half + 3f) { int r = Math.Max(1, (int)MathF.Round((top - line - half) / 4.8f)); for (int i = 1; i <= r; i++) { float d = line + half + (top - line - half - 0.2f) * i / r; Post(u0 + g * 0.16f, d); Post(u1 - g * 0.16f, d); } b.LampRow(f.At(x, line + half, high - 0.25f), f.At(x, top, high - 0.25f), 6f, 0.7f); }
                b.LampRow(f.At(u1, line, high - 0.25f), f.At(end, line, high - 0.25f), 6f, 0.7f);
            }

            // glazed doors in the side of the hall, in a frame that stands out from it
            void Doors(float x, float d, int g)
            {
                const float half = 1.9f, high = 2.75f; Bx(x, x + g * 0.35f, d - half, d + half, high, high + 0.30f, Mat.SteelDark, 0.015f); foreach (int h in new[] { -1, 1 }) Bx(x, x + g * 0.35f, d + h * half - 0.12f, d + h * half + 0.12f, -0.2f, high, Mat.SteelDark, 0.015f);
                foreach (int h in new[] { -1, 1 }) { Vector3 a = f.At(x + g * 0.10f, d + h * 0.04f, 0.06f), e = f.At(x + g * 0.10f, d + h * (half - 0.16f), 0.06f), t = P(0f, high - 0.1f, 0f); b.Quad(a, e, e + t, a + t, Vector3.Normalize(f.At(x + g, 0f) - f.At(x, 0f)), Mat.Glass); Bx(x + g * 0.08f, x + g * 0.13f, d + h * 0.02f, d + h * 0.09f, 0.05f, high, Mat.Alu); Bx(x + g * 0.08f, x + g * 0.13f, d + h * (half * 0.5f) - 0.03f, d + h * (half * 0.5f) + 0.03f, 0.05f, high, Mat.Alu); }
            }

            // the name of the station on a low wall, seen from the street
            void Name()
            {
                if (!(f.NameAt is Vector2 at)) return; float m = at.X, d = at.Y; const float half = 3.6f; Bx(m - half - 0.25f, m + half + 0.25f, d - 0.30f, d + 0.36f, -0.3f, 0.22f, Mat.Coping, 0.02f); Bx(m - half, m + half, d - 0.12f, d + 0.16f, 0.22f, 1.22f, Mat.SteelDark, 0.02f); Bx(m - half - 0.03f, m + half + 0.03f, d - 0.15f, d + 0.19f, 1.20f, 1.28f, Mat.SteelWhite, 0.01f);
                if (f.Lone) foreach (int g in new[] { -1, 1 }) b.SignFace(f.At(m, d - 0.126f, 0.71f) + P(g * 1.1f, 0f, 0f), Vector3.UnitZ, 1.7f, 0.85f, g > 0 ? SignBus : SignTaxi);      // it has no name of its own
                else b.NameFace(f.At(m, d - 0.126f, 0.71f), Vector3.UnitZ, 6.8f, 0.85f, false); Flat(m - half + 0.1f, m + half - 0.1f, d - 0.26f, d - 0.20f, 0.225f, Mat.LedWarm); b.Lamp(f.At(m, d - 0.9f, 0.7f), 0.5f);
            }

            // a slim tower with a clock on four sides
            void Clock4(Vector3 foot)
            {
                b.Box(foot.X - 0.55f, foot.X + 0.55f, foot.Y - 0.3f, foot.Y + 0.35f, foot.Z - 0.55f, foot.Z + 0.55f, Mat.Coping, 0.03f); foreach (int g in new[] { -1, 1 }) foreach (int h in new[] { -1, 1 }) b.Box(foot.X + g * 0.27f - 0.06f, foot.X + g * 0.27f + 0.06f, foot.Y + 0.35f, foot.Y + 5.2f, foot.Z + h * 0.27f - 0.06f, foot.Z + h * 0.27f + 0.06f, Mat.SteelDark, 0.01f);
                if (b.Lod == 0) for (float y = 1.2f; y < 5f; y += 0.95f) b.Box(foot.X - 0.30f, foot.X + 0.30f, foot.Y + y, foot.Y + y + 0.05f, foot.Z - 0.30f, foot.Z + 0.30f, Mat.SteelDark); Vector3 c = foot + P(0f, 5.75f, 0f); const float q = 0.58f; b.Box(c.X - q, c.X + q, c.Y - q, c.Y + q, c.Z - q, c.Z + q, Mat.SteelDark, 0.04f); b.Box(c.X - q - 0.12f, c.X + q + 0.12f, c.Y + q, c.Y + q + 0.10f, c.Z - q - 0.12f, c.Z + q + 0.12f, Mat.SteelWhite, 0.02f);
                foreach (Vector3 n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ }) b.SignFace(c + n * (q + 0.006f), n, 1.0f, 1.0f, Clock); b.Lamp(foot + P(0f, 4.6f, 1.0f), 0.8f);
            }
        }
    }
}
