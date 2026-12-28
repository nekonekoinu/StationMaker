using System;
using System.Collections.Generic;
using System.Linq;
using Game.Areas;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Routes;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;
using Node = Game.Net.Node;
using SubLane = Game.Net.SubLane;

namespace StationDisplayProto
{
    /// <summary>
    /// For the log: how far it is on foot from each entrance to each stop of the station, along the lanes as the game has joined them, and whether
    /// the path of the entrance is joined to a pavement. An entrance nobody uses is either cut off somewhere or simply a detour; this tells which.
    /// </summary>
    public partial class EntranceSystem
    {
        private readonly Dictionary<Entity, string> m_Ways = new Dictionary<Entity, string>();

        private sealed class Walks
        {
            private readonly Dictionary<PathNode, List<(PathNode To, float Far, Entity Lane)>> m_Next = new Dictionary<PathNode, List<(PathNode, float, Entity)>>();
            public readonly HashSet<Entity> Lanes = new HashSet<Entity>();

            private void One(PathNode a, PathNode b, float far, Entity lane)
            {
                if (!m_Next.TryGetValue(a, out var l)) m_Next[a] = l = new List<(PathNode, float, Entity)>();
                l.Add((b, far, lane));
            }

            public void Join(PathNode a, PathNode b, float far, Entity lane) { a = a.StripCurvePos(); b = b.StripCurvePos(); One(a, b, far, lane); One(b, a, far, lane); }

            /// <summary>The shortest ways from here; "not": lanes that may not be used.</summary>
            public Dictionary<PathNode, float> From(IEnumerable<PathNode> begin, HashSet<Entity> not)
            {
                var r = new Dictionary<PathNode, float>();
                var open = new SortedSet<(float Far, int Turn)>();
                var nodes = new List<PathNode>();
                void Reach(PathNode n, float far) { if (r.TryGetValue(n, out float old) && old <= far) return; r[n] = far; nodes.Add(n); open.Add((far, nodes.Count - 1)); }
                foreach (PathNode n in begin) Reach(n.StripCurvePos(), 0f);
                while (open.Count > 0)
                {
                    var first = open.Min;
                    open.Remove(first);
                    PathNode n = nodes[first.Turn];
                    if (r[n] < first.Far || !m_Next.TryGetValue(n, out var next)) continue;
                    foreach (var (to, far, lane) in next) if (not == null || !not.Contains(lane)) Reach(to, first.Far + far);
                }
                return r;
            }
        }

        private void AddLanes(Walks w, Entity owner, HashSet<Entity> into)
        {
            if (!Real(owner) || !EntityManager.HasBuffer<SubLane>(owner)) return;
            using NativeArray<SubLane> lanes = EntityManager.GetBuffer<SubLane>(owner, true).ToNativeArray(Allocator.Temp);
            foreach (SubLane s in lanes)
            {
                Entity e = s.m_SubLane;
                if (!EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e) || !EntityManager.HasComponent<Lane>(e) || !EntityManager.HasComponent<Curve>(e)) continue;
                bool area = EntityManager.HasComponent<ConnectionLane>(e) && (EntityManager.GetComponentData<ConnectionLane>(e).m_Flags & ConnectionLaneFlags.Pedestrian) != 0;
                if (!area && !EntityManager.HasComponent<PedestrianLane>(e)) continue;
                float half = EntityManager.GetComponentData<Curve>(e).m_Length / 2f;
                if (!(half >= 0f) || float.IsInfinity(half)) continue;      // the search below would never end
                into?.Add(e);
                if (!w.Lanes.Add(e)) continue;
                Lane l = EntityManager.GetComponentData<Lane>(e);
                if (EntityManager.HasComponent<LaneConnection>(e))
                {
                    // as LanesModifiedSystem does it: an end in an area is there and no more where it was
                    LaneConnection c = EntityManager.GetComponentData<LaneConnection>(e);
                    if (EntityManager.Exists(c.m_StartLane) && EntityManager.HasComponent<Lane>(c.m_StartLane)) l.m_StartNode = EntityManager.GetComponentData<Lane>(c.m_StartLane).m_MiddleNode;
                    if (EntityManager.Exists(c.m_EndLane) && EntityManager.HasComponent<Lane>(c.m_EndLane)) l.m_EndNode = EntityManager.GetComponentData<Lane>(c.m_EndLane).m_MiddleNode;
                }
                w.Join(l.m_StartNode, l.m_MiddleNode, half, e);
                w.Join(l.m_MiddleNode, l.m_EndNode, half, e);
            }
        }

