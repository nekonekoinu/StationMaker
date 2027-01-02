using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class StationSpec
    {
        public float Radius = 0f, Slope = 0f;
        public Alignment Track;             // a free curve; replaces Radius and Slope
        public Alignment Line => (Track ?? new Alignment(Radius, Slope)).With(Plan);
        public float Length = 124f;         // platform length
        /// <summary>The ends of the platforms, seen from the middle of the hall, and halfway between them.</summary>
        public float Z0 => From ?? Mid - Length / 2f;
        public float Z1 => To ?? Mid + Length / 2f;
        /// <summary>A station with several halls is made of one section for each, and this is one of them: where it begins and ends when that is not at the end of the platforms.</summary>
        public float? From, To;
        /// <summary>For a section: the one the place where trains stop is in.</summary>
        public bool Stops = true;
        /// <summary>Where trains stop and passengers wait for them, halfway along the whole platforms or as far from there as Dress.Stop says; null = in another section.</summary>
        public float? StopZ
        {
            get
            {
                float z = Mid + Dress.Stop; if (From == null && To == null) return z; if (!Stops) return null;
                if (From != null) z = MathF.Max(z, From.Value + 4f); if (To != null) z = MathF.Min(z, To.Value - 4f); return z;
            }
        }
        /// <summary>The part of the platforms where people may wait ends a little before their ends.</summary>
        public float Wait0 => Z0 + (From == null ? 1.5f : 0.3f);
        public float Wait1 => Z1 - (To == null ? 1.5f : 0.3f);
        public float Mid => Track?.Mid ?? 0f;
        /// <summary>Elevated stations: the ends of the canopies. They cover the hall, also when that is not halfway.</summary>
        public float Roof0 => From != null ? Z0 : Mid == 0f ? -Length * Canopy / 2f : MathF.Max(Z0, MathF.Min(Mid - Length * Canopy / 2f, -Viaduct.End(Extra) - 3f));
        public float Roof1 => To != null ? Z1 : Mid == 0f ? Length * Canopy / 2f : MathF.Min(Z1, MathF.Max(Mid + Length * Canopy / 2f, Viaduct.End(Extra) + 3f));
        /// <summary>The same for the others: how far the canopies reach from the hall to the end (dir = 1) or to the start (-1), at least a piece beyond the stairs.</summary>
        public float Roof(int dir, float least)
        {
            if (dir > 0 ? To != null : From != null) return dir > 0 ? Z1 : -Z0; if (Mid == 0f) return Length * Canopy / 2; float side = dir > 0 ? Z1 : -Z0; return MathF.Max(side - Length * (1f - Canopy) / 2f, MathF.Min(side - 1f, least));
        }
        public float TrackHalf = 2.0f;      // track centre from the middle of the double track
        public float Edge = 3.65f;          // platform edge from the middle
        public float PlatformWidth = 5.6f;
#if CHECK_TOP       // only for checks of stations with other platforms than those on record
        public static readonly float UsualTop = float.Parse(Environment.GetEnvironmentVariable("TOP"), System.Globalization.CultureInfo.InvariantCulture);
#else
        public const float UsualTop = 0.45f;   // as the game's own stations
#endif
        /// <summary>Above the line the wheels run on; the rails end 5 cm above it.</summary>
        public float PlatformTop = UsualTop;
        /// <summary>The same for trains of the underground alone; the game's own such stations have 0.85 to 1 m.</summary>
        public const float SubwayTop = 0.85f;
        /// <summary>Which of the tracks belong to the underground, which takes its power from a rail and has no overhead wires; null = none.</summary>
        public bool[] Subway;
        public bool IsSubway(int track) => Subway != null && Subway[track];
        /// <summary>Which of the other tracks have no overhead wires either: those of other mods for diesel trains or with a third rail; null = none.</summary>
        public bool[] Unwired;
        public bool NoWire(int track) => IsSubway(track) || Unwired != null && Unwired[track];
        /// <summary>Overhead wires are needed.</summary>
        public bool Wired { get { bool[] any = Subway ?? Unwired; if (any == null) return true; for (int i = 0; i < any.Length; i++) if (!NoWire(i)) return true; return false; } }
        public const float UsualFloor = 8.4f;
        /// <summary>The hall hangs over a road, see Over; null = it stands on the ground.</summary>
        public Over Over;
        /// <summary>For elevated tracks: height of the ground at each row of columns (Viaduct.Rows), from the track at the middle; not a number = no column there.</summary>
        public float[] Ground;
        /// <summary>The hall is on the ground under the tracks; its floor is then below zero.</summary>
        public bool Elevated => Floor < 0f;
        /// <summary>Side of the way in from the street (1 right, -1 left), and whether the other side has one too: only the hall of an elevated station looks different for it.</summary>
        public int Front = 1; public bool Back = true;
        /// <summary>The way in is through an end wall of the hall instead, see EndDoor: 1 = the one towards the end of the station, -1 = the other, 0 = none is.</summary>
        public int Toward;
        /// <summary>With Toward: how many ways in there are at the sides of the hall as well; 1 = on the side of Front.</summary>
        public int Flanks;
        /// <summary>Has a hall under the tracks a way in on this side?</summary>
        public bool Exit(int side) => Toward == 0 ? side == Front || Back : Flanks == 2 || Flanks == 1 && side == Front;
        /// <summary>A section without a hall, with gates at the back of its side platforms; Street and StreetBack are the ground there, from the track at the gate.</summary>
        public bool Gate; public float Street, StreetBack;
        /// <summary>A section on elevated tracks with nothing but its platforms on their columns, between or beside the parts that have a way in.</summary>
        public bool Bare;
        /// <summary>A section on the ground of a station that stands on a slope: how far down the outer walls of its platforms go.</summary>
        public float Down;
        /// <summary>There is nothing but gates, see Halt.cs.</summary>
        public bool Halt;
        /// <summary>A gate section: the way in on the front side is a station house (ModernStation.StationHouse), not a gate house. The square before the gates on that side is the building's own lot.</summary>
        public bool House, Lot;
        /// <summary>Where the footbridge over the tracks of a station with gates is, see ModernStation.FootBridge; 0 = none.</summary>
        public float Bridge;
        /// <summary>A terminus: the hall stands across the end of the tracks (ModernStation.HeadHouse); Street is the ground before it, from the track where the platforms end.</summary>
        public bool Head;
        /// <summary>Those of a terminus go on past the end of the line up to its hall.</summary>
        public float PlatformEnd => Ends ? Z1 + ModernStation.HeadGap : Z1;
        /// <summary>The tracks end there, before a hall: that of a terminus, or the one of a building round two crossing tracks (Cross.EndHall).</summary>
        public bool Ends => Head || HighEnd || Under?.Kept.Ending != null;
        /// <summary>The lower one of two crossing tracks is elevated as well: its platforms stand on columns, Ground is what is below them, and people only come from the upper one.</summary>
        public bool Raised;
        /// <summary>This section on elevated tracks is the last one and the tracks end there: a floor joins its platforms behind the buffers, see HighEnd.cs.</summary>
        public bool HighEnd;
        /// <summary>The end of all that it has over the ground.</summary>
        public float Last => HighEnd ? PlatformEnd + ModernStation.HighEndDeep : Z1;
        /// <summary>Elevated stations: the stairs fold up inside the building (Well) instead of running along the platforms outside it.</summary>
        public bool Inside;
        /// <summary>Elevated stations with a long hall: where further stairs are, from the middle; null = only the one there.</summary>
        public float[] Wells;
        /// <summary>The same: where escalators begin that go in one piece from the hall up to the platforms; null = there are none.</summary>
        public float? RisingAt;
        /// <summary>Those escalators, if they fit into the hall.</summary>
        public Rising Rising { get { if (!_risen) { _rising = RisingAt is float at ? Rising.Make(this, at) : null; _risen = true; } return _rising; } }
        Rising _rising; bool _risen;
        /// <summary>Metres by which the hall in the middle is longer than usual at either end, along the track. One vault of its roof more for each Bay of it.</summary>
        public float Extra;
        public const float Part = 7.5f, MostExtra = 52.5f;      // up to a hall 120 m long; up to 0.57.0 it was 45 m
        /// <summary>The tracks lie in a cutting; null = they do not. Street and StreetBack are the ground at the exits then, from the track at the hall.</summary>
        public Cut Cut;
        /// <summary>The ground at the exit on this side, from the track at the hall.</summary>
        public float Level(int side) => Cut == null ? 0f : side == Front ? Street : StreetBack;
        /// <summary>The same where the stairs to the street end, from the track there.</summary>
        public float Foot(int side)
        {
            if (Cut == null) return 0f; float y = Level(side), at = y; if (Grand != null) return y; for (int i = 0; i < 4; i++) at = y - Line.Rise(HallEnd + Walkways.ExitLength(Floor - at)); return at;
        }
        /// <summary>From the middle to the end of the hall over the tracks (not the one on the ground, see Viaduct.End).</summary>
        public float HallEnd => Grand?.FaceZ ?? 7.5f + Extra;
        /// <summary>Covered ways to other stations, in map coordinates; null = none.</summary>
        public IReadOnlyList<Vector3[]> Links;
        /// <summary>The store beside the square in front; null = none.</summary>
        public Mall Mall;
        /// <summary>Storeys of the building over the hall, see ModernStation.Tower; 0 = none.</summary>
        public int Tower;
        /// <summary>The storeys over the station are a building of their own, see ModernStation.BuildTower; the station itself ends with a flat roof.</summary>
        public bool TowerApart;
        /// <summary>The number of the first bay of columns of this section, see ModernStation.ShopBays.</summary>
        public int FirstBay;
        /// <summary>The building round the place where the tracks cross another station; null = none.</summary>
        public Hub Hub;
        /// <summary>What was added to the looks.</summary>
        public Dress Dress = Plain; public static readonly Dress Plain = new Dress();
        public float Floor = UsualFloor;    // concourse floor; its girders must clear the upper overhead wire (7.1 m)
        public Recipe Look = Recipe.Get(null);
        public float Bay => Look.Bay;           // canopy columns
        public float Canopy => Look.Share;      // part of the platform length under the canopy
        public Layout Plan = Layout.Double;
        /// <summary>Edge and Outer are those of a platform beside an ordinary double track; the parts are made there and moved to where the platform is.</summary>
        public float Outer => Edge + PlatformWidth;
        public float HallX => Plan.HallX;
    }

    /// <summary>Contemporary two-track station: side platforms, wing canopies and a glazed concourse over the tracks.</summary>
    public static partial class ModernStation
    {
        const float PlainHallX = 13.6f; // half width across an ordinary double track

        // sign atlas regions (x, y, w, h)
        static readonly Vector4 SignTrack = new Vector4(256, 256, 768, 256),    // beside its number, see TrackSign
           
            SignExit = new Vector4(0, 512, 1024, 256), SignGates = new Vector4(1024, 512, 1024, 256), Vending = new Vector4(0, 768, 640, 1024),
            Poster1 = new Vector4(640, 768, 704, 1024), Poster2 = new Vector4(1344, 768, 704, 1024), Clock = new Vector4(0, 1792, 256, 256),
            NoEntry = new Vector4(256, 1792, 256, 256), Lift = new Vector4(512, 1792, 256, 256), TicketMachine = new Vector4(768, 1792, 256, 256), KioskSign = new Vector4(1024, 1792, 1024, 128);

        static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
        static Vector2 Q(float x, float y) => new Vector2(x, y);

        delegate void Part(MeshBuilder b, StationSpec s);

        /// <summary>The parts a recipe can name.</summary>
        static readonly Dictionary<string, Part> s_Parts = new Dictionary<string, Part>
        {
            ["platform"] = (b, s) => { foreach (Face f in Faces(s)) { b.X = f.X; Platform(b, s, f.Half, f.Of.Island, 0f, s.Gaps(f.Of)); } },
            ["stairs"] = (b, s) => { if (s.Grand == null) PlatformStairs(b, s); },
            ["canopy"] = Canopies,
            ["furniture"] = Furniture,
            ["street"] = (b, s) => { if (s.Grand == null) foreach (int side in new[] { 1, -1 }) { b.X = Matrix4x4.CreateTranslation(s.Plan.Shift, 0, 0) * Matrix4x4.CreateScale(side, 1, 1); if (s.Cut == null) OutsideStair(b, s); else if ((side == s.Front || s.Back) && !s.FrontDoor(side)) CutExit(b, s, side); } },
            ["concourse"] = (b, s) => { if (s.Grand != null) GrandStation(b, s); else Concourse(b, s); },
        };

        public static bool Knows(string part) => s_Parts.ContainsKey(part);

        public static Mesh Build(StationSpec s, int lod = 0)
        {
            return Build(new MeshBuilder(s.Line, lod) { Swap = s.Look.Materials, Classic = s.Dress.Classic != null }, s);
        }

        static Mesh Build(MeshBuilder b, StationSpec s)
        {
            int lod = b.Lod;
            foreach (string p in s.Look.Parts) { b.X = Matrix4x4.Identity; if (s.Head) { if (s_Head.TryGetValue(p, out Part own)) own(b, s); } else if (!s.Gate) (s.Elevated ? s_High : s_Parts)[p](b, s); else if (s_Gate.TryGetValue(p, out Part part)) part(b, s); }
            b.X = Matrix4x4.Identity; if (s.Dress.Doors) PlatformDoors(b, s); RestOfGlass(b, s); if (s.Dress.Shops && (!s.Dress.Let || ShowApart)) ShopRow(b, s); TrackFence(b, s); if (s.Cut != null) { CutWalls(b, s); b.X = Matrix4x4.Identity; }
            if (s.Mall != null) AddMall(b.Mesh, s, lod); if (s.Links != null) AddPassages(b.Mesh, s, lod); if (s.Hub != null) AddHub(b, s); return b.Mesh;
        }

        /// <summary>The whole station: with several halls the sections one after the other, in the frame of the first hall.</summary>
        /// <param name="alone">Without the platforms on the other track, see Cross.</param>
        public static Mesh Build(StationShape shape, int lod = 0, bool alone = false)
        {
            Mesh all = Build(shape.Spec, lod);
            for (int i = 1; i < shape.Sections.Count; i++)
            {
                StationShape.Section s = shape.Sections[i]; Add(Build(s.Spec, lod), s.Line);
            }
            if (shape.Cross != null && !alone) Add(Build(shape.Cross.Lower.Spec, lod), shape.Cross.Lower.Line); return all;
            void Add(Mesh m, Alignment line) => Join(shape, all, m, line);
        }

        /// <summary>Adds what was made in the frame of a section.</summary>
        static void Join(StationShape shape, Mesh all, Mesh m, Alignment line)
        {
            {
                float turn = line.Heading - shape.Line.Heading, c = MathF.Cos(turn), n = MathF.Sin(turn);
                Vector3 Turn(Vector3 v) => new Vector3(v.X * c + v.Z * n, v.Y, -v.X * n + v.Z * c); Vector3 o = shape.FromMap(line.Origin);
                foreach (Vtx v in m.V) all.V.Add(new Vtx { P = o + Turn(v.P), N = Turn(v.N), UV = v.UV, Seed = v.Seed });
                all.M.AddRange(m.M); foreach (Lamp l in m.Lamps) all.Lamps.Add(new Lamp { P = o + Turn(l.P), Power = l.Power, Room = l.Room }); foreach (Belt e in m.Belts) all.Belts.Add(e.Moved(p => o + Turn(p)));
                foreach (Stand t in m.Things) all.Things.Add(new Stand { Name = t.Name, P = o + Turn(t.P), D = Turn(t.D) });
            }
        }

        /// <summary>One edge of a platform with the track before it. X puts a part made for the right platform of a double track there (its edge at Edge, everything else farther right).</summary>
        struct Face { public Layout.Platform Of; public int Track; public Matrix4x4 X; public float Half; }

        /// <summary>Half = how far this face's part of the platform reaches in: all of a side platform, half of an island.</summary>
        static IEnumerable<Face> Faces(StationSpec s)
        {
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float half = p.Island ? p.Width / 2f : s.PlatformWidth;
                if (p.Left >= 0) yield return new Face { Of = p, Track = p.Left, X = Matrix4x4.CreateTranslation(p.X0 - s.Edge, 0, 0), Half = half };
                if (p.Right >= 0) yield return new Face { Of = p, Track = p.Right, X = Matrix4x4.CreateScale(-1, 1, 1) * Matrix4x4.CreateTranslation(p.X1 + s.Edge, 0, 0), Half = half };
            }
        }

        static Matrix4x4 Centre(Layout.Platform p) => Matrix4x4.CreateTranslation(p.Middle, 0, 0);

        // ---------------------------------------------------------------- platform

        static void Platform(MeshBuilder b, StationSpec s, float half, bool island, float open = 0f, List<(float A, float C)> gaps = null)
        {
            // an island is made of two such halves without the kerb at the back
            float h = s.PlatformTop, z0 = s.Z0, z = s.PlatformEnd, e = s.Edge, o = e + half, back = island ? o : o - 0.28f;
            // surface: coping, white line, tactile strip, paving
            float c1 = e + 0.62f, w1 = e + 0.70f, t0 = e + 0.86f, t1 = t0 + 0.40f;
            b.UVOrigin = Q(e, 0);
            b.Quad(P(e + 0.02f, h, z0), P(c1, h, z0), P(c1, h, z), P(e + 0.02f, h, z), Vector3.UnitY, Mat.Coping);
            b.Quad(P(c1, h, z0), P(w1, h, z0), P(w1, h, z), P(c1, h, z), Vector3.UnitY, Mat.WhiteLine);
            b.UVOrigin = Q(w1, 0);
            b.Quad(P(w1, h, z0), P(t0, h, z0), P(t0, h, z), P(w1, h, z), Vector3.UnitY, Mat.Paver);
            b.UVOrigin = Q(t0, 0);
            b.Quad(P(t0, h + 0.003f, z0), P(t1, h + 0.003f, z0), P(t1, h + 0.003f, z), P(t0, h + 0.003f, z), Vector3.UnitY, Mat.Tactile);
            b.UVOrigin = Q(t1, 0);
            if (s.Elevated || s.Under?.Down != null) PavingAroundStairs(b, s, t1, back, island); else b.Quad(P(t1, h, z0), P(back, h, z0), P(back, h, z), P(t1, h, z), Vector3.UnitY, Mat.Paver);
            b.UVOrigin = Vector2.Zero;
            // kerb along the back
            if (open > 0f) { float g = GateAt(s); foreach (var (a, c) in new[] { (z0, g - open), (g + open, z) }) b.Box(o - 0.28f, o, -s.Wall, h + 0.18f, a, c, Mat.Concrete, 0.015f, MeshBuilder.Skip.NegY); }
            else if (!island) { foreach (var (a, c) in Cross.Without(z0, z, gaps)) b.Box(o - 0.28f, o, -s.Wall, h + 0.18f, a, c, Mat.Concrete, 0.015f, MeshBuilder.Skip.NegY); Sills(b, s, gaps); }
            // overhanging edge slab and the wall set back under it
            b.Extrude(new[] { Q(e, h - 0.20f), Q(e + 0.34f, h - 0.22f), Q(e + 0.34f, h - 0.001f), Q(e + 0.02f, h - 0.001f), Q(e, h - 0.02f) }, z0, z, false, Mat.Coping);
            b.Grain(P(e + 0.34f, h - 0.2f - Trims.Of(Mat.TrackWall).High, z0), P(0f, Trims.Of(Mat.TrackWall).High, z - z0), 2); b.Quad(P(e + 0.34f, -0.3f, z0), P(e + 0.34f, h - 0.2f, z0), P(e + 0.34f, h - 0.2f, z), P(e + 0.34f, -0.3f, z), -Vector3.UnitX, s.Look != null && (s.Look.Materials != null && s.Look.Materials[(int)Mat.Concrete] != Mat.Concrete || s.Look.Colors.ContainsKey(Mat.Concrete) || s.Look.Skins.ContainsKey(Mat.Concrete)) ? Mat.Concrete : Mat.TrackWall);     // a look with a concrete of its own keeps it here too
            for (float p = z0 + 1; p < z; p += 4f) b.Box(e + 0.20f, e + 0.36f, -0.3f, h - 0.2f, p - 0.14f, p + 0.14f, Mat.Concrete, 0.01f);
            foreach (int g in new[] { -1, 1 })
            {
                if (g > 0 ? s.To != null || s.Ends : s.From != null)    // the platform goes on
                {
                    // on a slope one looks under it from the next section, which stands on columns
                    if (s.Down > 0f) { float at = g > 0 ? z : z0; b.Box(e + 0.34f, o - (island ? 0f : 0.28f), -s.Down, h - 0.05f, at, at - g * 0.25f, Mat.Concrete, 0f, MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegY); }
                    continue;
                }
                float end = g > 0 ? z : z0; b.Box(e + 0.344f, o, -MathF.Max(0.3f, s.Wall), h - 0.001f, end, end - g * 0.25f, Mat.Concrete, 0f, MeshBuilder.Skip.PosY);
                // end fence with gate and sign
                float fz = end - g * 0.35f;
                float wide = island ? half + Growth(b, o, e, fz) : half, sign = 2.2f;
                if (b.A.Strays && island)
                {
                    // as wide as the platform is here, bars and sign in their usual size; none where nothing is left of it between the yellow strips
                    float left = wide - 1.35f; if (left < 0.25f) continue; sign = MathF.Min(sign, 1.35f + left / 2f); b.Hold(P(e, h, fz));
                    Fence(b, P(e + 1.35f, h, fz), P(e + wide, h, fz), 1.15f); if (left < 0.6f) { b.Release(); continue; }
                }
                else Fence(b, P(e + 1.35f, h, fz), P(island ? o : o - 0.14f, h, fz), 1.15f);
                b.SignFace(P(e + sign, h + 0.72f, fz - g * 0.045f), P(0, 0, -g), 0.42f, 0.42f, NoEntry);
                b.Box(sign == 2.2f ? e + 1.98f : e + sign - 0.22f, sign == 2.2f ? e + 2.42f : e + sign + 0.22f, h + 0.5f, h + 0.94f, fz - g * 0.04f, fz - g * 0.02f, Mat.SteelWhite); b.Release();
            }
        }

        /// <summary>How much wider than planned a part of a platform from x0 (its edge) to x1 is at z, in the frame of X.</summary>
        static float Growth(MeshBuilder b, float x1, float x0, float z) => !b.A.Strays ? 0f : (b.A.Stray(Vector3.Transform(P(x1, 0f, z), b.X)) - b.A.Stray(Vector3.Transform(P(x0, 0f, z), b.X))) * b.X.M11;

        static void Fence(MeshBuilder b, Vector3 p, Vector3 q, float h)
        {
            Vector3 d = q - p; float len = d.Length(); d /= len; int n = Math.Max(1, (int)MathF.Round(len / 1.6f));
            for (int i = 0; i <= n; i++) b.Beam(p + d * (len * i / n), p + d * (len * i / n) + P(0, h, 0), 0.05f, 0.05f, Mat.SteelWhite);
            b.Beam(p + P(0, h, 0), q + P(0, h, 0), 0.06f, 0.05f, Mat.SteelWhite);
            b.Beam(p + P(0, 0.12f, 0), q + P(0, 0.12f, 0), 0.04f, 0.04f, Mat.SteelWhite);
            int k = (int)(len / 0.11f);
            for (int i = 1; i < k; i++) { Vector3 a = p + d * (len * i / k); b.Beam(a + P(0, 0.12f, 0), a + P(0, h - 0.02f, 0), 0.014f, 0.014f, Mat.SteelWhite, caps: false, chamfer: 0f); }
        }

        // ---------------------------------------------------------------- canopy

        static Vector2[] Wing(float xa, float xc, float xb, float ya, float yc, float yb, int lod)
        {
            // slender section: thin at the track side, deepest over the columns; first points are the underside
            var under = new List<Vector2>(); var top = new List<Vector2>();
            int n = lod == 0 ? 10 : lod == 1 ? 6 : 4;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, x = xa + (xb - xa) * t, m = (xc - xa) / (xb - xa);
                float y = t < m ? yc + (ya - yc) * MathF.Pow(1 - t / m, 1.35f) : yc + (yb - yc) * MathF.Pow((t - m) / (1 - m), 1.35f);
                float th = 0.13f + 0.17f * MathF.Exp(-MathF.Pow((x - xc) / 1.6f, 2));
                under.Add(Q(x, y)); top.Add(Q(x, y + th));
            }
            top.Reverse(); under.AddRange(top); return under.ToArray();
        }

        /// <summary>Its edge shows around the sheets of a roof, but not where the roof goes on over the next part of the station: that was a bright line across it.</summary>
        static (float, float) RoofEnds(StationSpec s, float z0, float z1)
            => (s.From is float a && MathF.Abs(z0 - a) < 0.2f ? z0 : z0 + 0.05f, s.To is float c && MathF.Abs(z1 - c) < 0.2f ? z1 : z1 - 0.05f);

        static Vector2[] CanopySection(StationSpec s, int lod) => Wing(s.Edge - 0.08f, s.Outer - 1.55f, s.Outer + 0.55f, s.PlatformTop + 3.62f, s.PlatformTop + 2.98f, s.PlatformTop + 3.22f, lod);

        static void CanopyRun(MeshBuilder b, StationSpec s, float z0, float z1, float[] at = null, float open = 0f, List<(float A, float C)> gaps = null)
        {
            float h = s.PlatformTop, xa = s.Edge - 0.08f, xc = s.Outer - 1.55f, xb = s.Outer + 0.55f;
            bool leaf = Leaves(s) && s.Look.SideRoof == null; float ya = h + 3.62f, yc = h + 2.98f, yb = leaf ? h + LeafDeck : h + 3.22f;
            CanopyKit kit = s.Look.SideRoof; float foot = PostFoot(s, false, xc - s.Edge, s.Outer - s.Edge);
            if (kit != null) KitRun(b, s, kit, s.Edge, s.Outer - s.Edge, z0, z1, at); else if (leaf) SideLeaf(b, s, z0, z1, at);
            else
            {
            Vector2[] w = CanopySection(s, b.Lod); int n = w.Length / 2;
            b.UVOrigin = Q(xa, z0);
            b.Extrude(w, z0, z1, false, i => i < n - 1 ? Mat.Wood : Mat.Alu, Mat.Alu, true);
            b.SwapUV = true;    // roof seams run across the platform
            var top = new Vector2[n]; for (int i = 0; i < n; i++) top[i] = w[n + i] + Q(0, b.Lod == 2 ? 0.05f : 0.012f);
            // one smooth curve, not a row of flat strips: the strips showed as bands of light at night
            Vector3 TopN(int i) { Vector2 d = top[Math.Max(0, i - 1)] - top[Math.Min(n - 1, i + 1)]; Vector3 v = Vector3.Normalize(P(-d.Y, d.X, 0)); return v.Y < 0 ? -v : v; }
            var (r0, r1) = RoofEnds(s, z0, z1);
            for (int i = 0; i + 1 < n; i++)
            {
                Vector2 p = top[i], q = top[i + 1]; Vector3 np = TopN(i), nq = TopN(i + 1);
                b.Quad(P(p.X, p.Y, r0), P(q.X, q.Y, r0), P(q.X, q.Y, r1), P(p.X, p.Y, r1), np, nq, nq, np, Mat.RoofMetal);
            }
            b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            // eaves: slim fascia at the track side, gutter at the back
            b.Box(xa - 0.05f, xa + 0.02f, ya - 0.05f, ya + 0.20f, z0 - 0.02f, z1 + 0.02f, Mat.SteelWhite, 0.012f);
            b.Extrude(new[] { Q(xb - 0.02f, yb - 0.02f), Q(xb + 0.12f, yb - 0.02f), Q(xb + 0.15f, yb + 0.02f), Q(xb + 0.15f, yb + 0.19f), Q(xb + 0.12f, yb + 0.19f), Q(xb + 0.12f, yb + 0.03f), Q(xb - 0.02f, yb + 0.03f) }, z0, z1, false, Mat.SteelDark);
            // continuous light line
            float lx = s.Edge + 1.75f, ly = SoffitY(w, n, lx);
            b.Box(lx - 0.075f, lx + 0.075f, ly - 0.07f, ly + 0.03f, z0 + 0.3f, z1 - 0.3f, Mat.SteelWhite, 0.008f);
            b.Quad(P(lx - 0.05f, ly - 0.080f, z0 + 0.35f), P(lx + 0.05f, ly - 0.080f, z0 + 0.35f), P(lx + 0.05f, ly - 0.080f, z1 - 0.35f), P(lx - 0.05f, ly - 0.080f, z1 - 0.35f), -Vector3.UnitY, Mat.LedWhite);
            b.LampRow(P(lx, ly - 0.12f, z0 + 0.3f), P(lx, ly - 0.12f, z1 - 0.3f), 5f);
            }

            int bays = Math.Max(1, (int)MathF.Round((z1 - z0 - 2f) / s.Bay)); float bay = (z1 - z0 - 2f) / bays; if (at != null) bays = at.Length - 1;
            for (int i = 0; i <= bays && kit == null; i++)
            {
                float z = at == null ? z0 + 1f + i * bay : at[i];
                if (!leaf)
                {
                // tapered column on a base plate, two arms following the wing
                b.Box(xc - 0.24f, xc + 0.24f, h, h + 0.025f, z - 0.20f, z + 0.20f, Mat.SteelDark, 0.006f);
                foreach (float bx in new[] { -0.18f, 0.18f }) foreach (float bz in new[] { -0.14f, 0.14f }) b.Cylinder(P(xc + bx, h + 0.025f, z + bz), P(xc + bx, h + 0.06f, z + bz), 0.018f, Mat.Stainless, -1, 6);
                b.Beam(P(xc, h + 0.02f, z), P(xc, yc - 0.10f, z), 0.32f, 0.17f, Mat.SteelWhite, 0.24f, 0.15f, up: Vector3.UnitZ, chamfer: 0.03f);
                b.Beam(P(xc + 0.10f, yc - 0.13f, z), P(xa + 0.35f, ya - 0.10f, z), 0.15f, 0.30f, Mat.SteelWhite, 0.10f, 0.09f, chamfer: 0.015f);
                b.Beam(P(xc - 0.10f, yc - 0.13f, z), P(xb - 0.10f, yb - 0.06f, z), 0.15f, 0.28f, Mat.SteelWhite, 0.10f, 0.08f, chamfer: 0.015f);
                // rubber guard
                b.Box(xc - 0.17f, xc + 0.17f, h + 0.03f, h + 0.75f, z - 0.095f, z + 0.095f, Mat.SteelDark, 0.03f);
                }
                // downpipe
                if (i % 2 == 0 && !(open > 0f && MathF.Abs(z + 0.3f - GateAt(s)) < open + 0.5f) && !(gaps != null && gaps.Exists(g => z + 0.3f > g.A - 0.2f && z + 0.3f < g.C + 0.2f))) b.Tube(new[] { P(xb + 0.06f, yb, z + 0.3f), P(xb + 0.06f, yb - 0.25f, z + 0.3f), P(s.Outer - 0.10f, yb - 0.65f, z + 0.3f), P(s.Outer - 0.10f, h + 0.1f, z + 0.3f) }, 0.042f, Mat.SteelDark, 8);
            }
            if (open > 0f) { float g = GateAt(s); if (g - open > z0 + 1.6f) WindWall(b, s, z0 + 1f, g - open - 0.1f, bay); if (g + open < z1 - 1.6f) WindWall(b, s, g + open + 0.1f, z1 - 1f, bay); }
            else if (s.Cut == null) foreach (var (a, c) in Cross.Without(z0 + 1f, z1 - 1f, gaps)) if (c - a > 0.5f || gaps == null) WindWall(b, s, a, c, bay);

            if (!s.Plan.Classic || at != null || s.Halt) return;    // see Portals
            // the wires hang from beams across the tracks that stand on some of these columns: the outermost, then every 40 m;
            // within 20 m of the concourse the next one is not needed any more
            int step = Math.Max(1, (int)(s.Look.Wires / bay));
            bool ahead = z1 > 0;
            for (int i = GoesOn(s, ahead ? 1 : -1) ? step : 0; i <= bays; i += step)
            {
                float z = ahead ? z1 - 1f - i * bay : z0 + 1f + i * bay;
                if (i > 0 && !s.Head && (s.Gate ? z < 0f : MathF.Abs(z) < s.HallEnd + 20f)) break;
                WireBeam(b, s, xc, foot, z);
            }
            if (s.Gate) for (int i = GoesOn(s, -1) ? step : 0; i <= bays; i += step) { float z = z0 + 1f + i * bay; if (z > -15f) break; WireBeam(b, s, xc, foot, z); }
        }

        /// <summary>
        /// One half of a portal that carries the overhead wires; the other platform makes the other half. Stands in for the
        /// game's own masts, which would come up through the platforms and the canopies. The game hangs the contact wire
        /// about 5.98 m and the wire above it 6.5 to 7.1 m over the ground (it sags between the game's masts), so the
        /// hanger reaches past both.
        /// </summary>
        static void WireBeam(MeshBuilder b, StationSpec s, float x, float roof, float z)
        {
            const float low = 7.62f, high = 8.04f, wire = 6.0f; if (!s.Wired || s.Shut && s.Under == null || s.Under != null && s.Under.OverWires(z)) return;
            b.Beam(P(x, roof - 0.1f, z), P(x, high + 0.10f, z), 0.24f, 0.24f, Mat.SteelWhite, 0.20f, 0.20f, chamfer: 0.02f);
            b.Box(x - 0.24f, x + 0.24f, roof - 0.12f, roof + (b.Classic ? 0.20f : 0.16f), z - 0.24f, z + 0.24f, Mat.SteelDark, 0.03f);     // flashing where it leaves the roof
            if (b.Lod == 2) { b.Beam(P(0, (low + high) / 2, z), P(x, (low + high) / 2, z), 0.26f, 0.26f, Mat.SteelWhite, caps: false, chamfer: 0f); return; }
            foreach (float y in new[] { low, high }) b.Beam(P(0, y, z), P(x, y, z), 0.12f, 0.10f, Mat.SteelWhite, caps: false, chamfer: 0.01f);
            b.Beam(P(x, low - 0.95f, z), P(x - 0.95f, low, z), 0.08f, 0.08f, Mat.SteelWhite);
            int panels = 8; float d = x / panels;
            for (int i = 0; i < panels; i++) b.Beam(P(i * d, i % 2 == 0 ? low : high, z), P((i + 1) * d, i % 2 == 0 ? high : low, z), 0.06f, 0.06f, Mat.SteelWhite, caps: false, chamfer: 0f);
            // hanger with insulator, braced sideways
            float t = s.TrackHalf;
            b.Beam(P(t, low, z), P(t, low - 0.12f, z), 0.10f, 0.10f, Mat.SteelDark);
            b.Cylinder(P(t, low - 0.12f, z), P(t, low - 0.42f, z), 0.065f, Mat.SteelDark, 0.065f, 10);
            b.Cylinder(P(t, low - 0.42f, z), P(t, wire, z), 0.028f, Mat.Alu, 0.028f, 8);
            b.Cylinder(P(t + 0.95f, low, z), P(t + 0.02f, wire + 0.42f, z), 0.022f, Mat.Alu, 0.022f, 8);
            b.Box(t - 0.03f, t + 0.03f, wire - 0.02f, wire + 0.05f, z - 0.12f, z + 0.12f, Mat.SteelDark);
        }

        static float SoffitY(Vector2[] w, int n, float x)
        {
            for (int i = 0; i + 1 < n; i++) if (x >= w[i].X && x <= w[i + 1].X) return w[i].Y + (w[i + 1].Y - w[i].Y) * (x - w[i].X) / (w[i + 1].X - w[i].X);
            return w[0].Y;
        }

        static void WindWall(MeshBuilder b, StationSpec s, float z0, float z1, float bay)
        {
            b.Mesh.Closed.Add((b.X, z0, z1));
            float x = s.Outer - 0.14f, y0 = s.PlatformTop + 0.18f, y1 = s.PlatformTop + 2.35f;
            int n = Math.Max(1, (int)MathF.Round((z1 - z0) / 2f)); float d = (z1 - z0) / n;
            for (int i = 0; i <= n; i++) b.Beam(P(x, y0, z0 + i * d), P(x, y1 + 0.03f, z0 + i * d), 0.05f, 0.11f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0.006f);
            b.Box(x - 0.04f, x + 0.04f, y1, y1 + 0.06f, z0, z1, Mat.SteelWhite, 0.008f);
            b.Box(x - 0.03f, x + 0.03f, y0 + 0.03f, y0 + 0.08f, z0, z1, Mat.SteelWhite, 0.006f);
            for (int i = 0; i < n; i++)
            {
                float a = z0 + i * d + 0.035f, c = z0 + (i + 1) * d - 0.035f;
                Pane(b, P(x, y0 + 0.08f, a), P(x, y0 + 0.08f, c), P(x, y1, c), P(x, y1, a), Vector3.UnitX, Mat.Glass);
                b.Quad(P(x - 0.006f, y0 + 0.82f, a), P(x - 0.006f, y0 + 0.82f, c), P(x - 0.006f, y0 + 0.98f, c), P(x - 0.006f, y0 + 0.98f, a), -Vector3.UnitX, Mat.GlassFrit);
            }
        }

        /// <summary>The glass at the backs of platforms on the ground goes on where no canopy brings it: under the hall and the stairs, and from the canopies to the ends.</summary>
        static void RestOfGlass(MeshBuilder b, StationSpec s)
        {
            if (s.Elevated || s.Cut != null || s.Halt || s.Bare) return; float from = s.Z0 + (s.From == null ? 0.35f : 0f), to = s.Z1 - (s.To == null && !s.Head ? 0.35f : 0f);
            foreach (Face f in Faces(s))
            {
                if (f.Of.Island) continue; b.X = f.X; var closed = UnderOpenings(s, f.Of, 0.1f, 0.15f); foreach (var (x, a, c) in b.Mesh.Closed) if (x.M11 == f.X.M11 && MathF.Abs(x.M41 - f.X.M41) < 0.01f) closed.Add((a, c)); if (s.Under?.Around is Cross.Cover all) closed.AddRange(Cross.Without(all.Wall(-1, f.Of.Left >= 0 ? all.X1 : all.X0), all.Wall(1, f.Of.Left >= 0 ? all.X1 : all.X0), f.Of.Left >= 0 == all.Near > 0 && all.Hall1 > all.Hall0 ? new[] { (all.Hall0, all.Hall1) } : null));
                float open = Opening(s, f.Of); if (open > 0f) closed.Add((GateAt(s) - open - 0.1f, GateAt(s) + open + 0.1f)); foreach (var (a, c) in new List<(float A, float C)>(Cross.Without(from, to, closed))) if (c - a > 0.3f) WindWall(b, s, a, c, 0f);
            }
            b.X = Matrix4x4.Identity;
        }

        static void Pane(MeshBuilder b, Vector3 p, Vector3 q, Vector3 r, Vector3 t, Vector3 n, Mat m) => b.Quad(p, q, r, t, n, m);

        // ---------------------------------------------------------------- stairs

        /// <summary>One covered stair going down from the concourse. dir = +1 or -1 along the track. Returns where it reaches the ground.</summary>
        static float Stair(MeshBuilder b, float x0, float x1, float zTop, int dir, float yTop, float yBot, bool solidBelow, Moving moving = default)
        {
            float rise = yTop - yBot; int n = (int)MathF.Ceiling(rise / 0.165f); float r = rise / n; const float tread = 0.30f, landing = 1.5f;
            int n1 = n / 2;
            float t1 = n1 * tread, t2 = t1 + landing - tread, end = (n - 1) * tread + (landing - tread);
            float Z(float t) => zTop + dir * t;
            float cx = (x0 + x1) / 2, w0 = moving.Side < 0 ? x0 + EscalatorWidth : x0, w1 = moving.Side > 0 ? x1 - EscalatorWidth : x1;     // people walk between w0 and w1
            if (b.Lod == 2)
                foreach (var (ta, tb, ya, yb) in new[] { (0f, t1, yTop, yTop - n1 * r), (t1, t2, yTop - n1 * r, yTop - n1 * r), (t2, end, yTop - n1 * r, yBot) })
                    b.Quad(P(x0, ya, Z(ta)), P(x1, ya, Z(ta)), P(x1, yb, Z(tb)), P(x0, yb, Z(tb)), Vector3.UnitY, Mat.StairTread);
            else for (int i = 0; i < n - 1; i++)
            {
                bool land = i == n1 - 1;
                float a = i < n1 ? i * tread : i * tread + (landing - tread), c = a + (land ? landing : tread), y = yTop - (i + 1) * r;
                b.Box(w0 + 0.06f, w1 - 0.06f, y - r - 0.02f, y, Z(i == 0 ? 0.004f : a), Z(c), Mat.StairTread, 0f);
                float ne = c;       // outer edge of the tread
                b.Box(w0 + 0.08f, w1 - 0.08f, y - 0.035f, y + 0.004f, Z(ne - 0.045f), Z(ne + 0.004f), i == 0 || i == n - 2 || land || i == n1 ? Mat.WhiteLine : Mat.NosingDark, 0f);
                if (land) { b.UVOrigin = Q(x0, Z(a)); b.Quad(P(w0 + 0.1f, y + 0.004f, Z(a + 0.12f)), P(w1 - 0.1f, y + 0.004f, Z(a + 0.12f)), P(w1 - 0.1f, y + 0.004f, Z(a + 0.42f)), P(w0 + 0.1f, y + 0.004f, Z(a + 0.42f)), Vector3.UnitY, Mat.Tactile); b.UVOrigin = Vector2.Zero; }
            }
            // the slope the string, rails and glass follow
            float LineY(float t) => t <= 0 ? yTop : t <= t1 ? yTop - r - (n1 - 1) * r * (t / t1) + 0.0f : t <= t2 + 0.0f ? yTop - n1 * r : MathF.Max(yBot, yTop - n1 * r - (t - t2) / tread * r);
            var ts = new List<float> { 0f, t1, t2, end };
            foreach (float x in new[] { x0, x1 })
            {
                var poly = new List<Vector2>();
                foreach (float t in ts) poly.Add(Q(Z(t), LineY(t) + 0.16f));
                poly.Add(Q(Z(end), yBot));
                poly.Add(Q(Z(MathF.Min(end - 0.05f, t2 + (yTop - n1 * r - 0.42f - yBot) / r * tread)), yBot));
                for (int i = ts.Count - 2; i >= 0; i--) poly.Add(Q(Z(ts[i]), LineY(ts[i]) - 0.42f));
                b.Extrude(poly, x - 0.04f, x + 0.04f, true, Mat.SteelWhite);
                if (x == (moving.Side < 0 ? x0 : x1) && moving.Side != 0) continue;
                foreach (float hr in new[] { 0.65f, 0.85f })
                {
                    float hx = x + (x < cx ? 0.13f : -0.13f); var path = new List<Vector3> { P(hx, yTop + hr, Z(-0.3f)) };
                    foreach (float t in ts) path.Add(P(hx, LineY(t) + hr + 0.04f, Z(t)));
                    path.Add(P(hx, yBot + hr, Z(end + 0.35f)));
                    b.Tube(path, 0.019f, Mat.Stainless, 8);
                    for (float t = 0.6f; t < end; t += 1.5f) b.Beam(P(hx, LineY(t) + hr + 0.02f, Z(t)), P(x, LineY(t) + hr - 0.03f, Z(t)), 0.012f, 0.012f, Mat.Stainless, caps: false, chamfer: 0f);
                }
            }
            // centre handrail
            if (moving.Side != 0) Escalator(b, moving.Side < 0 ? x0 : x1, moving.Side, new[] { Q(0f, yTop), Q(t1, yTop - n1 * r), Q(t2, yTop - n1 * r), Q(end, yBot) }, Z, !moving.Up);
            else foreach (float hr in new[] { 0.65f, 0.85f })
            {
                var path = new List<Vector3>(); foreach (float t in ts) path.Add(P(cx, LineY(t) + hr + 0.04f, Z(t))); path.Add(P(cx, yBot + hr, Z(end + 0.3f)));
                b.Tube(path, 0.019f, Mat.Stainless, 8);
            }
            if (moving.Side == 0) for (float t = 0.3f; t < end; t += 1.5f) b.Cylinder(P(cx, LineY(t) - 0.05f, Z(t)), P(cx, LineY(t) + 0.88f, Z(t)), 0.019f, Mat.Stainless, -1, 8);
            // soffit under the flight
            for (int i = 0; i + 1 < ts.Count; i++)
                b.Quad(P(x0, LineY(ts[i]) - 0.36f, Z(ts[i])), P(x1, LineY(ts[i]) - 0.36f, Z(ts[i])), P(x1, LineY(ts[i + 1]) - 0.36f, Z(ts[i + 1])), P(x0, LineY(ts[i + 1]) - 0.36f, Z(ts[i + 1])), -Vector3.UnitY, Mat.Panel);
            if (solidBelow)
            {
                // panelled store under the stair, with joints
                float stop = end;
                for (float a = 0.25f; a < stop - 0.3f; a += 1.2f)
                {
                    float c = MathF.Min(a + 1.185f, stop - 0.2f), j = MathF.Min(a + 1.2f, stop - 0.2f);
                    foreach (float x in new[] { x0 + 0.02f, x1 - 0.02f })
                    {
                        Vector3 nn = x < cx ? -Vector3.UnitX : Vector3.UnitX; float Up(float t) => MathF.Max(yBot + 0.05f, LineY(t) - 0.18f); float ya = Up(a), yc = Up(c);
                        b.Quad(P(x, yBot, Z(a)), P(x, yBot, Z(c)), P(x, yc, Z(c)), P(x, ya, Z(a)), nn, Mat.Panel);
                        if (j > c) b.Quad(P(x, yBot, Z(c)), P(x, yBot, Z(j)), P(x, Up(j), Z(j)), P(x, yc, Z(c)), nn, Mat.SteelDark);   // joint
                    }
                }
                b.Quad(P(x0, yBot, Z(0.25f)), P(x1, yBot, Z(0.25f)), P(x1, LineY(0.25f) - 0.4f, Z(0.25f)), P(x0, LineY(0.25f) - 0.4f, Z(0.25f)), P(0, 0, -dir), Mat.Panel);
            }
            // enclosure: roof slab parallel to the flight, glass between mullions
            float re = end + 1.3f, yr0 = yTop + 2.95f, yr1 = yBot + 2.70f;
            float RoofY(float t) => yr0 + (yr1 - yr0) * MathF.Max(0, t) / re;
            var roof = new[] { Q(Z(-0.05f), RoofY(0)), Q(Z(re), yr1), Q(Z(re), yr1 + 0.2f), Q(Z(-0.05f), RoofY(0) + 0.24f) };
            b.UVOrigin = Q(x0, zTop);
            b.Extrude(roof, x0 - 0.22f, x1 + 0.22f, true, i => i == 0 ? Mat.Wood : i == 2 ? Mat.RoofMetal : Mat.SteelWhite, Mat.SteelWhite);
            b.UVOrigin = Vector2.Zero;
            b.Quad(P(cx - 0.05f, RoofY(0.4f) - 0.012f, Z(0.4f)), P(cx + 0.05f, RoofY(0.4f) - 0.012f, Z(0.4f)), P(cx + 0.05f, RoofY(re - 0.4f) - 0.012f, Z(re - 0.4f)), P(cx - 0.05f, RoofY(re - 0.4f) - 0.012f, Z(re - 0.4f)), -Vector3.UnitY, Mat.LedWhite);
            b.LampRow(P(cx, RoofY(0.4f) - 0.08f, Z(0.4f)), P(cx, RoofY(re - 0.4f) - 0.08f, Z(re - 0.4f)), 4.5f, 0.6f);
            int k = (int)MathF.Round(end / 1.25f); float dt = end / k;
            foreach (float x in new[] { x0, x1 })
            {
                Vector3 nn = x < cx ? -Vector3.UnitX : Vector3.UnitX; if (b.Classic) { ClassicFlight(b, x, nn, k, dt, Z, LineY, RoofY); continue; }
                for (int i = 0; i <= k; i++) { float t = i * dt; b.Beam(P(x, LineY(t) + 0.10f, Z(t)), P(x, RoofY(t) + 0.02f, Z(t)), 0.055f, 0.10f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0.006f); }
                for (int i = 0; i < k; i++)
                {
                    float a = i * dt + 0.03f, c = (i + 1) * dt - 0.03f;
                    b.Quad(P(x, LineY(a) + 0.18f, Z(a)), P(x, LineY(c) + 0.18f, Z(c)), P(x, RoofY(c), Z(c)), P(x, RoofY(a), Z(a)), nn, Mat.Glass);
                }
            }
            // posts carrying the lower end
            foreach (float x in new[] { x0, x1 }) b.Beam(P(x, yBot, Z(re - 0.15f)), P(x, yr1 + 0.05f, Z(re - 0.15f)), 0.12f, 0.12f, Mat.SteelWhite);
            return Z(re);
        }

        const float StairHalf = 1.35f;

        /// <summary>The stairs of a platform in the frame of its right-hand version (side platforms) or of its middle (islands).</summary>
        static void PlatformStairs(MeshBuilder b, StationSpec s)
        {
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float x1 = p.Island ? StairHalf : s.Outer - 0.40f, x0 = p.Island ? -StairHalf : x1 - 2.7f, h = s.PlatformTop;
                foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X;
                if (p.Island) b.X = Centre(p);
                foreach (int dir in new[] { 1, -1 })
                {
                    float zEnd = Stair(b, x0, x1, dir * s.HallEnd, dir, s.Floor, h, true, Mover(b, s, -dir, dir > 0, s.Floor - h, dir * StairReach(s)));
                    // sign over the foot of the stair
                    HangingSign(b, P((x0 + x1) / 2, h + 2.42f, zEnd + dir * 0.20f), 2.5f, SignExit, 0.3f);
                }
            }
        }

        /// <summary>Where the roof over a stair ends, from the middle of the station; the same sum as in Stair.</summary>
        static float StairReach(StationSpec s)
        {
            if (s.Grand != null) return s.HallEnd + 1.6f; float rise = s.Floor - s.PlatformTop; int n = (int)MathF.Ceiling(rise / 0.165f); const float tread = 0.30f, landing = 1.5f;
            float end = (n - 1) * tread + (landing - tread), re = end + 1.3f; return s.HallEnd + re;
        }

        /// <summary>How long the platforms have to be for a longer hall over the tracks: its stairs and a piece of canopy beyond them.</summary>
        public static float Least(StationSpec s) => 2f * (StairReach(s) - 0.9f + 5f) / s.Canopy;

        /// <summary>From a hall that is not in the middle to either end of the station: its stairs and a piece of canopy.</summary>
        public static float LeastSide(StationSpec s) => s.Gate ? s.House ? SideOf(s.Ahead) : GateSide : StairReach(s) + 5.1f;

        static void Canopies(MeshBuilder b, StationSpec s)
        {
            foreach (int dir in new[] { 1, -1 })
            {
                float half = s.Roof(dir, LeastSide(s) - 1f);
                float zEnd = dir * StairReach(s), a = zEnd - dir * 0.9f, z0 = MathF.Min(a, dir * half), z1 = MathF.Max(a, dir * half);
                foreach (Layout.Platform p in s.Plan.Platforms) if (p.Island && !s.Dress.Roof) IslandRoofs(b, s, p, z0, z1);
                foreach (Face f in Faces(s))
                {
                    b.X = f.X; if (!f.Of.Island && !s.Dress.Roof) CanopyRun(b, s, z0, z1);
                    if (s.Grand == null) SlimCanopy(b, s, f.Of.Island ? s.Edge + f.Half - StairHalf : s.Outer - 0.40f - 2.7f, dir, a);
                }
                b.X = Matrix4x4.Identity; if (s.Dress.Roof) GreatRoof(b, s, z0, z1); else if (!s.Plan.Classic) Portals(b, s, dir, z0, z1, open: NoRoof(s, z0, z1, null));
            }
        }

        static void SlimCanopy(MeshBuilder b, StationSpec s, float stair, int dir, float a)
        {
            SlimRun(b, s, stair, MathF.Min(dir * (s.HallEnd - 0.4f), a), MathF.Max(dir * (s.HallEnd - 0.4f), a));
        }

        /// <summary>A slim canopy beside a stair.</summary>
        static void SlimRun(MeshBuilder b, StationSpec s, float stair, float za, float zb)
        {
            float h = s.PlatformTop, xa = s.Edge - 0.08f, xb = stair - 0.05f;
            float ya = h + 3.62f, yb = h + 3.30f;
            b.UVOrigin = Q(xa, za);
            b.Extrude(new[] { Q(xa, ya), Q(xb, yb), Q(xb, yb + 0.2f), Q(xa, ya + 0.13f) }, za, zb, false, i => i == 0 ? Mat.Wood : Mat.Alu, Mat.Alu);
            b.SwapUV = true; float lift = b.Lod == 2 ? 0.05f : 0.012f; Vector2 slope = Vector2.Normalize(Q(yb + 0.2f - ya - 0.13f, xa - xb)); if (slope.Y < 0) slope = -slope;
            b.Quad(P(xa, ya + 0.13f + lift, za + 0.03f), P(xb, yb + 0.2f + lift, za + 0.03f), P(xb, yb + 0.2f + lift, zb - 0.03f), P(xa, ya + 0.13f + lift, zb - 0.03f), P(slope.X, slope.Y, 0), Mat.RoofMetal);
            b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            b.Box(xa - 0.05f, xa + 0.02f, ya - 0.05f, ya + 0.20f, za, zb, Mat.SteelWhite, 0.012f);
            float lx = s.Edge + 1.3f, ly = ya + (yb - ya) * (lx - xa) / (xb - xa);
            b.Quad(P(lx - 0.05f, ly - 0.012f, za + 0.4f), P(lx + 0.05f, ly - 0.012f, za + 0.4f), P(lx + 0.05f, ly - 0.012f, zb - 0.4f), P(lx - 0.05f, ly - 0.012f, zb - 0.4f), -Vector3.UnitY, Mat.LedWhite);
            b.LampRow(P(lx, ly - 0.08f, za + 0.4f), P(lx, ly - 0.08f, zb - 0.4f), 5f, 0.8f);
            for (float z = za + 1f; z < zb; z += 2.4f) { b.Beam(P(xb, yb - 0.10f, z), P(xa + 0.3f, ya - 0.07f, z), 0.07f, 0.16f, Mat.SteelWhite, 0.05f, 0.06f); b.Beam(P(xb + 0.024f, h, z), P(xb + 0.024f, yb + 0.1f, z), 0.08f, 0.08f, Mat.SteelWhite); }
        }

        static float Bays(StationSpec s, float z0, float z1, out int bays) { bays = Math.Max(1, (int)MathF.Round((z1 - z0 - 2f) / s.Bay)); return (z1 - z0 - 2f) / bays; }

        /// <summary>Half of the section of an island's canopy from the middle (x = 0) out: low over the columns, rising to both tracks.</summary>
        static float GullY(StationSpec s, float half, float x, float z = float.NaN) => s.Dress.Roof || s.Look.IslandRoof == null && Leaves(s) ? s.PlatformTop + BoomY : s.Look.IslandRoof != null ? s.PlatformTop + Known(s.Look.IslandRoof.Under(x, half * 2f, InBay(s, s.Look.IslandRoof, z))) : s.PlatformTop + 2.98f + 0.64f * MathF.Pow(MathF.Min(1f, MathF.Abs(x) / (half + 0.08f)), 1.35f);

        static float Known(float y) => float.IsNaN(y) ? 3.4f : y;

        static void IslandCanopy(MeshBuilder b, StationSpec s, float half, float z0, float z1, float[] at = null)
        {
            if (s.Look.IslandRoof != null) { KitRun(b, s, s.Look.IslandRoof, 0f, half * 2f, z0, z1, at); return; }
            if (Leaves(s)) { IslandLeaf(b, s, half, z0, z1, at); return; }
            float h = s.PlatformTop, xa = half + 0.08f; int n = b.Lod == 0 ? 20 : b.Lod == 1 ? 12 : 8;
            var under = new Vector2[n + 1]; var top = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float x = -xa + 2f * xa * i / n, y = GullY(s, half, x), th = 0.13f + 0.17f * MathF.Exp(-MathF.Pow(x / 1.6f, 2));
                under[i] = Q(x, y); top[n - i] = Q(x, y + th);
            }
            var w = new List<Vector2>(under); w.AddRange(top);
            b.UVOrigin = Q(-xa, z0); b.Extrude(w, z0, z1, false, i => i < n ? Mat.Wood : Mat.Alu, Mat.Alu, true);
            b.SwapUV = true; var lift = Q(0, b.Lod == 2 ? 0.05f : 0.012f);
            Vector3 TopN(int i) { Vector2 d = top[Math.Max(0, i - 1)] - top[Math.Min(n, i + 1)]; Vector3 v = Vector3.Normalize(P(-d.Y, d.X, 0)); return v.Y < 0 ? -v : v; }
            var (r0, r1) = RoofEnds(s, z0, z1);
            for (int i = 0; i < n; i++)
            {
                Vector2 p = top[i] + lift, q = top[i + 1] + lift; Vector3 np = TopN(i), nq = TopN(i + 1);
                b.Quad(P(p.X, p.Y, r0), P(q.X, q.Y, r0), P(q.X, q.Y, r1), P(p.X, p.Y, r1), np, nq, nq, np, Mat.RoofMetal);
            }
            b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            float ya = h + 3.62f, yc = h + 2.98f, lx = half - 1.75f, ly = GullY(s, half, lx), bay = Bays(s, z0, z1, out int bays); if (at != null) bays = at.Length - 1;
            foreach (int g in new[] { -1, 1 })
            {
                b.Box(g * (xa - 0.02f), g * (xa + 0.05f), ya - 0.05f, ya + 0.20f, z0 - 0.02f, z1 + 0.02f, Mat.SteelWhite, 0.012f);
                b.Box(g * lx - 0.075f, g * lx + 0.075f, ly - 0.07f, ly + 0.03f, z0 + 0.3f, z1 - 0.3f, Mat.SteelWhite, 0.008f);
                b.Quad(P(g * lx - 0.05f, ly - 0.080f, z0 + 0.35f), P(g * lx + 0.05f, ly - 0.080f, z0 + 0.35f), P(g * lx + 0.05f, ly - 0.080f, z1 - 0.35f), P(g * lx - 0.05f, ly - 0.080f, z1 - 0.35f), -Vector3.UnitY, Mat.LedWhite);
                b.LampRow(P(g * lx, ly - 0.12f, z0 + 0.3f), P(g * lx, ly - 0.12f, z1 - 0.3f), 7f);
            }
            for (int i = 0; i <= bays; i++)
            {
                float z = at == null ? z0 + 1f + i * bay : at[i];
                b.Hold(P(0f, 0f, z));       // columns keep their thickness where the platform is narrow
                b.Box(-0.24f, 0.24f, h, h + 0.025f, z - 0.24f, z + 0.24f, Mat.SteelDark, 0.006f);
                foreach (float bx in new[] { -0.18f, 0.18f }) foreach (float bz in new[] { -0.18f, 0.18f }) b.Cylinder(P(bx, h + 0.025f, z + bz), P(bx, h + 0.06f, z + bz), 0.018f, Mat.Stainless, -1, 6);
                b.Beam(P(0, h + 0.02f, z), P(0, yc - 0.05f, z), 0.34f, 0.22f, Mat.SteelWhite, 0.26f, 0.20f, up: Vector3.UnitZ, chamfer: 0.03f);
                b.Box(-0.18f, 0.18f, h + 0.03f, h + 0.75f, z - 0.12f, z + 0.12f, Mat.SteelDark, 0.03f); b.Release();
                foreach (int g in new[] { -1, 1 })
                {
                    // the arm follows the underside in two straight pieces
                    float xm = half * 0.52f; Vector3 a = P(g * 0.10f, yc - 0.13f, z), m = P(g * xm, GullY(s, half, xm) - 0.12f, z), e = P(g * (xa - 0.35f), GullY(s, half, xa - 0.35f) - 0.09f, z);
                    b.Beam(a, m, 0.15f, 0.32f, Mat.SteelWhite, 0.13f, 0.22f, chamfer: 0.015f); b.Beam(m, e, 0.13f, 0.22f, Mat.SteelWhite, 0.10f, 0.09f, chamfer: 0.015f);
                }
            }
        }

        /// <summary>Beams for the overhead wires across everything, on the columns of the canopies; where the outermost track has no platform beyond it, on a mast of their own. As WireBeam otherwise.</summary>
        static void Portals(MeshBuilder b, StationSpec s, int dir, float z0, float z1, float[] at = null, bool bare = false, Func<Layout.Platform, float, bool> open = null)
        {
            if (!s.Wired || s.Shut && s.Under == null) return; /* the lower one of two that are joined: these are left out where the upper one passes, see Cross.Under */ const float low = 7.62f, high = 8.04f, wire = 6.0f; Layout plan = s.Plan; float bay = Bays(s, z0, z1, out int bays); int step = Math.Max(1, (int)(s.Look.Wires / bay));
            var on = new List<(float X, float Y, Layout.Platform? Of)>();    // what carries the beam: place, and the height it comes up from
            if (!plan.LeftSide) on.Add((plan.Tracks[0] - 2.6f, 0f, null));
            foreach (Layout.Platform p in plan.Platforms) on.Add((p.Island ? p.Middle : p.Left >= 0 ? p.X1 - 1.55f : p.X0 + 1.55f, bare ? s.PlatformTop : PostFoot(s, p.Island, p.Island ? 0f : p.Width - 1.55f, p.Width), p));
            if (!plan.RightSide) on.Add((plan.Tracks[plan.Tracks.Length - 1] + 2.6f, 0f, null));
            float x0 = on[0].X, x1 = on[on.Count - 1].X;
            if (at != null) { step = 1; bays = at.Length - 1; }
            for (int i = at == null && GoesOn(s, dir) ? step : 0; i <= bays; i += step)
            {
                float z = at != null ? at[i] : dir > 0 ? z1 - 1f - i * bay : z0 + 1f + i * bay; if (at == null && i > 0 && !s.Head && (s.Gate ? z * dir < (dir > 0 ? 0f : 15f) : MathF.Abs(z) < s.HallEnd + 20f)) break;
                foreach (var (x, roof, of) in on)
                {
                    bool free = !bare && open != null && of is Layout.Platform under && open(under, z); float y = free ? s.PlatformTop : roof;     // no roof there: from the platform
                    b.Hold(P(x, 0f, z)); bool mast = y == 0f; b.Beam(P(x, mast ? -0.2f : bare || free ? y : y - 0.1f, z), P(x, high + 0.10f, z), mast ? 0.32f : 0.24f, mast ? 0.32f : 0.24f, Mat.SteelWhite, 0.20f, 0.20f, chamfer: 0.02f);
                    if (mast) b.Box(x - 0.35f, x + 0.35f, -0.2f, 0.18f, z - 0.35f, z + 0.35f, Mat.Concrete, 0.03f); else b.Box(x - 0.24f, x + 0.24f, y - 0.12f, y + 0.16f, z - 0.24f, z + 0.24f, Mat.SteelDark, 0.03f);
                    b.Release();
                }
                if (b.Lod == 2) { b.Beam(P(x0, (low + high) / 2, z), P(x1, (low + high) / 2, z), 0.26f, 0.26f, Mat.SteelWhite, caps: false, chamfer: 0f); continue; }
                foreach (float y in new[] { low, high }) b.Beam(P(x0, y, z), P(x1, y, z), 0.12f, 0.10f, Mat.SteelWhite, caps: false, chamfer: 0.01f);
                int panels = Math.Max(2, 2 * (int)MathF.Round((x1 - x0) / 1.9f)); float d = (x1 - x0) / panels;
                for (int k = 0; k < panels; k++) b.Beam(P(x0 + k * d, k % 2 == 0 ? low : high, z), P(x0 + (k + 1) * d, k % 2 == 0 ? high : low, z), 0.06f, 0.06f, Mat.SteelWhite, caps: false, chamfer: 0f);
                for (int track = 0; track < plan.Tracks.Length; track++)
                {
                    if (s.NoWire(track)) continue; float t = plan.Tracks[track]; int g = t + 0.95f < x1 ? 1 : -1;
                    b.Beam(P(t, low, z), P(t, low - 0.12f, z), 0.10f, 0.10f, Mat.SteelDark); b.Cylinder(P(t, low - 0.12f, z), P(t, low - 0.42f, z), 0.065f, Mat.SteelDark, 0.065f, 10);
                    b.Cylinder(P(t, low - 0.42f, z), P(t, wire, z), 0.028f, Mat.Alu, 0.028f, 8); b.Cylinder(P(t + g * 0.95f, low, z), P(t + g * 0.02f, wire + 0.42f, z), 0.022f, Mat.Alu, 0.022f, 8);
                    b.Box(t - 0.03f, t + 0.03f, wire - 0.02f, wire + 0.05f, z - 0.12f, z + 0.12f, Mat.SteelDark);
                }
            }
        }

        // ---------------------------------------------------------------- stairs to the street, lifts

        static void OutsideStair(MeshBuilder b, StationSpec s)
        {
            float x0 = s.Outer + 0.95f, x1 = PlainHallX - 0.35f, from = s.HallEnd;
            float z = Stair(b, x0, x1, from, 1, s.Floor, 0f, false);
            HangingSign(b, P((x0 + x1) / 2, 2.42f, z + 0.1f), 2.4f, default, 0.25f, 0.30f);
            // legs under the long flight
            int n = (int)MathF.Ceiling(s.Floor / 0.165f), n1 = n / 2; float r = s.Floor / n, landing = n1 * 0.30f;
            foreach (var (t, top) in new[] { (landing * 0.55f, s.Floor - r - (n1 - 1) * r * 0.55f), (landing + 0.6f, s.Floor - n1 * r) })
                foreach (float x in new[] { x0 + 0.3f, x1 - 0.3f }) b.Beam(P(x, 0, from + t), P(x, top - 0.33f, from + t), 0.18f, 0.18f, Mat.SteelWhite);
            // the lift to the street; those to the platforms belong to the concourse
            LiftTower(b, s.Outer + 2.5f, -3.6f, 0f, s.Floor);
        }

        static void LiftTower(MeshBuilder b, float x, float z, float yb, float floor)
        {
            const float hx = 1.05f, hz = 1.15f; float yt = floor + 2.75f;
            foreach (int i in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 }) b.Beam(P(x + i * hx, yb, z + j * hz), P(x + i * hx, yt, z + j * hz), 0.13f, 0.13f, Mat.SteelWhite);
            for (float level = yb + 2.4f; level < yt + 0.1f; level += 2.3f)
            {
                // never flush with the paving or the underside of a platform: the two would flicker
                float y = level; if (MathF.Abs(y + 0.05f - floor) < 0.02f || MathF.Abs(y - 0.05f - (floor - 1.40f)) < 0.02f) y -= 0.04f;
                foreach (int i in new[] { -1, 1 }) b.Beam(P(x + i * hx, y, z - hz), P(x + i * hx, y, z + hz), 0.10f, 0.10f, Mat.SteelWhite);
                foreach (int j in new[] { -1, 1 }) b.Beam(P(x - hx, y, z + j * hz), P(x + hx, y, z + j * hz), 0.10f, 0.10f, Mat.SteelWhite);
            }
            foreach (int i in new[] { -1, 1 }) b.Quad(P(x + i * hx, yb + 0.05f, z - hz), P(x + i * hx, yb + 0.05f, z + hz), P(x + i * hx, yt, z + hz), P(x + i * hx, yt, z - hz), P(i, 0, 0), Mat.Glass);
            foreach (int j in new[] { -1, 1 }) b.Quad(P(x - hx, yb + (j > 0 ? 2.3f : 0.05f), z + j * hz), P(x + hx, yb + (j > 0 ? 2.3f : 0.05f), z + j * hz), P(x + hx, yt, z + j * hz), P(x - hx, yt, z + j * hz), P(0, 0, j), Mat.Glass);
            foreach (float lvl in floor - yb < 1f ? new[] { yb } : new[] { yb, floor })
            {   // doors
                b.Box(x - 0.95f, x + 0.95f, lvl, lvl + 2.3f, z + hz - 0.02f, z + hz + 0.07f, Mat.SteelWhite, 0.01f);
                foreach (int i in new[] { -1, 1 }) b.Box(x + i * 0.012f, x + i * 0.52f, lvl + 0.03f, lvl + 2.05f, z + hz + 0.06f, z + hz + 0.085f, Mat.Stainless, 0.006f);
                b.Box(x + 0.66f, x + 0.80f, lvl + 0.9f, lvl + 1.25f, z + hz + 0.06f, z + hz + 0.09f, Mat.SteelDark, 0.006f);
                b.SignFace(P(x, lvl + 2.50f, z + hz + 0.09f), Vector3.UnitZ, 0.4f, 0.4f, Lift);
                b.Box(x - 0.22f, x + 0.22f, lvl + 2.28f, lvl + 2.72f, z + hz + 0.03f, z + hz + 0.085f, Mat.SteelDark);
            }
            // car
            b.Box(x - 0.85f, x + 0.85f, yb + 0.05f, yb + 0.15f, z - 0.9f, z + 0.95f, Mat.SteelDark); b.Box(x - 0.85f, x + 0.85f, yb + 2.3f, yb + 2.45f, z - 0.9f, z + 0.95f, Mat.SteelDark, 0.02f);
            b.Quad(P(x - 0.5f, yb + 2.29f, z - 0.5f), P(x + 0.5f, yb + 2.29f, z - 0.5f), P(x + 0.5f, yb + 2.29f, z + 0.5f), P(x - 0.5f, yb + 2.29f, z + 0.5f), -Vector3.UnitY, Mat.LedWarm);
            b.Box(x - hx - 0.1f, x + hx + 0.1f, yt, yt + 0.12f, z - hz - 0.1f, z + hz + 0.1f, Mat.SteelWhite, 0.02f);
        }

        // ---------------------------------------------------------------- concourse

        static void Concourse(MeshBuilder b, StationSpec s)
        {
            float f = s.Floor, X = s.HallX, Z = s.HallEnd, y1 = f + 3.35f, shift = s.Plan.Shift; Layout plan = s.Plan;
            foreach (Layout.Platform p in plan.Platforms) LiftTower(b, p.StairX, 0f, s.PlatformTop, f);
            // floor and deck edge
            b.Quad(P(-X, f, -Z), P(X, f, -Z), P(X, f, Z), P(-X, f, Z), Vector3.UnitY, Mat.FloorTile);
            b.Quad(P(-X, f - 0.42f, -Z), P(X, f - 0.42f, -Z), P(X, f - 0.42f, Z), P(-X, f - 0.42f, Z), -Vector3.UnitY, Mat.Panel);
            var fascia = new[] { Q(0, f - 0.52f), Q(0.16f, f - 0.46f), Q(0.20f, f - 0.05f), Q(0.14f, f + 0.03f), Q(0, f + 0.03f) };
            foreach (int g in new[] { -1, 1 })
            {
                var p = new List<Vector2>(); foreach (var v in fascia) p.Add(Q(g * (Z + v.X), v.Y)); b.Extrude(p, -X - 0.2f, X + 0.2f, true, Mat.SteelWhite);
                p = new List<Vector2>(); foreach (var v in fascia) p.Add(Q(g * (X + v.X), v.Y)); b.Extrude(p, -Z - 0.2f, Z + 0.2f, false, Mat.SteelWhite);
            }
            // plate girders across the tracks and their piers
            var rows = new List<float> { -6.4f, 0f, 6.4f }; for (float z = 6.4f + StationSpec.Part; z < Z; z += StationSpec.Part) { rows.Add(-z); rows.Add(z); }
            foreach (float z in rows)
            {
                b.Box(-X + 0.3f, X - 0.3f, f - 1.10f, f - 1.06f, z - 0.20f, z + 0.20f, Mat.SteelDark); b.Box(-X + 0.3f, X - 0.3f, f - 1.08f, f - 0.42f, z - 0.02f, z + 0.02f, Mat.SteelDark);
                for (float x = -X + 0.8f; x < X - 0.5f; x += 1.45f) b.Box(x - 0.012f, x + 0.012f, f - 1.06f, f - 0.42f, z - 0.17f, z + 0.17f, Mat.SteelDark);
                if (z == 0f) continue;
                foreach (int g in new[] { -1, 1 })
                {
                    float foot = s.Cut == null ? 0f : s.Cut.Beside(s, g, z); if (foot > f - 1.3f) continue;     // the deck lies on the ground there
                    b.Cylinder(P(g * (X - 0.8f), foot, z), P(g * (X - 0.8f), f - 1.08f, z), 0.24f, Mat.SteelWhite, 0.24f, 24);
                    b.Cylinder(P(g * (X - 0.8f), foot, z), P(g * (X - 0.8f), foot + 0.35f, z), 0.38f, Mat.Concrete, 0.36f, 24);
                }
            }
            foreach (Layout.Platform p in plan.Platforms) foreach (float z in rows)
            {
                if (z == 0f) continue; float x = p.Island ? p.Middle : p.Left >= 0 ? p.X0 + 1.75f : p.X1 - 1.75f;
                b.Cylinder(P(x, s.PlatformTop, z), P(x, f - 1.08f, z), 0.24f, Mat.SteelWhite, 0.24f, 24); b.Cylinder(P(x, s.PlatformTop, z), P(x, s.PlatformTop + 0.12f, z), 0.33f, Mat.Concrete, 0.31f, 24);
            }
            // light slots under the deck, over the platforms
            var slots = new List<float> { -3.3f, 3.3f }; for (float z = 3.3f + StationSpec.Part; z < Z - 1.6f; z += StationSpec.Part) { slots.Add(-z); slots.Add(z); }
            foreach (Face face in Faces(s)) foreach (float z in slots)
            {
                b.X = face.X; const int g = 1;
                b.Lamp(P(g * (s.Edge + 0.96f), f - 0.50f, z), 2.6f);
                b.Quad(P(g * (s.Edge + 0.9f), f - 0.43f, z - 1.6f), P(g * (s.Edge + 1.02f), f - 0.43f, z - 1.6f), P(g * (s.Edge + 1.02f), f - 0.43f, z + 1.6f), P(g * (s.Edge + 0.9f), f - 0.43f, z + 1.6f), -Vector3.UnitY, Mat.LedWhite);
            }

            b.X = Matrix4x4.Identity;
            // glazed walls. Openings where the stairs arrive.
            float os0 = s.Outer + 0.95f + shift, os1 = X - 0.35f, slack = plan.Classic ? 0f : 0.4f;
            bool Stairs(float x, float room) { foreach (Layout.Platform p in plan.Platforms) if (x > p.StairX - StairHalf - room && x < p.StairX + StairHalf + room) return true; return false; }
            foreach (int g in new[] { -1, 1 })
            {
                CurtainWall(b, true, g * Z, -X, X, f, y1, g, x => { float a = MathF.Abs(x); return Stairs(x, slack) || (g > 0 && a > os0 && a < os1 && (s.Cut == null || (s.Back || x * s.Front > 0f) && !s.FrontDoor(x > 0f ? 1 : -1))); }, !plan.Classic);
                if (s.Tower == 0) { bool door = s.FrontDoor(g); CurtainWall(b, false, g * X, -Z, Z, f, y1, g, z => door && z > FrontDoor.Z0 + 0.1f && z < FrontDoor.Z1 - 0.1f, door); }
            }
            if (s.Tower > 0) TowerOnHall(b, s, y1); else if (s.Look.HallRoof != null) KitRow(b, s.Look.HallRoof, X, f, 2f * Z); else BigRoof(b, s, X, Z, y1, X);

            if (s.Cut != null) foreach (int g in new[] { 1, -1 }) { b.X = g > 0 ? Matrix4x4.Identity : s_Flip; Plinth(b, s, g); if (s.FrontDoor(g)) DoorSteps(b, s, g); } b.X = Matrix4x4.Identity;
            // station sign on both long sides
            foreach (int g in new[] { -1, 1 })
            {
                if (s.Tower > 0) break;         // the building has its own
                float over = s.FrontDoor(g) ? FrontDoor.Middle : 0f;       // right over the way in
                b.Box(g * (X + 0.32f), g * (X + 0.42f), f + 2.45f, f + 3.25f, over - 3.2f, over + 3.2f, Mat.SteelDark, 0.02f);
                b.NameFace(P(g * (X + 0.428f), f + 2.85f, over), P(g, 0, 0), 6.2f, 0.775f, false);
                b.Box(-3.2f, 3.2f, f + 2.45f, f + 3.25f, g * (Z + 0.32f), g * (Z + 0.42f), Mat.SteelDark, 0.02f);
                b.NameFace(P(0, f + 2.85f, g * (Z + 0.425f)), P(0, 0, g), 6.2f, 0.775f, false);
            }
            // ticket gates, machines, inside signs
            for (int i = 0; i < 6; i++)
            {
                float z = -4.6f + i * 0.95f;
                foreach (int g in new[] { -1, 1 })
                {
                    float x = g * (9.45f + shift);
                    b.Box(x - 0.85f, x + 0.85f, f, f + 0.98f, z - 0.11f, z + 0.11f, Mat.Stainless, 0.03f); b.Box(x - 0.80f, x + 0.80f, f + 0.98f, f + 1.02f, z - 0.10f, z + 0.10f, Mat.SteelDark, 0.01f);
                    foreach (int e in new[] { -1, 1 }) b.Quad(P(x + e * 0.855f, f + 0.55f, z - 0.05f), P(x + e * 0.855f, f + 0.55f, z + 0.05f), P(x + e * 0.855f, f + 0.65f, z + 0.05f), P(x + e * 0.855f, f + 0.65f, z - 0.05f), P(e, 0, 0), Mat.WhiteLine);   // not lit: the lamp brightness turned it into a ball of light
                }
            }
            foreach (int g in new[] { -1, 1 })
            {
                b.Box(g * (9.3f + shift), g * (9.42f + shift), f + 2.35f, f + 2.85f, -4.7f, 0.4f, Mat.SteelDark, 0.01f);
                foreach (int e in new[] { -1, 1 }) b.SignFace(P(g * (9.36f + shift) + e * 0.065f, f + 2.6f, -2.15f), P(e, 0, 0), 1.9f, 0.475f, SignGates);
            }
            // before each stair the numbers of its tracks
            foreach (Layout.Platform p in plan.Platforms)
                foreach (int g in new[] { 1, -1 })
                {
                    float z = g * 3.0f, near = g * s.Extra;     // that far before the stairs
                    if (plan.Classic) { TrackSign(b, P(p.Middle > 0 ? 5.0f : -5.0f, f + 2.45f, z + near), 2.2f, plan.Number(p), 0, 0.6f, WayDown); continue; }
                    int one = plan.Number(p); TrackSign(b, P(p.StairX, f + 2.45f, z * 1.7f + near), p.Island ? 2.75f : 2.2f, one, p.Island ? plan.Number(p.Left) : 0, 0.6f, WayDown);
                }
            // ticket machines: three outside the gates on each side, against the front wall
            foreach (int g in new[] { -1, 1 })
                for (int i = 0; i < 3; i++)
                {
                    float z = -7.5f + 5.9f + 1.0f * i + 1.2f + (s.FrontDoor(g) ? 1f : 0f) /* beside the door */, x = g * (X - 0.45f);
                    b.Box(x - 0.30f, x + 0.30f, f, f + 1.75f, z - 0.44f, z + 0.44f, Mat.SteelWhite, 0.02f); b.SignFace(P(x - g * 0.304f, f + 1.20f, z), P(-g, 0, 0), 0.74f, 0.74f, TicketMachine);
                }
            // the shop and the seats stand where no stair, lift or way to one is, as near to the middle as there is room
            float Free(float half, float room)
            {
                for (float d = 0f; d + half < 8.3f + shift; d += 0.25f) foreach (int g in new[] { 1, -1 })
                {
                    bool free = true; foreach (Layout.Platform p in plan.Platforms) free &= MathF.Abs(g * d - p.StairX) >= half + room; if (free) return g * d;
                }
                return float.NaN;
            }
            float shop = plan.Classic ? 0f : Free(2.6f, StairHalf + 0.35f), seats = plan.Classic ? 0f : Free(2.3f, 2.1f);
            if (!float.IsNaN(shop)) Kiosk(b, shop - 2.6f, shop + 2.6f, f, -Z + 0.35f);
            if (s.Extra > 0f) { LongHall(b, s, shop, seats); LongDeck(b, s, rows); b.X = Matrix4x4.Identity; }
            if (float.IsNaN(seats)) return;
            b.X = Matrix4x4.CreateTranslation(seats, 0, 0);
            // seats in the middle
            for (int i = 0; i < 2; i++) { b.Box(-2.2f + i * 2.5f, -0.3f + i * 2.5f, f + 0.38f, f + 0.46f, 2.6f, 3.2f, Mat.Wood, 0.015f); foreach (float o in new[] { 0.25f, 1.55f }) b.Box(-2.2f + i * 2.5f + o, -2.1f + i * 2.5f + o, f, f + 0.38f, 2.7f, 3.1f, Mat.SteelDark, 0.01f); }
        }

