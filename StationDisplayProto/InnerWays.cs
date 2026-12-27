using System.Collections.Generic;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Notifications;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// Takes away the game's warning "no pedestrian connection" where it is wrong. Under an entrance to the underground that was added to a
    /// station the game itself joins the foot of the stair to the platform, by ways that nobody sees and that belong to the station. When it
    /// looks for loose ends of the station's ways it leaves out what belongs to a building added to it, so it takes both ends of those ways for
    /// loose. Only that is cleared: both ends must be such places, and each of them must be joined to a way. All other warnings stay.
    /// </summary>
    public sealed class InnerWays
    {
        private readonly EntityManager m_Entities;
        private readonly IconCommandSystem m_Icons;
        private readonly EntityQuery m_Marked;
        private readonly HashSet<int> m_Ends = new HashSet<int>();
        private readonly HashSet<Entity> m_Told = new HashSet<Entity>();

        public InnerWays(World world, EntityQuery marked)
        {
            m_Entities = world.EntityManager;
            m_Icons = world.GetOrCreateSystemManaged<IconCommandSystem>();
            m_Marked = marked;
        }

        public static readonly ComponentType[] Marked =
        {
            ComponentType.ReadOnly<IconElement>(), ComponentType.ReadOnly<InstalledUpgrade>(), ComponentType.ReadOnly<PrefabRef>(),
            ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>()
        };

        public void Forget() => m_Told.Clear();

        /// <summary>annexes: the game's numbers for the prefabs this mod adds to stations.</summary>
        public void Clear(Entity warning, Dictionary<Entity, string> annexes)
        {
            if (warning == Entity.Null || m_Marked.IsEmptyIgnoreFilter) return;
            using NativeArray<Entity> stations = m_Marked.ToEntityArray(Allocator.Temp);
            foreach (Entity e in stations)
            {
                DynamicBuffer<IconElement> icons = m_Entities.GetBuffer<IconElement>(e, true);
                if (icons.Length == 0 || !FindEnds(e, annexes)) continue;
                int gone = 0;
                var commands = default(IconCommandBuffer);
                for (int i = 0; i < icons.Length; i++)
                {
                    Entity icon = icons[i].m_Icon;
                    if (!m_Entities.Exists(icon) || m_Entities.HasComponent<Deleted>(icon) || !m_Entities.HasComponent<PrefabRef>(icon) || !m_Entities.HasComponent<Target>(icon) || !m_Entities.HasComponent<Icon>(icon)) continue;
                    if (m_Entities.GetComponentData<PrefabRef>(icon).m_Prefab != warning) continue;
                    Entity lane = m_Entities.GetComponentData<Target>(icon).m_Target;
                    if (!m_Entities.Exists(lane) || !m_Entities.HasComponent<Game.Net.ConnectionLane>(lane) || !m_Entities.HasComponent<Lane>(lane))
                    {
                        if (m_Told.Add(icon)) Mod.Log.Info($"Station {e.Index}: a warning about something else stays, at {m_Entities.GetComponentData<Icon>(icon).m_Location}, about {lane.Index}");
                        continue;
                    }
                    Lane ends = m_Entities.GetComponentData<Lane>(lane);
                    if (!m_Ends.Contains(ends.m_StartNode.GetOwnerIndex()) || !m_Ends.Contains(ends.m_EndNode.GetOwnerIndex()))
                    {
                        if (m_Told.Add(lane)) Mod.Log.Info($"Station {e.Index}: a warning about a way stays, at {m_Entities.GetComponentData<Icon>(icon).m_Location}, lane {lane.Index} from {ends.m_StartNode.GetOwnerIndex()} to {ends.m_EndNode.GetOwnerIndex()}, {m_Entities.GetComponentData<Game.Net.ConnectionLane>(lane).m_Flags}");
                        continue;
                    }
                    if (gone++ == 0) commands = m_Icons.CreateCommandBuffer();
                    commands.Remove(e, warning, lane, m_Entities.GetComponentData<Icon>(icon).m_Flags & IconFlags.SecondaryLocation);
                }
                if (gone > 0 && m_Told.Add(e)) Mod.Log.Info($"Station {e.Index}: {gone} warnings about ways under its entrance to the underground were wrong and are gone");
            }
        }

        /// <summary>The places under the ground of what was added to this station, as far as each is joined to a way.</summary>
        private bool FindEnds(Entity station, Dictionary<Entity, string> annexes)
        {
            m_Ends.Clear();
            DynamicBuffer<InstalledUpgrade> added = m_Entities.GetBuffer<InstalledUpgrade>(station, true);
            for (int i = 0; i < added.Length; i++)
            {
                Entity a = added[i].m_Upgrade;
                if (!m_Entities.Exists(a) || !m_Entities.HasComponent<PrefabRef>(a) || !annexes.ContainsKey(m_Entities.GetComponentData<PrefabRef>(a).m_Prefab) || !m_Entities.HasBuffer<Game.Objects.SubObject>(a)) continue;
                DynamicBuffer<Game.Objects.SubObject> parts = m_Entities.GetBuffer<Game.Objects.SubObject>(a, true);
                for (int k = 0; k < parts.Length; k++)
                {
                    Entity p = parts[k].m_SubObject;
                    if (!m_Entities.HasComponent<Game.Objects.SpawnLocation>(p)) continue;
                    Game.Objects.SpawnLocation at = m_Entities.GetComponentData<Game.Objects.SpawnLocation>(p);
                    if (at.m_GroupIndex != 0 && at.m_ConnectedLane1 != Entity.Null) m_Ends.Add(p.Index);
                }
            }
            return m_Ends.Count > 0;
        }
    }
}
