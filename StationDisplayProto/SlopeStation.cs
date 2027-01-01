using System.Collections.Generic;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Stations on a slope, where the tracks lie on the ground at one place and high over it at another. The first way in can be at either:
    /// a hall under the tracks where they are high, or what is chosen for stations on the ground where they are low. Where the ground falls
    /// away beyond a way in on the ground, the platforms go on upon columns (StationStudio.Slope).
    /// </summary>
    public partial class StationToolSystem
    {
        private bool m_Slope;           // the tracks are of that kind
        private bool m_OnGround;        // and the first way in is on the ground
        private int m_SlopeEntry;       // what it is there, as m_Entry
        private float m_FirstWall;      // how far down the walls of its platforms go
        private readonly List<StationShape.Hall> m_Bare = new List<StationShape.Hall>();        // the parts on columns without a way in

        /// <summary>A part of the station is above the ground, wherever its first hall is.</summary>
        private bool Raised => m_Site.Floor != null || m_OnGround;

        private List<StationShape.Hall> MoreParts()
        {
            List<StationShape.Hall> r = m_Others.ConvertAll(o => o.Hall);
            r.AddRange(m_Bare);
            return r;
        }

        /// <summary>How far the ground is below the tracks and the platforms at z, and the most it is above them.</summary>
        private static float Drop(ref TerrainHeightData heights, Alignment line, Layout plan, float z, out float above)
        {
            float low = float.MinValue, high = float.MinValue;
            void At(ref TerrainHeightData h, float x)
            {
                float d = EarthOver(ref h, line, x, z);
                low = math.max(low, -d);
                high = math.max(high, d);
            }
            foreach (float x in plan.Tracks) At(ref heights, x);
            foreach (Layout.Platform p in plan.Platforms) At(ref heights, p.Island ? p.Middle : p.Left >= 0 ? p.X1 : p.X0);
            above = high;
            return low;
        }

        /// <summary>Is the ground around a way in on the ground near enough to the tracks, as far as it needs the platforms?</summary>
        private Spot Even(ref TerrainHeightData heights, Alignment line, Layout plan, float z, float down, float up)
        {
            if (math.abs(EarthOver(ref heights, line, 0f, z)) > MaxOffGround) return Spot.Between;
            for (float d = -down; d < up + 3f; d += 3f)
            {
                float drop = Drop(ref heights, line, plan, math.clamp(z + math.min(d, up), line.Z0, line.Z1), out float above);
                if (drop > Slope.Most) return Spot.Falls;
                if (above > MaxOffGround) return Spot.Between;
            }
            return Spot.Fine;
        }

        private float GroundSide(List<V3> points, Layout plan) => m_SlopeEntry == 0 ? LeastSide(points, plan, false) : m_SlopeEntry == 1 ? ModernStation.SideOf(m_Ahead) : ModernStation.GateSide;

        /// <summary>Can the first way in stand on the ground here? "least": metres of platform it needs to both sides.</summary>
        private Spot LookOnGround(ref TerrainHeightData heights, Alignment line, Layout plan, float least, float z)
        {
            if (line.Length / 2f - math.abs(z) < least) return Spot.End;
            Spot even = Even(ref heights, line, plan, z, least, least);
            if (even != Spot.Fine) return even;
            if (m_SlopeEntry != 0 && -EarthOver(ref heights, line, 0f, z) > ModernStation.GateLow(m_PlatformTop) + 0.3f) return Spot.Steps;
            return Look(ref heights, line, plan, false, least, z);
        }

        /// <summary>The nearest place on the ground to the middle, when there is none for a hall under the tracks.</summary>
        private bool WhereGround(Alignment line, Layout plan, List<V3> points, float high, out float there)
        {
            there = high;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated || line.Length < TrackRules.MinLength) return false;
            if (!OwnHouse && High(ref heights, line, high) && Look(ref heights, line, plan, true, LeastSide(points, plan, true), high) is Spot spot && (spot == Spot.Fine || spot == Spot.Stairs)) return false;
            float least = GroundSide(points, plan);
            for (float d = 0f; line.Length / 2f - d >= least; d += SpotStep)
                foreach (float z in d == 0f ? new[] { 0f } : new[] { d, -d })
                    if (LookOnGround(ref heights, line, plan, least, z) == Spot.Fine) { there = z; return true; }
            return false;
        }

        /// <summary>The first way in stands at "along"; is that on the ground of a slope?</summary>
        private bool OnGround(Alignment line, float along)
        {
            if (!m_Slope) return false;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            return heights.isCreated && !High(ref heights, line, along) && math.abs(EarthOver(ref heights, line, 0f, along)) <= MaxOffGround;
        }

        /// <summary>As Ground, for a first way in on the ground of a slope.</summary>
        private bool GroundOfSlope(ref TerrainHeightData heights, Alignment line, Layout plan)
        {
            float deepest = 0f, highest = 0f;
            for (float z = line.Z0; z < line.Z1 + 3f; z += 3f)
            {
                deepest = math.max(deepest, Drop(ref heights, line, plan, math.min(z, line.Z1), out float above));
                highest = math.max(highest, above);
            }
            m_ToGround = true;
            m_Above = deepest;
            m_Seen += $", on a slope, the way in on the ground, elsewhere {deepest:0.0} m down and {highest:0.0} m up";
            if (highest > MaxOffGround)
            {
                Refuse($"線路の所に、線路より {highest:0.0} m 高い地面があります。地面をならすか、場所をずらしてください", En($"Ground along the track is {highest:0.0} m higher than the track; level it or choose another place"));
                return false;
            }
            if (deepest > Slope.Falls) Tell($"斜面の駅：駅舎は地上側に置き、地面が低い所（最大 {deepest:0.0} m）のホームは柱で支えます", En($"On a slope: the hall is on the side at ground level, and the platforms stand on columns where the ground falls away (up to {deepest:0.0} m)"), TooltipColor.Success);
            else Tell($"斜面の駅：駅舎は地上側に置きます（地面は最大 {deepest:0.0} m 低くなります）", En($"On a slope: the hall is on the side at ground level; the ground falls away by up to {deepest:0.0} m"), TooltipColor.Success);
            return true;
        }

        /// <summary>Divides the platforms of a station on a slope between its ways in ("there", in order) and parts on columns: m_CutsAt, m_Bare and the walls.</summary>
        private void Divide(TerrainHeightData heights, List<V3> points, Alignment line, Layout half, List<Place> there)
        {
            var ways = new List<Slope.Way>();
            foreach (Place p in there) ways.Add(new Slope.Way { At = p.At, Under = p.Kind == Kind.Under, Down = Room(ref heights, line, p, half, -1), Up = Room(ref heights, line, p, half, 1) });
            List<Slope.Part> parts = Slope.Divide(ways, line.Z0, line.Z1, z => Drop(ref heights, line, half, z, out _), out int steep);
            for (int i = 1; i < parts.Count; i++) m_CutsAt.Add(parts[i].From);
            if (steep >= 0) Refuse("出入口のそばで、地面が急に下がりすぎています。場所をずらしてください", En("The ground falls away too steeply beside an entrance; choose another place"));
            foreach (Slope.Part p in parts)
            {
                if (p.Way >= 0)
                {
                    float at = there[p.Way].At;
                    if (at == m_First.At) m_FirstWall = p.Wall;
                    foreach (Other o in m_Others) if (o.At == at) o.Wall = p.Wall;
                    continue;
                }
                Layout plan = p.At == 0f ? half : half.Moved(p.At, OverExtra);
                if (plan == null)
                    try { plan = half.Moved(p.At, OverExtra, false); }
                    catch (System.ArgumentException) { }       // not even the platforms fit between the tracks there
                if (plan == null)
                {
                    Refuse("ホームを柱で支える所で、線路の間隔が狭すぎてホームが入りません。間隔を広げるか、場所をずらしてください", En("Where the platforms stand on columns, the tracks are too close together for a platform to fit. Move them further apart or choose another place"));
                    m_Others.Clear(); m_CutsAt.Clear(); m_Bare.Clear(); m_FirstWall = 0f;       // to show something
                    return;
                }
                Alignment bent = new Alignment(points, line.Length / 2f + p.At).With(plan);
                m_Bare.Add(new StationShape.Hall { Bare = true, Floor = -Viaduct.Least, At = p.At, Ground = Feet(bent, plan, bent.Origin.Y - Viaduct.Least, p.From - p.At, p.To - p.At, m_Posts, true) });
            }
        }
    }
}