static void Kiosk(MeshBuilder b, float x0, float x1, float f, float z, float room = 10f)
        {
            const float d = 2.1f; float zf = z + d, h = MathF.Min(2.55f, room - 0.47f);      // under a low ceiling the shop is lower
            b.Box(x0, x1, f + h, f + h + 0.45f, z, zf + 0.12f, Mat.SteelWhite, 0.02f); b.SignFace(P((x0 + x1) / 2, f + h + 0.225f, zf + 0.125f), Vector3.UnitZ, 3.6f, 0.45f, KioskSign);
            foreach (float x in new[] { x0 + 0.06f, x1 - 0.06f }) b.Box(x - 0.06f, x + 0.06f, f, f + h, z, zf, Mat.Wood, 0.01f);
            b.Box(x0 + 0.12f, x1 - 0.12f, f, f + h, z, z + 0.06f, Mat.Panel);
            b.Box(x0 + 0.12f, x1 - 0.12f, f, f + 0.92f, zf - 0.55f, zf - 0.05f, Mat.Wood, 0.01f); b.Box(x0 + 0.10f, x1 - 0.10f, f + 0.92f, f + 0.96f, zf - 0.62f, zf + 0.02f, Mat.SteelWhite, 0.01f);
            b.Quad(P(x0 + 0.3f, f + h - 0.01f, zf - 0.75f), P(x1 - 0.3f, f + h - 0.01f, zf - 0.75f), P(x1 - 0.3f, f + h - 0.01f, zf - 0.60f), P(x0 + 0.3f, f + h - 0.01f, zf - 0.60f), -Vector3.UnitY, Mat.LedWarm);
            Mat[] goods = { Mat.SeatShell, Mat.Tactile, Mat.Panel, Mat.TrainStripe, Mat.ClothB, Mat.Wood, Mat.WhiteLine }; int n = 0;
            if (b.Lod > 0) return;
            for (int r = 0; r < 4; r++)
            {
                float y = f + 0.95f + r * 0.38f; if (y + 0.28f > f + h) break; b.Box(x0 + 0.12f, x1 - 0.12f, y - 0.03f, y, z + 0.06f, z + 0.40f, Mat.SteelWhite);
                for (float x = x0 + 0.2f; x < x1 - 0.3f; x += 0.17f) { n = n * 31 + 17 + r; float hh = 0.12f + 0.012f * (Math.Abs(n) % 13); b.Box(x, x + 0.135f, y, y + hh, z + 0.16f, z + 0.36f, goods[Math.Abs(n / 7) % goods.Length], 0.008f); }
            }
            for (float x = x0 + 0.4f; x < x1 - 0.6f; x += 0.42f) { n = n * 31 + 11; b.Box(x, x + 0.34f, f + 0.96f, f + 1.06f, zf - 0.5f, zf - 0.15f, goods[Math.Abs(n / 5) % goods.Length], 0.01f); }
        }

                static void CurtainWall(MeshBuilder b, bool alongX, float fix, float a0, float a1, float y0, float y1, int outward, Func<float, bool> open, bool clear = false)
        {
            int n = Math.Max(1, (int)MathF.Round((a1 - a0) / 1.5f)); float d = (a1 - a0) / n; float tr = y0 + MathF.Min(2.35f, y1 - y0 - 0.32f);
            Vector3 At(float a, float y, float o = 0) => alongX ? P(a, y, fix + o * outward) : P(fix + o * outward, y, a);
            Vector3 nn = alongX ? P(0, 0, outward) : P(outward, 0, 0), side = alongX ? Vector3.UnitX : Vector3.UnitZ;
            for (int i = 0; i <= n; i++) b.Beam(At(a0 + i * d, clear && open(a0 + i * d) ? tr : y0), At(a0 + i * d, y1 + 0.05f), i == 0 || i == n ? 0.16f : 0.055f, i == 0 || i == n ? 0.16f : 0.17f, Mat.SteelWhite, up: nn, chamfer: 0.006f);
            for (int i = 0; i < n; i++)
            {
                float p = a0 + i * d + 0.03f, q = a0 + (i + 1) * d - 0.03f; bool o = open((p + q) / 2);
                b.Beam(At(p, tr), At(q, tr), 0.10f, 0.055f, Mat.SteelWhite, caps: false, chamfer: 0.005f);
                b.Beam(At(p, y1), At(q, y1), 0.12f, 0.10f, Mat.SteelWhite, caps: false, chamfer: 0.005f);
                b.Quad(At(p, tr + 0.03f), At(q, tr + 0.03f), At(q, y1 - 0.05f), At(p, y1 - 0.05f), nn, Mat.Glass);
                if (o) continue;
                b.Beam(At(p, y0 + 0.07f), At(q, y0 + 0.07f), 0.10f, 0.12f, Mat.SteelWhite, caps: false, chamfer: 0.005f);
                if (b.Classic && y1 - y0 > 2f)      // boards up to the sill and small panes over it, not glass from the floor
                {
                    void Bar(float s0, float s1, float h0, float h1, float t, Mat m) { Vector3 u = At(s0, h0, -t), v = At(s1, h1, t); b.Box(MathF.Min(u.X, v.X), MathF.Max(u.X, v.X), h0, h1, MathF.Min(u.Z, v.Z), MathF.Max(u.Z, v.Z), m); }
                    float sill = y0 + 0.92f; Bar(p, q, y0 + 0.12f, sill, 0.06f, ClassicArt.Block); Bar(p, q, sill, sill + 0.08f, 0.10f, ClassicArt.Stone); b.Quad(At(p, sill + 0.07f), At(q, sill + 0.07f), At(q, tr - 0.03f), At(p, tr - 0.03f), nn, Mat.Glass); if (b.Lod == 2) continue;
                    for (int j = 1; j < 3; j++) { float at = p + (q - p) * j / 3f; Bar(at - 0.018f, at + 0.018f, sill + 0.05f, tr - 0.02f, 0.025f, Mat.SteelWhite); } float mid = (sill + tr) / 2f; Bar(p, q, mid - 0.018f, mid + 0.018f, 0.022f, Mat.SteelWhite);
                    if (i % 2 == 0 && i > 0 && !open(p - 0.3f)) { float m0 = p - 0.03f; Bar(m0 - 0.19f, m0 + 0.19f, y0 - 0.012f, y1 + 0.03f, 0.13f, ClassicArt.Block); Bar(m0 - 0.23f, m0 + 0.23f, tr - 0.10f, tr + 0.08f, 0.17f, ClassicArt.Stone); }
                    continue;
                }
                b.Quad(At(p, y0 + 0.13f), At(q, y0 + 0.13f), At(q, tr - 0.03f), At(p, tr - 0.03f), nn, Mat.Glass);
                b.Quad(At(p, y0 + 0.13f, -0.008f), At(q, y0 + 0.13f, -0.008f), At(q, y0 + 0.75f, -0.008f), At(p, y0 + 0.75f, -0.008f), -nn, Mat.GlassFrit);
                b.Tube(new[] { At(p - 0.03f, y0 + 1.0f, -0.14f), At(q + 0.03f, y0 + 1.0f, -0.14f) }, 0.022f, Mat.Stainless, 8);
            }
        }

        // ---------------------------------------------------------------- furniture

        // One picture for both sides. With a second Vector4 parameter for the back, the game's runtime handed over zeros
        // (0.1.2: every back side was plain navy, the atlas corner) although the same code is right on .NET.
        // Without a region it shows the station's name.
        static void HangingSign(MeshBuilder b, Vector3 c, float w, Vector4 region, float rod, float h = -1, Func<float, float> ceiling = null)
        {
            if (h < 0) h = w * region.W / region.Z;
            SignBox(b, c, w, h, rod, ceiling);
            if (region.Z == 0f) foreach (int g in new[] { -1, 1 }) b.NameFace(P(c.X, c.Y, c.Z + g * (SignHalf + 0.004f)), P(0, 0, g), w, h, false);
            else { b.SignFace(P(c.X, c.Y, c.Z + SignHalf + 0.004f), Vector3.UnitZ, w, h, region); b.SignFace(P(c.X, c.Y, c.Z - SignHalf - 0.004f), -Vector3.UnitZ, w, h, region); }
        }

        /// <summary>Where an arrow points, in quarters of a turn from up. NoWay: on a platform, where the track is right beside it, no arrow. Ahead, AheadBack: straight on for those who look towards -z or +z, and none on the back.</summary>
        const int WayUp = 0, WayDown = 2, NoWay = 4, WayAhead = 5, WayAheadBack = 6;

        /// <summary>The way out over the head of stairs that lead down; the picture in the atlas points up, or straight on.</summary>
        static void ExitDown(MeshBuilder b, Vector3 c, float w, float rod)
        {
            float h = w / 4f; if (b.Classic) { c.Y -= w * 0.015f; rod += w * 0.03f; w *= 0.88f; h = w / 4f; } if (b.Lod == 2) { HangingSign(b, c, w, SignExit, rod); return; }
            SignBox(b, c, w, h, rod, null);
            foreach (int g in new[] { -1, 1 })
            {
                float left = b.Mirrored ? -g : g, z = c.Z + g * (SignHalf + 0.004f); Vector3 n = P(0, 0, g);
                b.TurnedFace(P(c.X + left * h * 1.5f, c.Y, z), n, h, h, 0, 512, 256, WayDown); b.SignFace(P(c.X - left * h * 0.5f, c.Y, z), n, h * 3f, h, new Vector4(256, 512, 768, 256));
            }
        }

        /// <summary>The two tracks of an island over its middle, each number on the side of its track: "right" lies towards -x here.</summary>
        static void BothTracks(MeshBuilder b, Vector3 c, float w, int right, int left, Func<float, float> ceiling)
        {
            float h = w / 5f; if (b.Classic) { ClassicBoth(b, c, right, left, ceiling); return; } SignBox(b, c, w, h, 0f, ceiling); if (b.Lod == 2) { b.SignFace(P(c.X, c.Y, c.Z + SignHalf + 0.004f), Vector3.UnitZ, h * 3f, h, SignTrack); b.SignFace(P(c.X, c.Y, c.Z - SignHalf - 0.004f), -Vector3.UnitZ, h * 3f, h, SignTrack); return; }
            foreach (int g in new[] { -1, 1 })
            {
                float z = c.Z + g * (SignHalf + 0.004f); Vector3 n = P(0, 0, g); const float word = 504f / 256f, plain = (3f - word) / 2f;
                b.SignFace(P(c.X - h * 2f, c.Y, z), n, h, h, SignArt.Number(right)); b.SignFace(P(c.X + h * 2f, c.Y, z), n, h, h, SignArt.Number(left)); b.SignFace(P(c.X, c.Y, z), n, h * word, h, new Vector4(256, 256, 504, 256));
                foreach (int e in new[] { -1, 1 }) b.SignFace(P(c.X + e * h * (1.5f - plain / 2f), c.Y, z), n, h * plain, h, new Vector4(744, 260, 8, 248));
            }
        }

        /// <summary>The number of a track, or the two of an island, then the word for platform, and an arrow. h follows from the width; without an arrow the sign is as much shorter.</summary>
        static void TrackSign(MeshBuilder b, Vector3 c, float w, int first, int second, float rod, int way, Func<float, float> ceiling = null)
        {
            int tiles = second > 0 ? 5 : 4; float h = w / tiles; if (b.Classic) { h = MathF.Min(w / SignLong(second > 0, way != NoWay), 0.46f); if (way == NoWay) ClassicTrack(b, c, h, first, ceiling); else ClassicTracks(b, c, h, first, second, rod + (w / tiles - h) / 2f, way, ceiling); return; }
            if (way == NoWay)
            {
                const float word = 504f / 256f, edge = 0.08f; float wide = h * (tiles - 3 + word + edge); SignBox(b, c, wide, h, rod, ceiling);
                foreach (int g in new[] { -1, 1 })
                {
                    float left = b.Mirrored ? -g : g, z = c.Z + g * (SignHalf + 0.004f), x = c.X + left * wide / 2f; Vector3 n = P(0, 0, g);
                    for (int i = 0; i < tiles - 3; i++, x -= left * h) b.SignFace(P(x - left * h / 2f, c.Y, z), n, h, h, SignArt.Number(i == 0 ? first : second));
                    b.SignFace(P(x - left * h * word / 2f, c.Y, z), n, h * word, h, new Vector4(256, 256, 504, 256)); b.SignFace(P(x - left * h * (word + edge / 2f), c.Y, z), n, h * edge, h, new Vector4(744, 260, 8, 248));
                }
                return;
            }
            SignBox(b, c, w, h, rod, ceiling);
            foreach (int g in new[] { -1, 1 })
            {
                // which way is left for somebody who reads this side
                float left = b.Mirrored ? -g : g, z = c.Z + g * (SignHalf + 0.004f); Vector3 n = P(0, 0, g);
                for (int i = 0; i < tiles - 3; i++) b.SignFace(P(c.X + left * (w / 2 - h * (i + 0.5f)), c.Y, z), n, h, h, SignArt.Number(i == 0 ? first : second));
                int points = way == WayAhead ? (g > 0 ? WayUp : -1) : way == WayAheadBack ? (g < 0 ? WayUp : -1) : way;
                if (points == WayDown || b.Lod == 2) { b.SignFace(P(c.X - left * (w / 2 - h * 1.5f), c.Y, z), n, h * 3f, h, SignTrack); continue; }     // as it is in the atlas
                b.SignFace(P(c.X - left * (w / 2 - h * 2f), c.Y, z), n, h * 2f, h, new Vector4(256, 256, 512, 256)); Vector3 end = P(c.X - left * (w / 2 - h * 0.5f), c.Y, z);
                if (points < 0) b.SignFace(end, n, h, h, new Vector4(744, 260, 8, 248)); else b.TurnedFace(end, n, h, h, 768, 256, 256, points - WayDown);
            }
        }

        const float SignHalf = 0.07f;

        static void SignBox(MeshBuilder b, Vector3 c, float w, float h, float rod, Func<float, float> ceiling)
        {
            const float t = SignHalf;
            b.Box(c.X - w / 2 - 0.03f, c.X + w / 2 + 0.03f, c.Y - h / 2 - 0.03f, c.Y + h / 2 + 0.03f, c.Z - t, c.Z + t, b.Classic ? ClassicArt.Bronze : Mat.SteelDark, 0.012f);
            foreach (int g in new[] { -1, 1 }) { float x = c.X + g * w * 0.38f; b.Cylinder(P(x, c.Y + h / 2, c.Z), P(x, ceiling != null ? ceiling(x) + 0.03f : c.Y + h / 2 + rod, c.Z), 0.016f, b.Classic ? ClassicArt.Bronze : Mat.SteelDark, -1, 6); }
        }

        struct Spot { public StationSpec S; public float H, Back; public int Number; public Func<float, float> Soffit; }

        /// <summary>One thing on a platform, in the frame of its face; z = its middle.</summary>
        delegate void Thing(MeshBuilder b, Spot at, float z);

        static readonly Dictionary<string, Thing> s_Things = new Dictionary<string, Thing>
        {
            ["bench"] = (b, a, z) => Bench(b, a.Back - 0.42f, a.H, z, 4),
            ["vending"] = (b, a, z) => VendingMachine(b, a.Back - 0.424f, a.H, z),
            ["bins"] = (b, a, z) => Bins(b, a.Back - 0.3f, a.H, z),
            ["posters"] = (b, a, z) => { PosterCase(b, a.Back, a.H, z - 0.55f, Poster1); PosterCase(b, a.Back, a.H, z + 0.55f, Poster2); },
            ["sign"] = (b, a, z) => TrackSign(b, P(a.S.Edge + 2.3f, a.H + 2.62f, z), 1.9f, a.Number, 0, 0f, NoWay, a.Soffit),
            ["name"] = (b, a, z) => NameBoard(b, a.Back - 0.06f, a.H, z),
            ["clock"] = (b, a, z) => PlatformClock(b, a.S.Edge + 2.4f, a.H + 2.6f, z, a.Soffit),
        };

        public static bool KnowsThing(string n) => s_Things.ContainsKey(n);

        const float LeastForThings = 4.5f;      // width of an island with benches and the like

        /// <summary>Puts one thing on a platform, at z; inner = the back of the face, its middle on an island.</summary>
        static void PutThing(MeshBuilder b, StationSpec s, Face f, Spot at, float inner, string n, float z)
        {
            bool island = f.Of.Island; float x = n == "sign" ? s.Edge + 2.3f : n == "clock" ? s.Edge + 2.4f : at.Back;
            if (!island && s.Look.SideRoof != null) at.Soffit = v => SideCeiling(s, null, v, z);
            if (!island) { b.Hold(P(x, 0f, z)); ThingOf(s.Look, n)(b, at, z); b.Release(); return; }
            bool above = n == "sign" || n == "clock"; float now = f.Half + Growth(b, inner, s.Edge, z), share = (now + 0.15f) / (f.Half + 0.15f), u = (inner - x) * share;
            if (above && !UnderRoof(s, f.Of, z)) return;
            if (!above && now * 2f < LeastForThings) return;     // nothing in the way where the platform is narrow
            var here = at; here.Soffit = v => GullY(s, f.Half, (u + x - v) / share, z);
            if (n == "sign" && (u < 1.05f || u + 1f > now))
            {
                // no room for two boards next to each other, or they would hang out over the tracks: one in the middle for both
                if (f.Track != f.Of.Right) return; b.Even = true; b.Hold(P(inner, 0f, z));
                BothTracks(b, P(inner, s.PlatformTop + 2.62f, z), 2.3f, s.Plan.Number(f.Of.Right), s.Plan.Number(f.Of.Left), v => GullY(s, f.Half, (inner - v) / share, z));
            }
            else { b.Even = above; b.Hold(P(x, 0f, z)); ThingOf(s.Look, n)(b, here, z); }
            b.Release(); b.Even = false;
        }

        static void Furniture(MeshBuilder b, StationSpec s)
        {
            Recipe look = s.Look;
            // the columns stand as in Canopies, the same from both ends
            float reach = StairReach(s) - 0.9f;
            Vector2[] wing = CanopySection(s, b.Lod);
            foreach (Face f in Faces(s))
            {
                b.X = f.X; float inner = s.Edge + f.Half; bool island = f.Of.Island;
                var at = new Spot { S = s, H = s.PlatformTop, Back = island ? inner - 0.02f : s.Outer - 0.30f, Number = (f.Of.Island ? s.Plan.Number(f.Track) : s.Plan.Number(f.Of)) };
                if (island) at.Soffit = x => GullY(s, f.Half, inner - x); else at.Soffit = x => SideCeiling(s, wing, x);
                void Put(string n, float z) => PutThing(b, s, f, at, inner, n, z);
                foreach (int g in new[] { -1, 1 })
                {
                    float half = s.Roof(g, LeastSide(s) - 1f), bayI = Bays(s, reach, half, out int bays);
                    if (island)
                    {
                        // back to back in the middle, one thing between each two columns
                        if (look.Island.Length == 0) continue;
                        for (int i = 0; i < bays; i++) { string n = look.Island[i % look.Island.Length]; if (n != "none") Put(n, g * (reach + 1f + (i + 0.5f) * bayI)); }
                        continue;
                    }
                    for (float set = 0f; set < half; set += look.Every)
                        foreach (Recipe.Item item in look.Side)
                            foreach (float a in item.At)
                            {
                                float d = set + a + s.Extra;      // the stairs are that much farther out
                                if (item.Name == "none" || s.Grand != null && d < StairReach(s) + 1f) continue;
                                if (item.Name == "name")
                                {
                                    // beside a column, not behind it
                                    float bay = (2 * half - 2f) / Math.Max(1, (int)MathF.Round((2 * half - 2f) / s.Bay)), column = half - 1f - MathF.Round((half - 1f - d) / bay) * bay;
                                    if (MathF.Abs(d - column) < 1.45f) d = column + 1.45f;
                                    if (s.Dress.Moving != 0) while (d < StairReach(s) + 0.3f) d += bay;      // on long platforms it was at the foot of the stair; there is an escalator now
                                }
                                else if (s.Dress.Moving != 0 && d < StairReach(s) + 0.3f) d = StairReach(s) + 0.3f;
                                // what does not fit under the canopy of a short platform is left out
                                if (d + RoomFor(look, item.Name) < half) Put(item.Name, g * d);
                            }
                }
            }
        }

        static void PlatformClock(MeshBuilder b, float cx, float cy, float cz, Func<float, float> soffit)
        {
            b.Cylinder(P(cx, cy, cz - 0.06f), P(cx, cy, cz + 0.06f), 0.31f, Mat.SteelDark, -1, 28); b.Cylinder(P(cx, cy + 0.3f, cz), P(cx, soffit(cx) + 0.03f, cz), 0.016f, Mat.SteelDark, -1, 6);
            b.SignFace(P(cx, cy, cz + 0.064f), Vector3.UnitZ, 0.40f, 0.40f, Clock); b.SignFace(P(cx, cy, cz - 0.064f), -Vector3.UnitZ, 0.40f, 0.40f, Clock);
        }

        /// <summary>The station's name for passengers in the train: a board along the back of the platform.</summary>
        static void NameBoard(MeshBuilder b, float x, float y, float z)
        {
            const float w = 1.92f, h = 0.72f; float c = y + 1.62f;
            b.Box(x - 0.09f, x, c - h / 2 - 0.04f, c + h / 2 + 0.04f, z - w / 2 - 0.04f, z + w / 2 + 0.04f, Mat.SteelDark, 0.012f);
            b.NameFace(P(x - 0.094f, c, z), -Vector3.UnitX, w, h, true);
            foreach (int g in new[] { -1, 1 }) b.Box(x - 0.075f, x - 0.015f, y, c - h / 2, z + g * 0.8f - 0.03f, z + g * 0.8f + 0.03f, Mat.SteelDark, 0.006f);
        }

        /// <summary>The usual roof of the hall. y1: where its walls end; glass: the skylights are as on a hall of this half width.</summary>
        static void BigRoof(MeshBuilder b, StationSpec s, float X, float Z, float y1, float glass)
        {
            // big roof: shallow vaults across the tracks with a deep timber soffit; one over the usual hall
            int n = b.Lod == 0 ? 24 : b.Lod == 1 ? 12 : 8; int vaults = 1 + (int)MathF.Round(s.Extra / StationSpec.Part); float oz = Z + 2.0f, ox = X + 2.2f, run = oz / vaults; float Mid(int j) => (2 * j + 1 - vaults) * run; var prof = new List<Vector2>();
            float Under(float t) => y1 + 0.02f + 0.42f * (1 - t * t);
            float Top(float t) => y1 + 0.16f + 1.05f * (1 - MathF.Pow(MathF.Abs(t), 2.2f));
            for (int j = 0; j < vaults; j++) for (int i = j == 0 ? 0 : 1; i <= n; i++) { float t = i * 2f / n - 1; prof.Add(Q(Mid(j) + t * run, Under(t))); }
            for (int j = vaults - 1; j >= 0; j--) for (int i = j == vaults - 1 ? n : n - 1; i >= 0; i--) { float t = i * 2f / n - 1; prof.Add(Q(Mid(j) + t * run, Top(t))); }
            int all = n * vaults; b.Extrude(prof, -ox, ox, true, i => i < all ? Mat.Wood : i == all || i == 2 * all + 1 ? Mat.SteelWhite : Mat.RoofMetal, Mat.SteelWhite, true);
            foreach (int g in new[] { -1, 1 }) b.Box(-ox - 0.03f, ox + 0.03f, y1 - 0.03f, y1 + 0.20f, g * oz, g * (oz + 0.07f), Mat.SteelWhite, 0.015f);
            // where two vaults meet: a gutter, and a beam under it
            for (int j = 1; j < vaults; j++) { float z = Mid(j) - run; b.Box(-ox + 0.05f, ox - 0.05f, y1 + 0.10f, y1 + 0.24f, z - 0.32f, z + 0.32f, Mat.SteelWhite, 0.02f); b.Box(-X, X, y1 - 0.24f, y1 + 0.06f, z - 0.11f, z + 0.11f, Mat.SteelWhite, 0.015f); }
            // glulam-like ribs under the soffit, light lines between them
            for (int j = 0; j < vaults; j++) for (float x = -X + 1.6f; x <= X - 1.5f; x += 3.0f)
            {
                float c = Mid(j); for (int i = 0; i < n; i++) { float t0 = i * 2f / n - 1, t1 = (i + 1) * 2f / n - 1; b.Beam(P(x, Under(t0) - 0.10f, c + t0 * run), P(x, Under(t1) - 0.10f, c + t1 * run), 0.12f, 0.22f, Mat.Wood, caps: false, chamfer: 0.008f); }
                if (x + 1.5f < X - 1)
                    for (int i = n / 6; i < n - n / 6; i++) { float t0 = i * 2f / n - 1, t1 = (i + 1) * 2f / n - 1; b.Quad(P(x + 1.45f, Under(t0) - 0.015f, c + t0 * run), P(x + 1.55f, Under(t0) - 0.015f, c + t0 * run), P(x + 1.55f, Under(t1) - 0.015f, c + t1 * run), P(x + 1.45f, Under(t1) - 0.015f, c + t1 * run), -Vector3.UnitY, Mat.LedWarm); }
            }
            int across = Math.Max(4, (int)MathF.Round(2f * X / 6.8f)); float apart = 2f * (X - 0.4f) / across; if (s.Plan.Classic) apart = 6.6f;
            for (int j = 0; j < vaults; j++) for (int i = 0; i < across; i++) foreach (float z in new[] { -3.6f, 3.6f }) b.Lamp(P((i - (across - 1) / 2f) * apart, Under(z / run) - 0.30f, Mid(j) + z), 1f, true);
            // ridge skylights
            int panes = (int)MathF.Round((2 * glass - 2.1f) / 1.43f); float pw = (2 * glass - 2.1f) / panes;
            for (int j = 0; j < vaults; j++)
            {
            float c = Mid(j); b.Box(-glass + 1, glass - 1, Top(0) - 0.05f, Top(0) + 0.22f, c - 0.75f, c + 0.75f, Mat.SteelWhite, 0.03f, MeshBuilder.Skip.PosY);
            for (int i = 0; i < panes; i++) { float x = -glass + 1.05f + i * pw, e = x + pw - 0.06f; b.Quad(P(x, Top(0) + 0.20f, c - 0.7f), P(e, Top(0) + 0.20f, c - 0.7f), P(e, Top(0) + 0.20f, c + 0.7f), P(x, Top(0) + 0.20f, c + 0.7f), Vector3.UnitY, Mat.Glass); }
            }
        }

        static void Bench(MeshBuilder b, float x, float y, float z, int seats)
        {
            const float w = 0.52f; float a = z - seats * w / 2;
            // moulded shells on a steel rail; section is x,y looking along the track
            var shell = new List<Vector2>(); Vector2[] line = { Q(-0.24f, 0.425f), Q(-0.20f, 0.445f), Q(-0.05f, 0.425f), Q(0.10f, 0.415f), Q(0.17f, 0.44f), Q(0.21f, 0.52f), Q(0.25f, 0.68f), Q(0.285f, 0.84f) };
            foreach (var v in line) shell.Add(Q(x + v.X, y + v.Y));
            for (int i = line.Length - 1; i >= 0; i--) { Vector2 d = line[Math.Min(i + 1, line.Length - 1)] - line[Math.Max(i - 1, 0)]; d = Vector2.Normalize(d); shell.Add(Q(x + line[i].X, y + line[i].Y) + Q(-d.Y, d.X) * 0.022f); }
            if (b.Lod == 2) return;
            if (b.Lod == 1) { b.Box(x - 0.22f, x + 0.2f, y + 0.38f, y + 0.46f, a, a + seats * w, Mat.SeatShell); b.Quad(P(x + 0.2f, y + 0.44f, a), P(x + 0.2f, y + 0.44f, a + seats * w), P(x + 0.28f, y + 0.84f, a + seats * w), P(x + 0.28f, y + 0.84f, a), -Vector3.UnitX, Mat.SeatShell); return; }
            for (int i = 0; i < seats; i++) b.Extrude(shell, a + i * w + 0.025f, a + (i + 1) * w - 0.025f, false, Mat.SeatShell, true);
            b.Box(x - 0.02f, x + 0.06f, y + 0.34f, y + 0.40f, a, a + seats * w, Mat.SteelDark, 0.008f);
            foreach (float z1 in new[] { a + 0.3f, a + seats * w - 0.3f }) { b.Box(x - 0.01f, x + 0.05f, y, y + 0.35f, z1 - 0.03f, z1 + 0.03f, Mat.SteelDark, 0.006f); b.Box(x - 0.2f, x + 0.22f, y, y + 0.03f, z1 - 0.035f, z1 + 0.035f, Mat.SteelDark, 0.008f); }
            for (int i = 0; i <= seats; i += 2) b.Tube(new[] { P(x + 0.16f, y + 0.42f, a + i * w), P(x + 0.10f, y + 0.63f, a + i * w), P(x - 0.18f, y + 0.63f, a + i * w), P(x - 0.18f, y + 0.41f, a + i * w) }, 0.013f, Mat.Stainless, 8);
        }

        static void VendingMachine(MeshBuilder b, float x, float y, float z)
        {
            b.Box(x - 0.36f, x + 0.36f, y + 0.06f, y + 1.83f, z - 0.55f, z + 0.55f, Mat.SteelWhite, 0.02f); b.Box(x - 0.30f, x + 0.34f, y, y + 0.06f, z - 0.5f, z + 0.5f, Mat.SteelDark);
            b.SignFace(P(x - 0.364f, y + 0.95f, z), -Vector3.UnitX, 1.06f, 1.70f, Vending);
        }

        static void Bins(MeshBuilder b, float x, float y, float z)
        {
            for (int i = 0; i < 2; i++) { float c = z + (i - 0.5f) * 0.5f; b.Box(x - 0.2f, x + 0.2f, y, y + 0.88f, c - 0.23f, c + 0.23f, Mat.Stainless, 0.025f); b.Cylinder(P(x - 0.198f, y + 0.68f, c), P(x - 0.205f, y + 0.68f, c), 0.085f, Mat.SteelDark, -1, 18); }
        }

        static void PosterCase(MeshBuilder b, float x, float y, float z, Vector4 region)
        {
            b.Box(x - 0.10f, x, y + 0.65f, y + 1.85f, z - 0.43f, z + 0.43f, Mat.Alu, 0.015f); b.SignFace(P(x - 0.104f, y + 1.25f, z), -Vector3.UnitX, 0.76f, 1.105f, region);
            foreach (int g in new[] { -1, 1 }) b.Box(x - 0.08f, x - 0.02f, y, y + 0.66f, z + g * 0.36f - 0.025f, z + g * 0.36f + 0.025f, Mat.Alu, 0.006f);
        }
    }
}
