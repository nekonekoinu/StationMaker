using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using SubLane = Game.Net.SubLane;
using TrackLane = Game.Net.TrackLane;

namespace StationDisplayProto
{
    /// <summary>
    /// Where the tracks of one net lie across it. The game's own have one in the middle or two, 2 m to either side; with other mods players build nets with
    /// four of them side by side, with a strip between them, or with one that is not in the middle.
    /// </summary>
    public static class NetTracks
    {
        /// <summary>From the middle of a double track to its tracks.</summary>
        public const float Usual = 2f;
        internal const float Tolerance = 0.25f;
        private const float Bend = 0.35f;

        /// <summary>
        /// Metres to the right of the net's middle line, seen in its own direction, from left to right. Empty where no station can be: no tracks, tracks nearer to
        /// each other than trains need or that do not run along the net, or cars or trams on the same net.
        /// </summary>
        public static List<float> Across(EntityManager entities, Entity edge) => Across(entities, edge, null);

        /// <summary>"ways": for every one whether trains go in the net's own direction (1), against it (-1) or both ways (0).</summary>
        public static List<float> Across(EntityManager entities, Entity edge, List<int> ways)
        {
            var at = new List<float>();
            var goes = new List<int>();
            ways?.Clear();
            if (!entities.HasBuffer<SubLane>(edge) || !entities.HasComponent<Curve>(edge)) return at;
            Bezier4x3 curve = entities.GetComponentData<Curve>(edge).m_Bezier;
            DynamicBuffer<SubLane> lanes = entities.GetBuffer<SubLane>(edge, true);
            bool strays = false, others = false;
            for (int i = 0; i < lanes.Length; i++)
            {
                Entity lane = lanes[i].m_SubLane;
                if (!entities.HasComponent<Curve>(lane)) continue;
                if (!entities.HasComponent<TrackLane>(lane)) { others |= entities.HasComponent<Game.Net.CarLane>(lane); continue; }
                others |= !ForTrains(entities, lane);
                Bezier4x3 c = entities.GetComponentData<Curve>(lane).m_Bezier;
                float x = Aside(curve, MathUtils.Position(c, 0.5f), out float t);
                strays |= math.abs(Aside(curve, MathUtils.Position(c, 0.1f), out _) - x) > Bend || math.abs(Aside(curve, MathUtils.Position(c, 0.9f), out _) - x) > Bend;
                int way = (entities.GetComponentData<TrackLane>(lane).m_Flags & TrackLaneFlags.Twoway) != 0 ? 0 : math.dot(MathUtils.Tangent(c, 0.5f).xz, MathUtils.Tangent(curve, t).xz) >= 0f ? 1 : -1;
                int k = 0;
                while (k < at.Count && at[k] < x - Tolerance) k++;
                if (k < at.Count && at[k] <= x + Tolerance) { if (goes[k] != way) goes[k] = 0; continue; }      // another piece of the same one
                at.Insert(k, x);
                goes.Insert(k, way);
            }
            if (!Plain(at))
            {
                for (int i = 0; i + 1 < at.Count; i++) strays |= at[i + 1] - at[i] < Layout.Closest;
                if (strays || others) { at.Clear(); goes.Clear(); }
            }
            ways?.AddRange(goes);
            return at;
        }

        /// <summary>As the game's own single and double tracks.</summary>
        private static bool Plain(List<float> at) => at.Count == 1 ? math.abs(at[0]) < Tolerance : at.Count == 2 && math.abs(at[0] + Usual) <= Tolerance && math.abs(at[1] - Usual) <= Tolerance;

        /// <summary>Tracks farther out than those of a double track.</summary>
        public static bool IsWide(List<float> at) => at.Count > 0 && Half(at) > Usual + Tolerance;

        /// <summary>From the middle line to the outermost track.</summary>
        public static float Half(List<float> at) => at.Count == 0 ? 0f : math.max(math.abs(at[0]), math.abs(at[at.Count - 1]));

        /// <summary>The same for a node: of the widest net that ends there.</summary>
        public static float HalfAt(EntityManager entities, Entity node)
        {
            float half = 0f;
            if (!entities.HasBuffer<ConnectedEdge>(node)) return half;
            DynamicBuffer<ConnectedEdge> edges = entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++) half = math.max(half, Half(Across(entities, edges[i].m_Edge)));
            return half;
        }

        /// <summary>How far to the right of the curve a place is.</summary>
        public static float Aside(Bezier4x3 curve, float3 p, out float t)
        {
            MathUtils.Distance(curve.xz, p.xz, out t);
            float2 d = math.normalizesafe(MathUtils.Tangent(curve, t).xz), o = p.xz - MathUtils.Position(curve, t).xz;
            return o.x * d.y - o.y * d.x;
        }

        private static bool ForTrains(EntityManager entities, Entity lane)
        {
            return entities.HasComponent<PrefabRef>(lane) && IsForTrains(entities, entities.GetComponentData<PrefabRef>(lane).m_Prefab);
        }

        internal static bool IsForTrains(EntityManager entities, Entity prefab)
        {
            return entities.HasComponent<TrackLaneData>(prefab) && (entities.GetComponentData<TrackLaneData>(prefab).m_TrackTypes & (TrackTypes.Train | TrackTypes.Subway)) != 0;
        }
    }
}
