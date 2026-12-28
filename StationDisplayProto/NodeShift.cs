using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Elevation = Game.Net.Elevation;
using Node = Game.Net.Node;
using SubObject = Game.Objects.SubObject;

namespace StationDisplayProto
{
    // Where the platforms end a little beyond a node there is no room for one more. When that node only joins two pieces of the same track, as the game makes one every 200 m, it is taken along
    // to the end of the platforms instead: the piece in the station gets longer, the one outside shorter by as much, and the track lies where it was.
    public sealed partial class TrackCuts
    {
        private const float MostOff = 0.06f;        // the longer piece runs no farther than that from where the two ran
        private const float MostLength = 1.07f;     // of what the game allows for a piece; it objects from 1.1 on

        /// <summary>Moves such nodes of the tracks under this station to the ends of its platforms. Returns how many; the game needs a few frames for it then.</summary>
        public int Shift(StationShape shape, SwitchRecords switches, DisplaySystem display)
        {
            int moved = 0;
            var survey = new Survey(shape.Line);
            // nodes that were made for the ends of other stations stay there
            var others = new List<(Survey Line, float Wide, float Z0, float Z1)>();
            foreach (StationShape o in display.Standing())
                foreach (StationShape at in new[] { o, o.Cross?.Lower })
                    if (at != null && at.Name != shape.Name && math.distance(new float2(at.Line.Origin.X, at.Line.Origin.Z), new float2(shape.Line.Origin.X, shape.Line.Origin.Z)) < 1500f) others.Add((new Survey(at.Line), Survey.Half(at.Plan), at.Line.Z0, at.Line.Z1));
            // the ways inside this station are parts of it
            bool OfThis(Entity e) { for (int i = 0; i < 8; i++) { if (display.IsOurs(e)) return display.ShapeOf(e) is StationShape of && (of.Name == shape.Name || of.Cross?.Lower?.Name == shape.Name); if (!m_Entities.HasComponent<Owner>(e)) return false; e = m_Entities.GetComponentData<Owner>(e).m_Owner; if (!m_Entities.Exists(e)) return false; } return false; }
            // one that lies under the platforms for a few metres only does not count as under them: from the others on
            var tracks = new List<Entity>(m_Site.TracksUnder(shape, true));
            foreach (Entity under in tracks.ToArray())
            {
                if (!m_Entities.HasComponent<Edge>(under)) continue;
                Edge ends = m_Entities.GetComponentData<Edge>(under);
                foreach (Entity node in new[] { ends.m_Start, ends.m_End }) if (Lone(node, under, out Entity next) && !tracks.Contains(next)) tracks.Add(next);
            }
            foreach (Entity track in tracks)
                foreach (bool far in new[] { false, true })
                {
                    if (!Movable(shape, survey, track, far, switches, out Slide s)) continue;
                    float3 node = m_Entities.GetComponentData<Node>(s.Node).m_Position;
                    if (others.Exists(o => o.Line.Locate(N(node), out float x, out _, out float z, 40f) && math.abs(x) < o.Wide && math.min(math.abs(z - o.Z0), math.abs(z - o.Z1)) < 3f))
                    {
                        Mod.Log.Info($"The node {s.Node.Index} is not moved to the end of the platforms: it is at the end of another station");
                        continue;
                    }
                    if (s.High && m_Site.Crosses(new[] { s.InnerLine, s.OuterLine }, HalfWidth(s.Inner) + 1f, e => e == s.Inner || e == s.Outer || OfThis(e)))
                    {
                        Mod.Log.Info($"The node {s.Node.Index} is not moved to the end of the platforms: something lies under the track there, and its columns would move too");
                        continue;
                    }
                    moved++;
                    Apply(s);
                }
            return moved;
        }

        private float HalfWidth(Entity track) => m_Entities.GetComponentData<NetGeometryData>(m_Entities.GetComponentData<PrefabRef>(track).m_Prefab).m_DefaultWidth / 2f;

        /// <summary>Inner: the piece in the station, Outer: the one beyond the node. Both curves as they are to be.</summary>
        private struct Slide { public Entity Inner, Outer, Node; public Bezier4x3 InnerLine, OuterLine; public float3 At; public quaternion Turn; public float2? Elevation; public float By; public bool High; }

