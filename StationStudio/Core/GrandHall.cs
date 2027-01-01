using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class ClassicForm
    {
        /// <summary>Over the tracks: the building lies along them, with its columns towards the street, instead of across them.</summary>
        public bool Along;
        /// <summary>The same: the side away from the front is a plain wall with windows and doors instead of a second front.</summary>
        public bool Plain;
        /// <summary>By how much a building along the tracks may leave them at its ends.</summary>
        public const float MostBend = 3f;

        /// <summary>Along the tracks: does this one stay over them, seen from here?</summary>
        public bool Follows(Alignment line, float at)
        {
            Vector3 o = line.Map(new Vector3(0f, 0f, at)), d = line.Map(new Vector3(0f, 0f, at + 0.5f)) - line.Map(new Vector3(0f, 0f, at - 0.5f)); d.Y = 0f; d = Vector3.Normalize(d);
            for (float z = -Ends; z <= Ends; z += 5f) { Vector3 p = line.Map(new Vector3(0f, 0f, at + z)) - o; if (MathF.Abs(p.X * d.Z - p.Z * d.X) > MostBend) return false; } return true;
        }
        /// <summary>Over the tracks it is level, too: by how much they may be higher or lower at its ends.</summary>
        public bool Flat(Alignment line, float at) { float y = line.Rise(at); return MathF.Abs(line.Rise(at + Ends) - y) <= 0.6f && MathF.Abs(line.Rise(at - Ends) - y) <= 0.6f; }
        /// <summary>The same, smaller and smaller.</summary>
        public IEnumerable<ClassicForm> Shorter() { for (int n = Bays; n >= Least; n -= 2) yield return new ClassicForm { Bays = n, High = High, Along = Along, Broad = Broad, Plain = Plain }; }
    }

    public sealed partial class Layout
    {
        /// <summary>Metres by which everything beside the platforms (gates, squares) is farther out before a building that is broader than the usual hall. Not in the record: it follows from the building.</summary>
        public float Broad { get; private set; }
        public Layout Wide(float broad) { if (broad == Broad) return this; var l = (Layout)MemberwiseClone(); l.Broad = broad; return l; }
    }

    public sealed partial class StationSpec
    {
        GrandHall _grand;
        /// <summary>The classic building over the tracks; null = there is another, or none.</summary>
        public GrandHall Grand => Dress.Classic == null || Gate || Bare || Head || Elevated ? null : _grand ??= new GrandHall(this);
    }

    /// <summary>
    /// Where everything of a classic building over the tracks is. The building is straight and level however the tracks bend; only the stairs, the
    /// piers and the walls beside the platforms go with them. Its frame has x across the tracks, z along them, both from the middle of the hall,
    /// and the height of the track there. The great hall is on the floor above; below it, beside the platforms, are the rooms at the street.
    /// </summary>
    public sealed partial class GrandHall
    {
        public readonly ClassicForm Form; public readonly bool Along; public readonly int Bays;
        /// <summary>The backs of the outermost platforms.</summary>
        public readonly float Outer;
        /// <summary>From the middle to the columns of a front, and across that to the solid ends.</summary>
        public readonly float Deep, Ends;
        /// <summary>The faces of the building at the street and over the tracks.</summary>
        public readonly float FaceX, FaceZ;
        /// <summary>Half of the great hall.</summary>
        public readonly float RoomX, RoomZ;
        /// <summary>The stairs up from the street: their inner and outer side.</summary>
        public readonly float Stair0, Stair1;
        public readonly float Floor, Top, Street, StreetBack; readonly int _front;
        /// <summary>One stair for every platform, and one from the street on each side, all with their heads at the same place: Head, from there down in the direction Way.</summary>
        public readonly struct Set { public readonly float Head; public readonly int Way; readonly float _longer; public Set(float head, int way, float longer = 0f) { Head = head; Way = way; _longer = longer; } public float Passage => Head - Way * 2.9f; public float Hole => Head + Way * GrandHall.Open; /* beyond the foot of the stair */ public float Lift => Head + Way * (18.3f + _longer); }
        public readonly Set[] Sets;

        /// <summary>How long the opening in the floor over a stair is, half of what a stair takes across, and how far the deck reaches down.</summary>
        public const float Open = 6.6f, Half = 1.5f, StreetHalf = 1.7f, Under = 0.6f, Beams = 1.08f, Step = 0.16f, Walk = 0.42f;
        const float Before = 13.2f;      // from the backs of the platforms to the front at the street
        /// <summary>So far from the middle the platforms may end under a building along them that is one room inside. Before 0.99.14 there was none along wider stations.</summary>
        public const float WidestAlong = 21f;

        public static float OuterOf(Layout plan) => 9.25f + plan.Shift - plan.Broad;
        public static bool CanLie(Layout plan, ClassicForm form) => OuterOf(plan) <= WidestAlong || form.Broad && IsBroad(plan);

        /// <summary>The plan with room for the building.</summary>
        public static Layout Fit(Layout plan, ClassicForm form, float rise = 0f)
        {
            float o = OuterOf(plan), face = form.Along && CanLie(plan, form) ? o + Before + Before2(rise) : EndsOf(Across(o)) + 0.3f; return plan.Wide(face + 0.6f - 10.4f - (o - 9.25f));
        }

        static float EndsOf(int bays) => 31f + (bays - 7) * 3.1f;
        static int Across(float outer) { int n = ClassicForm.Least; while (EndsOf(n) < outer + 12.5f) n += 2; return n; }

        public GrandHall(StationSpec s)
        {
            Form = s.Dress.Classic; Dug = s.Cut != null; Outer = OuterOf(s.Plan); Along = Form.Along && CanLie(s.Plan, Form); Bays = Along ? Form.Bays : Across(Outer); Ends = EndsOf(Bays); Floor = s.Floor; Top = s.PlatformTop; _front = s.Front; Street = s.Level(s.Front); StreetBack = s.Level(-s.Front);
            if (Along) { Deep = Outer + Before - 1.9f; FaceX = Deep + 1.9f; FaceZ = Ends + 0.3f; RoomX = Deep - 5f; RoomZ = Ends - 6f; } else { Deep = 18.2f; FaceX = Ends + 0.3f; FaceZ = Deep + 1.6f; RoomX = Ends - 6f; RoomZ = Deep - 5f; }
            Stair0 = Along ? Outer + 1.9f : RoomX - 0.7f - 2f * StreetHalf; Stair1 = Stair0 + 2f * StreetHalf;
            // over a deep cutting the stairs are longer
            Longer = Dug ? MathF.Max(0f, FlightEnd(Floor - Top) - FlightEnd(StationSpec.UsualFloor - ClassicForm.UsualTop)) : 0f; Sets = Along && Bays >= 13 ? new[] { new Set(9.8f, 1, Longer), new Set(-9.8f, -1, Longer) } : new[] { new Set(-7.4f - Longer / 2f, 1, Longer) }; PlanNaves(s.Line, s.Plan);
        }

        /// <summary>The ground on this side, 1 right or -1 left.</summary>
        public float Ground(int side) => side == _front ? Street : StreetBack;

        /// <summary>Where the wall at the street is on this side: a plain back has no porch before it.</summary>
        public float Face(int side) => Along && Form.Plain && side != _front ? FaceX - 4.3f : FaceX;
        /// <summary>The middle of what is free between the stairs and that wall.</summary>
        public float Free(int side) => (Stair1 + Face(side) - 0.9f) / 2f;

        /// <summary>From the frame of the building to that of the model.</summary>
        public static Matrix4x4 Frame(Alignment line)
        {
            Vector3 o = line.Plain(new Vector3(0f, 0f, 0f)), d = line.Plain(new Vector3(0f, 0f, 0.5f)) - line.Plain(new Vector3(0f, 0f, -0.5f)); d.Y = 0f; d = Vector3.Normalize(d); return new Matrix4x4(d.Z, 0f, -d.X, 0f, 0f, 1f, 0f, 0f, d.X, 0f, d.Z, 0f, o.X, o.Y, o.Z, 1f);
        }

        /// <summary>Seen from the building: x across it and z along it of a place in the model.</summary>
        public static Vector2 Seen(Alignment line, Vector3 p) { Matrix4x4 f = Frame(line); return new Vector2((p.X - f.M41) * f.M11 + (p.Z - f.M43) * f.M13, (p.X - f.M41) * f.M31 + (p.Z - f.M43) * f.M33); }
        /// <summary>Where along the track what is x beside it is z along the building: on the inside of a curve that is farther, outside less far.</summary>
        public static float Along2(Alignment line, float x, float z) { float t = z; for (int i = 0; i < 6; i++) t += z - Seen(line, line.Map(new Vector3(x, 0f, t))).Y; return t; }

        /// <summary>A stair in a frame of its own: x across it, z down along it from its head, the heights as in the building.</summary>
        public readonly struct Flight
        {
            public readonly Matrix4x4 At; public readonly float Up, Down, Half; public readonly int Steps; public readonly bool Turned;
            public Flight(Matrix4x4 at, float up, float down, float half, float usual, bool turned) { At = at; Up = up; Down = down; Half = half; Turned = turned; Steps = (int)MathF.Ceiling(usual / 0.165f); }
            public int First => Steps / 2; public float Riser => (Up - Down) / Steps; public float T1 => First * 0.3f; public float T2 => T1 + 1.2f; public float End => (Steps - 1) * 0.3f + 1.2f; public float Middle => Up - First * Riser;
            public Vector3 Place(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), At);
        }

        static Matrix4x4 Turn(int way) => new Matrix4x4(way, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, way, 0f, 0f, 0f, 0f, 1f);

        /// <summary>The stair to a platform. It is straight, and lies along the track where it is.</summary>
        public Flight Down(Alignment line, Layout.Platform p, Set set)
        {
            float x = p.StairX, m = Along2(line, x, set.Head + set.Way * (7.3f + Longer / 2f)); Vector3 a = line.Map(new Vector3(x, 0f, m - 5f)), c = line.Map(new Vector3(x, 0f, m + 5f)), o = line.Map(new Vector3(x, 0f, Along2(line, x, set.Head))), d = c - a; d.Y = 0f; d = Vector3.Normalize(d) * set.Way; float level = line.Plain(Vector3.Zero).Y;
            var at = new Matrix4x4(d.Z, 0f, -d.X, 0f, 0f, 1f, 0f, 0f, d.X, 0f, d.Z, 0f, o.X, level, o.Z, 1f); float usual = Floor - Top, end = Along2(line, x, set.Head + set.Way * (((int)MathF.Ceiling(usual / 0.165f) - 1) * 0.3f + 1.2f));
            return new Flight(at, Floor, Top + line.Rise(end) - line.Rise(0f), Half, usual, set.Way < 0);
        }

        /// <summary>The stair from the street on this side.</summary>
        public Flight Up(Alignment line, int side, Set set)
        {
            float low = Ground(side) + Step; return new Flight(Turn(set.Way) * Matrix4x4.CreateTranslation(side * (Stair0 + StreetHalf), 0f, set.Head) * Frame(line), Floor, low, StreetHalf, Floor - low, set.Way < 0);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the square through the doors, up to the great hall, and down again to the platforms.</summary>
        void GrandWays(StationSpec s)
        {
            GrandHall g = s.Grand; Layout plan = s.Plan; Matrix4x4 frame = GrandHall.Frame(_line); float y = s.Floor; Vector3 T(float x, float h, float z) => ToBuilding(Vector3.Transform(new Vector3(x, h, z), frame));
            void Go(int from, int to, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to });
            foreach (Layout.Platform p in Enumerable.Reverse(plan.Platforms))
            {
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), s.PlatformTop, s.StopZ.Value, 1));
                if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), s.PlatformTop, s.StopZ.Value, -1));
                Waiting.Add(GrandWaiting(s, g, p));
            }
            // a stair in three pieces: node at its head, node past its foot
            void Steps3(GrandHall.Flight f, int head, int foot)
            {
                int a = Node(), b = Node(), c = Node(); Vector3 P(float h, float z) => ToBuilding(f.Place(0f, h, z)); Go(head, a, P(f.Up, 0f), P(f.Middle, f.T1)); Go(a, b, P(f.Middle, f.T1), P(f.Middle, f.T2)); Go(b, c, P(f.Middle, f.T2), P(f.Down, f.End)); Go(c, foot, P(f.Down, f.End), P(f.Down, f.End + 1f));
            }
            var doors = new int[2]; var inner = new int[2]; var lobby = new List<(float Z, int N)>[] { new List<(float Z, int N)>(), new List<(float Z, int N)>() };
            if (!g.Dug) for (int i = 0; i < (Back ? 2 : 1); i++)
            {
                int side = i == 0 ? Front : -Front; float low = g.Ground(side); doors[i] = Node(); inner[i] = Node(); Vector3 step = T(side * (g.Face(side) - 0.4f), low + GrandHall.Step, 0f); int sill = Node();
                Go(doors[i], sill, T(side * (SquareX0 + 0.9f), low, 0f), step); Go(sill, inner[i], step, T(side * g.Free(side), low + GrandHall.Step, 0f)); Square(side);
            }
            foreach (GrandHall.Set set in g.Sets)
            {
                var row = new List<(float X, int N)>(); foreach (Layout.Platform p in plan.Platforms) row.Add((GrandHall.Seen(_line, g.Down(_line, p, set).Place(0f, 0f, 0f)).X, Node())); for (int i = 0; i < (Back ? 2 : 1); i++) { int side = i == 0 ? Front : -Front; int end = Node(); row.Add((side * (g.Dug ? g.Lobby : g.Stair0 + GrandHall.StreetHalf), end)); if (g.Dug) lobby[i].Add((set.Passage, end)); }
                var all = new List<(float X, int N)>(row); all.Sort((a, b) => a.X.CompareTo(b.X)); for (int i = 1; i < all.Count; i++) Go(all[i - 1].N, all[i].N, T(all[i - 1].X, y, set.Passage), T(all[i].X, y, set.Passage));
                for (int i = 0; i < (g.Dug ? plan.Platforms.Length : row.Count); i++)
                {
                    bool street = i >= plan.Platforms.Length; int side = i == plan.Platforms.Length ? Front : -Front; GrandHall.Flight f = street ? g.Up(_line, side, set) : g.Down(_line, plan.Platforms[i], set); int head = Node(), foot = Node();
                    Go(row[i].N, head, T(row[i].X, y, set.Passage), ToBuilding(f.Place(0f, y, 0f))); Steps3(f, head, foot); if (!street) continue;
                    int n = i - plan.Platforms.Length, turn = Node(); float at = set.Head + set.Way * (f.End + 1f), low = g.Ground(side) + GrandHall.Step, free = g.Free(side); Go(foot, turn, ToBuilding(f.Place(0f, low, f.End + 1f)), T(side * free, low, at)); Go(turn, inner[n], T(side * free, low, at), T(side * free, low, 0f));
                }
            }
            if (g.Dug) for (int i = 0; i < (Back ? 2 : 1); i++) OverSteps(g, i == 0 ? Front : -Front, T, Go, lobby[i]);
        }

        /// <summary>Everything but the stairs and lifts, and a strip beside them.</summary>
        Vector3[] GrandWaiting(StationSpec s, GrandHall g, Layout.Platform o)
        {
            float y = s.PlatformTop, end = s.Wait1, start = s.Wait0; var no = new List<(float Low, float High)>(); foreach (GrandHall.Set set in g.Sets) { GrandHall.Flight f = g.Down(_line, o, set); foreach (var (a, c) in new[] { (-0.3f, f.End + 0.25f), (set.Way * (set.Lift - set.Head) - 1.4f, set.Way * (set.Lift - set.Head) + 1.4f) }) { float p = GrandHall.Along2(_line, o.StairX, set.Head + set.Way * a), q = GrandHall.Along2(_line, o.StairX, set.Head + set.Way * c); no.Add((MathF.Min(p, q), MathF.Max(p, q))); } }
            no.Sort((a, b) => b.High.CompareTo(a.High)); var r = new List<Vector3>(); float half = StairHalf + 0.25f;
            if (o.Island)
            {
                float m = o.Middle; Line(r, o.X1 - 0.5f, y, start, end); float at = end, l = o.X0 + 0.5f;
                foreach (var (low, high) in no) { float slot = s.StopZ is float z && MathF.Abs(z - high) < MathF.Abs(z - low) ? low + 0.6f : high - 0.6f, up = slot + 0.3f, down = slot - 0.3f; Line(r, l, y, at, up); Line(r, m - half, y, up, high); Line(r, m + half, y, high, low); Line(r, m - half, y, low, down); at = down; } Line(r, l, y, at, start); return r.ToArray();
            }
            {
                int side = o.Left >= 0 ? 1 : -1; float from = side > 0 ? o.X0 : o.X1, wide = Layout.SideWidth - 0.35f, strip = Layout.SideWidth - 1.75f - half, at = end; void Go(float x, float a, float c) => Line(r, from + side * x, y, a, c);
                Go(0.5f, start, end); foreach (var (low, high) in no) { Go(wide, at, high); Go(strip, high, low); at = low; } Go(wide, at, start); return r.ToArray();
            }
        }
    }
}
