using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What makes the model a station people can use: where trains stop, where passengers wait, the ways from the street
    /// over stairs and concourse to the platforms, and the small squares at the foot of the outside stairs.
    /// The game wants a building with a front: its origin is the middle of the square on the front side, at street level,
    /// facing away from the track. Everything here is given in the building's own coordinates (x right, y up, z to the front).
    /// </summary>
    public sealed partial class Walkways
    {
        public const int LotWidth = 2, LotDepth = 1;    // of the front square, in cells of 8 m
        readonly float SquareZ;                         // its middle along the track; across it, see Layout.SquareX
        /// <summary>How deep a square is, and how shallow the one on the other side may be where a street is near: just room for the foot of the stairs.</summary>
        public const float FullDepth = LotDepth * 8f, LeastDepth = 2.9f;
        /// <summary>The squares in track space (for the front on the right; mirrored on the left).</summary>
        public static float SquareZ0(bool elevated, float extra) => MiddleZ(elevated, extra) - LotWidth * 4f;
        public static float SquareZ1(bool elevated, float extra) => MiddleZ(elevated, extra) + LotWidth * 4f;
        /// <summary>The stairs to the street begin at the end of the hall, so with a longer one ("extra") the square is farther from the middle; before a hall on the ground it stays there.</summary>
        static float MiddleZ(bool elevated, float extra) => elevated ? Viaduct.SquareZ : Layout.SquareZ + extra;

        // of ModernStation
        readonly float HallZ; const float Going = 0.30f, Landing = 1.2f, GateZ = -2.225f;

        public struct Place { /* a stop of the underground */ public bool Subway; public Vector3 P; public float Heading; }                 // Heading: radians, 0 = the building's front, positive to the right
        public struct Way { public Vector3 A, B, C, D; public int From, To; /* of the lanes for wheels: beside this one is another along the kerb, to stop on */ public bool Bay; }           // a Bezier curve between two numbered nodes
        public struct Ground { public Vector3 A, B, C, D; public bool Level; /* begins at the height given, that of a hall's floor on the ground, else on the ground as it is */ }

        public readonly int Front;          // 1: right of the track, -1: left
        public readonly bool Back;          // the other side has a square and a path too

        /// <summary>Where the building goes: map coordinates and heading.</summary>
        public readonly Vector3 Origin; public readonly float Heading;
        /// <summary>Where the model goes in the building (the model is made in the frame of the track's middle).</summary>
        public readonly Vector3 ModelAt; public readonly float ModelTurn;

        public readonly List<Place> Stops = new List<Place>();
        public readonly List<Vector3[]> Waiting = new List<Vector3[]>();    // platform outlines
        public readonly List<Vector3[]> Squares = new List<Vector3[]>();    // front first
        public readonly List<Place> Doors = new List<Place>();              // where people may appear or go to, on the front square
        public readonly List<Way> Ways = new List<Way>();                   // stairs and concourse
        /// <summary>How wide the lane of each of the Ways is to be, in metres, see Elbow; null: all as wide as can be.</summary>
        public int[] Widths;
        /// <summary>A square of this one lies on the pavement of a road: only Floors is to be paved.</summary>
        public bool OnRoad;
        public readonly List<Ground> Paths = new List<Ground>();            // from the squares to their front edges
        public readonly List<Vector3[]> Pits = new List<Vector3[]>();       // where the ground has to go, on it: between the walls of a cutting

        readonly float SquareX, SquareX0, SquareX1, GateX, _aside /* what is in these for a hall on the front side only */;
        readonly Alignment _line; readonly Vector3 _origin; readonly float _turn;   // of the building in the model's frame
        int _nodes;

        readonly float _depth;              // of the other side's square

        public Walkways(StationShape s) : this(s.Spec, s.Front, s.Back, s.Depth)
        {
            if (s.Cross != null) { StationShape o = s.Cross.Lower; Take(new Walkways(o.Spec, o.Front, false)); CrossWays(s); } if (s.Sections.Count == 1) { Joined(s.Links); WingWays(s.Spec); return; }
            var all = new List<Walkways> { this }; for (int i = 1; i < s.Sections.Count; i++) { StationShape.Section o = s.Sections[i]; all.Add(new Walkways(o.Spec, o.Front, o.Back, o.Depth)); }
            for (int i = 1; i < all.Count; i++) Take(all[i]);
            // from each section's platforms to those of the next
            var along = new List<int>(); for (int i = 0; i < all.Count; i++) along.Add(i); along.Sort((a, b) => s.Sections[a].At.CompareTo(s.Sections[b].At));
            for (int i = 1; i < along.Count; i++)
            {
                StationShape.Section p = s.Sections[along[i - 1]], q = s.Sections[along[i]]; const float over = 1.4f;
                for (int k = 0; k < p.Plan.Platforms.Length; k++)
                {
                    Vector3 On(Walkways w, StationShape.Section e, float z) { Layout.Platform f = e.Plan.Platforms[k]; return FromMap(w.ToMap(w.M(f.Island ? f.Middle + MathF.Min(0.9f, (f.X1 - f.X0) * 0.2f) /* past the columns */ : f.Left >= 0 ? f.X0 + 2.6f : f.X1 - 2.6f, e.Spec.PlatformTop, z))); }
                    Vector3 a = On(all[along[i - 1]], p, p.To.Value - over), d = On(all[along[i]], q, q.From.Value + over);
                    Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = Node(), To = Node() });
                }
            }
            Joined(s.Links); WingWays(s.Spec);
        }

        /// <summary>Everything of another section, in this one's building.</summary>
        void Take(Walkways w)
        {
            Vector3 To(Vector3 p) => FromMap(w.ToMap(p)); float turn = w.Heading - Heading; int first = _nodes; Place Set(Place p) => new Place { P = To(p.P), Heading = p.Heading + turn, Subway = p.Subway };
            foreach (Place p in w.Stops) Stops.Add(Set(p));
            foreach (Vector3[] a in w.Waiting) Waiting.Add(Array.ConvertAll(a, To)); foreach (Vector3[] a in w.Pits) Pits.Add(Array.ConvertAll(a, To)); foreach (Vector3[] a in w.Lifts) Lifts.Add(Array.ConvertAll(a, To)); foreach (Vector3[] a in w.Squares) { Squares.Add(Array.ConvertAll(a, To)); if (Floors.Count > 0) Floors.Add(Array.ConvertAll(a, To)); }
            foreach (Way q in w.Ways) Ways.Add(new Way { A = To(q.A), B = To(q.B), C = To(q.C), D = To(q.D), From = first + q.From, To = first + q.To }); _nodes += w._nodes;
            foreach (Ground p in w.Paths) Paths.Add(new Ground { A = To(p.A), B = To(p.B), C = To(p.C), D = To(p.D), Level = w._level != null && !w._gate && w.Pits.Count == 0 });
        }

        public Walkways(StationSpec s, int front, bool back, float depth = FullDepth)
        {
            if (!(depth >= LeastDepth && depth <= FullDepth)) throw new ArgumentException("depth"); _depth = depth;
            if (front != 1 && front != -1) throw new ArgumentException("front");
            Front = front; Back = back; _line = s.Line; Layout plan = s.Plan;
            if (s.Head) { LotW = ModernStation.HeadWidth(plan, s.Dress.Classic); LotD = ModernStation.HeadCells(s.Dress.Classic); }
            _mall = _gate ? null : s.Mall; if (_mall != null) { LotW += _mall.Cells; if (!s.Head) LotD = _mall.Deep; }
            _gate = s.Gate; SquareZ = _gate || s.Grand != null ? 0f : MiddleZ(s.Elevated, s.Extra); HallZ = s.HallEnd; _level = _gate || s.Cut != null ? s.Street : s.Elevated ? s.Floor : (float?)null; _back = s.Cut != null ? s.StreetBack : _level;
            SquareX = plan.SquareX; SquareX0 = plan.SquareX0; SquareX1 = plan.SquareX1; GateX = PlainGateX + plan.Shift;
            if (_gate && ModernStation.HouseOn(s, front)) { float aside = ModernStation.OutOf(s); SquareX += aside; SquareX0 += aside; SquareX1 += aside; }
            if (s.Flank != null) { _aside = s.Aside(front); SquareX += _aside; SquareX0 += _aside; SquareX1 += _aside; }
            if (s.Over != null) { SquareX = s.Over.SquareX(front); SquareX0 = SquareX - LotDepth * 4f; SquareX1 = SquareX + LotDepth * 4f; SquareZ = s.Guest != null ? Guest.SquareZ(s.Guest.On(front)[0]) : Over.SquareZ(s.Floor, s.Over.Street); _level = s.Over.Street; }
            Vector3 middle = _line.Map(new Vector3(front * SquareX, 0f, SquareZ)), track = _line.Map(new Vector3(0f, 0f, SquareZ));
            _origin = new Vector3(middle.X, _level ?? _line.Map(new Vector3(0f, 0f, s.Grand != null ? 0f : StreetFoot(s))).Y, middle.Z);  // level with the last step
            _turn = s.Over != null ? MathF.Atan2(track.X - middle.X, track.Z - middle.Z) /* it looks at the road, under the tracks */ : MathF.Atan2(middle.X - track.X, middle.Z - track.Z);
            if (s.Head)
            {
                ModernStation.HeadHalf(plan, out float centre, s.Dress.Classic); float down = s.Street - s.PlatformTop; _level = _line.Rise(s.PlatformEnd) + s.Street;
                _origin = InHead(s, centre, down, LotD * 4f); Vector3 ahead = InHead(s, centre, down, LotD * 4f + 1f) - _origin; _turn = MathF.Atan2(ahead.X, ahead.Z);
            }
            if (s.Toward != 0)
            {
                _end = new EndDoor(s); float far = _end.Side * (_end.End + EndDoor.Gap + LotDepth * 4f); Vector3 At(float z) => _line.Map(new Vector3(_end.X, 0f, z)); Vector3 here = At(far), on = At(far + _end.Side) - here;
                _origin = new Vector3(here.X, _level.Value, here.Z); _turn = MathF.Atan2(on.X, on.Z);
            }
            if (ModernStation.IsTurned(s, front))
            {
                _turned = ModernStation.Turned(s, front, _line); Vector3 lot = _turned.At(0f, s.Dress.Classic.LotZ); _origin = new Vector3(lot.X, _gate ? lot.Y - s.PlatformTop + s.Street : _level.Value, lot.Z); _turn = MathF.Atan2(_turned.Front.X, _turned.Front.Z);
            }
            if (_mall != null)
            {
                // the lot is larger than the square: its middle is farther aside, and farther from the track
                _origin = ToModel(new Vector3(_mall.Side * _mall.Cells * 4f, 0f, s.Head ? 0f : (LotD - LotDepth) * 4f));
            }
            Origin = StationShape.ToMap(_line, _origin); Heading = _line.Heading + _turn;
            ModelAt = ToBuilding(Vector3.Zero); ModelTurn = -_turn; if (s.Guest != null) { Lodge(s); return; }

            if (s.Cut != null) Pits.Add(Pit(s));
            var gates = new int[2];
            if (_gate) { Gate(s); return; }
            if (s.Head) { Head(s); Turn(s); return; }
            if (s.Bare) { Along(s); HighEndWays(s); return; }
            if (s.Elevated) { FromBelow(s); HighEndWays(s); }
            else if (s.Grand != null) GrandWays(s);
            else if (!plan.Classic) General(s, gates);
            else for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? front : -front;
                if (s.StopZ != null) Stop(s, side > 0 ? 1 : 0, At(side * (s.Edge + 1.6f), s.PlatformTop, s.StopZ.Value, -side));
                Waiting.Add(Platform(s, side));
                gates[i] = Inside(s, side);
                if (i == 0 || back) { Outside(s, side, gates[i]); Square(side); }
            }
            if (plan.Classic && !s.Elevated) Link(gates[0], gates[1], new Vector3(front * GateX, s.Floor, GateZ), new Vector3(-front * GateX, s.Floor, GateZ));
            if (_end != null || _turned != null) return; if (s.Over != null) { OverDoors(s); return; }
            if (_mall != null) { Turn(s); float x = -_mall.Side * _mall.Cells * 4f; foreach (float o in new[] { -3f, 3f }) Doors.Add(new Place { P = new Vector3(x + o, 0f, LotD * 4f - 1.2f), Heading = 0f }); return; }
            Doors.Add(At(front * (SquareX - 1f), Street(SquareZ + 1f), SquareZ + 1f, front)); Doors.Add(At(front * (SquareX - 1f), Street(SquareZ + 6f), SquareZ + 6f, front));
        }

        const float PlainGateX = 7.6f, StairHalf = 1.35f;

        /// <summary>The platform's stairs come up right beside the gates of that side.</summary>
        bool Beside(Layout.Platform p, int side) => MathF.Abs(p.StairX - side * GateX) < 0.6f;

        /// <summary>
        /// Any number of platforms: a passage along the inside of the gates, from it to both stairs of every platform, and on
        /// each side with an exit through the gates to the street.
        /// </summary>
        void General(StationSpec s, int[] gates)
        {
            float y = s.Floor; Layout plan = s.Plan;
            foreach (Layout.Platform p in Enumerable.Reverse(plan.Platforms))     // as the tracks are numbered, from the right
            {
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), s.PlatformTop, s.StopZ.Value, 1));
                if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), s.PlatformTop, s.StopZ.Value, -1));
                Waiting.Add(p.Island ? Island(s, p) : Platform(s, p));
            }
            gates[0] = Node(); gates[1] = Back || Beside(Front > 0 ? plan.Platforms[0] : plan.Platforms[plan.Platforms.Length - 1], -Front) ? Node() : -1;     // front, back
            int right = Front > 0 ? gates[0] : gates[1], left = Front > 0 ? gates[1] : gates[0]; int before = left; float at = -GateX;
            // without an exit on the other side nobody needs to go on to its gates
            Layout.Platform first = plan.Platforms[0], last = plan.Platforms[plan.Platforms.Length - 1];
            bool toLeft = Back || Front < 0 || Beside(first, -1), toRight = Back || Front > 0 || Beside(last, 1);
            foreach (Layout.Platform p in plan.Platforms)
            {
                // a platform right beside the gates shares their node
                float x = p.StairX, sx = x; int here;
                if (MathF.Abs(x + GateX) < 0.6f) { here = left; sx = -GateX; }
                else if (MathF.Abs(x - GateX) < 0.6f) { here = right; sx = GateX; Link(before, here, new Vector3(at, y, GateZ), new Vector3(sx, y, GateZ)); }
                else { here = Node(); if (before != left || toLeft) Link(before, here, new Vector3(at, y, GateZ), new Vector3(sx, y, GateZ)); }
                before = here; at = sx;
                int near = Node(), far = Node(), round = Node(), past = Node(); float turn = x - (x > 0f ? 1.8f : -1.8f);    // past the lift, on the side of the middle
                Link(near, here, new Vector3(x, y, -HallZ), new Vector3(sx, y, GateZ)); Stair(near, x, -1, s.Floor, s.PlatformTop);
                var r = new Vector3(turn, y, 2.4f); var q = new Vector3(turn, y, -1.4f);
                Link(far, round, new Vector3(x, y, HallZ), r); Link(round, past, r, q); Link(past, here, q, new Vector3(sx, y, GateZ)); Stair(far, x, 1, s.Floor, s.PlatformTop);
            }
            if (before != right && toRight) Link(before, right, new Vector3(at, y, GateZ), new Vector3(GateX, y, GateZ));
            for (int i = 0; i < (Back ? 2 : 1); i++) { int side = i == 0 ? Front : -Front; Outside(s, side, gates[i]); Square(side); }
        }

        readonly Mall _mall;
        public bool IsGate => _gate;

        /// <summary>From the building's frame to the model's.</summary>
        public Vector3 ToModel(Vector3 p)
        {
            float c = MathF.Cos(_turn), n = MathF.Sin(_turn); return _origin + new Vector3(p.X * c + p.Z * n, p.Y, -p.X * n + p.Z * c);
        }

        /// <summary>From the model's frame to the building's.</summary>
        public Vector3 ToBuilding(Vector3 p)
        {
            p -= _origin; float c = MathF.Cos(_turn), n = MathF.Sin(_turn);
            return new Vector3(p.X * c - p.Z * n, p.Y, p.X * n + p.Z * c);
        }

        /// <summary>From the building's frame to the map.</summary>
        public Vector3 ToMap(Vector3 p)
        {
            float c = MathF.Cos(Heading), n = MathF.Sin(Heading);
            return Origin + new Vector3(p.X * c + p.Z * n, p.Y, -p.X * n + p.Z * c);
        }

        /// <summary>From the map to the building's frame.</summary>
        public Vector3 OnLot(Vector3 p) => FromMap(p);

        /// <summary>The ways to other stations: from a place in a square of this one to one in the other's.</summary>
        public int OwnWays { get; private set; }
        void Joined(IReadOnlyList<Vector3[]> links)
        {
            OwnWays = Ways.Count; if (links == null) return;
            foreach (Vector3[] way in links)
            {
                int from = Node(); for (int i = 1; i < way.Length; i++) { int to = Node(); Vector3 a = FromMap(way[i - 1]), d = FromMap(way[i]); Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to }); from = to; }
            }
        }

        Vector3 FromMap(Vector3 p)
        {
            p -= Origin; float c = MathF.Cos(Heading), n = MathF.Sin(Heading);
            return new Vector3(p.X * c - p.Z * n, p.Y, p.X * n + p.Z * c);
        }

        Vector3 M(float x, float y, float z) => ToBuilding(_line.Map(new Vector3(x, y, z)));
        Vector3 M(Vector3 p) => M(p.X, p.Y, p.Z);

        /// <summary>
        /// x of a stop that keeps its distance from its track halfway along the station. Things farther from a track do not go all the way with it
        /// where the tracks run apart, and the hall, where x is counted, need not be there.
        /// </summary>
        static float StopX(StationSpec s, float x, int track)
        {
            Layout plan = s.Plan; float z = s.StopZ.Value; if (z == 0f || plan.Spread == null) return x;
            float want = x + plan.Stray(plan.Tracks[track], z), low = x - 3f, high = x + 3f;
            for (int i = 0; i < 20; i++) { float u = (low + high) / 2f; if (u + plan.Stray(u, z) < want) low = u; else high = u; }
            return (low + high) / 2f;
        }

        /// <summary>A place looking away from the track (out = 1 on the right side, -1 on the left) or to it.</summary>
        void Stop(StationSpec s, int track, Place p) { p.Subway = s.IsSubway(track); Stops.Add(p); }

        Place At(float x, float y, float z, int right)
        {
            Vector3 d = M(x + right, y, z) - M(x, y, z);
            return new Place { P = M(x, y, z), Heading = MathF.Atan2(d.X, d.Z) };
        }

        // ---------------------------------------------------------------- stairs, as ModernStation.Stair makes them

        struct Flight { public float LandingTop, LandingBottom, End, LandingY; }

        static Flight Steps(float top, float bottom)
        {
            float rise = top - bottom; int n = (int)MathF.Ceiling(rise / 0.165f), first = n / 2; float r = rise / n;
            return new Flight { LandingTop = first * Going, LandingBottom = first * Going + Landing, End = (n - 1) * Going + Landing, LandingY = top - r * first };
        }

        static float StreetFoot(StationSpec s) => s.HallEnd + Steps(s.Floor, 0f).End;

        readonly bool _gate;
        readonly float? _level;     // height of the ground at the squares when the hall is there; the other stations keep to the track's
        readonly float? _back;      // on the other side; the same but in a cutting
        float Street(float z) => _level == null ? 0f : _level.Value - _line.Rise(z);
        float Street(float z, int side) => side == Front ? Street(z) : _back == null ? 0f : _back.Value - _line.Rise(z);

        int Node() => _nodes++;

        /// <summary>A way that is straight in track space, bent with the track.</summary>
        void Link(int from, int to, Vector3 p, Vector3 q)
        {
            Vector3 F(float t) { Vector3 v = Vector3.Lerp(p, q, t); return M(v.X, v.Y, v.Z); }
            const float e = 0.02f; Vector3 a = F(0f), d = F(1f);
            Ways.Add(new Way { A = a, B = a + (F(e) - a) / (3f * e), C = d - (d - F(1f - e)) / (3f * e), D = d, From = from, To = to });
        }

        /// <summary>A stair from "top" (a node on the concourse, at the wall) to a new node on level ground just past its foot.</summary>
        int Stair(int top, float x, int dir, float yTop, float yBottom)
        {
            Flight f = Steps(yTop, yBottom); int a = Node(), b = Node(), c = Node(), foot = Node();
            Vector3 At(float t, float y) => new Vector3(x, y, dir * (HallZ + t));
            Link(top, a, At(0f, yTop), At(f.LandingTop, f.LandingY)); Link(a, b, At(f.LandingTop, f.LandingY), At(f.LandingBottom, f.LandingY));
            Link(b, c, At(f.LandingBottom, f.LandingY), At(f.End, yBottom)); Link(c, foot, At(f.End, yBottom), At(f.End + 1f, yBottom)); return foot;
        }

        /// <summary>Stairs lower than this have no landing halfway but a level piece at the top, see ModernStation.CutExit.</summary>
        public const float ShortExit = 1f;
        public static int ShortSteps(float rise) => Math.Max(1, (int)MathF.Ceiling(rise / 0.165f));
        /// <summary>From the end of the hall to the foot of the stairs to the street.</summary>
        public static float ExitLength(float rise) => rise >= ShortExit ? Steps(rise, 0f).End : 1.2f + ShortSteps(rise) * 0.3f;

        /// <summary>To the street beside a cutting, whatever its height, and on to the square, which is where it is before every hall.</summary>
        void Exit(StationSpec s, int side, int top, float x)
        {
            float bottom = s.Foot(side), rise = s.Floor - bottom, length = ExitLength(rise), z = HallZ + length + 1f, to = SquareZ - LotWidth * 4f + 1.3f; int foot;
            if (rise >= ShortExit) foot = Stair(top, x, 1, s.Floor, bottom);
            else
            {
                int a = Node(), b = Node(); foot = Node(); Vector3 At(float t, float y) => new Vector3(x, y, HallZ + t);
                Link(top, a, At(0f, s.Floor), At(1.2f, s.Floor)); Link(a, b, At(1.2f, s.Floor), At(length, bottom)); Link(b, foot, At(length, bottom), At(length + 1f, bottom));
            }
            if (z < to - 0.5f) Link(foot, Node(), new Vector3(x, bottom, z), new Vector3(x, Street(to, side), to));
        }

        /// <summary>The outline of what lies between the walls, in the middle of them, at the height of the ground.</summary>
        Vector3[] Pit(StationSpec s)
        {
            // Two openings that lie on each other cancel out in the game: beyond an end up to the node there and no farther (TrackCuts.Beyond), under
            // the wall across it to its middle, and exactly to the next part of a station.
            float z0 = s.Z0, z1 = s.Z1, right = Cut.Wall(s.Plan, 1) + Cut.Thick / 2f, left = -Cut.Wall(s.Plan, -1) - Cut.Thick / 2f; int n = Math.Max(1, (int)MathF.Ceiling((z1 - z0) / 8f)); var p = new List<Vector3>();
            for (int i = 0; i <= n; i++) { float z = z0 + (z1 - z0) * i / n; p.Add(M(right, s.Cut.Beside(s, 1, z), z)); } End(1); for (int i = n; i >= 0; i--) { float z = z0 + (z1 - z0) * i / n; p.Add(M(left, s.Cut.Beside(s, -1, z), z)); } End(-1); return p.ToArray();
            void End(int g)
            {
                if (g > 0 ? s.To != null : s.From != null) return; float z = g > 0 ? z1 : z0, l = s.Cut.Beside(s, -1, z), r = s.Cut.Beside(s, 1, z);
                void Put(float x, float d) => p.Add(M(x, l + (r - l) * (x - left) / (right - left), z + g * d));
                List<(float A, float B)> walls = s.Cut.Across(s.Plan, g); if (g > 0) walls.Reverse(); float at = g > 0 ? right : left; const float wall = 0.2f, open = Cut.Behind;
                foreach (var (a, b) in walls)
                {
                    float from = Math.Clamp(g > 0 ? b : a, left, right), to = Math.Clamp(g > 0 ? a : b, left, right); if (from <= -Cut.Wall(s.Plan, -1) + 0.01f) from = left; if (from >= Cut.Wall(s.Plan, 1) - 0.01f) from = right; if (to <= -Cut.Wall(s.Plan, -1) + 0.01f) to = left; if (to >= Cut.Wall(s.Plan, 1) - 0.01f) to = right;
                    if (MathF.Abs(from - at) > 0.01f) { Put(at, open); Put(from, open); }
                    Put(from, wall); Put(to, wall); at = to;
                }
                if (MathF.Abs((g > 0 ? left : right) - at) > 0.01f) { Put(at, open); Put(g > 0 ? left : right, open); }
            }
        }

        /// <summary>From the platform to the inner side of the gates; returns the node there.</summary>
        int Inside(StationSpec s, int side)
        {
            float x = side * (s.Outer - 1.75f), y = s.Floor; int gate = Node(), near = Node(), far = Node(), round = Node();
            var g = new Vector3(side * GateX, y, GateZ); var r = new Vector3(side * 5.8f, y, 1.9f);     // round the lift, whose tower stands in the way at z = 0
            Link(near, gate, new Vector3(x, y, -HallZ), g); Stair(near, x, -1, s.Floor, s.PlatformTop);
            Link(far, round, new Vector3(x, y, HallZ), r); if (s.Cut == null) Link(round, gate, r, g); else { int by = Node(); var q = new Vector3(side * 5.7f, y, -1.4f); Link(round, by, r, q); Link(by, gate, q, g); /* clear of its corner; the older stations keep their ways */ } Stair(far, x, 1, s.Floor, s.PlatformTop);
            return gate;
        }

        /// <summary>From the lifts to the street (ModernStation.OutsideStair), which no way leads to, and from the doors in front of a cutting to the squares: only for the paving, see OnlyEntrances. The height says nothing.</summary>
        public readonly List<Vector3[]> Lifts = new List<Vector3[]>();
        const float LiftZ = -3.6f;

        /// <summary>Through the gates and down to the street.</summary>
        void Outside(StationSpec s, int side, int gate)
        {
            float shift = s.Plan.Shift, x = side * ((s.Outer + 0.95f + 13.6f - 0.35f) / 2f + shift), y = s.Floor;
            var a = new Vector3(side * GateX, y, GateZ); var b = new Vector3(side * (10.7f + shift), y, GateZ); var c = new Vector3(x, y, -0.6f);
            if (s.FrontDoor(side)) 
            {
                DoorWay(s, side, gate);
                // the street may be higher at the door than at the square: its way alone does not tell that it is on the ground
                float foot = s.HallX + FrontDoor.Foot(FrontDoor.Rise(s, side)) - 0.5f, walk = FrontDoor.WalkX(s, side) + 1f, end = SquareZ - LotWidth * 4f + 1f;
                if (end > GateZ - 2.5f) Lifts.Add(new[] { M(side * foot, 0f, GateZ - 2.5f), M(side * foot, 0f, end), M(side * walk, 0f, end), M(side * walk, 0f, GateZ - 2.5f) });
                return;
            }
            int past = Node(), turn = Node(), top = Node();
            Link(gate, past, a, b); Link(past, turn, b, c); Link(turn, top, c, new Vector3(x, y, HallZ)); if (s.Cut != null) Exit(s, side, top, x); else Stair(top, x, 1, s.Floor, 0f);
            if (s.Cut != null && s.Floor - s.Foot(side) <= 2.95f) return;       // it has no lift, see ModernStation.CutExit
            float x0 = side * (s.Outer + shift + 1.4f), x1 = side * (s.Outer + shift + 3.6f), z0 = LiftZ - 1.6f, z1 = SquareZ - LotWidth * 4f + 1f;
            Lifts.Add(new[] { M(x0, 0f, z0), M(x0, 0f, z1), M(x1, 0f, z1), M(x1, 0f, z0) });
        }

        // ---------------------------------------------------------------- areas

        /// <summary>Beside the stairs only the strip along the track is free, beyond their foot the whole platform.</summary>
        Vector3[] Platform(StationSpec s, int side)
        {
            float y = s.PlatformTop, end = s.Wait1, start = s.Wait0, foot = HallZ + Steps(s.Floor, s.PlatformTop).End + 0.25f;
            float edge = s.Edge + 0.5f, strip = s.Outer - 3.3f, wide = s.Outer - 0.35f;
            var p = new List<Vector3>();
            void Along(float x, float from, float to)
            {
                int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(to - from) / 12f)); for (int i = 0; i <= n; i++) p.Add(M(side * x, y, from + (to - from) * i / n));
            }
            Along(edge, start, end); Along(wide, end, foot);
            if (s.Extra > 0f) Under(Along, strip, wide, foot); else Along(strip, foot, -foot);
            Along(wide, -foot, start);
            return p.ToArray();
        }

        /// <summary>The same for a side platform anywhere.</summary>
        Vector3[] Platform(StationSpec s, Layout.Platform o)
        {
            float y = s.PlatformTop, end = s.Wait1, start = s.Wait0, foot = HallZ + Steps(s.Floor, s.PlatformTop).End + 0.25f; int g = o.Left >= 0 ? 1 : -1; float from = g > 0 ? o.X0 : o.X1;
            var p = new List<Vector3>(); void Along(float x, float a, float b) => Line(p, from + g * x, y, a, b);
            Along(0.5f, start, end); Along(Layout.SideWidth - 0.35f, end, foot);
            if (s.Extra > 0f) Under(Along, Layout.SideWidth - 3.3f, Layout.SideWidth - 0.35f, foot); else Along(Layout.SideWidth - 3.3f, foot, -foot);
            Along(Layout.SideWidth - 0.35f, -foot, start);
            return p.ToArray();
        }

        /// <summary>Under a longer hall people wait on the whole platform too, but for the lift.</summary>
        void Under(Action<float, float, float> along, float strip, float wide, float foot)
        {
            float wall = HallZ - 0.5f; const float lift = 1.6f;
            along(strip, foot, wall); along(wide, wall, lift); along(strip, lift, -lift); along(wide, -lift, -wall); along(strip, -wall, -foot);
        }

        /// <summary>An island in one piece: the stairs and what is between them stay out of it. An area cannot have a hole, so on one side it has a narrow gap from there to the edge.</summary>
        Vector3[] Island(StationSpec s, Layout.Platform o)
        {
            float y = s.PlatformTop, end = s.Wait1, start = s.Wait0, foot = HallZ + Steps(s.Floor, s.PlatformTop).End + 0.25f, m = o.Middle, stair = StairHalf + 0.2f, r = o.X1 - 0.5f, l = o.X0 + 0.5f;
            var p = new List<Vector3>(); void Along(float x, float a, float b) => Line(p, x, y, a, b); const float gap0 = 4.6f, gap1 = 5.2f;
            Along(r, start, end); Along(l, end, gap1); Along(m - stair, gap1, foot); Along(m + stair, foot, -foot); Along(m - stair, -foot, gap0); Along(l, gap0, start);
            return p.ToArray();
        }

        void Line(List<Vector3> p, float x, float y, float from, float to)
        {
            int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(to - from) / 12f)); for (int i = 0; i <= n; i++) p.Add(M(x, y, from + (to - from) * i / n));
        }

        void Square(int side)
        {
            const float inset = 0.3f; float near = side == Front ? SquareX0 : SquareX0 - _aside, x0 = side * (near + inset), end = side == Front && _end == null ? SquareX1 : near + _depth, x1 = side * (end - inset), z0 = SquareZ - LotWidth * 4f + inset, z1 = SquareZ + LotWidth * 4f - inset, y0 = Street(z0, side), y1 = Street(z1, side), y = Street(SquareZ + 3.5f, side);
            var area = new[] { M(x0, y0, z0), M(x0, y1, z1), M(x1, y1, z1), M(x1, y0, z0) }; Squares.Add(area);
            if (_mall != null && side == Front)
            {
                // forward to the new front of the lot, straight on
                float deep = LotD * 4f, middle = -_mall.Side * _mall.Cells * 4f, wide = LotWidth * 4f - inset; for (int i = 0; i < 4; i++) area[i].X = Math.Clamp(area[i].X, middle - wide - inset, middle + wide + inset);
                foreach (int i in new[] { 2, 3 }) area[i] = new Vector3(area[i].X < middle ? middle - wide : middle + wide, 0f, deep - inset);
                Vector3 e = new Vector3(middle, 0f, deep - 2.4f), t = new Vector3(middle, 0f, deep + _mall.Beyond); Paths.Add(new Ground { A = e, B = Vector3.Lerp(e, t, 1f / 3f), C = Vector3.Lerp(e, t, 2f / 3f), D = t, Level = _level != null }); return;
            }
            Vector3 a = M(side * MathF.Min(near + SquareX - SquareX0 - 1.6f, end - 2.4f), y, SquareZ + 3.5f), d = M(side * end, y, SquareZ + 3.5f); a.Y = d.Y = side == Front ? 0f : a.Y;
            Paths.Add(new Ground { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, Level = _level != null });
        }
    }
}
