using System.Collections.Generic;
using System.Linq;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;
using Edge = Game.Net.Edge;
using SubLane = Game.Net.SubLane;

namespace StationDisplayProto
{
    /// <summary>
    /// Joins the lanes for buses and taxis where one splits into two or two become one. Where a lane ends less than 0.1 m from where the next
    /// begins, the game makes no lane for the node; it gives both ends the same number instead (LaneReferencesSystem). It does so for one pair
    /// after the other and writes down one number per end, so where two pairs share an end the second one keeps a number nobody else has: a
    /// dead end, and "no car access" over all of it. Which one it is changes each time, so making the lanes anew does not help.
    /// Runs right after that, whenever such a node was made anew, and before anything looks at the lanes.
    /// </summary>
    public partial class DriveForkSystem : GameSystemBase
    {
        private const float Same = 0.12f;       // metres

        private EntityQuery m_Nodes;
        private PrefabSystem m_Prefabs;
        private int m_Said;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Nodes = GetEntityQuery(ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<ConnectedEdge>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Deleted>());
            RequireForUpdate(m_Nodes);
        }

        private struct End { public Entity Lane; public bool Starts, Between; public PathNode Number; public float3 At; public int Group; }

        private bool m_Failed;
        protected override void OnUpdate()
        {
            try { Look(); }
            catch (System.Exception e) { if (!m_Failed) Mod.Log.Error(e, "Could not join the lanes for buses and taxis"); m_Failed = true; }
        }

        private void Look()
        {
            if (Working.Drive == null || !m_Prefabs.TryGetEntity(Working.Drive, out Entity kind)) return;
            var forks = new List<Entity>();
            using (NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp))
                foreach (Entity node in nodes) if (Pieces(node, kind).Count >= 3) forks.Add(node);
            foreach (Entity node in forks)
            {
                int joined = Join(node, kind);
                if (joined > 0 && m_Said++ < 20) Mod.Log.Info($"Lanes for buses and taxis: {joined} ends joined at the fork {node.Index}");
            }
        }

        private List<Entity> Pieces(Entity node, Entity kind)
        {
            var r = new List<Entity>();
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Temp>(e) || EntityManager.GetComponentData<PrefabRef>(e).m_Prefab != kind) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(e);
                if (ends.m_Start == node || ends.m_End == node) r.Add(e);
            }
            return r;
        }

        private int Join(Entity node, Entity kind)
        {
            var ends = new List<End>();
            void Note(Entity lane, bool starts, bool between)
            {
                Lane l = EntityManager.GetComponentData<Lane>(lane);
                Colossal.Mathematics.Bezier4x3 way = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
                ends.Add(new End { Lane = lane, Starts = starts, Between = between, Number = starts ? l.m_StartNode : l.m_EndNode, At = starts ? way.a : way.d, Group = ends.Count });
            }
            IEnumerable<Entity> Lanes(Entity net)
            {
                var r = new List<Entity>();
                if (!EntityManager.HasBuffer<SubLane>(net)) return r;
                DynamicBuffer<SubLane> lanes = EntityManager.GetBuffer<SubLane>(net, true);
                for (int i = 0; i < lanes.Length; i++)
                {
                    Entity l = lanes[i].m_SubLane;
                    if (EntityManager.HasComponent<CarLane>(l) && EntityManager.HasComponent<Curve>(l) && !EntityManager.HasComponent<Deleted>(l) && !EntityManager.HasComponent<Game.Net.SecondaryLane>(l)) r.Add(l);
                }
                return r;
            }
            foreach (Entity e in Pieces(node, kind))
            {
                float here = EntityManager.GetComponentData<Edge>(e).m_End == node ? 1f : 0f;
                foreach (Entity l in Lanes(e))
                {
                    if (!EntityManager.HasComponent<EdgeLane>(l)) continue;
                    float2 along = EntityManager.GetComponentData<EdgeLane>(l).m_EdgeDelta;
                    if (along.x == here) Note(l, true, false);
                    else if (along.y == here) Note(l, false, false);
                }
            }
            int own = ends.Count;
            foreach (Entity l in Lanes(node)) { Note(l, true, true); Note(l, false, true); }

            // ends that touch, one coming and one going, belong together, and so does all that has the same number already
            void Merge(int a, int b)
            {
                int from = ends[b].Group, to = ends[a].Group;
                if (from == to) return;
                for (int i = 0; i < ends.Count; i++) if (ends[i].Group == from) { End e = ends[i]; e.Group = to; ends[i] = e; }
            }
            for (int i = 0; i < ends.Count; i++)
                for (int j = i + 1; j < ends.Count; j++)
                    if (ends[i].Number.Equals(ends[j].Number) || j < own && ends[i].Starts != ends[j].Starts && math.distance(ends[i].At, ends[j].At) < Same) Merge(i, j);

            int joined = 0;
            foreach (IGrouping<int, End> together in ends.GroupBy(e => e.Group))
            {
                PathNode number = together.GroupBy(e => e.Number).OrderByDescending(g => g.Count()).First().Key;
                foreach (End e in together)
                {
                    if (e.Number.Equals(number)) continue;
                    Lane l = EntityManager.GetComponentData<Lane>(e.Lane);
                    if (e.Starts) l.m_StartNode = number; else l.m_EndNode = number;
                    EntityManager.SetComponentData(e.Lane, l);
                    if (!EntityManager.HasComponent<Updated>(e.Lane) && !EntityManager.HasComponent<PathfindUpdated>(e.Lane)) EntityManager.AddComponent<PathfindUpdated>(e.Lane);
                    joined++;
                }
            }
            return joined;
        }
    }
}
