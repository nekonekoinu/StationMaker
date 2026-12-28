using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Serialization.Entities;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Notifications;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;
using Node = Game.Net.Node;
using SubLane = Game.Net.SubLane;
using SubNet = Game.Net.SubNet;
using Building = Game.Buildings.Building;

namespace StationDisplayProto
{
    /// <summary>
    /// Looks after the entrances of the stations. The game warns of a building without any way in, but not of one entrance among several that
    /// nobody can come to: its path is joined to a street only when that is right before it. So a further entrance (another hall, gates) from which
    /// no street can be reached gets the game's own sign for that. How many people were seen at each entrance goes to the log.
    /// </summary>
    public partial class EntranceSystem : GameSystemBase
    {
        private const int Sample = 20, Check = 180, Report = 3600;      // frames
        private const float Farthest = 600f;

        private sealed class Entrance
        {
            public string Name; public bool Further; public float3 At, Out;     // the two ends of its path
            public Entity Path;                                                  // the piece of net
            public readonly List<Entity> Lanes = new List<Entity>();
            public HashSet<Entity> There = new HashSet<Entity>();
            public int People; public bool? Reached;
        }

        private EntityQuery m_Stations, m_Icons;
        private DisplaySystem m_Display;
        private IconCommandSystem m_IconCommands;
        private readonly Dictionary<Entity, List<Entrance>> m_All = new Dictionary<Entity, List<Entrance>>();
        private readonly Dictionary<Entity, string> m_Told = new Dictionary<Entity, string>();
        /// <summary>Further entrances whose paths are joined to nothing, for DisplaySystem to try the street before them.</summary>
        internal readonly List<(Entity Station, float2 Out, float2 At)> Loose = new List<(Entity, float2, float2)>();
        private Exits m_Streets;                                             // only to look
        private int m_Frame;
        private bool m_Failed;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_IconCommands = World.GetOrCreateSystemManaged<IconCommandSystem>();
            m_Stations = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<SubNet>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Icons = GetEntityQuery(ComponentType.ReadOnly<TrafficConfigurationData>());
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_Failed = false;
            m_All.Clear();
            m_Told.Clear();
            m_Ways.Clear();
            ForgetTrips(false);
            Loose.Clear();
            m_Frame = 0;
        }

