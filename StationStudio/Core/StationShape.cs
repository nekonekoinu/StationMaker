using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace StationStudio
{
    /// <summary>
    /// A station made for one piece of track: what has to be kept to build exactly the same station again.
    /// The name is made from the contents, so the same track always gives the same name; saves find the station by it.
    /// Records of version 1 (made by 0.2.0) are decoration; version 2 is a working station and says on which side its front is.
    /// Version 3 also says how high the concourse is: up to version 2 it was so low that the overhead wires ran through its floor,
    /// and a station already placed keeps its height, because the ways people walk on are in the save.
    /// Version 4 is for all others than the ordinary double track with the usual looks: it names the recipe (after "template")
    /// and says where the tracks are and whether there are platforms outside them. It is also used when the square on the other
    /// side is shallower than usual; "back" then gives its depth in metres. "outside" may end with "room" and a distance, see Layout.Room.
    /// Version 6 is for elevated tracks: "floor" is below zero, the height of the hall on the ground, and "ground" has the height
    /// of the ground at every row of columns, "-" where none may stand; "stray" as in version 5 where needed.
    /// "inside" after the floor's height: the stairs are inside the building.
    /// "long" at the end of that line and a length: the hall in the middle is longer than usual by so many metres at either end (versions 4 to 6).
    /// "at" at the very end of that line and a distance (versions 4 to 6): the hall is not halfway along the station but so many metres nearer to its end (or start).
    /// "shop" at the end of what belongs to "mall": the store is a building of its own, since 0.36.
    /// "mall" on that line, before "tower": the storeys of a store beside the square of the first hall, on which side of it ("right" or "left", seen from the hall) and how deep the lot is, see Mall.
    /// "tower" on that line, before "at", and a number: so many storeys of shops and offices over the first hall; "shop" after it: they are a building of their own, where a company moves in.
    /// "head" on that line and the height of the street (versions 4 and 5): a terminus, whose hall stands across the end of the tracks; "at" is then ModernStation.HeadAt before the end.
    /// Further halls come last before the track, each as "hall", its place as "at", "front" and "back" as above, "floor", and for one on the ground under the
    /// tracks a line "ground" of its own (or "gate" for gates at the back of the platforms, with "street" and the ground on both sides instead of the floor); then "cuts" with the places, from halfway along, where one hall's part of the platforms ends and the next one's begins.
    /// "gates" in the place of "halt": the first of the halls is gates too, but its canopies are as long as elsewhere and there may be further halls. "house" after it and numbers, 0 for the first hall:
    /// the gates there have a station house on the front side. "bridges" and pairs of such a number and a place: a footbridge over the tracks, seen from those gates.
    /// "cut", "bank right" and "bank left", before the links: the tracks lie in a cutting, see Cut; every further "hall" then ends with "street" and the ground at its two exits.
    /// "shut" at the end of "gates": none of them is there, the station is a part of another one. "cross" and numbers, last before the track: this one lies over
    /// another track that has platforms too; the record of those follows, so many lines, see Cross.
    /// "bare at" is a further section on elevated tracks without any way in, only platforms on columns; its "ground" follows as for a hall. "walls" after
    /// "bridges": numbers of sections on the ground and how far down the walls of their platforms go, for stations on a slope.
    /// "toward end" or "toward start" before "over": the first hall, under the tracks, has its way in at that end of it, see EndDoor.
    /// Version 5 adds how far each track strays from its place, where tracks do not run quite beside each other.
    /// </summary>
    public sealed partial class StationShape
    {
        public const string Prefix = "StationDisplay Shape ";
        const string Header1 = "StationShape 1", Header2 = "StationShape 2", Header3 = "StationShape 3", Header4 = "StationShape 4", Header5 = "StationShape 5", Header6 = "StationShape 6";
        const float OldFloor = 7.2f;

        public readonly string Template;
        /// <summary>For a look out of a plugin: the version the plugin had when the station was made; 0 = one of the program's own. A number after the name.</summary>
        public readonly int LookVersion;
        /// <summary>Side of the square to the street: 1 right of the track, -1 left; 0 = decoration only.</summary>
        public readonly int Front;
        /// <summary>The other side has an exit too.</summary>
        public readonly bool Back;
        /// <summary>Depth of the square there; less than usual where a street is near.</summary>
        public readonly float Depth;
        /// <summary>Height of the concourse floor over the ground.</summary>
        public readonly float Floor;
        /// <summary>Elevated tracks only, see StationSpec.Ground; in steps of 0.1 m.</summary>
        public readonly float[] Ground;
        public bool Elevated => Floor < 0f;
        /// <summary>Elevated: the stairs are inside the building. Stations made up to 0.8.5 have them outside.</summary>
        public readonly bool Inside;
        /// <summary>By how much the hall is longer than usual at either end, metres.</summary>
        public readonly float Extra;
        /// <summary>Where a long hall under the tracks has further stairs, from its middle; a line "wells ...", null = only the one there.</summary>
        public readonly float[] Wells;
        /// <summary>Where the escalators from the hall right up to the platforms begin, from its middle; a line "rising ...", null = none. See Rising.</summary>
        public readonly float? RisingAt;
        /// <summary>The way in is through an end of the hall under the tracks, to a street that crosses there: 1 = the end towards that of the station, -1 = the other; a line "toward end" or "toward start", 0 = none. See EndDoor.</summary>
        public readonly int Toward;
        /// <summary>Together with that: how many of the hall's sides have a way in, too; 1 = the one of Front. In the record "sides", that number and Depth, which is that of all their squares, behind the end.</summary>
        public readonly int Flanks;
        /// <summary>Covered ways to squares of other stations, in map coordinates, two points or more each; a line "link x y z x y z ..." for each.</summary>
        public IReadOnlyList<Vector3[]> Links { get; private set; }
        /// <summary>The same as things of their own, which the station has when it is built and which can be taken away from it. Nothing else of the station depends on them; lines "passage ...", null = none.</summary>
        public IReadOnlyList<Vector3[]> Passages { get; private set; }
        /// <summary>The building round the place where the tracks cross another station, the first of Links leads there; a line "hub ...", null = none.</summary>
        public readonly Hub Hub;
        /// <summary>Only for the platforms under another station: a station with gates of which none is there. "gates" ends with "shut".</summary>
        public readonly bool Shut;
        /// <summary>The tracks that cross under this station and their platforms; lines "cross ...", see StationStudio.Cross; null = none.</summary>
        public Cross Cross { get; private set; }
        /// <summary>No hall but gates at every platform: the ground there from the track, on the front side and on the other.</summary>
        public readonly (float Front, float Back)? Halt;
        /// <summary>The first hall is gates like those of further ones, not a small station: the ground there from the track, on the front side and on the other.</summary>
        public readonly (float Front, float Back)? Gates;
        /// <summary>The front square of the first gates is the building's lot.</summary>
        public bool GateLot => Halt != null || Gates != null;
        /// <summary>The first gates have a station house, see ModernStation.StationHouse.</summary>
        public readonly bool House;
        /// <summary>The station houses are buildings out of a plugin, with these measures; a line "ahead" after "house". Null = the program's own.</summary>
        public readonly Ahead Ahead;
        /// <summary>The footbridge of the first gates: where along the station, from them; 0 = none.</summary>
        public readonly float Bridge;
        /// <summary>How far down the walls of the first section's platforms go, see StationSpec.Down.</summary>
        public readonly float Wall; public const float DeepestWall = 5f;
        /// <summary>The hall is over a road; a line "over" with the height of the street and the places of the columns to the right and left.</summary>
        public readonly Over Over;
        /// <summary>A building of the game that is the whole station; lines "guest ..." after "over"; null = the station is made here.</summary>
        public readonly Guest Guest;
        /// <summary>Which of the tracks (as in Plan) belong to the underground, or null when none does; a line "subway" with their numbers, before the links.</summary>
        public readonly bool[] Subway;
        /// <summary>Which of the ordinary tracks have no overhead wires, or null when all have them; a line "unwired" with their numbers, after "subway".</summary>
        public readonly bool[] Unwired;
        /// <summary>No track is an ordinary railway: the platforms are higher then.</summary>
        public bool AllSubway => Subway != null && Array.IndexOf(Subway, false) < 0;
        /// <summary>The store beside the square of the first hall, or null.</summary>
        public readonly Mall Mall;
        /// <summary>The tracks lie in a cutting; null = they do not.</summary>
        public readonly Cut Cut;
        /// <summary>Storeys of the building over the first hall; 0 = none.</summary>
        public readonly int Tower;
        /// <summary>The storeys over the station are a building of their own.</summary>
        public readonly bool TowerApart;
        /// <summary>Where the hall is, metres from halfway along the station towards its end; 0 = halfway.</summary>
        public readonly float At;
        /// <summary>A terminus: the ground before its hall, from the track where the platforms end; null = the hall is not at the end of the tracks.</summary>
        /// <summary>How high the platforms are over the rails' line.</summary>
        public static float TopOf(Dress dress, bool subway) => dress?.Classic?.Top ?? dress?.Top ?? (subway ? StationSpec.SubwayTop : StationSpec.UsualTop);
        public readonly float? Head;
        /// <summary>What was added to its looks; null = nothing.</summary>
        public readonly Dress Dress;
        /// <summary>Tracks and platforms across the station.</summary>
        public readonly Layout Plan;
        /// <summary>Another hall of the same station, as Front, Back, Depth, Floor, Ground and At are for the first.</summary>
        public sealed class Hall { /* only platforms on columns */ public bool Bare; /* see StationSpec.Down */ public float Wall; /* gates with a station house, and with a footbridge so far from them */ public bool House; public float Bridge; /* no hall but gates at the back of the platforms; Street: the ground there (in a cutting at the exits of any hall), from the track */ public bool Gate; public float Street, StreetBack; public float At; public int Front = 1; public bool Back; public float Depth = Walkways.FullDepth, Floor = StationSpec.UsualFloor; public float[] Ground; }

        /// <summary>A hall with its part of the platforms, everything seen from it.</summary>
        public sealed partial class Section
        {
            public float At, Floor, Depth; public int Front; public bool Back; public float[] Ground; public Alignment Line; public Layout Plan; public float? From, To; public bool Stops = true; public StationSpec Spec;
            public Alignment Bent => Line.With(Plan);
            public bool Gate, House, Bare; public float Street, StreetBack, Bridge, Wall;
            /// <summary>A hall on the ground under the tracks.</summary>
            public bool Elevated => Floor < 0f && !Gate && !Bare;
            /// <summary>That or only platforms on columns.</summary>
            public bool High => Elevated || Bare;
        }

        /// <summary>One for each hall; that of the first is the first, the others are as they were given.</summary>
        public List<Section> Sections { get; private set; } = new List<Section>();
        /// <summary>Where one section ends and the next begins, from halfway along the station.</summary>
        public readonly float[] Cuts = Array.Empty<float>();

        /// <summary>A line "raised" after "gates" of the lower one of two crossing tracks: that track is elevated, and this is the ground at its columns, see StationSpec.Raised.</summary>
        public float[] Raised { get; private set; }
        /// <summary>A line "high end" before "hub" and "cross": the elevated tracks end at the end of the station, see StationSpec.HighEnd.</summary>
        public bool HighEnd { get; private set; }
        /// <summary>The tracks end at an end of it, and something stands there: all trains go back.</summary>
        public bool Ends => Sections.Exists(o => o.Spec.Ends);
        public Vector3[] Track { get; private set; }    // cubic Bezier curves, four points each, in map coordinates
        public string Name { get; private set; }
        public Alignment Line { get; private set; }

        public StationShape(string template, IReadOnlyList<Vector3> track, int front = 0, bool back = false, float floor = StationSpec.UsualFloor, Layout plan = null, float depth = Walkways.FullDepth, float[] ground = null, bool inside = false, float extra = 0f, float at = 0f, List<Hall> more = null, float[] cuts = null, float? head = null, int tower = 0, Mall mall = null, IReadOnlyList<Vector3[]> links = null, bool[] subway = null, Over over = null, (float Front, float Back)? halt = null, Dress dress = null, float bridge = 0f, Cut cut = null, (float Front, float Back)? gates = null, bool house = false, Hub hub = null, bool towerApart = false, bool shut = false, Cross.Record cross = null, float wall = 0f, Ahead ahead = null, Guest guest = null, float[] wells = null, float? rising = null, int toward = 0, int flanks = 0, IReadOnlyList<Vector3[]> passages = null, bool highEnd = false, float[] raised = null, bool[] unwired = null)
        {
#if CHECK_TOP
            if (StationSpec.UsualTop != 0.45f && guest == null && dress?.Classic == null) (dress ??= new Dress()).Top ??= StationSpec.UsualTop;
#endif
            if (!(extra >= 0f && extra <= StationSpec.MostExtra) || extra % StationSpec.Part != 0f) throw new ArgumentException("extra"); Extra = front == 0 ? 0f : extra;
            if (tower != 0 && (tower < ModernStation.LeastTower || tower > ModernStation.MostTower)) throw new ArgumentException("tower"); Links = front == 0 || links == null || links.Count == 0 ? null : links; if (Links != null) foreach (Vector3[] w in Links) { if (w.Length < 2 || w.Length > 200) throw new ArgumentException("link"); foreach (Vector3 q in w) if (!Finite(q.X) || !Finite(q.Y) || !Finite(q.Z)) throw new ArgumentException("link"); }
            Passages = front == 0 || passages == null || passages.Count == 0 ? null : passages; if (Passages != null) foreach (Vector3[] w in Passages) { if (w.Length < 2 || w.Length > 200) throw new ArgumentException("passage"); for (int i = 0; i < w.Length; i++) if (!Finite(w[i].X) || !Finite(w[i].Y) || !Finite(w[i].Z) || i > 0 && w[i].X == w[i - 1].X && w[i].Z == w[i - 1].Z) throw new ArgumentException("passage"); }
            // nothing stands on the classic hall, and its lot at the end of the tracks has no room for another building
            if (dress?.Classic != null) { if (head != null || floor < 0f) { tower = 0; mall = null; } else if (gates == null && halt == null && front != 0 && floor > 0f) { tower = 0; mall = null; extra = 0f; Extra = 0f; } }
            Tower = front == 0 ? 0 : tower; TowerApart = Tower > 0 && towerApart; Mall = front == 0 ? null : mall; if (Mall != null && head != null && mall.Deep != ModernStation.HeadLot) throw new ArgumentException("mall");
            if (!(depth >= Walkways.LeastDepth && depth <= Walkways.FullDepth)) throw new ArgumentException("depth");
            if (flanks < 0 || flanks > 2 || flanks != 0 && toward == 0) throw new ArgumentException("flanks"); Flanks = flanks;
            Depth = (back || flanks != 0) && front != 0 ? depth : Walkways.FullDepth;
            Plan = (plan ?? Layout.Double).Wide(0f); if (front != 0 && dress?.Classic != null && head == null && gates == null && halt == null && floor > 0f && over == null && guest == null)
            {
                float rise = GrandHall.RiseOf(cut, floor, cut?.Street ?? 0f, cut?.StreetBack ?? 0f, back); if (cut != null && !(dress.Classic.Along && GrandHall.CanLie(Plan, dress.Classic) && rise <= GrandHall.MostSteps + 0.4f)) throw new ArgumentException("a classic hall over this cutting"); Plan = GrandHall.Fit(Plan, dress.Classic, rise);
            }
            if (subway != null && Array.IndexOf(subway, true) >= 0) { if (subway.Length != Plan.Tracks.Length) throw new ArgumentException("subway"); if (front != 0) Subway = (bool[])subway.Clone(); }
            if (unwired != null && Array.IndexOf(unwired, true) >= 0)
            {
                if (unwired.Length != Plan.Tracks.Length) throw new ArgumentException("unwired"); var bare = (bool[])unwired.Clone(); if (Subway != null) for (int i = 0; i < bare.Length; i++) bare[i] &= !Subway[i]; if (front != 0 && guest == null && Array.IndexOf(bare, true) >= 0) Unwired = bare;
            }
            if (front < -1 || front > 1) throw new ArgumentException("front");
            if (floor < 0f ? !(floor <= -Viaduct.Least + 0.01f && floor >= -Viaduct.Most - 0.01f) || front == 0 : !(floor >= OldFloor && floor <= 20f)) throw new ArgumentException("floor");
            Floor = front == 0 ? OldFloor : floor; Front = front; Back = back && front != 0; Inside = inside && (Floor < 0f || more != null && more.Exists(o => o.Floor < 0f && !o.Bare)); if (!(wall >= 0f && wall <= DeepestWall) || wall > 0f && (front == 0 || Floor < 0f || cut != null || shut)) throw new ArgumentException("wall"); Wall = wall;
            if (over != null && (front == 0 || !Inside || tower != 0 || mall != null || more != null && more.Count > 0 || guest == null && (!over.Fits(Floor, Plan) || over.OnWalk(front) && !Over.Room(over.Reach(front), over.Walk(front), Plan) || back && over.OnWalk(-front) && !Over.Room(over.Reach(-front), over.Walk(-front), Plan)))) throw new ArgumentException("over"); Over = over;
            if (guest != null && (over == null || dress != null && dress.Any || extra != 0f || at != 0f || Plan.Spread != null || links != null && links.Count > 0 || hub != null || cross != null || guest.On(front).Count == 0 || back && guest.On(-front).Count == 0)) throw new ArgumentException("guest"); Guest = guest;
            if (rising != null && (front == 0 || !Inside || over != null || hub != null || cross != null || rising < 10f || rising > 40f)) throw new ArgumentException("rising"); RisingAt = rising;
            if (wells != null)
            {
                if (wells.Length == 0 || front == 0 || !Inside || over != null || hub != null || cross != null) throw new ArgumentException("wells"); foreach (float w in wells) if (!Well.Room(Extra, w)) throw new ArgumentException("wells");
                foreach (int g in new[] { -1, 1 }) if (Array.FindAll(wells, w => w * g > 0f).Length > 1) throw new ArgumentException("wells"); Wells = (float[])wells.Clone();
            }
            if (toward != 0)
            {
                if (toward != 1 && toward != -1 || front == 0 || back || !(floor < 0f) || !Inside || Extra < EndDoor.LeastExtra || over != null || hub != null || cross != null || tower != 0 || mall != null || head != null || guest != null || EndDoor.Middle(Plan, dress?.Posts, toward, Extra) == null) throw new ArgumentException("toward");
                if (more != null) foreach (Hall o in more) if (!o.Bare && (o.At - at) * toward > 0f && MathF.Abs(o.At - at) < EndDoor.LeastTo(Extra, o.Floor < 0f && !o.Gate, o.Gate)) throw new ArgumentException("toward"); Toward = toward;
            }
            if (halt != null)
            {
                float lowest = -ModernStation.GateLow(TopOf(dress, AllSubway)) - 0.01f, a = halt.Value.Front, c = back ? halt.Value.Back : a;
                if (front == 0 || !(floor > 0f) || extra != 0f || head != null || tower != 0 || mall != null || over != null || Links != null || more != null && more.Count > 0 || !(MathF.Min(a, c) >= lowest) || !(MathF.Max(a, c) <= ModernStation.GateUp(TopOf(dress, AllSubway)) + 0.01f) || !ModernStation.HaltFits(Plan, front, back, bridge != 0f)) throw new ArgumentException("halt"); Halt = (a, c); Bridge = bridge;
            }
            if (gates != null)
            {
                float lowest = -ModernStation.GateLow(TopOf(dress, AllSubway)) - 0.01f, a = gates.Value.Front, c = back ? gates.Value.Back : a;
                if (front == 0 || halt != null || !(floor > 0f) || head != null || tower != 0 || mall != null || over != null || Links != null || cut != null || !(MathF.Min(a, c) >= lowest) || !(MathF.Max(a, c) <= ModernStation.GateUp(TopOf(dress, AllSubway)) + 0.01f) || !shut && ((front > 0 || back) && !Plan.RightSide || (front < 0 || back) && !Plan.LeftSide)) throw new ArgumentException("gates"); Gates = (a, c); Bridge = bridge;
            }
            if (house && !GateLot) throw new ArgumentException("house"); House = house; if (shut && (Gates == null || house || back || more != null && more.Count > 0 || links != null && links.Count > 0)) throw new ArgumentException("shut"); Shut = shut; if (cross != null) Plan = Plan.After(cross.Lower.Plan.Tracks.Length + Plan.Tracks.Length > 8 ? 0 : cross.Lower.Plan.Tracks.Length);
            if (dress != null && dress.Any && front != 0)
            {
                if (dress.Top != null && dress.Classic != null) throw new ArgumentException("dress");
                if (dress.Roof && (halt != null || tower != 0 && floor < 0f || dress.Classic == null && ModernStation.RoofWidth(Plan) > ModernStation.WidestRoof)) throw new ArgumentException("dress"); if (dress.Shops && (!(Floor < 0f) && (more == null || !more.Exists(o => o.Floor < 0f)) || over != null) || dress.Posts != null && raised == null && (!(Floor < 0f) && (more == null || !more.Exists(o => o.Floor < 0f)) || over != null)) throw new ArgumentException("dress"); Dress = dress;
            }
            if (cut != null && (front == 0 || !(floor > 0f) || head != null || halt != null || over != null || links != null && links.Count > 0 || dress != null && dress.Roof || more != null && more.Exists(o => o.Gate || o.Floor < 0f))) throw new ArgumentException("cut");
            int gap = template.IndexOf(' '); if (gap > 0) { LookVersion = int.Parse(template.Substring(gap + 1), NumberStyles.None, CultureInfo.InvariantCulture); if (LookVersion < 1) throw new ArgumentException("template"); template = template.Substring(0, gap); }
            Template = template; Track = new Vector3[track.Count];
            for (int i = 0; i < Track.Length; i++) Track[i] = track[i];
            foreach (Vector3 p in Track) if (!Finite(p.X) || !Finite(p.Y) || !Finite(p.Z)) throw new InvalidDataException("the track has a point that is not a number");
            At = at; Head = head; Line = new Alignment(Track); if (cut != null && cut.Right.Length != Cut.Count(Line.Length)) throw new ArgumentException("bank"); Cut = cut;
            if (head != null && (!(floor > 0f) || front == 0 || back || extra != 0f || !(head >= -ModernStation.HeadDown - 0.01f && head <= ModernStation.GateUp(TopOf(dress, AllSubway)) + 0.01f) || MathF.Abs(Line.Length / 2f - at - ModernStation.HeadAt) > 0.1f)) throw new ArgumentException("head");
            if (at != 0f)
            {
                if (!(MathF.Abs(at) <= Line.Length / 2f - (floor < 0f ? Viaduct.End(Extra) + 2.9f : 10f + Extra))) throw new ArgumentException("at");
                Line = new Alignment(Track, Line.Length / 2f + at);
            }
            if (bridge != 0f && !GateLot) throw new ArgumentException("bridge");
            if (Plan.Spread != null && Plan.Spread.Mid != -at) throw new ArgumentException("the layout is seen from another place than the hall");
            if (Dress != null && Dress.Stop != 0f && (guest != null || cross != null || MathF.Abs(Dress.Stop) > Line.Length / 2f - LeastFromStop)) throw new ArgumentException("stops");
            if (house || more != null && more.Exists(o => o.House)) Ahead = ahead;
            int others = more == null || front == 0 ? 0 : more.Count; if (others != (cuts?.Length ?? 0)) throw new ArgumentException("cuts"); if (others > 0) Cuts = (float[])cuts.Clone();
            Sections.Add(new Section { At = At, Floor = Floor, Depth = Depth, Front = Front, Back = Back, Line = Line, Plan = Plan, Gate = GateLot, House = House, Bridge = Bridge, Wall = Wall, Street = Halt?.Front ?? Gates?.Front ?? cut?.Street ?? 0f, StreetBack = Halt?.Back ?? Gates?.Back ?? cut?.StreetBack ?? 0f });
            for (int i = 0; i < others; i++)
            {
                Hall o = more[i]; if (o.Front != 1 && o.Front != -1 || !(o.Depth >= Walkways.LeastDepth && o.Depth <= Walkways.FullDepth) || !(MathF.Abs(o.At) < Line.Length / 2f)) throw new ArgumentException("hall");
                if (o.Floor < 0f ? !(o.Floor <= -Viaduct.Least + 0.01f && o.Floor >= -Viaduct.Most - 0.01f) : !(o.Floor >= OldFloor && o.Floor <= 20f)) throw new ArgumentException("floor of a hall");
                if (o.Bare && (o.Gate || o.Floor != -Viaduct.Least || head != null || over != null) || !(o.Wall >= 0f && o.Wall <= DeepestWall) || o.Wall > 0f && (o.Floor < 0f || cut != null)) throw new ArgumentException("bare");
                if (o.Gate && (!(o.Floor > 0f) || !(MathF.Min(o.Street, o.StreetBack) >= -ModernStation.GateLow(TopOf(dress, AllSubway)) - 0.01f) || !(MathF.Max(o.Street, o.StreetBack) <= ModernStation.GateUp(TopOf(dress, AllSubway)) + 0.01f) || (o.Front > 0 || o.Back) && !Plan.RightSide || (o.Front < 0 || o.Back) && !Plan.LeftSide)) throw new ArgumentException("gate"); if (!o.Gate && (o.House || o.Bridge != 0f)) throw new ArgumentException("house");
                Sections.Add(new Section { Bare = o.Bare, Wall = o.Wall, Gate = o.Gate, House = o.House, Bridge = o.Bridge, Street = o.Street, StreetBack = o.StreetBack, At = o.At, Floor = o.Floor, Depth = o.Back || o.Gate ? o.Depth : Walkways.FullDepth, Front = o.Front, Back = o.Back, Line = new Alignment(Track, new Alignment(Track).Length / 2f + o.At), Plan = Fitted(Plan.Wide(0f).Moved(o.At - At, Extra, false) ?? throw new ArgumentException("hall"), o) });
            }
            Layout Fitted(Layout p, Hall o) => Dress?.Classic != null && !o.Gate && !o.Bare && o.Floor > 0f ? GrandHall.Fit(p, Dress.Classic, GrandHall.RiseOf(Cut, o.Floor, o.Street, o.StreetBack, o.Back)) : p;
            if (others > 0)
            {
                var along = new List<Section>(Sections); along.Sort((a, b) => a.At.CompareTo(b.At));
                float stop = Dress?.Stop ?? 0f; for (int i = 0; i <= others; i++) along[i].Stops = (i == 0 || Cuts[i - 1] <= stop) && (i == others || Cuts[i] > stop);
                for (int i = 0; i < others; i++)
                {
                    if (!(Cuts[i] > along[i].At + 5f && Cuts[i] < along[i + 1].At - 5f)) throw new ArgumentException("cuts"); along[i].To = Cuts[i] - along[i].At; along[i + 1].From = Cuts[i] - along[i + 1].At;
                }
            }
            for (int i = 0; i < Sections.Count; i++)
            {
                Section o = Sections[i]; bool ends = highEnd && o.To == null; if (ends && (!o.High || !ModernStation.HighEndFits(o.Plan) || Over != null || Guest != null || toward == 1)) throw new ArgumentException("the end of the tracks"); HighEnd |= ends; o.Spec = new StationSpec { HighEnd = ends, Length = o.Line.Length, Track = o.Line, Floor = o.Floor, Plan = o.Plan, Look = Recipe.Get(Template), Inside = inside && o.Elevated, Wells = o.Elevated ? Wells : null, RisingAt = o.Elevated ? RisingAt : null, Extra = Extra, Front = Front == 0 ? 1 : o.Front, Back = Front == 0 || o.Back, Toward = i == 0 ? Toward : 0, Flanks = i == 0 ? Flanks : 0, From = o.From, To = o.To, Stops = o.Stops, Gate = o.Gate, Bare = o.Bare, Down = o.Wall, Street = i == 0 && head != null ? head.Value : o.Street, StreetBack = o.StreetBack, Head = i == 0 && head != null, Tower = i == 0 ? Tower : 0, TowerApart = i == 0 && TowerApart, Mall = i == 0 ? Mall : null, Links = i == 0 ? Links : null, Hub = i == 0 ? hub : null, Over = i == 0 ? Over : null, Guest = i == 0 ? Guest : null, Halt = i == 0 && Halt != null, Lot = i == 0 && GateLot, Shut = i == 0 && Shut, House = o.House, Ahead = o.House ? Ahead : null, Bridge = o.Bridge, Cut = Cut?.From(o.At, i), Dress = Dress ?? StationSpec.Plain, FirstBay = i * 1000, Subway = Subway, Unwired = Unwired, PlatformTop = TopOf(Dress, AllSubway) };
                if (i > 0) o.Ground = Rounded(o, more[i - 1].Ground);
            }
            // a footbridge has its stairs and itself on the platforms of its own section, and every platform is reached from somewhere
            foreach (Section o in Sections) if (o.Bridge != 0f && (!(MathF.Abs(o.Bridge) >= ModernStation.BridgeAt(o.Spec.PlatformTop, o.Spec.Halt) - 0.01f) || !(MathF.Abs(o.Bridge) + ModernStation.BridgeHalf + 1.5f <= (o.Bridge > 0f ? o.Spec.Z1 : -o.Spec.Z0)) || !ModernStation.BridgeFits(Plan, o.Front, o.Back))) throw new ArgumentException("bridge");
            if (Gates != null && !Shut) for (int i = 0; i < Plan.Platforms.Length; i++) { Layout.Platform p = Plan.Platforms[i]; if (!Sections.Exists(o => !o.Gate && !o.Bare || o.Bridge != 0f || !p.Island && ((p.Left >= 0 ? 1 : -1) == o.Front || o.Back))) throw new ArgumentException("a platform without a way in"); }
            if (Cut != null) foreach (Section o in Sections) if (!(o.Spec.Floor - o.Spec.Foot(o.Front) > 0.02f) || o.Back && !(o.Spec.Floor - o.Spec.Foot(-o.Front) > 0.02f) || !(MathF.Max(o.Street, o.StreetBack) <= Cut.Deepest) || !(MathF.Min(o.Street, o.StreetBack) >= -3f)) throw new ArgumentException("the hall of a cutting");
            if (Cut != null && (Cut.Doors & ~DoorsThatFit()) != 0) throw new ArgumentException("doors");
            if (Elevated)
            {
                int rows = Viaduct.Rows(Sections[0].Spec).Length; if (ground != null && ground.Length != rows) throw new ArgumentException("ground"); Ground = new float[rows];
                for (int i = 0; i < rows; i++) { float y = Stand(Sections[0].Spec, i, ground == null ? over?.Street ?? floor : ground[i]); if (float.IsInfinity(y) || MathF.Abs(y) > 500f) throw new ArgumentException("ground"); Ground[i] = MathF.Round(y * 10f) / 10f; }
                Sections[0].Ground = Sections[0].Spec.Ground = Ground;
            }
            else if (ground != null) throw new ArgumentException("ground");
            if (raised != null)
            {
                if (!Shut || Head != null || Bridge != 0f || cut != null || cross != null || Sections.Count != 1 || !(MathF.Max(Gates.Value.Front, Gates.Value.Back) <= 0f) || Dress != null && Dress.Roof) throw new ArgumentException("raised"); Spec.Raised = true;
                int rows = Viaduct.Rows(Spec).Length; if (raised.Length != rows) throw new ArgumentException("raised"); Raised = new float[rows]; for (int i = 0; i < rows; i++) { float y = Stand(Spec, i, raised[i]); if (float.IsInfinity(y) || MathF.Abs(y) > 500f) throw new ArgumentException("raised"); Raised[i] = MathF.Round(y * 10f) / 10f; } Spec.Ground = Raised;
            }
            if (hub != null)
            {
                if (!Elevated || !Inside || front == 0 || over != null || tower != 0 || Dress != null && Dress.Roof || Links == null || !(hub.From >= Spec.Z0 && hub.To <= Spec.Z1) || Sections.Exists(o => o != Sections[0] && o.At - At > hub.From - 14f && o.At - At < hub.To + 14f)) throw new ArgumentException("hub"); Hub = hub;
            }
            if (cross != null) { if (hub != null) throw new ArgumentException("cross"); if (cross.Rear is float skew) Spec.Skew = skew; Cross = new Cross(this, cross); Spec.Cross = Cross; if (Cross.Middle != null) Spec.MidFloor = Cross.Middle.Asked; Cross.Lower.Spec.Under = Cross; }
            ulong h = 14695981039346656037UL;   // FNV-1a
            foreach (byte b in Encoding.UTF8.GetBytes(ToText())) h = unchecked((h ^ b) * 1099511628211UL);
            Name = Prefix + h.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>The line with everything beside it moved along with its track: for places of the station. Line itself is for looking at what is there.</summary>
        public Alignment Bent => Line.With(Plan);

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Takes a height and a footing apart, see Footings; the second one is kept with the section.</summary>
        static float Stand(StationSpec spec, int row, float mixed)
        {
            float y = StationSpec.Apart(mixed, out Footings f); if (f != Footings.None) { int rows = Viaduct.Rows(spec).Length; (spec.Footing ??= new Footings[rows])[row] = f; } return y;
        }
        /// <summary>A row in a record: the ground, with a letter for each of its footings; "-" where no column stands.</summary>
        static string Standing(StationSpec spec, int row, float y) { if (float.IsNaN(y)) return "-"; string t = N(y); Footings f = spec.FootingOf(row); if ((f & Footings.Legs) != 0) t += "l"; if ((f & Footings.Flat) != 0) t += "f"; if ((f & Footings.Wide) != 0) t += "w"; return t; }
        static float Standing(string t)
        {
            if (t == "-") return float.NaN; var f = Footings.None; while (t.Length > 1 && t[t.Length - 1] is char c && (c == 'l' || c == 'f' || c == 'w')) { f |= c == 'l' ? Footings.Legs : c == 'f' ? Footings.Flat : Footings.Wide; t = t.Substring(0, t.Length - 1); } return StationSpec.With(F(t), f);
        }

        /// <summary>The ground at the rows of columns of a further section.</summary>
        static float[] Rounded(Section s, float[] ground)
        {
            if (!s.High) return ground == null ? null : throw new ArgumentException("ground"); int rows = Viaduct.Rows(s.Spec).Length; if (ground != null && ground.Length != rows) throw new ArgumentException("ground"); var r = new float[rows];
            for (int i = 0; i < rows; i++) { float y = Stand(s.Spec, i, ground == null ? s.Floor : ground[i]); if (float.IsInfinity(y) || MathF.Abs(y) > 500f) throw new ArgumentException("ground"); r[i] = MathF.Round(y * 10f) / 10f; }
            s.Spec.Ground = r; return r;
        }

        /// <summary>From where trains stop to either end of the platforms.</summary>
        public const float LeastFromStop = 20f;

        public bool Works => Front != 0;
        /// <summary>A part of the station is on elevated tracks.</summary>
        public bool AnyElevated => Raised != null || Sections.Exists(s => s.High);

        public StationSpec Spec => Sections[0].Spec;

        /// <summary>Can be said in a record of the older versions.</summary>
        bool Ordinary => !Elevated && Wall == 0f && Plan.Classic && Template == Recipe.Usual && Depth == Walkways.FullDepth && Extra == 0f && At == 0f && Tower == 0 && Mall == null && Links == null && Passages == null && Subway == null && Unwired == null && !GateLot && Dress == null && Cut == null && Sections.Count == 1;

        public string ToText()
        {
            var s = new StringBuilder(); bool four = Works && !Ordinary, five = four && Plan.Spread != null; s.Append(!Works ? Header1 : Elevated ? Header6 : five ? Header5 : four ? Header4 : Floor == OldFloor ? Header2 : Header3).Append('\n').Append("template ").Append(Template).Append(LookVersion > 0 ? " " + LookVersion.ToString(CultureInfo.InvariantCulture) : "").Append('\n');
            if (Works) s.Append("front ").Append(Front > 0 ? "right" : "left").Append('\n').Append("back ").Append(!Back ? "no" : Depth == Walkways.FullDepth ? "yes" : N(Depth)).Append('\n');
            if (Works && (four || Floor != OldFloor)) s.Append("floor ").Append(N(Floor)).Append(Head != null ? " head " + N(Head.Value) : "").Append(Inside ? " inside" : "").Append(Extra > 0f ? " long " + N(Extra) : "").Append(Mall != null ? " mall " + Mall.Storeys.ToString(CultureInfo.InvariantCulture) + (Mall.Side > 0 ? " right " : " left ") + Mall.Deep.ToString(CultureInfo.InvariantCulture) + (Mall.Left ? " lefthand" : "") + (Mall.ReachLow + Mall.ReachHigh + Mall.ReachWay > 0f ? " reach " + N(Mall.ReachLow) + " " + N(Mall.ReachHigh) + " " + N(Mall.ReachWay) : "") + (Mall.Apart ? " shop" : "") : "").Append(Tower > 0 ? " tower " + Tower.ToString(CultureInfo.InvariantCulture) + (TowerApart ? " shop" : "") : "").Append(At != 0f ? " at " + N(At) : "").Append('\n');
            if (four)
            {
                s.Append("tracks"); foreach (float x in Plan.Tracks) s.Append(' ').Append(N(x));
                s.Append('\n').Append("outside ").Append(Plan.LeftSide ? Plan.RightSide ? "both" : "left" : Plan.RightSide ? "right" : "none"); if (Plan.Room > 0f) s.Append(" room ").Append(N(Plan.Room)); s.Append('\n');
                if (five) foreach (float[] o in Plan.Spread.Off) { s.Append("stray"); foreach (float v in o) s.Append(' ').Append(N(v)); s.Append('\n'); }
                if (Elevated) { s.Append("ground"); for (int i = 0; i < Ground.Length; i++) s.Append(' ').Append(Standing(Sections[0].Spec, i, Ground[i])); s.Append('\n'); }
                for (int i = 1; i < Sections.Count; i++)
                {
                    Section o = Sections[i]; if (o.Bare) s.Append("bare at ").Append(N(o.At)).Append('\n'); else { s.Append(o.Gate ? "gate at " : "hall at ").Append(N(o.At)).Append(" front ").Append(o.Front > 0 ? "right" : "left").Append(" back ").Append(!o.Back ? "no" : N(o.Depth)).Append(o.Gate ? " street " : " floor ").Append(N(o.Gate ? o.Street : o.Floor)); if (o.Gate) s.Append(' ').Append(N(o.StreetBack)).Append(" deep ").Append(N(o.Depth)); else if (Cut != null) s.Append(" street ").Append(N(o.Street)).Append(' ').Append(N(o.StreetBack)); s.Append('\n'); }
                    if (o.High) { s.Append("ground"); for (int k = 0; k < o.Ground.Length; k++) s.Append(' ').Append(Standing(o.Spec, k, o.Ground[k])); s.Append('\n'); }
                }
                if (Cuts.Length > 0) { s.Append("cuts"); foreach (float v in Cuts) s.Append(' ').Append(N(v)); s.Append('\n'); }
                if (Dress != null) s.Append("dress ").Append(Dress.ToText()).Append('\n');
                if (Halt != null) { s.Append("halt ").Append(N(Halt.Value.Front)).Append(' ').Append(N(Halt.Value.Back)); if (Bridge != 0f) s.Append(' ').Append(N(Bridge)); s.Append('\n'); }
                if (Gates != null) s.Append("gates ").Append(N(Gates.Value.Front)).Append(' ').Append(N(Gates.Value.Back)).Append(Shut ? " shut" : "").Append('\n');
                if (Raised != null) { s.Append("raised"); for (int i = 0; i < Raised.Length; i++) s.Append(' ').Append(Standing(Spec, i, Raised[i])); s.Append('\n'); }
                if (Sections.Exists(o => o.House)) { s.Append("house"); for (int i = 0; i < Sections.Count; i++) if (Sections[i].House) s.Append(' ').Append(i.ToString(CultureInfo.InvariantCulture)); s.Append('\n'); if (Ahead != null) s.Append("ahead ").Append(Ahead.ToText()).Append('\n'); }
                if (Sections.Exists(o => o.Bridge != 0f && !o.Spec.Halt)) { s.Append("bridges"); for (int i = 0; i < Sections.Count; i++) if (Sections[i].Bridge != 0f && !Sections[i].Spec.Halt) s.Append(' ').Append(i.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(N(Sections[i].Bridge)); s.Append('\n'); }
                if (Sections.Exists(o => o.Wall > 0f)) { s.Append("walls"); for (int i = 0; i < Sections.Count; i++) if (Sections[i].Wall > 0f) s.Append(' ').Append(i.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(N(Sections[i].Wall)); s.Append('\n'); }
                if (Wells != null) { s.Append("wells"); foreach (float v in Wells) s.Append(' ').Append(N(v)); s.Append('\n'); }
                if (RisingAt != null) s.Append("rising ").Append(N(RisingAt.Value)).Append('\n');
                if (Toward != 0) { s.Append(Toward > 0 ? "toward end" : "toward start"); if (Flanks != 0) s.Append(" sides ").Append(Flanks).Append(' ').Append(N(Depth)); s.Append('\n'); }
                if (Over != null) s.Append("over ").Append(N(Over.Street)).Append(' ').Append(N(Over.Right)).Append(' ').Append(N(Over.Left)).Append(Over.WalkRight > 0f || Over.WalkLeft > 0f ? " walk " + N(Over.WalkRight) + " " + N(Over.WalkLeft) : "").Append('\n');
                if (Guest != null) foreach (string line in Guest.ToLines()) s.Append(line).Append('\n');
                if (Subway != null) { s.Append("subway"); for (int i = 0; i < Subway.Length; i++) if (Subway[i]) s.Append(' ').Append(i.ToString(CultureInfo.InvariantCulture)); s.Append('\n'); }
                if (Unwired != null) { s.Append("unwired"); for (int i = 0; i < Unwired.Length; i++) if (Unwired[i]) s.Append(' ').Append(i.ToString(CultureInfo.InvariantCulture)); s.Append('\n'); }
                if (Cut != null)
                {
                    s.Append("cut ").Append(N(Cut.Street)).Append(' ').Append(N(Cut.StreetBack)).Append(Cut.Near != 0 || Cut.Far != 0 ? " open " + Cut.Near.ToString(CultureInfo.InvariantCulture) + " " + Cut.Far.ToString(CultureInfo.InvariantCulture) : "").Append(Cut.Doors != 0 ? " doors " + Cut.Doors.ToString(CultureInfo.InvariantCulture) : "").Append('\n');
                    foreach (float[] bank in new[] { Cut.Right, Cut.Left }) { s.Append(bank == Cut.Right ? "bank right" : "bank left"); foreach (float v in bank) s.Append(' ').Append(N(v)); s.Append('\n'); }
                }
                if (Links != null) foreach (Vector3[] w in Links) { s.Append("link"); foreach (Vector3 q in w) s.Append(' ').Append(N(q.X)).Append(' ').Append(N(q.Y)).Append(' ').Append(N(q.Z)); s.Append('\n'); }
                if (Passages != null) foreach (Vector3[] w in Passages) { s.Append("passage"); foreach (Vector3 q in w) s.Append(' ').Append(N(q.X)).Append(' ').Append(N(q.Y)).Append(' ').Append(N(q.Z)); s.Append('\n'); }
                if (HighEnd) s.Append("high end\n");
                if (Hub != null) s.Append("hub ").Append(Hub.ToText()).Append('\n');
                if (Cross != null) foreach (string line in Cross.ToLines()) s.Append(line).Append('\n');
            }
            foreach (Vector3 p in Track) s.Append(N(p.X)).Append(' ').Append(N(p.Y)).Append(' ').Append(N(p.Z)).Append('\n');
            return s.ToString();
        }

        static string N(float v) => (v == 0f ? 0f : v).ToString("G9", CultureInfo.InvariantCulture);

        /// <summary>The station that a city knows by this name. The name is a sum over the text, but the same number may be written differently one day.</summary>
        public static StationShape Read(string name, string text)
        {
            if (!name.StartsWith(Prefix, StringComparison.Ordinal) || name.Length != Prefix.Length + 16) throw new InvalidDataException("this is not the name of a station"); StationShape s = Parse(text); s.Name = name; return s;
        }

        public static StationShape Parse(string text)
        {
            string[] lines = text.Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 6 || (lines[0] != Header1 && lines[0] != Header2 && lines[0] != Header3 && lines[0] != Header4 && lines[0] != Header5 && lines[0] != Header6) || !lines[1].StartsWith("template ", StringComparison.Ordinal)) throw new InvalidDataException("not a station shape");
            float[] raised = null; bool shut = false, highEnd = false; int toward = 0, flanks = 0; float[] wells = null; float? rising = null; Cross.Record cross = null; Ahead ahead = null; Guest guest = null; float[] streets = null; int doors = 0; ulong dugNear = 0, dugFar = 0; float[][] banks = null; Dress dress = null; float bridge = 0f, wall = 0f; int first = 2, front = 0; bool back = false; float floor = OldFloor, depth = Walkways.FullDepth; Layout plan = null; float[] places = null; float[][] stray = null; float[] ground = null; float room = 0f, extra = 0f, at = 0f; List<Hall> more = null; float[] cuts = null; float? head = null; int tower = 0; bool towerApart = false; Mall mall = null; List<Vector3[]> links = null, passages = null; bool[] subway = null, unwired = null; Over over = null; (float, float)? halt = null, gates = null; Hub hub = null; bool house = false, inside = false, six = lines[0] == Header6, left = false, right = false;
            if (lines[0] != Header1)
            {
                first = 4;
                front = lines[2] == "front right" ? 1 : lines[2] == "front left" ? -1 : throw new InvalidDataException("line 3");
                back = lines[3] == "back yes";
                if (!back && lines[3] != "back no")
                {
                    if ((lines[0] != Header4 && lines[0] != Header5 && lines[0] != Header6) || !lines[3].StartsWith("back ", StringComparison.Ordinal)) throw new InvalidDataException("line 4");
                    back = true; depth = F(lines[3].Substring(5)); if (!(depth >= Walkways.LeastDepth && depth < Walkways.FullDepth)) throw new InvalidDataException("line 4");
                }
                if (lines[0] != Header2)
                {
                    first = 5; if (!lines[4].StartsWith("floor ", StringComparison.Ordinal)) throw new InvalidDataException("line 5");
                    string f = lines[4].Substring(6); int d = lines[0] == Header3 ? -1 : f.IndexOf(" at ", StringComparison.Ordinal); if (d > 0) { at = F(f.Substring(d + 4)); f = f.Substring(0, d); } int u = lines[0] == Header3 ? -1 : f.IndexOf(" tower ", StringComparison.Ordinal); if (u > 0) { string many = f.Substring(u + 7); if (towerApart = many.EndsWith(" shop", StringComparison.Ordinal)) many = many.Substring(0, many.Length - 5); tower = int.Parse(many, NumberStyles.None, CultureInfo.InvariantCulture); f = f.Substring(0, u); } u = lines[0] == Header3 ? -1 : f.IndexOf(" mall ", StringComparison.Ordinal); if (u > 0) { string[] w = f.Substring(u + 6).Split(' '); bool apart = w[w.Length - 1] == "shop"; if (apart) Array.Resize(ref w, w.Length - 1); int said = w.Length > 3 && w[3] == "lefthand" ? 4 : 3; bool reach = w.Length == said + 4 && w[said] == "reach"; if (w.Length != said && !reach || w[1] != "right" && w[1] != "left") throw new InvalidDataException("line 5"); mall = new Mall(int.Parse(w[0], NumberStyles.None, CultureInfo.InvariantCulture), w[1] == "right" ? 1 : -1, int.Parse(w[2], NumberStyles.None, CultureInfo.InvariantCulture), said == 4, reach ? F(w[said + 1]) : 0f, reach ? F(w[said + 2]) : 0f, reach ? F(w[said + 3]) : 0f, apart); f = f.Substring(0, u); } int l = lines[0] == Header3 ? -1 : f.IndexOf(" long ", StringComparison.Ordinal); if (l > 0) { extra = F(f.Substring(l + 6)); f = f.Substring(0, l); }
                    inside = lines[0] != Header3 && f.EndsWith(" inside", StringComparison.Ordinal); if (inside) f = f.Substring(0, f.Length - 7);
                    int m = lines[0] == Header3 ? -1 : f.IndexOf(" head ", StringComparison.Ordinal); if (m > 0) { head = F(f.Substring(m + 6)); f = f.Substring(0, m); }
                    floor = F(f); if (six ? !(floor < 0f) : !(floor >= OldFloor && floor <= 20f)) throw new InvalidDataException("line 5");
                }
                if (lines[0] == Header4 || lines[0] == Header5 || six)
                {
                    if (lines.Length < 11 || !lines[5].StartsWith("tracks ", StringComparison.Ordinal) || !lines[6].StartsWith("outside ", StringComparison.Ordinal)) throw new InvalidDataException("line 6");
                    first = 7; string o = lines[6].Substring(8); int r = o.IndexOf(" room ", StringComparison.Ordinal); if (r > 0) { room = F(o.Substring(r + 6)); o = o.Substring(0, r); } if (o != "both" && o != "left" && o != "right" && o != "none") throw new InvalidDataException("line 7");
                    places = Array.ConvertAll(lines[5].Substring(7).Split(' '), F); left = o == "both" || o == "left"; right = o == "both" || o == "right";
                    if (lines[0] == Header5 || six && lines[first].StartsWith("stray ", StringComparison.Ordinal))
                    {
                        stray = new float[places.Length][];
                        for (int i = 0; i < places.Length; i++, first++) stray[i] = first < lines.Length && lines[first].StartsWith("stray ", StringComparison.Ordinal) ? Array.ConvertAll(lines[first].Substring(6).Split(' '), F) : throw new InvalidDataException("line " + (first + 1));
                    }
                    if (six) ground = first < lines.Length && lines[first].StartsWith("ground ", StringComparison.Ordinal) ? Array.ConvertAll(lines[first++].Substring(7).Split(' '), Standing) : throw new InvalidDataException("line " + (first + 1));
                    while (first < lines.Length && (lines[first].StartsWith("hall ", StringComparison.Ordinal) || lines[first].StartsWith("gate ", StringComparison.Ordinal) || lines[first].StartsWith("bare ", StringComparison.Ordinal)))
                    {
                        if (lines[first].StartsWith("bare at ", StringComparison.Ordinal))
                        {
                            var part = new Hall { Bare = true, Floor = -Viaduct.Least, At = F(lines[first++].Substring(8)) }; (more = more ?? new List<Hall>()).Add(part);
                            part.Ground = first < lines.Length && lines[first].StartsWith("ground ", StringComparison.Ordinal) ? Array.ConvertAll(lines[first++].Substring(7).Split(' '), Standing) : throw new InvalidDataException("line " + (first + 1)); continue;
                        }
                        string[] w = lines[first++].Split(' '); bool gate = w[0] == "gate"; if (w.Length != (gate ? 12 : 9) && !(!gate && w.Length == 12 && w[9] == "street") || w[1] != "at" || w[3] != "front" || w[5] != "back" || w[7] != (gate ? "street" : "floor") || w[4] != "right" && w[4] != "left") throw new InvalidDataException("line " + first);
                        var hall = new Hall { At = F(w[2]), Front = w[4] == "right" ? 1 : -1, Back = w[6] != "no" }; if (gate) { hall.Gate = true; hall.Street = F(w[8]); hall.StreetBack = F(w[9]); hall.Depth = F(w[11]); } else { hall.Floor = F(w[8]); if (w.Length == 12) { hall.Street = F(w[10]); hall.StreetBack = F(w[11]); } } if (hall.Back) hall.Depth = F(w[6]); (more = more ?? new List<Hall>()).Add(hall);
                        if (hall.Floor < 0f) hall.Ground = first < lines.Length && lines[first].StartsWith("ground ", StringComparison.Ordinal) ? Array.ConvertAll(lines[first++].Substring(7).Split(' '), Standing) : throw new InvalidDataException("line " + (first + 1));
                    }
                    if (more != null) cuts = first < lines.Length && lines[first].StartsWith("cuts ", StringComparison.Ordinal) ? Array.ConvertAll(lines[first++].Substring(5).Split(' '), F) : throw new InvalidDataException("line " + (first + 1));
                    if (first < lines.Length && lines[first].StartsWith("dress ", StringComparison.Ordinal)) dress = Dress.Parse(lines[first++].Substring(6));
                    if (first < lines.Length && lines[first].StartsWith("halt ", StringComparison.Ordinal)) { float[] v = Array.ConvertAll(lines[first++].Substring(5).Split(' '), F); if (v.Length != 2 && v.Length != 3) throw new InvalidDataException("line " + first); halt = (v[0], v[1]); if (v.Length == 3) bridge = v[2]; }
                    if (first < lines.Length && lines[first].StartsWith("gates ", StringComparison.Ordinal)) { string g = lines[first++].Substring(6); if (shut = g.EndsWith(" shut", StringComparison.Ordinal)) g = g.Substring(0, g.Length - 5); float[] v = Array.ConvertAll(g.Split(' '), F); if (v.Length != 2) throw new InvalidDataException("line " + first); gates = (v[0], v[1]); }
                    if (first < lines.Length && lines[first].StartsWith("raised ", StringComparison.Ordinal)) raised = Array.ConvertAll(lines[first++].Substring(7).Split(' '), Standing);
                    if (first < lines.Length && lines[first].StartsWith("house ", StringComparison.Ordinal)) foreach (string n in lines[first++].Substring(6).Split(' ')) { int i = int.Parse(n, NumberStyles.None, CultureInfo.InvariantCulture); if (i == 0) house = true; else more[i - 1].House = true; }
                    if (first < lines.Length && lines[first].StartsWith("ahead ", StringComparison.Ordinal)) ahead = Ahead.Parse(lines[first++].Substring(6));
                    if (first < lines.Length && lines[first].StartsWith("bridges ", StringComparison.Ordinal))
                    {
                        string[] w = lines[first++].Substring(8).Split(' '); if (w.Length % 2 != 0) throw new InvalidDataException("line " + first);
                        for (int k = 0; k < w.Length; k += 2) { int i = int.Parse(w[k], NumberStyles.None, CultureInfo.InvariantCulture); if (i == 0) bridge = F(w[k + 1]); else more[i - 1].Bridge = F(w[k + 1]); }
                    }
                    if (first < lines.Length && lines[first].StartsWith("walls ", StringComparison.Ordinal))
                    {
                        string[] w = lines[first++].Substring(6).Split(' '); if (w.Length % 2 != 0) throw new InvalidDataException("line " + first);
                        for (int k = 0; k < w.Length; k += 2) { int i = int.Parse(w[k], NumberStyles.None, CultureInfo.InvariantCulture); if (i == 0) wall = F(w[k + 1]); else more[i - 1].Wall = F(w[k + 1]); }
                    }
                    if (first < lines.Length && lines[first].StartsWith("wells ", StringComparison.Ordinal)) wells = Array.ConvertAll(lines[first++].Substring(6).Split(' '), F);
                    if (first < lines.Length && lines[first].StartsWith("rising ", StringComparison.Ordinal)) rising = F(lines[first++].Substring(7));
                    if (first < lines.Length && lines[first].StartsWith("toward ", StringComparison.Ordinal)) 
                    {
                        string[] w = lines[first++].Split(' '); toward = w[1] == "end" ? 1 : w[1] == "start" ? -1 : throw new InvalidDataException("line " + first); if (w.Length > 2) { if (w.Length != 5 || w[2] != "sides" || w[3] != "1" && w[3] != "2") throw new InvalidDataException("line " + first); flanks = w[3] == "1" ? 1 : 2; depth = F(w[4]); }
                    }
                    if (first < lines.Length && lines[first].StartsWith("over ", StringComparison.Ordinal)) { string[] w = lines[first++].Substring(5).Split(' '); if (w.Length != 3 && (w.Length != 6 || w[3] != "walk")) throw new InvalidDataException("line " + first); over = new Over(F(w[0]), F(w[1]), F(w[2]), w.Length > 3 ? F(w[4]) : 0f, w.Length > 3 ? F(w[5]) : 0f); }
                    if (over != null && first < lines.Length && lines[first].StartsWith("guest ", StringComparison.Ordinal)) guest = Guest.Parse(lines, ref first);
                    if (first < lines.Length && lines[first].StartsWith("subway ", StringComparison.Ordinal)) { subway = new bool[places.Length]; foreach (string n in lines[first++].Substring(7).Split(' ')) subway[int.Parse(n, NumberStyles.None, CultureInfo.InvariantCulture)] = true; }
                    if (first < lines.Length && lines[first].StartsWith("unwired ", StringComparison.Ordinal)) { unwired = new bool[places.Length]; foreach (string n in lines[first++].Substring(8).Split(' ')) unwired[int.Parse(n, NumberStyles.None, CultureInfo.InvariantCulture)] = true; }
                    if (first + 2 < lines.Length && lines[first].StartsWith("cut ", StringComparison.Ordinal))
                    {
                        string c = lines[first++].Substring(4); int door = c.IndexOf(" doors ", StringComparison.Ordinal); if (door > 0) { doors = int.Parse(c.Substring(door + 7), NumberStyles.None, CultureInfo.InvariantCulture); if (doors == 0) throw new InvalidDataException("line " + first); c = c.Substring(0, door); } int dug = c.IndexOf(" open ", StringComparison.Ordinal); if (dug > 0) { ulong[] w = Array.ConvertAll(c.Substring(dug + 6).Split(' '), v => ulong.Parse(v, NumberStyles.None, CultureInfo.InvariantCulture)); if (w.Length != 2 || w[0] == 0 && w[1] == 0) throw new InvalidDataException("line " + first); dugNear = w[0]; dugFar = w[1]; c = c.Substring(0, dug); } streets = Array.ConvertAll(c.Split(' '), F); if (streets.Length != 2 || !lines[first].StartsWith("bank right ", StringComparison.Ordinal) || !lines[first + 1].StartsWith("bank left ", StringComparison.Ordinal)) throw new InvalidDataException("line " + (first + 1));
                        banks = new[] { Array.ConvertAll(lines[first].Substring(11).Split(' '), F), Array.ConvertAll(lines[first + 1].Substring(10).Split(' '), F) }; first += 2;
                    }
                    List<Vector3[]> Lanes(string word)
                    {
                        List<Vector3[]> all = null;
                        for (; first < lines.Length && lines[first].StartsWith(word, StringComparison.Ordinal); first++)
                        {
                            float[] v = Array.ConvertAll(lines[first].Substring(word.Length).Split(' '), F); if (v.Length < 6 || v.Length % 3 != 0) throw new InvalidDataException("line " + (first + 1));
                            var w = new Vector3[v.Length / 3]; for (int i = 0; i < w.Length; i++) w[i] = new Vector3(v[3 * i], v[3 * i + 1], v[3 * i + 2]); (all = all ?? new List<Vector3[]>()).Add(w);
                        }
                        return all;
                    }
                    links = Lanes("link "); passages = Lanes("passage ");
                    if (first < lines.Length && lines[first] == "high end") { highEnd = true; first++; }
                    if (first < lines.Length && lines[first].StartsWith("hub ", StringComparison.Ordinal)) hub = Hub.Parse(lines[first++].Substring(4));
                    if (first < lines.Length && lines[first].StartsWith("cross ", StringComparison.Ordinal)) cross = Cross.Parse(lines, ref first);
                }
            }
            var p = new List<Vector3>();
            float far = 0f;
            for (int i = first; i < lines.Length; i++)
            {
                string[] f = lines[i].Split(' '); if (f.Length != 3) throw new InvalidDataException("line " + (i + 1));
                var q = new Vector3(F(f[0]), F(f[1]), F(f[2]));
                // a line is measured every 10 cm: a damaged record must not keep the game busy for ever
                if (!Finite(q.X) || !Finite(q.Y) || !Finite(q.Z) || q.Length() > 1e6f || p.Count > 0 && (far += Vector3.Distance(p[p.Count - 1], q)) > 10000f) throw new InvalidDataException("line " + (i + 1) + ": no track is there");
                p.Add(q);
            }
            if (places != null) plan = new Layout(places, left, right, stray == null ? null : new Spread(new Alignment(p).Length / 2f, stray, at == 0f ? 0f : -at), room);
            return new StationShape(lines[1].Substring(9), p, front, back, floor, plan, depth, ground, inside, extra, at, more, cuts, head, tower, mall, links, subway, over, halt, dress, bridge, banks == null ? null : new Cut(streets[0], streets[1], banks[0], banks[1], new Alignment(p).Length, doors, dugNear, dugFar), gates, house, hub, towerApart, shut, cross, wall, ahead, guest, wells, rising, toward, flanks, passages, highEnd, raised, unwired);
        }

        static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        public Vector3 FromMap(Vector3 p)
        {
            p -= Line.Origin; float c = MathF.Cos(Line.Heading), s = MathF.Sin(Line.Heading); return new Vector3(p.X * c - p.Z * s, p.Y, p.X * s + p.Z * c);
        }

        /// <summary>From the station's own coordinates to the map's.</summary>
        public static Vector3 ToMap(Alignment line, Vector3 p)
        {
            float c = MathF.Cos(line.Heading), s = MathF.Sin(line.Heading);
            return line.Origin + new Vector3(p.X * c + p.Z * s, p.Y, -p.X * s + p.Z * c);
        }

        /// <summary>A line at a sideways distance from the track, as Bezier curves in map coordinates (four points each).</summary>
        public static List<Vector3> Beside(Alignment line, float x, float from, float to, float piece = 10f) => Beside(line, _ => x, from, to, piece);

        /// <summary>The same with a distance that changes along the track.</summary>
        public static List<Vector3> Beside(Alignment line, Func<float, float> x, float from, float to, float piece = 10f)
        {
            var r = new List<Vector3>(); int n = Math.Max(1, (int)MathF.Ceiling((to - from) / piece)); float h = (to - from) / n;
            Vector3 At(float z) => ToMap(line, line.Map(new Vector3(x(z), 0f, z)));
            Vector3 Way(float z) => (At(MathF.Min(z + 0.25f, to)) - At(MathF.Max(z - 0.25f, from))) / (MathF.Min(z + 0.25f, to) - MathF.Max(z - 0.25f, from));
            for (int i = 0; i < n; i++) { float a = from + h * i, b = a + h; Vector3 p = At(a), q = At(b); r.Add(p); r.Add(p + Way(a) * (h / 3f)); r.Add(q - Way(b) * (h / 3f)); r.Add(q); }
            return r;
        }
    }
}
