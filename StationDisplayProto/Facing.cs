using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// The way in through an end of the hall, to a street that passes under the elevated station (StationStudio.EndDoor). On either side of
    /// such a street the hall can stand just so far away that its square reaches to the pavement. These places are shown as white lines
    /// across the tracks; at the cursor and with a click they are taken as the places along the track are, and "Way in" in the panel says
    /// which of both is meant without a click. A further hall always has its ways in beside the tracks.
    /// </summary>
    public partial class StationToolSystem
    {
        /// <summary>One side of a street: where the hall would stand (from halfway along the station), at which of its ends the way in is, what part of the track means it, and why it is not possible.</summary>
        private sealed class DoorPlace { public float Along, From, To, Edge, Road; public int Side; public (string Ja, string En) Why; public bool Fine => Why.Ja == null; }

        private const float FarthestStreet = 8f;    // from the middle of the square's edge: the game joins a building to a street 8.4 m away
        private const float WidestStreet = 60f;     // along the tracks; one that takes more of them runs beside them rather than across

        private readonly List<DoorPlace> m_Doors = new List<DoorPlace>();
        private (string Ja, string En) m_NoDoors;       // for the panel: why there is none; no words = there is one, or it is said by m_NoDoorAt
        private readonly List<DoorPlace> m_NoDoorAt = new List<DoorPlace>();       // both sides of the street nearest to the middle where there is none anywhere
        private string m_DoorsTold = "";

        /// <summary>Why there is no way in at an end, on each side of the street if it is not the same on both.</summary>
        private (string Ja, string En) NoDoors
        {
            get
            {
                if (m_NoDoorAt.Count == 0) return m_NoDoors;
                if (m_NoDoorAt.Count == 2 && m_NoDoorAt[0].Why.Ja == m_NoDoorAt[1].Why.Ja) return m_NoDoorAt[0].Why;
                string ja = "", en = "";
                foreach (DoorPlace d in m_NoDoorAt)
                {
                    bool start = d.Side > 0 != m_Turned;       // the hall stands before the street, seen from the start of the line
                    ja += (ja == "" ? "" : "。") + (start ? "道路より始点側：" : "道路より終点側：") + d.Why.Ja;
                    en += (en == "" ? "" : En(". ")) + (start ? En("Side of the road toward the start point: ") : En("Side of the road toward the end point: ")) + d.Why.En;
                }
                return (ja, en);
            }
        }

        /// <summary>From the street to the end of the platforms there has to be room for the square, the hall and a little more.</summary>
        private static (string Ja, string En) TooShort(float needs, float has) =>
            ($"ホームの端まで {math.ceil(needs):0} m 必要です（今は {math.floor(has):0} m）", En($"there must be {math.ceil(needs):0} m to the end of the platforms (now {math.floor(has):0} m)"));
        private (Entity, float, Entity, float, int) m_DoorsFor;
        private int m_DoorsAt;
        private int m_Toward;                           // of the station shown, see StationShape.Toward

        private int m_Flanks;                           // how many of its sides have a way in, too, see StationShape.Flanks
        private (string Ja, string En) m_NoFlanks;      // for the panel: why there is none though one is wanted

        /// <summary>The ways in at the sides of a hall that has one at its end. Returns the side of the first one; depth: of their squares.</summary>
        private int Flanks(Alignment line, Layout plan, out float depth)
        {
            depth = Walkways.FullDepth;
            if (Settings.SideDoors == 0) return 1;
            var aim = m_AimNow;
            aim.Sign = aim.Flank;
            int wanted = Towards(line, aim), first = wanted != 0 ? wanted : Nearer(line, plan), front = 0;
            (string Ja, string En) no = default;
            float worst = 0f;
            bool lonely = false;
            foreach (int side in new[] { first, -first })
            {
                if (m_Flanks == Settings.SideDoors) break;
                float deep = Walkways.FullDepth;
                if (m_Site.OnSquare(line, plan, side) != Site.Thing.Nothing)
                {
                    deep = math.floor(m_Site.Depth(line, plan, side) * 10f + 0.01f) / 10f;
                    if (deep < Walkways.LeastDepth) { no = ("道路や線路が近すぎます", En("a road or track is too close")); continue; }
                    if (m_Site.Built(line, plan, side, deep)) { no = ("建物があります", En("a building is in the way")); continue; }
                }
                float off = OffGround(line, plan, side, deep);
                if (off > 2f) { no = ($"地面との段差が {off:0.0} m あります（2 m まで）", En($"there is a {off:0.0} m step to the ground (at most 2 m)")); continue; }
                depth = math.min(depth, deep);
                worst = math.max(worst, off);
                if (front == 0) front = side;
                m_Flanks++;
                lonely |= m_Site.ToRoad(line, plan, side, true) > StreetReach;
            }
            if (lonely) Tell("側面の出入口の近くに道路がありません。作った後に、出入口の前の小道を歩道や道路につないでください", En("There is no road near the side entrance; after building, connect the path in front of it to a sidewalk or road"), TooltipColor.Warning);
            if (m_Flanks == 0) { m_NoFlanks = no; Tell("側面の出入口は付けられません：" + no.Ja, En("Side entrances can't be added: ") + no.En, TooltipColor.Warning); return 1; }
            if (m_Flanks < Settings.SideDoors) Tell("側面の出入口は片側だけになります。反対側は" + no.Ja, En("Side entrances on one side only; on the other side, ") + no.En, TooltipColor.Warning);
            else if (Settings.SideDoors == 1 && wanted != 0 && front != wanted) TellNotThere(no.Ja, no.En);
            if (worst > 1f) Tell("注意：側面の出入口は、地面との段差が大きめです。作った後に地面をならしてください", En("Note: there is a large step between the side entrance and the ground; level the ground after building"), TooltipColor.Warning);
            return front;
        }

        /// <summary>What the player has to change before a hall can have its way in at an end.</summary>
        private (string Ja, string En) DoorSettings()
        {
            if (OwnHouse || !Settings.Building.Can(Form.Elevated)) return ("このデザインの駅舎では使えません", En("Not with this design"));
            if (!Settings.Inside) return ("「階段を建物の中に入れる」をオンにすると使えます", En("Turn on \"Stairs inside the station hall\" to use this"));
            if (Settings.Extra < EndDoor.LeastExtra) return ($"「駅舎の長さ」を {Viaduct.End(EndDoor.LeastExtra) * 2f - 3f:0} m 以上にすると使えます", En($"Set \"Hall length\" to {Viaduct.End(EndDoor.LeastExtra) * 2f - 3f:0} m or more to use this"));
            if (Settings.Tower > 0) return ("「駅の上のビル」を「なし」にすると使えます", En("Set \"Building above the station\" to \"None\" to use this"));
            if (Settings.Mall > 0) return ("「駅前」の広場やビルをなしにすると使えます", En("Set the plaza and building under \"In front\" to \"None\" to use this"));
            return default;
        }

        /// <summary>Looks on both sides of every street under the station. "line" is counted from halfway; after FindSpots.</summary>
        private void FindDoors(Alignment line, Layout plan, List<V3> points)
        {
            if (m_Role != Role.None) return;        // two tracks that cross: never
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp);
            if (m_Spots.Length == 0 || !m_Fixed) { m_Doors.Clear(); m_NoDoorAt.Clear(); m_NoDoors = default; m_DoorsFor = default; return; }
            if (!m_Now && now.Equals(m_DoorsFor) && UnityEngine.Time.frameCount - m_DoorsAt < 300) return;
            m_DoorsFor = now;
            m_DoorsAt = UnityEngine.Time.frameCount;
            m_Doors.Clear();
            m_NoDoorAt.Clear();
            m_NoDoors = default;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!m_SpotsHigh || !heights.isCreated) return;
            m_NoDoors = DoorSettings();
            if (m_NoDoors.Ja != null) return;
            List<(float From, float To, bool Walk)> streets = m_Site.StreetsUnder(line);
            if (streets.Count == 0) { m_NoDoors = ("駅の下を横切る道路がありません", En("No road passes under the station")); return; }
            List<(Bezier4x3 Line, float Half, bool Track)> all = m_Site.Streets(line, Viaduct.HallX(plan) + 20f, line.Length / 2f + 20f);
            List<StationShape> near = Near(line, 60f);
            foreach (var (from, to, walk) in streets)
                foreach (int side in new[] { 1, -1 })
                {
                    float edge = side > 0 ? from : to, middle = (from + to) / 2f;
                    if (edge < line.Z0 + 1f || edge > line.Z1 - 1f) continue;
                    var place = new DoorPlace { Side = side, Edge = edge, Road = middle, From = side > 0 ? edge - EndDoor.Reach : middle, To = side > 0 ? middle : edge + EndDoor.Reach };
                    if (!walk) place.Why = ("この道路には歩道がありません", En("this road has no sidewalk"));
                    else if (to - from > WidestStreet) place.Why = ("道路が、線路に対して斜めすぎます", En("the road crosses the tracks at too shallow an angle"));
                    else FitStreet(ref heights, place, line, plan, points, all, near);
                    m_Doors.Add(place);
                }
            if (m_Doors.Count > 0 && !m_Doors.Exists(d => d.Fine))
            {
                float road = m_Doors[0].Road;
                foreach (DoorPlace d in m_Doors) if (math.abs(d.Road) < math.abs(road)) road = d.Road;
                m_NoDoorAt.AddRange(m_Doors.FindAll(d => d.Road == road));
                m_NoDoors = m_NoDoorAt[0].Why;
            }
            string told = $"hall {Viaduct.End(m_Site.Extra) * 2f:0} m, tracks [{string.Join(" ", plan.Tracks)}], tightest {line.Radius:0} m: " + string.Join("; ", m_Doors.ConvertAll(d => $"street at {d.Road:0.0} m, hall {(d.Side > 0 ? "before" : "after")} it at {d.Along:0.0} m: {d.Why.Ja ?? "fine"}"));
            if (m_Doors.Count > 0 && told != m_DoorsTold) Mod.Log.Info("Entrance to a crossing street: " + (m_DoorsTold = told));
            if (m_Doors.Count == 0) m_NoDoors = ("駅の下を横切る道路がありません", En("No road passes under the station"));
        }

        /// <summary>Moves the hall away from the street until neither it nor its square is on one, then looks at everything else there.</summary>
        private void FitStreet(ref TerrainHeightData heights, DoorPlace place, Alignment line, Layout plan, List<V3> points, List<(Bezier4x3 Line, float Half, bool Track)> streets, List<StationShape> near)
        {
            const float most = 16f, step = 0.5f;
            int g = place.Side;
            float end = Viaduct.End(m_Site.Extra), first = (g > 0 ? math.floor((place.Edge - end - EndDoor.Reach) / step) : math.ceil((place.Edge + end + EndDoor.Reach) / step)) * step, limit = line.Length / 2f - end - 3f, has = g > 0 ? place.Edge - line.Z0 : line.Z1 - place.Edge;
            place.Along = first;
            if (math.abs(first) > limit) { place.Why = TooShort(has + math.abs(first) - limit, has); return; }
            Layout there = UnderTracks(plan, first);
            if (there == null) { place.Why = SpotText(Spot.Gap); return; }
            if (!(EndDoor.Middle(there, Settings.Posts, g, m_Site.Extra) is float x)) { place.Why = ("線路の柱の間に、出入口の幅がありません", En("the columns under the tracks leave no room for an entrance")); return; }
            Alignment bent = new Alignment(points, line.Length / 2f + first).With(there);
            HallGround(ref heights, line, plan, first, out float top, out _);
            float half = Viaduct.HallX(there), lot = Walkways.LotWidth * 4f - 0.3f;
            float3 On(float across, float along) { float3 p = F(StationShape.ToMap(bent, bent.Map(new V3(across, 0f, along)))); p.y = top; return p; }
            var square = new List<float3>();
            var hall = new List<float3>();
            // the station's own tracks are higher up than that
            bool Free(List<float3> at) { foreach (float3 p in at) foreach (var s in streets) if (MathUtils.Distance(s.Line.xz, p.xz, out float t) < s.Half && math.abs(MathUtils.Position(s.Line, t).y - p.y) < 4.4f) return false; return true; }
            float away = -1f;
            for (float d = 0f; d <= most && away < 0f; d += step)
            {
                square.Clear();
                hall.Clear();
                for (int i = 0; i <= 10; i++) for (float z = EndDoor.Gap; z < EndDoor.Reach + 0.01f; z += 2f) square.Add(On(x + lot * (i / 5f - 1f), g * (end + z - d) - g * 0.05f));
                for (int i = 0; i <= 12; i++) for (float z = 0f; z <= 9f; z += 3f) hall.Add(On(half * (i / 6f - 1f), g * (end - z - d)));
                if (Free(square) && Free(hall)) away = d;
            }
            if (away < 0f) { place.Why = ("道路が、線路に対して斜めすぎます", En("the road crosses the tracks at too shallow an angle")); return; }
            place.Along = first - g * away;
            // the street has to be before the square, not only at one of its corners
            float3 front = On(x, g * (end + EndDoor.Reach - away));
            float to = float.MaxValue;
            foreach (var s in streets) if (!s.Track) to = math.min(to, MathUtils.Distance(s.Line.xz, front.xz, out _) - s.Half);
            if (to > FarthestStreet) { place.Why = ("道路が、線路に対して斜めすぎます", En("the road crosses the tracks at too shallow an angle")); return; }
            if (math.abs(place.Along) > limit) { place.Why = TooShort(has + math.abs(place.Along) - limit, has); return; }
            Spot spot = Look(ref heights, line, plan, true, end + 3f, place.Along);
            if (spot != Spot.Fine) { place.Why = SpotText(spot); return; }
            HallGround(ref heights, line, plan, place.Along, out float floor, out _);
            float off = 0f;
            foreach (float3 p in square) off = math.max(off, math.abs(TerrainUtils.SampleHeight(ref heights, p) - floor));
            if (off > 2f) { place.Why = ($"出入口の前の地面に {off:0.0} m の段差があります（2 m まで）", En($"there is a {off:0.0} m step in the ground in front of the entrance (at most 2 m)")); return; }
            for (float z = -end; z <= end; z += 2.5f) for (int i = 0; i <= 8; i++) hall.Add(On(half * (i / 4f - 1f), z - g * away));
            hall.AddRange(square);
            foreach (StationShape o in near) foreach (float3 p in hall) if (m_Footings[o.Name].Covers(N(p), 0.6f)) { place.Why = ("ほかの駅があります", En("another station is there")); return; }
            if (m_Site.Built(hall)) { place.Why = ("駅舎か出入口の前に、建物があります", En("a building is in front of the station hall or the entrance")); return; }
            if (!Free(hall)) place.Why = ("駅舎の場所に、別の道路や線路があります", En("another road or track is where the hall would be"));
        }

        /// <summary>The side of a street that a place along the track means.</summary>
        private DoorPlace DoorAt(float along)
        {
            if (m_Shape?.Cross == null) foreach (DoorPlace d in m_Doors) if (along >= d.From && along <= d.To) return d;
            return null;
        }

        /// <summary>The player has set that the way in faces a street that crosses, and there is a place for that: then every place of the first hall means one of those.</summary>
        private bool OnlyDoors => Settings.ToStreet && !FirstSet && m_Shape?.Cross == null && m_Doors.Exists(d => d.Fine);

        private DoorPlace NearestDoor(float along)
        {
            DoorPlace best = null;
            foreach (DoorPlace d in m_Doors) if (d.Fine && (best == null || math.abs(d.Along - along) < math.abs(best.Along - along))) best = d;
            return best;
        }

        /// <summary>Has the hall its way in at an end now, and where does it stand then? By the cursor, else by the setting.</summary>
        private DoorPlace WantedDoor(Alignment line, Survey survey)
        {
            bool trying = m_AimNow.Look != 0;
            if (trying ? m_AimNow.Look < 0 : !Settings.ToStreet) return null;
            float from = m_HallUse && survey.Locate(N(m_HallNow), out _, out _, out float z, 3f) ? z : 0f;
            DoorPlace best = null;
            float Far(DoorPlace d) => math.abs(d.Along - from) + (m_AimNow.Door != 0 && d.Side != m_AimNow.Door ? 1000f : 0f);
            foreach (DoorPlace d in m_Doors) if (d.Fine && (best == null || Far(d) < Far(best))) best = d;
            return best;
        }

        /// <summary>Lines across the tracks at the streets: white where a click puts the way in there, red where that is not possible.</summary>
        private void DrawDoors(OverlayRenderSystem.Buffer buffer)
        {
            if (FirstSet || m_Shape == null || m_Shape.Cross != null || m_Doors.Count == 0) return;
            Alignment line = m_Shape.Bent;
            float half = Viaduct.HallX(m_Shape.Plan) + 3f;
            foreach (DoorPlace d in m_Doors)
            {
                float z = line.Mid + d.Edge - d.Side * 1.6f;
                if (m_Toward != 0 && d.Fine && math.abs(d.Along - (m_Shape.At)) < 0.6f && d.Side == m_Toward) continue;       // it is this one: DrawDoor
                Band(buffer, line, 0f, z - 0.8f, z + 0.8f, half * 2f, d.Fine ? s_Free : s_NotFree);
            }
        }

        /// <summary>The square before the way in on the ground, and a line in the same color where one sees it: across the tracks.</summary>
        private void DrawDoor(OverlayRenderSystem.Buffer buffer, StationShape.Section o, float down)
        {
            var door = new EndDoor(o.Spec);
            float a = door.Side * (door.End + EndDoor.Gap), c = door.Side * (door.End + EndDoor.Reach), z = door.Side * (door.End + EndDoor.Reach - 1.6f), half = Viaduct.HallX(o.Plan) + 3f;
            Color entry = m_Allowed ? s_Entry : BadHall;
            Band(buffer, o.Bent, door.X, math.min(a, c), math.max(a, c), Walkways.LotWidth * 8f, entry, down);
            Band(buffer, o.Bent, 0f, z - 0.8f, z + 0.8f, half * 2f, entry);
            foreach (int side in new[] { 1, -1 })
                if (o.Spec.Exit(side)) Band(buffer, o.Bent, side * (o.Plan.SquareX0 + o.Depth / 2f), Walkways.SquareZ0(true, o.Spec.Extra), Walkways.SquareZ1(true, o.Spec.Extra), o.Depth, entry, down);
        }

        private void TellDoor(DoorPlace d) => Tell("ここには、交差する道路に向けた出入口を付けられません：" + d.Why.Ja, En("No entrance facing the crossing road here: ") + d.Why.En, TooltipColor.Error);
    }

    public sealed partial class Site
    {
        /// <summary>Roads for cars that pass under the middle of the station, on the ground: from where to where along the line, and whether people can walk there.</summary>
        public List<(float From, float To, bool Walk)> StreetsUnder(Alignment line)
        {
            const float step = 0.5f, least = 4.4f, most = 25f;
            var streets = new List<(Bezier4x3 Line, float Half, bool Walk)>();
            using (NativeList<float3> points = Points(line, -4f, 4f, line.Z0, line.Z1, 8f, out Bounds2 area))
            using (NativeList<Entity> nets = Find(true, area))
                for (int i = 0; i < nets.Length; i++)
                {
                    Entity e = nets[i];
                    if (!IsStreet(e, out Bezier4x3 c, out float half) || m_Entities.HasComponent<Owner>(e)) continue;
                    if ((m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab).m_RequiredLayers & Layer.Road) == 0 || Lifted(e)) continue;
                    streets.Add((c, half, HasPavement(e)));
                }
            var r = new List<(float, float, bool)>();
            if (streets.Count == 0) return r;
            float from = float.NaN;
            bool walk = false;
            for (float z = line.Z0; ; z += step)
            {
                bool under = false;
                if (z <= line.Z1)
                {
                    float3 p = At(line, 0f, z);
                    foreach (var s in streets)
                    {
                        if (MathUtils.Distance(s.Line.xz, p.xz, out float t) >= s.Half) continue;
                        float down = p.y - MathUtils.Position(s.Line, t).y;
                        if (down < least || down > most) continue;
                        under = true;
                        walk |= s.Walk;
                    }
                }
                if (under) { if (float.IsNaN(from)) from = z - step; continue; }
                if (!float.IsNaN(from)) { r.Add((from, z, walk)); from = float.NaN; walk = false; }
                if (z > line.Z1) return r;
            }
        }

        private bool Whole(Entity street, out Entity composition)
        {
            composition = m_Entities.HasComponent<Composition>(street) ? m_Entities.GetComponentData<Composition>(street).m_Edge : Entity.Null;
            return composition != Entity.Null && m_Entities.Exists(composition);
        }

        /// <summary>On a bridge or in a tunnel.</summary>
        private bool Lifted(Entity street) => Whole(street, out Entity c) && m_Entities.HasComponent<NetCompositionData>(c)
            && (m_Entities.GetComponentData<NetCompositionData>(c).m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) != 0;

        private bool HasPavement(Entity street)
        {
            if (!Whole(street, out Entity c) || !m_Entities.HasBuffer<NetCompositionLane>(c)) return true;
            DynamicBuffer<NetCompositionLane> lanes = m_Entities.GetBuffer<NetCompositionLane>(c, true);
            for (int i = 0; i < lanes.Length; i++) if ((lanes[i].m_Flags & LaneFlags.Pedestrian) != 0) return true;
            return false;
        }
    }
}
