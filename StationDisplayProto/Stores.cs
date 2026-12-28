using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // The store beside the square in front of the station: where there is room for it.
    public sealed partial class StationToolSystem
    {
        private const float StoreGap = 0.3f, StoreUneven = 2.5f;      // least distance to the station; most the ground may differ from the square
        private float3 m_LotFront; private float2 m_LotAway;                // of the larger lot, see m_HeadFront
        private readonly List<(float3 A, float3 B, float Wide, bool Store)> m_StoreBands = new List<(float3, float3, float, bool)>();
        private readonly List<Bezier4x3> m_StoreLanes = new List<Bezier4x3>();

        /// <summary>The largest place that is free, to the right or left of the square of "shape", which has no store yet. null: nowhere, and that is told.</summary>
        private Mall FindStore(StationShape shape)
        {
            m_StoreBands.Clear();
            m_StoreLanes.Clear();
            bool wheels = Settings.Mall == Mall.Rotary, left = World.GetOrCreateSystemManaged<Game.City.CityConfigurationSystem>().leftHandTraffic;
            if (wheels && (!Working.Wheels || Working.DriveBay == null)) { Tell("注意：このゲームにはバス停やタクシー乗り場の部品が見つからないので、置けません", En("Note: the parts for bus stops and taxi stands could not be found in this game, so they cannot be placed"), TooltipColor.Warning); return null; }
            var ways = new Walkways(shape);
            float c = math.cos(ways.Heading), n = math.sin(ways.Heading);
            float2 origin = new float2(ways.Origin.X, ways.Origin.Z);
            // places of other halls on this platform, seen from the square
            var others = new List<float2>();
            float2 Seen(V3 map) { float2 d = new float2(map.X, map.Z) - origin; return new float2(d.x * c - d.y * n, d.x * n + d.y * c); }
            for (int i = shape.Back ? 2 : 1; i < ways.Squares.Count; i++)
            {
                V3[] a = ways.Squares[i];
                for (int k = 0; k < a.Length; k++) for (int j = 0; j < 4; j++) { V3 p = V3.Lerp(a[k], a[(k + 1) % a.Length], j / 4f); others.Add(new float2(p.X, p.Z)); }
            }
            for (int i = 1; i < shape.Sections.Count; i++)
            {
                StationShape.Section o = shape.Sections[i];
                if (o.Gate || o.Bare) continue;
                float x = o.Elevated ? Viaduct.HallX(o.Plan) : o.Plan.HallX, end = o.Elevated ? Viaduct.End(o.Spec.Extra) : StairEnd + o.Spec.Extra;
                foreach (int side in new[] { -1, 1 }) for (float z = -end; z <= end; z += 2f) others.Add(Seen(StationShape.ToMap(o.Bent, o.Bent.Map(new V3(side * x, 0f, z)))));
            }

            TerrainHeightData heights = m_Terrain.GetHeightData();
            var why = new List<(string Ja, string En)>();
            void No(string ja, string en) { if (!why.Contains((ja, en))) why.Add((ja, en)); }
            bool head = shape.Head != null;
            int first = !head && !shape.Elevated ? shape.Front : 1;       // there it can be joined to the hall
            // A place for buses reaches as far as the street does, and is as wide as there is room for. One that would be at no street is only
            // taken when there is no other.
            if (wheels)
            {
                (int Kind, int Side, int Deep)? spare = null;
                foreach (int kind in Mall.Forecourts)
                    foreach (int side in new[] { first, -first })
                    {
                        int deep = 3;
                        if (!head)
                        {
                            float wide = new Mall(kind, side, 3).Cells * 8f, back = -ways.LotD * 4f, near = float.MaxValue;
                            foreach (float x in new[] { side * 13.6f, side * (8f + wide * 0.5f), side * (2.4f + wide) })
                            {
                                float3 from = F(ways.ToMap(new V3(x, 0f, back + 8f)));
                                float d = m_Site.Ahead(from, math.normalizesafe(F(ways.ToMap(new V3(x, 0f, back + 9f))).xz - from.xz), Mall.MostDeep * 8f + Mall.MostReach - 8f, 0.4f);
                                if (d >= 0f) near = math.min(near, d + 8f);
                            }
                            if (near < 24f) { No($"道路までが {near:0} m しかありません", En($"the road is only {near:0} m away")); continue; }
                            if (near < float.MaxValue) deep = math.min((int)(near / 8f), Mall.MostDeep);
                        }
                        Mall m = Try(kind, side, deep, false, out bool street);
                        if (m != null) return m;
                        if (!street && spare == null) spare = (kind, side, deep);
                    }
                if (spare != null) return Try(spare.Value.Kind, spare.Value.Side, spare.Value.Deep, true, out _);
            }
            else
                for (int deep = 3; deep >= (head ? 3 : 2); deep--)
                {
                    why.Clear();
                    foreach (int side in new[] { first, -first }) { Mall m = Try(Settings.Mall, side, deep, true, out _); if (m != null) return m; }
                }

            // street: false when there is room but no street where buses would drive in or out
            Mall Try(int kind, int side, int deep, bool anyway, out bool street)
            {
                street = true;
                bool apart = Shops.Possible && kind >= Mall.LeastStoreys && kind <= Mall.MostStoreys;      // a building of its own
                var m = new Mall(kind, side, deep, wheels && left, apart: apart);
                int cells = apart ? Mall.Across : m.Cells;
                float2 half = new float2(ways.LotW + cells, deep) * 4f, middle = new float2(side * cells * 4f, (deep - ways.LotD) * 4f);
                if (others.Exists(p => math.all(math.abs(p - middle) < half + 0.5f))) { No("ほかの駅舎や出入口があります", En("another hall or entrance is there")); return null; }
                if (m.Gap(shape.Spec, shape.Front) < StoreGap) { No("カーブの内側で、駅に重なります", En("on the inside of the curve it would overlap the station")); return null; }
                float3 On(float x, float z) => F(ways.ToMap(new V3(middle.x + x, 0f, middle.y + z)));
                var places = new List<float3>();
                float off = 0f;
                for (float z = -half.y + 0.4f; z < half.y; z += 1.94f)
                    for (float x = -half.x + 0.4f; x < half.x; x += 1.94f)
                    {
                        float3 p = On(x, z);
                        places.Add(p);
                        if (heights.isCreated) { float d = TerrainUtils.SampleHeight(ref heights, p) - p.y; if (math.abs(d) > math.abs(off)) off = d; }
                    }
                if (math.abs(off) > StoreUneven) { No($"地面の高さが {math.abs(off):0.0} m 違います", En($"the ground height differs by {math.abs(off):0.0} m")); return null; }
                Site.Thing there = m_Site.At(places);
                if (there == Site.Thing.Building) { No("建物があります", En("a building is in the way")); return null; }
                if (there != Site.Thing.Nothing) { No("道路や線路があります", En("a road or track is in the way")); return null; }

                m.Place(shape.Spec, out float x0, out float x1, out float z0, out float z1);
                if (apart) { x0 -= middle.x; x1 -= middle.x; }        // from the middle of both lots, as below
                float2 away = math.normalizesafe(On(0f, half.y).xz - On(0f, 0f).xz);
                // the street may be a few metres away: paths and lanes go on up to it
                float inset = wheels ? Forecourt.Leg : 2.3f;
                float Reach(float x) => m_Site.Ahead(On(x, half.y), away, Mall.MostReach);
                float low = Reach(x0 + inset), high = Reach(x1 - inset), way = Reach(-middle.x);
                float Known(float r) => r >= 0f ? r : 0f;
                street = !wheels || low >= 0f && high >= 0f;
                if (!street && !anyway) return null;
                m_LotFront = On(apart ? -middle.x : 0f, half.y);
                m_LotAway = away;
                m = wheels ? new Mall(m.Storeys, side, deep, left, Known(low), Known(high), Known(way)) : way > Rotary.Spare ? new Mall(m.Storeys, side, deep, way: way, apart: apart) : m;
                if (apart && Reach(m.Aside(shape.Spec) - middle.x) < 0f) Tell("注意：駅前ビルの正面から 8 m 以内に車道がないので、駅につながる車道を使います。駅にも車道がつながっていないと、店は開きません", En("Note: there is no road within 8 m of the front of the store building, so it will use the road connected to the station. If no road is connected to the station either, the shops will stay closed"), TooltipColor.Warning);
                if (!street && (low >= 0f || high >= 0f || way >= 0f)) Tell("注意：バスとタクシーの出入口の前に車道がありません。敷地の前（緑の帯の道路側）から 8 m 以内に車道を通すと、入れるようになります", En("Note: there is no road in front of the bus and taxi entrance. Buses and taxis can enter once there is a road within 8 m of the front of the lot (the side of the green strip facing the road)"), TooltipColor.Warning);
                if (wheels)
                {
                    var turn = new Forecourt(m, shape.Spec);
                    foreach (Forecourt.Lane l in turn.Lanes) { float3 P(System.Numerics.Vector2 p) { V3 q = turn.At(p); return On(q.X, q.Z); } m_StoreLanes.Add(new Bezier4x3(P(l.A), P(l.B), P(l.C), P(l.D))); }
                }
                m_StoreBands.Add((On(x0, (z0 + z1) / 2f), On(x1, (z0 + z1) / 2f), z1 - z0, true));
                if (deep > ways.LotD) m_StoreBands.Add((On(-middle.x, 8f - half.y), On(-middle.x, half.y), 15.4f, false));
                return m;
            }

            var m0 = new Mall(wheels ? 26 : Settings.Mall, 1, 3);        // as wide as a store that is a part of the station
            string ja = string.Join("、", why.ConvertAll(w => w.Ja)), en = string.Join(", ", why.ConvertAll(w => w.En));
            Tell($"注意：駅前のビルや広場を置けません（{ja}）。駅前広場の隣に、幅 {m0.Cells * 8} m × 奥行き {(head || wheels ? 24 : 16)} m の平らな場所が必要です。このまま作ると、なしになります", En($"Note: the store building or plaza cannot be placed in front of the station ({en}). It needs a flat area {m0.Cells * 8} m wide and {(head || wheels ? 24 : 16)} m deep next to the station plaza. If you proceed, the station will be built without it"), TooltipColor.Warning);
            return null;
        }

        private void DrawStore(Game.Rendering.OverlayRenderSystem.Buffer buffer)
        {
            foreach (var (a, b, wide, store) in m_StoreBands)
            {
                UnityEngine.Color color = store ? m_Allowed ? s_GoodHall : BadHall : m_Allowed ? s_Square : Bad;
                buffer.DrawCurve(color, color, 0f, Game.Rendering.OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), wide, default);
            }
            foreach (Bezier4x3 c in m_StoreLanes) { UnityEngine.Color color = m_Allowed ? s_Square : Bad; buffer.DrawCurve(color, color, 0f, Game.Rendering.OverlayRenderSystem.StyleFlags.Projected, c, 3f, default); }
        }
    }
}
