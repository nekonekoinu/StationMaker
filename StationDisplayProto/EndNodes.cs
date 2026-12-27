using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Tools;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// In a cutting the game opens the ground over its tracks from node to node and the station does so up to its ends: where both do, the openings
    /// cancel out and the ground is back. When a player lays a track on from the end of a station and clicks a few metres before it, the game joins
    /// the new track to the node there, but begins it where the click was and moves the node halfway (NodeAlignSystem: to the middle of the ends of
    /// its tracks). Here the node and both tracks are put back to the end of the station.
    /// </summary>
    public sealed class EndNodes
    {
        private const float Far = 8f, Near = 0.1f, Shortest = 10f;

        private readonly EntityManager m_Entities;
        private readonly Site m_Site;

        public EndNodes(World world)
        {
            m_Entities = world.EntityManager;
            m_Site = new Site(world);
        }

        /// <summary>Returns the tracks that were changed.</summary>
        public List<Entity> Update(IEnumerable<StationShape> stations)
        {
            var changed = new List<Entity>();
            foreach (StationShape s in stations)
            {
                if (s.Cut == null) continue;
                var survey = new Survey(s.Line);
                foreach (Entity track in m_Site.TracksUnder(s, true))
                {
                    Edge ends = m_Entities.GetComponentData<Edge>(track);
                    foreach (Entity node in new[] { ends.m_Start, ends.m_End })
                        if (PutBack(s, survey, track, node)) changed.Add(track);
                }
            }
            return changed;
        }

        private bool PutBack(StationShape s, Survey survey, Entity track, Entity node)
        {
            float Along(float3 p) => survey.Locate(N(p), out _, out _, out float z, 60f) ? z : float.NaN;
            float3 at = m_Entities.GetComponentData<Node>(node).m_Position;
            float here = Along(at);
            if (float.IsNaN(here)) return false;
            int g = here > s.Line.Mid ? 1 : -1;
            float want = g > 0 ? s.Line.Z1 + TrackPath.BeforeNode : s.Line.Z0 - TrackPath.BeforeNode;
            if (math.abs(here - want) > Far || !Other(track, node, out Entity next)) return false;
            Bezier4x3 mine = Curve(track, node), its = Curve(next, node);     // both beginning at the node
            float a = Along(mine.a), b = Along(its.a);
            if (float.IsNaN(a) || float.IsNaN(b) || math.max(math.abs(a - want), math.max(math.abs(b - want), math.abs(here - want))) < Near) return false;
            if (math.dot(math.normalizesafe(MathUtils.StartTangent(mine).xz), math.normalizesafe(MathUtils.StartTangent(its).xz)) > -0.95f) return false;
            // the place itself: where one of the tracks passes it, else straight on from the station's
            float3 p;
            if (math.abs(a - want) < Near) p = mine.a;
            else if (g * (a - want) > 0f) p = Place(mine, want, Along);
            else if (g * (b - want) < 0f) p = Place(its, want, Along);
            else p = mine.a - math.normalizesafe(MathUtils.StartTangent(mine)) * math.abs(a - want);
            mine = From(mine, p, a, want, g);
            its = From(its, p, b, want, -g);
            string text = $"The node at the end of station {s.Name} was {g * (here - want):+0.0;-0.0} m from its place (its tracks {g * (a - want):+0.0;-0.0} and {g * (b - want):+0.0;-0.0} m)";
            if (MathUtils.Length(mine) < Shortest || MathUtils.Length(its) < Shortest) { Mod.Log.Info(text + "; the track there is too short to put it back"); return false; }
            Mod.Log.Info(text + "; put back");
            Set(track, node, mine);
            Set(next, node, its);
            Node n = m_Entities.GetComponentData<Node>(node);
            n.m_Position = p;
            m_Entities.SetComponentData(node, n);
            return true;
        }

        /// <summary>The one track that goes on behind the node; false where there is none, or a switch.</summary>
        private bool Other(Entity track, Entity node, out Entity next)
        {
            next = Entity.Null;
            if (!m_Entities.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (e == track || !m_Entities.HasComponent<Edge>(e) || m_Entities.HasComponent<Deleted>(e) || m_Entities.HasComponent<Temp>(e)) continue;
                Edge ends = m_Entities.GetComponentData<Edge>(e);
                if (ends.m_Start != node && ends.m_End != node) continue;
                if (next != Entity.Null || !m_Site.IsTrainTrack(e) || m_Entities.HasComponent<Owner>(e)) return false;
                next = e;
            }
            return next != Entity.Null;
        }

        private Bezier4x3 Curve(Entity track, Entity node)
        {
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
            return m_Entities.GetComponentData<Edge>(track).m_Start == node ? c : MathUtils.Invert(c);
        }

        private void Set(Entity track, Entity node, Bezier4x3 c)
        {
            if (m_Entities.GetComponentData<Edge>(track).m_Start != node) c = MathUtils.Invert(c);
            m_Entities.SetComponentData(track, new Curve { m_Bezier = c, m_Length = MathUtils.Length(c) });
        }

        /// <summary>Where the curve passes this place along the station; it does so within the first metres.</summary>
        private static float3 Place(Bezier4x3 c, float want, System.Func<float3, float> along)
        {
            float from = 0f, to = math.min(1f, 3f * Far / math.max(1f, MathUtils.Length(c)));
            bool up = along(MathUtils.Position(c, to)) > along(c.a);
            for (int i = 0; i < 24; i++)
            {
                float t = (from + to) / 2f;
                if (along(MathUtils.Position(c, t)) < want == up) from = t; else to = t;
            }
            return MathUtils.Position(c, (from + to) / 2f);
        }

        /// <summary>The curve beginning at p: cut off there when it began before it, else made longer. "beyond": the direction along the station from which it comes.</summary>
        private static Bezier4x3 From(Bezier4x3 c, float3 p, float begins, float want, int beyond)
        {
            if (beyond * (begins - want) > Near / 2f)
            {
                MathUtils.Distance(c.xz, p.xz, out float t);
                c = MathUtils.Cut(c, new Bounds1(t, 1f));
            }
            float3 by = p - c.a;
            c.a = p;
            c.b += by;
            return c;
        }

        private static System.Numerics.Vector3 N(float3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
    }
}
