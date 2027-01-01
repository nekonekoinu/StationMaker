using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>Finds the way along existing tracks between two points and checks what kind of track it is.</summary>
    public sealed class TrackPath
    {
        public enum Kind { NoTrack, OfBuilding, Other, Fine }

        public struct Point { public Entity Edge; public float T; public float3 Position; }

        private const float MaxSearch = 700f;

        private readonly EntityManager m_Entities;

        public TrackPath(EntityManager entities) { m_Entities = entities; }

        private bool IsTrackEdge(Entity e)
        {
            if (!m_Entities.Exists(e) || !m_Entities.HasComponent<Edge>(e) || !m_Entities.HasComponent<Curve>(e) || m_Entities.HasComponent<Deleted>(e) || m_Entities.HasComponent<Temp>(e) || !m_Entities.HasComponent<PrefabRef>(e)) return false;
            Entity prefab = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
            return m_Entities.HasComponent<NetData>(prefab) && (m_Entities.GetComponentData<NetData>(prefab).m_RequiredLayers & Rail.Any) != 0;
        }

        /// <summary>From the middle of its net to the outermost track, on the way that Find gave last. All tracks of a net belong to a station on it.</summary>
        public float Half { get; private set; }

        /// <summary>The nodes on the way that Find gave last, and how far from its beginning they are.</summary>
        public readonly List<(Entity Node, float At)> Nodes = new List<(Entity, float)>();
        /// <summary>The tracks on that way: one before each of the nodes, and the last one.</summary>
        private readonly List<Entity> m_Edges = new List<Entity>();

        /// <summary>Single and double tracks can be used, and nets with more tracks side by side.</summary>
        public Kind Check(Entity edge) => Check(edge, out _);

        private Kind Check(Entity edge, out float half)
        {
            half = 0f;
            if (!IsTrackEdge(edge)) return Kind.NoTrack;
            if (DisplaySystem.OfOther(m_Entities, edge)) return Kind.OfBuilding;
            List<float> at = NetTracks.Across(m_Entities, edge);
            half = NetTracks.Half(at);
            return at.Count > 0 ? Kind.Fine : Kind.Other;
        }

        private Kind Seen(Entity edge)
        {
            Kind kind = Check(edge, out float half);
            Half = math.max(Half, half);
            return kind;
        }

        /// <summary>The place on a track nearest to where the cursor points; a node gives the end of one of its tracks.</summary>
        public bool TryPoint(Entity hit, float3 position, out Point point)
        {
            point = default;
            Entity best = Entity.Null;
            float nearest = float.MaxValue;
            void Consider(Entity e)
            {
                if (!IsTrackEdge(e)) return;
                float d = MathUtils.Distance(m_Entities.GetComponentData<Curve>(e).m_Bezier.xz, position.xz, out _);
                if (d < nearest) { nearest = d; best = e; }
            }
            Consider(hit);
            if (best == Entity.Null && m_Entities.HasBuffer<ConnectedEdge>(hit))
            {
                DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(hit, true);
                for (int i = 0; i < edges.Length; i++) Consider(edges[i].m_Edge);
            }
            if (best == Entity.Null) return false;
            Bezier4x3 curve = m_Entities.GetComponentData<Curve>(best).m_Bezier;
            MathUtils.Distance(curve.xz, position.xz, out float t);
            point = new Point { Edge = best, T = math.saturate(t), Position = MathUtils.Position(curve, math.saturate(t)) };
            return true;
        }

        private struct Step { public Entity Edge, Node; public float Length; public int Before; }    // reached Node by going along Edge

        /// <summary>The track from a to b as curves running that way. False when the two are not connected by a smooth way.</summary>
        public bool Find(Point a, Point b, List<Bezier4x3> way, out Entity junction, out Kind worst)
        {
            way.Clear();
            Nodes.Clear();
            m_Edges.Clear();
            junction = Entity.Null;
            worst = Kind.Fine;
            Half = 0f;
            if (!IsTrackEdge(a.Edge) || !IsTrackEdge(b.Edge)) return false;
            if (a.Edge == b.Edge)
            {
                Add(way, a.Edge, a.T, b.T);
                m_Edges.Add(a.Edge);
                worst = Seen(a.Edge);
                return way.Count > 0;
            }
            var steps = new List<Step>();
            var open = new List<int>();
            var done = new HashSet<(Entity, Entity)>();
            Edge first = m_Entities.GetComponentData<Edge>(a.Edge);
            Bezier4x3 from = m_Entities.GetComponentData<Curve>(a.Edge).m_Bezier;
            void Reach(Entity edge, Entity node, float length, int before)
            {
                if (length > MaxSearch || done.Contains((edge, node))) return;
                steps.Add(new Step { Edge = edge, Node = node, Length = length, Before = before });
                open.Add(steps.Count - 1);
            }
            Reach(a.Edge, first.m_End, MathUtils.Length(from.xz, new Bounds1(a.T, 1f)), -1);
            Reach(a.Edge, first.m_Start, MathUtils.Length(from.xz, new Bounds1(0f, a.T)), -1);
            int last = -1;
            float best = float.MaxValue;
            while (open.Count > 0)
            {
                int o = 0;
                for (int i = 1; i < open.Count; i++) if (steps[open[i]].Length < steps[open[o]].Length) o = i;
                int at = open[o];
                open.RemoveAt(o);
                Step s = steps[at];
                if (s.Length >= best) break;
                if (!done.Add((s.Edge, s.Node)) || !m_Entities.HasBuffer<ConnectedEdge>(s.Node)) continue;
                float2 inward = Leaving(s.Edge, s.Node);
                DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(s.Node, true);
                for (int i = 0; i < edges.Length; i++)
                {
                    Entity e = edges[i].m_Edge;
                    if (e == s.Edge || !IsTrackEdge(e)) continue;
                    Edge ends = m_Entities.GetComponentData<Edge>(e);
                    if (ends.m_Start != s.Node && ends.m_End != s.Node) continue;
                    if (math.dot(inward, Leaving(e, s.Node)) > -0.95f) continue;    // trains do not turn that sharply
                    Bezier4x3 c = m_Entities.GetComponentData<Curve>(e).m_Bezier;
                    bool forward = ends.m_Start == s.Node;
                    if (e == b.Edge)
                    {
                        float total = s.Length + MathUtils.Length(c.xz, forward ? new Bounds1(0f, b.T) : new Bounds1(b.T, 1f));
                        if (total < best) { best = total; last = at; }
                    }
                    else Reach(e, forward ? ends.m_End : ends.m_Start, s.Length + MathUtils.Length(c.xz), at);
                }
            }
            if (last < 0) return false;

            var order = new List<Step>();
            for (int i = last; i >= 0; i = steps[i].Before) order.Add(steps[i]);
            order.Reverse();
            for (int i = 0; i < order.Count; i++)
            {
                bool forward = m_Entities.GetComponentData<Edge>(order[i].Edge).m_End == order[i].Node;
                Add(way, order[i].Edge, i == 0 ? a.T : forward ? 0f : 1f, forward ? 1f : 0f);
                Nodes.Add((order[i].Node, order[i].Length));
                m_Edges.Add(order[i].Edge);
                if (junction == Entity.Null && Branches(order[i].Node)) junction = order[i].Node;
                Worse(ref worst, Seen(order[i].Edge));
            }
            Add(way, b.Edge, m_Entities.GetComponentData<Edge>(b.Edge).m_Start == order[order.Count - 1].Node ? 0f : 1f, b.T);
            Worse(ref worst, Seen(b.Edge));
            m_Edges.Add(b.Edge);
            Unfold(way);
            return way.Count > 0;
        }

        /// <summary>Tracks can overlap where they meet, see Joints.</summary>
        private static void Unfold(List<Bezier4x3> way)
        {
            var points = new List<System.Numerics.Vector3>(way.Count * 4);
            foreach (Bezier4x3 c in way) foreach (float3 p in new[] { c.a, c.b, c.c, c.d }) points.Add(new System.Numerics.Vector3(p.x, p.y, p.z));
            if (Joints.Unfold(points) == 0) return;
            way.Clear();
            float3 G(int i) => new float3(points[i].X, points[i].Y, points[i].Z);
            for (int i = 0; i + 3 < points.Count; i += 4) way.Add(new Bezier4x3(G(i), G(i + 1), G(i + 2), G(i + 3)));
        }

        /// <summary>From a point along the track, straight on over its nodes; it stops well before a switch and where the track ends or changes its kind.</summary>
        public Point Walk(Point p, bool forward, float far)
        {
            const float clear = 14f;
            for (int i = 0; i < 40; i++)
            {
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(p.Edge).m_Bezier;
                Edge ends = m_Entities.GetComponentData<Edge>(p.Edge);
                Entity node = forward ? ends.m_End : ends.m_Start, next = Entity.Null;
                float left = MathUtils.Length(c.xz, forward ? new Bounds1(p.T, 1f) : new Bounds1(0f, p.T));
                bool branches = Branches(node);
                if (!branches && m_Entities.HasBuffer<ConnectedEdge>(node))
                {
                    DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
                    for (int j = 0; j < edges.Length; j++)
                    {
                        Entity e = edges[j].m_Edge;
                        if (e == p.Edge || Check(e) != Kind.Fine) continue;
                        Edge its = m_Entities.GetComponentData<Edge>(e);
                        if (its.m_Start != node && its.m_End != node || math.dot(Leaving(p.Edge, node), Leaving(e, node)) > -0.95f) continue;
                        next = e;
                    }
                }
                if (next == Entity.Null || left >= far)
                {
                    float go = math.min(far, math.max(0f, left - (branches ? clear : 0f)));
                    p.T = Along(c, p.T, forward, go);
                    p.Position = MathUtils.Position(c, p.T);
                    return p;
                }
                far -= left;
                forward = m_Entities.GetComponentData<Edge>(next).m_Start == node;
                p = new Point { Edge = next, T = forward ? 0f : 1f, Position = m_Entities.GetComponentData<Node>(node).m_Position };
            }
            return p;
        }

        /// <summary>How far before a node a station ends, see TrackCuts.Beyond, and how near one it may not end elsewhere.</summary>
        public const float BeforeNode = 0.5f, NearNode = 12.5f;

        /// <summary>How near a node of this track no other one can be made: the game takes the one that is there for any place within half the width of the track, which is far for several tracks laid as one.</summary>
        public static float Near(EntityManager entities, Entity edge)
        {
            Entity made = entities.HasComponent<PrefabRef>(edge) ? entities.GetComponentData<PrefabRef>(edge).m_Prefab : Entity.Null;
            return entities.HasComponent<NetGeometryData>(made) ? math.max(NearNode, entities.GetComponentData<NetGeometryData>(made).m_DefaultWidth / 2f + 1f) : NearNode;
        }
        public float Near(Entity edge) => Near(m_Entities, edge);

        /// <summary>In a cutting: the least from a new node to one that is there, see TrackCuts, for a track with this Near.</summary>
        public static float Needs(float near) => math.max(LeastPiece, near - BeforeNode);
        public const float LeastPiece = 12f;

        /// <summary>
        /// An end of a station that would lie close to a node of the track is moved there, or far enough from it for a node of its own when the track
        /// ends or branches there. "inward": the station lies in the track's own direction from this end. "only": other nodes do not matter, and it is only moved to one of these.
        /// </summary>
        public Point AtNode(Point p, bool inward, System.Func<Entity, bool> only = null)
        {
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(p.Edge).m_Bezier;
            Edge ends = m_Entities.GetComponentData<Edge>(p.Edge);
            float before = MathUtils.Length(c.xz, new Bounds1(0f, p.T)), after = MathUtils.Length(c.xz, new Bounds1(p.T, 1f));
            float outer = inward ? before : after, inner = inward ? after : before, near = only == null ? Near(p.Edge) : NearNode;
            Entity behind = inward ? ends.m_Start : ends.m_End, ahead = inward ? ends.m_End : ends.m_Start;
            if (outer < near && outer <= inner && (only == null || only(behind) && GoesOn(p.Edge, behind)))
            {
                if (!GoesOn(p.Edge, behind)) return Walk(p, inward, near + 0.1f - outer);
                if (outer + inner < BeforeNode * 2f) return p;
                p.T = Along(c, inward ? 0f : 1f, inward, BeforeNode);
                p.Position = MathUtils.Position(c, p.T);
                return p;
            }
            return inner < near && GoesOn(p.Edge, ahead) && (only == null || only(ahead)) ? Walk(p, inward, inner + BeforeNode) : p;
        }

        /// <summary>
        /// Where an end of a station in a cutting can be moved to when it lies close to a node: to what AtNode says, which comes first, to the nodes on both sides, or just far enough
        /// from these; and where it is now, which comes last.
        /// </summary>
        public List<Point> Places(Point p, bool inward)
        {
            var r = new List<Point>();
            void Put(Point q) { foreach (Point o in r) if (math.distance(o.Position.xz, q.Position.xz) < 0.02f) return; r.Add(q); }
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(p.Edge).m_Bezier;
            Edge ends = m_Entities.GetComponentData<Edge>(p.Edge);
            float before = MathUtils.Length(c.xz, new Bounds1(0f, p.T)), after = MathUtils.Length(c.xz, new Bounds1(p.T, 1f));
            float outer = inward ? before : after, inner = inward ? after : before, near = Near(p.Edge);
            Entity behind = inward ? ends.m_Start : ends.m_End, ahead = inward ? ends.m_End : ends.m_Start;
            Point On(float t) => new Point { Edge = p.Edge, T = t, Position = MathUtils.Position(c, t) };
            Put(AtNode(p, inward));
            if (outer < near)
            {
                if (outer + inner > BeforeNode * 2f && GoesOn(p.Edge, behind)) Put(On(Along(c, inward ? 0f : 1f, inward, BeforeNode)));
                Put(Walk(p, inward, near + 0.1f - outer));
                Put(Walk(p, inward, near + 0.01f - outer));     // between two nodes there can be room for one within a few centimetres only
            }
            if (inner < near * 2f && GoesOn(p.Edge, ahead)) Put(Walk(p, inward, inner + BeforeNode));
            if (inner < near)
            {
                float back = Needs(near) - BeforeNode - inner;       // the new node lies behind the end
                foreach (float more in new[] { 0.1f, 0.01f }) if (back + more > 0f && back + more < outer) Put(On(Along(c, p.T, !inward, back + more)));
            }
            Put(p);
            return r;
        }

        /// <summary>A node on the way, or the next one before or behind it: where it is, from the beginning of the way; Near of the tracks that lead to it and on from it; and whether the track goes on straight there.</summary>
        public struct Joint { public float At, Before, After; public bool On; }

        /// <summary>The nodes of the way from a to b that Find gave last, and the next ones outside.</summary>
        public void Around(Point a, Point b, List<Bezier4x3> way, List<Joint> to)
        {
            to.Clear();
            if (way.Count == 0) return;
            float sum = 0f;
            var sums = new List<float>();
            foreach (Bezier4x3 c in way) sums.Add(sum += MathUtils.Length(c.xz));
            void Outside(Point p, bool end)
            {
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(p.Edge).m_Bezier;
                Edge ends = m_Entities.GetComponentData<Edge>(p.Edge);
                bool forward = math.dot(MathUtils.Tangent(c, p.T).xz, end ? MathUtils.EndTangent(way[way.Count - 1]).xz : MathUtils.StartTangent(way[0]).xz) > 0f == end;     // to the end of its own track
                float far = MathUtils.Length(c.xz, forward ? new Bounds1(p.T, 1f) : new Bounds1(0f, p.T)), near = Near(p.Edge);
                to.Add(new Joint { At = end ? sum + far : -far, Before = near, After = near, On = GoesOn(p.Edge, forward ? ends.m_End : ends.m_Start) });
            }
            Outside(a, false);
            for (int i = 0; i < Nodes.Count; i++)
                to.Add(new Joint { At = way.Count == Nodes.Count + 1 ? sums[i] : Nodes[i].At, Before = Near(m_Edges[i]), After = Near(m_Edges[i + 1]), On = !Branches(Nodes[i].Node) });
            Outside(b, true);
        }

        /// <summary>Can a station in a cutting end at this place of the way: at a node, or where one can be made behind it? "end": its end, else its start.</summary>
        public static bool Room(List<Joint> joints, float at, bool end)
        {
            float cut = at + (end ? BeforeNode : -BeforeNode);
            foreach (Joint j in joints) if (j.On && math.abs(j.At - cut) < 0.05f) return true;
            foreach (Joint j in joints) if (math.abs(j.At - cut) < Needs(cut < j.At ? j.Before : j.After)) return false;
            return true;
        }

        /// <summary>One more track of a kind that stations can be on goes on straight there.</summary>
        private bool GoesOn(Entity edge, Entity node)
        {
            if (Branches(node) || !m_Entities.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (e == edge || Check(e) != Kind.Fine) continue;
                Edge its = m_Entities.GetComponentData<Edge>(e);
                if ((its.m_Start == node || its.m_End == node) && math.dot(Leaving(edge, node), Leaving(e, node)) <= -0.95f) return true;
            }
            return false;
        }

        /// <summary>The place so many metres farther on a curve.</summary>
        internal static float Along(Bezier4x3 c, float t, bool forward, float far)
        {
            float a = 0f, b = forward ? 1f - t : t;
            for (int i = 0; i < 20; i++)
            {
                float m = (a + b) / 2f;
                if (MathUtils.Length(c.xz, forward ? new Bounds1(t, t + m) : new Bounds1(t - m, t)) < far) a = m; else b = m;
            }
            return math.saturate(forward ? t + b : t - b);
        }

        /// <summary>Is the point at most this far from the end of a track that goes no farther? Then it is moved there.</summary>
        public bool DeadEnd(ref Point p, float near)
        {
            if (!IsTrackEdge(p.Edge)) return false;
            Edge ends = m_Entities.GetComponentData<Edge>(p.Edge);
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(p.Edge).m_Bezier;
            for (int side = 0; side < 2; side++)
            {
                Entity node = side == 0 ? ends.m_End : ends.m_Start;
                if (Ends(node) != 1 || MathUtils.Length(c.xz, side == 0 ? new Bounds1(p.T, 1f) : new Bounds1(0f, p.T)) > near) continue;
                p.T = side == 0 ? 1f : 0f;
                p.Position = side == 0 ? c.d : c.a;
                return true;
            }
            return false;
        }

        private static void Worse(ref Kind worst, Kind k) { if (k < worst) worst = k; }

        /// <summary>Direction in which a track leaves a node.</summary>
        private float2 Leaving(Entity edge, Entity node)
        {
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(edge).m_Bezier;
            return math.normalizesafe(m_Entities.GetComponentData<Edge>(edge).m_Start == node ? MathUtils.StartTangent(c).xz : -MathUtils.EndTangent(c).xz);
        }

        /// <summary>More than two roads or tracks end at the node: a switch or a crossing.</summary>
        public bool Branches(Entity node) => Ends(node) > 2;

        /// <summary>How many roads and tracks end at the node.</summary>
        private int Ends(Entity node)
        {
            if (!m_Entities.HasBuffer<ConnectedEdge>(node)) return 0;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            int n = 0;
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (!m_Entities.HasComponent<Edge>(e) || m_Entities.HasComponent<Deleted>(e) || m_Entities.HasComponent<Temp>(e)) continue;
                Edge ends = m_Entities.GetComponentData<Edge>(e);
                if (ends.m_Start == node || ends.m_End == node) n++;
            }
            return n;
        }

        private void Add(List<Bezier4x3> way, Entity edge, float from, float to)
        {
            if (math.abs(to - from) < 1e-4f) return;
            Bezier4x3 c = MathUtils.Cut(m_Entities.GetComponentData<Curve>(edge).m_Bezier, new Bounds1(math.min(from, to), math.max(from, to)));
            way.Add(to < from ? MathUtils.Invert(c) : c);
        }
    }
}
