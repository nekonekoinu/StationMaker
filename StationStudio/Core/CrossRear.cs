using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class StationSpec
    {
        float _skew;
        /// <summary>By how much the turned hall beside elevated tracks (Flank) is turned a little more, about the middle of its gates: its back then lies along the platform of the track that crosses. Radians.</summary>
        public float Skew { get => _skew; set { _skew = value; _flank = null; } }
    }

    /// <summary>
    /// A grand hall that is turned stands with its back to the lower platforms of two tracks that cross. Where these cross at a right angle its back wall is right at the back of the
    /// nearer one: from the great hall five openings lead to it, and from galleries behind the wings a door in every bay before which there is a platform.
    /// People walk here: once such stations are in a save none of it may change.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>One of the ways through that wall. X: across the building, as its plan counts, and half as wide; Z: along the lower track; Gap: from the wall to the platform.</summary>
        public readonly struct RearDoor
        {
            /// <summary>0 = out of the great hall, 1 and -1 out of the gallery behind the wing on that side of the plan.</summary>
            public readonly int Wing; public readonly float X, Half, Z, Gap; /* the platform over the floor of the hall */ public readonly float High; public readonly bool Open;
            public RearDoor(int wing, float x, float half, float z, float gap, float high, bool open) { Wing = wing; X = x; Half = half; Z = z; Gap = gap; High = high; Open = open; }
        }

        public sealed class Rear
        {
            /// <summary>On which side of the lower tracks it is, and which of the lower platforms is there.</summary>
            public int Side, Platform;
            /// <summary>The number of the track there, as the boards say it.</summary>
            public int Number;
            public RearDoor[] Doors;
            /// <summary>The line of the wall along the platform, in the frame of the lower station: along the track and across it; at every corner of the wall there are two of them.</summary>
            public Vector2[] Wall;
            /// <summary>From corner to corner of the building, along the lower track.</summary>
            public float Z0 => MathF.Min(Wall[0].X, Wall[Wall.Length - 1].X); public float Z1 => MathF.Max(Wall[0].X, Wall[Wall.Length - 1].X);
            /// <summary>What of it is along the platform.</summary>
            public float From, To;
            /// <summary>The same across the building, as its plan counts.</summary>
            public float X0, X1;
            /// <summary>The floor of the gallery behind that wing, over that of the hall; not a number: there is none.</summary>
            public float Right = float.NaN, Left = float.NaN;
            public float Gallery(int wing) => wing > 0 ? Right : Left;
            public int Open(int wing) => Doors.Count(d => d.Wing == wing && d.Open);
            /// <summary>How far the wall is from the track in the middle, at a place along it.</summary>
            public float At(float z)
            {
                bool up = Wall[Wall.Length - 1].X > Wall[0].X; for (int i = 1; i < Wall.Length; i++) { Vector2 p = up ? Wall[i - 1] : Wall[i], q = up ? Wall[i] : Wall[i - 1]; if (z >= p.X - 1e-3f && z <= q.X + 1e-3f && q.X - p.X > 1e-3f) return p.Y + (q.Y - p.Y) * Math.Clamp((z - p.X) / (q.X - p.X), 0f, 1f); }
                return z < Z0 == up ? Wall[0].Y : Wall[Wall.Length - 1].Y;
            }
            /// <summary>Is a place along the platform before one of the doors, or nearer to it than that?</summary>
            public bool Before(float a, float c, float more) => Doors.Any(d => d.Open && a < d.Z + d.Half + more && c > d.Z - d.Half - more);
        }

        /// <summary>From the back of the platform to that wall: there the gutter of its roof ends. The most there may be before a door; and how much nearer it may come when it is built.</summary>
        public const float RearGap = 0.75f, RearMost = 1.25f; const float RearGive = 0.08f;
        /// <summary>From the floor of the hall up to the platform there is room for so many steps in the wall. It cannot be lower than the floor: there is the ground.</summary>
        public const float RearRise = 1.8f;
        /// <summary>So far from a right angle the tracks may cross. Radians.</summary>
        public const float RearAskew = 2.05f * MathF.PI / 180f;

        /// <summary>The back wall and its doors, null = the hall stands apart from the lower platforms.</summary>
        public Rear AtBack { get; private set; }

        /// <summary>Why the back of the hall cannot be there.</summary>
        public enum RearWhy { None, /* there is a track on that side, not a platform: the hall stands apart, as other ones */ Apart, /* the lower platform does not get there */ Platform, /* it bends, or widens */ Bent, /* too high over the hall's floor, or too low */ High, /* the tracks do not cross at a right angle */ Askew }

        /// <summary>Is there such a hall at all: a grand one, turned, and lower platforms on the ground.</summary>
        public static bool CanRear(StationSpec up, StationShape lower) => up.Flank != null && up.Dress.Classic.Grand && up.Dress.Classic.Turn != 0 && lower.Raised == null;

        /// <summary>Can people get through that wall as the two stations stand? The upper one with its hall turned already.</summary>
        public static RearWhy RearFits(StationShape upper, StationShape lower) { RearOf(upper.Spec, upper.Bent, lower, new Survey(lower.Line), 0f, out RearWhy why); return why; }

        /// <summary>The platform behind the middle of the hall, over its floor.</summary>
        public static float RearHigh(StationShape upper, StationShape lower)
        {
            StationSpec up = upper.Spec; Alignment own = upper.Bent, line = lower.Bent; new Survey(lower.Line).Locate(StationShape.ToMap(own, ModernStation.Turned(up, up.Flank.Side, own).At(0f, up.Dress.Classic.Back)), out _, out _, out float z, 500f);
            return line.Origin.Y + lower.Spec.PlatformTop + line.Rise(z) - own.Origin.Y - up.Floor - 0.02f;
        }

        /// <summary>The wall as it stands: the hall belongs to "up" (its line "own"), the platforms to "lower". give: what a record may differ from the plan.</summary>
        internal static Rear RearOf(StationSpec up, Alignment own, StationShape lower, Survey under, float give, out RearWhy why)
        {
            why = RearWhy.Apart; Flank q = up.Flank; ClassicForm c = up.Dress.Classic; TurnedPlace t = ModernStation.Turned(up, q.Side, own); StationSpec low = lower.Spec; Alignment line = lower.Bent; Layout plan = lower.Plan; float floor = own.Origin.Y + up.Floor + 0.02f, level = line.Origin.Y + low.PlatformTop;
            Vector2 To(float x, float z) { under.Locate(StationShape.ToMap(own, t.At(x, z)), out float a, out _, out float v, 500f); return new Vector2(v, a); }       // along, across
            Vector2 mid = To(0f, c.Back); int side = MathF.Sign(mid.Y); if (side == 0 || !(side > 0 ? plan.RightSide : plan.LeftSide)) return null; why = RearWhy.Platform; var r = new Rear { Side = side, Platform = side > 0 ? plan.Platforms.Length - 1 : 0 }; r.Number = plan.Number(plan.Platforms[r.Platform]); float edge = side > 0 ? plan.Platforms[r.Platform].X1 : plan.Platforms[0].X0;
            float z0 = low.Z0 + 0.3f, z1 = low.PlatformEnd - 0.3f; float Gap(Vector2 p) => side * (p.Y - plan.At(edge, Math.Clamp(p.X, line.Z0, line.Z1)));
            // the wall: straight, but what lies between the corners of a wing stands back a little
            float X = c.Half, b0 = ClassicHall.BlockHalf, xc = X - ClassicHall.Corner, back = c.Back; var wall = new List<Vector2>(); void Piece(float a, float d, float z) { int n = Math.Max(1, (int)MathF.Ceiling((d - a) / 2f)); for (int i = 0; i <= n; i++) wall.Add(To(a + (d - a) * i / n, z)); }
            if (c.Wings) { Piece(-X, -xc, back); Piece(-xc, -b0, back - ClassicHall.Forward); } Piece(-b0, b0, back); if (c.Wings) { Piece(b0, xc, back - ClassicHall.Forward); Piece(xc, X, back); } r.Wall = wall.ToArray(); r.From = MathF.Max(z0 - 0.3f, r.Z0); r.To = MathF.Min(z1 + 0.3f, r.Z1);
            // as much of the building there is a platform behind
            r.X0 = float.MaxValue; r.X1 = float.MinValue; for (float x = -X; x <= X; x += 0.5f) { float z = To(x, back).X; if (z >= r.From && z <= r.To) { r.X0 = MathF.Min(r.X0, x); r.X1 = MathF.Max(r.X1, x); } }
            float least = float.MaxValue; foreach (Vector2 p in wall) if (p.X > z0 && p.X < z1) least = MathF.Min(least, Gap(p)); if (least == float.MaxValue) return null; why = RearWhy.Bent; if (least < RearGap - RearGive - give) return null;
            RearDoor Door(int wing, float x, float half, float z)
            {
                Vector2 p = To(x, z), a = To(x - half - 0.3f, z), d = To(x + half + 0.3f, z); float gap = Gap(p), high = level + line.Rise(p.X) - floor; bool there = MathF.Min(a.X, d.X) > z0 && MathF.Max(a.X, d.X) < z1 && gap < RearMost + (z < back - 0.1f ? ClassicHall.Forward : 0f) + give; return new RearDoor(wing, x, half, p.X, gap, high, there);
            }
            var doors = new List<RearDoor>(); foreach (float x in ClassicHall.RearBays) { RearDoor d = Door(0, x, ClassicHall.GrandGate, back); if (!d.Open && d.Z > z0 + 3f && d.Z < z1 - 3f) { why = RearWhy.Bent; return null; } doors.Add(d); }
            why = RearWhy.High; List<RearDoor> through = doors.FindAll(d => d.Open); if (through.Exists(d => !(d.High <= RearRise + give && d.High >= -give)) || through.Count > 1 && MathF.Abs(through[0].High - through[through.Count - 1].High) > 0.25f + give) return null;
            if (c.Wings) foreach (int g in new[] { -1, 1 })
            {
                var of = new List<RearDoor>(); for (int i = 0; i < 6; i++) of.Add(Door(g, g * (b0 + (i + 0.5f) * (xc - b0) / 6f), 2.0f, back - ClassicHall.Forward)); of.Add(Door(g, g * (xc + X) / 2f, 2.5f, back)); float floor1 = doors[g > 0 ? 4 : 0].High;
                // the gallery is as high as the platform at its middle door; where that slopes away from it a door stays shut
                RearDoor[] on = of.Where(d => d.Open).ToArray(); if (on.Length > 0) floor1 = on[on.Length / 2].High; doors.AddRange(of.Select(d => d.Open && MathF.Abs(d.High - floor1) < 0.13f + give / 4f && floor1 <= RearRise + give && floor1 >= -give ? d : new RearDoor(d.Wing, d.X, d.Half, d.Z, d.Gap, floor1, false))); if (g > 0) r.Right = floor1; else r.Left = floor1;
            }
            r.Doors = doors.ToArray(); if (!doors.Exists(d => d.Open)) { why = r.Doors.Any(d => d.Z > z0 + d.Half + 0.4f && d.Z < z1 - d.Half - 0.4f) ? RearWhy.High : RearWhy.Platform; return null; } why = RearWhy.None; return r;
        }

        /// <summary>Doors are shut where a stair, the way from the hall or a footbridge is before them; a gallery without one is none.</summary>
        void ShutRear(Rear r)
        {
            var taken = new List<(float A, float C)>(); foreach (Stair s in Stairs) if (s.Platform == r.Platform) { float a = s.Z(s.Lower(2.3f) - 0.3f), c = s.Z(s.Length + 1.2f); taken.Add((MathF.Min(a, c), MathF.Max(a, c))); } if (Door != null && Door.Platform == r.Platform) taken.Add((Door.Gap0 - 0.4f, Door.Gap1 + 0.4f)); foreach (Span o in Kept.Bridges) taken.Add(ModernStation.BridgeStrip(Lower.Spec, o));
            if (Lower.Bridge != 0f) taken.Add((Lower.Bridge - 14f, Lower.Bridge + 14f));
            for (int i = 0; i < r.Doors.Length; i++) { RearDoor d = r.Doors[i]; if (d.Open && taken.Exists(t => d.Z - 1.1f < t.C && d.Z + 1.1f > t.A)) r.Doors[i] = new RearDoor(d.Wing, d.X, d.Half, d.Z, d.Gap, d.High, false); }
            if (r.Open(1) == 0) r.Right = float.NaN; if (r.Open(-1) == 0) r.Left = float.NaN;
        }

        /// <summary>That wall, when the record says so.</summary>
        void CheckRear(float give)
        {
            if (!(Kept.Rear is float)) return; if (!CanRear(_upper.Spec, Lower) || Kept.Wrap /* the glass round both stations would be in its way */) throw new ArgumentException("cross: no back wall"); Rear r = RearOf(_upper.Spec, _up, Lower, _under, give, out RearWhy why) ?? throw new ArgumentException("cross: the back wall, " + why); ShutRear(r); if (!r.Doors.Any(d => d.Open)) throw new ArgumentException("cross: no way through the back wall");
            if (Kept.Gates.Exists(e => e.Side == r.Side && e.Z > r.Z0 - e.Half - 0.5f + give && e.Z < r.Z1 + e.Half + 0.5f - give) || Kept.Far is Entry f && f.Side == r.Side) throw new ArgumentException("cross: a gate at the back wall"); AtBack = r;
        }

        /// <summary>
        /// Where the hall has to be along the upper track, and by how much it is turned, for its back to lie along the lower platform. make: the upper station with its hall at a place and turned so much, with its line;
        /// at: near where that is; towards: 1 = the crossing lies farther along the upper track than the hall.
        /// </summary>
        public static RearWhy RearAt(Func<float, float, (StationSpec Spec, Alignment Bent)> make, StationShape lower, int towards, ref float at, out float skew)
        {
            skew = 0f; var under = new Survey(lower.Line); Layout plan = lower.Plan; Alignment line = lower.Bent; float place = at;
            // how far the wall is from the back of the platform: on both sides of its middle, and the least of all
            bool Look(float a, float s, out float left, out float right, out float least)
            {
                left = right = least = 0f; var (up, own) = make(a, s); if (up?.Flank == null) return false; TurnedPlace t = ModernStation.Turned(up, up.Flank.Side, own); ClassicForm c = up.Dress.Classic; float z0 = lower.Spec.Z0 + 0.3f, z1 = lower.Spec.PlatformEnd - 0.3f; int side = 0; float r = float.MaxValue;
                float Gap(float x, float z) { under.Locate(StationShape.ToMap(own, t.At(x, z)), out float across, out _, out float v, 500f); if (side == 0) side = across > 0f ? 1 : -1; Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0]; float gap = side * (across - plan.At(side > 0 ? p.X1 : p.X0, Math.Clamp(v, line.Z0, line.Z1))); if (v > z0 && v < z1) r = MathF.Min(r, gap); return gap; }
                Gap(0f, c.Back); left = Gap(-ClassicHall.RoomHalf, c.Back); right = Gap(ClassicHall.RoomHalf, c.Back); for (float x = -c.Half; x <= c.Half; x += 2f) Gap(x, c.Back - (MathF.Abs(x) > ClassicHall.BlockHalf && MathF.Abs(x) < c.Half - ClassicHall.Corner ? ClassicHall.Forward : 0f)); least = r == float.MaxValue ? MathF.Min(left, right) : r; return true;
            }
            { if (!Look(place, 0f, out _, out _, out _)) return RearWhy.Bent; var (up, own) = make(place, 0f); under.Locate(StationShape.ToMap(own, ModernStation.Turned(up, up.Flank.Side, own).At(0f, up.Dress.Classic.Back)), out float across, out _, out _, 500f); if (!(across > 0f ? plan.RightSide : plan.LeftSide)) return RearWhy.Apart; }
            const float wide = 2f * ClassicHall.RoomHalf, step = 0.02f;
            for (int i = 0; i < 8; i++)
            {
                if (!Look(place, skew, out float l, out float r, out _) || !Look(place, skew + step, out float l1, out float r1, out _)) return RearWhy.Bent; float slope = (r1 - l1 - r + l) / step; if (MathF.Abs(slope) < wide * 0.5f) return RearWhy.Askew; float turn = -(r - l) / slope; skew += turn; if (MathF.Abs(skew) > 0.2f) return RearWhy.Askew;
                if (!Look(place, skew, out _, out _, out float least)) return RearWhy.Bent; float off = least - RearGap - 0.01f; place += towards * off; if (MathF.Abs(off) < 0.004f && MathF.Abs(turn) < 2e-5f) { at = MathF.Round(place, 3); skew = MathF.Round(skew, 5); return MathF.Abs(skew) > RearAskew ? RearWhy.Askew : RearWhy.None; }
            }
            return RearWhy.Bent;
        }

        string RearText() => Kept.Rear is float s ? string.Format(CultureInfo.InvariantCulture, " rear:{0:0.#####}", s) : "";

        static void ParseRear(Record r, ref string[] w)
        {
            string last = w[w.Length - 1]; if (!last.StartsWith("rear:", StringComparison.Ordinal)) return; if (!float.TryParse(last.Substring(5), NumberStyles.Float, CultureInfo.InvariantCulture, out float s) || !(MathF.Abs(s) <= 0.1f)) throw new InvalidDataException("cross"); r.Rear = s; w = w.Take(w.Length - 1).ToArray(); if (w.Length < 6) throw new InvalidDataException("cross");
        }
    }
}
