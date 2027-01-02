using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using Color = UnityEngine.Color;
using V3 = System.Numerics.Vector3;
using TooltipColor = Game.UI.Tooltip.TooltipColor;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>The classic hall over the tracks (GrandHall): it is straight, far longer than the usual one, and has rooms beside the platforms on both sides.</summary>
    public partial class StationToolSystem
    {
        /// <summary>Metres from the middle of such a hall to the end of the platforms or to the next hall.</summary>
        private float OverRoom(ClassicForm form, Layout plan) => ModernStation.LeastSide(new StationSpec { Plan = plan, Dress = new Dress { Classic = form }, Floor = StationSpec.UsualFloor });

        /// <summary>What to look for places with.</summary>
        private Dress DressOver(Layout plan) => Bare(m_Classic == null ? null : FormOver(plan), false);

        /// <summary>The height the player wants the platforms to have, as it goes on record: null = the lowest, which a railway has anyway. "metro": all its tracks are those of the underground.</summary>
        /// <remarks>One of the underground without it on record has 0.85 m as well, but its stairs inside fold as if it were lower, see Well.Pair.</remarks>
        private static float? Top(bool metro) => Settings.PlatformHeight == 0 && !metro ? (float?)null : Dress.Tops[Settings.PlatformHeight];

        /// <summary>From a hall under the tracks at "z", so far below them, to the end of the platforms where stairs outside the building go: they go on along the track.</summary>
        private float StairsNeed(Alignment line, float z, float above)
        {
            float own = line.Rise(z), dir = z < 0f ? -1f : 1f;
            return Viaduct.OutNeeds(m_Site.Extra, t => m_PlatformTop + above + line.Rise(z + dir * t) - own) + 0.05f;
        }

        /// <summary>A hall with gates beside the tracks, so far above the ground: do its steps reach it, or would they with the lowest platforms?</summary>
        private Spot StepsTo(float down) => down <= ModernStation.GateLow(m_PlatformTop) + 0.3f ? Spot.Fine : m_Classic == null && down <= ModernStation.GateLow(Dress.Tops[0]) + 0.3f ? Spot.StepsLower : Spot.Steps;

        /// <summary>How far below the track the ground may be for the steps to the gates of a station with such platforms; and that lower platforms would do, where the player can choose them and they are enough for "need".</summary>
        private (string Ja, string En) MostSteps(float top, float need = 0f)
        {
            float low = ModernStation.GateLow(top), least = Dress.Tops[0], more = ModernStation.GateLow(least);
            return m_Classic != null || more < low + 0.05f || need > more ? ($"{low:0.0} m まで", En($"at most {low:0.0} m"))
                : ($"{low:0.0} m まで。「ホームの高さ」が {least:0.00} m なら {more:0.0} m まで", En($"at most {low:0.0} m, or {more:0.0} m with a platform height of {least:0.00} m"));
        }

        /// <summary>What a station has before anything is added to it: its building and the height of its platforms; null = the usual ones.</summary>
        private static Dress Bare(ClassicForm classic, bool metro) => classic != null ? new Dress { Classic = classic } : Top(metro) is float h ? new Dress { Top = h } : null;

        /// <summary>Why this one cannot stand here; (null, null) when it can.</summary>
        private (string Ja, string En) OverFits(ClassicForm form, Alignment own, Alignment bent, Layout plan)
        {
            float side = math.min(-own.Z0, own.Z1), least = OverRoom(form, plan);
            if (side < least) return ($"ホームの端に近すぎます（両側に {least:0} m ずつのホームが必要です）", En($"it is too close to the end of the platforms ({least:0} m of platform is needed on each side)"));
            var spec = new StationSpec { Plan = GrandHall.Fit(plan, form), Track = own, Length = own.Length, Dress = new Dress { Classic = form }, Floor = StationSpec.UsualFloor };
            GrandHall hall = spec.Grand;
            if (hall.Along && !form.Follows(bent, 0f)) return ($"線路のカーブが、長さ {form.Ends * 2f:0} m の駅舎には急すぎます", En($"the track curves too sharply for a hall {form.Ends * 2f:0} m long"));
            if (hall.Along && !form.Flat(bent, 0f)) return ($"線路の坂が、長さ {form.Ends * 2f:0} m の駅舎には急すぎます", En($"the track is too steep for a hall {form.Ends * 2f:0} m long"));
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return (null, null);
            System.Numerics.Matrix4x4 frame = GrandHall.Frame(bent);
            var places = new List<float3>();
            var tracks = new Survey(bent);
            foreach (int g in new[] { -1, 1 })
                for (float x = hall.Outer + 1f; x <= hall.FaceX + 0.3f; x += 2f)
                    for (float z = -hall.FaceZ; z <= hall.FaceZ; z += 3f)
                    {
                        float3 p = F(StationShape.ToMap(bent, V3.Transform(new V3(g * x, 0f, z), frame)));
                        float d = TerrainUtils.SampleHeight(ref heights, p) - p.y;
                        if (math.abs(d) > 2f) return ($"建物の場所の地面が、線路より {math.abs(d):0.0} m {(d > 0f ? "高く" : "低く")}なっています（2 m まで）", En($"the ground there is {math.abs(d):0.0} m {(d > 0f ? En("above") : En("below"))} the track (at most 2 m)"));
                        if (x > hall.Outer + 4f || !OnOwnTrack(tracks, plan, p)) places.Add(p);
                    }
            Site.Thing there = m_Site.At(places);
            if (there == Site.Thing.Nothing) there = Through(bent, -hall.FaceX, hall.FaceX, hall.FaceZ, StationSpec.UsualFloor);
            return there == Site.Thing.Nothing ? (null, null) : there == Site.Thing.Building ? ("建物があります", En("a building is in the way")) : ("道路や線路があります", En("a road or track is in the way"));
        }

        /// <summary>
        /// Is this place still on the edge of the station's own outermost track? Without a platform outside, such a hall stands right beside it: what is looked at would begin just
        /// where the game's track ends, and a rounding error, or a curve, made the station's own track one that is in the way.
        /// </summary>
        private static bool OnOwnTrack(Survey own, Layout plan, float3 p)
        {
            const float edge = 4.3f;        // from the middle of a track; any other track reaches farther out and is found there
            own.Locate(N(p), out float x, out _, out float z, 200f);
            return x > plan.At(plan.Tracks[0], z) - edge && x < plan.At(plan.Tracks[plan.Tracks.Length - 1], z) + edge;
        }

        /// <summary>A bridge, along the tracks or across them, through such a hall: from under its floor to its roof.</summary>
        private Site.Thing Through(Alignment bent, float left, float right, float halfZ, float floor)
        {
            System.Numerics.Matrix4x4 frame = GrandHall.Frame(bent);
            var places = new List<float3>();
            int nx = (int)math.ceil((right - left) / 3f), nz = (int)math.ceil(halfZ * 2f / 3f);
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float3 p = F(StationShape.ToMap(bent, V3.Transform(new V3(math.lerp(left, right, i / (float)nx), 0f, math.lerp(-halfZ, halfZ, j / (float)nz)), frame)));
                    p.y = bent.Origin.Y + floor;
                    places.Add(p);
                }
            return m_Site.At(places, 23f, 2f);
        }

        /// <summary>The plan with the squares before the walls of the hall the player wants.</summary>
        private Layout WideOver(Alignment line, Alignment bent, Layout plan)
        {
            (string Ja, string En) why = OverFits(m_Classic, line, bent, plan);
            if (why.Ja != null && m_Classic.Along && GrandHall.CanLie(plan, m_Classic)) RefuseSize(m_Classic.Ends * 2f, why);
            else if (why.Ja != null) Refuse("線路の上に駅舎を建てられません：" + why.Ja, En("The hall cannot be built over the tracks: ") + why.En);      // the tracks decide its size
            return GrandHall.Fit(plan, m_Classic);
        }

        private int SidesOver(Alignment bent, Layout wide, out bool back, out float depth)
        {
            m_Site.Gate = true;
            try { return Sides(bent, wide, out back, out depth); }
            finally { m_Site.Gate = false; }
        }

        private float RoadOver(Alignment bent, Layout wide, int front)
        {
            m_Site.Gate = true;
            try { return m_Site.ToRoad(bent, wide, front, true); }
            finally { m_Site.Gate = false; }
        }

        private void DrawOverTracks(Paint buffer, StationShape.Section o, Color hall, Color entry)
        {
            GrandHall g = o.Spec.Grand;
            System.Numerics.Matrix4x4 frame = GrandHall.Frame(o.Bent);
            float3 On(float x, float z) => F(StationShape.ToMap(o.Bent, V3.Transform(new V3(x, 0f, z), frame)));
            void Bar(float3 a, float3 b, float wide, Color c) => buffer.DrawCurve(c, c, 0f, OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), wide, default);
            Bar(On(0f, -g.FaceZ), On(0f, g.FaceZ), g.FaceX * 2f, hall);
            if (!m_Shape.Works) return;
            foreach (int side in new[] { o.Front, -o.Front })
            {
                if (side != o.Front && !o.Back) break;
                float near = o.Plan.SquareX0, deep = side == o.Front ? Walkways.FullDepth : o.Depth;
                Bar(On(side * (g.Face(side) - 0.5f), 0f), On(side * near, 0f), 9f, entry);
                Bar(On(side * (near + deep / 2f), -Walkways.LotWidth * 4f), On(side * (near + deep / 2f), Walkways.LotWidth * 4f), deep, m_Allowed ? s_Square : Bad);
            }
        }
    }
}
