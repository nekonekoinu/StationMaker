using System;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.Tools;
using Game.UI;
using StationStudio;
using Unity.Collections;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// The game calls a stop inside a station by the kind of the building ("Station"), never by the name the player gave the building, and so do lists of
    /// lines. So the stops of a station get its name. A stop the player has named otherwise keeps that name: only stops without a name, or with the
    /// one the station had until now, follow. Runs after the modification phases: by then what goes in this frame is marked as deleted, and the
    /// game writes names down at the beginning of the next one (EndFrameBarrier).
    /// </summary>
    public partial class StopNameSystem : GameSystemBase
    {
        private DisplaySystem m_Display;
        private NameSystem m_Names;
        private EntityQuery m_Stations;
        private int m_Frames;
        private readonly Dictionary<Entity, string> m_Had = new Dictionary<Entity, string>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Names = World.GetOrCreateSystemManaged<NameSystem>();
            m_Stations = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<Game.Objects.SubObject>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            RequireForUpdate(m_Stations);
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Had.Clear();
            m_Frames = 0;
        }

        protected override void OnUpdate()
        {
            if (++m_Frames < 20) return;
            m_Frames = 0;
            try { Look(); }
            catch (Exception e) { Enabled = false; Mod.Log.Error(e, "Could not name the stops of the stations"); }
        }

        private void Look()
        {
            Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
            if (ours.Count == 0) return;
            using NativeArray<Entity> stations = m_Stations.ToEntityArray(Allocator.Temp);
            foreach (Entity station in stations)
            {
                if (!ours.ContainsKey(EntityManager.GetComponentData<PrefabRef>(station).m_Prefab)) continue;
                string name = m_Names.TryGetCustomName(station, out string given) ? given : null;
                if (!m_Had.TryGetValue(station, out string had)) had = name;
                int named = 0;
                DynamicBuffer<Game.Objects.SubObject> parts = EntityManager.GetBuffer<Game.Objects.SubObject>(station, true);
                for (int i = 0; i < parts.Length; i++)
                {
                    Entity stop = parts[i].m_SubObject;
                    if (!EntityManager.HasComponent<Game.Routes.TransportStop>(stop) || EntityManager.HasComponent<Deleted>(stop)) continue;
                    string now = m_Names.TryGetCustomName(stop, out string own) ? own : null;
                    if (now == name || (now != null && now != had)) continue;
                    m_Names.SetCustomName(stop, name);
                    named++;
                }
                m_Had[station] = name;
                if (named > 0) Mod.Log.Info($"Station {station.Index}: {named} stops {(name == null ? "have no name of their own any more" : "are called like the station")}");
            }
        }
    }
}
