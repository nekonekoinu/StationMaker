using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using WideTrack = StationStudio.WideTrack;

namespace StationDisplayProto
{
    /// <summary>
    /// Takes away lanes the game makes on the tracks of our stations and that do not belong there.
    /// - Rails from one track to the other at a node in the middle of a station. The game leaves them out where two tracks go
    ///   straight on through a node that is no junction, but only if they are exactly side by side; ours may be used both ways,
    ///   so links across are allowed, and on the short node of a slightly bent track four of them come out as twisted stubs.
    ///   Trains change over at the ends of the station, where the marked track meets an unmarked one; those stay.
    /// - At those ends, on a net with more than two tracks, rails that no train of the station needs: see WideTrack.
    /// - Anywhere else, rails that cross others at a joint of tracks this mod laid as one: see JointRails.cs.
    /// - The footpath the game has along both edges of every train track. Passengers used it to walk to the platforms along
    ///   the rails. Next to a station there is none now, so they come through the station.
    /// Runs right after the lanes were built and before anything looks at them; lanes are marked as deleted, as the game itself
    /// does with lanes it no longer needs, and their owner as changed.
    /// </summary>
    public partial class RailLaneSystem : GameSystemBase
    {
        private const float Across = 1.5f;      // metres sideways from start to end; a curve in a node stays far below, the next track is 4 m away

        private EntityQuery m_Lanes;
        private Dictionary<Entity, TrackEnd> m_Tracks = new Dictionary<Entity, TrackEnd>();
        private Dictionary<Entity, WideTrack> m_Wide = new Dictionary<Entity, WideTrack>();

        /// <summary>Tracks along platforms, also those without a stop (which carry no mark). "wide": the nets with more than two tracks among them.</summary>
        public void SetTracks(Dictionary<Entity, TrackEnd> tracks, Dictionary<Entity, WideTrack> wide)
        {
            Dictionary<Entity, TrackEnd> before = m_Tracks;
            m_Tracks = tracks ?? new Dictionary<Entity, TrackEnd>();
            m_Wide = wide ?? new Dictionary<Entity, WideTrack>();
            if (tracks == null) m_Failed = m_JointsFailed = false;       // another city comes
            try { LookAgain(before, m_Tracks); }
            catch (System.Exception e) { if (!m_Failed) Mod.Log.Error(e, "Could not look at the joints beside stations"); m_Failed = true; }
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            EntityQueryDesc New(ComponentType kind) => new EntityQueryDesc
            {
                All = new[] { kind, ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<Owner>() },
                Any = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Updated>() },
                None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            };
            m_Lanes = GetEntityQuery(New(ComponentType.ReadOnly<Game.Net.TrackLane>()), New(ComponentType.ReadOnly<Game.Net.PedestrianLane>()));
            CreateJoints();
            RequireAnyForUpdate(m_Lanes, m_Previews);
        }

        private bool m_Failed;
        protected override void OnUpdate()
        {
            try { if (m_Tracks.Count > 0) Look(); }
            catch (System.Exception e) { if (!m_Failed) Mod.Log.Error(e, "Could not look at the lanes of the tracks in stations"); m_Failed = true; }
            LookAtJoints();
        }

