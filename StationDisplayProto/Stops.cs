using System;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// Platform Switcher (139455) takes every new stop away that is on no track of a building's own (its LooseStopsRemoverSystem), for in a station of the
    /// game such a stop is a left-over. The tracks in our stations are the player's: they belong to no building, so our stations lost all their stops, and
    /// no line could stop there. It marks the stops in Modification3 and removes them in the next frame; in between this takes the mark off ours again.
    /// Stops of others stay as they are, and without that mod this does nothing.
    /// </summary>
    public partial class StopKeepSystem : GameSystemBase
    {
        private const string Mark = "PlatformSwitcher.Components.PS_MarkedForRemoval";

        private DisplaySystem m_Display;
        private EntityQuery m_Marked;
        private ComponentType m_Mark;
        private bool m_Found, m_Told;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            Enabled = false;
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Told = false;
            if (m_Found) { Enabled = true; return; }        // else it is looked for again: a mod may come late
            try
            {
                Type mark = null;
                foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "PlatformSwitcher" && (mark = a.GetType(Mark, false)) != null) break;
                if (mark == null) return;
                m_Mark = new ComponentType(mark, ComponentType.AccessMode.ReadOnly);
                m_Marked = GetEntityQuery(m_Mark, ComponentType.ReadOnly<Game.Routes.TransportStop>(), ComponentType.ReadOnly<Owner>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
                Enabled = m_Found = true;
                Mod.Log.Info("Platform Switcher is there: it is kept from taking the stops of our stations away");
            }
            catch (Exception e) { Enabled = false; Mod.Log.Error(e, "Could not get along with Platform Switcher: stations may lose their stops"); }
        }

        protected override void OnUpdate()
        {
            if (m_Marked.IsEmptyIgnoreFilter) return;
            try
            {
                int kept = 0;
                using NativeArray<Entity> stops = m_Marked.ToEntityArray(Allocator.Temp);
                foreach (Entity stop in stops)
                {
                    if (!m_Display.IsOurs(EntityManager.GetComponentData<Owner>(stop).m_Owner)) continue;
                    EntityManager.RemoveComponent(stop, m_Mark);
                    kept++;
                }
                if (kept > 0 && !m_Told) Mod.Log.Info($"{kept} stops of a station were to be taken away by Platform Switcher and stay (told once)");
                m_Told |= kept > 0;
            }
            catch (Exception e) { Enabled = false; Mod.Log.Error(e, "Could not keep the stops of the stations"); }
        }
    }

    public partial class DisplaySystem
    {
        private readonly HashSet<Entity> m_StopsSeen = new HashSet<Entity>();
        private readonly List<Entity> m_StopsWanted = new List<Entity>();
        private readonly HashSet<Entity> m_StopsLost = new HashSet<Entity>();
        private int m_CheckStops;

        /// <summary>How many stations of this city have no stops although they were made again: something takes them away.</summary>
        internal int WithoutStops()
        {
            m_StopsLost.RemoveWhere(e => !EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e) || CountStops(e) is var n && (n.There > 0 || n.Wanted == 0));
            return m_StopsLost.Count;
        }

        /// <summary>How many stops the station has, and how many its model tells of.</summary>
        private (int There, int Wanted) CountStops(Entity station)
        {
            int there = 0, wanted = 0;
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(station).m_Prefab;
            if (!EntityManager.HasBuffer<Game.Objects.SubObject>(station) || !EntityManager.HasBuffer<Game.Prefabs.SubObject>(prefab)) return (0, 0);
            DynamicBuffer<Game.Prefabs.SubObject> parts = EntityManager.GetBuffer<Game.Prefabs.SubObject>(prefab, true);
            for (int i = 0; i < parts.Length; i++) if (EntityManager.HasComponent<TransportStopData>(parts[i].m_Prefab)) wanted++;
            DynamicBuffer<Game.Objects.SubObject> objects = EntityManager.GetBuffer<Game.Objects.SubObject>(station, true);
            for (int i = 0; i < objects.Length; i++)
                if (EntityManager.HasComponent<Game.Routes.TransportStop>(objects[i].m_SubObject) && !EntityManager.HasComponent<Deleted>(objects[i].m_SubObject)) there++;
            return (there, wanted);
        }

        /// <summary>Stations without any stop, taken away by another mod before version 0.81.3: have the game make what belongs to the building again, once.</summary>
        private void ReturnStops()
        {
            Dictionary<Entity, StationShape> ours = WorkingStations();
            int before = m_StopsWanted.Count;
            using NativeArray<Entity> buildings = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in buildings)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s) || EntityManager.HasComponent<Updated>(e) || !m_StopsSeen.Add(e)) continue;
                (int there, int wanted) = CountStops(e);
                if (there > 0 || wanted == 0) continue;
                Mod.Log.Info($"{s.Name} {e.Index}: none of its {wanted} stops is there; they are made again");
                EntityManager.AddComponent<Updated>(e);
                m_StopsWanted.Add(e);
            }
            if (m_StopsWanted.Count > before) m_CheckStops = 30;
        }

        private void LookAtReturned()
        {
            foreach (Entity e in m_StopsWanted)
            {
                if (!EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e)) continue;
                (int there, int wanted) = CountStops(e);
                if (there > 0) Mod.Log.Info($"Station {e.Index} has {there} of {wanted} stops again");
                else { m_StopsLost.Add(e); Mod.Log.Warn($"Station {e.Index} still has no stops: lines cannot stop there. Another mod may take them away"); }
            }
            m_StopsWanted.Clear();
        }
    }
}