        private bool Movable(StationShape shape, Survey survey, Entity outer, bool far, SwitchRecords switches, out Slide s)
        {
            s = default;
            if (!Plain(outer)) return false;
            Edge ends = m_Entities.GetComponentData<Edge>(outer);
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(outer).m_Bezier;
            bool Along(float3 p, out float z) => survey.Locate(N(p), out _, out _, out z, 60f);
            float place = far ? shape.Line.Z1 + Beyond : shape.Line.Z0 - Beyond, way = far ? 1f : -1f;
            // the far end may lie so far aside that it cannot be told where it is: it is outside then
            bool Inside(float3 p) => Along(p, out float z) && (z - place) * way < 0f;
            bool starts = Inside(c.a);      // the node in the station is its start
            if (starts == Inside(c.d)) return false;
            // not where the platforms were built along the rails of a joint
            float2 free = shape.Cut != null ? 0f : m_Site.Free(shape, outer);
            if (Site.IsBent(starts ? free.y : free.x)) return false;

            Entity node = starts ? ends.m_Start : ends.m_End;
            if (!starts) c = MathUtils.Invert(c);
            float a = 0f, b = 1f;
            for (int i = 0; i < 24; i++) { float m = (a + b) / 2f; if (Inside(MathUtils.Position(c, m))) a = m; else b = m; }
            float t = (a + b) / 2f, by = MathUtils.Length(c, new Bounds1(0f, t));
            // the end of the platforms has to be on it, between the outermost of their tracks
            if (!survey.Locate(N(MathUtils.Position(c, t)), out float aside, out float up, out float there, 60f) || math.abs(there - place) > 0.1f || math.abs(up) > 3f) return false;
            float left = float.MaxValue, right = float.MinValue;
            foreach (float k in shape.Plan.Tracks) { float x = shape.Plan.At(k, there); left = math.min(left, x); right = math.max(right, x); }
            if (aside < left - 1f || aside > right + 1f) return false;
            if (by < 1f || by >= Least || !IsEnough(MathUtils.Length(c, new Bounds1(t, 1f)), shape, outer, starts ? ends.m_End : ends.m_Start)) return false;     // there already; or the whole track can be a part of the station

            if (!Lone(node, outer, out Entity inner) || switches?.At(node) != null) return false;
            Edge its = m_Entities.GetComponentData<Edge>(inner);
            Bezier4x3 old = m_Entities.GetComponentData<Curve>(inner).m_Bezier;
            if (its.m_Start == node) old = MathUtils.Invert(old);
            // it has to come from inside; its other end may be too far away to tell
            float whole = MathUtils.Length(old), early = 1f - math.min(1f, 10f / math.max(1f, whole));
            if (!Along(MathUtils.Position(old, early), out float back) || (back - place) * way > -by - 1f) return false;
            if (!Joined(old, c, t, out Bezier4x3 line, out float off) || off > MostOff) return false;
            Bounds1 range = m_Entities.GetComponentData<NetGeometryData>(m_Entities.GetComponentData<PrefabRef>(inner).m_Prefab).m_EdgeLengthRange;
            if (range.max > 0f && MathUtils.Length(line) > range.max * MostLength) return false;
            if (Holds(outer, c, starts, t)) return false;

            s = new Slide { Inner = inner, Outer = outer, Node = node, At = line.d, By = by };
            // on columns, on an embankment or on the ground: the game goes by this, and it is to stay what it was
            float limit = m_Entities.GetComponentData<NetGeometryData>(m_Entities.GetComponentData<PrefabRef>(inner).m_Prefab).m_ElevationLimit;
            bool Same(float2 p, float2 q) => Kind(p.x, limit) == Kind(q.x, limit) && Kind(p.y, limit) == Kind(q.y, limit);
            float2 Up(Entity e) => m_Entities.HasComponent<Elevation>(e) ? m_Entities.GetComponentData<Elevation>(e).m_Elevation : float2.zero;
            float2 was = Up(node), now = was + Height(s.At) - Height(m_Entities.GetComponentData<Node>(node).m_Position);
            if (!Same(was, now) || !Same(Up(inner), Up(outer))) return false;
            if (m_Entities.HasComponent<Elevation>(node)) s.Elevation = now;
            s.High = math.cmax(math.max(was, now)) > 1f || math.cmax(math.max(Up(inner), Up(outer))) > 1f;
            Bezier4x3 rest = MathUtils.Cut(c, new Bounds1(t, 1f));
            rest.a = s.At;
            s.Turn = NetUtils.GetNodeRotation(MathUtils.EndTangent(line));
            s.InnerLine = its.m_Start == node ? MathUtils.Invert(line) : line;
            s.OuterLine = starts ? rest : MathUtils.Invert(rest);
            return true;
        }

        /// <summary>Between which of the heights where the game changes how it builds a track is this?</summary>
        private static int Kind(float elevation, float limit)
        {
            int r = 0;
            foreach (float at in new[] { -3f * limit, -2f * limit, -limit, -1f, 1f, limit, 2f * limit }) if (elevation >= at) r++;
            return r;
        }

