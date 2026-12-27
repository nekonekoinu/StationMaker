using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Node = Game.Net.Node;

namespace StationDisplayProto
{
    /// <summary>
    /// Where the pavement of a street lies on the small square before an entrance, the game takes the lanes of that street which end there for ways
    /// into the square: their ends are moved from the pavement to the square. That cuts the short lane from the pavement to the entrance's own path
    /// (nobody can come to the entrance any more, although everything looks joined), and the pavement itself when a piece of it ends there. The
    /// path of the entrance is all that is needed, so such lanes get their own ends back. This runs after LaneConnectionSystem has
    /// decided and before LanesModifiedSystem tells the pathfinder.
    /// </summary>
    public partial class PavementSystem : GameSystemBase
    {
        private const float Near = 12f;

        private EntityQuery m_Changed, m_All;
        private DisplaySystem m_Display;
        private int m_Loaded;
        private bool m_Failed;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            ComponentType[] all = { ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Game.Net.PedestrianLane>(), ComponentType.ReadOnly<LaneConnection>(), ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Curve>() };
            ComponentType[] none = { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() };
            m_Changed = GetEntityQuery(new EntityQueryDesc { All = all, None = none, Any = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<PathfindUpdated>() } });
            m_All = GetEntityQuery(new EntityQueryDesc { All = all, None = none });
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_Failed = false;
            m_Loaded = mode == GameMode.Game ? 30 : 0;      // stations of an older version have these lanes in the saved city
        }

        protected override void OnUpdate()
        {
            if (m_Failed) return;
            bool whole = m_Loaded > 0 && --m_Loaded == 0;
            if (!whole && m_Changed.IsEmptyIgnoreFilter) return;
            try { Look(whole ? m_All : m_Changed); }
            catch (Exception e) { Mod.Log.Error(e, "Could not look at the pavements before the entrances of stations"); m_Failed = true; }
        }

        private void Look(EntityQuery query)
        {
            Dictionary<Entity, StationShape> ours = null;
            var wrong = new List<(Entity Lane, Entity Street, Entity Station)>();
            using (NativeArray<Entity> lanes = query.ToEntityArray(Allocator.Temp))
                foreach (Entity lane in lanes)
                {
                    Entity street = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                    if (!EntityManager.Exists(street) || !EntityManager.HasComponent<PrefabRef>(street) || !EntityManager.HasComponent<RoadData>(EntityManager.GetComponentData<PrefabRef>(street).m_Prefab)) continue;
                    LaneConnection c = EntityManager.GetComponentData<LaneConnection>(lane);
                    ours ??= m_Display.WorkingStations();
                    Entity station = StationOf(c.m_StartLane, ours);
                    if (station == Entity.Null) station = StationOf(c.m_EndLane, ours);
                    if (station != Entity.Null && Joined(street, station, ours, EntityManager.GetComponentData<Curve>(lane).m_Bezier)) wrong.Add((lane, street, station));
                }
            foreach (var (lane, _, _) in wrong)
            {
                EntityManager.RemoveComponent<LaneConnection>(lane);
                if (!EntityManager.HasComponent<Updated>(lane) && !EntityManager.HasComponent<PathfindUpdated>(lane)) EntityManager.AddComponent<PathfindUpdated>(lane);
            }
            var told = new HashSet<(Entity, Entity)>();
            foreach (var (_, street, station) in wrong)
                if (told.Add((street, station))) Mod.Log.Info($"The pavement of street {street.Index} lies on a square of station {station.Index}: {wrong.FindAll(w => w.Street == street && w.Station == station).Count} of its lanes were cut off by that and are joined again");
        }

        /// <summary>The station of ours (or the building added to one) on whose square this lane is.</summary>
        private Entity StationOf(Entity lane, Dictionary<Entity, StationShape> ours)
        {
            if (lane == Entity.Null || !EntityManager.Exists(lane)) return Entity.Null;
            for (int i = 0; i < 6 && EntityManager.HasComponent<Owner>(lane); i++)
            {
                lane = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                if (!EntityManager.Exists(lane)) return Entity.Null;
                if (EntityManager.HasComponent<PrefabRef>(lane) && ours.ContainsKey(EntityManager.GetComponentData<PrefabRef>(lane).m_Prefab)) return lane;
            }
            return Entity.Null;
        }

        /// <summary>Has the game joined a path of this station to the street (an edge, or a node between some), right at this lane? If not, the square is the only way in and stays one.</summary>
        private bool Joined(Entity street, Entity station, Dictionary<Entity, StationShape> ours, Bezier4x3 lane)
        {
            if (EntityManager.HasBuffer<ConnectedNode>(street))
            {
                DynamicBuffer<ConnectedNode> nodes = EntityManager.GetBuffer<ConnectedNode>(street, true);
                for (int i = 0; i < nodes.Length; i++) if (EntityManager.Exists(nodes[i].m_Node) && EntityManager.HasComponent<Node>(nodes[i].m_Node) && MathUtils.Distance(lane.xz, EntityManager.GetComponentData<Node>(nodes[i].m_Node).m_Position.xz, out _) < Near && StationOf(nodes[i].m_Node, ours) == station) return true;
                return false;
            }
            if (!EntityManager.HasBuffer<ConnectedEdge>(street)) return false;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(street, true);
            for (int i = 0; i < edges.Length; i++) if (EntityManager.Exists(edges[i].m_Edge) && EntityManager.HasBuffer<ConnectedNode>(edges[i].m_Edge) && Joined(edges[i].m_Edge, station, ours, lane)) return true;
            return false;
        }
    }
}
