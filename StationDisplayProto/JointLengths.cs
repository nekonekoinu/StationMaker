using System;
using System.Collections.Generic;
using System.Reflection;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Edge = Game.Net.Edge;
using Node = Game.Net.Node;

namespace StationDisplayProto
{
    /// <summary>
    /// Joints of the tracks this mod lays as one net, where the tracks lie at other places before it than behind it: made long enough for trains to go over them on wide
    /// curves; and crossovers (Switches.cs), as long as the player wants them. The game gives such a place about 20 m whatever its nets are like, half of them of each net. Where trains change over at the end
    /// of a station that would be under its platforms, and trains that stand there could not go out by another track: there it begins at the end of the platforms (Site.Free).
    /// Its shape is not in the save, the game works it out whenever something there changes;
    /// this runs right after that and right before the rails are made, so that these, the wires and the ground follow. Also in the preview.
    /// </summary>
    public partial class JointShapeSystem : GameSystemBase
    {
        /// <summary>Metres to the side below which nothing is done.</summary>
        private const float Least = 0.25f;
        private const float Shortest = 20f, Longest = 200f;
        /// <summary>Metres for a track that goes 1 m to the side; for more it grows with the square root, which keeps the curves as wide. 25: 105 m, 35: 205 m, 50: 415 m at the narrowest.</summary>
        private static readonly float[] s_Metres = { 0f, 25f, 35f, 50f };

        private sealed class Leg
        {
            public Entity Edge; public bool AtStart, /* part of what is there already, while this is a preview */ Fixed;
            public Segment Near, NewNear, Far, NewFar;       // the halves of the net, both from the joint on
            public bool Deep;                                // the far one is changed as well
            public EdgeNodeGeometry Node, NewNode;
            public bool Same(Leg o) => Edge == o.Edge && AtStart == o.AtStart && JointShape.Same(NewNear, o.NewNear) && JointShape.Same(NewFar, o.NewFar) && JointShape.Same(NewNode, o.NewNode);
        }

        private sealed class Joint { public Leg A, B; public float Length; public float2 Heights; public int Number; }

        private struct Count { public int Since, Frames, Last; }

        private readonly Dictionary<Entity, Joint> m_Made = new Dictionary<Entity, Joint>();
        private readonly Dictionary<Entity, Joint> m_Before = new Dictionary<Entity, Joint>();      // the last shape of those that are there, to tell whether anything is new
        private readonly HashSet<Entity> m_Look = new HashSet<Entity>();
        private int m_Number;
        private SwitchRecords m_Switches;
        private RailLaneSystem m_Rails;
        private JointGroundSystem m_Ground;
        private JointGroundSystem Ground => m_Ground ??= World.GetOrCreateSystemManaged<JointGroundSystem>();
        private EntityQuery m_Nodes, m_Edges, m_Gone;
        private bool m_All = true, m_Failed;
        private int m_Way = -1;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Rails = World.GetOrCreateSystemManaged<RailLaneSystem>();
            m_Switches = World.GetOrCreateSystemManaged<SwitchRecords>();
            m_Nodes = GetEntityQuery(ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>());
            m_Edges = GetEntityQuery(ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>());
            m_Gone = GetEntityQuery(ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Deleted>());
        }

        protected override void OnGameLoaded(Context context)
        {
            base.OnGameLoaded(context);
            m_Made.Clear(); m_Before.Clear(); m_Often.Clear(); m_Left.Clear(); m_Settle.Clear();
            m_All = true;
        }

        protected override void OnUpdate()
        {
            try { Look(); }
            catch (Exception e) { if (!m_Failed) Mod.Log.Error(e, "Could not make the joints of tracks longer"); m_Failed = true; }
        }