        protected override void OnUpdate()
        {
            if (m_Failed || m_Stations.IsEmptyIgnoreFilter) return;
            m_Frame++;
            try
            {
                if (m_Frame % Check == 0) Look();
                if (!Settings.Details) { if (m_Trips.Count > 0) ForgetTrips(true); return; }       // the rest is for the log
                if (m_Frame % Sample == 0) Count();
                if (m_Frame % Report == 600) foreach (KeyValuePair<Entity, List<Entrance>> s in m_All) if (s.Value.Count > 1 && Real(s.Key)) TellWays(s.Key, s.Value);
                if (m_Frame % Report == 0) Tell();
                if (m_Frame % 30 == 0) Answers();
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not look at the entrances of the stations"); m_Failed = true; }
        }

        /// <summary>What was asked for the log must not get into the save.</summary>
        public void BeforeSave() { try { ForgetTrips(true); } catch (Exception e) { Mod.Log.Error(e, "Could not clear away the trips asked for"); } }

        private bool Real(Entity e) => EntityManager.Exists(e) && EntityManager.HasComponent<PrefabRef>(e) && !EntityManager.HasComponent<Temp>(e) && !EntityManager.HasComponent<Deleted>(e);

        private void Look()
        {
            Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
            using NativeArray<Entity> stations = m_Stations.ToEntityArray(Allocator.Temp);
            Loose.Clear();
            var gone = new HashSet<Entity>(m_All.Keys);
            foreach (Entity e in stations)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape shape)) continue;
                gone.Remove(e);
                if (!m_All.TryGetValue(e, out List<Entrance> all)) m_All[e] = all = Entrances(m_Display.Now(e, shape));
                foreach (Entrance o in all) { FindPath(e, o); FindLanes(e, o); Warn(e, o); }
            }
            foreach (Entity e in gone) { m_All.Remove(e); m_Told.Remove(e); m_Ways.Remove(e); }
        }

        /// <summary>This one stands somewhere else now.</summary>
        internal void Forget(Entity station) { m_All.Remove(station); m_Told.Remove(station); m_Ways.Remove(station); }

        private static List<Entrance> Entrances(StationShape shape)
        {
            var ways = new Walkways(shape);
            int own = shape.Back ? 2 : 1;
            var r = new List<Entrance>();
            for (int i = 0; i < ways.Paths.Count; i++)
                r.Add(new Entrance { Name = i == 0 ? "front" : i < own ? "back" : $"further {i - own + 1}", Further = i >= own, At = Working.F(ways.ToMap(ways.Paths[i].A)), Out = Working.F(ways.ToMap(ways.Paths[i].D)) });
            return r;
        }

        private static bool Same(float3 a, float3 b) => math.distance(a.xz, b.xz) < 0.5f;

        private void FindPath(Entity station, Entrance o)
        {
            if (Real(o.Path) && EntityManager.HasComponent<Edge>(o.Path)) return;
            o.Path = Entity.Null;
            DynamicBuffer<SubNet> nets = EntityManager.GetBuffer<SubNet>(station, true);
            for (int i = 0; i < nets.Length; i++)
            {
                Entity n = nets[i].m_SubNet;
                if (!Real(n) || !EntityManager.HasComponent<Edge>(n) || !EntityManager.HasComponent<Curve>(n)) continue;
                Colossal.Mathematics.Bezier4x3 c = EntityManager.GetComponentData<Curve>(n).m_Bezier;
                if (Same(c.a, o.At) && Same(c.d, o.Out) || Same(c.a, o.Out) && Same(c.d, o.At)) { o.Path = n; return; }
            }
        }

        /// <summary>The lanes of its path and the ways from there up to the gates.</summary>
        private void FindLanes(Entity station, Entrance o)
        {
            o.Lanes.Clear();
            if (o.Path == Entity.Null) return;
            Edge ends = EntityManager.GetComponentData<Edge>(o.Path);
            foreach (Entity net in new[] { o.Path, ends.m_Start, ends.m_End, station })
            {
                if (!Real(net) || !EntityManager.HasBuffer<SubLane>(net)) continue;
                DynamicBuffer<SubLane> lanes = EntityManager.GetBuffer<SubLane>(net, true);
                for (int i = 0; i < lanes.Length; i++)
                {
                    Entity lane = lanes[i].m_SubLane;
                    if (!EntityManager.HasComponent<Game.Net.PedestrianLane>(lane) || !EntityManager.HasBuffer<LaneObject>(lane) || !EntityManager.HasComponent<Curve>(lane)) continue;
                    if (net == station)
                    {
                        Colossal.Mathematics.Bezier4x3 c = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
                        if (!Beside(c.a) && !Beside(c.d)) continue;
                        bool Beside(float3 p) => math.distance(p.xz, o.At.xz) < 7f && math.abs(p.y - o.At.y) < 1.6f;
                    }
                    o.Lanes.Add(lane);
                }
            }
        }

        private void Count()
        {
            foreach (List<Entrance> all in m_All.Values)
                foreach (Entrance o in all)
                {
                    var now = new HashSet<Entity>();
                    foreach (Entity lane in o.Lanes)
                    {
                        if (!EntityManager.Exists(lane) || !EntityManager.HasBuffer<LaneObject>(lane)) continue;
                        DynamicBuffer<LaneObject> there = EntityManager.GetBuffer<LaneObject>(lane, true);
                        for (int i = 0; i < there.Length; i++) now.Add(there[i].m_LaneObject);
                    }
                    foreach (Entity p in now) if (!o.There.Contains(p)) o.People++;
                    o.There = now;
                }
        }

        private void Tell()
        {
            foreach (KeyValuePair<Entity, List<Entrance>> s in m_All)
            {
                if (!Real(s.Key)) continue;
                string text = string.Join("; ", s.Value.Select(o => $"{o.Name} at {o.Out.x:0} {o.Out.z:0}: {o.People} people{(o.Path == Entity.Null ? ", its path is missing" : o.Reached == false ? ", leads to no street" : "")}{(o.Lanes.Count == 0 ? ", no lanes" : "")}"));
                if (m_Told.TryGetValue(s.Key, out string before) && before == text) continue;
                m_Told[s.Key] = text;
                Mod.Log.Info($"Entrances of station {s.Key.Index}, seen since the city was loaded: {text}");
            }
        }

        // ------------------------------------------------------------ which lead to a street

        private void Warn(Entity station, Entrance o)
        {
            if (o.Path == Entity.Null) return;
            bool reached = Reaches(o.Path);
            if (o.Reached != reached) { if (o.Further) Mod.Log.Info($"The entrance at {o.Out} {(reached ? "leads to a street" : "leads to no street: it gets the sign for that. Around it: " + (m_Streets ??= new Exits(World)).Around(o.Out, o.Out.xz - o.At.xz))}"); o.Reached = reached; }
            if (!reached && o.Further) Loose.Add((station, o.Out.xz, o.At.xz));
            if (!o.Further || m_Icons.IsEmptyIgnoreFilter) return;
            Entity sign = m_Icons.GetSingleton<TrafficConfigurationData>().m_PedestrianConnectionNotification;
            if (sign == Entity.Null) return;
            Edge ends = EntityManager.GetComponentData<Edge>(o.Path);
            Entity end = Real(ends.m_Start) && Same(EntityManager.GetComponentData<Node>(ends.m_Start).m_Position, o.Out) ? ends.m_Start : ends.m_End;
            if (!Real(end)) return;
            bool shown = Shows(end, sign);
            if (shown == !reached) return;
            if (reached) m_IconCommands.CreateCommandBuffer().Remove(end, sign);
            else m_IconCommands.CreateCommandBuffer().Add(end, sign, EntityManager.GetComponentData<Node>(end).m_Position, IconPriority.Warning);
        }

        private bool Shows(Entity node, Entity sign)
        {
            if (!EntityManager.HasBuffer<IconElement>(node)) return false;
            DynamicBuffer<IconElement> icons = EntityManager.GetBuffer<IconElement>(node, true);
            for (int i = 0; i < icons.Length; i++) if (Real(icons[i].m_Icon) && EntityManager.GetComponentData<PrefabRef>(icons[i].m_Icon).m_Prefab == sign) return true;
            return false;
        }

        /// <summary>Along this path and those the player has joined to it: is there a street?</summary>
        private bool Reaches(Entity path)
        {
            Edge first = EntityManager.GetComponentData<Edge>(path);
            var open = new Queue<(Entity Node, float Far)>();
            var seen = new Dictionary<Entity, float>();       // and how far it is: a shorter way may come later
            void Reach(Entity n, float far)
            {
                if (!(far < Farthest) || !Real(n) || !EntityManager.HasComponent<Node>(n) || !EntityManager.HasBuffer<ConnectedEdge>(n) || seen.TryGetValue(n, out float had) && had <= far + 0.1f) return;
                seen[n] = far;
                open.Enqueue((n, far));
            }
            Reach(first.m_Start, 0f);
            Reach(first.m_End, 0f);
            while (open.Count > 0)
            {
                var (node, far) = open.Dequeue();
                float3 at = EntityManager.GetComponentData<Node>(node).m_Position;
                using NativeArray<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true).ToNativeArray(Allocator.Temp);
                foreach (ConnectedEdge c in edges)
                {
                    Entity e = c.m_Edge;
                    if (!Real(e) || !EntityManager.HasComponent<Edge>(e)) continue;
                    if (EntityManager.HasBuffer<ConnectedBuilding>(e)) return true;
                    if (!EntityManager.HasComponent<PathwayData>(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab)) continue;
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    foreach (Entity n in new[] { ends.m_Start, ends.m_End }) if (Real(n) && EntityManager.HasComponent<Node>(n)) Reach(n, far + math.distance(at, EntityManager.GetComponentData<Node>(n).m_Position));
                    if (!EntityManager.HasBuffer<ConnectedNode>(e)) continue;
                    using NativeArray<ConnectedNode> between = EntityManager.GetBuffer<ConnectedNode>(e, true).ToNativeArray(Allocator.Temp);
                    foreach (ConnectedNode b in between) if (Real(b.m_Node) && EntityManager.HasComponent<Node>(b.m_Node)) Reach(b.m_Node, far + math.distance(at, EntityManager.GetComponentData<Node>(b.m_Node).m_Position));
                }
            }
            return false;
        }
    }
}