        private void Look()
        {
            var remove = new List<Entity>();
            var owners = new HashSet<Entity>();
            int across = 0, needless = 0;
            var ours = new Dictionary<Entity, bool>(); var unlike = new Dictionary<Entity, bool>();
            var ends = new Dictionary<Entity, End>();
            using (NativeArray<Entity> lanes = m_Lanes.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity lane in lanes)
                {
                    Entity owner = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                    if (!ours.TryGetValue(owner, out bool of)) ours[owner] = of = IsTrack(owner) || IsBetween(owner);
                    if (!of)
                    {
                        if (m_Wide.Count == 0 || !EntityManager.HasComponent<Node>(owner) || !EntityManager.HasComponent<Game.Net.TrackLane>(lane)) continue;
                        if (!ends.TryGetValue(owner, out End end)) ends[owner] = end = AtEnd(owner);
                        if (end == null || !GoesAcross(EntityManager.GetComponentData<Curve>(lane).m_Bezier) || Needed(lane, end)) continue;
                        needless++;
                        remove.Add(lane);
                        owners.Add(owner);
                        continue;
                    }
                    if (EntityManager.HasComponent<Game.Net.TrackLane>(lane))
                    {
                        if (!EntityManager.HasComponent<Node>(owner) || !GoesAcross(EntityManager.GetComponentData<Curve>(lane).m_Bezier)) continue;
                        if (!unlike.TryGetValue(owner, out bool other)) unlike[owner] = other = IsUnlike(owner);
                        if (other) continue;        // its tracks go to the side there; see Needless
                        across++;
                    }
                    remove.Add(lane);
                    owners.Add(owner);
                }
            }
            if (remove.Count == 0) return;
            foreach (Entity lane in remove) EntityManager.AddComponent<Deleted>(lane);
            TakeWires(remove);
            foreach (Entity owner in owners) if (!EntityManager.HasComponent<Updated>(owner)) EntityManager.AddComponent<Updated>(owner);
            Mod.Log.Info($"Tracks in stations: {across} links between tracks and {remove.Count - across - needless} footpaths along the rails taken away{(needless > 0 ? $", and {needless} links at their ends that no train needs" : "")}");
        }

        private bool IsTrack(Entity e) => EntityManager.HasComponent<Edge>(e) && !DisplaySystem.OfOther(EntityManager, e) && (m_Tracks.ContainsKey(e) || BothWays.IsMarked(EntityManager, e));

        /// <summary>A node that joins two pieces of a station's track and nothing else.</summary>
        private bool IsBetween(Entity e)
        {
            if (!EntityManager.HasComponent<Node>(e) || !EntityManager.HasBuffer<ConnectedEdge>(e)) return false;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(e, true);
            int n = 0;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Edge>(edge) || EntityManager.HasComponent<Deleted>(edge) || EntityManager.HasComponent<Temp>(edge)) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(edge);
                if (ends.m_Start != e && ends.m_End != e) return false;
                if (!IsTrack(edge)) return false;
                n++;
            }
            return n == 2;
        }

        /// <summary>A node where two nets meet that are laid out otherwise, one of them this mod's.</summary>
        private bool IsUnlike(Entity node)
        {
            Dictionary<int, (Entity Edge, bool End)> edges = EdgesAt(node);
            if (edges.Count != 2) return false;
            var arms = new List<StationStudio.Straight.Arm>();
            bool ours = false;
            foreach ((Entity edge, bool end) in edges.Values) { ours |= IsOurs(edge); arms.Add(Read(edge, end, out _)); }
            return ours && arms[0] != null && arms[1] != null && !StationStudio.StationEnd.Alike(arms[0], arms[1]);
        }

        /// <summary>Where a wide net of a station goes on behind it: the net under the platforms, and the tracks of the next one as seen in the direction of that.</summary>
        private sealed class End { public WideTrack Wide; public Entity Inner; public Bezier4x3 Line; public List<float> Beyond; public List<int> Ways; }

        /// <summary>Null for other nodes, where more than these two nets meet, and where JointRails.cs looks after it: tracks of this mod that are laid out otherwise behind the station.</summary>
        private End AtEnd(Entity node)
        {
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return null;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            Entity inner = Entity.Null, outer = Entity.Null;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity edge = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Edge>(edge) || EntityManager.HasComponent<Deleted>(edge) || EntityManager.HasComponent<Temp>(edge)) continue;
                Edge at = EntityManager.GetComponentData<Edge>(edge);
                if (at.m_Start != node && at.m_End != node) return null;
                if (m_Wide.ContainsKey(edge) && inner == Entity.Null) inner = edge;
                else if (outer == Entity.Null) outer = edge;
                else return null;
            }
            if (inner == Entity.Null || outer == Entity.Null) return null;
            if (IsUnlike(node)) return null;
            var ways = new List<int>();
            List<float> beyond = NetTracks.Across(EntityManager, outer, ways);
            if ((EntityManager.GetComponentData<Edge>(inner).m_End == node) != (EntityManager.GetComponentData<Edge>(outer).m_Start == node))
            {
                // it was laid the other way
                beyond.Reverse();
                ways.Reverse();
                for (int i = 0; i < beyond.Count; i++) { beyond[i] = -beyond[i]; ways[i] = -ways[i]; }
            }
            return new End { Wide = m_Wide[inner], Inner = inner, Line = EntityManager.GetComponentData<Curve>(inner).m_Bezier, Beyond = beyond, Ways = ways };
        }

        private bool Needed(Entity lane, End end)
        {
            // the end at the platforms tells which track it comes from; how far it goes to the side, which one it leads to
            Lane way = EntityManager.GetComponentData<Lane>(lane);
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
            bool from = way.m_StartNode.GetOwnerIndex() == end.Inner.Index;
            if (from == (way.m_EndNode.GetOwnerIndex() == end.Inner.Index)) return true;
            float mine = NetTracks.Aside(end.Line, from ? c.a : c.d, out _);
            // across the direction of the rails where they leave the station, turned to the way the net runs
            float2 ahead = math.normalizesafe(from ? c.b.xz - c.a.xz : c.c.xz - c.d.xz), to = from ? c.d.xz - c.a.xz : c.a.xz - c.d.xz;
            MathUtils.Distance(end.Line.xz, (from ? c.a : c.d).xz, out float t);
            bool same = math.dot(ahead, MathUtils.Tangent(end.Line, t).xz) > 0f;
            float aside = to.x * ahead.y - to.y * ahead.x;
            return end.Wide.Needs(mine, mine + (same ? aside : -aside), end.Beyond, end.Ways);
        }

        private static bool GoesAcross(Bezier4x3 c)
        {
            float2 way = math.normalizesafe(c.b.xz - c.a.xz, math.normalizesafe(c.d.xz - c.c.xz)), to = c.d.xz - c.a.xz;
            return math.abs(way.x * to.y - way.y * to.x) > Across;
        }
    }
}