        /// <summary>A track that belongs to nobody, and that no tool has in hand.</summary>
        private bool Plain(Entity e) => m_Entities.Exists(e) && m_Site.IsTrainTrack(e) && m_Entities.HasComponent<Edge>(e) && m_Entities.HasComponent<Curve>(e) && !m_Entities.HasComponent<Owner>(e) && !m_Entities.HasComponent<Deleted>(e)
            && !m_Entities.HasComponent<Temp>(e) && !m_Entities.HasComponent<Fixed>(e);

        /// <summary>Is this node there only to join this track to another of the same kind?</summary>
        private bool Lone(Entity node, Entity track, out Entity other)
        {
            other = Entity.Null;
            if (!m_Entities.Exists(node) || !m_Entities.HasComponent<Node>(node) || m_Entities.HasComponent<Owner>(node) || m_Entities.HasComponent<Deleted>(node) || m_Entities.HasComponent<Temp>(node) || m_Entities.HasComponent<Fixed>(node) || m_Entities.HasComponent<Upgraded>(node) || !m_Entities.HasBuffer<ConnectedEdge>(node)) return false;
            if (m_Entities.HasBuffer<SubObject>(node))
                foreach (SubObject o in m_Entities.GetBuffer<SubObject>(node, true)) if (m_Entities.HasComponent<Attached>(o.m_SubObject) && m_Entities.GetComponentData<Attached>(o.m_SubObject).m_Parent == node) return false;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            if (edges.Length != 2) return false;
            other = edges[0].m_Edge == track ? edges[1].m_Edge : edges[1].m_Edge == track ? edges[0].m_Edge : Entity.Null;
            if (other == Entity.Null || other == track || !Plain(other)) return false;
            Edge a = m_Entities.GetComponentData<Edge>(track), b = m_Entities.GetComponentData<Edge>(other);
            if (a.m_Start != node && a.m_End != node || b.m_Start != node && b.m_End != node) return false;
            if (m_Entities.GetComponentData<PrefabRef>(track).m_Prefab != m_Entities.GetComponentData<PrefabRef>(other).m_Prefab) return false;
            // sound barriers and the like are of one side, and that depends on which way a track runs
            bool ua = m_Entities.HasComponent<Upgraded>(track), ub = m_Entities.HasComponent<Upgraded>(other);
            CompositionFlags fa = ua ? m_Entities.GetComponentData<Upgraded>(track).m_Flags : default, fb = ub ? m_Entities.GetComponentData<Upgraded>(other).m_Flags : default;
            if (fa != fb) return false;
            return a.m_End == node != (b.m_End == node);        // and the two run the same way: a part that changes over from one to the other would else be turned round
        }

        /// <summary>Does something hang on the part of the outer track that is to belong to the inner one? "c" runs outward from the node, up to "to".</summary>
        private bool Holds(Entity track, Bezier4x3 c, bool starts, float to)
        {
            bool In(float at) { float u = starts ? at : 1f - at; return u <= to || MathUtils.Length(c, new Bounds1(to, u)) < 2f; }
            if (m_Entities.HasBuffer<ConnectedNode>(track)) foreach (ConnectedNode n in m_Entities.GetBuffer<ConnectedNode>(track, true)) if (In(n.m_CurvePosition)) return true;
            if (m_Entities.HasBuffer<SubObject>(track))
                foreach (SubObject o in m_Entities.GetBuffer<SubObject>(track, true))
                    if (m_Entities.HasComponent<Attached>(o.m_SubObject) && m_Entities.GetComponentData<Attached>(o.m_SubObject) is Attached a && a.m_Parent == track && In(a.m_CurvePosition)) return true;
            return false;
        }

