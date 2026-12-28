using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using SubNet = Game.Net.SubNet;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// Joins the path of a station's second exit to the street right beside it. The game does that by itself for new stations
    /// since 0.7.2; before, the building said that it can be entered from its front only, and the game left the other path loose.
    /// It never looks at such a path again, so this does it once after a city is loaded, by the game's own rules (see
    /// GenerateEdgesSystem.FindNodeConnections; its ReferencesSystem checks the result and throws out what it does not like).
    /// </summary>
    public sealed class Exits
    {
        private readonly EntityManager m_Entities;
        private readonly SearchSystem m_Nets;
        private readonly PrefabSystem m_Prefabs;
        private readonly HashSet<Entity> m_Seen = new HashSet<Entity>();
        private readonly HashSet<(Entity Node, Entity Street)> m_Attempts = new HashSet<(Entity, Entity)>();
        private readonly List<Entity> m_Joined = new List<Entity>();

        public Exits(World world)
        {
            m_Entities = world.EntityManager;
            m_Nets = world.GetOrCreateSystemManaged<SearchSystem>();
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
        }

        public void Forget() { m_Seen.Clear(); m_Joined.Clear(); m_Attempts.Clear(); }
        /// <summary>This one stands somewhere else now.</summary>
        public void Forget(Entity building) { m_Seen.Remove(building); m_Attempts.Clear(); }

        private struct Near : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds2 Area;
            public NativeList<Entity> Found;
            public bool Intersect(QuadTreeBoundsXZ bounds) => MathUtils.Intersect(bounds.m_Bounds.xz, Area);
            public void Iterate(QuadTreeBoundsXZ bounds, Entity e) { if (Intersect(bounds)) Found.Add(in e); }
        }

        /// <summary>Returns true when the second exit has just been joined to a street. Every building is looked at once.</summary>
        public bool Join(Entity building, StationShape shape)
        {
            if (!shape.Works || !shape.Back || !m_Seen.Add(building) || !m_Entities.HasBuffer<SubNet>(building)) return false;
            var ways = new Walkways(shape);
            return Join(building, Working.F(ways.ToMap(ways.Paths[1].D)).xz, Working.F(ways.ToMap(ways.Paths[1].A)).xz, false);
        }

        /// <summary>The same for all paths of a station that was moved: those the game joined itself when it was built, too. Returns true when one was joined.</summary>
        public bool JoinAll(Entity building, StationShape shape)
        {
            if (!shape.Works || !m_Entities.HasBuffer<SubNet>(building)) return false;
            m_Seen.Add(building);
            var ways = new Walkways(shape);
            bool any = false;
            foreach (Walkways.Ground p in ways.Paths) any |= Join(building, Working.F(ways.ToMap(p.D)).xz, Working.F(ways.ToMap(p.A)).xz, false);
            return any;
        }

        /// <summary>
        /// The paths of a building that was moved may still lead to the streets beside its old place. The game looks at those streets again, and lets go of what is too far off by now
        /// (ReferencesSystem, only when a street changes). Returns how many streets there are.
        /// </summary>
        public int Loosen(Entity building)
        {
            if (!m_Entities.HasBuffer<SubNet>(building)) return 0;
            var again = new HashSet<Entity>();
            int streets = 0;
            DynamicBuffer<SubNet> nets = m_Entities.GetBuffer<SubNet>(building, true);
            for (int i = 0; i < nets.Length; i++)
            {
                Entity n = nets[i].m_SubNet;
                if (!m_Entities.Exists(n) || m_Entities.HasComponent<Deleted>(n) || !m_Entities.HasComponent<Node>(n) || !m_Entities.HasBuffer<ConnectedEdge>(n)) continue;
                DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(n, true);
                for (int k = 0; k < edges.Length; k++)
                {
                    Entity e = edges[k].m_Edge;
                    if (!m_Entities.Exists(e) || !m_Entities.HasComponent<Edge>(e) || !m_Entities.HasBuffer<ConnectedNode>(e) || m_Entities.HasComponent<Deleted>(e) || m_Entities.HasComponent<Temp>(e)) continue;
                    Edge ends = m_Entities.GetComponentData<Edge>(e);
                    if (ends.m_Start == n || ends.m_End == n) continue;
                    if (again.Add(e)) streets++;
                    again.Add(ends.m_Start); again.Add(ends.m_End); again.Add(n);
                }
            }
            foreach (Entity e in again) if (m_Entities.Exists(e) && !m_Entities.HasComponent<Updated>(e) && !m_Entities.HasComponent<Deleted>(e)) m_Entities.AddComponent<Updated>(e);
            return streets;
        }

        /// <summary>Recheck the public end of the square's footpath after
        /// placement, load or a street edit. The two car ends are not footpaths.</summary>
        public bool JoinCourt(Entity building, Walkways.Ground path)
        {
            if (!m_Entities.HasBuffer<SubNet>(building) || !m_Entities.HasComponent<Game.Objects.Transform>(building)) return false;
            var tr = m_Entities.GetComponentData<Game.Objects.Transform>(building);
            float2 World(System.Numerics.Vector3 p) => (tr.m_Position + math.rotate(tr.m_Rotation, Working.F(p))).xz;
            return Join(building, World(path.D), World(path.A), true);
        }

        /// <summary>The path of a further entrance (ends in the map) that is joined to nothing: to the street before it. Once for each street; the game may throw it out again.</summary>
        public bool JoinFurther(Entity building, float2 outer, float2 inner) => m_Entities.HasBuffer<SubNet>(building) && Join(building, outer, inner, false, true);

        /// <summary>For the log: the streets around this place, the nearest first.</summary>
        public string Around(float3 at, float2 away)
        {
            var it = new Near { Area = new Bounds2(at.xz - 30f, at.xz + 30f), Found = new NativeList<Entity>(32, Allocator.Temp) };
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = m_Nets.GetNetSearchTree(true, out JobHandle wait);
            wait.Complete();
            tree.Iterate(ref it);
            var r = new List<(float Far, string Text)>();
            for (int i = 0; i < it.Found.Length; i++)
            {
                Entity e = it.Found[i];
                if (!m_Entities.Exists(e) || !m_Entities.HasComponent<Edge>(e) || !m_Entities.HasComponent<Curve>(e) || m_Entities.HasComponent<Owner>(e) || m_Entities.HasComponent<Temp>(e) || m_Entities.HasComponent<Deleted>(e)) continue;
                Entity p = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!m_Entities.HasComponent<NetData>(p) || !m_Entities.HasComponent<NetGeometryData>(p) || (m_Entities.GetComponentData<NetData>(p).m_RequiredLayers & (Layer.Road | Layer.Pathway)) == 0) continue;
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(e).m_Bezier;
                float far = MathUtils.Distance(c.xz, at.xz, out float t) - m_Entities.GetComponentData<NetGeometryData>(p).m_DefaultWidth / 2f;
                float3 on = MathUtils.Position(c, t);
                r.Add((far, $"{(m_Prefabs.TryGetPrefab(p, out PrefabBase b) ? b.name : "?")} {e.Index}: {far:0.0} m to its edge, {on.y - at.y:0.0} m higher, straight ahead {math.dot(math.normalizesafe(on.xz - at.xz), math.normalizesafe(away)):0.00}"));
            }
            it.Found.Dispose();
            r.Sort((a, b) => a.Far.CompareTo(b.Far));
            return r.Count == 0 ? "no street within 30 m" : string.Join("; ", r.GetRange(0, System.Math.Min(3, r.Count)).ConvertAll(q => q.Text));
        }

        private bool HasSidewalk(Entity street, float side)
        {
            if (!m_Entities.HasComponent<Composition>(street)) return false;
            Entity composition = m_Entities.GetComponentData<Composition>(street).m_Edge;
            if (!m_Entities.HasBuffer<NetCompositionLane>(composition)) return false;
            foreach (var lane in m_Entities.GetBuffer<NetCompositionLane>(composition, true))
                if ((lane.m_Flags & LaneFlags.Pedestrian) != 0 && lane.m_Position.x * side >= -0.1f) return true;
            return false;
        }

        private bool Join(Entity building, float2 outer, float2 inner, bool court, bool once = false)
        {
            float2 away = math.normalizesafe(outer - inner);
            Entity node = Entity.Null, path = Entity.Null;
            DynamicBuffer<SubNet> nets = m_Entities.GetBuffer<SubNet>(building, true);
            for (int i = 0; i < nets.Length; i++)
            {
                Entity n = nets[i].m_SubNet;
                if (!m_Entities.Exists(n) || m_Entities.HasComponent<Deleted>(n) || !m_Entities.HasComponent<Node>(n) || !m_Entities.HasBuffer<ConnectedEdge>(n) || math.distance(m_Entities.GetComponentData<Node>(n).m_Position.xz, outer) > 1f) continue;
                DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(n, true);
                if (edges.Length != 1) return false;    // the player has joined something to it, or the game
                node = n;
                path = edges[0].m_Edge;
            }
            if (node == Entity.Null) return false;
            if (court)
            {
                if (!m_Entities.HasComponent<PrefabRef>(path) || m_Entities.HasComponent<Deleted>(path)
                    || m_Entities.HasComponent<Temp>(path)) return false;
                if (!m_Prefabs.TryGetPrefab(m_Entities.GetComponentData<PrefabRef>(path), out NetPrefab type)
                    || type != Working.Path && type != Working.Unseen) return false;
            }

            Entity prefab = m_Entities.GetComponentData<PrefabRef>(node).m_Prefab;
            if (!m_Entities.HasComponent<LocalConnectData>(prefab) || !m_Entities.HasComponent<NetGeometryData>(prefab)) return false;
            LocalConnectData rule = m_Entities.GetComponentData<LocalConnectData>(prefab);
            float reach = m_Entities.GetComponentData<NetGeometryData>(prefab).m_DefaultWidth / 2f + rule.m_SearchDistance;
            float3 at = m_Entities.GetComponentData<Node>(node).m_Position;
            var it = new Near { Area = new Bounds2(at.xz - reach - 8f, at.xz + reach + 8f), Found = new NativeList<Entity>(32, Allocator.Temp) };
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = m_Nets.GetNetSearchTree(true, out JobHandle wait);
            wait.Complete();
            tree.Iterate(ref it);
            Entity street = Entity.Null;
            float best = float.MaxValue, where = 0f;
            for (int i = 0; i < it.Found.Length; i++)
            {
                Entity e = it.Found[i];
                if (!m_Entities.Exists(e) || !m_Entities.HasComponent<Edge>(e) || !m_Entities.HasComponent<Curve>(e) || !m_Entities.HasBuffer<ConnectedNode>(e) || m_Entities.HasComponent<Owner>(e) || m_Entities.HasComponent<Temp>(e) || m_Entities.HasComponent<Deleted>(e)) continue;
                Entity p = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!m_Entities.HasComponent<NetData>(p) || !m_Entities.HasComponent<NetGeometryData>(p) || (m_Entities.GetComponentData<NetData>(p).m_RequiredLayers & (Layer.Road | Layer.Pathway)) == 0) continue;
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(e).m_Bezier;
                bool lots = m_Entities.HasComponent<RoadData>(p) && (m_Entities.GetComponentData<RoadData>(p).m_Flags & Game.Prefabs.RoadFlags.EnableZoning) != 0;
                float far = MathUtils.Distance(c.xz, at.xz, out float t) - m_Entities.GetComponentData<NetGeometryData>(p).m_DefaultWidth / 2f;
                float3 on = MathUtils.Position(c, t);
                if (court)
                {
                    float2 right = MathUtils.Right(math.normalizesafe(MathUtils.Tangent(c, t).xz));
                    float side = math.sign(math.dot(right, at.xz - on.xz));
                    if (far < -1f || far > 2.5f || !HasSidewalk(e, side)) continue;
                }
                if (far > reach + (lots ? 8f : 0f) || far >= best || math.abs(on.y - at.y) > 2f || math.dot(math.normalizesafe(on.xz - at.xz), away) < 0.75f) continue;
                best = far;
                street = e;
                where = t;
            }
            it.Found.Dispose();
            if (street == Entity.Null) return false;
            foreach (var n in m_Entities.GetBuffer<ConnectedNode>(street, true)) if (n.m_Node == node) return false;
            if ((court || once) && !m_Attempts.Add((node, street))) return false;

            m_Entities.GetBuffer<ConnectedNode>(street).Add(new ConnectedNode(node, where));
            Edge ends = m_Entities.GetComponentData<Edge>(street);
            foreach (Entity e in new[] { street, ends.m_Start, ends.m_End, node, path }) if (!m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
            m_Joined.Add(node);
            return true;
        }

        /// <summary>A moment later: how many of the paths joined above the game has accepted.</summary>
        public string Result()
        {
            int kept = 0;
            foreach (Entity n in m_Joined) if (m_Entities.Exists(n) && m_Entities.HasBuffer<ConnectedEdge>(n) && m_Entities.GetBuffer<ConnectedEdge>(n, true).Length > 1) kept++;
            string r = $"{m_Joined.Count} station footpaths joined to the street beside them, {kept} accepted by the game";
            m_Joined.Clear();
            return r;
        }
    }
}