        private void Look()
        {
            if (!m_Gone.IsEmptyIgnoreFilter && m_Before.Count + m_Made.Count + m_Left.Count + m_Switches.Count > 0)
                using (NativeArray<Entity> gone = m_Gone.ToEntityArray(Allocator.Temp))
                    foreach (Entity n in gone) { Undo(n); if (m_Before.Remove(n)) Ground.Ask(); m_Often.Remove(n); m_Left.Remove(n); m_Settle.Remove(n); m_Switches.Drop(n); }
            if (m_Way != Settings.Joints)
            {
                if (m_Way >= 0) Undo(new List<Entity>(m_Made.Keys));
                m_Way = Settings.Joints;
                m_All = true;
                m_Left.Clear(); m_Often.Clear();
            }
            if (m_Made.Count > 512 && UnityEngine.Time.frameCount % 300 == 0) Sweep();
            bool all = m_All;
            m_All = false;
            if (!all && m_Nodes.IsEmptyIgnoreFilter && m_Edges.IsEmptyIgnoreFilter) return;
            m_Look.Clear();
            using (NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp)) foreach (Entity n in nodes) m_Look.Add(n);
            using (NativeArray<Entity> edges = m_Edges.ToEntityArray(Allocator.Temp))
                foreach (Entity e in edges) { Edge ends = EntityManager.GetComponentData<Edge>(e); m_Look.Add(ends.m_Start); m_Look.Add(ends.m_End); }
            if (all) { m_Rails.AddNodes(m_Look); foreach (Switch s in m_Switches.All) m_Look.Add(s.Node); }
            // mostly none by now, see Undo
            foreach (Entity n in Back(m_Look)) m_Look.Add(n);
            int made = 0; float least = float.MaxValue, most = 0f;
            // A preview goes on from the joints that are there: those first. And crossovers before the others, which make do with what is left.
            // Between them the ends of stations, whose platforms leave only one of the nets.
            for (int pass = 0; pass < 6; pass++)
                foreach (Entity n in m_Look)
                {
                    if (EntityManager.HasComponent<Temp>(n) != pass > 2 || (m_Switches.At(n) != null ? 0 : IsEnd(n) ? 1 : 2) != pass % 3) continue;
                    Joint j = Make(n, all);
                    if (pass > 2) continue;
                    if (j == null) { if (m_Before.Remove(n)) Ground.Ask(); continue; }
                    made++; least = math.min(least, j.Length); most = math.max(most, j.Length);
                }
            if (all && made > 0) Mod.Log.Info($"Joints of tracks: {made}, crossovers with them, are made {(made == 1 ? $"{least:0} m" : $"{least:0} to {most:0} m")} long");
        }

        // ------------------------------------------------------------ making one

        private Joint Make(Entity node, bool all)
        {
            if (!EntityManager.Exists(node) || EntityManager.HasComponent<Deleted>(node) || !EntityManager.HasComponent<NodeGeometry>(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return null;
            if (!Legs(node, out Leg a, out Leg b)) return null;
            bool preview = EntityManager.HasComponent<Temp>(node);
            if (a.Node.m_MiddleRadius > 0f || b.Node.m_MiddleRadius > 0f) return null;
            Switch own = m_Switches.At(node);
            float wantA, wantB, divide = float.NaN, usual = float.NaN;
            // the end of a station
            Leg last = own != null || m_Rails.AtStation(a.Edge) == m_Rails.AtStation(b.Edge) ? null : m_Rails.AtStation(a.Edge) ? a : b;
            bool turning = false;
            float free = 0f;
            if (last != null && (!m_Rails.Free(last.Edge, last.AtStart, out free, out turning) || float.IsNaN(free) || Site.IsBent(free))) last = null;
            else if (last != null) divide = (last == a ? 1f : -1f) * math.max(0.01f, Gone(last));      // the halves meet at the node
            if (own != null)
            {
                bool first = math.dot(Out(a), own.Way) < 0f;
                wantA = first ? own.Before : own.After; wantB = first ? own.After : own.Before;
            }
            else
            {
                float aside = s_Metres[m_Way] <= 0f || !m_Rails.IsOurs(a.Edge) && !m_Rails.IsOurs(b.Edge) ? 0f : Aside(a, b);
                if (aside < Least && (last == null || (!turning || m_Rails.Places(last.Edge).Count < 2) && !m_Rails.GoesAside(node))) return null;
                wantA = wantB = aside < Least ? 0f : math.clamp(s_Metres[m_Way] * math.sqrt(aside), Shortest, Longest) * 0.5f;
                usual = wantA;
                // to the other side of an island platform: as long as a crossover, and a bit more, as the track itself may bend
                if (last != null && turning && m_Rails.PastPlatform(node) is float past && past > 0f) wantA = wantB = math.max(wantA, math.min(1.1f * Crossover.Least(past), Longest) * 0.5f);
            }
            if (!preview && !all && Restless(node, a, b)) return null;

            bool far = wantA > usual;      // false for a crossover, whose "usual" is not a number
            JointShape.Side sideA = SideOf(a, own != null, last != null, far), sideB = SideOf(b, own != null, last != null, far);
            EdgeNodeGeometry nodeA = a.Node, nodeB = b.Node;
            JointShape.Result r = JointShape.Stretch(ref sideA, ref sideB, ref nodeA, ref nodeB, wantA, wantB, own == null, divide, out float reached, out float2 heights);
            if (r == JointShape.Result.Bend && far) r = JointShape.Stretch(ref sideA, ref sideB, ref nodeA, ref nodeB, usual, usual, true, divide, out reached, out heights);      // at least behind the platforms
            if (r != JointShape.Result.Done) return null;
            a.NewNear = sideA.Near; a.NewFar = sideA.Far; a.Deep = !JointShape.Same(a.Far, a.NewFar); a.NewNode = nodeA;
            b.NewNear = sideB.Near; b.NewFar = sideB.Far; b.Deep = !JointShape.Same(b.Far, b.NewFar); b.NewNode = nodeB;
            Write(a, a.NewNear, a.NewFar, a.NewNode); Write(b, b.NewNear, b.NewFar, b.NewNode);
            NodeGeometry g = EntityManager.GetComponentData<NodeGeometry>(node);
            g.m_Bounds |= nodeA.m_Bounds | nodeB.m_Bounds;
            EntityManager.SetComponentData(node, g);
            Mark(node); Mark(a); Mark(b);

            var j = new Joint { Number = ++m_Number, A = a, B = b, Length = reached, Heights = heights + m_Rails.Over(a.Edge) };
            m_Made[node] = j;
            if (preview) return j;
            bool same = m_Before.TryGetValue(node, out Joint before) && before.A.Same(a) && before.B.Same(b);
            m_Before[node] = j;
            if (!all && !same) Ground.Ask();
            if (!all && Applied(node, a, b) && m_Settled != UnityEngine.Time.frameCount) Later(node);
            return j;
        }

        /// <summary>How many metres of a net the joint has now.</summary>
        private float Gone(Leg l) => math.dot((l.Near.m_Left.a + l.Near.m_Right.a).xz * 0.5f - LineOf(l.Edge, l.AtStart).a.xz, Leave(l.Edge, l.AtStart));

        /// <summary>One of the nets there is under the platforms of a station, and a joint begins at their end.</summary>
        private bool IsEnd(Entity node)
        {
            if (!EntityManager.Exists(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            int n = 0;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (EntityManager.HasComponent<Edge>(e) && !EntityManager.HasComponent<Deleted>(e) && m_Rails.AtStation(e)) n++;
            }
            return n == 1;
        }

        /// <summary>A crossover gets what it needs before a joint at the other end of the net does. "end": the joint is at the end of a station; "past": and trains change over there past its platform.</summary>
        private JointShape.Side SideOf(Leg l, bool own, bool end, bool past)
        {
            Edge ends = EntityManager.GetComponentData<Edge>(l.Edge);
            Entity far = l.AtStart ? ends.m_End : ends.m_Start;
            Switch there = m_Switches.At(far);
            var r = new JointShape.Side(l.Near, l.Far, own || there != null || Quiet(far));
            if (there != null && !m_Made.ContainsKey(far))
            {
                float has = math.distance((l.Far.m_Left.d + l.Far.m_Right.d).xz * 0.5f, EntityManager.GetComponentData<Node>(far).m_Position.xz);
                r.Room = math.max(0f, r.Room - math.max(0f, (math.dot(Leave(l.Edge, !l.AtStart), there.Way) < 0f ? there.Before : there.After) - has));
            }
            if (own) { }
            else if (!m_Rails.AtStation(l.Edge) && end && there == null && (past && m_Made.ContainsKey(far) || m_Rails.PastPlatform(far) > 0f))
            {
                // the next station may need as much of it: half for the one that comes first, then what is left
                float whole = JointShape.Length(l.Near) + JointShape.Length(l.Far);
                r.Room = m_Made.ContainsKey(far) ? math.max(0f, whole - JointShape.Spare) : whole * 0.48f;
            }
            else if (!m_Rails.AtStation(l.Edge)) { if (end && there == null) r.Room = math.max(r.Room, (JointShape.Length(l.Near) + JointShape.Length(l.Far)) * (IsEnd(far) ? 0.48f : Most)); }     // between two stations each end gets its half
            else if (m_Rails.Free(l.Edge, l.AtStart, out float free, out _) && !Site.IsBent(free))
            {
                // the net itself may begin some metres before or behind the node
                r.Line = LineOf(l.Edge, l.AtStart);
                float taken = Gone(l);
                r.Room = float.IsNaN(free) ? 0f : math.min(end ? free - taken : math.max(0f, free - taken), r.Room);
            }
            if (DisplaySystem.OfOther(EntityManager, l.Edge)) r.Room = 0f;     // tracks inside a station of the game or another mod stay where their platforms are
            return r;
        }

        /// <summary>How much of the net behind a station the joint at its end may take when there is another joint at that net's other end.</summary>
        private const float Most = 0.6f;

        /// <summary>The net's own curve, from that end on.</summary>
        private Bezier4x3 LineOf(Entity edge, bool atStart)
        {
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            return atStart ? c : MathUtils.Invert(c);
        }

        private float2 Leave(Entity edge, bool atStart)
        {
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            return math.normalizesafe(atStart ? MathUtils.StartTangent(c).xz : -MathUtils.EndTangent(c).xz);
        }

        /// <summary>There is no such joint there, which would need a part of the nets too.</summary>
        private bool Quiet(Entity node)
        {
            if (!EntityManager.Exists(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return true;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            bool preview = EntityManager.HasComponent<Temp>(node), ours = false;
            Entity one = Entity.Null, two = Entity.Null;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Temp>(e) != preview) continue;
                Entity kind = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                ours |= m_Rails.IsOurs(e);
                if (one == Entity.Null) one = kind; else if (two == Entity.Null) two = kind; else return true;
            }
            return two == Entity.Null || one == two || !ours;
        }

        /// <summary>The way a net leaves the joint.</summary>
        private static float2 Out(Leg l) => math.normalizesafe((MathUtils.Position(l.Near.m_Left, 0.25f) + MathUtils.Position(l.Near.m_Right, 0.25f) - l.Near.m_Left.a - l.Near.m_Right.a).xz);

        /// <summary>How far to the side a track goes that goes on from one net to the other, the one that goes farthest.</summary>
        private float Aside(Leg a, Leg b)
        {
            float2 At(Leg l, float across) => math.lerp(l.Near.m_Left.a, l.Near.m_Right.a, l.AtStart ? across : 1f - across).xz;
            float2 way = math.normalizesafe(Out(b) - Out(a));
            float r = 0f;
            foreach ((float A, float B) t in m_Rails.GoOn(a.Edge, !a.AtStart, b.Edge, !b.AtStart))
            {
                float2 to = At(b, t.B) - At(a, t.A);
                r = math.max(r, math.abs(to.x * way.y - to.y * way.x));
            }
            return r;
        }

        /// <summary>The two nets that meet at a node. False where there are others too, and at nodes that are none of our business.</summary>
        private bool Legs(Entity node, out Leg a, out Leg b)
        {
            a = b = null;
            bool preview = EntityManager.HasComponent<Temp>(node);
            HashSet<Entity> copied = preview ? new HashSet<Entity>() : null;
            Entity at = node, real = preview ? EntityManager.GetComponentData<Temp>(node).m_Original : Entity.Null;
            for (int pass = 0; pass < 2; pass++)
            {
                if (at == Entity.Null || !EntityManager.Exists(at) || !EntityManager.HasBuffer<ConnectedEdge>(at)) break;
                DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(at, true);
                for (int i = 0; i < edges.Length; i++)
                {
                    Entity e = edges[i].m_Edge;
                    if (!EntityManager.Exists(e) || !EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Deleted>(e)) continue;
                    bool temp = EntityManager.HasComponent<Temp>(e);
                    if (temp && !preview) continue;
                    if (temp)
                    {
                        Temp t = EntityManager.GetComponentData<Temp>(e);
                        copied.Add(t.m_Original);
                        if ((t.m_Flags & TempFlags.Delete) != 0) continue;
                    }
                    else if (preview && (EntityManager.HasComponent<Hidden>(e) || copied.Contains(e))) continue;
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    if (ends.m_Start == ends.m_End || ends.m_Start != at && ends.m_End != at) return false;
                    if (b != null) return false;
                    var leg = new Leg { Edge = e, AtStart = ends.m_Start == at, Fixed = pass == 1 };
                    if (a == null) a = leg; else b = leg;
                }
                if (!preview) break;
                at = real;
            }
            if (b == null || a.Fixed || m_Switches.At(node) == null && (!m_Rails.IsOurs(a.Edge) && !m_Rails.IsOurs(b.Edge) && m_Rails.AtStation(a.Edge) == m_Rails.AtStation(b.Edge) || !MayGive(a) || !MayGive(b))) return false;
            if (!Read(a) || !Read(b)) return false;
            if (!b.Fixed) return true;
            // the preview goes on from a joint that stays: from what it was like before it was made longer
            if (!m_Made.TryGetValue(real, out Joint j) || !((j.A.Edge == b.Edge ? j.A : j.B.Edge == b.Edge ? j.B : null) is Leg its)) return false;
            b.Near = its.Near; b.Far = its.Far; b.Node = its.Node;
            return true;
        }

        /// <summary>The joints that are longer now than the game makes them, crossovers with them.</summary>
        internal List<Entity> Longer()
        {
            var r = new List<Entity>();
            foreach (Entity n in m_Made.Keys) if (EntityManager.Exists(n) && !EntityManager.HasComponent<Temp>(n) && !EntityManager.HasComponent<Deleted>(n)) r.Add(n);
            return r;
        }

        internal bool IsSwitch(Entity node) => m_Switches.At(node) != null;

        /// <summary>Tracks along platforms give a joint only what lies before these.</summary>
        private bool MayGive(Leg l) => !m_Rails.AtStation(l.Edge) || m_Rails.Free(l.Edge, l.AtStart, out _, out _);

        /// <summary>
        /// The tracks of a net as they will be with a station whose platforms end at one of its nodes or before it: this joint begins behind them then. Rails on that half of the net
        /// that is next to the node, up to it.
        /// </summary>
        internal List<Bezier4x3> Unjoined(Entity edge, bool atStart)
        {
            var r = new List<Bezier4x3>();
            var l = new Leg { Edge = edge, AtStart = atStart };
            if (!Read(l)) return r;
            Edge ends = EntityManager.GetComponentData<Edge>(edge);
            Leg here = MadeOf(atStart ? ends.m_Start : ends.m_End, edge, out int first), there = MadeOf(atStart ? ends.m_End : ends.m_Start, edge, out int other);
            // as the game made it: what the first of the two joints found there
            Segment near = there != null && there.Deep && (here == null || other < first) ? JointShape.Turn(there.Far) : here != null ? here.Near : l.Near;
            Bezier4x3 line = LineOf(edge, atStart);
            near = JointShape.Extend(near, math.dot((near.m_Left.a + near.m_Right.a).xz * 0.5f - line.a.xz, Leave(edge, atStart)), line);
            foreach ((float across, float up) in m_Rails.Places(edge))
            {
                Bezier4x3 rail = MathUtils.Lerp(near.m_Left, near.m_Right, atStart ? across : 1f - across);
                rail.a.y += up; rail.b.y += up; rail.c.y += up; rail.d.y += up;
                r.Add(rail);
            }
            return r;
        }

        /// <summary>The other half of the net, as it is now.</summary>
        internal List<Bezier4x3> Rest(Entity edge, bool atStart)
        {
            var r = new List<Bezier4x3>();
            var l = new Leg { Edge = edge, AtStart = atStart };
            if (!Read(l)) return r;
            Edge ends = EntityManager.GetComponentData<Edge>(edge);
            Leg here = MadeOf(atStart ? ends.m_Start : ends.m_End, edge, out _);
            Segment far = here != null && here.Deep ? here.Far : l.Far;
            foreach ((float across, float up) in m_Rails.Places(edge))
            {
                Bezier4x3 rail = MathUtils.Lerp(far.m_Left, far.m_Right, atStart ? across : 1f - across);
                rail.a.y += up; rail.b.y += up; rail.c.y += up; rail.d.y += up;
                r.Add(rail);
            }
            return r;
        }

        private Leg MadeOf(Entity node, Entity edge, out int number)
        {
            number = 0;
            if (!m_Made.TryGetValue(node, out Joint j)) return null;
            number = j.Number;
            return j.A.Edge == edge ? j.A : j.B.Edge == edge ? j.B : null;
        }

        private bool Read(Leg l)
        {
            if (!EntityManager.HasComponent<EdgeGeometry>(l.Edge) || !EntityManager.HasComponent<StartNodeGeometry>(l.Edge) || !EntityManager.HasComponent<EndNodeGeometry>(l.Edge)) return false;
            EdgeGeometry g = EntityManager.GetComponentData<EdgeGeometry>(l.Edge);
            l.Near = l.AtStart ? g.m_Start : JointShape.Turn(g.m_End);
            l.Far = l.AtStart ? g.m_End : JointShape.Turn(g.m_Start);
            l.Node = l.AtStart ? EntityManager.GetComponentData<StartNodeGeometry>(l.Edge).m_Geometry : EntityManager.GetComponentData<EndNodeGeometry>(l.Edge).m_Geometry;
            return true;
        }

        private void Write(Leg l, Segment near, Segment far, EdgeNodeGeometry node)
        {
            if (l.Fixed) return;
            EdgeGeometry g = EntityManager.GetComponentData<EdgeGeometry>(l.Edge);
            if (l.AtStart) { g.m_Start = near; g.m_End = far; EntityManager.SetComponentData(l.Edge, new StartNodeGeometry { m_Geometry = node }); }
            else { g.m_End = JointShape.Turn(near); g.m_Start = JointShape.Turn(far); EntityManager.SetComponentData(l.Edge, new EndNodeGeometry { m_Geometry = node }); }
            EntityManager.SetComponentData(l.Edge, g);
        }

        private void Mark(Entity e)
        {
            if (EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e) && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
        }

        /// <summary>A net always together with the nodes at both its ends: these keep what lanes of it they join.</summary>
        private void Mark(Leg l)
        {
            if (l.Fixed || !EntityManager.Exists(l.Edge) || EntityManager.HasComponent<Deleted>(l.Edge) || !EntityManager.HasComponent<Edge>(l.Edge)) return;
            Mark(l.Edge);
            bool temp = EntityManager.HasComponent<Temp>(l.Edge);
            Edge ends = EntityManager.GetComponentData<Edge>(l.Edge);
            foreach (Entity n in new[] { ends.m_Start, ends.m_End }) if (EntityManager.Exists(n) && EntityManager.HasComponent<Temp>(n) == temp) Mark(n);
        }

        /// <summary>How high the rails at a node may be, when it was made longer.</summary>
        public bool Heights(Entity node, out float2 heights)
        {
            heights = 0f;
            if (!m_Made.TryGetValue(node, out Joint j)) return false;
            heights = j.Heights;
            return true;
        }

        // ------------------------------------------------------------ and back again

        /// <summary>The last one first: one that has taken much of a net may have changed what the next one there was made from.</summary>
        private void Undo(List<Entity> nodes)
        {
            nodes.Sort((x, y) => m_Made[y].Number.CompareTo(m_Made[x].Number));
            foreach (Entity n in nodes) Undo(n);
        }

        /// <summary>Gives both nets the shape again that the game made, as far as the game has not made a new one since.</summary>
        private void Undo(Entity node)
        {
            if (!m_Made.TryGetValue(node, out Joint j)) return;
            m_Made.Remove(node);
            Undo(j.A); Undo(j.B);
            Mark(node);
        }

        private void Undo(Leg l)
        {
            if (l.Fixed || !EntityManager.Exists(l.Edge) || EntityManager.HasComponent<Deleted>(l.Edge)) return;
            var now = new Leg { Edge = l.Edge, AtStart = l.AtStart };
            if (!Read(now)) return;
            bool net = JointShape.Same(now.Near, l.NewNear) && (!l.Deep || JointShape.Same(now.Far, l.NewFar)), node = JointShape.Same(now.Node, l.NewNode);
            if (!net && !node) return;
            Write(l, net ? l.Near : now.Near, net && l.Deep ? l.Far : now.Far, node ? l.Node : now.Node);
            Mark(l);
        }

        private void Sweep()
        {
            foreach (Entity n in new List<Entity>(m_Made.Keys)) if (!EntityManager.Exists(n)) m_Made.Remove(n);
        }

        /// <summary>
        /// Before the game works out new shapes: where it is going to, the joints get their first shape back, and all those they share a net with. It takes what it finds there
        /// for what the nets are like, and would make them from what is left of these.
        /// </summary>
        public void Undo()
        {
            if (m_Made.Count == 0 || m_Nodes.IsEmptyIgnoreFilter && m_Edges.IsEmptyIgnoreFilter) return;
            try
            {
                var touched = new HashSet<Entity>();
                using (NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp)) foreach (Entity n in nodes) touched.Add(n);
                using (NativeArray<Entity> edges = m_Edges.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in edges) { Edge ends = EntityManager.GetComponentData<Edge>(e); touched.Add(ends.m_Start); touched.Add(ends.m_End); }
                Back(touched);
            }
            catch (Exception e) { if (!m_Failed) Mod.Log.Error(e, "Could not give the joints of tracks their first shape back"); m_Failed = true; }
        }

        /// <summary>Undoes the joints at these nodes, at the other ends of nets that end there, and all that share a net with one of those.</summary>
        private List<Entity> Back(HashSet<Entity> touched)
        {
            var next = new List<Entity>();
            if (m_Made.Count == 0) return next;
            foreach (Entity n in m_Made.Keys) if (touched.Contains(n) || Beside(n).Exists(touched.Contains)) next.Add(n);
            for (int i = 0; i < next.Count; i++) foreach (Entity n in Beside(next[i])) if (m_Made.ContainsKey(n) && !next.Contains(n)) next.Add(n);
            Undo(new List<Entity>(next));
            return next;
        }

        /// <summary>Is the joint at this node longer than the game makes it?</summary>
        public bool IsLong(Entity node) => m_Made.ContainsKey(node);

        /// <summary>
        /// The game takes all of a joint for its node, and makes no other node there. Those at the ends of these tracks get their first shape back; they are made long again in this same frame, after the
        /// game has looked where new nodes go.
        /// </summary>
        public void Shorten(IEnumerable<Entity> tracks)
        {
            var ends = new HashSet<Entity>();
            foreach (Entity e in tracks) if (EntityManager.Exists(e) && EntityManager.HasComponent<Edge>(e)) { Edge n = EntityManager.GetComponentData<Edge>(e); ends.Add(n.m_Start); ends.Add(n.m_End); }
            ends.RemoveWhere(n => !m_Made.ContainsKey(n));
            if (ends.Count > 0) foreach (Entity n in Back(ends)) m_Often.Remove(n);       // this is not the game making them anew for ever, see Restless
        }

        /// <summary>The nodes at the other ends of the two nets of a joint.</summary>
        private List<Entity> Beside(Entity node)
        {
            var r = new List<Entity>();
            Joint j = m_Made[node];
            foreach (Leg l in new[] { j.A, j.B })
            {
                if (!EntityManager.Exists(l.Edge) || !EntityManager.HasComponent<Edge>(l.Edge)) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(l.Edge);
                r.Add(l.AtStart ? ends.m_End : ends.m_Start);
            }
            return r;
        }

        // ------------------------------------------------------------ keeping quiet

        private const int Window = 90, Often = 45, SettleAfter = 30;
        private readonly Dictionary<Entity, Count> m_Often = new Dictionary<Entity, Count>();
        private readonly HashSet<Entity> m_Left = new HashSet<Entity>(), m_Settle = new HashSet<Entity>();
        private int m_SettleAt, m_Settled = -1;

        private bool Applied(Entity node, Leg a, Leg b) => EntityManager.HasComponent<Applied>(node) || EntityManager.HasComponent<Applied>(a.Edge) || EntityManager.HasComponent<Applied>(b.Edge);

        /// <summary>
        /// The game keeps making this one anew without anybody building there: the ground follows the tracks, something on that ground follows it, and the tracks follow that.
        /// It is left as the game makes it then, until the player changes something there.
        /// </summary>
        private bool Restless(Entity node, Leg a, Leg b)
        {
            if (Applied(node, a, b)) { m_Left.Remove(node); m_Often.Remove(node); return false; }
            if (m_Left.Contains(node)) return true;
            int now = UnityEngine.Time.frameCount;
            m_Often.TryGetValue(node, out Count c);
            if (c.Frames > 0 && c.Last == now) return false;
            if (c.Frames == 0 || now - c.Since > Window) c = new Count { Since = now };
            c.Frames++; c.Last = now;
            m_Often[node] = c;
            if (c.Frames < Often) return false;
            m_Often.Remove(node);
            m_Left.Add(node);
            Mark(node);
            Mod.Log.Warn($"The joint {node.Index}:{node.Version} was made anew by the game in {c.Frames} of {now - c.Since + 1} frames; it stays as the game makes it");
            return true;
        }

        /// <summary>
        /// Once a frame, before the game looks at what has changed. A little after the player has built something its joints are made once more: while they are built they change
        /// several times within a few frames, and the ground under them may be left at what it was in between.
        /// </summary>
        public void Settle()
        {
            if (m_Settle.Count == 0 || UnityEngine.Time.frameCount < m_SettleAt) return;
            m_Settled = UnityEngine.Time.frameCount;
            foreach (Entity n in m_Settle) Again(n);
            m_Settle.Clear();
        }

        /// <summary>After something was built there; see Settle.</summary>
        public void Later(Entity node) { m_Settle.Add(node); m_SettleAt = UnityEngine.Time.frameCount + SettleAfter; }

        /// <summary>Has the game make the place anew, and this after it.</summary>
        /// <summary>
        /// A station was dragged about and has come to rest. While it was in hand the game made the joints at its ends anew in every frame, and that looks like one that finds no rest: those that were
        /// left alone for it get another try. One that really finds none is left again soon after.
        /// </summary>
        public void Calm()
        {
            if (m_Left.Count == 0) return;
            Mod.Log.Info($"{m_Left.Count} joints that were left as the game makes them are looked at again");
            foreach (Entity n in m_Left) Later(n);
            m_Left.Clear();
            m_Often.Clear();
        }

        public void Again(Entity node)
        {
            if (!EntityManager.Exists(node) || EntityManager.HasComponent<Deleted>(node) || EntityManager.HasComponent<Temp>(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) return;
            var edges = new List<Entity>();
            DynamicBuffer<ConnectedEdge> all = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < all.Length; i++) if (!EntityManager.HasComponent<Temp>(all[i].m_Edge)) edges.Add(all[i].m_Edge);
            Mark(node);
            foreach (Entity e in edges) Mark(new Leg { Edge = e });
        }
    }

    /// <summary>Right before the game works out the shapes of nets that have changed.</summary>
    public partial class JointUndoSystem : GameSystemBase
    {
        private JointShapeSystem m_Joints;

        protected override void OnCreate() { base.OnCreate(); m_Joints = World.GetOrCreateSystemManaged<JointShapeSystem>(); }

        protected override void OnUpdate() => m_Joints.Undo();

        /// <summary>
        /// Before all others that stand before the game's own system, whichever mod was loaded first: one of them may work out the shapes in the place of the game (Node Controller does), and would
        /// take the long joints for what the nets are like.
        /// </summary>
        public static void Register(UpdateSystem update)
        {
            try
            {
                MethodInfo put = typeof(UpdateSystem).GetMethod("Register", BindingFlags.NonPublic | BindingFlags.Instance, null,
                    new[] { typeof(int), typeof(ComponentSystemBase), typeof(ComponentSystemBase), typeof(SystemUpdatePhase) }, null);
                if (put != null)
                {
                    // those of mods are at -1000000 and a little more
                    put.Invoke(update, new object[] { -2000000, update.World.GetOrCreateSystemManaged<JointUndoSystem>(), update.World.GetOrCreateSystemManaged<GeometrySystem>(), SystemUpdatePhase.Modification4 });
                    return;
                }
                Mod.Log.Warn("The game does not keep the order of its systems as it did; joints of tracks may come out wrong together with mods that work out the shapes of nets");
            }
            catch (Exception e) { Mod.Log.Warn(e, "Could not put the joints of tracks before other mods"); }
            update.UpdateBefore<JointUndoSystem, GeometrySystem>(SystemUpdatePhase.Modification4);
        }
    }

    /// <summary>
    /// Has the game draw the fine ground around the camera anew once joints have changed, as it does when the camera has gone far. It keeps that ground at several degrees of
    /// fineness and after a change draws only the part of it that the nets say, which leaves patches of what was there before.
    /// Runs before TerrainSystem in the same phase.
    /// </summary>
    public partial class JointGroundSystem : GameSystemBase
    {
        private const int After = 15;
        private const float Between = 2f;       // seconds

        private TerrainSystem m_Ground;
        private FieldInfo m_Ranges;
        private int m_At = -1;
        private float m_Last = float.MinValue;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Ground = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Ranges = typeof(TerrainSystem).GetField("m_CascadeRanges", BindingFlags.NonPublic | BindingFlags.Instance);
            if (m_Ranges?.FieldType != typeof(float4[])) { m_Ranges = null; Mod.Log.Warn("The game does not keep its ground as it did; patches under joints of tracks may stay until the camera has been far away"); }
        }

        public void Ask() => m_At = UnityEngine.Time.frameCount + After;

        protected override void OnGamePreload(Purpose purpose, GameMode mode) { base.OnGamePreload(purpose, mode); m_At = -1; }

        protected override void OnUpdate()
        {
            if (m_At < 0 || UnityEngine.Time.frameCount < m_At || UnityEngine.Time.realtimeSinceStartup - m_Last < Between) return;
            m_At = -1;
            m_Last = UnityEngine.Time.realtimeSinceStartup;
            if (m_Ranges == null || m_Ground.freezeCascadeUpdates) return;
            int first = TerrainSystem.baseLod + 1;
            if (m_Ranges.GetValue(m_Ground) is float4[] ranges && first > 0) for (int i = first; i < ranges.Length; i++) ranges[i] = default;
        }
    }
}
