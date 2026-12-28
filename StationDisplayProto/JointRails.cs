using System;
using System.Collections.Generic;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Colossal.Mathematics;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using SubLane = Game.Net.SubLane;
using TrackLane = Game.Net.TrackLane;

namespace StationDisplayProto
{
    /// <summary>
    /// Joints of the tracks this mod lays as one net. The game takes the place where two kinds of them meet, or one of them and another track, for a junction and
    /// makes rails from every track to every other one. Those that cross others without need are taken away: see StationStudio.Straight. Also in the preview, so
    /// that it shows what will be there. At the ends of stations trains change over: see StationStudio.StationEnd, and WideTrack where the tracks go on just as they are there.
    /// </summary>
    public partial class RailLaneSystem
    {
        private EntityQuery m_Previews, m_Nets, m_Wires;
        private PrefabSystem m_PrefabSystem;
        private SwitchRecords m_Switches;
        private readonly Dictionary<Entity, bool> m_OursKnown = new Dictionary<Entity, bool>();
        private bool m_JointsFailed;

        private void CreateJoints()
        {
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Switches = World.GetOrCreateSystemManaged<SwitchRecords>();
            m_Previews = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<TrackLane>(), ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Curve>(), ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Temp>() },
                Any = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Updated>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
            });
            m_Wires = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Game.Net.UtilityLane>(), ComponentType.ReadOnly<Lane>(), ComponentType.ReadOnly<Owner>() },
                Any = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Updated>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
            });
            m_Nets = GetEntityQuery(DisplaySystem.WithOwned(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Composition>(), ComponentType.ReadOnly<PrefabRef>() },
                None = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Deleted>() },
            }));
        }

        // ------------------------------------------------------------ the wires over the rails

        /// <summary>
        /// With every rail at a node the game makes the wires over it, two for a railway. They know nothing of their rail, but get the next numbers after it: the rail one, each wire three.
        /// So the wire that starts with number n belongs to the rail with n - 1, n - 4, n - 7...; no other rail can have one of these.
        /// </summary>
        private static bool IsOver(int wire, HashSet<int> rails)
        {
            for (int n = wire - 1; n >= 0 && n >= wire - 10; n -= 3) if (rails.Contains(n)) return true;
            return false;
        }

        /// <summary>The first number of a wire over a rail at a node; -1 for all other lanes.</summary>
        private int WireAt(Entity lane, Entity node)
        {
            Lane l = EntityManager.GetComponentData<Lane>(lane);
            if (l.m_StartNode.GetOwnerIndex() != node.Index || l.m_MiddleNode.GetOwnerIndex() != node.Index || l.m_EndNode.GetOwnerIndex() != node.Index) return -1;
            int n = l.m_StartNode.GetLaneIndex();
            return l.m_MiddleNode.GetLaneIndex() == n + 1 && l.m_EndNode.GetLaneIndex() == n + 2 ? n : -1;
        }

        /// <summary>Rails at nodes are taken away, and the wires over them with them. Else these stay and hang across the other tracks.</summary>
        private void TakeWires(List<Entity> rails)
        {
            if (rails.Count == 0 || m_Wires.IsEmptyIgnoreFilter) return;
            var gone = new Dictionary<Entity, HashSet<int>>();
            foreach (Entity rail in rails)
            {
                if (!EntityManager.HasComponent<TrackLane>(rail)) continue;
                Entity node = EntityManager.GetComponentData<Owner>(rail).m_Owner;
                Game.Pathfind.PathNode middle = EntityManager.GetComponentData<Lane>(rail).m_MiddleNode;
                if (!EntityManager.HasComponent<Node>(node) || middle.GetOwnerIndex() != node.Index) continue;
                if (!gone.TryGetValue(node, out HashSet<int> its)) gone[node] = its = new HashSet<int>();
                its.Add(middle.GetLaneIndex());
            }
            using NativeArray<Entity> wires = m_Wires.ToEntityArray(Allocator.Temp);
            foreach (Entity wire in wires)
            {
                Entity node = EntityManager.GetComponentData<Owner>(wire).m_Owner;
                if (!gone.TryGetValue(node, out HashSet<int> its)) continue;
                int n = WireAt(wire, node);
                if (n >= 0 && IsOver(n, its)) EntityManager.AddComponent<Deleted>(wire);
            }
        }

        /// <summary>Nodes of the tracks of this mod and of stations with wires whose rails are not there any more, as versions before 0.69.2 left them.</summary>
        public List<Entity> Stray()
        {
            var nodes = new HashSet<Entity>(); var r = new List<Entity>();
            AddNodes(nodes);
            foreach (Entity e in m_Tracks.Keys)
                if (EntityManager.Exists(e) && EntityManager.HasComponent<Edge>(e)) { Edge ends = EntityManager.GetComponentData<Edge>(e); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); }
            foreach (Entity node in nodes)
            {
                if (!EntityManager.Exists(node) || !EntityManager.HasBuffer<SubLane>(node)) continue;
                var rails = new HashSet<int>(); var wires = new List<int>();
                DynamicBuffer<SubLane> lanes = EntityManager.GetBuffer<SubLane>(node, true);
                for (int i = 0; i < lanes.Length; i++)
                {
                    Entity lane = lanes[i].m_SubLane;
                    if (!EntityManager.HasComponent<Lane>(lane) || EntityManager.HasComponent<Deleted>(lane)) continue;
                    if (EntityManager.HasComponent<TrackLane>(lane)) rails.Add(EntityManager.GetComponentData<Lane>(lane).m_MiddleNode.GetLaneIndex());
                    else if (EntityManager.HasComponent<Game.Net.UtilityLane>(lane) && WireAt(lane, node) is int n && n >= 0) wires.Add(n);
                }
                if (wires.Exists(n => !IsOver(n, rails))) r.Add(node);
            }
            return r;
        }

        private void LookAtJoints()
        {
            try
            {
                Straighten(m_Lanes, true);
                Straighten(m_Previews, false);
                Level(m_Lanes);
                Level(m_Previews);
            }
            catch (Exception e) { if (!m_JointsFailed) Mod.Log.Error(e, "Could not look at the joints of the tracks laid as one"); m_JointsFailed = true; }
        }

        private void Straighten(EntityQuery query, bool tell)
        {
            if (query.IsEmptyIgnoreFilter) return;
            var joints = new Dictionary<Entity, List<Entity>>();
            using (NativeArray<Entity> lanes = query.ToEntityArray(Allocator.Temp))
                foreach (Entity lane in lanes)
                {
                    if (!EntityManager.HasComponent<TrackLane>(lane)) continue;
                    Entity node = EntityManager.GetComponentData<Owner>(lane).m_Owner;
                    if (!joints.TryGetValue(node, out List<Entity> its))
                    {
                        if (!EntityManager.HasComponent<Node>(node)) continue;
                        joints[node] = its = new List<Entity>();
                    }
                    its.Add(lane);
                }
            int gone = 0, at = 0;
            var away = new List<Entity>();
            foreach (KeyValuePair<Entity, List<Entity>> j in joints)
            {
                List<Entity> needless = Needless(j.Key, j.Value, out _);
                if (needless == null || needless.Count == 0) continue;
                foreach (Entity lane in needless) EntityManager.AddComponent<Deleted>(lane);
                away.AddRange(needless);
                if (!EntityManager.HasComponent<Updated>(j.Key)) EntityManager.AddComponent<Updated>(j.Key);
                gone += needless.Count; at++;
            }
            TakeWires(away);
            if (tell && gone > 0) Mod.Log.Info($"Tracks laid as one: {gone} rails across others taken away at {at} joints");
        }

        /// <summary>A net that this mod made.</summary>
        internal bool IsOurs(Entity edge)
        {
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(edge).m_Prefab;
            if (!m_OursKnown.TryGetValue(prefab, out bool ours))
            {
                if (!m_PrefabSystem.TryGetPrefab(prefab, out PrefabBase p)) return false;       // asked again: it may only not be there yet
                m_OursKnown[prefab] = ours = p is TrackPrefab && p.name.StartsWith(TrackKind.Prefix, StringComparison.Ordinal);
            }
            return ours;
        }

        internal bool AtStation(Entity edge) => IsTrack(Real(edge));

        /// <summary>The track itself for one of a preview.</summary>
        private Entity Real(Entity edge)
        {
            if (!EntityManager.HasComponent<Temp>(edge)) return edge;
            Entity before = EntityManager.GetComponentData<Temp>(edge).m_Original;
            return before != Entity.Null && EntityManager.Exists(before) ? before : edge;
        }

        /// <summary>
        /// How much of a track of a station a joint at one of its ends may take, see Site.Free. False: it stays as the game makes it. Not a number: the joint may take none of it, but keeps what it has.
        /// "turning": trains change over to other tracks there.
        /// </summary>
        internal bool Free(Entity edge, bool atStart, out float free, out bool turning)
        {
            free = 0f; turning = false;
            Entity real = Real(edge);
            if (!m_Tracks.TryGetValue(real, out TrackEnd end)) return false;
            free = atStart ? end.Free.x : end.Free.y;
            if (Site.IsBent(free) && !IsOurs(edge)) return false;
            turning = end.Stops && end.Turning;
            if (real != edge)
            {
                // a preview may have cut off some of it
                Bezier4x3 now = EntityManager.GetComponentData<Curve>(edge).m_Bezier, was = EntityManager.GetComponentData<Curve>(real).m_Bezier;
                if (math.distance((atStart ? now.a : now.d).xz, (atStart ? was.a : was.d).xz) > 0.1f) free = float.NaN;
            }
            return true;
        }

        /// <summary>Where the tracks of a net lie across it, from its left edge (0) to the right one (1), and how far over it.</summary>
        internal List<(float Across, float Up)> Places(Entity edge)
        {
            var r = new List<(float, float)>();
            if (!EntityManager.HasComponent<Composition>(edge)) return r;
            Entity made = EntityManager.GetComponentData<Composition>(edge).m_Edge;
            if (!EntityManager.HasBuffer<NetCompositionLane>(made) || !EntityManager.HasComponent<NetCompositionData>(made)) return r;
            float width = math.max(1f, EntityManager.GetComponentData<NetCompositionData>(made).m_Width);
            DynamicBuffer<NetCompositionLane> lanes = EntityManager.GetBuffer<NetCompositionLane>(made, true);
            for (int i = 0; i < lanes.Length; i++) if ((lanes[i].m_Flags & (LaneFlags.Track | LaneFlags.Master)) == LaneFlags.Track) r.Add((lanes[i].m_Position.x / width + 0.5f, lanes[i].m_Position.y));
            return r;
        }

        /// <summary>The two nets that end at a node are laid out otherwise, one of them this mod's, and it is no crossover: the tracks go to the side there.</summary>
        internal bool GoesAside(Entity node) => EntityManager.Exists(node) && m_Switches.At(node) == null && IsUnlike(node);

        /// <summary>A joint at the end of a station on "edge" can lie on what else ends there: no other station has it and no building. "edge" may be none: a station that is only planned.</summary>
        internal bool GivesWay(Entity node, Entity edge)
        {
            foreach (var e in EdgesAt(node)) if (e.Value.Edge != edge && (AtStation(e.Value.Edge) || DisplaySystem.OfOther(EntityManager, e.Value.Edge))) return false;
            return true;
        }

        /// <summary>Its stations want no rails from one track to the other at its ends.</summary>
        private bool IsThrough(Entity edge) => m_Tracks.TryGetValue(Real(edge), out TrackEnd end) && end.Stops && !end.Turning;

        /// <summary>The nets that end at a node by their numbers; for one of a preview also those there that are not part of it.</summary>
        private Dictionary<int, (Entity Edge, bool End)> EdgesAt(Entity node)
        {
            var r = new Dictionary<int, (Entity, bool)>();
            for (int pass = 0; pass < 2; pass++)
            {
                if (node == Entity.Null || !EntityManager.Exists(node)) break;
                if (EntityManager.HasBuffer<ConnectedEdge>(node))
                {
                    DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
                    for (int i = 0; i < edges.Length; i++)
                    {
                        Entity e = edges[i].m_Edge;
                        if (!EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Deleted>(e)) continue;
                        Edge ends = EntityManager.GetComponentData<Edge>(e);
                        if (ends.m_Start == node || ends.m_End == node) r[e.Index] = (e, ends.m_End == node);
                    }
                }
                if (!EntityManager.HasComponent<Temp>(node)) break;
                node = EntityManager.GetComponentData<Temp>(node).m_Original;
            }
            return r;
        }

        /// <summary>What meets at a node, and the rails there.</summary>
        private sealed class Joint
        {
            public Dictionary<int, (Entity Edge, bool End)> Edges;
            public readonly List<Straight.Arm> Arms = new List<Straight.Arm>();
            public readonly List<Straight.Rail> Rails = new List<Straight.Rail>();
            public readonly List<Entity> Of = new List<Entity>();       // the lanes the rails are
            public Switch Own;                                          // the crossover there
            public bool Any, Through;                                   // one of the nets is ours; its stations want no rails across
            public int First, Station = -1, Stations, Unknown;          // "Station": the arm along platforms, "Stations": how many of them are; "Unknown": rails of which it cannot be told what they join
            public Entity Under;                                        // the net along platforms
        }

        /// <summary>Has the track of the arm along platforms with this number, from the left on the way to the joint, a platform?</summary>
        private Func<int, bool> Stops(Joint j)
        {
            TrackEnd end = m_Tracks[Real(j.Under)];
            m_Wide.TryGetValue(Real(j.Under), out WideTrack wide);
            bool along = j.Edges[j.Under.Index].End;
            int n = j.Arms[j.Station].At.Length;
            return i => end.Stops && (wide == null || wide.At.Count != n || wide.Serves(along ? i : n - 1 - i));
        }

        /// <summary>Null: a node that is none of our business.</summary>
        private Joint Look(Entity node, List<Entity> lanes)
        {
            if (lanes.Count < 3) return null;
            Dictionary<int, (Entity Edge, bool End)> edges = EdgesAt(node);
            bool any = false, through = false;
            foreach (var e in edges.Values) { any |= EntityManager.HasComponent<PrefabRef>(e.Edge) && IsOurs(e.Edge); through |= IsThrough(e.Edge); }
            Switch own = m_Switches.At(node);
            if (!any && !through && own == null) return null;
            var joint = new Joint { Edges = edges, Own = own, Any = any, Through = through };
            List<Straight.Arm> arms = joint.Arms;
            var ours = new List<bool>(); var tracks = new List<Dictionary<int, int>>(); var known = new Dictionary<int, int>();
            int ArmOf(int edge)
            {
                if (known.TryGetValue(edge, out int a)) return a;
                if (!edges.TryGetValue(edge, out var e)) return known[edge] = -1;
                bool at = AtStation(e.Edge);
                if (at && (own != null || !m_Tracks.ContainsKey(Real(e.Edge)))) return known[edge] = -2;
                Straight.Arm arm = Read(e.Edge, e.End, out Dictionary<int, int> its);
                if (arm == null) return known[edge] = -1;
                if (at) { arm = Laid(e.Edge, e.End, arm); joint.Station = arms.Count; joint.Stations++; joint.Under = e.Edge; }
                arms.Add(arm); ours.Add(own != null || through || IsOurs(e.Edge)); tracks.Add(its);
                if (own != null && math.dot(Out(e.Edge, e.End), own.Way) < 0f) joint.First = arms.Count - 1;
                return known[edge] = arms.Count - 1;
            }
            foreach (Entity lane in lanes)
            {
                Lane way = EntityManager.GetComponentData<Lane>(lane);
                int a = ArmOf(way.m_StartNode.GetOwnerIndex()), b = ArmOf(way.m_EndNode.GetOwnerIndex());
                if (a == -2 || b == -2) return null;
                if (a < 0 || b < 0 || a == b || !tracks[a].TryGetValue(way.m_StartNode.GetLaneIndex() & 0xff, out int i) || !tracks[b].TryGetValue(way.m_EndNode.GetLaneIndex() & 0xff, out int j)) { joint.Unknown++; continue; }
                if (!ours[a] && !ours[b]) continue;
                joint.Rails.Add(new Straight.Rail(a, i, b, j)); joint.Of.Add(lane);
            }
            return joint;
        }

        /// <summary>Which of these rails at a node no train needs. Null: a node that is none of our business. "unknown": rails of which it cannot be told what they join.</summary>
        private List<Entity> Needless(Entity node, List<Entity> lanes, out int unknown)
        {
            unknown = 0;
            Joint j = Look(node, lanes);
            if (j == null) return null;
            unknown = j.Unknown;
            List<Straight.Arm> arms = j.Arms;
            List<Straight.Rail> rails = j.Rails;
            var r = new List<Entity>();
            bool[] keep = j.Own != null ? Crossover.Keep(arms, rails, j.First, j.Own.Shape, j.Own.Pairs) : null;
            if (keep == null && !j.Any && !(j.Through && j.Station >= 0)) return null;      // beside a station, but not a joint of it
            if (keep == null && j.Station >= 0)
            {
                if (arms.Count != 2 || j.Edges.Count != 2 && !EntityManager.HasComponent<Temp>(node)) return null;
                if (j.Stations == 2) { if (StationEnd.Alike(arms[0], arms[1])) return null; }     // between the platforms nobody changes over
                else if (!j.Through)
                {
                    if (StationEnd.Alike(arms[0], arms[1])) return null;        // see Needed
                    keep = StationEnd.Keep(arms, rails, j.Station, Stops(j));
                }
            }
            keep ??= Straight.Keep(arms, rails);
            for (int k = 0; k < keep.Length; k++) if (!keep[k]) r.Add(j.Of[k]);
            return r;
        }

        /// <summary>
        /// Ends of stations where trains come in on a track with a platform and cannot go out again, though they should: version 0.70.0 left them like that where the net's line is not
        /// in the middle of its tracks. "looked": of how many.
        /// </summary>
        public List<Entity> Stuck(out int looked)
        {
            looked = 0;
            var nodes = new HashSet<Entity>(); var r = new List<Entity>();
            foreach (KeyValuePair<Entity, TrackEnd> t in m_Tracks)
                if (t.Value.Stops && t.Value.Turning && EntityManager.Exists(t.Key) && EntityManager.HasComponent<Edge>(t.Key)) { Edge ends = EntityManager.GetComponentData<Edge>(t.Key); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); }
            foreach (Entity node in nodes)
            {
                List<Entity> lanes = RailsAt(node);
                Joint j = lanes == null ? null : Look(node, lanes);
                if (j == null || j.Own != null || j.Through || j.Stations != 1 || j.Arms.Count != 2 || j.Edges.Count != 2 || StationEnd.Alike(j.Arms[0], j.Arms[1])) continue;
                looked++;
                if (StationEnd.Stuck(j.Arms, j.Rails, j.Station, Stops(j)).Count > 0) r.Add(node);
            }
            return r;
        }

        private List<Entity> RailsAt(Entity node)
        {
            if (!EntityManager.Exists(node) || !EntityManager.HasBuffer<SubLane>(node)) return null;
            var lanes = new List<Entity>();
            DynamicBuffer<SubLane> all = EntityManager.GetBuffer<SubLane>(node, true);
            for (int i = 0; i < all.Length; i++) if (EntityManager.HasComponent<TrackLane>(all[i].m_SubLane) && EntityManager.HasComponent<Lane>(all[i].m_SubLane) && !EntityManager.HasComponent<Deleted>(all[i].m_SubLane)) lanes.Add(all[i].m_SubLane);
            return lanes;
        }

        /// <summary>The way a net leaves the node at one of its ends.</summary>
        private float2 Out(Entity edge, bool end)
        {
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            return math.normalizesafe(end ? -MathUtils.EndTangent(c).xz : MathUtils.StartTangent(c).xz);
        }

        /// <summary>The tracks of a net as seen on the way to one of its ends, from left to right. Null for other nets.</summary>
        internal Straight.Arm Tracks(Entity edge, bool end) => Read(edge, end, out _);

        /// <summary>The tracks of a net as seen on the way to one of its ends; "its": their places from left to right by the numbers the game gives them.</summary>
        private Straight.Arm Read(Entity edge, bool end, out Dictionary<int, int> its)
        {
            its = null;
            if (!EntityManager.HasComponent<Composition>(edge)) return null;
            Entity made = EntityManager.GetComponentData<Composition>(edge).m_Edge;
            if (!EntityManager.HasBuffer<NetCompositionLane>(made)) return null;
            float line = Line(made);
            DynamicBuffer<NetCompositionLane> lanes = EntityManager.GetBuffer<NetCompositionLane>(made, true);
            var t = new List<(float At, int Way, int Number)>();
            for (int i = 0; i < lanes.Length; i++)
            {
                NetCompositionLane l = lanes[i];
                if ((l.m_Flags & (LaneFlags.Track | LaneFlags.Master)) != LaneFlags.Track) continue;
                t.Add((end ? l.m_Position.x - line : line - l.m_Position.x, (l.m_Flags & LaneFlags.Twoway) != 0 ? 0 : ((l.m_Flags & LaneFlags.Invert) == 0) == end ? 1 : -1, l.m_Index));
            }
            if (t.Count == 0) return null;
            t.Sort((x, y) => x.At.CompareTo(y.At));
            its = new Dictionary<int, int>();
            for (int i = 0; i < t.Count; i++) its[t[i].Number] = i;
            return new Straight.Arm(t.ConvertAll(x => (x.At, x.Way)));
        }

        /// <summary>
        /// Where the line a net was laid along is, metres to the right of the middle of its width, from which the game counts the places of its lanes. It is there with gaps alike on both
        /// sides; otherwise nets meet with their lines and not with their middles.
        /// </summary>
        private float Line(Entity composition) => EntityManager.GetComponentData<NetCompositionData>(composition).m_MiddleOffset;

        /// <summary>The same with the ways the tracks of a net of this mod were laid with: at a station trains can go both ways on all of them.</summary>
        private Straight.Arm Laid(Entity edge, bool end, Straight.Arm now)
        {
            if (now == null || !IsOurs(edge) || !m_PrefabSystem.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(edge).m_Prefab, out PrefabBase p) || !(TrackKind.Read(p.name) is TrackKind kind) || kind.Count != now.At.Length) return now;
            TrackWay[] ways = kind.Seen((m_City ??= World.GetOrCreateSystemManaged<Game.City.CityConfigurationSystem>()).leftHandTraffic).Ways;
            int n = ways.Length;
            var t = new List<(float, int)>();
            for (int i = 0; i < n; i++) { TrackWay w = ways[end ? i : n - 1 - i]; t.Add((now.At[i], w == TrackWay.Both ? 0 : w == TrackWay.Along == end ? 1 : -1)); }
            return new Straight.Arm(t);
        }
        private Game.City.CityConfigurationSystem m_City;

        /// <summary>Nets of this mod on which trains go other ways than Laid says; there should be none. "looked": of how many.</summary>
        public int Misread(out int looked)
        {
            looked = 0;
            int r = 0;
            using NativeArray<Entity> edges = m_Nets.ToEntityArray(Allocator.Temp);
            foreach (Entity e in edges)
            {
                if (!IsOurs(e) || IsTrack(e) || !(Read(e, true, out _) is Straight.Arm now)) continue;
                looked++;
                if (!System.Linq.Enumerable.SequenceEqual(Laid(e, true, now).Ways, now.Ways)) r++;
            }
            return r;
        }

        /// <summary>
        /// Two nets that meet at one of their ends: where across them those tracks lie that go on from one to the other, from the left edge of each of them (0) to the right (1).
        /// </summary>
        internal List<(float A, float B)> GoOn(Entity a, bool endA, Entity b, bool endB)
        {
            var r = new List<(float, float)>();
            // as they were laid, so that a station does not change the shape of a joint its platforms may have been built along
            Straight.Arm x = Laid(a, endA, Read(a, endA, out _)), y = Laid(b, endB, Read(b, endB, out _));
            if (x == null || y == null || Types(a) != Types(b)) return r;
            var rails = new List<Straight.Rail>();
            for (int i = 0; i < x.At.Length; i++) for (int j = 0; j < y.At.Length; j++) if (x.Ways[i] >= 0 && y.Ways[j] <= 0 || x.Ways[i] <= 0 && y.Ways[j] >= 0) rails.Add(new Straight.Rail(0, i, 1, j));
            bool[] keep = Straight.Keep(new[] { x, y }, rails);
            float Across(Entity edge, bool end, float at)
            {
                Entity made = EntityManager.GetComponentData<Composition>(edge).m_Edge;
                return ((end ? at : -at) + Line(made)) / math.max(1f, EntityManager.GetComponentData<NetCompositionData>(made).m_Width) + 0.5f;
            }
            for (int k = 0; k < keep.Length; k++) if (keep[k]) r.Add((Across(a, endA, x.At[rails[k].Track]), Across(b, endB, y.At[rails[k].OtherTrack])));
            return r;
        }

        /// <summary>Railway or underground.</summary>
        private TrackTypes Types(Entity edge)
        {
            Entity lane = OneTrack(edge).m_Lane;
            return lane != Entity.Null && EntityManager.HasComponent<TrackLaneData>(lane) ? EntityManager.GetComponentData<TrackLaneData>(lane).m_TrackTypes : TrackTypes.None;
        }

        /// <summary>How far over the net its rails are.</summary>
        internal float Over(Entity edge) => OneTrack(edge).m_Position.y;

        private NetCompositionLane OneTrack(Entity edge)
        {
            Entity made = EntityManager.GetComponentData<Composition>(edge).m_Edge;
            if (!EntityManager.HasBuffer<NetCompositionLane>(made)) return default;
            DynamicBuffer<NetCompositionLane> lanes = EntityManager.GetBuffer<NetCompositionLane>(made, true);
            for (int i = 0; i < lanes.Length; i++) if ((lanes[i].m_Flags & (LaneFlags.Track | LaneFlags.Master)) == LaneFlags.Track) return lanes[i];
            return default;
        }

        /// <summary>The nodes at the ends of all nets this mod made.</summary>
        internal void AddNodes(HashSet<Entity> to)
        {
            using NativeArray<Entity> edges = m_Nets.ToEntityArray(Allocator.Temp);
            foreach (Entity e in edges) if (IsOurs(e)) { Edge ends = EntityManager.GetComponentData<Edge>(e); to.Add(ends.m_Start); to.Add(ends.m_End); }
        }

        private JointShapeSystem m_Joints;
        private JointShapeSystem Joints => m_Joints ??= World.GetOrCreateSystemManaged<JointShapeSystem>();

        /// <summary>Rails at joints that were made longer rise and sink no more than the ballast under them, see JointShape.Limit.</summary>
        private void Level(EntityQuery query)
        {
            if (query.IsEmptyIgnoreFilter) return;
            using NativeArray<Entity> lanes = query.ToEntityArray(Allocator.Temp);
            foreach (Entity lane in lanes)
            {
                if (!EntityManager.HasComponent<TrackLane>(lane) || !Joints.Heights(EntityManager.GetComponentData<Owner>(lane).m_Owner, out float2 heights)) continue;
                Curve c = EntityManager.GetComponentData<Curve>(lane);
                float2 was = new float2(c.m_Bezier.b.y, c.m_Bezier.c.y);
                JointShape.Limit(ref c.m_Bezier, heights);
                if (math.all(math.abs(was - new float2(c.m_Bezier.b.y, c.m_Bezier.c.y)) < 0.001f)) continue;
                c.m_Length = MathUtils.Length(c.m_Bezier);
                EntityManager.SetComponentData(lane, c);
            }
        }

        /// <summary>Tracks that have come to a station or do not belong to one any more, or are at another one now: joints at their ends reach only as far as the platforms.</summary>
        private void LookAgain(Dictionary<Entity, TrackEnd> before, Dictionary<Entity, TrackEnd> now)
        {
            var nodes = new HashSet<Entity>();
            foreach (Dictionary<Entity, TrackEnd> all in new[] { before, now })
                foreach (Entity e in all.Keys)
                {
                    bool had = before.TryGetValue(e, out TrackEnd was), has = now.TryGetValue(e, out TrackEnd end);
                    if (had && has && was.Like(end) || !EntityManager.Exists(e) || !EntityManager.HasComponent<Edge>(e)) continue;
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    if (had && has && was.Turning != end.Turning) foreach (Entity n in new[] { ends.m_Start, ends.m_End }) if (EntityManager.Exists(n)) nodes.Add(n);
                    foreach (Entity n in new[] { ends.m_Start, ends.m_End })
                    {
                        if (!EntityManager.Exists(n)) continue;
                        Dictionary<int, (Entity Edge, bool End)> there = EdgesAt(n);
                        Entity kind = Entity.Null; bool ours = false, others = false;
                        foreach ((Entity edge, bool _) in there.Values)
                        {
                            if (!EntityManager.HasComponent<PrefabRef>(edge)) continue;
                            ours |= IsOurs(edge);
                            Entity p = EntityManager.GetComponentData<PrefabRef>(edge).m_Prefab;
                            others |= kind != Entity.Null && p != kind;
                            kind = p;
                        }
                        if (there.Count == 2 && (ours && others || m_Switches.At(n) != null || had && was.Stops && was.Turning || has && end.Stops && end.Turning)) nodes.Add(n);
                    }
                }
            foreach (Entity n in nodes) Joints.Again(n);
        }

        /// <summary>
        /// Nets of this mod whose rails are not those of their kind: laid while the game had the parts of the kind twice (see NewPrefabs), or saved without the mod.
        /// Rails are kept in the save, the shape of a net is not, so they do not fit any more.
        /// </summary>
        public List<Entity> Uneven()
        {
            var r = new List<Entity>();
            using NativeArray<Entity> edges = m_Nets.ToEntityArray(Allocator.Temp);
            foreach (Entity e in edges)
            {
                if (!IsOurs(e) || !EntityManager.HasBuffer<SubLane>(e) || EntityManager.HasComponent<Updated>(e)) continue;
                Straight.Arm kind = Read(e, true, out _);
                if (kind == null) continue;
                var there = new HashSet<int>();
                DynamicBuffer<SubLane> lanes = EntityManager.GetBuffer<SubLane>(e, true);
                for (int i = 0; i < lanes.Length; i++)
                {
                    Entity lane = lanes[i].m_SubLane;
                    if (!EntityManager.HasComponent<TrackLane>(lane) || !EntityManager.HasComponent<EdgeLane>(lane) || !EntityManager.HasComponent<Lane>(lane) || EntityManager.HasComponent<Deleted>(lane)) continue;
                    Game.Pathfind.PathNode from = EntityManager.GetComponentData<Lane>(lane).m_StartNode;
                    if (from.GetOwnerIndex() == e.Index) there.Add(from.GetLaneIndex() & 0xff);
                }
                if (there.Count != kind.At.Length) r.Add(e);
            }
            return r;
        }

        /// <summary>Joints that were laid before this version, or without the mod, and still have rails that no train needs.</summary>
        public List<Entity> Crossed(out int looked, out int unknown)
        {
            looked = unknown = 0;
            var nodes = new HashSet<Entity>(); var r = new List<Entity>();
            using (NativeArray<Entity> edges = m_Nets.ToEntityArray(Allocator.Temp))
                foreach (Entity e in edges)
                    if (IsOurs(e)) { Edge ends = EntityManager.GetComponentData<Edge>(e); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); }
            foreach (KeyValuePair<Entity, TrackEnd> t in m_Tracks) if (IsThrough(t.Key) && EntityManager.Exists(t.Key)) { Edge ends = EntityManager.GetComponentData<Edge>(t.Key); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); }
            foreach (Entity node in nodes)
            {
                List<Entity> lanes = RailsAt(node);
                if (lanes == null) continue;
                List<Entity> needless = Needless(node, lanes, out int not);
                if (needless == null) continue;
                looked++; unknown += not;
                if (needless.Count > 0) r.Add(node);
            }
            return r;
        }
    }
}
