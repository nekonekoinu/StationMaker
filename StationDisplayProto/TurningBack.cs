using System;
using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Routes;
using Game.Tools;
using StationStudio;
using Unity.Entities;
using Edge = Game.Net.Edge;
using Segment = Game.Routes.Segment;
using SubLane = Game.Net.SubLane;
using TrackLane = Game.Net.TrackLane;

namespace StationDisplayProto
{
    // A station that is moved off its tracks loses the mark that lets trains turn round there, see BothWays: a track counts as its own up to a metre aside. One that is moved along them keeps it, but where
    // its platforms go past the end of a net, the crossovers there are gone, see JointRails. Most stations do not need either, as lines pass through. The game itself looks for the way of every line
    // from stop to stop and writes down whether there is one; only where there is none is it worth telling, and only when
    // there would be one if trains could change to the other tracks of this station: else the tracks are broken somewhere else, and moving the station would not help.
    //
    // Nothing is told when the station is so far off that its stops find no track at all. That is plain to see, and the game marks these stops.
    public partial class DisplaySystem
    {
        private const int MostNets = 4000;      // looked at in one search; a big city has some hundreds of its tracks
        private const int Again = 600;          // frames after which it is looked at again: the rails at the ends change some time after the station has moved
        private readonly Dictionary<(Entity Station, Game.Objects.Transform At, Entity Way, Entity Stop, Entity Other), (bool Turn, int Until)> m_Turns = new Dictionary<(Entity, Game.Objects.Transform, Entity, Entity, Entity), (bool, int)>();      // until tracks change
        private bool m_TurnsFailed;
        private int m_Searched, m_Waiting;      // when one was looked at, and when one had to wait that never was

        /// <summary>A line finds no way out of this station or into it, as its trains would have to turn back there and cannot: the station does not stand on the track any more, or somewhere else on it. Not
        /// for a station that has its tracks as parts, nor for one that is to have no crossovers.</summary>
        internal bool TrainsAreStuck(Entity station)
        {
            if (m_TurnsFailed || !IsThere(station) || !EntityManager.HasBuffer<Game.Objects.SubObject>(station)) return false;
            try
            {
                if (!IsStation(station, out bool whole) || whole || !(ShapeOf(station) is StationShape shape) || shape.Dress != null && shape.Dress.Through && !shape.Ends && !(shape.Cross != null && shape.Cross.Lower.Ends)) return false;
                DynamicBuffer<Game.Objects.SubObject> parts = EntityManager.GetBuffer<Game.Objects.SubObject>(station, true);
                for (int i = 0; i < parts.Length; i++)
                {
                    Entity stop = parts[i].m_SubObject;
                    if (!IsThere(stop) || !EntityManager.HasComponent<Game.Routes.TransportStop>(stop) || !EntityManager.HasBuffer<ConnectedRoute>(stop)) continue;
                    DynamicBuffer<ConnectedRoute> lines = EntityManager.GetBuffer<ConnectedRoute>(stop, true);
                    for (int k = 0; k < lines.Length; k++) if (IsStuck(station, lines[k].m_Waypoint)) return true;
                }
            }
            catch (Exception e) { m_TurnsFailed = true; Mod.Log.Error(e, "Could not tell whether trains can turn back at a station"); }
            return false;
        }

        private bool IsStuck(Entity station, Entity waypoint)
        {
            if (!IsThere(waypoint) || !EntityManager.HasComponent<Waypoint>(waypoint) || !EntityManager.HasComponent<Owner>(waypoint)) return false;
            Entity line = EntityManager.GetComponentData<Owner>(waypoint).m_Owner;
            int at = EntityManager.GetComponentData<Waypoint>(waypoint).m_Index;
            if (!IsThere(line) || !EntityManager.HasBuffer<RouteSegment>(line) || !EntityManager.HasBuffer<RouteWaypoint>(line)) return false;
            DynamicBuffer<RouteSegment> ways = EntityManager.GetBuffer<RouteSegment>(line, true);
            DynamicBuffer<RouteWaypoint> points = EntityManager.GetBuffer<RouteWaypoint>(line, true);
            int n = points.Length;
            if (at < 0 || at >= n || ways.Length != n || points[at].m_Waypoint != waypoint) return false;
            int before = at > 0 ? at - 1 : n - 1;
            RouteLane here = Lanes(waypoint);
            return NoWay(ways[at].m_Segment) && IsRailLane(here.m_EndLane) && WouldTurn(station, ways[at].m_Segment, here.m_EndLane, Lanes(points[(at + 1) % n].m_Waypoint).m_StartLane, true)
                || NoWay(ways[before].m_Segment) && IsRailLane(here.m_StartLane) && WouldTurn(station, ways[before].m_Segment, here.m_StartLane, Lanes(points[before].m_Waypoint).m_EndLane, false);
        }

