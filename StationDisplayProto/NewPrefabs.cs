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
    /// </summary>
    internal static class NewPrefabs
    {
        public static void SetUp(EntityManager entities, PrefabSystem prefabs)
        {
            using EntityQuery marked = entities.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<PrefabData>() },
                Any = new[] { ComponentType.ReadOnly<NetData>(), ComponentType.ReadOnly<NetSectionData>(), ComponentType.ReadOnly<NetPieceData>(), ComponentType.ReadOnly<NetLaneData>(), ComponentType.ReadOnly<ObjectData>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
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
