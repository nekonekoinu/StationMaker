using System.Collections.Generic;
using Game.Buildings;
using Game.Common;
using Game.Companies;
using Game.Prefabs;
using StationStudio;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// What makes a station a workplace and a customer like the game's own: staff, upkeep, electricity, water, garbage and noise.
    /// The numbers are those of the game's train station (TrainStation01) for two tracks; each further track with a platform adds
    /// half of what the game's "Extra Platforms" upgrade does.
    /// </summary>
    public static class Services
    {
        public static void Equip(BuildingPrefab b, ServicePrefab transportation, int served, bool wheels = false)
        {
            int more = System.Math.Max(0, served - 2);
            b.AddComponent<ServiceObject>().m_Service = transportation;
            b.AddComponent<CityServiceBuilding>().m_Upkeeps = System.Array.Empty<ServiceUpkeepItem>();
            Workplace w = b.AddComponent<Workplace>();
            w.m_Workplaces = 20 + more + (wheels ? 4 : 0);        // what the game's "Taxi Stop" upgrade of a station adds
            w.m_Complexity = WorkplaceComplexity.Simple;
            w.m_EveningShiftProbability = 0.25f;
            w.m_NightShiftProbability = 0.125f;
            ServiceConsumption c = b.AddComponent<ServiceConsumption>();
            c.m_Upkeep = 18500 + 1750 * more + (wheels ? 3500 : 0);
            c.m_ElectricityConsumption = 5000 + 800 * more + (wheels ? 500 : 0);
            c.m_WaterConsumption = 1000;
            c.m_GarbageAccumulation = 100;
            b.AddComponent<Pollution>().m_NoisePollution = 15000 + 3750 * more + (wheels ? 2500 : 0);
        }

        /// <summary>
        /// For what is added to a station. The service it belongs to is the station's; the numbers are about those of the game's "Taxi Stop",
        /// with a bus stop, and of its "Subway Interface".
        /// </summary>
        public static void Equip(BuildingPrefab b, bool subway)
        {
            Workplace w = b.AddComponent<Workplace>();
            w.m_Workplaces = 4;
            w.m_Complexity = WorkplaceComplexity.Simple;
            w.m_EveningShiftProbability = 0.25f;
            w.m_NightShiftProbability = 0.125f;
            ServiceConsumption c = b.AddComponent<ServiceConsumption>();
            c.m_Upkeep = subway ? 15000 : 5000;
            c.m_ElectricityConsumption = subway ? 4000 : 800;
            c.m_WaterConsumption = subway ? 1000 : 0;
            c.m_GarbageAccumulation = 1;
            b.AddComponent<Pollution>().m_NoisePollution = subway ? 5000 : 2500;
            Game.Prefabs.ServiceUpgrade u = b.AddComponent<Game.Prefabs.ServiceUpgrade>();
            u.m_Buildings = System.Array.Empty<BuildingPrefab>();       // stations are made while the game runs; Upgrades.Join tells them
            u.m_UpgradeCost = subway ? 200000u : 25000u;
            u.m_XPReward = subway ? 100 : 50;
            u.m_MaxPlacementDistance = Upgrades.Reach;
        }

        /// <summary>
        /// A station placed by 0.7.1 or older was saved without these. Gives it what the game gives a new one; the game's own systems
        /// do the rest (staff, connection to the cables and pipes under the street). Returns true when something was missing.
        /// </summary>
        public static bool Complete(EntityManager entities, Entity building, PrefabBase prefab, int grace)
        {
            if (entities.HasComponent<Destroyed>(building)) return false;
            var wanted = new HashSet<ComponentType>();
            foreach (ComponentBase c in prefab.components)
                if (c is Workplace || c is ServiceConsumption || c is CityServiceBuilding || c is Pollution || c is Game.Prefabs.TransportStation) c.GetArchetypeComponents(wanted);
            wanted.Add(ComponentType.ReadWrite<CrimeProducer>());
            wanted.Add(ComponentType.ReadWrite<MailProducer>());
            bool added = false, staff = !entities.HasComponent<WorkProvider>(building);
            foreach (ComponentType t in wanted) if (!entities.HasComponent(building, t)) { entities.AddComponent(building, t); added = true; }
            if (staff && prefab.TryGet(out Workplace w)) entities.SetComponentData(building, new WorkProvider { m_MaxWorkers = w.m_Workplaces, m_EfficiencyCooldown = (short)-grace });
            return added;
        }
    }
}