        private void TellWays(Entity station, List<Entrance> all)
        {
            var w = new Walks();
            AddLanes(w, station, null);
            if (EntityManager.HasBuffer<SubArea>(station))
            {
                using NativeArray<SubArea> areas = EntityManager.GetBuffer<SubArea>(station, true).ToNativeArray(Allocator.Temp);
                foreach (SubArea a in areas) AddLanes(w, a.m_Area, null);
            }
            var streets = new HashSet<Entity>();
            var own = new Dictionary<Entrance, (HashSet<Entity> Lanes, List<Entity> Joined)>();
            foreach (Entrance o in all)
            {
                var lanes = new HashSet<Entity>();
                var joined = new List<Entity>();
                own[o] = (lanes, joined);
                if (!Real(o.Path)) continue;
                AddLanes(w, o.Path, lanes);
                Edge ends = EntityManager.GetComponentData<Edge>(o.Path);
                foreach (Entity n in new[] { ends.m_Start, ends.m_End })
                {
                    AddLanes(w, n, lanes);
                    if (!Real(n) || !EntityManager.HasBuffer<ConnectedEdge>(n)) continue;
                    using NativeArray<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(n, true).ToNativeArray(Allocator.Temp);
                    foreach (ConnectedEdge c in edges)
                    {
                        if (c.m_Edge == o.Path || !Real(c.m_Edge) || !EntityManager.HasComponent<Edge>(c.m_Edge)) continue;
                        joined.Add(c.m_Edge);
                        AddLanes(w, c.m_Edge, streets);
                        Edge far = EntityManager.GetComponentData<Edge>(c.m_Edge);
                        AddLanes(w, far.m_Start, streets);
                        AddLanes(w, far.m_End, streets);
                    }
                }
            }
            var stops = new List<(PathNode At, bool On, string Name)>();
            var lined = new List<(Entity, string)>();
            if (EntityManager.HasBuffer<Game.Objects.SubObject>(station))
            {
                using NativeArray<Game.Objects.SubObject> objects = EntityManager.GetBuffer<Game.Objects.SubObject>(station, true).ToNativeArray(Allocator.Temp);
                foreach (Game.Objects.SubObject s in objects)
                {
                    Entity e = s.m_SubObject;
                    if (!Real(e) || !EntityManager.HasComponent<TransportStop>(e)) continue;
                    int lines = 0, waiting = 0;
                    Entity waypoint = Entity.Null;
                    Entity lane = Entity.Null;      // where people get to the train: known to the stops of the lines, not to the station's own
                    if (EntityManager.HasBuffer<ConnectedRoute>(e))
                    {
                        using NativeArray<ConnectedRoute> routes = EntityManager.GetBuffer<ConnectedRoute>(e, true).ToNativeArray(Allocator.Temp);
                        foreach (ConnectedRoute c in routes)
                        {
                            if (!EntityManager.Exists(c.m_Waypoint)) continue;
                            lines++;
                            if (lane == Entity.Null && EntityManager.HasComponent<AccessLane>(c.m_Waypoint) && EntityManager.Exists(EntityManager.GetComponentData<AccessLane>(c.m_Waypoint).m_Lane)) { waypoint = c.m_Waypoint; lane = EntityManager.GetComponentData<AccessLane>(waypoint).m_Lane; }
                            if (EntityManager.HasComponent<WaitingPassengers>(c.m_Waypoint)) waiting += EntityManager.GetComponentData<WaitingPassengers>(c.m_Waypoint).m_Count;
                        }
                    }
                    if (lane == Entity.Null && EntityManager.HasComponent<AccessLane>(e)) lane = EntityManager.GetComponentData<AccessLane>(e).m_Lane;
                    bool on = lane != Entity.Null && w.Lanes.Contains(lane) && EntityManager.HasComponent<Lane>(lane);
                    float3 p = EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position;
                    stops.Add((on ? EntityManager.GetComponentData<Lane>(lane).m_MiddleNode.StripCurvePos() : default, on, $"stop {stops.Count + 1} at {p.x:0} {p.y:0} {p.z:0}, {lines} lines, {waiting} waiting{(on || lines == 0 ? "" : $", people get there by {(lane == Entity.Null || !EntityManager.Exists(lane) ? "nothing" : $"lane {lane.Index}{(EntityManager.HasComponent<Owner>(lane) && EntityManager.HasComponent<Game.Prefabs.PrefabRef>(EntityManager.GetComponentData<Owner>(lane).m_Owner) ? " of " + NameOf(EntityManager.GetComponentData<Owner>(lane).m_Owner) : "")}, which is not the station's")}")}"));
                    if (waypoint != Entity.Null) lined.Add((waypoint, stops[stops.Count - 1].Name));
                }
            }
            var streetsOf = all.ConvertAll(o => own[o].Joined.Find(e => EntityManager.HasBuffer<Game.Buildings.ConnectedBuilding>(e)));
            var text = new List<string>();
            foreach (Entrance o in all)
            {
                var (lanes, joined) = own[o];
                if (lanes.Count == 0) { text.Add($"{o.Name}: no lanes"); continue; }
                PathNode[] begin = lanes.Select(e => EntityManager.GetComponentData<Lane>(e).m_MiddleNode).ToArray();
                Dictionary<PathNode, float> inside = w.From(begin, new HashSet<Entity>(streets.Where(e => !lanes.Contains(e)))), outside = w.From(begin, new HashSet<Entity>(w.Lanes.Where(e => !streets.Contains(e) && !lanes.Contains(e))));
                // the pavement itself: a lane all along the street, not the short piece that leads to it
                int pavements = streets.Count(e => EntityManager.HasComponent<EdgeLane>(e) && EntityManager.HasComponent<PedestrianLane>(e) && outside.ContainsKey(EntityManager.GetComponentData<Lane>(e).m_MiddleNode.StripCurvePos()));
                string far = string.Join(" ", stops.Select(s => s.On && inside.TryGetValue(s.At, out float d) ? $"{d:0}" : s.On ? "no way" : "-"));
                text.Add($"{o.Name}: joined to {(joined.Count == 0 ? "nothing" : string.Join(" ", joined.Select(e => $"{NameOf(e)} {e.Index}")))}, {pavements} pavements, {lanes.Count(e => EntityManager.HasComponent<LaneConnection>(e))} of {lanes.Count} lanes in an area, m to the stops: {far}");
            }
            string shape = string.Join("; ", text);
            string now = $"Ways of station {station.Index}: {shape}\n  {string.Join("\n  ", stops.Select(s => s.Name))}";
            if (m_Ways.TryGetValue(station, out string before) && before == shape) return;
            m_Ways[station] = shape;
            Mod.Log.Info(now);
            Ask(station, streetsOf, lined);
        }

        private string NameOf(Entity e) => World.GetOrCreateSystemManaged<Game.Prefabs.PrefabSystem>().TryGetPrefab(EntityManager.GetComponentData<Game.Prefabs.PrefabRef>(e), out Game.Prefabs.PrefabBase p) ? p.name : "?";
    }
}
