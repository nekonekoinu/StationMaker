using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// People spread over the whole width of a lane, and up to 0.40.3 all lanes of a station were 3 m wide, so on stairs they came through the
    /// glass. Stations made since have lanes as wide as there is room (StationStudio.Elbow). In those of older saves the lanes that are there
    /// get the width that the station's prefab now has; it is the same lane but for that, and nobody's way changes.
    /// </summary>
    public sealed class LaneWidths
    {
        private readonly EntityManager m_Entities;
        private readonly PrefabSystem m_Prefabs;
        private readonly HashSet<Entity> m_Seen = new HashSet<Entity>();

        public LaneWidths(World world)
        {
            m_Entities = world.EntityManager;
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
        }

        public void Forget() => m_Seen.Clear();

        /// <summary>Once for every station. Returns how many lanes were changed.</summary>
        public int Update(Entity building, StationShape shape, int[] widths)
        {
            if (widths == null || !m_Entities.HasBuffer<Game.Net.SubLane>(building) || m_Entities.HasComponent<Temp>(building) || m_Entities.HasComponent<Deleted>(building) || !m_Seen.Add(building)) return 0;
            var ways = new Walkways(shape);
            if (ways.Ways.Count != widths.Length) return 0;
            Entity usual = m_Prefabs.GetEntity(Working.Way);
            var kinds = new Entity[4];
            for (int i = 1; i <= 3; i++) kinds[i] = m_Prefabs.GetEntity(Working.WayOf(i));
            Game.Objects.Transform at = m_Entities.GetComponentData<Game.Objects.Transform>(building);
            var ends = new (float3 A, float3 D)[widths.Length];
            for (int i = 0; i < ends.Length; i++) ends[i] = (at.m_Position + math.rotate(at.m_Rotation, Working.F(ways.Ways[i].A)), at.m_Position + math.rotate(at.m_Rotation, Working.F(ways.Ways[i].D)));
            var todo = new List<(Entity Lane, Entity Kind)>();
            DynamicBuffer<Game.Net.SubLane> lanes = m_Entities.GetBuffer<Game.Net.SubLane>(building, true);
            for (int k = 0; k < lanes.Length; k++)
            {
                Entity e = lanes[k].m_SubLane;
                if (!m_Entities.HasComponent<Game.Net.PedestrianLane>(e) || !m_Entities.HasComponent<PrefabRef>(e) || !m_Entities.HasComponent<Curve>(e)) continue;
                if (m_Entities.GetComponentData<PrefabRef>(e).m_Prefab != usual) continue;
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(e).m_Bezier;
                int best = -1;
                float near = 0.3f;
                for (int i = 0; i < ends.Length; i++)
                {
                    float d = math.max(math.distance(c.a, ends[i].A), math.distance(c.d, ends[i].D));
                    if (d < near) { near = d; best = i; }
                }
                if (best >= 0 && kinds[widths[best]] != usual) todo.Add((e, kinds[widths[best]]));
            }
            foreach (var (lane, kind) in todo) m_Entities.SetComponentData(lane, new PrefabRef(kind));
            return todo.Count;
        }
    }
}
