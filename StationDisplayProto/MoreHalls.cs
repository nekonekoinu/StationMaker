using System;
using System.Collections.Generic;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Further halls of the same station, each with exits of its own: every click on the station's tracks after the first hall adds one.
    /// Where the tracks are high they stand on the ground below, where they are near the ground over the tracks. The game levels
    /// the ground for the first hall only, so the others need ground that is nearly level already.
    /// </summary>
    public partial class StationToolSystem
    {
        private const int MostMore = 2;
        private const float UnevenMore = 0.8f;      // nobody levels it

        private readonly List<(float3 At, float Key, Aim Side)> m_More = new List<(float3 At, float Key, Aim Side)>();     // chosen by clicks, after the first hall
        private float m_Trying = float.NaN; private float3 m_TryingAt;      // the place at the cursor
        private Spot[] m_MoreSpots = Array.Empty<Spot>();                   // as m_Spots, for the next hall
        private (Entity, float, Entity, float, int, string) m_MoreFor;
        private int m_MoreLookedAt;

        /// <summary>For the panel: how many halls are chosen besides the first.</summary>
        public int MoreHalls => m_More.Count;

        private string MoreKey { get { string r = float.IsNaN(m_Trying) ? "" : "+" + m_Trying + "s" + m_TryingAim.Sign; foreach (var (_, k, s) in m_More) r += "," + k + "s" + s.Sign; return r; } }

        /// <summary>A hall over the tracks, on the ground under them, only gates at the back of the platforms, a station house there, or a hall at the end of the tracks.</summary>
        private enum Kind { Over, Under, Gate, House, Head }

        /// <summary>A way in; Bridge: on which side of it a footbridge is, 0 = there is none.</summary>
        private struct Place
        {
            public float At; public Kind Kind; public int Bridge;
            public Place(float at, Kind kind, int bridge = 0) { At = at; Kind = kind; Bridge = bridge; }
            /// <summary>Beside the tracks, at the back of a platform.</summary>
            public bool Beside => Kind == Kind.Gate || Kind == Kind.House;
        }

        private sealed class Other { public float Wall; /* the one that was clicked */ public int Side; public Place Place; public StationShape.Hall Hall; public float At => Place.At; public Kind Kind => Place.Kind; }
        private Place m_First;
        /// <summary>That of the one at the cursor.</summary>
        private Kind NewKind => m_Others.Count > 0 ? m_Others[m_Others.Count - 1].Kind : Kind.Over;
        private readonly List<Other> m_Others = new List<Other>();      // of the station shown
        private readonly List<float> m_CutsAt = new List<float>();

        private static string NameOf(Kind kind, bool ja) => kind == Kind.Gate ? ja ? "改札口" : En("ticket gates") : kind == Kind.House ? ja ? "地上駅舎" : En("a hall beside the tracks") : ja ? "駅舎" : En("a hall");

        /// <summary>The first way in for the panel, when it is not a hall.</summary>
        private string FirstName(bool house)
        {
            if (m_Bridge != 0f) return Mod.Japanese ? (house ? "地上駅舎と跨線橋、" : "改札口と跨線橋、") : (house ? En("Hall beside the tracks and a footbridge, ") : En("Ticket gates and a footbridge, "));
            return Mod.Japanese ? (house ? "地上駅舎、" : m_Small ? "改札口だけ、" : "改札口、") : house ? En("Hall beside the tracks, ") : m_Small ? En("Ticket gates only, ") : En("Ticket gates, ");
        }

        /// <summary>The right button: the last hall goes first.</summary>
        private void TakeBack()
        {
            if (m_More.Count > 0) m_More.RemoveAt(m_More.Count - 1); else ForgetHall();
        }

        private string OtherPlaces()
        {
            string r = "";
            foreach (Other o in m_Others)
            {
                r += (Mod.Japanese ? "、" : En("; ")) + (Mod.Japanese && o.At != 0f ? $"{math.abs(o.At):0} m {(o.At > 0f != m_Turned ? "終点" : "始点")}側" : Beside(o.At));
                if (!o.Place.Beside) continue;
                string bridge = o.Place.Bridge == 0 ? "" : Mod.Japanese ? "・跨線橋" : En(", footbridge");
                r += Mod.Japanese ? $"（{NameOf(o.Kind, true)}{bridge}）" : $" ({NameOf(o.Kind, false)}{bridge})";
            }
            return r;
        }

        private string OtherExits()
        {
            string r = "";
            foreach (Other o in m_Others) r += (Mod.Japanese ? "＋" : " + ") + (Mod.Japanese ? (o.Hall.Back ? "両側" : "片側") : o.Hall.Back ? En("both sides") : En("one side"));
            return r;
        }

        /// <summary>Metres of platform a way in needs beside it, towards the end of the station (1) or its start (-1).</summary>
        private float Room(ref TerrainHeightData heights, Alignment line, Place p, Layout plan, int side)
        {
            if (p.Beside)
            {
                float own = p.Kind == Kind.House ? ModernStation.SideOf(m_Ahead) : ModernStation.GateSide;
                return p.Bridge == side ? math.max(own, ModernStation.BridgeReach(m_PlatformTop, m_Small && p.At == m_First.At)) : own;
            }
            if (p.Kind == Kind.Head) return ModernStation.HeadAt + 2f;
            if (p.Kind == Kind.Over) return m_Classic != null && !m_Dug ? OverRoom(m_Classic, plan.Moved(p.At, OverExtra) ?? plan) /* as wide as the tracks are there; where no hall can stand, Look says so */ : m_GroundRoom;
            if (StairsIn) return Viaduct.End(m_Site.Extra) + 3.5f;
            float above = math.max(Viaduct.Least, -EarthOver(ref heights, line, 0f, p.At) + 0.5f);
            return new Viaduct(new StationSpec { PlatformTop = m_PlatformTop, Floor = -math.min(above, Viaduct.Most), Plan = plan, Extra = m_Site.Extra }).Needs + 1f;
        }
        private float m_GroundRoom;

        /// <summary>Looks where the next hall could stand, once the first one is chosen. "half": the tracks seen from halfway.</summary>
        private void FindMore(List<V3> points, Layout half, bool elevated)
        {
            using var took_ = Timing.Of("more halls");
            if (!m_Fixed || !FirstSet || m_Spots.Length == 0 || HighClassic || m_Classic != null && (m_Dug || m_OnGround)) { m_MoreSpots = Array.Empty<Spot>(); m_MoreFor = default; return; }
            string halls = $"{m_First.At}{m_First.Kind}{m_First.Bridge}t{m_Toward}";
            foreach (var (_, k, _) in m_More) halls += "," + k;
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp, halls);
            if (m_MoreSpots.Length > 0 && now.Equals(m_MoreFor) && UnityEngine.Time.frameCount - m_MoreLookedAt < 300) return;
            m_MoreFor = now;
            m_MoreLookedAt = UnityEngine.Time.frameCount;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) { m_MoreSpots = Array.Empty<Spot>(); return; }
            var line = new Alignment(points);
            line = new Alignment(points, line.Length / 2f);
            m_GroundRoom = LeastSide(points, half, false);
            var there = new List<Place> { m_First };
            bool small = m_Small;
            m_Small = false;        // seen beside another way in
            var spots = new Spot[m_Spots.Length];
            try
            {
                foreach (var (_, k, _) in m_More) { LookMore(ref heights, line, half, elevated, k, there, out Place p); there.Add(p); }
                for (int i = 0; i < spots.Length; i++) spots[i] = LookMore(ref heights, line, half, elevated, (i - spots.Length / 2) * SpotStep, there, out _);
            }
            finally { m_Small = small; }
            m_MoreSpots = spots;
        }

        private static bool High(ref TerrainHeightData heights, Alignment line, float z) => -EarthOver(ref heights, line, 0f, z) >= Viaduct.Least;

        private Kind KindAt(ref TerrainHeightData heights, Alignment line, Layout plan, bool elevated, float z)
            => m_Dug ? Kind.Over : elevated && High(ref heights, line, z) ? Kind.Under : Settings.Further == 2 && !OwnHouse || !plan.LeftSide && !plan.RightSide ? Kind.Over : Settings.Further == 1 ? Kind.House : Kind.Gate;

        /// <summary>Can a further hall stand here, beside the halls "there"? Which one, and where its footbridge is, goes to "mine".</summary>
        private Spot LookMore(ref TerrainHeightData heights, Alignment line, Layout plan, bool elevated, float z, List<Place> there, out Place mine)
        {
            mine = new Place(z, KindAt(ref heights, line, plan, elevated, z));
            bool high = mine.Kind == Kind.Under;
            float off = EarthOver(ref heights, line, 0f, z);
            if (elevated && !high && math.abs(off) > MaxOffGround) return Spot.Between;
            if (mine.Beside && StepsTo(-off) is Spot steps && steps != Spot.Fine) return steps;
            float need = Room(ref heights, line, mine, plan, 0), side = line.Length / 2f - math.abs(z);
            if (side < need) return high && !StairsIn && side >= Viaduct.End(m_Site.Extra) + 3.5f ? Spot.Stairs : Spot.End;
            foreach (Place p in there)
            {
                float room = Room(ref heights, line, p, plan, z > p.At ? 1 : -1);
                if (math.abs(z - p.At) < math.max(need + room, 24f + 2f * m_Site.Extra)) return Spot.Near;      // the squares have to lie beside each other too
                if (m_Toward != 0 && p.At == m_First.At && (z - p.At) * m_Toward > 0f && math.abs(z - p.At) < EndDoor.LeastTo(m_Site.Extra, high, mine.Beside) + 0.1f) return Spot.Near;
            }
            Spot why = Look(ref heights, line, plan, high, high ? Viaduct.End(m_Site.Extra) + 3f : need, z);
            if (why != Spot.Fine) return why;
            if (high)
            {
                HallGround(ref heights, line, plan, z, out float top, out float bottom);
                return top - bottom > UnevenMore ? Spot.Uneven : Spot.Fine;
            }
            if (elevated && Even(ref heights, line, plan, z, need, need) is Spot even && even != Spot.Fine) return even;
            mine.Bridge = BridgeSide(ref heights, line, plan, elevated, mine, there);
            return Spot.Fine;
        }

        /// <summary>
        /// On which side of gates or a station house there is room for a footbridge; the roomier one, 0 = neither. One in a station is enough, and
        /// a hall over the tracks is as good as one. Towards a part on a viaduct the tracks have to stay near the ground as far as it reaches.
        /// </summary>
        private int BridgeSide(ref TerrainHeightData heights, Alignment line, Layout plan, bool elevated, Place mine, List<Place> there)
        {
            if (!Settings.FootBridge || !mine.Beside || plan.Platforms.Length < 2 || there.Exists(p => p.Bridge != 0 || p.Kind == Kind.Over || p.Kind == Kind.Head)) return 0;
            float reach = ModernStation.BridgeReach(m_PlatformTop, false), most = 0f;
            int best = 0;
            foreach (int g in new[] { 1, -1 })
            {
                float free = line.Length / 2f - g * mine.At;
                foreach (Place p in there) if (p.At > mine.At == g > 0) free = math.min(free, math.abs(p.At - mine.At) - Room(ref heights, line, p, plan, -g));
                if (free < reach || free <= most) continue;
                bool low = true;
                if (elevated) for (float d = 0f; d <= reach + 2f; d += 2f) low &= Drop(ref heights, line, plan, mine.At + g * d, out float above) <= Slope.Most && above <= MaxOffGround;
                if (!low) continue;
                most = free;
                best = g;
            }
            return best;
        }

        /// <summary>
        /// Works out all halls after the first and where the platforms are divided between them (m_Others, m_CutsAt). False when there are
        /// none; what is wrong with one is told.
        /// </summary>
        private bool Further(List<V3> points, Layout half, bool elevated, out bool fine)
        {
            fine = true;
            m_Others.Clear();
            m_CutsAt.Clear();
            m_Bare.Clear();
            m_FirstWall = 0f;
            var wanted = new List<float3>();
            var sides = new List<Aim>();
            foreach (var (at, _, side) in m_More) { wanted.Add(at); sides.Add(side); }
            if (!float.IsNaN(m_Trying)) { wanted.Add(m_TryingAt); sides.Add(m_TryingAim); }
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (HighClassic)
            {
                if (wanted.Count > 0) Tell("クラシック駅舎の高架駅では、駅舎は 1 か所だけです", En("Elevated stations in the Classic style can have only one hall"), TooltipColor.Warning);
                m_More.Clear();       // chosen for another building
                return false;
            }
            if (m_Classic != null && (m_Dug || m_OnGround))
            {
                if (wanted.Count > 0) Tell("この形の駅には、2 か所目の駅舎や改札口を付けられません", En("This kind of station cannot have further halls or ticket gates"), TooltipColor.Warning);
                m_More.Clear();
                wanted.Clear();
                sides.Clear();
                if (m_Dug) return false;       // on a slope there still are the platforms on columns
            }
            if (wanted.Count == 0 && !m_OnGround || !heights.isCreated) return false;
            var line = new Alignment(points);
            line = new Alignment(points, line.Length / 2f);
            m_GroundRoom = LeastSide(points, half, false);
            var survey = new Survey(line);
            var there = new List<Place> { m_First };
            for (int i = 0; i < wanted.Count; i++)
            {
                (string ja, string en) = ($"{i + 2} か所目：", En($"Entrance {i + 2}: "));
                float z = survey.Locate(N(wanted[i]), out _, out _, out float at, 3f) ? Snap(at) : float.NaN;
                Place found = default;
                Spot why = float.IsNaN(z) ? Spot.End : LookMore(ref heights, line, half, elevated, z, there, out found);
                if (why != Spot.Fine) { m_Allowed = fine = false; int n = m_Lines.Count; TellSpot(why); Prefix(n, ja, en); continue; }
                there.Add(found);
                m_Others.Add(new Other { Place = found, Side = Towards(line, sides[i]) });
            }
            if (m_Others.Count == 0 && !m_OnGround) return false;

            // the part of a hall over the tracks is as short as it can be where the next one is under them: the ground falls away there
            there.Sort((a, b) => a.At.CompareTo(b.At));
            if (elevated) Divide(heights, points, line, half, there);
            else for (int i = 0; i + 1 < there.Count; i++)
            {
                float a = there[i].At, b = there[i + 1].At;
                bool highA = there[i].Kind == Kind.Under, highB = there[i + 1].Kind == Kind.Under;
                float roomA = Room(ref heights, line, there[i], half, 1), roomB = Room(ref heights, line, there[i + 1], half, -1), spare = b - a - roomA - roomB;
                m_CutsAt.Add(math.round((highA == highB ? a + roomA + spare / 2f : highA ? b - roomB : a + roomA) * 10f) / 10f);
            }

            float? mine = m_Site.Floor;
            var streets = m_Site.Street;
            int prefer = m_Prefer;
            try
            {
                for (int i = 0; i < m_Others.Count; i++)
                {
                    Other o = m_Others[i];
                    int n = m_Lines.Count;
                    Layout plan = o.Kind == Kind.Under ? UnderTracks(half, o.At) : o.At == 0f ? half : half.Moved(o.At, OverExtra);
                    var own = new Alignment(points, line.Length / 2f + o.At);
                    Alignment bent = own.With(plan);
                    m_Prefer = o.Side;
                    float? down = null;
                    if (o.Place.Beside)
                    {
                        m_Site.Floor = null;
                        o.Hall = Gates(ref heights, own, bent, plan, o.Kind == Kind.House, false);
                        o.Hall.At = o.At;
                        o.Hall.Wall = o.Wall;
                        o.Hall.Bridge = o.Place.Bridge * ModernStation.BridgeAt(m_PlatformTop, false);
                        if (!o.Hall.House) o.Place.Kind = Kind.Gate;
                        Prefix(n, $"{i + 2} か所目：", En($"Entrance {i + 2}: "));
                        continue;
                    }
                    if (o.Kind == Kind.Under) { HallGround(ref heights, line, half, o.At, out float top, out _); down = top; }
                    m_Site.Floor = down;
                    if (m_Dug) SetStreets(bent, plan);
                    Layout seen = plan;
                    if (o.Kind == Kind.Over && !m_Dug && m_Classic != null)
                    {
                        // of a station all classic halls are of the same size
                        if (OverFits(m_Classic, own, bent, plan) is (string, string) no && no.Item1 != null) { fine = false; Refuse("この場所には、線路の上の駅舎を置けません：" + no.Item1, En("A hall over the tracks cannot be placed here: ") + no.Item2); }
                        seen = GrandHall.Fit(plan, m_Classic);
                        m_Site.Gate = true;
                    }
                    int front = Sides(bent, seen, out bool back, out float depth);
                    if (front == 0) { m_Allowed = fine = false; front = 1; back = false; depth = Walkways.FullDepth; }
                    else if (OffGround(bent, seen, front, Walkways.FullDepth) is float off && off > 1.2f) Refuse($"駅前広場の場所の地面に {off:0.0} m の段差があります（1.2 m まで）。先に地面をならしてください", En($"the ground at the plaza site varies in height by {off:0.0} m (maximum allowed 1.2 m). Level the ground first"));
                    o.Hall = new StationShape.Hall { Wall = o.Wall, At = o.At, Front = front, Back = back, Depth = depth, Floor = down == null ? StationSpec.UsualFloor : down.Value - own.Origin.Y };
                    if (m_Dug)
                    {
                        if (!HallInCut(bent, plan, front, back, false, out float street, out float streetBack, out float high)) { fine = false; high = m_CutFloor; }
                        o.Hall.Floor = math.min(high, 19f);
                        o.Hall.Street = math.clamp(street, -3f, math.min(StationStudio.Cut.Deepest, o.Hall.Floor - 0.05f));
                        o.Hall.StreetBack = math.clamp(streetBack, -3f, math.min(StationStudio.Cut.Deepest, o.Hall.Floor - 0.05f));
                    }
                    m_Site.Gate = false;
                    if (o.Kind == Kind.Under)
                    {
                        float from = own.Z0, to = own.Z1;
                        foreach (float c in m_CutsAt) if (c < o.At) from = math.max(from, c - o.At); else to = math.min(to, c - o.At);
                        o.Hall.Ground = Feet(bent, plan, down.Value, from, to, m_Posts);
                        var v = new Viaduct(new StationSpec { PlatformTop = m_PlatformTop, Length = own.Length, Track = own, Floor = o.Hall.Floor, Plan = plan, Inside = StairsIn, Extra = m_Site.Extra });
                        if (!v.Fits(from, to)) Refuse("外の階段が収まりません。ほかの駅舎やホームの端から離すか、「階段を建物の中に入れる」をオンにしてください", En("the outdoor stairs won't fit. Move the entrance farther away from other halls and the end of the platforms, or turn on \"Stairs inside the station hall\""));
                        Clear(bent, plan, v, "");
                    }
                    Prefix(n, $"{i + 2} か所目：", En($"Entrance {i + 2}: "));
                }
            }
            finally { m_Site.Floor = mine; m_Site.Street = streets; m_Site.Gate = false; m_Prefer = prefer; }
            fine = m_Allowed;
            return m_Others.Count + m_Bare.Count > 0;
        }

        /// <summary>One side of the station as a place for gates or a station house.</summary>
        private struct Fit { public int Side; public float Street, Depth, Road; /* its square has the full size of a building's lot */ public bool Full; /* a building of a plugin, as far from the platform as the curve wants it */ public Ahead Ahead; }

        /// <summary>
        /// Gates at the back of the side platforms: where there is room for steps and a small square, and the ground is about as high as the track.
        /// "house": with a station house on the side nearer to a street; where that has no room there are only gates, and the reason is told.
        /// "lot": the first way in, whose front square is the building's lot; it has its full depth, that of the other side its own.
        /// </summary>
        private StationShape.Hall Gates(ref TerrainHeightData heights, Alignment own, Alignment bent, Layout plan, bool house, bool lot)
        {
            var hall = new StationShape.Hall { Gate = true, Front = plan.RightSide ? 1 : -1 };
            var spec = new StationSpec { PlatformTop = m_PlatformTop, Track = own, Length = own.Length, Plan = plan, Look = Recipe.Get(Settings.Look), Gate = true, Dress = new Dress { Classic = m_Classic } };
            var gates = new List<Fit>();
            var houses = new List<Fit>();
            (string, string) why = ("", ""), whyHouse = ("", "");
            foreach (int side in new[] { 1, -1 })
            {
                if (side > 0 ? !plan.RightSide : !plan.LeftSide) continue;
                if (Fits(ref heights, own, bent, plan, spec, side, false, lot, out Fit gate, ref why)) gates.Add(gate);
                if (house && !(lot && m_Classic != null) && !OnlyOnce(m_Classic, ref whyHouse) && Fits(ref heights, own, bent, plan, spec, side, true, lot, out Fit big, ref whyHouse)) houses.Add(big);
            }
            if (house && lot && m_Classic != null)
            {
                ClassicHouse(ref heights, own, bent, plan, spec, houses, ref whyHouse);
                if (houses.Count == 0) { NoClassicHouse(bent, plan, whyHouse); return hall; }
            }
            (string, string) small = ("前の広場（16 m × 8 m）の場所に、道路や建物があります", En("a road or building is in the way of the plaza in front of it (16 m × 8 m)"));
            if (lot && houses.RemoveAll(f => !f.Full) > 0 && houses.Count == 0) whyHouse = small;
            List<Fit> fronts = houses.Count > 0 ? houses : gates.FindAll(f => !lot || f.Full);
            if (fronts.Count == 0)
            {
                if (gates.Count > 0) why = small;
                Refuse("改札口を置けません：" + why.Item1, En("Ticket gates cannot be placed: ") + why.Item2);
                return hall;
            }
            if (house && houses.Count == 0 && lot && OwnHouse) { Refuse("この駅舎を建てられません：" + whyHouse.Item1, En("This hall cannot be built: ") + whyHouse.Item2); return hall; }
            if (house && houses.Count == 0) Tell("地上駅舎を建てられないので、改札口だけにします：" + whyHouse.Item1, En("Only ticket gates will be built because a hall cannot be built beside the tracks: ") + whyHouse.Item2, TooltipColor.Warning);
            fronts.Sort((a, b) => a.Road.CompareTo(b.Road));
            Fit front = fronts[0];
            if (m_Prefer != 0 && front.Side != m_Prefer)
            {
                int wanted = fronts.FindIndex(f => f.Side == m_Prefer);
                if (wanted >= 0) front = fronts[wanted];
                else if (m_Prefer > 0 ? !plan.RightSide : !plan.LeftSide) TellNotThere("その側にはホームがありません", En("there is no platform on that side"));
                else { (string ja, string en) = gates.Exists(f => f.Side == m_Prefer) ? small : houses.Count > 0 && whyHouse.Item1.Length > 0 ? whyHouse : houses.Count == 0 && why.Item1.Length > 0 ? why : small; TellNotThere(ja, en); }
            }
            hall.House = houses.Count > 0;
            if (lot && front.Ahead != null) m_Ahead = front.Ahead;       // all of a station are the same
            hall.Front = front.Side;
            hall.Street = hall.StreetBack = front.Street;
            hall.Depth = lot ? Walkways.FullDepth : front.Depth;
            int other = gates.FindIndex(f => f.Side != front.Side);
            if (other < 0) return hall;
            Fit back = gates[other];
            spec.Front = front.Side;
            spec.House = hall.House;
            spec.Ahead = hall.House ? m_Ahead : null;
            // further ones have the same depth on both sides; one that is too shallow for the other's steps is left out
            float depth = lot ? back.Depth : math.min(front.Depth, back.Depth);
            if (depth < math.max(lot ? 0f : Walkways.GateRoom(spec, front.Side, front.Street), Walkways.GateRoom(spec, back.Side, back.Street))) return hall;
            hall.Back = true;
            hall.StreetBack = back.Street;
            hall.Depth = depth;
            return hall;
        }

        /// <summary>Of halls turned by a quarter a station has only the first one: gates are all that further places get.</summary>
        private static bool OnlyOnce(ClassicForm c, ref (string, string) why)
        {
            if (c == null || c.Turn == 0) return false;
            why = ("90 度回した駅舎は、1 つの駅に 1 棟だけです", En("a station can have only one hall turned by 90°"));
            return true;
        }

        /// <summary>The classic hall beside this platform, on the sides where there is room for it.</summary>
        private void ClassicHouse(ref TerrainHeightData heights, Alignment own, Alignment bent, Layout plan, StationSpec spec, List<Fit> houses, ref (string Ja, string En) why)
        {
            ClassicForm c = m_Classic;
            m_Ahead = c.Ahead;
            float side = math.min(-own.Z0, own.Z1), least = ModernStation.SideOf(m_Ahead);
            if (side < least) { why = ($"ホームの端に近すぎます（両側に {least:0} m ずつのホームが必要です）", En($"it is too close to the end of the platforms ({least:0} m of platform is needed on each side)")); return; }
            foreach (int g in m_Prefer < 0 ? new[] { -1, 1 } : new[] { 1, -1 })
                if (g > 0 ? plan.RightSide : plan.LeftSide)
                {
                    (string Ja, string En) here = ("", "");
                    if (!Fits(ref heights, own, bent, plan, spec, g, true, true, out Fit big, ref here)) { }
                    else if (big.Full) houses.Add(big);
                    else here = ("前の広場（16 m × 8 m）の場所に、道路や建物があります", En("a road or building is in the way of the plaza in front of it (16 m × 8 m)"));
                    if (why.Ja.Length == 0) why = here;
                }
        }

        /// <summary>There is no room for it: said, and shown in red on the side the player wants.</summary>
        private void NoClassicHouse(Alignment bent, Layout plan, (string Ja, string En) why)
        {
            ClassicForm c = m_Classic;
            RefuseSize(c.Half * 2f, why);
            m_NoHouse = true;
            int side = m_Prefer > 0 && plan.RightSide || !plan.LeftSide || m_Prefer == 0 && plan.RightSide ? 1 : -1;
            Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0];
            float back = side > 0 ? p.X1 : -p.X0;
            if (c.Turn == 0) ShowNoRoom(c, (x, z) => F(StationShape.ToMap(bent, bent.Map(new V3(side * (back + ClassicForm.Room + c.Back - z), 0f, x)))));
            else ShowNoRoom(c, OnQuarter(new StationSpec { PlatformTop = m_PlatformTop, Track = bent, Length = bent.Length, Plan = plan, Look = Recipe.Get(Settings.Look), Gate = true, House = true, Front = side, Ahead = c.Ahead, Dress = new Dress { Classic = c } }, bent, side));
        }

        private bool Fits(ref TerrainHeightData heights, Alignment own, Alignment bent, Layout plan, StationSpec spec, int side, bool house, bool first, out Fit fit, ref (string, string) why)
        {
            fit = new Fit { Side = side };
            Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0];
            float back = side > 0 ? p.X1 : -p.X0, sum = 0f, top = float.MinValue, bottom = float.MaxValue;
            float3 On(float x, float z) => F(StationShape.ToMap(bent, bent.Map(new V3(side * (back + x), 0f, z))));
            int n = 0;
            ClassicForm classic = house ? m_Classic : null;
            Ahead ahead = house ? m_Ahead : null, wasAhead = spec.Ahead;
            float AheadFoot(float level) { spec.Ahead = ahead; float r = ModernStation.GateFoot(spec, level, true); spec.Ahead = wasAhead; return r; }
            float middle = ahead == null ? 0f : ModernStation.GateAt(spec);
            if (ahead != null)
            {
                // it is straight: where the track bends towards it, it stands farther off
                float off = classic != null ? classic.Needs(bent, plan, side, middle) : ahead.Needs(bent, plan, side, middle, ModernStation.AheadRoom(spec));
                if (classic != null && float.IsNaN(off)) { why = ($"線路のカーブが、幅 {classic.Half * 2f:0} m の駅舎には急すぎます", En($"the track curves too sharply for a hall {classic.Half * 2f:0} m wide")); return false; }
                if (classic != null && !classic.Even(bent, middle)) { why = ($"線路の坂が、幅 {classic.Half * 2f:0} m の駅舎には急すぎます", En($"the track is too steep for a hall {classic.Half * 2f:0} m wide")); return false; }
                if (float.IsNaN(off)) { why = ($"線路のカーブが、長さ {ahead.Half * 2f:0} m の駅舎には急すぎます（半径 {ahead.LeastRadius:0} m くらい必要）。カーブのゆるい所に置いてください", En($"the track curves too sharply for a hall {ahead.Half * 2f:0} m long (a radius of about {ahead.LeastRadius:0} m is needed); place it where the curve is gentler")); return false; }
                if (first) ahead = ahead.Set(off);
                else if (off > ahead.Off) { why = ("線路のカーブの内側なので、建物の端がホームに重なります", En("it is on the inside of the curve, so the building's ends overlap the platform")); return false; }
                fit.Ahead = ahead;
            }
            float before = ahead == null ? 0f : AheadFoot(0f);
            // one that is turned has its lot at the side: seen from the columns of its front
            Func<float, float, float3> turned = null;
            float StepsTo(float level) => AheadFoot(level) - AheadFoot(spec.PlatformTop);
            if (classic != null && classic.Turn != 0)
            {
                spec.Ahead = ahead;
                turned = OnQuarter(spec, bent, side);
                spec.Ahead = wasAhead;
                foreach (float z in new[] { 0.5f, 2f, 3.5f }) foreach (float x in new[] { -4f, -2f, 0f, 2f, 4f })
                {
                    float d = TerrainUtils.SampleHeight(ref heights, turned(x, -classic.Porch - 0.2f - StepsTo(0f) - z)) - own.Origin.Y;
                    sum += d; n++; top = math.max(top, d); bottom = math.min(bottom, d);
                }
            }
            else foreach (float x in ahead != null ? new[] { before + 0.5f, before + 2f, before + 3.5f } : house ? new[] { 8.5f, 10f, 11.5f } : new[] { 4.5f, 6f, 7.5f })
                foreach (float z in new[] { -4f, -2f, 0f, 2f, 4f })
                {
                    float d = TerrainUtils.SampleHeight(ref heights, On(x, z)) - own.Origin.Y;
                    sum += d; n++; top = math.max(top, d); bottom = math.min(bottom, d);
                }
            float street = fit.Street = math.round(sum / n * 100f) / 100f, low = ModernStation.GateLow(spec.PlatformTop);
            if (street > spec.PlatformTop + 0.15f) { why = ($"地面がホームより {street - spec.PlatformTop:0.0} m 高くなっています", En($"the ground is {street - spec.PlatformTop:0.0} m higher than the platform")); return false; }
            if (street < -low) { var most = MostSteps(spec.PlatformTop, -street); why = ($"地面が線路より {-street:0.0} m 低くなっています（{most.Ja}）", En($"the ground is {-street:0.0} m below the track ({most.En})")); return false; }
            if (top - bottom > 1f) { why = ($"地面に {top - bottom:0.0} m の高低差があります（1.0 m まで）", En($"the ground differs in height by {top - bottom:0.0} m (at most 1.0 m)")); return false; }
            if (house)
            {
                // the house itself: nothing in the way, no earth in its rooms and none missing under its walls
                var places = new List<float3>();
                float deep = ahead == null ? ModernStation.HouseDepth + 0.5f : AheadFoot(street), from = ahead == null ? -ModernStation.HouseHalf : middle - ahead.Reach(side, -1), to = ahead == null ? ModernStation.HouseHalf : middle + ahead.Reach(side, 1);
                float entry = classic != null ? float.MaxValue /* its floor is that of the platform */ : ahead == null ? 0f : deep - ahead.Deep - 0.2f;     // from here on it is as high as the street
                float3 out1 = On(deep, middle) - On(0f, middle);
                out1.y = 0f;
                out1 = math.normalizesafe(out1);
                var along = new float3(-out1.z, 0f, out1.x) * side;      // the building is straight
                var spots = new List<(float3 At, float X)>();
                if (turned == null) for (float x = 0.6f; x <= deep; x += 1.5f) for (float z = from; z <= to; z += 3f) spots.Add((ahead != null && x >= entry ? On(x, middle) + along * (z - middle) : On(x, z), x));
                else
                {
                    for (float x = 0.6f; x <= ClassicForm.Room + ahead.Off; x += 1.2f) for (float z = -ClassicForm.GateFace; z <= ClassicForm.GateFace; z += 1.8f) spots.Add((On(x, middle + z), x));
                    int nx = (int)math.ceil(classic.Half * 2f / 2.4f), nz = (int)math.ceil((classic.Back + classic.Porch + StepsTo(street)) / 2.4f);
                    for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++)
                    {
                        float u = math.lerp(-classic.Half, classic.Half, i / (float)nx), z = math.lerp(-classic.Porch - 0.2f - StepsTo(street), classic.Back, j / (float)nz);
                        if (math.abs(u) < classic.Ends + 0.5f || z > classic.WingFront - 0.5f) spots.Add((turned(u, z), 1f));      // the wings stand back
                    }
                }
                foreach ((float3 q0, float x) in spots)
                    {
                        float3 q = q0;
                        if (turned != null) q.y = own.Origin.Y;
                        float d = TerrainUtils.SampleHeight(ref heights, q) - own.Origin.Y;
                        if (d > spec.PlatformTop - 0.02f) { why = ($"建物の場所の地面が、ホームの床より {d - spec.PlatformTop + 0.05f:0.0} m 高くなっています", En($"the ground there is {d - spec.PlatformTop + 0.05f:0.0} m higher than the platform floor")); return false; }
                        if (ahead != null && x >= entry && d > street + 0.5f) { why = ($"建物の場所の地面が、前の広場より {d - street:0.0} m 高くなっています", En($"the ground there is {d - street:0.0} m higher than the plaza in front of it")); return false; }
                        if (d < math.min(street, 0f) - 0.55f) { why = ($"建物の場所の地面が、前の広場より {street - d:0.0} m 低くなっています", En($"the ground there is {street - d:0.0} m lower than the plaza in front of it")); return false; }
                        places.Add(q);
                    }
                Site.Thing there = classic != null ? m_Site.At(places, classic.Tall /* no bridge through its upper parts */) : m_Site.At(places);
                if (there != Site.Thing.Nothing) { why = there == Site.Thing.Building ? ("建物があります", En("a building is in the way")) : ("道路や線路があります", En("a road or track is in the way")); return false; }
            }
            if (turned != null)
            {
                float y = own.Origin.Y + street;
                fit.Depth = Walkways.FullDepth;
                fit.Full = m_Site.At(LotOf(classic, turned, y)) == Site.Thing.Nothing;
                fit.Road = QuarterToRoad(classic, turned, y, false);
                return true;
            }
            bool wasHouse = spec.House, gate = m_Site.Gate;
            int wasFront = spec.Front;
            spec.House = house;
            spec.Ahead = ahead;
            spec.Front = side;
            m_Site.Gate = true;
            m_Site.Out = house ? ModernStation.OutOf(spec) : 0f;
            try
            {
                fit.Depth = math.floor(m_Site.Depth(bent, plan, side) * 10f + 0.01f) / 10f;
                float need = Walkways.GateRoom(spec, side, street), behind = need + plan.SquareX0 + m_Site.Out - back;
                if (fit.Depth < math.max(need, Walkways.LeastDepth)) { why = ($"道路や線路が近すぎます（ホームの裏に {behind:0.0} m ほど必要）", En($"a road or track is too close (about {behind:0.0} m is needed behind the platform)")); return false; }
                if (m_Site.Built(bent, plan, side, fit.Depth)) { why = ("建物があります", En("a building is in the way")); return false; }
                fit.Full = m_Site.OnSquare(bent, plan, side) == Site.Thing.Nothing;
                fit.Road = m_Site.ToRoad(bent, plan, side);
                return true;
            }
            finally { m_Site.Gate = gate; m_Site.Out = 0f; spec.House = wasHouse; spec.Ahead = wasAhead; spec.Front = wasFront; }
        }

        /// <summary>Says which hall the lines from "first" on are about.</summary>
        private void Prefix(int first, string ja, string en)
        {
            for (int i = first; i < m_Lines.Count; i++) { Line l = m_Lines[i]; l.Text = (Mod.Japanese ? ja : en) + l.Text; m_Lines[i] = l; }
        }
    }
}
