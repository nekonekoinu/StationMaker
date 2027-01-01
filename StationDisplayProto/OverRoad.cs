using System.Collections.Generic;
using Game.Rendering;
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
    /// An elevated track over a road: where the hall would stand in the road, it hangs over it instead, when the track is high
    /// enough and there is room for columns and a stair beside the road.
    /// </summary>
    public partial class StationToolSystem
    {
        private const float OverTracks = 1.6f;      // trains below need more room than cars
        private const float OverUneven = 0.8f;      // between the two pavements, for an exit on either
        private const float OverStep = 0.3f;        // between a pavement and the foot of the stair on it
        private float m_OverLack;                   // so much higher the track would have to be; 0 = it is high enough
        private bool m_OverAlone;                   // it would do, but not together with further exits
        private bool m_OverShort;                   // too little of the station is along the road
        private bool m_OverOff;                     // the player does not want it
        private float m_OverHigh;                   // metres it is too high for a hall over the road, 0 = it is not
        private bool m_OverSides;                   // it is high enough, but there is no room beside the road

        private const float LeastAlong = 0.5f;      // so much of the station has to be over a road that runs the same way
        private (Entity, float, Entity, float, int, int) m_AlongFor;
        private int m_AlongAt = -1000;
        private float m_Along;

        /// <summary>How much of the station is over a road along the tracks. The same wherever its hall is, so it is looked at once for all places.</summary>
        private float Along(Alignment line, Layout plan)
        {
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp, plan.Tracks.Length);
            if (now.Equals(m_AlongFor) && UnityEngine.Time.frameCount - m_AlongAt < 60) return m_Along;
            m_AlongFor = now;
            m_AlongAt = UnityEngine.Time.frameCount;
            return m_Along = m_Site.RoadBelow(line, plan);
        }

        /// <summary>For a hall in the middle of "line" (its places as in the model). "floor": its height on the map. Null = no road there, or it does not fit.</summary>
        private Over FindOver(Alignment line, Layout plan, out float floor, out int front, out bool back)
        {
            floor = 0f;
            front = 0;
            back = false;
            m_OverLack = 0f;
            m_OverSides = false;
            m_OverHigh = 0f;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            m_OverAlone = m_OverShort = m_OverOff = false;
            if (!Settings.Building.Can(Form.Road) || !heights.isCreated) return null;
            float half = Viaduct.HallX(plan), end = Viaduct.End(m_Site.Extra), least = Over.Nearest(plan);
            if (least > Over.Widest) return null;
            HallGround(ref heights, line, plan, 0f, out float top, out _);
            float? before = m_Site.Floor;
            m_Site.Floor = top;
            Site.Thing there;
            try { there = m_Site.InHall(line, plan, end); } finally { m_Site.Floor = before; }
            if (there != Site.Thing.Road) return null;
            m_OverOff = !Settings.OverRoad;         // looked at all the same, to say what is missing
            m_OverShort = Along(line, plan) < LeastAlong;       // a road that only crosses: a usual hall, beside it
            if (!m_OverShort) if (m_More.Count > 0 || !float.IsNaN(m_Trying)) { m_OverAlone = true; return null; }
            // everything on the ground from one side to the other, looked up once
            List<(Colossal.Mathematics.Bezier4x3 Line, float Half, bool Track)> streets = m_Site.Streets(line, Over.Widest + 10f, math.max(45f, end + 4f));
            float3 Map(float x, float y, float z) { float3 p = F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z)))); p.y = y; return p; }
            float Earth(float x, float z) => TerrainUtils.SampleHeight(ref heights, Map(x, 0f, z));
            float middle = line.Origin.Y, down = math.floor((ModernStation.Deck(line, m_Site.Extra) - ModernStation.GoodRoom) * 10f) / 10f;     // the floor, from the track
            float hung = floor = middle + down;
            // the highest one below the tracks: there may be a raised road over the one on the ground, and where it is as high as the floor there is no room either
            float high = top;
            for (float x = -half; x <= half; x += 2f)
                for (float z = -end; z <= end; z += 2f)
                    foreach (var s in streets) if (Site.Under(s.Line, s.Half, Map(x, top, z), out float y) && y > top - Site.UnderTrack && y < math.max(top + Site.UnderTrack, middle - 2f)) high = math.max(high, y + (s.Track ? OverTracks : 0f));
            if (floor - high < Over.Least) { m_OverLack = Over.Least - (floor - high); return null; }
            if (m_OverShort) return null;

            bool Clear(float x, float z, float around)
            {
                // nothing from the ground up to the floor, however high the highest one below the hall is
                float3 at = Map(x, high, z);
                float from = math.min(high, TerrainUtils.SampleHeight(ref heights, at)) - Site.UnderTrack, to = math.max(high + Site.UnderTrack, hung + 2f);
                foreach (var s in streets) if (Site.Under(s.Line, s.Half + around, at, out float y) && y > from && y < to) return false;
                return true;
            }
            // a raised road over the pavement, which a column, a lift or a stair there would go through; "to": how high that is there
            bool Passes(float x, float z, float around, float foot, float to)
            {
                foreach (var s in streets) if (Site.Under(s.Line, s.Half + around, Map(x, high, z), out float y) && y > foot + Site.UnderTrack && y < to) return true;
                return false;
            }
            var beams = new List<float> { -Over.BeamZ, Over.BeamZ };
            if (m_Site.Extra > 6f) { beams.Add(1.5f - end); beams.Add(end - 1.5f); }
            // the nearest place on a side: for the columns alone, or for the stair and its square as well
            float Reach(int side, bool exit, float? level, out float street)
            {
                street = 0f;
                for (float r = math.ceil(least * 2f) / 2f; r <= Over.Widest; r += 0.5f)
                {
                    bool fine = true;
                    foreach (float z in beams) fine = fine && Clear(side * r, z, 0.8f) && hung - Earth(side * r, z) > 4f;
                    if (!fine) continue;
                    if (exit)
                    {
                        float foot = Over.SquareZ(down, down - (hung - high)) - 2.5f;
                        street = level ?? Earth(side * r, foot);
                        float low = Over.SquareZ(down, street - middle), from = low - 8f;
                        for (float z = from; z <= Well.GateZ + 2f && fine; z += 1.5f) for (float x = r + 0.2f; x <= r + 8.6f && fine; x += 1.4f) fine = Clear(side * x, z, 0f);
                        if (!fine) continue;
                        foreach (float z in new[] { low - 7f, low + 4f, 0f, Well.GateZ }) foreach (float x in new[] { r + 1f, r + 7.5f }) fine &= math.abs(Earth(side * x, z) - street) < (level == null && z < 0f ? 1.6f : OverUneven);
                    }
                    foreach (float z in beams) fine &= !exit || Earth(side * r, z) - street > -1.3f;
                    if (!fine) continue;
                    var places = new List<float3>();
                    foreach (float z in beams) places.Add(Map(side * r, high, z));
                    if (exit) for (float z = Over.SquareZ(down, street - middle) - 8f; z <= Well.GateZ + 2f; z += 2f) for (float x = r + 0.5f; x <= r + 8.5f; x += 2f) places.Add(Map(side * x, high, z));
                    if (!m_Site.Built(places)) return r;
                }
                return float.NaN;
            }
            // the same on the pavement of the road: the columns along the kerb, the stair beside them, nothing beyond the road
            Site.Pavements pavements = Working.Unseen != null ? m_Site.PavementsOf(line, Over.Widest + 10f, math.max(45f, end + 8f), high) : null;
            float Walk(int side, bool exit, float? level, out float street, out float wide)
            {
                street = wide = 0f;
                if (pavements == null || !pavements.Any) return float.NaN;
                foreach (Site.Pavement first in pavements.At(side, exit ? Over.FootZ(down, down - (hung - high)) - 2f : beams[0]))
                {
                    street = level ?? first.Height;
                    if (exit && math.abs(first.Height - street) > OverStep) continue;
                    float foot = Over.FootZ(down, street - middle), inner = first.Inner, outer = first.Outer;
                    var at = new List<float>();
                    if (exit) for (float z = foot - 5.5f; z < Over.LiftEnd + 1f; z += 1.5f) at.Add(z);
                    foreach (float z in beams) { at.Add(z - 0.6f); at.Add(z + 0.6f); }
                    bool fine = true;
                    foreach (float z in at)
                    {
                        Site.Pavement? next = null;
                        foreach (Site.Pavement p in pavements.At(side, z)) if (math.abs(p.Inner - first.Inner) < 1.5f && (next == null || math.abs(p.Inner - first.Inner) < math.abs(next.Value.Inner - first.Inner))) next = p;
                        float off = next == null ? float.MaxValue : math.abs(next.Value.Height - street);
                        if (off > (!exit ? 1.2f : z < foot + 1f ? OverStep : math.abs(z - Over.LiftZ) < 1.5f ? 0.45f : 1.2f)) { fine = false; break; }
                        inner = math.max(inner, next.Value.Inner);
                        outer = math.min(outer, next.Value.Outer);
                    }
                    if (!fine) continue;
                    float r = math.ceil(math.max(inner + Over.Kerb, exit ? Over.NearestWalk(plan) : least) * 10f - 0.05f) / 10f;
                    wide = math.min(Over.MostWalk, math.floor((outer - r + Over.Kerb) * 10f + 0.05f) / 10f);
                    if (r > Over.Widest || (exit ? !Over.Room(r, wide, plan) : wide < Over.LeastPost)) continue;
                    var places = new List<float3>();
                    foreach (float z in at) { places.Add(Map(side * r, high, z)); if (exit) places.Add(Map(side * (r + wide - 1f), high, z)); }
                    foreach (float z in beams) fine &= !Passes(side * r, z, 0.5f, street, hung + 2f);
                    if (exit)
                    {
                        fine &= !Passes(side * math.max(r + 0.9f, half + 1.35f), Over.LiftZ, 1.1f, street, hung + 3f);
                        for (float z = foot; z < Over.LiftZ && fine; z += 1.5f) fine = !Passes(side * (r + 1.7f), z, 1.6f, street, math.lerp(street, hung, math.saturate((z - foot) / (Over.Begin - foot))) + 4f);
                    }
                    if (fine && !m_Site.Built(places)) return r;
                }
                wide = 0f;
                return float.NaN;
            }
            float Either(int side, bool exit, float? level, out float street, out float wide)
            {
                float r = Walk(side, exit, level, out street, out wide);
                return float.IsNaN(r) ? Reach(side, exit, level, out street) : r;
            }
            float right = Either(1, true, null, out float streetRight, out float walkRight), left = Either(-1, true, null, out float streetLeft, out float walkLeft);
            m_OverSides = float.IsNaN(right) && float.IsNaN(left);
            if (m_OverSides) return null;
            front = float.IsNaN(left) ? 1 : float.IsNaN(right) ? -1 : m_Prefer != 0 ? m_Prefer : walkRight > 0f != walkLeft > 0f ? walkRight > 0f ? 1 : -1 : right <= left ? 1 : -1;
            float ground = front > 0 ? streetRight : streetLeft, own = front > 0 ? right : left, ownWalk = front > 0 ? walkRight : walkLeft;
            float other = Either(-front, true, ground, out _, out float otherWalk);
            back = !float.IsNaN(other);
            if (!back) other = Either(-front, false, null, out _, out otherWalk);
            if (float.IsNaN(other)) { m_OverSides = true; front = 0; return null; }
            m_NoExit = ("道路の脇に、階段と広場の場所がありません", En("there is no room beside the road for the stairs and plaza"));
            var over = new Over(ground - middle, front > 0 ? own : other, front > 0 ? other : own, front > 0 ? ownWalk : otherWalk, front > 0 ? otherWalk : ownWalk);
            if (over.Fits(down, plan))
            {
                if (!m_OverOff) return over;
                front = 0;
                return null;
            }
            if (down - over.Street > Over.Most) m_OverHigh = down - over.Street - Over.Most;
            else m_OverLack = math.max(0.1f, Over.Least - (down - over.Street));
            front = 0;
            return null;
        }

        private (string Ja, string En) m_OverNeeds;     // what it would take to build over the road that is in the way of the hall; (null, null) = nothing would do, or there is none
        private bool m_OverSaid;

        /// <summary>From what FindOver has just found. In English every sentence begins with a space.</summary>
        private (string, string) OverNeeds()
        {
            float more = math.ceil((m_OverLack + 0.05f) * 2f) / 2f;        // what is laid is never as exact as this
            string ja = "", en = "";
            if (m_OverAlone) { ja = "道路の上に駅舎を作る場合は、駅舎や改札口をもう 1 か所付けることはできません（右クリックで取り消せます）。"; en = En(" If the hall is over the road, you cannot add another hall or ticket gates (right-click to undo)."); }
            else if (m_OverShort)
            {
                ja = "道路の上に駅舎を作るには、駅の長さの半分以上が道路に沿っている必要があります。"; en = En(" To build the hall over the road, at least half of the station must run along it.");
                if (m_OverLack > 0f) { ja += $"線路もあと {more:0.0} m 高くする必要があります。"; en += En($" The track must also be {more:0.0} m higher."); }
            }
            else if (m_OverLack > 0f) { ja = $"線路をあと {more:0.0} m 高くすると、道路の上に駅舎を作れます。"; en = En($" Raise the track by {more:0.0} m to build the hall over the road."); }
            else if (m_OverHigh > 0f) { float less = math.ceil((m_OverHigh + 0.05f) * 2f) / 2f; ja = $"線路をあと {less:0.0} m 低くすると、道路の上に駅舎を作れます。"; en = En($" Lower the track by {less:0.0} m to build the hall over the road."); }
            else if (m_OverSides) { ja = "道路の上に駅舎を作るには、幅 3.3 m 以上の歩道か、道路の脇に幅 9 m ほどの平らな空き地が必要です（反対側にも柱を立てる場所が必要）。"; en = En(" To build the hall over the road, you need a sidewalk at least 3.3 m wide or a flat, empty strip of land about 9 m wide beside the road (plus room for columns on the other side)."); }
            if (m_OverOff && ja.Length == 0) { ja = "「道路の上に駅舎を作る」をオンにしてください。"; en = En(" Turn on \"Station hall over a road\"."); }
            else if (m_OverOff) { ja += "「道路の上に駅舎を作る」もオンにしてください。"; en += En(" Also turn on \"Station hall over a road\"."); }
            return ja.Length == 0 ? default : (ja, en);
        }

        /// <summary>A road where the hall or its plaza would be: what can be done about it, all in one. False = nothing but another place.</summary>
        private bool RefuseOver()
        {
            if (m_OverNeeds.Ja == null) return false;
            bool long_ = m_Site.Extra > 0f;
            Refuse("駅舎の下を、道路か線路が通っています。" + m_OverNeeds.Ja + (long_ ? "または、駅の位置をずらすか、「駅舎の長さ」を短くしてください" : "または、駅の位置をずらしてください"),
                En("A road or track runs under the station hall.") + m_OverNeeds.En + (long_ ? En(" Alternatively, move the station or reduce \"Hall length\"") : En(" Alternatively, move the station")));
            return m_OverSaid = true;
        }

        /// <summary>"placed": the side the usual hall got, 0 = there is none.</summary>
        private void TellOver(Over over, int front, bool back, int placed)
        {
            if (over != null)
            {
                Tell("道路の上に駅舎を作ります。" + (back ? "両側の歩道から" : "片側の歩道から") + "、階段とエレベーターで上がれます", En("The hall will be built over the road, with stairs and elevators up from ") + (back ? En("both sidewalks") : En("the sidewalk on one side")), TooltipColor.Success);
                int beside = (over.OnWalk(front) ? 0 : 1) + (back && !over.OnWalk(-front) ? 1 : 0);
                if (beside == 1 && back) Tell("注意：片側の歩道には階段が収まらないので、その側の階段は道路の脇に作ります（そこには建物が建ちません）", En("Note: on one side, the stairs do not fit on the sidewalk, so they go beside the road (no buildings can be placed there)"), TooltipColor.Warning);
                else if (beside > 0) Tell("注意：歩道に階段が収まらないので、道路の脇に作ります（そこには建物が建ちません）", En("Note: the stairs do not fit on the sidewalk, so they go beside the road (no buildings can be placed there)"), TooltipColor.Warning);
                if (Settings.Tower > 0 && m_Classic == null) Tell("道路の上の駅舎には「駅の上のビル」を付けられません", En("A hall over a road cannot have a \"Building above the station\""), TooltipColor.Warning);
                if (Settings.Mall > 0 && m_Classic == null) Tell("道路の上の駅舎には、駅前のビルや広場を付けられません", En("A hall over a road cannot have a store building or plaza in front of it"), TooltipColor.Warning);
            }
            else if (m_OverNeeds.Ja != null && !m_OverSaid && !m_FreeLater && placed == 0) Tell(m_OverNeeds.Ja, m_OverNeeds.En.TrimStart(), TooltipColor.Error);      // refused for something else; if not, see Clear
        }

        /// <summary>From the lot at the foot of the stair to the road it looks at.</summary>
        private float OverToRoad(StationShape shape)
        {
            if (shape.Over.OnWalk(shape.Front)) return 0f;       // it is on it
            var ways = new Walkways(shape);
            float3 edge = F(ways.ToMap(new V3(0f, 0f, Walkways.LotDepth * 4f))), inside = F(ways.ToMap(new V3(0f, 0f, 0f)));
            return m_Site.ToRoad(edge, math.normalizesafe(edge.xz - inside.xz), true);
        }

        private void DrawOver(Paint buffer, StationShape.Section o)
        {
            Alignment line = o.Bent;
            Over over = o.Spec.Over;
            float end = Viaduct.End(o.Spec.Extra), half = Viaduct.HallX(o.Plan);
            Band(buffer, line, 0f, -end, end, half * 2f, m_Allowed ? s_Building : BadHall, o.Floor);
            foreach (int side in new[] { o.Front, -o.Front })
            {
                if (side != o.Front && !o.Back) break;
                float x0 = over.StairIn(side), x1 = over.StairOut(side), bridge = over.BridgeEnd(side, o.Plan), foot = Over.FootZ(o.Floor, over.Street), low = Over.SquareZ(o.Floor, over.Street);
                Band(buffer, line, side * (half + bridge) / 2f, Over.Begin, Well.GateZ + 1.75f, bridge - half, m_Allowed ? s_Entry : BadHall, o.Floor);
                Band(buffer, line, side * (x0 + x1) / 2f, foot, Over.Begin, x1 - x0, m_Allowed ? s_Entry : BadHall, over.Street);
                if (over.OnWalk(side)) { float lift = over.LiftX(side, o.Plan); Band(buffer, line, side * lift, Over.LiftZ - 1.3f, Over.LiftEnd, 2.3f, m_Allowed ? s_Entry : BadHall, over.Street); }
                else Band(buffer, line, side * over.SquareX(side), low - Walkways.LotWidth * 4f, low + Walkways.LotWidth * 4f, Walkways.LotDepth * 8f, m_Allowed ? s_Square : Bad, over.Street);
            }
        }
    }
}
