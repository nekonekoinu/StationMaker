using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// The game takes the paths of a building to the height of the building's own lot whenever the ground near them changes, however far away
    /// they lie (GroundHeightSystem): on a slope the path of a second entrance ended up 15 m below the ground, which was then dug out down to
    /// it. Paths whose nodes have an Elevation are left alone, by which the game marks what is fixed to a building; at 0 it is a path on the
    /// ground all the same. New stations order such paths that way; this looks after them and mends those of stations placed before 0.29.1.
    /// It has to be 0: the game itself takes the height above the building's lot for a height above the ground, makes a bridge of the path (0.29.1
    /// and 0.30.0) and digs the ground under it away.
    /// </summary>
    public sealed class OwnGround
    {
        /// <summary>The two ends of a path in the map.</summary>
        public struct Ends { public float3 A, D; }

        private readonly EntityManager m_Entities;

        /// <summary>How many of the paths looked at last were bridges.</summary>
        public int Bridges { get; private set; }

        public OwnGround(World world) { m_Entities = world.EntityManager; }

        /// <summary>
        /// The paths of a placed station whose height is known from its record: those of further entrances, and those on the other side of a
        /// cutting or a small station. What is not known is how the ground was behind a hall; there the game's height is good enough.
        /// </summary>
        public static List<Ends> Known(StationShape shape)
        {
            var r = new List<Ends>();
            if (shape.Sections.Count == 1 && shape.Flanks == 0 && shape.Dress?.Classic?.HasDoors != true && !(shape.Cross != null && (shape.Cross.Kept.Gates.Count > 0 || shape.Cross.Kept.Far != null || shape.Cross.Kept.Lobby != null && shape.Cross.Kept.Clear || shape.Cross.Kept.Ending != null)) && !(shape.Back && (shape.GateLot || shape.Cut != null))) return r;
            var ways = new Walkways(shape);
            for (int i = 1; i < ways.Paths.Count; i++)
                if (i >= (shape.Back ? 2 : 1) || shape.GateLot || shape.Cut != null) r.Add(new Ends { A = Working.F(ways.ToMap(ways.Paths[i].A)), D = Working.F(ways.ToMap(ways.Paths[i].D)) });
            return r;
        }

        /// <summary>
        /// Puts the paths back to their heights where they are farther off than allowed, and fixes them there. The ones that are fixed already
        /// keep theirs. Returns how many had to be changed; the largest difference goes to <paramref name="off"/>.
        /// </summary>
        public int Hold(Entity building, List<Ends> wanted, float allowed, bool again, out int found, out float off)
        {
            found = 0;
            off = 0f;
            Bridges = 0;
            int changed = 0;
            if (wanted.Count == 0 || !m_Entities.Exists(building) || !m_Entities.HasBuffer<SubNet>(building)) return 0;
            var paths = new List<Entity>();
            DynamicBuffer<SubNet> nets = m_Entities.GetBuffer<SubNet>(building, true);
            for (int i = 0; i < nets.Length; i++)
            {
                Entity n = nets[i].m_SubNet;
                if (m_Entities.Exists(n) && m_Entities.HasComponent<Edge>(n) && m_Entities.HasComponent<Curve>(n) && !m_Entities.HasComponent<Deleted>(n)) paths.Add(n);
            }
            foreach (Ends w in wanted)
                foreach (Entity path in paths)
                {
                    Edge ends = m_Entities.GetComponentData<Edge>(path);
                    if (!m_Entities.HasComponent<Node>(ends.m_Start) || !m_Entities.HasComponent<Node>(ends.m_End)) continue;
                    float3 s = m_Entities.GetComponentData<Node>(ends.m_Start).m_Position, e = m_Entities.GetComponentData<Node>(ends.m_End).m_Position;
                    bool forward = Same(s, w.A) && Same(e, w.D);
                    if (!forward && !(Same(s, w.D) && Same(e, w.A))) continue;
                    found++;
                    bool held = m_Entities.HasComponent<Elevation>(ends.m_Start) && m_Entities.HasComponent<Elevation>(ends.m_End);
                    bool bridge = High(ends.m_Start) || High(ends.m_End) || High(path);
                    if (bridge) Bridges++;
                    if (held && !again && !bridge) break;
                    float2 height = forward ? new float2(w.A.y, w.D.y) : new float2(w.D.y, w.A.y);
                    // where the player has joined something, both stay where they are
                    if (Joined(ends.m_Start, path)) height.x = s.y;
                    if (Joined(ends.m_End, path)) height.y = e.y;
                    float most = math.cmax(math.abs(height - new float2(s.y, e.y)));
                    if (most <= allowed && (held || !again) && !bridge) break;
                    if (most <= allowed && !again) height = new float2(s.y, e.y);
                    off = math.max(off, math.cmax(math.abs(height - new float2(s.y, e.y))));
                    Move(ends.m_Start, height.x);
                    Move(ends.m_End, height.y);
                    Curve c = m_Entities.GetComponentData<Curve>(path);
                    c.m_Bezier.a.y = height.x;
                    c.m_Bezier.b.y = math.lerp(height.x, height.y, 1f / 3f);
                    c.m_Bezier.c.y = math.lerp(height.x, height.y, 2f / 3f);
                    c.m_Bezier.d.y = height.y;
                    c.m_Length = MathUtils.Length(c.m_Bezier);
                    m_Entities.SetComponentData(path, c);
                    Fix(path);
                    foreach (Entity node in new[] { ends.m_Start, ends.m_End })
                    {
                        Refresh(node);
                        if (!m_Entities.HasBuffer<ConnectedEdge>(node)) continue;
                        using NativeArray<ConnectedEdge> beside = m_Entities.GetBuffer<ConnectedEdge>(node, true).ToNativeArray(Allocator.Temp);
                        foreach (ConnectedEdge b in beside)
                        {
                            if (!m_Entities.Exists(b.m_Edge) || !m_Entities.HasComponent<Edge>(b.m_Edge)) continue;
                            Refresh(b.m_Edge);
                            Edge other = m_Entities.GetComponentData<Edge>(b.m_Edge);
                            Refresh(other.m_Start);
                            Refresh(other.m_End);
                        }
                    }
                    Refresh(path);
                    changed++;
                    break;
                }
            return changed;
        }

        private bool High(Entity e) => m_Entities.HasComponent<Elevation>(e) && math.any(m_Entities.GetComponentData<Elevation>(e).m_Elevation != 0f);

        private static bool Same(float3 a, float3 b) => math.distance(a.xz, b.xz) < 0.5f;

        /// <summary>Does another road or path end here, too?</summary>
        private bool Joined(Entity node, Entity path)
        {
            if (!m_Entities.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (e == path || !m_Entities.Exists(e) || !m_Entities.HasComponent<Edge>(e) || m_Entities.HasComponent<Deleted>(e)) continue;
                Edge ends = m_Entities.GetComponentData<Edge>(e);
                if (ends.m_Start == node || ends.m_End == node) return true;
            }
            return false;
        }

        private void Move(Entity node, float height)
        {
            Node n = m_Entities.GetComponentData<Node>(node);
            n.m_Position.y = height;
            m_Entities.SetComponentData(node, n);
            Fix(node);
        }

        private void Fix(Entity e)
        {
            if (m_Entities.HasComponent<Elevation>(e)) m_Entities.SetComponentData(e, default(Elevation)); else m_Entities.AddComponentData(e, default(Elevation));
        }

        private void Refresh(Entity e)
        {
            if (m_Entities.Exists(e) && !m_Entities.HasComponent<Updated>(e) && !m_Entities.HasComponent<Deleted>(e)) m_Entities.AddComponent<Updated>(e);
        }
    }
}
