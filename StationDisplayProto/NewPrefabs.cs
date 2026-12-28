using System;
using Game.Common;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// Has the game set up prefabs at once that were made in the middle of a frame.
    /// The game does that for all that are marked as new, and the marks stay until the end of the frame. Done twice in a frame, a net gets all its parts a second
    /// time after the first: four tracks laid as one were eight then, with the net's middle at a quarter of its width (seen in 0.66.1 and 0.69.0, when the
    /// stations of a city were set up right after its tracks). So the marks go as soon as the game has seen them.
    /// The same goes for what others have made: when a city is loaded, all prefabs of the game and of other mods that are new in that frame have had their turn.
    /// Set up a second time, a prefab gets its areas twice but the corners of them only once, and the game's check of the areas (AreaInitializeSystem) then writes
    /// past the end of the corners, over the memory of other prefabs (up to 0.81.4; the game crashed on 2026-12-27). So their marks are put aside
    /// (OthersAside) before this mod adds anything, and given back afterwards: the rest of the frame finds them as it would without this mod.
    /// </summary>
    internal static class NewPrefabs
    {
        /// <summary>From here to the end of "using", only what is added in between is new. To be called before anything is added.</summary>
        public static Aside OthersAside(EntityManager entities) => new Aside(entities);

        internal sealed class Aside : IDisposable
        {
            private readonly EntityManager m_Entities;
            private NativeArray<Entity> m_Created, m_Updated;
            private readonly int m_Areas, m_Twice;

            public Aside(EntityManager entities)
            {
                m_Entities = entities;
                m_Created = Take<Created>();
                m_Updated = Take<Updated>();        // the check of the areas goes by this one
                foreach (Entity e in m_Created)
                {
                    int areas = Areas(e);
                    m_Areas += areas;
                    if (areas > 0 && !IsDone(entities, e)) m_Twice++;
                }
            }

            private NativeArray<Entity> Take<T>() where T : unmanaged, IComponentData
            {
                using EntityQuery marked = m_Entities.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new[] { ComponentType.ReadOnly<T>(), ComponentType.ReadOnly<PrefabData>() },
                    Options = EntityQueryOptions.IgnoreComponentEnabledState,       // the game switches PrefabData off for some, but sets them up all the same
                });
                NativeArray<Entity> all = marked.ToEntityArray(Allocator.Persistent);
                m_Entities.RemoveComponent<T>(marked);
                return all;
            }

            private int Areas(Entity e) => m_Entities.Exists(e) && m_Entities.HasBuffer<SubArea>(e) ? m_Entities.GetBuffer<SubArea>(e, true).Length : 0;

            public void Dispose()
            {
                if (!m_Created.IsCreated) return;
                try
                {
                    int areas = 0;
                    foreach (Entity e in m_Created) areas += Areas(e);
                    if (areas != m_Areas) Mod.Log.Error($"New prefabs of others have {areas} areas instead of {m_Areas} after those of this mod were set up");
                    else if (m_Created.Length > 0) Mod.Log.Info($"{m_Created.Length} new prefabs of others were left alone, {m_Twice} of them with areas and no model");
                }
                finally
                {
                    try { GiveBack<Created>(m_Created); }
                    finally
                    {
                        try { GiveBack<Updated>(m_Updated); }
                        finally { m_Created.Dispose(); m_Updated.Dispose(); }
                    }
                }
            }

            private void GiveBack<T>(NativeArray<Entity> to) where T : unmanaged, IComponentData
            {
                using var there = new NativeList<Entity>(to.Length, Allocator.Temp);
                foreach (Entity e in to) if (m_Entities.Exists(e) && !m_Entities.HasComponent<T>(e)) there.Add(e);
                if (there.Length > 0) m_Entities.AddComponent<T>(there.AsArray());
            }
        }

        /// <summary>Within OthersAside.</summary>
        public static void SetUp(EntityManager entities, PrefabSystem prefabs)
        {
            using EntityQuery marked = entities.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<PrefabData>() },
                Any = new[] { ComponentType.ReadOnly<NetData>(), ComponentType.ReadOnly<NetSectionData>(), ComponentType.ReadOnly<NetPieceData>(), ComponentType.ReadOnly<NetLaneData>(), ComponentType.ReadOnly<ObjectData>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
                Options = EntityQueryOptions.IgnoreComponentEnabledState,
            });
            Unmark(entities, marked, true);     // those that had their turn earlier in this frame
            prefabs.Update();
            Unmark(entities, marked, false);
        }

        private static void Unmark(EntityManager entities, EntityQuery marked, bool onlyDone)
        {
            if (marked.IsEmptyIgnoreFilter) return;
            using NativeArray<Entity> all = marked.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (!onlyDone || IsDone(entities, e)) entities.RemoveComponent<Created>(e);
        }

        /// <summary>One that has its parts already. The game fills these lists nowhere else.</summary>
        private static bool IsDone(EntityManager entities, Entity e) => Has<NetGeometrySection>(entities, e) || Has<NetSectionPiece>(entities, e) || Has<NetSubSection>(entities, e)
            || Has<NetPieceLane>(entities, e) || Has<NetPieceArea>(entities, e) || Has<SubMesh>(entities, e);

        private static bool Has<T>(EntityManager entities, Entity e) where T : unmanaged, IBufferElementData => entities.HasBuffer<T>(e) && entities.GetBuffer<T>(e, true).Length > 0;

        /// <summary>The game knows a net of this mod by exactly the parts it was made of. "found": how many it has for the net itself.</summary>
        public static bool IsWhole(EntityManager entities, PrefabSystem prefabs, NetGeometryPrefab net, out int found)
        {
            found = 0;
            if (!prefabs.TryGetEntity(net, out Entity e) || !entities.HasBuffer<NetGeometrySection>(e)) return false;
            found = entities.GetBuffer<NetGeometrySection>(e, true).Length;
            if (found != net.m_Sections.Length) return false;
            foreach (NetSectionInfo s in net.m_Sections)
                if (s.m_Section is NetSectionPrefab part && part.name.StartsWith("StationDisplay ", StringComparison.Ordinal)
                    && !(prefabs.TryGetEntity(part, out Entity p) && entities.HasBuffer<NetSectionPiece>(p) && entities.GetBuffer<NetSectionPiece>(p, true).Length == part.m_Pieces.Length)) return false;
            return true;
        }
    }
}
