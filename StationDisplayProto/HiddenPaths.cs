using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using SubNet = Game.Net.SubNet;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// The short path at the front of every entrance is what the game joins to a street. It lies on the paving of the square, where it only
    /// disturbs, so it becomes the game's own footpath that is not seen; its buildings use that everywhere. The game joins that to a street
    /// built beside it as well, but its tool for footpaths does not find what is not seen: only while the player has that tool in hand, the
    /// paths that lead nowhere yet are seen, so that one can draw a footpath to them.
    /// It is changed in place as the game does when a road is replaced by another kind (ApplyNetSystem).
    /// </summary>
    public sealed class HiddenPaths
    {
        private const int Most = 6;     // changes of one path in a session; should the game ever disagree about what is joined, this ends it
        private const float Flat = 2f;  // what goes down farther may be the way to an underground, which is never seen

        private readonly EntityManager m_Entities;
        private readonly PrefabSystem m_Prefabs;
        private readonly Dictionary<Entity, int> m_Times = new Dictionary<Entity, int>();

        public HiddenPaths(World world)
        {
            m_Entities = world.EntityManager;
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
        }

        /// <summary>The player is about to draw footpaths: show where one can be joined.</summary>
        public bool Drawing { get; private set; }

        /// <summary>True when that has changed, and the paths are to be looked at.</summary>
        public bool Draw(bool drawing)
        {
            if (Drawing == drawing) return false;
            Drawing = drawing;
            m_Times.Clear();
            return true;
        }

        public void Forget() { m_Times.Clear(); Drawing = false; }

        /// <summary>Looks at the paths of one building.</summary>
        public void Update(Entity building, ref int hidden, ref int shown)
        {
            if (Working.Path == null || Working.Unseen == null || !m_Entities.HasBuffer<SubNet>(building)) return;
            Entity plain = m_Prefabs.GetEntity(Working.Path), unseen = m_Prefabs.GetEntity(Working.Unseen);
            var paths = new List<Entity>();
            DynamicBuffer<SubNet> nets = m_Entities.GetBuffer<SubNet>(building, true);
            for (int i = 0; i < nets.Length; i++)
            {
                Entity n = nets[i].m_SubNet;
                if (!Real(n) || !m_Entities.HasComponent<Edge>(n) || !m_Entities.HasComponent<Curve>(n)) continue;
                Entity kind = m_Entities.GetComponentData<PrefabRef>(n).m_Prefab;
                if (kind == plain || kind == unseen) paths.Add(n);
            }
            foreach (Entity path in paths)
            {
                Edge ends = m_Entities.GetComponentData<Edge>(path);
                if (!Real(ends.m_Start) || !Real(ends.m_End)) continue;
                bool steep = math.abs(m_Entities.GetComponentData<Node>(ends.m_Start).m_Position.y - m_Entities.GetComponentData<Node>(ends.m_End).m_Position.y) > Flat;
                bool leads = Leads(ends.m_Start, building, out bool shared0) | Leads(ends.m_End, building, out bool shared1), hide = leads || steep || !Drawing;
                Entity kind = hide ? unseen : plain;
                if (m_Entities.GetComponentData<PrefabRef>(path).m_Prefab == kind) continue;
                m_Times.TryGetValue(path, out int times);
                if (times >= Most) continue;
                m_Times[path] = times + 1;
                Change(path, kind, hide);
                if (!shared0) Change(ends.m_Start, kind, hide);
                if (!shared1) Change(ends.m_End, kind, hide);
                if (hide) hidden++; else shown++;
                foreach (Entity node in new[] { ends.m_Start, ends.m_End })
                {
                    using NativeArray<ConnectedEdge> beside = m_Entities.GetBuffer<ConnectedEdge>(node, true).ToNativeArray(Allocator.Temp);
                    foreach (ConnectedEdge b in beside)
                    {
                        if (!Real(b.m_Edge) || !m_Entities.HasComponent<Edge>(b.m_Edge)) continue;
                        Refresh(b.m_Edge);
                        Edge other = m_Entities.GetComponentData<Edge>(b.m_Edge);
                        Refresh(other.m_Start);
                        Refresh(other.m_End);
                    }
                }
            }
        }

        /// <summary>Is something that is not the building's own joined to this end? "shared": that ends here as well, so the node belongs to both.</summary>
        private bool Leads(Entity node, Entity building, out bool shared)
        {
            shared = false;
            bool leads = false;
            if (!m_Entities.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (!Real(e) || !m_Entities.HasComponent<Edge>(e)) continue;
                if (m_Entities.HasComponent<Owner>(e) && m_Entities.GetComponentData<Owner>(e).m_Owner == building) continue;
                leads = true;
                Edge ends = m_Entities.GetComponentData<Edge>(e);
                shared |= ends.m_Start == node || ends.m_End == node;
            }
            return leads;
        }

        private void Change(Entity e, Entity kind, bool hide)
        {
            m_Entities.SetComponentData(e, new PrefabRef(kind));
            if (hide && !m_Entities.HasComponent<Marker>(e)) m_Entities.AddComponent<Marker>(e);
            if (!hide && m_Entities.HasComponent<Marker>(e)) m_Entities.RemoveComponent<Marker>(e);
            if (hide && m_Entities.HasBuffer<Game.Objects.ConnectedActivityLocation>(e)) m_Entities.GetBuffer<Game.Objects.ConnectedActivityLocation>(e).Clear();
            Refresh(e);
        }

        private bool Real(Entity e) => m_Entities.Exists(e) && m_Entities.HasComponent<PrefabRef>(e) && !m_Entities.HasComponent<Temp>(e) && !m_Entities.HasComponent<Deleted>(e);

        private void Refresh(Entity e)
        {
            if (Real(e) && !m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
        }
    }
}
