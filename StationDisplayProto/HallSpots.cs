using System;
using System.Collections.Generic;
using Game.Rendering;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Where along the station the hall stands. With both ends chosen, the places where it can stand are shown along the track; it follows
    /// the cursor there until a click sets it, and without a click it stays where the tool puts it. Places are counted from halfway
    /// along the station, towards the end (+) and towards the start (-).
    /// </summary>
    public partial class StationToolSystem
    {
        private enum Spot { Fine, End, Stairs, Bend, Low, High, Uneven, Gap, Between, Near, Steps, Deep, Falls, Broken, /* for two tracks that cross: */ Unknown, Over, Short, Far, Taken, Apart, Roof, Clash, /* a grand hall has its back at the platform, elsewhere */ Rear }

        private const float SpotStep = 2f;
        private static readonly Color s_Free = new Color(1f, 1f, 1f, .75f), s_NotFree = new Color(1f, .15f, .1f, .9f), s_NoHall = new Color(1f, .15f, .1f, .55f);

        private Spot[] m_Spots = Array.Empty<Spot>();       // the middle one is halfway along
        private (Entity, float, Entity, float, int) m_SpotsFor;
        private int m_SpotsAt;
        private bool m_SpotsHigh;               // the station is on a viaduct, at least in part

        private bool m_HasHall;                 // chosen by a click
        private float3 m_HallAt; private float m_HallKey;
        private bool m_HallUse;                 // the station is worked out with the hall there: chosen, or the place at the cursor
        private float3 m_HallNow; private float m_HallNowKey = float.NaN;
        private bool m_ByHand;                  // the station shown has its hall where the player wants it
        private bool m_Away;                    // the cursor has left the place where the end was clicked

        /// <summary>For the panel: the place of the hall is chosen.</summary>
        public bool HallChosen => FirstSet;

        private void ForgetHall()
        {
            ForgetGates();
            m_More.Clear();
            m_Trying = float.NaN;
            m_HasHall = false;
            m_Head = m_AtEnd = false;
            m_HallUse = false;
            m_HallNowKey = float.NaN;
            m_AimNow = m_HallAim = m_TryingAim = default;
            m_Toward = m_Flanks = 0;
            m_NoFlanks = default;
            m_ByHand = false;
        }

        /// <summary>Is this place on one of the station's own tracks? "along": which place for a hall that is.</summary>
        private bool OnStation(float3 at, out float along)
        {
            along = 0f;
            if (m_Shape == null || m_Spots.Length == 0) return false;
            Alignment line = m_Shape.Line;
            Layout plan = m_Shape.Plan;
            if (!new Survey(line).Locate(N(at), out float x, out float up, out float z) || math.abs(up) > 4f) return false;
            if (x < plan.At(plan.Tracks[0], z) - 4f || x > plan.At(plan.Tracks[plan.Tracks.Length - 1], z) + 4f) return false;
            along = Snap(z - line.Mid);
            return true;
        }

        /// <summary>The middle is easy to hit.</summary>
        private static float Snap(float d) => math.abs(d) < 3f ? 0f : math.round(d / SpotStep) * SpotStep;

        private Spot At(float along)
        {
            Spot[] spots = FirstSet ? m_MoreSpots : m_Spots;
            int i = (int)math.round(along / SpotStep) + spots.Length / 2;
            return i < 0 || i >= spots.Length ? Spot.End : spots[i];
        }

        /// <summary>The nearest place where the hall can stand; false = nowhere.</summary>
        private bool Nearest(float along, out float there)
        {
            there = Snap(along);
            int at = (int)math.round(there / SpotStep) + m_Spots.Length / 2;
            if (at >= 0 && at < m_Spots.Length && m_Spots[at] == Spot.Fine) return true;
            float best = float.MaxValue;
            for (int i = 0; i < m_Spots.Length; i++)
            {
                float d = (i - m_Spots.Length / 2) * SpotStep;
                if (m_Spots[i] == Spot.Fine && math.abs(d - along) < best) { best = math.abs(d - along); there = d; }
            }
            return best < float.MaxValue;
        }

        /// <summary>Metres from the hall to the nearer end of the station.</summary>
        private float LeastSide(List<V3> points, Layout plan, bool elevated) => elevated
            ? Viaduct.End(m_Site.Extra) + 3f
            : ModernStation.LeastSide(new StationShape(Settings.LookMark, points, 1, true, floor: m_Dug ? m_DugFloor : StationSpec.UsualFloor, plan: plan, extra: OverExtra, dress: DressOver(plan)).Spec);

        /// <summary>Looks at every place along the station, but not at buildings and streets: those are looked at with the hall there. "line" is counted from halfway.</summary>
        private void FindSpots(Alignment line, Layout plan, List<V3> points)
        {
            using var took_ = Timing.Of("spots");
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, (Settings.Stamp * 4 + m_Entry) * 3 + m_AimNow.Sign);
            if (!m_Fixed || line.Length < TrackRules.MinLength) { m_Spots = Array.Empty<Spot>(); return; }
            if (m_Spots.Length > 0 && now.Equals(m_SpotsFor) && UnityEngine.Time.frameCount - m_SpotsAt < 300) return;
            m_SpotsFor = now;
            m_SpotsAt = UnityEngine.Time.frameCount;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) { m_Spots = Array.Empty<Spot>(); return; }
            Profile(ref heights, line, plan, out float off, out _, out _, out _);
            bool elevated = m_SpotsHigh = !m_Dug && math.abs(off) > MaxOffGround;
            float least = FirstSide(points, plan, elevated), low = m_Slope ? GroundSide(points, plan) : 0f;
            int half = (int)(line.Length / 2f / SpotStep);
            var spots = new Spot[2 * half + 1];
            for (int i = 0; i < spots.Length; i++)
            {
                float z = (i - half) * SpotStep;
                spots[i] = m_Slope && !High(ref heights, line, z) ? LookOnGround(ref heights, line, plan, low, z) : Look(ref heights, line, plan, elevated, least, z);
            }
            m_Spots = spots;
        }

        /// <summary>The first hall would stand under the tracks there.</summary>
        private bool Beneath(Alignment line, float along)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            return !m_Dug && heights.isCreated && High(ref heights, line, along);
        }

        /// <summary>The layout seen from a hall under the tracks there; null when it does not fit.</summary>
        private Layout UnderTracks(Layout plan, float at) => at == 0f ? plan : plan.Moved(at, m_Site.Extra, true, StairsIn && m_Role == Role.None);

        private Spot Look(ref TerrainHeightData heights, Alignment line, Layout plan, bool elevated, float least, float z)
        {
            float side = line.Length / 2f - math.abs(z);
            if (z != 0f && side < least) return Spot.End;
            if (Bends(line, z)) return Spot.Bend;
            if (elevated)
            {
                if (-EarthOver(ref heights, line, 0f, z) < Viaduct.Least) return Spot.Low;
                HallGround(ref heights, line, plan, z, out float top, out float bottom);
                float above = StationShape.ToMap(line, line.Map(new V3(0f, 0f, z))).Y - top;
                if (above < Viaduct.Least) return Spot.Low;
                if (above > Viaduct.Most) return Spot.High;
                if (top - bottom > UnevenHall) return Spot.Uneven;
                // stairs outside the building go on along the track, some two metres for every metre up
                if (z != 0f && !StairsIn && m_Role != Role.Upper && side < least + 2f * above + 4f) return Spot.Stairs;
            }
            else if (m_Dug && LookDugAt(ref heights, line, plan, z) is Spot deep && deep != Spot.Fine) return deep;
            if (z == 0f || plan.Spread == null) return Spot.Fine;
            Layout there = elevated ? UnderTracks(plan, z) : plan.Moved(z, OverExtra);
            return there == null || elevated && Narrow(there, out _) ? Spot.Gap : Spot.Fine;
        }

        private (string Ja, string En) SpotText(Spot why) => why switch
            {
                Spot.End => ("ホームの端に近すぎます", En("too close to the end of the platforms")),
                Spot.Stairs => ("外の階段がホームの端からはみ出します（「階段を建物の中に入れる」をオンにすると、もっと端まで置けます）", En("the stairs outside would go beyond the end of the platforms (turn on \"Stairs inside the station hall\" to place the hall closer to the end)")),
                Spot.Bend => ($"線路のカーブか坂が急すぎます（半径 {TrackRules.HallMinRadius:0} m 以上、{TrackRules.HallMaxSlope * 1000f:0} ‰ 以下の所に置けます）", En($"the curve is too tight or the slope too steep (needs a radius of at least {TrackRules.HallMinRadius:0} m and a slope of at most {TrackRules.HallMaxSlope * 100f:0.0}%)")),
                Spot.Low => ($"線路が低すぎます（地面から {Viaduct.Least:0.0} m 以上の所に置けます）", En($"the track is too low (it must be at least {Viaduct.Least:0.0} m above the ground)")),
                Spot.High => ($"線路が高すぎます（地面から {Viaduct.Most:0} m まで）", En($"the track is too high (at most {Viaduct.Most:0} m above the ground)")),
                Spot.Uneven => ($"地面の高低差が大きすぎます（{(FirstSet ? UnevenMore : UnevenHall):0.0} m まで）", En($"the ground is too uneven (at most {(FirstSet ? UnevenMore : UnevenHall):0.0} m)")),
                Spot.Between => ($"線路の高さが中途半端です（地面から {MaxOffGround:0.0} m 以内の所か、{Viaduct.Least:0.0} m 以上の所に置けます）", En($"the track is neither on the ground nor high enough (within {MaxOffGround:0.0} m of the ground, or at least {Viaduct.Least:0.0} m above it)")),
                Spot.Steps => ($"線路が高すぎて、改札口の階段が収まりません（地面から {ModernStation.GateLow(m_PlatformTop):0.0} m まで）", En($"the track is too high for the stairs to the ticket gates (at most {ModernStation.GateLow(m_PlatformTop):0.0} m above the ground)")),
                Spot.Falls => ($"地面が急に下がりすぎています（出入口のそばのホームの下は、線路から {Slope.Most:0.0} m まで）", En($"the ground falls away too steeply (under the platforms near an entrance, the ground must be no more than {Slope.Most:0.0} m below the track)")),
                Spot.Deep => ($"地面が高すぎます（線路から {StationStudio.Cut.Deepest:0.0} m まで）", En($"the ground is too high (at most {StationStudio.Cut.Deepest:0.0} m above the track)")),
                Spot.Unknown => ("置けるかどうかを調べています", En("checking whether it can be placed here")),
                Spot.Over => ("下の線路の真上か、近すぎます", En("directly over the lower tracks or too close to them")),
                Spot.Far => ("線路がクロスする所から遠すぎます", En("too far from where the tracks cross")),
                Spot.Short => ("この大きさの駅舎を置くには、ホームの端に近すぎます", En("too close to the end of the platforms for a hall of this size")),
                Spot.Taken => ("道路・線路・建物か、ほかの駅があります", En("a road, a track, a building or another station is in the way")),
                Spot.Apart => ("ここからは、下のホームと階段や通路でつなげません", En("the lower platforms cannot be reached from here by stairs or walkways")),
                Spot.Roof => ("上の線路が、下の駅の屋根に近すぎます", En("the upper track is too close to the roof of the station below")),
                Spot.Clash => ("下の駅とぶつかります", En("it would run into the lower station")),
                Spot.Rear => ("横向きにした「壮大」の駅舎は、裏側が下のホームにぴったり付く場所にだけ建てられます", En("a \"Grand\" hall turned sideways can only be built where its back wall fits against the lower platform")),
                Spot.Near => ("ほかの駅舎に近すぎます", En("too close to another hall")),
                Spot.Gap => ("線路の間隔が、狭すぎるか広すぎるか、急に変わっています", En("the tracks are too close together or too far apart, or the track spacing changes too suddenly")),
                _ => ("MOD の内部エラーで、駅の形を計算できませんでした", En("the station layout could not be calculated because of an internal error in the mod")),
            };

        private void TellSpot(Spot why)
        {
            (string ja, string en) = SpotText(why);
            if (why == Spot.Unknown) { Tell("ここに駅舎を置けるかどうかを調べています", En("Checking whether the station hall can go here")); return; }
            Tell("ここには駅舎を置けません：" + ja, En("The station hall cannot go here: ") + en, TooltipColor.Error);
        }

        /// <summary>White along the track where the hall can stand, red where it cannot.</summary>
        private void DrawSpots(Paint buffer)
        {
            Spot[] spots = FirstSet ? m_MoreSpots : m_Spots;
            if (m_Shape == null || spots.Length == 0 || OnlyDoors) return;       // there the lines across say it
            Alignment line = m_Shape.Bent;
            for (int i = 0, j; i < spots.Length; i = j)
            {
                bool free = spots[i] == Spot.Fine, unknown = spots[i] == Spot.Unknown;
                for (j = i + 1; j < spots.Length && (spots[j] == Spot.Fine) == free && (spots[j] == Spot.Unknown) == unknown; j++) { }
                if (unknown) continue;
                float Edge(int k) => k == 0 ? line.Z0 : k == spots.Length ? line.Z1 : line.Mid + (k - 0.5f - spots.Length / 2) * SpotStep;
                Band(buffer, line, 0f, Edge(i), Edge(j), 1.4f, free ? s_Free : s_NotFree);
            }
        }

        /// <summary>The outline of a hall where there cannot be one.</summary>
        private void DrawNoHall(Paint buffer, float along)
        {
            Alignment line = m_Shape.Bent;
            float end = m_Site.Floor != null ? Viaduct.End(m_Site.Extra) : m_Shape.Spec.HallEnd, z = line.Mid + along;
            float from = math.max(line.Z0, z - end), to = math.min(line.Z1, z + end);
            if (to - from > 1f) Band(buffer, line, 0f, from, to, (m_Site.Floor != null ? Viaduct.HallX(m_Shape.Plan) : m_Shape.Plan.HallX) * 2f, s_NoHall);
        }

        private float3 PlaceOf(float along) => F(StationShape.ToMap(m_Shape.Line, m_Shape.Line.Map(new V3(0f, 0f, along + m_Shape.Line.Mid))));

        private string Beside(float along)
        {
            bool toEnd = along > 0f != m_Turned;
            if (along == 0f) return Mod.Japanese ? "駅の中央" : En("In the middle");
            return Mod.Japanese ? $"中央から {math.abs(along):0} m {(toEnd ? "終点" : "始点")}側" : En($"{math.abs(along):0} m from the middle toward the {(toEnd ? En("end point") : En("start point"))}");
        }
    }
}
