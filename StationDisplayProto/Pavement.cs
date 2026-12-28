using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>
    /// The pavements of the roads that run along under a station: how far from the middle of the tracks they begin and end, as the roads were really built
    /// (upgrades change that). The stairs of a hall over a road stand on them.
    /// </summary>
    public sealed partial class Site
    {
        public struct Pavement
        {
            /// <summary>From the middle of the tracks to the kerb and to the outer edge of the road; the height on the map.</summary>
            public float Inner, Outer, Height;
        }

        public sealed class Pavements
        {
            private struct Road { public Entity Edge; public Bezier4x3 Line; public Bounds2 Area; public float Half; /* right, left */ public float2 Inner, Outer, Height; public bool2 Has; }

            private const float Along = 0.94f;      // cosine of the largest angle between the road and the tracks
            private const float Farthest = 40f;
            private const float Corner = 3f;        // so far beyond a road that crosses the pavement is a corner, or a crossing begins

            private readonly Alignment m_Line;
            private readonly List<Road> m_Roads = new List<Road>();
            /// <summary>What else may lie there: other nets, with half their width.</summary>
            private readonly List<(Entity Edge, Bezier4x3 Line, float Half, Bounds2 Area)> m_All = new List<(Entity, Bezier4x3, float, Bounds2)>();

            public bool Any { get { foreach (Road r in m_Roads) if (math.any(r.Has)) return true; return false; } }

            internal Pavements(Site site, Alignment line, float across, float along, float level)
            {
                m_Line = line;
                using NativeList<float3> points = Points(line, -across, across, -along, along, 10f, out Bounds2 area);
                using NativeList<Entity> nets = site.Find(true, area);
                EntityManager all = site.m_Entities;
                for (int i = 0; i < nets.Length; i++)
                {
                    Entity e = nets[i];
                    if (!site.IsStreet(e, out Bezier4x3 c, out float half)) continue;
                    var road = new Road { Edge = e, Line = c, Half = half, Area = MathUtils.Expand(MathUtils.Bounds(c.xz), 1f) };
                    if (!all.HasComponent<Owner>(e) && all.HasComponent<Composition>(e) && (all.GetComponentData<NetData>(all.GetComponentData<PrefabRef>(e).m_Prefab).m_RequiredLayers & Layer.Road) != 0)
                    {
                        Entity built = all.GetComponentData<Composition>(e).m_Edge;
                        if (all.HasComponent<NetCompositionData>(built))
                        {
                            NetCompositionData data = all.GetComponentData<NetCompositionData>(built);
                            half = road.Half = data.m_Width * 0.5f + math.abs(data.m_MiddleOffset);
                            if ((data.m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) == 0) Measure(all, built, data, ref road);
                            m_Roads.Add(road);
                        }
                    }
                    if (math.abs(MathUtils.Position(c, 0.5f).y - level) < 60f) m_All.Add((e, c, half, MathUtils.Expand(MathUtils.Bounds(c.xz), half + Corner)));
                }
            }

            /// <summary>Where the pavements of a road lie, from its line. The outer edge is the road's; the kerb is beyond all lanes for vehicles.</summary>
            private static void Measure(EntityManager all, Entity built, NetCompositionData data, ref Road road)
            {
                if (!all.HasBuffer<NetCompositionLane>(built) || !all.HasBuffer<NetCompositionPiece>(built)) return;
                DynamicBuffer<NetCompositionLane> lanes = all.GetBuffer<NetCompositionLane>(built, true);
                DynamicBuffer<NetCompositionPiece> pieces = all.GetBuffer<NetCompositionPiece>(built, true);
                const LaneFlags vehicles = LaneFlags.Road | LaneFlags.Track | LaneFlags.Parking;
                for (int k = 0; k < 2; k++)
                {
                    float side = k == 0 ? 1f : -1f, shift = -data.m_MiddleOffset * side, walk = float.MinValue, height = 0f, kerb = float.MinValue;
                    for (int i = 0; i < lanes.Length; i++)
                        if ((lanes[i].m_Flags & LaneFlags.Pedestrian) != 0 && lanes[i].m_Position.x * side > walk) { walk = lanes[i].m_Position.x * side; height = lanes[i].m_Position.y; }
                    if (walk < 0.5f) continue;
                    for (int i = 0; i < lanes.Length; i++)
                    {
                        NetCompositionLane l = lanes[i];
                        float x = l.m_Position.x * side;
                        if (x > walk + 0.1f && (l.m_Flags & vehicles) != 0) { kerb = float.MaxValue; break; }       // something drives beyond it: no pavement at the edge
                        if ((l.m_Flags & vehicles) == 0 || !all.HasComponent<NetLaneData>(l.m_Lane)) continue;
                        kerb = math.max(kerb, x + all.GetComponentData<NetLaneData>(l.m_Lane).m_Width * 0.5f);
                    }
                    // the part of the road that people walk on, the smallest that holds their lane
                    float wide = float.MaxValue, from = float.MinValue;
                    for (int i = 0; i < pieces.Length; i++)
                    {
                        NetCompositionPiece p = pieces[i];
                        float x = p.m_Offset.x * side, half = p.m_Size.x * 0.5f;
                        if (p.m_Size.x < 2f || p.m_Size.x >= wide || math.abs(walk - x) >= half) continue;
                        wide = p.m_Size.x;
                        from = x - half;
                    }
                    kerb = math.max(kerb, from);
                    float edge = data.m_Width * 0.5f;
                    if (kerb == float.MinValue || edge - kerb < 1f) continue;
                    road.Has[k] = true;
                    road.Inner[k] = kerb + shift;
                    road.Outer[k] = edge + shift;
                    road.Height[k] = height;
                }
            }

            /// <summary>The pavements on this side of the tracks at a place along them, with the carriageway towards the tracks. Not where another road crosses or a corner is.</summary>
            public List<Pavement> At(int side, float z)
            {
                var r = new List<Pavement>();
                float2 middle = Site.At(m_Line, 0f, z).xz, out1 = math.normalizesafe(Site.At(m_Line, side * 10f, z).xz - middle);
                float2 ahead = math.normalizesafe(Site.At(m_Line, 0f, z + 0.5f).xz - Site.At(m_Line, 0f, z - 0.5f).xz);
                var across = new Line2.Segment(middle, middle + out1 * Farthest);
                // where the tracks run apart, everything beside them moves with them: the station counts from where it would be without that
                float lean = 30f - math.distance(Site.At(m_Line, side * 30f, z).xz, middle);
                foreach (Road road in m_Roads)
                {
                    if (!math.any(road.Has) || !MathUtils.Intersect(MathUtils.Expand(road.Area, road.Half), across, out _) || !Meet(road.Line, middle, out1, ahead, out float x, out float t)) continue;
                    float2 way = math.normalizesafe(MathUtils.Tangent(road.Line.xz, t));
                    float slant = math.abs(math.dot(way, ahead));
                    if (slant < Along) continue;
                    int k = math.dot(MathUtils.Right(way), out1) >= 0f ? 0 : 1;
                    if (!road.Has[k]) continue;
                    var p = new Pavement { Inner = x + road.Inner[k] / slant, Outer = x + road.Outer[k] / slant, Height = MathUtils.Position(road.Line, t).y + road.Height[k] };
                    if (p.Inner <= 1f || !Free(p, middle, out1, ahead, x, road.Edge)) continue;
                    p.Inner += lean;
                    p.Outer += lean;
                    r.Add(p);
                }
                return r;
            }

            /// <summary>Where a road meets the line across the tracks. False when it ends before.</summary>
            private static bool Meet(Bezier4x3 road, float2 middle, float2 out1, float2 ahead, out float x, out float t)
            {
                x = 0f;
                t = 0f;
                for (int i = 0; i < 6; i++)
                {
                    MathUtils.Distance(road.xz, middle + out1 * x, out t);
                    float2 p = MathUtils.Position(road, t).xz - middle;
                    float next = math.dot(p, out1);
                    bool there = math.abs(next - x) < 0.02f;
                    x = next;
                    if (there) return math.abs(math.dot(p, ahead)) < 0.3f;
                }
                return false;
            }

            private bool Free(Pavement p, float2 middle, float2 out1, float2 ahead, float own, Entity mine)
            {
                foreach (var (edge, line, half, area) in m_All)
                    foreach (float x in new[] { p.Inner + 0.2f, (p.Inner + p.Outer) * 0.5f, p.Outer - 0.2f })
                    {
                        float2 at = middle + out1 * x;
                        if (edge == mine || !MathUtils.Intersect(area, at)) continue;
                        float d = MathUtils.Distance(line.xz, at, out float t);
                        if (d >= half + Corner) continue;
                        float3 on = MathUtils.Position(line, t);
                        if (math.abs(on.y - p.Height) > UnderTrack) continue;
                        float slant = math.abs(math.dot(math.normalizesafe(MathUtils.Tangent(line.xz, t)), ahead));
                        if (slant >= Along ? math.abs(math.dot(on.xz - middle, out1) - own) > 2f /* not where the same road goes on */ && d < half : true) return false;
                    }
                return true;
            }
        }

        /// <summary>The roads along a hall and up to its last columns, looked up once.</summary>
        public Pavements PavementsOf(Alignment line, float across, float along, float level) => new Pavements(this, line, across, along, level);
    }
}
