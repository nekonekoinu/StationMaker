using System.Collections.Generic;
using Game.Objects;
using Game.Prefabs;
using Unity.Entities;
using GeometryFlags = Game.Objects.GeometryFlags;

namespace StationDisplayProto
{
    /// <summary>
    /// Which prefabs count for the game only as the small box they were given (their CollisionVolumeData) right now, and not as all of their model. Several parts of the mod want that, each
    /// for its own reason and time. It holds for as long as any of them does: when each set and took away the game's mark by itself, one took away what the other still needed.
    /// </summary>
    public sealed class SmallSizes
    {
        private static readonly HashSet<Entity> s_None = new HashSet<Entity>();
        private readonly EntityManager m_Entities;
        private readonly Dictionary<object, HashSet<Entity>> m_Wanted = new Dictionary<object, HashSet<Entity>>();
        private HashSet<Entity> m_Now = new HashSet<Entity>();

        public SmallSizes(World world) { m_Entities = world.EntityManager; }

        /// <summary>From now on "who" wants it for these and no others; null = for none. The set is not to be changed afterwards.</summary>
        public void Want(object who, HashSet<Entity> prefabs)
        {
            prefabs = prefabs ?? s_None;
            if (!m_Wanted.TryGetValue(who, out HashSet<Entity> before)) before = s_None;
            if (ReferenceEquals(before, prefabs) || before.SetEquals(prefabs)) return;
            m_Wanted[who] = prefabs;
            var now = new HashSet<Entity>();
            foreach (HashSet<Entity> of in m_Wanted.Values) now.UnionWith(of);
            HashSet<Entity> last = m_Now;
            m_Now = now;
            foreach (Entity e in last) if (!now.Contains(e)) Mark(e, false);
            foreach (Entity e in now) if (!last.Contains(e)) Mark(e, true);
        }

        /// <summary>Is there anything "who" wants it for?</summary>
        public bool Wants(object who) => m_Wanted.TryGetValue(who, out HashSet<Entity> of) && of.Count > 0;

        private void Mark(Entity prefab, bool small)
        {
            if (!m_Entities.Exists(prefab) || !m_Entities.HasComponent<CollisionVolumeData>(prefab) || !m_Entities.HasComponent<ObjectGeometryData>(prefab)) return;
            ObjectGeometryData g = m_Entities.GetComponentData<ObjectGeometryData>(prefab);
            if (small) g.m_Flags |= GeometryFlags.HasCollisionVolume; else g.m_Flags &= ~GeometryFlags.HasCollisionVolume;
            m_Entities.SetComponentData(prefab, g);
        }
    }
}
