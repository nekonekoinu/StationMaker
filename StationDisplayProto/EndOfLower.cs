using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Where the lower one of two crossing tracks ends soon after the crossing, the building round both goes on up to the end of the tracks and has a
    /// hall with gates across it (StationStudio.Cross.EndHall), like a terminus. When there is no room for that hall, the station is as it is without it.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private const float EndsWithin = 75f;   // of the crossing

        private bool m_LowerEnds;               // the lower line runs to the end of its track
        private (string Ja, string En) m_EndLost;

        /// <summary>The building with that hall, when there is a place for it; "c" is the station with it then.</summary>
        private bool WithEnd(StationShape upper, Cross.Record r, out Cross c)
        {
            c = null;
            m_EndLost = default;
            if (!m_LowerEnds) return false;
            try
            {
                r.Ending = new Cross.EndHall(0f, Cross.Entry.Least);
                var first = new Cross(upper, r);
                if (first.WrapRefused() is string why) { m_EndLost = NoEnd(why); return false; }
                if (!EndPlace(first, out Cross.EndHall end)) return false;
                r.Ending = end;
                c = new Cross(upper, r);
                why = c.WrapRefused();
                if (why == null) return true;
                m_EndLost = NoEnd(why);
            }
            catch (ArgumentException e) { m_EndLost = NoEnd(e.Message); }
            finally { if (m_EndLost.Ja != null || c == null) { r.Ending = null; c = null; } }
            return false;
        }

        private (string, string) NoEnd(string why)
        {
            m_ByHall = true;
            return
            why.EndsWith("too far away") ? ("線路の端が、交わる所から遠すぎます", En("the tracks end too far from the crossing")) :
            why.EndsWith("below the upper station") ? ("線路の端が、上のホームの真下にあります", En("the tracks end directly under the upper level")) :
            why.EndsWith("hall of the upper station") ? ("改札のある駅舎に近すぎます", En("the gates would be too close to the station hall")) :
            WhyNot(why);
        }

        /// <summary>The ground there, and nothing in the way.</summary>
        private bool EndPlace(Cross c, out Cross.EndHall end)
        {
            end = default;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            WaterSurfaceData<SurfaceWater> water = World.GetOrCreateSystemManaged<WaterSystem>().GetSurfaceData(out Unity.Jobs.JobHandle wait);
            wait.Complete();
            if (!heights.isCreated || !water.isCreated) { m_EndLost = ("地面の高さがまだ分かりません", En("the height of the ground is not known yet")); return false; }
            StationSpec low = c.Lower.Spec;
            float track = c.EndAt(0f, 0f).Y, sum = 0f, top = float.MinValue, bottom = float.MaxValue;
            int n = 0;
            foreach (float u in new[] { 1.5f, 3.5f, 5.5f })
                foreach (float v in new[] { -6f, -3f, 0f, 3f, 6f })
                {
                    float h = TerrainUtils.SampleHeight(ref heights, F(c.EndAt(Cross.EndFront + u, v))) - track;
                    sum += h;
                    n++;
                    top = math.max(top, h);
                    bottom = math.min(bottom, h);
                }
            float street = sum / n;
            if (street > low.PlatformTop + 0.15f) { m_EndLost = ($"線路の先の地面が、ホームより {street - low.PlatformTop:0.0} m 高くなっています", En($"the ground beyond the end of the tracks is {street - low.PlatformTop:0.0} m higher than the platforms")); return false; }
            float down = ModernStation.GateLow(low.PlatformTop);
            if (street < -down) { var most = MostSteps(low.PlatformTop, -street); m_EndLost = ($"線路の先の地面が、線路より {-street:0.0} m 低くなっています（{most.Ja}）", En($"the ground beyond the end of the tracks is {-street:0.0} m lower than the tracks ({most.En})")); return false; }
            if (top - bottom > 1.2f) { m_EndLost = ($"線路の先の地面に {top - bottom:0.0} m の高低差があります（{1.2f:0.0} m まで）", En($"the ground beyond the end of the tracks varies in height by {top - bottom:0.0} m (up to {1.2f:0.0} m allowed)")); return false; }

            Site.Thing found = Site.Thing.Nothing;
            bool fits = false;
            for (float reach = Cross.Entry.Usual; reach >= Cross.Entry.Least; reach -= 0.25f)
            {
                if (!(c.EndFor(street, reach) is Cross.EndHall e)) continue;
                fits = true;
                end = e;
                found = m_Site.At(c.EndGround(end).ConvertAll(F));
                if (found == Site.Thing.Nothing) break;
            }
            if (!fits) { m_EndLost = NoEnd("the hall of the upper station"); return false; }
            switch (found)
            {
                case Site.Thing.Track: m_EndLost = ("線路が駅の先まで続いています。駅に入る線路の端をそろえてください", En("a track extends beyond the station. Line up the ends of all the tracks entering the station")); return false;
                case Site.Thing.Road: m_EndLost = ("道路が近すぎます", En("a road is too close")); return false;
                case Site.Thing.Building: m_EndLost = ("建物が近すぎます", En("a building is too close")); return false;
            }
            float foot = Cross.EndFoot(low, end.Street);
            Bounds3 land = TerrainUtils.GetBounds(ref heights);
            V3 back = c.EndAt(0f, 0f), away = c.EndAt(1f, 0f) - back;
            foreach (V3 q in c.EndGround(end))
            {
                float3 p = F(q);
                if (p.x < land.min.x + 8f || p.z < land.min.z + 8f || p.x > land.max.x - 8f || p.z > land.max.z - 8f) { m_EndLost = ("マップの端に近すぎます", En("the gates would be too close to the edge of the map")); return false; }
                float h = TerrainUtils.SampleHeight(ref heights, p), u = (q.X - back.X) * away.X + (q.Z - back.Z) * away.Z;
                if (WaterUtils.SampleDepth(ref water, new float3(p.x, h, p.z)) > 0.05f) { m_EndLost = ("線路の先の地面が水につかっています", En("the ground beyond the end of the tracks is underwater")); return false; }
                h -= track;
                if (h < end.Street - 0.6f || h > (u > foot ? end.Street + 0.6f : low.PlatformTop - 0.02f)) { m_EndLost = ("線路の先の地面が平らではありません", En("the ground beyond the end of the tracks is not level")); return false; }
            }
            return true;
        }
    }
}
