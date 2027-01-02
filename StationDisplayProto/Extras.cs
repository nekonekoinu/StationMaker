using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // What the player adds to the looks: the great roof, doors on the platforms, shops under the tracks. Where one of them has no room it is left out, and that is told.
    public sealed partial class StationToolSystem
    {
        /// <summary>Would escalators fit that go from the hall right up to the platforms, whether the player wants them or not?</summary>
        private bool m_Rises;

        private int KeepTo() => World.GetOrCreateSystemManaged<Game.City.CityConfigurationSystem>().leftHandTraffic ? 1 : -1;

        /// <summary>For a station that is otherwise ready. null = nothing to add.</summary>
        private Dress Extras(StationShape shape, Survey survey)
        {
            using var took_ = Timing.Of("extras");
            // at a terminus trains always go back again
            var d = new Dress { Doors = Settings.Doors, Posts = shape.Dress?.Posts, Classic = shape.Dress?.Classic, Top = shape.Dress?.Top, Through = !Settings.Turning && shape.Head == null, Unpaved = !Settings.Paving && shape.Guest == null };       // of two crossing tracks one may end: BothWays looks at each
            // people keep to the side the cars drive on
            if (Settings.Escalators && ModernStation.CanMove(shape)) d.Moving = KeepTo();
            if (Settings.GreatRoof && m_Role != Role.Lower)      // of two crossing tracks only the upper one can have it: there is no room under that one
            {
                float width = ModernStation.RoofWidth(shape.Plan);
                if (shape.Cut != null) Tell("掘割の駅には、大屋根を架けられません。大屋根なしで作ります", En("A station in a trench cannot have an arched roof; it will be built without one"), TooltipColor.Warning);
                else if (shape.Halt != null) Tell("改札口だけの小さな駅には、大屋根を付けられません", En("A small station with ticket gates only cannot have an arched roof"), TooltipColor.Warning);
                else if (shape.Elevated && shape.Tower > 0) Tell("高架駅では、「駅の上のビル」と大屋根を一緒には使えません。大屋根なしで作ります", En("An elevated station cannot have both \"Building above the station\" and an arched roof; it will be built without the arched roof"), TooltipColor.Warning);
                else if (d.Classic == null && width > ModernStation.WidestRoof) Tell($"駅の幅が {width:0} m あるので、大屋根を架けられません（{ModernStation.WidestRoof:0} m まで）", En($"At {width:0} m the station is too wide for an arched roof (at most {ModernStation.WidestRoof:0} m)"), TooltipColor.Warning);
                else if (m_Site.Bridged(shape, 5f, ModernStation.RoofTop(shape.Spec) + 1f)) Tell("駅の上を道路か線路が通っていて、大屋根とぶつかります。大屋根なしで作ります", En("A road or track over the station would block the arched roof. The station will be built without one"), TooltipColor.Warning);
                else d.Roof = true;
            }
            // the fence beside the tracks where there is no platform: not through another track
            if (shape.Cut == null && shape.Over == null && shape.Sections.Exists(o => o.Spec.HasFence)) d.Open.AddRange(survey.Open(shape.Plan));
            m_Shops = 0;
            if (Settings.Shops && shape.Spec.Dress.Classic == null /* the setting is not shown for those */ && shape.AnyElevated && shape.Raised == null && shape.Over == null)
            {
                foreach (StationShape.Section s in shape.Sections)
                    foreach (ModernStation.ShopBay bay in ModernStation.ShopBays(s.Spec))
                        if (ShopFits(shape, s, bay)) m_Shops++; else d.Closed.Add(bay.Number);
                d.Shops = m_Shops > 0;
                d.Let = d.Shops && Shops.CanLet;
                if (!d.Shops) Tell("高架下に店を置ける場所がありません（高さ 5.8 m 以上で、平らで、道路や建物のない所が必要）", En("There is no room for shops under the tracks (they need level ground with 5.8 m or more of headroom and no roads or buildings)"), TooltipColor.Warning);
            }
            d.Stop = StopAt(shape, d.Through);
            return d.Any ? d : null;
        }

        /// <summary>Joints that take less of the platforms than this are those of the game, more or less, and trains stop halfway as ever.</summary>
        private const float LongJoint = 14f;

        /// <summary>
        /// Where trains stop, see Dress.Stop: halfway along that part of the platforms where no rails of a joint are under them. A train whose last car still stands on the rail it came in by could not go
        /// out by another one: it goes back all the way, into the next track with a platform, and out from there.
        /// </summary>
        private float StopAt(StationShape shape, bool through)
        {
            if (through || m_Role != Role.None || shape.Guest != null) return 0f;
            float2 taken = m_Site.Taken(shape);
            if (math.cmax(taken) <= LongJoint) return 0f;
            float length = shape.Line.Length, most = length / 2f - StationShape.LeastFromStop - 0.1f, clear;
            float off = math.round(math.clamp((taken.x - taken.y) / 2f, -most, most) * 10f) / 10f;
            if (math.abs(off) < 1f) off = 0f;
            clear = 2f * math.min(length / 2f + off - taken.x, length / 2f - off - taken.y);       // a train stops with its middle there
            string moved = off == 0f ? "" : $"列車は中央から {math.abs(off):0} m ずれて停まります。", movedEn = off == 0f ? "" : En($"; trains stop {math.abs(off):0} m off center");
            Tell($"駅の端の約 {math.cmax(taken):0} m は、線路のつなぎ目にかかります。{moved}すぐに折り返せるのは、約 {math.max(clear, 0f):0} m までの列車です",
                En($"At one or both ends, the station overlaps track nodes by up to about {math.cmax(taken):0} m{movedEn}. Only trains up to about {math.max(clear, 0f):0} m long can turn back right away"));
            return off;
        }

        private int m_Shops;

        private const float LeastBay = 2f;

        private bool ShopFits(StationShape shape, StationShape.Section s, ModernStation.ShopBay bay)
        {
            if (!(bay.Z1 - bay.Z0 >= LeastBay)) return false;       // the columns stand so close here that nothing is left between them
            float left = ModernStation.ShopFront(s.Plan, -1) - 1f, right = ModernStation.ShopFront(s.Plan, 1) + 1f;
            Alignment bent = s.Bent;
            var places = new List<float3>();
            int n = (int)math.ceil((right - left) / 2.5f), m = (int)math.ceil((bay.Z1 - bay.Z0) / 2.5f);
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= m; j++)
                {
                    V3 p = StationShape.ToMap(bent, bent.Map(new V3(math.lerp(left, right, i / (float)n), 0f, math.lerp(bay.Z0, bay.Z1, j / (float)m))));
                    places.Add(new float3(p.X, bent.Origin.Y + bay.Floor, p.Z));
                }
            // not the station's own tracks above them: at a height of less than 6.1 m these were taken for tracks in the way (up to 0.99.19), and there was no shop at all.
            // Some of them may lie 0.3 m lower than the line, see Survey.Uneven, and a slope may sag between two columns
            float tracks = bay.Top + 0.35f - Viaduct.DeckUnder - bay.Floor;
            return m_Site.At(places, math.min(Site.Over, tracks - 1f)) == Site.Thing.Nothing;
        }

        /// <summary>No shops where a covered way to another station passes.</summary>
        private void KeepClear(StationShape shape, Dress dress, List<V3[]> ways)
        {
            if (dress == null || !dress.Shops) return;
            foreach (StationShape.Section s in shape.Sections)
                foreach (ModernStation.ShopBay bay in ModernStation.ShopBays(s.Spec))
                {
                    if (dress.Closed.Contains(bay.Number) || !Passes(s, bay, ways)) continue;
                    dress.Closed.Add(bay.Number);
                    m_Shops--;
                }
            if (m_Shops <= 0) { dress.Shops = dress.Let = false; dress.Closed.Clear(); }
        }

        private static bool Passes(StationShape.Section s, ModernStation.ShopBay bay, List<V3[]> ways)
        {
            float left = ModernStation.ShopFront(s.Plan, -1) - 1f, right = ModernStation.ShopFront(s.Plan, 1) + 1f;
            Alignment bent = s.Bent;
            for (int i = 0; i <= 8; i++)
                for (int j = 0; j <= 4; j++)
                {
                    V3 p = StationShape.ToMap(bent, bent.Map(new V3(math.lerp(left, right, i / 8f), 0f, math.lerp(bay.Z0, bay.Z1, j / 4f))));
                    foreach (V3[] way in ways)
                        for (int k = 1; k < way.Length; k++)
                            if (MathUtils.Distance(new Line2.Segment(new float2(way[k - 1].X, way[k - 1].Z), new float2(way[k].X, way[k].Z)), new float2(p.X, p.Z), out _) < 3.5f) return true;
                }
            return false;
        }

        private static string Sold(int storeys)
        {
            switch (Shops.Goods(storeys))
            {
                case Game.Economy.ResourceInEditor.Food: return Mod.Japanese ? "食料品の店" : En("food store");
                case Game.Economy.ResourceInEditor.Textiles: return Mod.Japanese ? "衣料品の店" : En("fashion store");
                case Game.Economy.ResourceInEditor.Electronics: return Mod.Japanese ? "家電の店" : En("electronics store");
                default: return Mod.Japanese ? "レストラン" : En("restaurant");
            }
        }

        private static string BesideName(Mall mall)
        {
            switch (mall.Storeys)
            {
                case Mall.Garden: return Mod.Japanese ? "駅前に花壇の広場" : En("a plaza with flower beds in front of the station");
                case Mall.Stone: return Mod.Japanese ? "駅前に石畳の広場" : En("a stone-paved plaza in front of the station");
                case Mall.Water: return Mod.Japanese ? "駅前に水盤の広場" : En("a plaza with a reflecting pool in front of the station");
                case Mall.Canopy: return Mod.Japanese ? "駅前に屋根付きの広場" : En("a plaza with a canopy in front of the station");
                case Mall.Timber: return Mod.Japanese ? "駅前に木の広場" : En("a plaza with a wooden deck in front of the station");
                case Mall.Rotary: case 26: case 27: case 28: return Mod.Japanese ? "駅前にバス・タクシーのロータリー" : En("a bus and taxi loop in front of the station");
                case Mall.Bicycles: return Mod.Japanese ? "駅前に駐輪場" : En("bike parking in front of the station");
                default: return Mod.Japanese ? $"駅前ビル {mall.Storeys} 階建て{(mall.Apart ? "（" + Sold(mall.Storeys) + "）" : "")}" : En($"a {mall.Storeys}-story store building in front of the station{(mall.Apart ? En($" ({Sold(mall.Storeys)})") : "")}");
            }
        }

        private string ExtrasText()
        {
            Dress d = m_Shape.Dress;
            if (d == null) return "";
            var r = new List<string>();
            if (d.Roof) r.Add(Mod.Japanese ? "大屋根" : En("arched roof"));
            if (d.Doors) r.Add(Mod.Japanese ? "ホーム柵" : En("platform doors"));
            if (d.Moving != 0) r.Add(Mod.Japanese ? "エスカレーター" : En("escalators"));
            if (d.Shops) r.Add(Mod.Japanese ? $"高架下の店 {m_Shops}" : En($"shops under the tracks ({m_Shops})"));
            if (r.Count == 0) return "";
            return "\nPlanExtras\t" + string.Join(Mod.Japanese ? "、" : En(", "), r);
        }
    }

    public sealed partial class Site
    {
        /// <summary>Does a road or track cross the station this high over its own tracks?</summary>
        public bool Bridged(StationShape shape, float low, float high)
        {
            Alignment line = shape.Line;
            var survey = new Survey(line);
            float left = ModernStation.ShopFront(shape.Plan, -1) - 2f, right = ModernStation.ShopFront(shape.Plan, 1) + 2f;
            using NativeList<float3> points = Points(line, left, right, line.Z0, line.Z1, 10f, out Bounds2 area);
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++)
            {
                if (!IsStreet(nets[i], out Bezier4x3 c, out float half)) continue;
                int n = (int)math.clamp(math.ceil(MathUtils.Length(c) / 4f), 2f, 200f);
                for (int k = 0; k <= n; k++)
                    if (survey.Locate(new V3(MathUtils.Position(c, k / (float)n).x, MathUtils.Position(c, k / (float)n).y, MathUtils.Position(c, k / (float)n).z), out float x, out float up, out float z) && up > low && up < high && x > left - half && x < right + half && z > line.Z0 - half && z < line.Z1 + half) return true;
            }
            return false;
        }
    }
}