        /// <summary>
        /// One curve in the place of two: "a" and the part of "b" up to t, which goes on where a ends. It starts and ends just where these do, and in the same directions; how far its handles reach is
        /// found by least squares. "off": how far it is from them at most.
        /// </summary>
        public static bool Joined(Bezier4x3 a, Bezier4x3 b, float t, out Bezier4x3 line, out float off)
        {
            line = a; off = float.MaxValue;
            const int n = 16;
            var on = new List<float3>();
            float3 end = MathUtils.Position(b, t);
            float whole = MathUtils.Length(a), more = MathUtils.Length(b, new Bounds1(0f, t)), length = whole + more;
            if (!(length > 1f)) return false;
            for (int i = 1; i <= n; i++) on.Add(MathUtils.Position(a, i / (float)n));
            for (int i = 1; i < 8; i++) on.Add(MathUtils.Position(b, t * i / 8f));
            float3 u = math.normalizesafe(MathUtils.StartTangent(a)), v = math.normalizesafe(MathUtils.Tangent(b, t));
            if (math.lengthsq(u) < 0.5f || math.lengthsq(v) < 0.5f) return false;
            float3 chord = math.normalizesafe(end - a.a);
            if (!(math.dot(u, chord) > 0.5f) || !(math.dot(v, chord) > 0.5f)) return false;       // it turns too much for one curve
            Bezier4x3 Of(float2 h) => new Bezier4x3(a.a, a.a + u * h.x, end - v * h.y, end);
            float Near(Bezier4x3 c, float3 p)
            {
                MathUtils.Distance(c.xz, p.xz, out float at);
                for (int i = 0; i < 3; i++) { float3 w = MathUtils.Tangent(c, at); at = math.saturate(at + math.dot(p - MathUtils.Position(c, at), w) / math.max(1e-3f, math.lengthsq(w))); }      // the game's answer is some centimetres off
                return at;
            }
            float2 best = length / 3f;
            for (int round = 0; round < 12; round++)
            {
                // how far each place would move sideways when one of the handles gets a metre longer, and how far it has to
                Bezier4x3 c = Of(best);
                float xx = 1e-3f, xy = 0f, yy = 1e-3f, rx = 0f, ry = 0f;       // on a straight track the handles make no difference
                foreach (float3 p in on)
                {
                    float at = Near(c, p), s = 1f - at;
                    float3 w = math.normalizesafe(MathUtils.Tangent(c, at)), d = p - MathUtils.Position(c, at), gu = 3f * s * s * at * u, gv = -3f * s * at * at * v;
                    d -= w * math.dot(d, w); gu -= w * math.dot(gu, w); gv -= w * math.dot(gv, w);
                    xx += math.dot(gu, gu); xy += math.dot(gu, gv); yy += math.dot(gv, gv); rx += math.dot(gu, d); ry += math.dot(gv, d);
                }
                float det = xx * yy - xy * xy;
                if (!(det > 1e-9f)) break;
                float2 by = new float2(yy * rx - xy * ry, xx * ry - xy * rx) / det;
                best = math.clamp(best + math.clamp(by, -length * 0.1f, length * 0.1f), length * 0.1f, length * 0.7f);
                if (math.all(math.abs(by) < 0.005f)) break;
            }
            float Off(Bezier4x3 c, float3 p) => math.distance(MathUtils.Position(c, Near(c, p)), p);
            line = Of(best);
            off = 0f;
            foreach (float3 p in on) off = math.max(off, Off(line, p));
            // and it makes no detour between these places
            return off < 1000f && math.abs(MathUtils.Length(line) - length) < 0.3f;
        }

        private void Apply(Slide s)
        {
            foreach ((Entity track, Bezier4x3 line) in new[] { (s.Inner, s.InnerLine), (s.Outer, s.OuterLine) })
            {
                Curve curve = m_Entities.GetComponentData<Curve>(track);
                Bezier4x3 was = curve.m_Bezier;
                float Now(float at) { MathUtils.Distance(line.xz, MathUtils.Position(was, at).xz, out float t); return t; }
                if (m_Entities.HasBuffer<ConnectedNode>(track))
                {
                    DynamicBuffer<ConnectedNode> nodes = m_Entities.GetBuffer<ConnectedNode>(track);
                    for (int i = 0; i < nodes.Length; i++) { ConnectedNode n = nodes[i]; n.m_CurvePosition = Now(n.m_CurvePosition); nodes[i] = n; }
                }
                if (m_Entities.HasBuffer<SubObject>(track))
                    foreach (SubObject o in m_Entities.GetBuffer<SubObject>(track, true))
                    {
                        if (!m_Entities.HasComponent<Attached>(o.m_SubObject)) continue;
                        Attached a = m_Entities.GetComponentData<Attached>(o.m_SubObject);
                        if (a.m_Parent != track) continue;
                        a.m_CurvePosition = Now(a.m_CurvePosition);
                        m_Entities.SetComponentData(o.m_SubObject, a);
                    }
                curve.m_Bezier = line;
                curve.m_Length = MathUtils.Length(line);
                m_Entities.SetComponentData(track, curve);
            }
            Node node = m_Entities.GetComponentData<Node>(s.Node);
            node.m_Position = s.At;
            node.m_Rotation = s.Turn;
            m_Entities.SetComponentData(s.Node, node);
            if (s.Elevation is float2 e) m_Entities.SetComponentData(s.Node, new Elevation(e));
            Edge x = m_Entities.GetComponentData<Edge>(s.Inner), y = m_Entities.GetComponentData<Edge>(s.Outer);
            foreach (Entity t in new HashSet<Entity> { s.Inner, s.Outer, s.Node, x.m_Start, x.m_End, y.m_Start, y.m_End }) if (m_Entities.Exists(t) && !m_Entities.HasComponent<Updated>(t)) m_Entities.AddComponent<Updated>(t);
            Mod.Log.Info($"The node {s.Node.Index} was moved {s.By:0.0} m along its track to {s.At}, the end of the platforms; the track in the station is {MathUtils.Length(s.InnerLine):0} m long now");
        }
    }
}
