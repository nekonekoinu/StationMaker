using System;
using System.Globalization;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A building out of a plugin that stands before the gates, as high as the street: people come from the street through its door, go straight
    /// through it, up the steps and through the gates onto the platform. A station keeps only its measures, because people walk there: with
    /// the plugin gone the way stays the same, under a plain roof.
    /// </summary>
    public sealed class Ahead
    {
        public const float LeastDeep = 2f, MostDeep = 80f, LeastHalf = 2f, MostHalf = 239f /* as long as the longest station */, MostOwn = 240f /* and how deep a building of this program may be */;
        /// <summary>Between the foot of the steps and its back wall.</summary>
        public const float Gap = 0.3f;

        /// <summary>From its back to its front; half its width; and how far to the right of its middle, seen from the street, the way through it is.</summary>
        public readonly float Deep, Half, Door;
        /// <summary>How much farther from the platform than need be: it is straight, and on the inner side of a curve its ends come nearer to the platform. 0 up to 0.56.0.</summary>
        public readonly float Off;
        /// <summary>The most of it; and by how much a platform that bends away from it may leave it.</summary>
        public const float MostOff = 6f;
        const float Clear = 0.6f;

        public Ahead(float deep, float half, float door, float off = 0f)
        {
            Off = Up(off) + 0f; Deep = Up(deep); Half = Up(half); Door = MathF.Round(door * 10f) / 10f;
            if (!(Deep >= LeastDeep && Deep <= MostOwn) || !(Half >= LeastHalf && Half <= MostHalf) || !(MathF.Abs(Door) <= Half) || !(Off >= 0f && Off <= MostOff)) throw new ArgumentException("ahead");
        }

        /// <summary>Roughly the tightest curve it can stand beside, for the player.</summary>
        public float LeastRadius => MathF.Ceiling(Widest * Widest / (2f * MostOff) / 10f) * 10f;

        static float Up(float v) => MathF.Ceiling(v * 10f - 0.05f) / 10f;

        /// <summary>How far it reaches from the way through it along the track (g = 1: towards its end). side: 1 = it stands right of the track.</summary>
        public float Reach(int side, int g) => Half - g * side * Door;
        public float Widest => Half + MathF.Abs(Door);
        public bool Same(Ahead o) => o != null && o.Deep == Deep && o.Half == Half && o.Door == Door && o.Off == Off;

        public string ToText() { string N(float v) => (v == 0f ? 0f : v).ToString("G9", CultureInfo.InvariantCulture); return N(Deep) + " " + N(Half) + " " + N(Door) + (Off == 0f ? "" : " " + N(Off)); }
        public static Ahead Parse(string s)
        {
            string[] w = s.Split(' '); if (w.Length != 3 && w.Length != 4) throw new System.IO.InvalidDataException("ahead"); float F(string t) => float.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture); return new Ahead(F(w[0]), F(w[1]), F(w[2]), w.Length > 3 ? F(w[3]) : 0f);
        }

        public Ahead Set(float off) => new Ahead(Deep, Half, Door, off);

        /// <summary>
        /// The platform behind it, seen from the building, which is straight: by how much its back comes nearer than at the door, and by how much it goes away, in metres.
        /// line: that of the way in, at: where the door is on it, side as in Reach.
        /// </summary>
        public void Behind(Alignment line, Layout plan, int side, float at, out float nearer, out float away)
        {
            nearer = away = 0f; Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0]; float edge = side > 0 ? p.X1 : p.X0; Vector3 At(float x, float z) { Vector3 v = line.Map(new Vector3(x, 0f, z)); v.Y = 0f; return v; }
            Vector3 o = At(plan.At(edge, at), at), d = Vector3.Normalize(At(side * 10f, at) - At(0f, at)); float from = -Reach(side, -1), to = Reach(side, 1); int n = Math.Max(4, (int)MathF.Ceiling((to - from) / 4f));
            for (int i = 0; i <= n; i++)
            {
                // where the platform is opposite to this place of the building
                float want = from + (to - from) * i / n, z = at + want; Vector3 q = default; for (int k = 0; k < 6; k++) { q = At(plan.At(edge, z), z) - o; float along = Vector3.Dot(q, new Vector3(-d.Z, 0f, d.X)) * side; z += want - along; }
                float by = Vector3.Dot(q, d); nearer = MathF.Max(nearer, by); away = MathF.Max(away, -by);
            }
        }

        /// <summary>How far off it has to be so that the platform does not run into it, or NaN when the track bends too much for a building this wide. room: from the platform to its back when that is 0.</summary>
        public float Needs(Alignment line, Layout plan, int side, float at, float room)
        {
            // a footbridge moves the door by a few metres, and on a curve that turns the building: so from both sides of the place, too
            float nearer = 0f, away = 0f; foreach (float by in new[] { -5f, 0f, 5f }) { Behind(line, plan, side, at + by, out float n, out float a); nearer = MathF.Max(nearer, n); away = MathF.Max(away, a); }
            float off = Up(MathF.Max(0f, nearer + Clear - room)); return away > MostOff || off > MostOff ? float.NaN : off;
        }
    }

    public sealed partial class StationSpec
    {
        /// <summary>The station house is a building out of a plugin; null = the program's own.</summary>
        public Ahead Ahead;
    }

    public static partial class ModernStation
    {
        /// <summary>How much farther from the track than others the square before a station house is.</summary>
        public static float OutOf(StationSpec s) => s.Ahead == null ? HouseOut : MathF.Round((s.Dress.Classic == null ? 0f : ClassicAt(s) - s.Ahead.Off - 1.8f) * 10f) / 10f + MathF.Round((s.Ahead.Deep + s.Ahead.Off + 1.2f) * 10f) / 10f;
        /// <summary>How far a station house has to be from the ends of its section.</summary>
        public static float SideOf(Ahead a) => a == null ? HouseSide : MathF.Max(GateSide, a.Widest + 1f);
        /// <summary>From the back of the platform to that building, at least: where the street is as high as the platform.</summary>
        public static float AheadRoom(StationSpec s) => GateFoot(s, s.PlatformTop, false, true) + Ahead.Gap;
        /// <summary>From the back of the platform to that building.</summary>
        public static float AheadAt(StationSpec s, float street) => s.Dress.Classic != null ? ClassicAt(s) : GateFoot(s, street, false, true) + Ahead.Gap + s.Ahead.Off;

        /// <summary>The name under which the mesh says where a building of the game's own stands: P = on the ground at its back, in the middle of the way through; D = to the street.</summary>
        public const string AheadMark = "@ahead";

        /// <summary>In the frame of the platform's face, like GateHouse.</summary>
        static void AheadHouse(MeshBuilder b, StationSpec s, float street)
        {
            if (s.Dress.Classic != null) { ClassicSide(b, s, street); return; }
            Ahead a = s.Ahead; Matrix4x4 was = b.X; float c = GateAt(s), x = s.Outer + AheadAt(s, street); GateHouse(b, s, street, null, true, a);
            Vector3 back = b.Place(P(x, street, c)), d = b.Place(P(x + 1f, street, c)) - back; d.Y = 0f; d = Vector3.Normalize(d);
            if (b.Lod == 0) b.Mesh.Things.Add(new Stand { Name = AheadMark, P = back, D = d });
            HouseModel h = s.Look.House; if (h == null) { AheadRoof(b, s, a, x, c, street); return; }
            Vector3 right = Vector3.Cross(Vector3.UnitY, -d);       // of who looks at it from the street
            if (h.Model != null)
            {
                Glb g = h.Model.Lods[b.Lod]; b.Free(Frame(back + d * (h.Min.Z + h.Deep) - right * ((h.Min.X + h.Max.X) / 2f + h.Door) + new Vector3(0f, h.Up, 0f)));
                if (g != null) b.Rigid(g); foreach (Lamp l in h.Model.Lods[0].Lamps) b.Lamp(l.P, l.Power, l.Room);
            }
            if (h.Name is Vector3 n0)
            {
                b.Free(Frame(back + right * n0.X + new Vector3(0f, n0.Y, 0f) + d * (a.Deep - n0.Z)));
                b.Box(-2.55f, 2.55f, -0.35f, 0.35f, 0f, 0.10f, Mat.SteelDark, 0.02f); b.NameFace(P(0f, 0f, -0.008f), -Vector3.UnitZ, 4.9f, 0.6125f, false);
            }
            b.Bound(was);
            // its own right, up, and away from the street
            Matrix4x4 Frame(Vector3 at) => new Matrix4x4(right.X, 0f, right.Z, 0f, 0f, 1f, 0f, 0f, -d.X, 0f, -d.Z, 0f, at.X, at.Y, at.Z, 1f);
        }

        /// <summary>What stands there without the plugin: a roof on posts over the way.</summary>
        static void AheadRoof(MeshBuilder b, StationSpec s, Ahead a, float x, float c, float street)
        {
            float end = x + a.Deep, y = street + 3.1f, half = 2.2f; b.Box(x - 0.1f, end, y, y + 0.16f, c - half, c + half, Mat.SteelWhite, 0.02f);
            b.Quad(P(x - 0.1f, y - 0.004f, c - half + 0.05f), P(end - 0.05f, y - 0.004f, c - half + 0.05f), P(end - 0.05f, y - 0.004f, c + half - 0.05f), P(x - 0.1f, y - 0.004f, c + half - 0.05f), -Vector3.UnitY, Mat.Wood);
            int n = Math.Max(1, (int)MathF.Round(a.Deep / 4f)); for (int i = 0; i <= n; i++) foreach (int g in new[] { -1, 1 }) { float p = x + 0.2f + (a.Deep - 0.5f) * i / n; b.Beam(P(p, street - 0.4f, c + g * (half - 0.2f)), P(p, y, c + g * (half - 0.2f)), 0.12f, 0.12f, Mat.SteelWhite, up: Vector3.UnitZ); }
            b.LampRow(P(x + 0.5f, y - 0.15f, c), P(end - 0.5f, y - 0.15f, c), 4f, 0.8f);
            b.Box(end + 0.02f, end + 0.10f, y - 0.30f, y + 0.44f, c - 2.55f, c + 2.55f, Mat.SteelDark, 0.02f); b.NameFace(P(end + 0.108f, y + 0.07f, c), Vector3.UnitX, 4.9f, 0.6125f, false);
        }
    }

    /// <summary>The building a plugin brings for Ahead: a model of its own, or the name of an asset the game has.</summary>
    public sealed class HouseModel
    {
        /// <summary>The name of the asset; null = Model.</summary>
        public string Asset;
        /// <summary>Already turned so that its front looks to -z and its right side, seen from the street, is +x.</summary>
        public Model3 Model; public Vector3 Min, Max;
        /// <summary>Quarter turns of an asset; of a model they are done already.</summary>
        public int Turn;
        /// <summary>See Ahead.Door; how much higher it stands than the street.</summary>
        public float Door, Up;
        /// <summary>The middle of the board with the name: to the right of the way through, above the street, and back from the foremost point. Null = there is none.</summary>
        public Vector3? Name;
        /// <summary>The parts of an asset's model that are the house, by their names; null = all.</summary>
        public string[] Parts;
        /// <summary>From its front to the wall towards the platform, when something of it goes farther back; null = nothing does.</summary>
        public float? Back;

        public float Deep => Back ?? Max.Z - Min.Z;
        /// <summary>For a model; an asset is measured in the game.</summary>
        public Ahead Measures => Model == null ? null : new Ahead(Deep, (Max.X - Min.X) / 2f, Door);
    }

    public sealed partial class Walkways
    {
        /// <summary>The square, seen from a station house of its own kind; see ModernStation.OutOf.</summary>
        void ThroughAhead(StationSpec s, Func<float, float, Vector3> at, float ground, float y, float end)
        {
            // down the steps, then level through the building to the street
            float slim = ModernStation.GateFoot(s, ground, false, true), steps = slim - ModernStation.GateFoot(s, y, false, true); int from = Node(), top = Node(), last = Node();
            Link(from, top, at(-1.2f, y), at(slim - steps, y)); if (steps < 0.5f) { Link(top, last, at(slim - steps, y), at(end + 1.1f, ground)); return; }
            int bottom = Node(); Link(top, bottom, at(slim - steps, y), at(slim + 0.2f, ground)); Link(bottom, last, at(slim + 0.2f, ground), at(end + 1.1f, ground));
        }
    }
}
