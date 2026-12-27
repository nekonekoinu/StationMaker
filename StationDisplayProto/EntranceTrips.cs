using System.Collections.Generic;
using System.Linq;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using SubLane = Game.Net.SubLane;

namespace StationDisplayProto
{
    /// <summary>
    /// For the log: asks the game's own pathfinder how somebody would walk to the trains, from the buildings around a station and from the street
    /// before each entrance, and tells by which entrance. The entities for that live for a moment only, and go before the game saves.
    /// </summary>
    public partial class EntranceSystem
    {
        private const int Homes = 20, Lines = 2, Patience = 1800;

        private sealed class Trip { public Entity Asked, Station; public int Stop, From; /* an entrance, or -1: a building */ public float Far; public float3 Place; }

        private readonly List<Trip> m_Trips = new List<Trip>();
        private readonly Dictionary<Entity, List<string>> m_StopNames = new Dictionary<Entity, List<string>>();
        private uint m_Asked;     // frame of the simulation: nothing is answered while the game is paused
        private EntityQuery m_Homes;

        /// <summary>"streets": for each entrance the street its path is joined to; "stops": those of lines, and what people have to reach there.</summary>
        private void Ask(Entity station, List<Entity> streets, List<(Entity Waypoint, string Name)> stops)
        {
            if (stops.Count == 0 || m_Trips.Exists(t => t.Station == station)) return;
            if (stops.Count > Lines) stops = stops.OrderByDescending(s => s.Name.Contains(" waiting") ? 1 : 0).Take(Lines).ToList();
            if (m_Homes == default) m_Homes = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Objects.Transform>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Owner>(), ComponentType.Exclude<Game.Buildings.TransportStation>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            float3 at = EntityManager.GetComponentData<Game.Objects.Transform>(station).m_Position;
            var near = new List<(float Far, Entity E, float3 P)>();
            using (NativeArray<Entity> all = m_Homes.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (EntityManager.GetComponentData<Building>(e).m_RoadEdge == Entity.Null) continue;
                    float3 p = EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position;
                    float far = math.distance(p.xz, at.xz);
                    if (near.Count < Homes || far < near[near.Count - 1].Far)
                    {
                        int i = near.FindIndex(n => n.Far > far);
                        near.Insert(i < 0 ? near.Count : i, (far, e, p));
                        if (near.Count > Homes) near.RemoveAt(Homes);
                    }
                }
            NativeQueue<SetupQueueItem> queue = World.GetOrCreateSystemManaged<PathfindSetupSystem>().GetQueue(this, 64);
            void Go(Entity from, Entity to, Trip t)
            {
                t.Station = station;
                t.Asked = EntityManager.CreateEntity(typeof(PathInformation), typeof(PathElement));
                EntityManager.SetComponentData(t.Asked, new PathInformation { m_State = PathFlags.Pending });
                var how = new PathfindParameters { m_MaxSpeed = 277.77777f, m_WalkSpeed = 1.6666667f, m_Weights = new PathfindWeights(1f, 1f, 1f, 1f), m_Methods = PathMethod.Pedestrian, m_MaxCost = CitizenBehaviorSystem.kMaxPathfindCost, m_Authorization1 = from };
                queue.Enqueue(new SetupQueueItem(t.Asked, how, new SetupQueueTarget { m_Type = SetupTargetType.CurrentLocation, m_Methods = PathMethod.Pedestrian, m_Entity = from }, new SetupQueueTarget { m_Type = SetupTargetType.CurrentLocation, m_Methods = PathMethod.Pedestrian, m_Entity = to }));
                m_Trips.Add(t);
            }
            for (int s = 0; s < stops.Count; s++)
            {
                for (int i = 0; i < streets.Count; i++) if (streets[i] != Entity.Null) Go(streets[i], stops[s].Waypoint, new Trip { Stop = s, From = i });
                foreach (var (far, e, p) in near) Go(e, stops[s].Waypoint, new Trip { Stop = s, From = -1, Far = far, Place = p });
            }
            m_StopNames[station] = stops.ConvertAll(s => s.Name);
            m_Asked = World.GetOrCreateSystemManaged<SimulationSystem>().frameIndex;
        }

        private void ForgetTrips(bool exist)
        {
            if (exist) foreach (Trip t in m_Trips) if (EntityManager.Exists(t.Asked)) EntityManager.DestroyEntity(t.Asked);
            m_Trips.Clear();
        }

        private void Answers()
        {
            if (m_Trips.Count == 0) return;
            bool late = World.GetOrCreateSystemManaged<SimulationSystem>().frameIndex - m_Asked > Patience;
            foreach (IGrouping<Entity, Trip> g in m_Trips.GroupBy(t => t.Station).ToList())
            {
                bool Waits(Trip t) => EntityManager.Exists(t.Asked) && (EntityManager.GetComponentData<PathInformation>(t.Asked).m_State & PathFlags.Pending) != 0;
                if (!late && g.Any(Waits)) continue;
                if (Real(g.Key) && m_All.TryGetValue(g.Key, out List<Entrance> all))
                {
                    List<HashSet<Entity>> gates = all.ConvertAll(o =>
                    {
                        var r = new HashSet<Entity>();
                        if (Real(o.Path) && EntityManager.HasBuffer<SubLane>(o.Path)) foreach (SubLane l in EntityManager.GetBuffer<SubLane>(o.Path, true)) r.Add(l.m_SubLane);
                        return r;
                    });
                    string By(Trip t, out float walk)
                    {
                        walk = 0f;
                        if (!EntityManager.Exists(t.Asked) || Waits(t)) return "no answer";
                        walk = EntityManager.GetComponentData<PathInformation>(t.Asked).m_Distance;
                        DynamicBuffer<PathElement> way = EntityManager.GetBuffer<PathElement>(t.Asked, true);
                        if (way.Length == 0) return "no way";
                        string by = "another way";
                        for (int i = 0; i < way.Length; i++) { int k = gates.FindIndex(q => q.Contains(way[i].m_Target)); if (k >= 0) by = all[k].Name; }
                        return by;
                    }
                    var text = new List<string>();
                    foreach (IGrouping<int, Trip> s in g.GroupBy(t => t.Stop))
                    {
                        var homes = s.Where(t => t.From < 0).Select(t => (Trip: t, By: By(t, out float walk), Walk: walk)).ToList();
                        string from = string.Join(", ", s.Where(t => t.From >= 0).Select(t => { string by = By(t, out float walk); return $"before {all[t.From].Name}: by {by} {walk:0} m"; }));
                        string counts = string.Join(", ", homes.GroupBy(h => h.By).OrderByDescending(h => h.Count()).Select(h => $"{h.Count()} by {h.Key} ({h.Min(q => q.Walk):0} to {h.Max(q => q.Walk):0} m on foot, the nearest at {h.First().Trip.Place.x:0} {h.First().Trip.Place.z:0})"));
                        text.Add($"\n  to {m_StopNames[g.Key][s.Key]}: from the street {(from == "" ? "nobody can come" : from)}; from the {homes.Count} nearest buildings{(homes.Count > 0 ? $" ({homes.Min(h => h.Trip.Far):0} to {homes.Max(h => h.Trip.Far):0} m away)" : "")}: {counts}");
                    }
                    Mod.Log.Info($"Trips on foot to station {g.Key.Index}, by the game's pathfinder:{string.Concat(text)}");
                }
                foreach (Trip t in g) { if (EntityManager.Exists(t.Asked)) EntityManager.DestroyEntity(t.Asked); m_Trips.Remove(t); }
            }
        }
    }
}