        private bool IsThere(Entity e) => EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e) && !EntityManager.HasComponent<Temp>(e);

        /// <summary>Where the ways to a stop of a line end (start lane) and where those from there begin (end lane).</summary>
        private RouteLane Lanes(Entity waypoint) => IsThere(waypoint) && EntityManager.HasComponent<RouteLane>(waypoint) ? EntityManager.GetComponentData<RouteLane>(waypoint) : default;

        /// <summary>The game looked for the way between two stops of a line and found none.</summary>
        private bool NoWay(Entity way)
        {
            if (!IsThere(way) || !EntityManager.HasComponent<Segment>(way) || !EntityManager.HasComponent<PathInformation>(way)) return false;
            PathInformation found = EntityManager.GetComponentData<PathInformation>(way);
            return found.m_Distance < 0f && (found.m_State & PathFlags.Pending) == 0;
        }

        private bool IsRailLane(Entity lane) => IsThere(lane) && EntityManager.HasComponent<TrackLane>(lane) && EntityManager.HasComponent<Lane>(lane) && EntityManager.HasComponent<Owner>(lane);

        private bool IsOneWay(Entity lane)
        {
            if (!IsRailLane(lane) || (EntityManager.GetComponentData<TrackLane>(lane).m_Flags & TrackLaneFlags.Twoway) != 0) return false;
            Entity track = EntityManager.GetComponentData<Owner>(lane).m_Owner;
            return IsRail(track) && EntityManager.HasComponent<Edge>(track) && !BothWays.IsMarked(EntityManager, track);
        }

        /// <summary>Would there be a way if trains could turn back on the track of the station? "stop": the rail there; "other": the one at the other stop; "to": it is where they go, not where they come from.</summary>
        private bool WouldTurn(Entity station, Entity way, Entity stop, Entity other, bool to)
        {
            if (!IsRailLane(other)) return false;
            var key = (station, EntityManager.GetComponentData<Game.Objects.Transform>(station), way, stop, other);
            bool had = m_Turns.TryGetValue(key, out var known);
            int now = UnityEngine.Time.frameCount;
            if (had && now < known.Until) return known.Turn;
            // one search at a time, and those that were never looked at come first
            if (m_Searched == now) { if (!had) m_Waiting = now; return known.Turn; }
            if (had && m_Waiting > 0 && now - m_Waiting < 60) return known.Turn;
            m_Searched = now;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            HashSet<Entity> here = RailsOf(station, stop), there = new HashSet<Entity> { other };
            int nets = 0;
            bool turn = here.Count > 0 && (to ? Leads(here, there, here, out nets) : Leads(there, here, here, out nets));
            // where there is a way as it is, the game has not looked again yet, or finds none for another reason; a search that was given up tells nothing
            bool asItIs = false, gaveUp = !turn && nets >= MostNets;
            HashSet<Entity> only = new HashSet<Entity> { stop }, none = new HashSet<Entity>();
            if (turn)
            {
                asItIs = to ? Leads(only, there, none, out nets) : Leads(there, only, none, out nets);
                gaveUp = !asItIs && nets >= MostNets;
                turn = !asItIs && !gaveUp;
            }
            if (!had || turn != known.Turn) Mod.Log.Info($"Station {station.Index}: a line finds no way {(to ? "from" : "to")} it; "
                + (here.Count == 0 ? "the rails there are none of its own" : turn ? "there would be one if trains could turn back" : gaveUp ? "the search was given up" : asItIs ? "but there is one as it is" : "nor would there be one if trains could turn back")
                + $" ({here.Count} rails, {nets} nets, {watch.Elapsed.TotalMilliseconds:0.0} ms)");
            m_Turns[key] = (turn, now + Again + Math.Min((int)(watch.Elapsed.TotalMilliseconds * 200), 3000));      // the longer it took the later
            return turn;
        }

