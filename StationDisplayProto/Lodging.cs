using System;
using System.Collections.Generic;
using Colossal.Mathematics;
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
    /// The tool for a building that is a whole station of another maker (see Guest). It is as long as its model, is made for one double track and for
    /// one height, and its exits are where they are: so there is nothing to choose, only to see whether the place will do.
    /// </summary>
    public partial class StationToolSystem
    {
        private const float GuestUneven = 1f;       // between the grounds of its exits
        private const float GuestRadius = 120f, GuestSlope = 0.02f;

        /// <summary>In place of Judge.</summary>
        private void JudgeGuest(TrackPath.Point a, TrackPath.Point b, string asset)
        {
            m_Allowed = false;
            m_Alone = true;
            m_Shape = null;
            m_Worst.Clear();
            m_Form = Form.None;
            m_Head = m_AtEnd = m_Turned = m_Dug = m_OnGround = m_Slope = m_ToGround = m_TooLong = m_Small = m_HasHall = m_ByHand = false;
            m_Entry = m_SlopeEntry = 0;
            m_Bridge = 0f;
            m_Banks = null;
            m_Spots = m_MoreSpots = Array.Empty<Spot>();
            m_More.Clear();
            m_Trying = float.NaN;
            m_Bare.Clear();
            m_Others.Clear();
            m_CutsAt.Clear();
            m_Site.Extra = 0f;
            m_Site.Floor = null;
            m_Site.Street = null;
            m_First = new Place(0f, Kind.Under);
            m_Seen = "a station of another maker";
            m_Way.Clear();

            Guest g = Guests.Measure(asset, out string trouble);
            if (g == null)
            {
                Tell(Guests.Find(asset) == null ? $"この駅のデザインの元になる建物「{asset}」が、ゲームに読み込まれていません。その MOD をプレイセットに入れて有効にしてください"
                    : $"建物「{asset}」は駅舎として使えません（{trouble}）", Guests.Find(asset) == null ? En($"The building \"{asset}\" this station design is based on is not loaded; add its mod to your playset and enable it") : En($"The building \"{asset}\" cannot be used as a station hall ({trouble})"), TooltipColor.Error);
                return;
            }
            if (!m_Path.Find(a, b, m_Way, out Entity junction, out TrackPath.Kind worst))
            {
                m_Way.Clear();
                Tell("始点と終点が、なめらかな一続きの線路でつながっていません", En("No smooth track connects the start and the end"), TooltipColor.Error);
                return;
            }
            float all = 0f;
            foreach (Bezier4x3 c in m_Way) all += MathUtils.Length(c.xz);
            bool cut = Shorten(g.Length);
            if (all < g.Length - 0.5f)
            {
                Tell($"このデザインの駅には、{g.Length:0} m の線路が必要です（今は {all:0} m）。終点をあと {math.ceil(g.Length - all):0} m 先にしてください", En($"This station design needs {g.Length:0} m of track (now {all:0} m); move the end point {math.ceil(g.Length - all):0} m farther"), TooltipColor.Error);
                return;
            }
            if (worst != TrackPath.Kind.Fine) { TellKind(worst); return; }
            if (junction != Entity.Null) { TellSwitch(); return; }

            List<V3> points = Points();
            Survey survey = m_Site.Look(new Alignment(points), out List<Entity> nets);
            List<Survey.Run> tracks = survey.Tracks(false, own: m_Path.Half);
            if (tracks.Count == 1) { List<Survey.Run> beside = survey.Tracks(true); if (beside.Count == 2) tracks = beside; }      // two single ones, as near to each other as those of a double track
            List<V3> clicked = points;
            Layout plan = tracks.Count == 2 ? survey.Plan(tracks, true, ref points) : null;
            if (plan != Layout.Double)
            {
                Tell(tracks.Count == 1 ? "このデザインの駅は複線用です（今の線路は単線）" : "このデザインの駅は、線路の間隔が 4 m の複線にだけ使えます", tracks.Count == 1 ? En("This station design is for double track (this is single track)") : En("This station design works only on double track with a track spacing of 4 m"), TooltipColor.Error);
                return;
            }
            Alignment line = new Alignment(points);
            if (points != clicked) survey = m_Site.Look(line, out nets);
            bool[] subway = Rail.Kinds(EntityManager, survey, plan, nets);
            bool metro = subway != null && Array.IndexOf(subway, false) < 0;
            m_Shape = new StationShape(Settings.LookMark, points, plan: plan);
            m_Allowed = true;

            // the ground at its exits, and how far from the tracks their squares can be
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) { m_Allowed = false; return; }
            float middle = line.Origin.Y;
            float3 Map(float x, float z) => F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z))));
            float Earth(float x, float z) => TerrainUtils.SampleHeight(ref heights, Map(x, z));
            List<(Bezier4x3 Line, float Half, bool Track)> streets = m_Site.Streets(line, Over.Widest + 12f, line.Length / 2f);
            bool Street(float x, float z, float y, float around) { float3 p = Map(x, z); p.y = y; foreach (var s in streets) if (Site.Covers(s.Line, s.Half + around, p, out _)) return true; return false; }
            string Where(int side) => Mod.Japanese ? (side > 0 != m_Turned ? "進む向きの右側" : "進む向きの左側") : side > 0 != m_Turned ? En("on the right in the direction of travel") : En("on the left in the direction of travel");

            float sum = 0f, lowest = float.MaxValue, highest = float.MinValue;
            foreach (var (p, way) in g.Exits) { float y = Earth(p.X, Guest.SquareZ((p, way))); sum += y; lowest = math.min(lowest, y); highest = math.max(highest, y); }
            float ground = sum / g.Exits.Count, up = middle - ground, wanted = -g.Ground;
            m_Above = up;
            m_Site.Floor = ground;
            m_Seen += $", {up:0.0} m above the ground at its exits, {lowest - ground:0.0} to {highest - ground:+0.0} m";
            foreach (var (p, _) in g.Exits)
            {
                float here = middle + line.Rise(p.Z) - ground;
                if (math.abs(here - wanted) <= Guest.Give) continue;
                Refuse($"このデザインの駅は、線路が地面から {wanted - Guest.Give:0.0}〜{wanted + Guest.Give:0.0} m の高さにある所で使えます（ここは {here:0.0} m）", En($"This station needs a track {wanted - Guest.Give:0.0} to {wanted + Guest.Give:0.0} m above the ground (here {here:0.0} m)"));
                break;
            }
            if (m_Allowed && highest - lowest > GuestUneven)
                Refuse($"出入口の場所の地面に {highest - lowest:0.0} m の高低差があります（{GuestUneven:0.0} m まで）。ならしてください", En($"The ground at the entrances differs in height by {highest - lowest:0.0} m (at most {GuestUneven:0.0} m); level it"));

            // people come down there: none of these ways may end on a road
            var stairs = new List<float3>();
            int blocked = 0;
            foreach (Walkways.Way w in g.Ways)
                for (int i = 0; i <= 8; i++)
                {
                    float t = i / 8f, u = 1f - t;
                    V3 p = w.A * (u * u * u) + w.B * (3f * u * u * t) + w.C * (3f * u * t * t) + w.D * (t * t * t);
                    if (g.Fit(p, ground - middle - line.Rise(p.Z)).Y + middle + line.Rise(p.Z) - ground > 4.5f) continue;
                    float3 q = Map(p.X, p.Z);
                    q.y = ground;
                    stairs.Add(q);
                    if (blocked == 0 && Street(p.X, p.Z, ground, 0.5f)) blocked = p.X > 0f ? 1 : -1;
                }
            if (blocked != 0) Refuse($"{Where(blocked)}で、駅舎の階段が道路や線路の上に下りてしまいます。もっと細い道路にするか、位置をずらしてください", En($"The hall's stairs come down onto a road or track {Where(blocked)}; use a narrower road or move the station"));
            else if (m_Allowed && m_Site.Built(stairs)) Refuse("駅舎の階段が下りる場所に建物があります", En("A building stands where the hall's stairs come down"));

            float Reach(int side, out bool road)
            {
                road = false;
                var (least, most) = g.Reach(side);
                List<(V3 P, int Way)> exits = g.On(side);
                for (float r = least; r <= most + 0.01f; r += 0.5f)
                {
                    var places = new List<float3>();
                    bool fine = true;
                    void Lot(float z0, float z1)
                    {
                        for (float z = z0; z <= z1 + 0.01f && fine; z += (z1 - z0) / math.ceil((z1 - z0) / 1.5f))
                            for (float x = r + 0.7f; x <= r + 8.4f && fine; x += 1.5f)
                            {
                                float3 p = Map(side * x, z);
                                p.y = ground;
                                places.Add(p);
                                if (Street(side * x, z, ground, 0f)) fine = false;
                            }
                    }
                    for (int i = 0; i < exits.Count; i++)
                    {
                        float z = Guest.SquareZ(exits[i]);
                        if (i == 0) Lot(z - Walkways.LotWidth * 4f, z + Walkways.LotWidth * 4f); else Lot(z - 3f, z + 3f);
                    }
                    if (!fine) { road = true; continue; }
                    if (m_Site.Built(places)) { road = false; continue; }
                    return r;
                }
                return float.NaN;
            }
            float right = 0f, left = 0f;
            foreach (int side in new[] { 1, -1 })
            {
                if (g.On(side).Count == 0) continue;
                float r = Reach(side, out bool road);
                if (float.IsNaN(r))
                {
                    if (blocked == 0) Refuse($"{Where(side)}の出入口の前に、{(road ? "道路や線路" : "建物")}があります（16 m × 8 m の広場の場所が必要）", En($"{(road ? En("A road or track") : En("A building"))} is in front of the entrance {Where(side)} (the plaza needs 16 m × 8 m of clear space)"));
                    r = g.Reach(side).Least;
                }
                if (side > 0) right = r; else left = r;
            }
            bool both = right > 0f && left > 0f;
            var over = new Over(ground - middle, right > 0f ? right : left, left > 0f ? left : right);
            float floor = math.clamp(math.round((g.Low + 1.5f) * 10f) / 10f, -Viaduct.Most, -Viaduct.Least);
            StationShape Make(int front) => new StationShape(Settings.LookMark, points, front, both, floor: floor, plan: plan, inside: true, subway: subway, over: over, guest: g);
            m_Shape = Make(right > 0f ? 1 : -1);
            float road1 = OverToRoad(m_Shape);
            if (both) { StationShape other = Make(-1); float road2 = OverToRoad(other); if (road2 < road1) { m_Shape = other; road1 = road2; } }
            bool under = false;
            for (float z = line.Z0 + 5f; z < line.Z1 && !under; z += 5f) under = Street(0f, z, ground, 0f);
            m_Form = under ? Form.Road : Form.Elevated;

            string curve = line.Straight || math.abs(line.Radius) > 5000f || line.Radius == 0f ? (Mod.Japanese ? "直線" : En("straight")) : Mod.Japanese ? $"最小半径 {math.abs(line.Radius):0} m" : En($"tightest radius {math.abs(line.Radius):0} m");
            Tell($"長さ {line.Length:0} m{(cut ? "（このデザインの駅の長さ）" : "")}　{curve}　勾配 {math.abs(line.Slope) * 1000f:0.0} ‰", En($"Length {line.Length:0} m{(cut ? En(" (the length of this station design)") : "")}, {curve}, slope {math.abs(line.Slope) * 100f:0.0}%"));
            string cars = TrainLengths.Guide(line.Length, metro);
            Tell(cars, cars);
            m_Plan = $"PlanKind\t{(Mod.Japanese ? $"{(under ? "高架・道路の上" : "高架駅")}（高さ {up:0.0} m）{(subway == null ? "" : "（地下鉄）")}" : En($"Elevated station{(under ? En(" over a road") : "")} (height {up:0.0} m){(subway == null ? "" : En(" (subway)"))}"))}\nPlanLength\t{line.Length:0} m\nPlanCurve\t{curve} ／ {math.abs(line.Slope) * 1000f:0.0} ‰\nPlanPlatforms\t"
                + (Mod.Japanese ? $"{g.Waiting.Count} 面 2 線" : En($"Platforms: {g.Waiting.Count}, tracks: 2")) + $"\nPlanTrains\t{TrainLengths.Short(line.Length, metro)}\nPlanHall\t{(Mod.Japanese ? "駅舎の形のまま" : En("Original hall shape"))}\nPlanExits\t{(Mod.Japanese ? $"{g.Exits.Count} か所" : "" + g.Exits.Count)}";

            float tightest = 0f, steepest = 0f;
            for (float z = line.Z0; z <= line.Z1; z += 2f) { tightest = math.max(tightest, math.abs(line.Curvature(z))); steepest = math.max(steepest, math.abs(line.Grade(z))); }
            if (tightest * GuestRadius > 1f) Refuse($"カーブが急すぎます（半径 {1f / tightest:0} m、このデザインの駅は {GuestRadius:0} m 以上）", En($"Curve too tight (radius {1f / tightest:0} m, at least {GuestRadius:0} m for this station)"));
            if (steepest > GuestSlope) Refuse($"坂が急すぎます（{steepest * 1000f:0} ‰、このデザインの駅は {GuestSlope * 1000f:0} ‰ まで）", En($"Too steep ({steepest * 100f:0.0}%, at most {GuestSlope * 100f:0.0}% for this station)"));
            if (tightest * GuestRadius > 1f) { ShowWorst(line, Survey.Half(plan), TrackRules.Places(line, line.Length, GuestRadius, false)); TellWorst(); }
            if (m_Site.Switches(survey, plan, nets, m_Path)) { m_Allowed = false; TellSwitch(); }
            if (survey.InTheWay(plan)) Refuse("駅に入らない別の線路が、ホームに重なります。駅か線路をずらしてください", En("A track not in the station overlaps a platform; move the station or that track"));
            if (m_Allowed && road1 > StreetReach) Tell($"注意：道路が出入口の広場から {(road1 > 90f ? "遠すぎます" : $"{road1:0} m 離れています")}。作った後に、小道の先を歩道や道路につないでください", En("Note: the road is too far from the plaza at the entrance. After building the station, connect the end of the path to a sidewalk or road"), TooltipColor.Warning);
            if (m_Site.UnderStation(m_Shape.Bent, plan, false)) Tell("注意：建物と重なっています", En("Note: it overlaps a building"), TooltipColor.Warning);
            CheckForm();
        }

        /// <summary>The model's outline, its platforms, and the squares before its exits.</summary>
        private void DrawGuest(OverlayRenderSystem.Buffer buffer)
        {
            Guest g = m_Shape.Guest;
            Alignment line = m_Shape.Bent;
            Over over = m_Shape.Over;
            foreach (V3[] area in g.Waiting)
            {
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                foreach (V3 p in area) { x0 = math.min(x0, p.X); x1 = math.max(x1, p.X); z0 = math.min(z0, p.Z); z1 = math.max(z1, p.Z); }
                Band(buffer, line, (x0 + x1) / 2f, z0, z1, x1 - x0, m_Allowed ? s_Good : Bad);
            }
            // the floor between the street and the platforms, as far as people walk there
            float half = 0f, from = 0f, to = 0f;
            foreach (Walkways.Way w in g.Ways) foreach (V3 p in new[] { w.A, w.D }) if (p.Y < -2f && p.Y > g.Ground + 4f) { half = math.max(half, math.abs(p.X)); from = math.min(from, p.Z); to = math.max(to, p.Z); }
            if (half > 0f) Band(buffer, line, 0f, from, to, half * 2f, m_Allowed ? s_Building : BadHall, over.Street);
            foreach (int side in new[] { 1, -1 })
            {
                List<(V3 P, int Way)> exits = g.On(side);
                for (int i = 0; i < exits.Count; i++)
                {
                    float z = Guest.SquareZ(exits[i]), wide = i == 0 && side == m_Shape.Front ? Walkways.LotWidth * 4f : 3f;
                    Band(buffer, line, side * (over.Reach(side) + Over.Lot + Walkways.LotDepth * 4f), z - wide, z + wide, Walkways.LotDepth * 8f, m_Allowed ? s_Entry : BadHall, over.Street);
                }
            }
        }
    }
}
