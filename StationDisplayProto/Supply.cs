using System;
using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Notifications;
using Game.Objects;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using StationStudio;
using Building = Game.Buildings.Building;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Edge = Game.Net.Edge;
using Node = Game.Net.Node;
using SubNet = Game.Net.SubNet;

namespace StationDisplayProto
{
    /// <summary>
    /// Power, water, sewage and the city's vehicles come to a building over one street only: the one within 8.4 m of the middle of the front of
    /// its lot (RoadConnectionSystem). Whether its paths lead to a street makes no difference. That suits a building placed at a street, but not a
    /// station that stands where the track is: it may be reached from the other side only, over a longer path or by a second entrance.
    /// So for a station the game found no street for, this looks for one: first along its own paths and those the player has joined to them,
    /// then near its entrances. It is entered the way the game does it, in the same frame, so that nothing is ever cut off in between.
    /// </summary>
    public partial class SupplySystem : GameSystemBase
    {
        private const float Farthest = 600f, Around = 40f;

        private EntityQuery m_Stations, m_Changed, m_Nets, m_OwnedNets, m_Icons, m_Shops, m_ShopsChanged;
        private DisplaySystem m_Display;
        private Game.Net.SearchSystem m_Search;
        private IconCommandSystem m_IconCommands;
        private int m_Again, m_Report = 600;
        private readonly Dictionary<Entity, string> m_Reported = new Dictionary<Entity, string>();
        private bool m_Failed;
        private readonly Dictionary<Entity, Entity> m_Told = new Dictionary<Entity, Entity>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Search = World.GetOrCreateSystemManaged<Game.Net.SearchSystem>();
            m_IconCommands = World.GetOrCreateSystemManaged<IconCommandSystem>();
            m_Stations = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Changed = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>() },
                Any = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Created>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            m_Shops = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<CommercialProperty>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_ShopsChanged = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<CommercialProperty>(), ComponentType.ReadOnly<PrefabRef>() },
                Any = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Created>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            });
            m_Nets = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>() },
                Any = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Deleted>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Owner>() },
            });
            m_OwnedNets = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Owner>() },
                Any = new[] { ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Deleted>() },
                None = new[] { ComponentType.ReadOnly<Temp>() },
            });
            m_Icons = GetEntityQuery(ComponentType.ReadOnly<TrafficConfigurationData>());
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_Failed = false;
            m_Told.Clear();
            m_Reported.Clear();
            m_Report = 600;
            m_Again = mode.IsGame() ? 60 : 0;
        }

        protected override void OnUpdate()
        {
            if (m_Failed || m_Stations.IsEmptyIgnoreFilter) return;
            bool now = !m_Changed.IsEmptyIgnoreFilter || !m_Nets.IsEmptyIgnoreFilter || !m_OwnedNets.IsEmptyIgnoreFilter && OurNet();
            bool shop = !now && !m_ShopsChanged.IsEmptyIgnoreFilter && OurShop();      // most frames some shop of the city changes
            if (now) m_Display.NetsChanged();
            if (--m_Report <= 0) { m_Report = 600; Report(); }
            if (now || shop) m_Again = 20;                                  // and once more when all of it is in the game's lists
            else if (m_Again == 0 || --m_Again > 0) return;
            try { Look(); }
            catch (Exception e) { Mod.Log.Error(e, "Could not look for the streets of the stations"); m_Failed = true; }
        }

        /// <summary>Writes down whether power and water arrive at each station, and whether its street has any, when that changes.</summary>
        private void Report()
        {
            try
            {
                Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
                if (ours.Count == 0) return;
                using NativeArray<Entity> stations = m_Stations.ToEntityArray(Allocator.Temp);
                foreach (Entity e in stations)
                {
                    if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape shape)) continue;
                    string power = "no meter", water = "no meter";
                    if (EntityManager.HasComponent<ElectricityConsumer>(e))
                    {
                        ElectricityConsumer c = EntityManager.GetComponentData<ElectricityConsumer>(e);
                        power = c.electricityConnected ? "arrives" : c.m_FulfilledConsumption > 0 ? "too little" : "none";
                    }
                    if (EntityManager.HasComponent<WaterConsumer>(e))
                    {
                        WaterConsumer c = EntityManager.GetComponentData<WaterConsumer>(e);
                        water = $"{(c.waterConnected ? "arrives" : "none")}, sewage {(c.sewageConnected ? "leaves" : "stays")}";
                    }
                    Entity road = EntityManager.GetComponentData<Building>(e).m_RoadEdge;
                    string text = $"power {power}, water {water}; {(road == Entity.Null || !EntityManager.Exists(road) ? "no road" : $"road {road.Index}: {OfRoad(road)}")}";
                    if (m_Reported.TryGetValue(e, out string before) && before == text) continue;
                    m_Reported[e] = text;
                    Mod.Log.Info($"{shape.Name}: {text}");
                }
            }
            catch (Exception x) { Mod.Log.Warn(x, "Could not look at the power and water of the stations"); m_Report = int.MaxValue; }
        }

        /// <summary>The same signs by which the game puts out street lamps and warns of a missing pipe.</summary>
        private string OfRoad(Entity road)
        {
            string cable = "without cables", pipe = "without pipes";
            if (EntityManager.HasComponent<ElectricityNodeConnection>(road))
            {
                Entity n = EntityManager.GetComponentData<ElectricityNodeConnection>(road).m_ElectricityNode;
                bool off = false;
                if (EntityManager.HasBuffer<ConnectedFlowEdge>(n))
                    foreach (ConnectedFlowEdge f in EntityManager.GetBuffer<ConnectedFlowEdge>(n, true))
                        off |= EntityManager.HasComponent<ElectricityFlowEdge>(f.m_Edge) && EntityManager.GetComponentData<ElectricityFlowEdge>(f.m_Edge).isDisconnected;
                cable = off ? "cut off from power" : "has power";
            }
            if (EntityManager.HasComponent<WaterPipeNodeConnection>(road))
            {
                Entity n = EntityManager.GetComponentData<WaterPipeNodeConnection>(road).m_WaterPipeNode;
                WaterPipeEdgeFlags all = WaterPipeEdgeFlags.None;
                if (EntityManager.HasBuffer<ConnectedFlowEdge>(n))
                    foreach (ConnectedFlowEdge f in EntityManager.GetBuffer<ConnectedFlowEdge>(n, true))
                        if (EntityManager.HasComponent<WaterPipeEdge>(f.m_Edge)) all |= EntityManager.GetComponentData<WaterPipeEdge>(f.m_Edge).m_Flags;
                pipe = (all & WaterPipeEdgeFlags.WaterDisconnected) != 0 ? "cut off from water" : "has water";
                if ((all & WaterPipeEdgeFlags.SewageDisconnected) != 0) pipe += ", cut off from sewers";
            }
            return cable + ", " + pipe;
        }

        private void Look()
        {
            Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
            if (ours.Count == 0) return;
            using NativeArray<Entity> stations = m_Stations.ToEntityArray(Allocator.Temp);
            foreach (Entity e in stations)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape shape)) continue;
                Building b = EntityManager.GetComponentData<Building>(e);
                if (b.m_RoadEdge != Entity.Null && EntityManager.Exists(b.m_RoadEdge))
                {
                    if (m_Told.TryGetValue(e, out Entity told) && told == b.m_RoadEdge && m_Again == 0) Clear(e);
                    continue;
                }
                if (!Find(e, out Found f) && !FromMate(shape, ours, stations, out f))
                {
                    if (m_Again > 0 || m_Told.TryGetValue(e, out Entity none) && none == Entity.Null) continue;
                    m_Told[e] = Entity.Null;
                    Mod.Log.Info($"{shape.Name}: no power or water, as neither its paths lead to a road nor is there one within {Around:0} m of an entrance");
                    continue;
                }
                Connect(e, b, f.Road, f.At);
                if (m_Told.TryGetValue(e, out Entity last) && last == f.Road) continue;
                m_Told[e] = f.Road;
                Mod.Log.Info($"{shape.Name}: power, water and the city's vehicles come over the road {f.Road.Index} {(f.Joined ? $"its paths lead to, {f.Far:0} m on" : $"{f.Far:0} m from an entrance")}{(f.Serves ? "" : ", which has no power or water")}");
            }
            LookAtShops(stations);
        }

        /// <summary>Nets that came with a building change whenever one is built or its ground moves; only those of stations, and of what was added to them, matter here.</summary>
        private bool OurNet()
        {
            using NativeArray<Owner> owners = m_OwnedNets.ToComponentDataArray<Owner>(Allocator.Temp);
            foreach (Owner o in owners)
            {
                Entity e = o.m_Owner;
                for (int i = 0; i < 5 && EntityManager.Exists(e); i++)
                {
                    if (EntityManager.HasComponent<Game.Buildings.TransportStation>(e)) return true;
                    if (!EntityManager.HasComponent<Owner>(e)) break;
                    e = EntityManager.GetComponentData<Owner>(e).m_Owner;
                }
            }
            return false;
        }

        private bool OurShop()
        {
            Dictionary<Entity, Entity> ours = m_Display.Companions();
            if (ours.Count == 0) return false;
            using NativeArray<PrefabRef> kinds = m_ShopsChanged.ToComponentDataArray<PrefabRef>(Allocator.Temp);
            foreach (PrefabRef p in kinds) if (ours.ContainsKey(p.m_Prefab)) return true;
            return false;
        }

        /// <summary>The stores beside and over the stations: one the game found no street for has that of its station. Its customers come over it, too.</summary>
        private void LookAtShops(NativeArray<Entity> stations)
        {
            Dictionary<Entity, Entity> ours = m_Display.Companions();
            if (ours.Count == 0) return;
            using NativeArray<Entity> shops = m_Shops.ToEntityArray(Allocator.Temp);
            foreach (Entity e in shops)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out Entity kind)) continue;
                Building b = EntityManager.GetComponentData<Building>(e);
                if (b.m_RoadEdge != Entity.Null && EntityManager.Exists(b.m_RoadEdge)) { if (m_Told.TryGetValue(e, out Entity told) && told == b.m_RoadEdge && m_Again == 0) Clear(e); continue; }
                foreach (Entity s in stations)
                {
                    if (EntityManager.GetComponentData<PrefabRef>(s).m_Prefab != kind) continue;
                    Building its = EntityManager.GetComponentData<Building>(s);
                    if (its.m_RoadEdge == Entity.Null || !EntityManager.Exists(its.m_RoadEdge) || !EntityManager.HasBuffer<ConnectedBuilding>(its.m_RoadEdge)) break;
                    Connect(e, b, its.m_RoadEdge, its.m_CurvePosition);
                    if (m_Told.TryGetValue(e, out Entity last) && last == its.m_RoadEdge) break;
                    m_Told[e] = its.m_RoadEdge;
                    Mod.Log.Info($"The store {e.Index} of a station has that one's road {its.m_RoadEdge.Index}");
                    break;
                }
            }
        }

        /// <summary>Joins a building to a street the way the game does.</summary>
        private void Connect(Entity building, Building b, Entity road, float at)
        {
            b.m_RoadEdge = road;
            b.m_CurvePosition = at;
            EntityManager.SetComponentData(building, b);
            EntityManager.GetBuffer<ConnectedBuilding>(road).Add(new ConnectedBuilding(building));
            Entity news = EntityManager.CreateEntity();
            EntityManager.AddComponent<Event>(news);            // the game takes it away at the end of the frame
            EntityManager.AddComponentData(news, new RoadConnectionUpdated { m_Building = building, m_New = road });
            Clear(building);
        }

        /// <summary>The game's sign that a building has no street.</summary>
        private void Clear(Entity station)
        {
            if (!m_Icons.IsEmptyIgnoreFilter) m_IconCommands.CreateCommandBuffer().Remove(station, m_Icons.GetSingleton<TrafficConfigurationData>().m_RoadConnectionNotification);
        }

        // ------------------------------------------------------------ which street

        private struct Found
        {
            public Entity Road;
            public float At, Far;
            public bool Joined, Serves;
            /// <summary>One with power and water before one without, then one the paths lead to, then the nearest.</summary>
            public float Rank => Far + (Joined ? 0f : 1000f) + (Serves ? 0f : 2000f);
        }

        /// <summary>Two stations in one building: a street that comes to one of them serves both.</summary>
        private bool FromMate(StationShape shape, Dictionary<Entity, StationShape> ours, NativeArray<Entity> stations, out Found found)
        {
            found = default;
            foreach (Entity e in stations)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape o) || o == shape) continue;
                if (!(o.Hub != null && shape.Name.EndsWith(o.Hub.Other, StringComparison.Ordinal)) && !(shape.Hub != null && o.Name.EndsWith(shape.Hub.Other, StringComparison.Ordinal))) continue;
                Building b = EntityManager.GetComponentData<Building>(e);
                if (b.m_RoadEdge == Entity.Null || !EntityManager.Exists(b.m_RoadEdge) || !EntityManager.HasBuffer<ConnectedBuilding>(b.m_RoadEdge)) continue;
                found = new Found { Road = b.m_RoadEdge, At = b.m_CurvePosition };
                return true;
            }
            return false;
        }

        private bool Find(Entity station, out Found best)
        {
            best = default;
            if (!EntityManager.HasBuffer<SubNet>(station)) return false;
            var far = new Dictionary<Entity, float>();
            var open = new List<Entity>();
            var entrances = new List<float3>();
            DynamicBuffer<SubNet> own = EntityManager.GetBuffer<SubNet>(station, true);
            for (int i = 0; i < own.Length; i++)
            {
                Entity n = own[i].m_SubNet;
                if (!Real(n) || !EntityManager.HasComponent<Node>(n) || EntityManager.HasComponent<Orphan>(n) || EntityManager.HasComponent<PrefabRef>(n) && EntityManager.HasComponent<TrackData>(EntityManager.GetComponentData<PrefabRef>(n).m_Prefab)) continue;     // no street leads to its tracks
                far[n] = 0f;
                open.Add(n);
                entrances.Add(EntityManager.GetComponentData<Node>(n).m_Position);
            }
            // along the paths, the nearest first
            while (open.Count > 0)
            {
                int k = 0;
                for (int i = 1; i < open.Count; i++) if (far[open[i]] < far[open[k]]) k = i;
                Entity node = open[k];
                open.RemoveAt(k);
                float so = far[node];
                if (so > Farthest || best.Road != Entity.Null && best.Serves) break;
                if (!EntityManager.HasBuffer<ConnectedEdge>(node)) continue;
                float3 at = EntityManager.GetComponentData<Node>(node).m_Position;
                using NativeArray<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true).ToNativeArray(Allocator.Temp);
                foreach (ConnectedEdge c in edges)
                {
                    Entity e = c.m_Edge;
                    if (!Real(e) || !EntityManager.HasComponent<Edge>(e)) continue;
                    if (EntityManager.HasBuffer<ConnectedBuilding>(e)) { Offer(e, at, so, true, ref best); continue; }
                    if (!EntityManager.HasComponent<PathwayData>(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab)) continue;
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    Reach(ends.m_Start);
                    Reach(ends.m_End);
                    if (!EntityManager.HasBuffer<ConnectedNode>(e)) continue;
                    DynamicBuffer<ConnectedNode> between = EntityManager.GetBuffer<ConnectedNode>(e, true);
                    for (int i = 0; i < between.Length; i++) Reach(between[i].m_Node);
                }

                void Reach(Entity n)
                {
                    if (!Real(n) || !EntityManager.HasComponent<Node>(n)) return;
                    float there = so + math.distance(at, EntityManager.GetComponentData<Node>(n).m_Position);
                    if (far.TryGetValue(n, out float before)) { if (there >= before) return; }
                    else open.Add(n);
                    far[n] = there;
                }
            }
            if (best.Road != Entity.Null && best.Serves || entrances.Count == 0) return best.Road != Entity.Null;

            // near the entrances
            var near = new Near { Found = new NativeList<Entity>(64, Allocator.Temp) };
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = m_Search.GetNetSearchTree(true, out JobHandle wait);
            wait.Complete();
            var seen = new HashSet<Entity>();
            foreach (float3 p in entrances)
            {
                near.Found.Clear();
                near.Area = new Bounds2(p.xz - Around, p.xz + Around);
                tree.Iterate(ref near);
                foreach (Entity e in near.Found) seen.Add(e);
            }
            near.Found.Dispose();
            using (NativeArray<Entity> fresh = m_Nets.ToEntityArray(Allocator.Temp)) foreach (Entity e in fresh) seen.Add(e);     // not in the tree yet
            foreach (Entity e in seen)
            {
                if (!Real(e) || !EntityManager.HasComponent<Edge>(e) || !EntityManager.HasComponent<Curve>(e) || !EntityManager.HasBuffer<ConnectedBuilding>(e) || Private(e) || OffTheGround(e)) continue;
                foreach (float3 p in entrances) Offer(e, p, 0f, false, ref best);
            }
            return best.Road != Entity.Null;
        }

        private struct Near : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds2 Area;
            public NativeList<Entity> Found;
            public bool Intersect(QuadTreeBoundsXZ bounds) => MathUtils.Intersect(bounds.m_Bounds.xz, Area);
            public void Iterate(QuadTreeBoundsXZ bounds, Entity e) { if (Intersect(bounds)) Found.Add(in e); }
        }

        private void Offer(Entity road, float3 from, float so, bool joined, ref Found best)
        {
            if (!EntityManager.HasComponent<Curve>(road)) return;
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(road).m_Prefab;
            float d = MathUtils.Distance(EntityManager.GetComponentData<Curve>(road).m_Bezier.xz, from.xz, out float t);
            if (!joined)
            {
                if (EntityManager.HasComponent<NetGeometryData>(prefab)) d = math.max(0f, d - EntityManager.GetComponentData<NetGeometryData>(prefab).m_DefaultWidth / 2f);
                if (d > Around) return;
                so = d;
            }
            var f = new Found { Road = road, At = t, Far = so, Joined = joined, Serves = EntityManager.HasComponent<ElectricityConnectionData>(prefab) && EntityManager.HasComponent<WaterPipeConnectionData>(prefab) };
            if (best.Road == Entity.Null || f.Rank < best.Rank) best = f;
        }

        private bool Real(Entity e) => EntityManager.Exists(e) && EntityManager.HasComponent<PrefabRef>(e) && !EntityManager.HasComponent<Temp>(e) && !EntityManager.HasComponent<Deleted>(e);

        /// <summary>A road inside another building's lot, such as the drive of a car park.</summary>
        private bool Private(Entity road)
        {
            for (int i = 0; i < 8 && EntityManager.HasComponent<Owner>(road); i++)
            {
                road = EntityManager.GetComponentData<Owner>(road).m_Owner;
                if (EntityManager.HasComponent<Building>(road)) return true;
            }
            return false;
        }

        /// <summary>On a bridge or in a tunnel, where the game joins no buildings either.</summary>
        private bool OffTheGround(Entity road)
        {
            if (!EntityManager.HasComponent<Composition>(road)) return false;
            Entity c = EntityManager.GetComponentData<Composition>(road).m_Edge;
            return EntityManager.HasComponent<NetCompositionData>(c) && (EntityManager.GetComponentData<NetCompositionData>(c).m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) != 0;
        }
    }
}