        /// <summary>The rails along the platforms that are joined to this track there, as those trains could change to.</summary>
        private HashSet<Entity> RailsOf(Entity station, Entity stop)
        {
            var r = new HashSet<Entity>();
            Entity track = EntityManager.GetComponentData<Owner>(stop).m_Owner;
            bool aside = IsOneWay(stop);
            if (!(ShapeOf(station) is StationShape shape)) return r;
            m_TrackSite ??= new Site(World);
            foreach (StationShape s in shape.Cross == null ? new[] { shape } : new[] { shape, shape.Cross.Lower })
            {
                if (shape.Dress != null && shape.Dress.Through && !s.Ends) continue;      // no crossovers were wanted there
                List<Entity> under = m_TrackSite.TracksUnder(s);
                if (!under.Contains(track) && !aside) continue;
                m_TrackSite.Look(s.Line, out List<Entity> nets, Site.Reach(s.Plan));
                var survey = new Survey(s.Line);
                var beside = nets.FindAll(e => IsThere(e) && EntityManager.HasComponent<Edge>(e) && EntityManager.HasComponent<Curve>(e) && EntityManager.HasBuffer<SubLane>(e) && (under.Contains(e) || Extent(s, survey, e).Under >= WorthANode));
                if (!beside.Contains(track)) continue;
                var nodes = new HashSet<Entity>(); var tracks = new HashSet<Entity>();
                for (List<Entity> more = new List<Entity> { track }; more.Count > 0; more = beside.FindAll(e => EntityManager.GetComponentData<Edge>(e) is var n && (nodes.Contains(n.m_Start) || nodes.Contains(n.m_End))))
                {
                    beside.RemoveAll(more.Contains);
                    foreach (Entity e in more) { Edge ends = EntityManager.GetComponentData<Edge>(e); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); tracks.Add(e); }
                }
                foreach (Entity e in tracks)
                {
                    DynamicBuffer<SubLane> lanes = EntityManager.GetBuffer<SubLane>(e, true);
                    for (int i = 0; i < lanes.Length; i++) if (IsRailLane(lanes[i].m_SubLane)) r.Add(lanes[i].m_SubLane);
                }
            }
            return r;
        }

        /// <summary>Can trains go from one of these rails to one of those, as they are joined now, but with "free" ones usable both ways? Nets are looked at only as far as the search comes.</summary>
        private bool Leads(HashSet<Entity> from, HashSet<Entity> to, HashSet<Entity> free, out int nets)
        {
            nets = 0;
            if (from.Overlaps(to)) return true;
            bool Reversible(Entity lane) => free.Contains(lane) || (EntityManager.GetComponentData<TrackLane>(lane).m_Flags & TrackLaneFlags.Twoway) != 0;
            var ways = new Dictionary<PathNode, List<(Entity Lane, Entity Net, PathNode End)>>();
            var known = new HashSet<Entity>();
            void Way(Entity lane, Entity net, PathNode a, PathNode b)
            {
                if (!ways.TryGetValue(a, out List<(Entity, Entity, PathNode)> l)) ways[a] = l = new List<(Entity, Entity, PathNode)>();
                l.Add((lane, net, b));
            }
            void Know(Entity net)
            {
                if (!known.Add(net) || !IsThere(net) || !EntityManager.HasBuffer<SubLane>(net)) return;
                DynamicBuffer<SubLane> lanes = EntityManager.GetBuffer<SubLane>(net, true);
                for (int i = 0; i < lanes.Length; i++)
                {
                    Entity e = lanes[i].m_SubLane;
                    if (!IsRailLane(e)) continue;
                    Lane lane = EntityManager.GetComponentData<Lane>(e);
                    Way(e, net, lane.m_StartNode, lane.m_EndNode);
                    if (Reversible(e)) Way(e, net, lane.m_EndNode, lane.m_StartNode);
                }
            }
            void KnowJoined(Entity node)
            {
                Know(node);
                if (!IsThere(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return;
                DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
                for (int i = 0; i < edges.Length; i++) Know(edges[i].m_Edge);
            }
            var next = new Queue<(Entity Net, PathNode At)>();
            var been = new HashSet<PathNode>();
            foreach (Entity e in from)
            {
                Entity net = EntityManager.GetComponentData<Owner>(e).m_Owner;
                Lane lane = EntityManager.GetComponentData<Lane>(e);
                next.Enqueue((net, lane.m_EndNode));
                if (Reversible(e)) next.Enqueue((net, lane.m_StartNode));
            }
            while (next.Count > 0 && known.Count < MostNets)
            {
                (Entity net, PathNode at) = next.Dequeue();
                if (!been.Add(at)) continue;
                if (IsThere(net) && EntityManager.HasComponent<Edge>(net)) { Know(net); Edge ends = EntityManager.GetComponentData<Edge>(net); KnowJoined(ends.m_Start); KnowJoined(ends.m_End); }
                else KnowJoined(net);
                nets = known.Count;
                if (!ways.TryGetValue(at, out List<(Entity Lane, Entity Net, PathNode End)> on)) continue;
                foreach ((Entity lane, Entity its, PathNode end) in on)
                {
                    if (to.Contains(lane)) return true;
                    next.Enqueue((its, end));
                }
            }
            return false;
        }
    }
}
