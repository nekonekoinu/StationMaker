using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Whether the building of a station on two crossing tracks can go on over the platforms below (StationStudio.Cross.Cover): its walls need a little
    /// more room than the platforms, and the ground must not come up through its floor. Where it cannot, the station is as it is without it.
    /// The hall with gates on the other side of the lower tracks comes only where the ground and what is on it allow it.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private const float BesideWall = 0.6f, WallRise = 10f;
        private (string Ja, string En) m_WrapLost;      // why it does not go on
        private float m_WrapOver;                       // how far the ground comes up through its floor, when that is why

        /// <summary>Lets the building go on over the lower platforms where it can.</summary>
        private void AddWrap(StationShape upper, Cross.Record r, Dress dress)
        {
            m_WrapLost = default;
            m_WrapOver = 0f;
            r.Wrap = false;
            r.Far = null;
            r.Lobby = null;
            r.Ending = null;
            r.Clear = false;
            r.Down = null;
            if (!Settings.Wrap || m_Classic != null) return;      // that is a building of glass
            r.Wrap = r.Clear = true;
            Cross c = null;
            if (m_Under.Raised == null && WithEnd(upper, r, out c))
            {
                m_EndLost = InTheWay(c, upper);
                if (m_EndLost.Ja == null) { if (!ToShops(upper, r, c, dress)) FarHall(upper, r, c); return; }
                r.Ending = null;        // its walls go on farther than those without it
            }
            try { c = new Cross(upper, r); }
            catch (ArgumentException e) { r.Wrap = r.Clear = false; m_WrapLost = WhyNot(e.Message); return; }
            if (c.WrapRefused() is string why) { r.Wrap = r.Clear = false; m_WrapLost = WhyNot(why); return; }
            m_WrapOver = 0f;
            m_WrapLost = InTheWay(c, upper);
            if (m_WrapLost.Ja != null) { r.Wrap = r.Clear = false; return; }
            if (!ToShops(upper, r, c, dress)) FarHall(upper, r, c);
            if (c.Lower.Raised != null) r.Down = new Cross(upper, r).DownFor();      // from the lower platforms straight to the street
        }

        private static (string, string) WhyNot(string why)
        {
            if (why.EndsWith("no stairs")) return ("上下のホームを直接つなぐ階段がありません", En("no stairs directly connect the upper and lower platforms"));
            if (why.EndsWith("too low")) return ("上の線路が低すぎます", En("the upper track is too low"));
            if (why.EndsWith("no room below")) return ("下の線路が低すぎます", En("the lower track is too low"));
            if (why.EndsWith("end before it")) return ("下のホームの長さが足りません", En("the lower platforms are too short"));
            return ("線路の交わる角度が浅いか、交わる所がホームの端に近すぎます", En("the tracks cross at too shallow an angle or too close to the end of the platforms"));
        }

        /// <summary>What stands where its walls would be, or how the ground is wrong there.</summary>
        private (string Ja, string En) InTheWay(Cross c, StationShape upper)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return ("地面の高さがまだ分かりません", En("the height of the ground is not known yet"));
            List<float3> walls = c.BesideWalls(BesideWall, false).ConvertAll(F), high = c.BesideWalls(BesideWall, true).ConvertAll(F), floor = c.HallOver().ConvertAll(F);
            WaterSurfaceData<SurfaceWater> water = World.GetOrCreateSystemManaged<WaterSystem>().GetSurfaceData(out Unity.Jobs.JobHandle wait);
            wait.Complete();
            bool Wet(float3 p, float ground) => water.isCreated && WaterUtils.SampleDepth(ref water, new float3(p.x, ground, p.z)) > 0.05f;
            bool aloft = c.Lower.Raised != null;     // then it stands on the ground under the lower platforms, too
            List<float3> under = c.BaseGround(BesideWall).ConvertAll(F);
            (float Low, float High) Off(List<float3> places)
            {
                float low = 0f, high = 0f;
                foreach (float3 p in places) { float h = TerrainUtils.SampleHeight(ref heights, p) - p.y; low = math.min(low, h); high = math.max(high, h); }
                return (low, high);
            }
            var (below, over) = Off(under);
            var (between, above) = Off(floor);
            if (math.max(over, above) > 0.05f) m_WrapOver = math.max(over, above);
            // its walls go down to 2.6 m under the floor there, see WrapBase
            if (over > 0.05f) return ($"下のホームの真下の地面が、駅舎の 1 階の床より {over:0.0} m 高くなっています。地面をならすと使えます", En($"the ground under the lower platforms is {over:0.0} m above the station's ground floor; level the ground to use this"));
            if (below < -2.4f) return ($"下のホームの真下の地面が、駅舎の 1 階の床より {-below:0.0} m 低くなっています。地面をならすと使えます", En($"the ground under the lower platforms is {-below:0.0} m below the station's ground floor; level the ground to use this"));
            foreach (float3 p in under)
            {
                float h = TerrainUtils.SampleHeight(ref heights, p) - p.y;
                if (Wet(p, h + p.y)) return ("下のホームの下の地面が水につかっています", En("the ground under the lower platforms is underwater"));
            }
            float top = c.Lower.Spec.PlatformTop + 0.4f, foot = c.Lower.Bent.Origin.Y + c.Around.Base + 0.3f;     // the walls go down to one height
            if (!aloft) foreach (float3 p in walls)
            {
                float h = TerrainUtils.SampleHeight(ref heights, p) - p.y;
                if (h > top) return ("下のホームのわきの地面が高すぎます", En("the ground beside the lower platforms is too high"));
                if (h + p.y < foot) return ("下のホームのわきの地面が低すぎます", En("the ground beside the lower platforms is too low"));
            }
            if (above > 0.05f) return ($"改札のある駅舎と下のホームの間の地面が、駅舎の 1 階の床より {above:0.0} m 高くなっています。地面をならすと使えます", En($"the ground between the station building and the lower platforms is {above:0.0} m above the station's ground floor; level the ground to use this"));
            if (between < -1.4f) return ($"改札のある駅舎と下のホームの間の地面が、駅舎の 1 階の床より {-between:0.0} m 低くなっています。地面をならすと使えます", En($"the ground between the station building and the lower platforms is {-between:0.0} m below the station's ground floor; level the ground to use this"));
            for (int i = 0; i < high.Count; i++) high[i] += new float3(0f, WallRise, 0f);
            foreach (List<float3> places in new[] { walls, high, floor, under })
            {
                if (places.Count == 0) continue;
                switch (places == under ? m_Site.At(places, c.HighOver(true)) : m_Site.At(places))
                {
                    case Site.Thing.Road: return ("道路が近すぎます", En("a road is too close"));
                    case Site.Thing.Track: return ("別の線路が近すぎます", En("another track is too close"));
                    case Site.Thing.Building: return ("建物が近すぎます", En("a building is too close"));
                }
            }
            return default;
        }

        /// <summary>The hall on the other side of the lower tracks, when there is room for it and for its steps.</summary>
        private void FarHall(StationShape upper, Cross.Record r, Cross c)
        {
            if (!(c.FarFor(0f) is Cross.Entry first)) return;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            StationSpec low = c.Lower.Spec;
            float track = c.EntryAt(first.Side, first.Z, 0f).Y, sum = 0f, top = float.MinValue, bottom = float.MaxValue;
            int n = 0;
            foreach (float x in new[] { 3f, 7f, 11f, 13f })
                foreach (float d in new[] { -7f, -3.5f, 0f, 3.5f, 7f })
                {
                    float h = TerrainUtils.SampleHeight(ref heights, F(c.EntryAt(first.Side, first.Z + d, x))) - track;
                    if (x > 10f) { sum += h; n++; }
                    top = math.max(top, h);
                    bottom = math.min(bottom, h);
                }
            float street = sum / n;
            if (street > low.PlatformTop + 0.15f || street < -ModernStation.GateLow(low.PlatformTop) || top - bottom > 1.2f || top > low.PlatformTop + 0.1f) return;
            if (!(c.FarFor(street) is Cross.Entry far)) return;
            switch (m_Site.At(c.EntryGround(far).ConvertAll(F)))
            {
                case Site.Thing.Nothing: break;
                case Site.Thing.Road:
                    float free = FreeBefore(c, far, Cross.Entry.Least);
                    if (free < 0f || !(c.FarFor(street, free) is Cross.Entry nearer)) return;
                    far = nearer;
                    break;
                default: return;
            }
            // before the steps the ground has to be as high all over, and dry; under the floor it must not come through
            WaterSurfaceData<SurfaceWater> water = World.GetOrCreateSystemManaged<WaterSystem>().GetSurfaceData(out Unity.Jobs.JobHandle wait);
            wait.Complete();
            if (!water.isCreated) return;
            float steps = c.FarSteps(far);
            Bounds3 land = TerrainUtils.GetBounds(ref heights);
            foreach (V3 q in c.EntryGround(far))
            {
                float3 p = F(q);
                if (p.x < land.min.x + 8f || p.z < land.min.z + 8f || p.x > land.max.x - 8f || p.z > land.max.z - 8f) return;
                float h = TerrainUtils.SampleHeight(ref heights, p);
                if (WaterUtils.SampleDepth(ref water, new float3(p.x, h, p.z)) > 0.05f) return;
                h -= track;
                if (h < street - 0.6f || h > (c.FarOut(far, q) > steps ? street + 0.6f : low.PlatformTop - 0.02f)) return;
            }
            r.Far = far;
            // no leg of the floor between the tracks in it
            if (r.Mid == 0f) return;
            List<V3> legs = Cross.LegsOf(upper, r), ground = c.EntryGround(far);
            for (int i = 0; i < legs.Count; i++) if (ground.Exists(q => (q.X - legs[i].X) * (q.X - legs[i].X) + (q.Z - legs[i].Z) * (q.Z - legs[i].Z) < 1.5f) && !r.Without.Contains(i)) r.Without.Add(i);
        }

        /// <summary>With shops under the viaduct the building goes on up to the first of them, with doors to both sides, or to one when the other has no room; see StationStudio.Cross.Lobby.</summary>
        private bool ToShops(StationShape upper, Cross.Record r, Cross c, Dress dress)
        {
            bool aloft = c.Lower.Raised != null;        // then it leads to the place to wait in under the lower platforms, also where there is no shop, and with no door where there is no room for one
            if (!aloft && (dress == null || !dress.Shops)) return false;
            Cross.Entry? far = aloft ? null : c.FarFor(0f);
            if (!aloft && (c.Middle == null || float.IsNaN(c.Around.Eaves) || far == null)) return false;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            WaterSurfaceData<SurfaceWater> water = World.GetOrCreateSystemManaged<WaterSystem>().GetSurfaceData(out Unity.Jobs.JobHandle wait);
            wait.Complete();
            if (!heights.isCreated || !water.isCreated) return false;
            Bounds3 land = TerrainUtils.GetBounds(ref heights);
            r.Far = far;
            if (Reach() is Cross.Lobby found) { r.Lobby = found; return true; }
            r.Far = null;
            r.Lobby = null;
            return false;

            Cross.Lobby? Reach()
            {
                int e = c.Towards;
                float least = new Cross(upper, r).LobbyLeast, to = float.NaN;
                if (float.IsNaN(least)) return null;
                var bays = new List<ModernStation.ShopBay>();
                if (dress != null && dress.Shops) bays.AddRange(ModernStation.ShopBays(upper.Spec));
                bays.Sort((a, b) => (e * (a.Z0 + a.Z1)).CompareTo(e * (b.Z0 + b.Z1)));
                foreach (ModernStation.ShopBay bay in bays)
                {
                    float near = (e > 0 ? bay.Z0 : bay.Z1) - e * BeforeShop;
                    if (e * near < e * least) continue;
                    if (dress.Closed.Contains(bay.Number)) break;     // there is something in the way
                    to = near;
                    break;
                }
                if (float.IsNaN(to) && aloft) to = least + e * 0.3f;
                if (float.IsNaN(to)) return null;
                // askew there may be room for a door on one side only
                const float some = Cross.Entry.Least;
                Cross whole = Try(new Cross.Lobby(to, 0f, some, 0f, some)) ?? Try(new Cross.Lobby(to, 0f, some, 0f, 0f)) ?? Try(new Cross.Lobby(to, 0f, 0f, 0f, some)) ?? (aloft ? Try(new Cross.Lobby(to, 0f, 0f, 0f, 0f)) : null);
                if (whole == null) return null;
                float h = whole.Lower.Spec.PlatformTop, bottom = float.MaxValue;
                List<float3> floor = whole.LobbyGround().ConvertAll(F);
                foreach (float3 p in floor)
                {
                    if (!Dry(p, out float up) || up > (aloft ? h + 0.05f : h - 0.02f)) return null;
                    bottom = math.min(bottom, up);
                }
                if (bottom < -ModernStation.GateLow(h) - 0.6f || m_Site.At(floor, whole.HighOver(false)) != Site.Thing.Nothing) return null;
                var (street0, reach0) = Door(-1);
                var (street1, reach1) = Door(1);
                // its walls go down to 0.8 m under the lowest door, and to 1.2 m where both tracks are elevated
                if (!aloft && reach0 == 0f && reach1 == 0f || bottom < math.min(0f, math.min(reach0 > 0f ? street0 : 0f, reach1 > 0f ? street1 : 0f)) - (aloft ? 1.1f : 0.7f)) return null;
                var all = new Cross.Lobby(to, street0, reach0, street1, reach1);
                if (Try(all)?.LobbyFits() == true) return all;
                all = new Cross.Lobby(to, street0, math.min(reach0, some), street1, math.min(reach1, some));
                return Try(all)?.LobbyFits() == true ? all : (Cross.Lobby?)null;

                // the height of the ground before the door on that side and how far the way goes from the foot of its steps; 0, 0 = no door
                (float Street, float Reach) Door(int g)
                {
                    float street = 0f;
                    int n = 0;
                    foreach (V3 q in whole.LobbyBefore(g, some)) { if (!Dry(F(q), out float up)) return default; street += up; n++; }
                    street /= n;
                    if (street > h + 0.15f || street < -ModernStation.GateLow(h)) return default;
                    if (!(Try(g < 0 ? new Cross.Lobby(to, street, some, 0f, 0f) : new Cross.Lobby(to, 0f, 0f, street, some)) is Cross one)) return default;
                    for (float reach = Cross.Entry.Usual; reach >= Cross.Entry.Least; reach -= 0.25f)
                    {
                        List<float3> places = one.LobbyBefore(g, reach).ConvertAll(F);
                        if (!places.TrueForAll(p => Dry(p, out float up) && math.abs(up - street) < 0.6f)) continue;
                        Site.Thing there = m_Site.At(places);
                        if (there == Site.Thing.Nothing) return (street, reach);
                    }
                    return default;
                }
            }

            Cross Try(Cross.Lobby l)
            {
                r.Lobby = l;
                try { return new Cross(upper, r); }
                catch (ArgumentException) { return null; }
                finally { r.Lobby = null; }
            }

            // up: the ground there, from that place
            bool Dry(float3 p, out float up)
            {
                up = 0f;
                if (p.x < land.min.x + 8f || p.z < land.min.z + 8f || p.x > land.max.x - 8f || p.z > land.max.z - 8f) return false;
                float h = TerrainUtils.SampleHeight(ref heights, p);
                up = h - p.y;
                return WaterUtils.SampleDepth(ref water, new float3(p.x, h, p.z)) <= 0.05f;
            }
        }

        /// <summary>From the end of the building to the first bay of the shops: the wall of that stands there.</summary>
        private const float BeforeShop = 0.47f;

        /// <summary>For the panel.</summary>
        private static string WrapNote(Cross c) => c.Around == null ? "" : c.Lower.Raised != null ? c.HasDown ? Mod.Japanese ? "、駅舎は上下で 1 つ（下のホームから 1 階へ直接降りる階段付き）" : En(", one building for both levels (with stairs from the lower platforms straight down to the ground floor)") : Mod.Japanese ? "、駅舎は上下で 1 つ（1 階へ直接降りる階段を置く場所がないため、下のホームからは上の階を通って外へ出ます）" : En(", one building for both levels (no room for stairs from the lower platforms straight down to the ground floor, so passengers there leave via the upper level)") : c.Kept.Ending != null ? Mod.Japanese ? "、駅舎は上下で 1 つ（線路の先にも改札口）" : En(", one building for both levels (plus ticket gates beyond the end of the lower tracks)") : c.Kept.Far == null ? Mod.Japanese ? "、駅舎は上下で 1 つ" : En(", one building for both levels") : Mod.Japanese ? "、駅舎は上下で 1 つ（線路の反対側にも改札口）" : En(", one building for both levels (ticket gates on both sides of the tracks)");

        private void DrawWrap(Paint buffer, StationShape upper, float? floor)
        {
            Cross c = upper.Cross;
            Cross.Cover o = c.Around;
            if (o == null) return;
            UnityEngine.Color hall = m_Allowed ? s_Building : BadHall;
            Alignment low = c.Lower.Bent;
            float x = (o.X0 + o.X1) / 2f;
            // the walls beside the lower tracks, and across them at both ends
            foreach (Cross.Wing w in o.Wings) if (math.abs(w.End - w.Edge(x)) > 1f) Band(buffer, low, x, math.min(w.End, w.End - w.Dir * 1.2f), math.max(w.End, w.End - w.Dir * 1.2f), o.X1 - o.X0, hall);
            foreach (float at in new[] { o.X0, o.X1 }) Band(buffer, low, at, o.Wall(-1, at), o.Wall(1, at), 1.2f, hall);
            if (c.Kept.Ending is Cross.EndHall end)
            {
                float back = c.Lower.Spec.PlatformEnd, front = back + Cross.EndFront, all = back + Cross.EndDeep(c.Lower.Spec, end);
                Band(buffer, low, x, back, front, o.X1 - o.X0, hall);
                Band(buffer, low, x, front, all, 7f, m_Allowed ? s_Entry : BadHall);
            }
            if (c.Kept.Lobby is Cross.Lobby lobby)
            {
                // the floor over the tracks is drawn up to its end already, where there is one
                m_Site.Floor = floor;
                if (c.Lower.Raised != null) Band(buffer, upper.Bent, (c.Left0 + c.Right1) / 2f, math.min(c.LobbyStart, lobby.To), math.max(c.LobbyStart, lobby.To), c.Right1 - c.Left0, hall, upper.Floor);
                foreach (int g in new[] { -1, 1 })
                {
                    if (!lobby.Opens(g)) continue;
                    float wall = c.LobbyWall(g), all = c.LobbyFoot(g) + lobby.Reach(g);
                    Band(buffer, upper.Bent, g * (wall + all / 2f), c.LobbyDoor - c.LobbySide, c.LobbyDoor + c.LobbySide, all, m_Allowed ? s_Entry : BadHall, upper.Floor);
                }
                m_Site.Floor = null;
            }
            else if (c.Kept.Far is Cross.Entry far)
            {
                Layout plan = c.Lower.Plan;
                float back = far.Side > 0 ? plan.Platforms[plan.Platforms.Length - 1].X1 : -plan.Platforms[0].X0, deep = ModernStation.FarDeepness, all = Cross.Deep(c.Lower.Spec, far, far.Reach);
                Band(buffer, low, far.Side * (back + deep / 2f), far.Z - far.Half, far.Z + far.Half, deep, hall);
                Band(buffer, low, far.Side * (back + (deep + all) / 2f), far.Z - 3.5f, far.Z + 3.5f, all - deep, m_Allowed ? s_Entry : BadHall);
            }
            if (!o.Joined) return;
            m_Site.Floor = floor;
            var (x0, x1, z0, z1) = c.HallSpan();
            Band(buffer, upper.Bent, (x0 + x1) / 2f, z0, z1, x1 - x0, hall, upper.Floor);
            m_Site.Floor = null;
        }
    }
}
