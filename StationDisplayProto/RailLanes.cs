using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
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
    /// - At those ends, on a net with more than two tracks or with tracks far apart, rails that no train of the station needs: see WideTrack.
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
                        if (end == null || Needed(lane, end)) continue;      // not by how far it goes to the side: in a curve that may be nothing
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

        /// <summary>
        /// Where a wide net of a station goes on behind it: the net under the platforms, and the tracks of the next one as seen in the direction of that. "Mine", "Its": which track of either
        /// net has which of the numbers the game gives them. By these and not by the places where rails end: behind the station the tracks may bend.
        /// </summary>
        private sealed class End
        {
            public WideTrack Wide; public Entity Inner, Outer; public bool AtStart; public Bezier4x3 Line;
            public readonly List<float> Beyond = new List<float>(); public readonly List<int> Ways = new List<int>();
            public readonly Dictionary<int, int> Mine = new Dictionary<int, int>(), Its = new Dictionary<int, int>();
        }

        /// <summary>
        /// Null for other nodes, where more than these two nets meet, where JointRails.cs looks after it: tracks of this mod that are laid out otherwise behind the station, and where the net behind it is
        /// none of those NetTracks.Across knows, such as one with trams among the trains: a train may find no way back by what its tracks look like.
        /// </summary>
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
            if (inner == Entity.Null || outer == Entity.Null || IsUnlike(node)) return null;
            return Between(m_Wide[inner], inner, EntityManager.GetComponentData<Edge>(inner).m_Start == node, outer, EntityManager.GetComponentData<Edge>(outer).m_Start == node);
        }

        /// <summary>"atStart": the station's net goes on behind its start; "first": what it goes on with begins with its start.</summary>
        private End Between(WideTrack wide, Entity inner, bool atStart, Entity outer, bool first)
        {
            if (!IsForTrains(outer)) return null;
            var end = new End { Wide = wide, Inner = inner, Outer = outer, AtStart = atStart, Line = EntityManager.GetComponentData<Curve>(inner).m_Bezier };
            // what the nets are made of, as the rails of one that is new are not there yet
            StationStudio.Straight.Arm mine = Read(inner, !end.AtStart, out Dictionary<int, int> here), its = Read(outer, !first, out Dictionary<int, int> there);
            if (mine == null || its == null) return null;
            float way = end.AtStart ? -1f : 1f;     // both are seen on the way to the node
            foreach (KeyValuePair<int, int> n in here) if (WideTrack.Find(end.Wide.At, way * mine.At[n.Value]) is int i && i >= 0) end.Mine[n.Key] = i;
            var beyond = new List<(float At, int Way, int Number)>();
            foreach (KeyValuePair<int, int> n in there) beyond.Add((-way * its.At[n.Value], (int)-way * its.Ways[n.Value], n.Key));
            beyond.Sort((x, y) => x.At.CompareTo(y.At));
            foreach ((float at, int goes, int number) in beyond)
            {
                int last = end.Beyond.Count - 1;
                if (last >= 0 && at - end.Beyond[last] < NetTracks.Tolerance) { if (end.Ways[last] != goes) end.Ways[last] = 0; }       // one track for both ways made of two
                else { end.Beyond.Add(at); end.Ways.Add(goes); last++; }
                end.Its[number] = last;
            }
            for (int i = 0; i + 1 < end.Beyond.Count; i++) if (end.Beyond[i + 1] - end.Beyond[i] < StationStudio.Layout.Closest) return null;
            return end;
        }

        /// <summary>No cars and no trams on a net.</summary>
        private bool IsForTrains(Entity edge)
        {
            if (!EntityManager.HasComponent<Composition>(edge)) return false;
            Entity made = EntityManager.GetComponentData<Composition>(edge).m_Edge;
            if (!EntityManager.HasBuffer<NetCompositionLane>(made)) return false;
            DynamicBuffer<NetCompositionLane> lanes = EntityManager.GetBuffer<NetCompositionLane>(made, true);
            for (int i = 0; i < lanes.Length; i++)
            {
                if ((lanes[i].m_Flags & LaneFlags.Road) != 0) return false;
                if ((lanes[i].m_Flags & LaneFlags.Track) != 0 && !NetTracks.IsForTrains(EntityManager, lanes[i].m_Lane)) return false;
            }
            return true;
        }

        private bool Needed(Entity lane, End end)
        {
            if (!Joins(lane, end, out bool from, out int mine, out int its)) return true;
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(lane).m_Bezier;
            MathUtils.Distance(end.Line.xz, (from ? c.a : c.d).xz, out float t);
            return end.Wide.Needs(mine, its, end.Beyond, end.Ways, WideTrack.Fits(end.Beyond[its] - end.Wide.At[mine], math.distance(c.a.xz, c.d.xz)) && IsBehind(end, t));
        }

        /// <summary>Which track under the platforms a rail at the node joins to which behind them; "from": it begins at the first.</summary>
        private bool Joins(Entity lane, End end, out bool from, out int mine, out int its)
        {
            Lane way = EntityManager.GetComponentData<Lane>(lane);
            mine = its = -1;
            from = way.m_StartNode.GetOwnerIndex() == end.Inner.Index;
            if (from == (way.m_EndNode.GetOwnerIndex() == end.Inner.Index) || (from ? way.m_EndNode : way.m_StartNode).GetOwnerIndex() != end.Outer.Index) return false;
            return end.Mine.TryGetValue((from ? way.m_StartNode : way.m_EndNode).GetLaneIndex() & 0xff, out mine) && end.Its.TryGetValue((from ? way.m_EndNode : way.m_StartNode).GetLaneIndex() & 0xff, out its);
        }

        /// <summary>That place on the net under the platforms is not beside them any more. Where they were built along the rails of a joint these begin between them.</summary>
        private bool IsBehind(End end, float at)
        {
            if (!m_Tracks.TryGetValue(end.Inner, out TrackEnd its)) return false;
            float free = end.AtStart ? its.Free.x : its.Free.y;
            return !Site.IsBent(free) && MathUtils.Length(end.Line.xz, end.AtStart ? new Bounds1(0f, at) : new Bounds1(at, 1f)) < free + 1f;
        }

        /// <summary>How far to the side trains go that change over past the end of an island platform there; 0 at all other nodes, and where the station wants none or its platforms leave no room for a longer joint. For one of a preview as at the node that is there.</summary>
        internal float PastPlatform(Entity node)
        {
            if (m_Wide.Count == 0 || !EntityManager.Exists(node)) return 0f;
            if (EntityManager.HasComponent<Temp>(node)) node = EntityManager.GetComponentData<Temp>(node).m_Original;
            if (node == Entity.Null || !EntityManager.Exists(node) || !EntityManager.HasComponent<Node>(node) || !(AtEnd(node) is End end)) return 0f;
            return Free(end.Inner, end.AtStart, out float free, out bool turning) && turning && !float.IsNaN(free) && !Site.IsBent(free) ? end.Wide.Past(end.Beyond, end.Ways) : 0f;
        }

        /// <summary>The same for a track of a station that is to go on, a piece farther on, with "outer"; 0 also where that is laid out otherwise.</summary>
        internal float PastPlatform(WideTrack wide, Entity inner, bool atStart, Entity outer, bool first)
            => Alike(inner, atStart, outer, first) && Between(wide, inner, atStart, outer, first) is End end ? end.Wide.Past(end.Beyond, end.Ways) : 0f;

        /// <summary>Do the tracks lie at the same places in both nets where the second goes on behind the first?</summary>
        internal bool Alike(Entity inner, bool atStart, Entity outer, bool first)
            => Tracks(inner, !atStart) is StationStudio.Straight.Arm a && Tracks(outer, !first) is StationStudio.Straight.Arm b && StationStudio.StationEnd.Alike(a, b);

        /// <summary>For the log: how many of the rails at a node lead from one track to another.</summary>
        internal int Changing(Entity node)
        {
            List<Entity> lanes = RailsAt(node);
            if (lanes == null) return 0;
            if (AtEnd(node) is End end) return lanes.FindAll(l => Joins(l, end, out _, out int mine, out int its) && WideTrack.Find(end.Beyond, end.Wide.At[mine]) != its).Count;
            if (Look(node, lanes) is Joint j && j.Arms.Count == 2) return System.Linq.Enumerable.Count(StationStudio.Straight.Keep(j.Arms, j.Rails), k => !k);
            return lanes.FindAll(l => EntityManager.HasComponent<Curve>(l) && GoesAcross(EntityManager.GetComponentData<Curve>(l).m_Bezier)).Count;
        }

        private static bool GoesAcross(Bezier4x3 c)
        {
            float2 way = math.normalizesafe(c.b.xz - c.a.xz, math.normalizesafe(c.d.xz - c.c.xz)), to = c.d.xz - c.a.xz;
            return math.abs(way.x * to.y - way.y * to.x) > Across;
        }
    }
}
