using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using SubLane = Game.Net.SubLane;
using TrackLane = Game.Net.TrackLane;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>Looks at what already stands where a station would go: on the squares beside the track, and under the station itself.</summary>
    public sealed partial class Site
    {
        public enum Thing { Nothing, Road, Building, Track }

        private const float Over = 6f;      // a bridge this far above the street is no obstacle
        private const float Search = 150f;  // roads farther away do not decide where the front goes

        private readonly EntityManager m_Entities;
        private readonly Game.Net.SearchSystem m_Nets;
        private readonly Game.Objects.SearchSystem m_Objects;
        private readonly World m_World;
        private static readonly Dictionary<Entity, Library.CoveredWay> s_NoWays = new Dictionary<Entity, Library.CoveredWay>();
        /// <summary>Covered ways between stations are buildings for the game, but what it takes for their lot says nothing about where they are.</summary>
        private Dictionary<Entity, Library.CoveredWay> Ways => m_World.GetExistingSystemManaged<DisplaySystem>()?.WayKinds() ?? s_NoWays;

        public Site(World world)
        {
            m_World = world;
            m_Entities = world.EntityManager;
            m_Nets = world.GetOrCreateSystemManaged<Game.Net.SearchSystem>();
            m_Objects = world.GetOrCreateSystemManaged<Game.Objects.SearchSystem>();
        }

        private struct Near : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds2 Area;
            public NativeList<Entity> Found;
            public bool Intersect(QuadTreeBoundsXZ bounds) => MathUtils.Intersect(bounds.m_Bounds.xz, Area);
            public void Iterate(QuadTreeBoundsXZ bounds, Entity e) { if (Intersect(bounds)) Found.Add(in e); }
        }

        private NativeList<Entity> Find(bool nets, Bounds2 area)
        {
            var it = new Near { Area = area, Found = new NativeList<Entity>(64, Allocator.Temp) };
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = nets ? m_Nets.GetNetSearchTree(true, out JobHandle wait) : m_Objects.GetStaticSearchTree(true, out wait);
            wait.Complete();
            tree.Iterate(ref it);
            return it.Found;
        }

        /// <summary>All objects of the city that reach into an area.</summary>
        public NativeList<Entity> Things(Bounds2 area) => Find(false, area);

        private bool Real(Entity e) => m_Entities.Exists(e) && m_Entities.HasComponent<PrefabRef>(e) && !m_Entities.HasComponent<Temp>(e) && !m_Entities.HasComponent<Deleted>(e);

        private bool IsRoad(Entity e, out Bezier4x3 curve, out float half)
        {
            curve = default;
            half = 0f;
            if (!Real(e) || !m_Entities.HasComponent<Edge>(e) || !m_Entities.HasComponent<Curve>(e)) return false;
            Entity prefab = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
            if (!m_Entities.HasComponent<NetGeometryData>(prefab)) return false;    // pipes, cables and the like
            if (!m_Entities.HasComponent<NetData>(prefab) || (m_Entities.GetComponentData<NetData>(prefab).m_RequiredLayers & (Layer.Road | Layer.TrainTrack | Layer.TramTrack | Layer.SubwayTrack | Layer.Pathway | Layer.PublicTransportRoad)) == 0) return false;
            curve = m_Entities.GetComponentData<Curve>(e).m_Bezier;
            half = m_Entities.GetComponentData<NetGeometryData>(prefab).m_DefaultWidth / 2f;
            return true;
        }

        private static float3 At(Alignment line, float x, float z) => Working.F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z))));

        /// <summary>Height of the hall's floor on the map while a station on elevated tracks is looked at, else null: its squares are down there, not at the track.</summary>
        public float? Floor;

        /// <summary>How much longer than usual at either end the hall of the station looked at is.</summary>
        public float Extra;

        /// <summary>Gates are looked at, not a hall: their square lies right before them.</summary>
        public bool Gate;

        /// <summary>How much farther from the track than usual the square looked at is: before a station house.</summary>
        public float Out;

        private float SquareZ0 => Gate ? -Walkways.LotWidth * 4f : Walkways.SquareZ0(Floor != null, Extra);
        private float SquareZ1 => Gate ? Walkways.LotWidth * 4f : Walkways.SquareZ1(Floor != null, Extra);

        private float3 Low(Alignment line, float x, float z)
        {
            float3 p = At(line, x, z);
            if (Base(x) is float y) p.y = y;
            return p;
        }

        private NativeList<float3> LowPoints(Alignment line, float x0, float x1, float z0, float z1, float step, out Bounds2 area)
        {
            NativeList<float3> r = Points(line, x0, x1, z0, z1, step, out area);
            if (Base(x0 + x1) is float y) for (int i = 0; i < r.Length; i++) { float3 p = r[i]; p.y = y; r[i] = p; }
            return r;
        }

        private static NativeList<float3> Points(Alignment line, float x0, float x1, float z0, float z1, float step, out Bounds2 area)
        {
            var r = new NativeList<float3>(64, Allocator.Temp);
            area = new Bounds2(float.MaxValue, float.MinValue);
            int nx = (int)math.max(1f, math.ceil(math.abs(x1 - x0) / step)), nz = (int)math.max(1f, math.ceil((z1 - z0) / step));
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float3 p = At(line, math.lerp(x0, x1, i / (float)nx), math.lerp(z0, z1, j / (float)nz));
                    r.Add(in p);
                    area |= p.xz;
                }
            return r;
        }

        /// <summary>What stands on the square on one side of the track (1 right, -1 left).</summary>
        public Thing OnSquare(Alignment line, Layout plan, int side)
        {
            using NativeList<float3> points = LowPoints(line, side * (plan.SquareX0 + Out + 0.3f), side * (plan.SquareX1 + Out), SquareZ0, SquareZ1, 2f, out Bounds2 area);
            using (NativeList<Entity> nets = Find(true, area))
            {
                for (int i = 0; i < nets.Length; i++)
                {
                    if (!IsRoad(nets[i], out Bezier4x3 c, out float half)) continue;
                    for (int j = 0; j < points.Length; j++)
                    {
                        if (!Far(c, half, points[j]) && MathUtils.Distance(c.xz, points[j].xz, out float t) < half && math.abs(MathUtils.Position(c, t).y - points[j].y) < Over) return Thing.Road;
                    }
                }
            }
            return Stands(points, area) ? Thing.Building : Thing.Nothing;
        }

        /// <summary>What stands at these places. A track that ends just before them is not in the way.</summary>
        public Thing At(List<float3> places, float above = Over, float below = Over)
        {
            using var points = new NativeList<float3>(places.Count, Allocator.Temp);
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach (float3 p in places) { points.Add(in p); area |= p.xz; }
            Thing r = Thing.Nothing;
            using (NativeList<Entity> nets = Find(true, area))
                for (int i = 0; i < nets.Length; i++)
                {
                    if (!IsStreet(nets[i], out Bezier4x3 c, out float half)) continue;
                    bool track = OnTrainTrack(nets[i]);
                    for (int j = 0; j < points.Length; j++)
                    {
                        if (Far(c, math.max(half, 1f), points[j])) continue;
                        float d = MathUtils.Distance(c.xz, points[j].xz, out float t);
                        float up = MathUtils.Position(c, t).y - points[j].y;
                        if (d >= (track && (t < 0.001f || t > 0.999f) ? 1f : half) || up >= above || up <= -below) continue;
                        if (track) return Thing.Track;
                        r = Thing.Road;
                        break;
                    }
                }
            return r != Thing.Nothing || below < Over /* not from the ground */ ? r : Stands(points, area) ? Thing.Building : Thing.Nothing;
        }

        /// <summary>The street or track at each of these places. What nobody walks along or gets to from there (a motorway, a bridge) counts as a track.</summary>
        public Thing[] Streets(List<float3> places)
        {
            var r = new Thing[places.Count];
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach (float3 p in places) area |= p.xz;
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++)
            {
                if (!IsStreet(nets[i], out Bezier4x3 c, out float half)) continue;
                Entity prefab = m_Entities.GetComponentData<PrefabRef>(nets[i]).m_Prefab;
                bool shut = OnTrainTrack(nets[i]) || m_Entities.HasComponent<RoadData>(prefab) && (m_Entities.GetComponentData<RoadData>(prefab).m_Flags & Game.Prefabs.RoadFlags.UseHighwayRules) != 0;
                for (int j = 0; j < r.Length; j++) if (r[j] != Thing.Track && Covers(c, half, places[j], out float y)) r[j] = shut || math.abs(y - places[j].y) > 1.5f ? Thing.Track : Thing.Road;
            }
            return r;
        }

        /// <summary>
        /// How deep the square on this side can be before it reaches a road. May be more than there really is room for by the width of
        /// a pavement: the foot of the stairs may stand on it. Less than Walkways.LeastDepth: no exit fits.
        /// </summary>
        public float Depth(Alignment line, Layout plan, int side)
        {
            const float step = 0.25f, pavement = 2.5f;
            float free = Walkways.FullDepth;
            using NativeList<float3> points = LowPoints(line, side * (plan.SquareX0 + Out), side * (plan.SquareX1 + Out), SquareZ0, SquareZ1, 2f, out Bounds2 area);
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++)
            {
                if (!IsRoad(nets[i], out Bezier4x3 c, out float half)) continue;
                Layer layers = m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(nets[i]).m_Prefab).m_RequiredLayers;
                if ((layers & ~Layer.Pathway) == 0) continue;      // only a path, perhaps left from a station that stood here: not in the way
                bool street = (layers & Layer.Road) != 0;
                for (float z = SquareZ0; z <= SquareZ1; z += 1f)
                    for (float x = 0f; x < free + (street ? pavement : 0f) && x <= Walkways.FullDepth; x += step)
                    {
                        float3 p = Low(line, side * (plan.SquareX0 + Out + x), z);
                        if (Far(c, half, p) || MathUtils.Distance(c.xz, p.xz, out float t) >= half || math.abs(MathUtils.Position(c, t).y - p.y) >= Over) continue;
                        float room = x - step;
                        if (street && room < Walkways.LeastDepth) room = math.min(Walkways.LeastDepth, room + pavement);
                        free = math.min(free, room);
                        break;
                    }
            }
            return free;
        }

        /// <summary>A building stands on a square of this depth.</summary>
        public bool Built(Alignment line, Layout plan, int side, float depth)
        {
            using NativeList<float3> points = LowPoints(line, side * (plan.SquareX0 + Out + 0.3f), side * (plan.SquareX0 + Out + depth), SquareZ0, SquareZ1, 2f, out Bounds2 area);
            return Stands(points, area);
        }

        /// <summary>A building stands where the platforms or the concourse would.</summary>
        public bool UnderStation(Alignment line, Layout plan, bool hall = true)
        {
            float wide = plan.Shift - plan.Broad;
            using NativeList<float3> points = Points(line, -9f - wide, 9f + wide, line.Z0, line.Z1, 4f, out Bounds2 area);
            if (Stands(points, area)) return true;
            if (Floor != null || !hall) return false;    // InHall, At
            using NativeList<float3> around = Points(line, -13f - wide, 13f + wide, -7f - Extra, 7f + Extra, 3f, out Bounds2 under);
            return Stands(around, under);
        }

        /// <summary>
        /// How much of the station (0 to 1) has a road under it that runs the same way as the tracks. One that only crosses under
        /// them, or that the station touches with one end, makes no station over a road.
        /// </summary>
        public float RoadBelow(Alignment line, Layout plan)
        {
            const float step = 5f, highest = 4f, lowest = 30f;      // metres under the track where a road counts
            float half = Viaduct.HallX(plan), alike = math.cos(math.radians(30f));
            using NativeList<float3> points = Points(line, -half, half, line.Z0, line.Z1, 10f, out Bounds2 area);
            using NativeList<Entity> nets = Find(true, area);
            var streets = new List<(Bezier4x3 Line, float Half, Bounds2 Area)>();
            for (int i = 0; i < nets.Length; i++) if (IsStreet(nets[i], out Bezier4x3 c, out float wide)) streets.Add((c, wide, MathUtils.Expand(MathUtils.Bounds(c.xz), wide)));
            if (streets.Count == 0) return 0f;
            int n = (int)math.max(1f, math.ceil(line.Length / step)), across = (int)math.max(2f, math.ceil(half * 2f / 6f)), found = 0;
            for (int i = 0; i < n; i++)
            {
                float z = line.Z0 + line.Length * (i + 0.5f) / n;
                float2 way = math.normalizesafe(At(line, 0f, z + 0.5f).xz - At(line, 0f, z - 0.5f).xz);
                bool under = false;
                for (int j = 0; j <= across && !under; j++)
                {
                    float3 p = At(line, math.lerp(-half, half, j / (float)across), z);
                    foreach (var s in streets)
                    {
                        if (!MathUtils.Intersect(s.Area, p.xz) || MathUtils.Distance(s.Line.xz, p.xz, out float t) >= s.Half) continue;
                        float down = p.y - MathUtils.Position(s.Line, t).y;
                        if (down < highest || down > lowest || math.abs(math.dot(math.normalizesafe(MathUtils.Tangent(s.Line.xz, t)), way)) < alike) continue;
                        under = true;
                        break;
                    }
                }
                if (under) found++;
            }
            return found / (float)n;
        }

        /// <summary>What stands where the hall of an elevated station would, or the lower part of its stairs up to "reach" from the middle.</summary>
        public Thing InHall(Alignment line, Layout plan, float reach)
        {
            float half = Viaduct.HallX(plan);
            using NativeList<float3> points = LowPoints(line, -half, half, -reach, reach, 2f, out Bounds2 area);
            using (NativeList<Entity> nets = Find(true, area))
                for (int i = 0; i < nets.Length; i++) if (IsStreet(nets[i], out Bezier4x3 c, out float wide)) for (int j = 0; j < points.Length; j++) if (Covers(c, wide, points[j])) return Thing.Road;
            return Stands(points, area) ? Thing.Building : Thing.Nothing;
        }

        /// <summary>Roads and tracks at the ground under the station: no column may stand on one. "at" are places on the ground; more: for columns thicker than usual.</summary>
        public bool[] OnStreet(List<float3> at, float more = 0f)
        {
            var r = new bool[at.Count];
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach (float3 p in at) area |= p.xz;
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++) if (IsStreet(nets[i], out Bezier4x3 c, out float wide)) for (int j = 0; j < r.Length; j++) r[j] |= Covers(c, wide + 0.6f + more, at[j]);
            return r;
        }

        internal const float UnderTrack = 4.4f;      // less than Viaduct.Least: the station's own tracks are above this

        private static bool Covers(Bezier4x3 street, float half, float3 p) => !Far(street, half, p) && MathUtils.Distance(street.xz, p.xz, out float t) < half && math.abs(MathUtils.Position(street, t).y - p.y) < UnderTrack;

        /// <summary>Outside the box round the street's four points, in which all of it lies: the distance itself takes far longer to work out, and it is asked for at thousands of places.</summary>
        private static bool Far(in Bezier4x3 c, float half, float3 p)
        {
            float2 low = math.min(math.min(c.a.xz, c.b.xz), math.min(c.c.xz, c.d.xz)) - half, high = math.max(math.max(c.a.xz, c.b.xz), math.max(c.c.xz, c.d.xz)) + half;
            return math.any(p.xz < low - 0.01f) || math.any(p.xz > high + 0.01f);
        }

        /// <summary>Is the place on the map within the street, however high that is there?</summary>
        public static bool Under(Bezier4x3 street, float half, float3 p, out float y)
        {
            if (Far(street, half, p)) { y = street.a.y; return false; }
            float d = MathUtils.Distance(street.xz, p.xz, out float t);
            y = MathUtils.Position(street, t).y;
            return d < half;
        }

        public static bool Covers(Bezier4x3 street, float half, float3 p, out float y)
        {
            if (Far(street, half, p)) { y = street.a.y; return false; }
            float d = MathUtils.Distance(street.xz, p.xz, out float t);
            y = MathUtils.Position(street, t).y;
            return d < half && math.abs(y - p.y) < UnderTrack;
        }

        /// <summary>All roads and tracks beside the hall, to look at many places.</summary>
        public List<(Bezier4x3 Line, float Half, bool Track)> Streets(Alignment line, float across, float along)
        {
            var r = new List<(Bezier4x3, float, bool)>();
            using NativeList<float3> points = Points(line, -across, across, -along, along, 10f, out Bounds2 area);
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++) if (IsStreet(nets[i], out Bezier4x3 c, out float half)) r.Add((c, half, OnTrainTrack(nets[i])));
            return r;
        }

        /// <summary>The streets on the ground near some places, with the width they really have there.</summary>
        public sealed class Kerbs
        {
            private readonly List<(Bezier4x3 Line, float Half)> m_Streets = new List<(Bezier4x3, float)>();
            private readonly List<(float3 At, quaternion Back, float2 Lot)> m_Buildings = new List<(float3, quaternion, float2)>();
            public bool Any => m_Streets.Count > 0;
            public void Add(Bezier4x3 line, float half) => m_Streets.Add((line, half));
            public void Add(Game.Objects.Transform at, float2 lot) => m_Buildings.Add((at.m_Position, math.inverse(at.m_Rotation), lot));

            /// <summary>No building's lot is there.</summary>
            public bool Free(V3 place)
            {
                foreach (var (at, back, lot) in m_Buildings)
                {
                    float3 p = math.rotate(back, new float3(place.X, place.Y, place.Z) - at);
                    if (math.all(math.abs(p.xz) < lot) && math.abs(p.y) < 30f) return false;
                }
                return true;
            }

            /// <summary>Metres to the nearest edge of one, not positive on it.</summary>
            public float Away(V3 p)
            {
                float best = float.MaxValue;
                foreach (var (line, half) in m_Streets)
                {
                    float d = MathUtils.Distance(line.xz, new float2(p.X, p.Z), out float t) - half;
                    if (d < best && math.abs(MathUtils.Position(line, t).y - p.Y) < 3f) best = d;
                }
                return best;
            }
        }

        /// <summary>"own": the station itself, whose lot may be paved.</summary>
        public Kerbs KerbsAt(V3[] places, float around, Entity own)
        {
            var r = new Kerbs();
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach (V3 p in places) area |= new float2(p.X, p.Z);
            area.min -= around;
            area.max += around;
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++)
            {
                Entity e = nets[i];
                // not the ways of a building's own ground
                if (!IsRoad(e, out Bezier4x3 c, out float half) || m_Entities.HasComponent<Owner>(e)) continue;
                if ((m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab).m_RequiredLayers & Layer.Road) == 0) continue;
                if (m_Entities.HasComponent<Composition>(e))
                {
                    Entity whole = m_Entities.GetComponentData<Composition>(e).m_Edge;
                    if (m_Entities.HasComponent<NetCompositionData>(whole))
                    {
                        NetCompositionData data = m_Entities.GetComponentData<NetCompositionData>(whole);
                        if ((data.m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) != 0) continue;
                        half = data.m_Width / 2f;
                    }
                }
                r.Add(c, half);
            }
            if (!r.Any) return r;
            using NativeList<Entity> objects = Find(false, area);
            for (int i = 0; i < objects.Length; i++)
            {
                Entity e = objects[i];
                if (e == own || !Real(e) || !m_Entities.HasComponent<Game.Buildings.Building>(e) || !m_Entities.HasComponent<Game.Objects.Transform>(e)) continue;
                Entity prefab = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                if (m_Entities.HasComponent<BuildingData>(prefab) && !Ways.ContainsKey(prefab)) r.Add(m_Entities.GetComponentData<Game.Objects.Transform>(e), (float2)m_Entities.GetComponentData<BuildingData>(prefab).m_LotSize * 4f);
            }
            return r;
        }

        /// <summary>Is there room for the square before gates, in its full size?</summary>
        public bool OnGate(Alignment line, Layout plan, int side)
        {
            bool gate = Gate;
            Gate = true;
            try { return OnSquare(line, plan, side) == Thing.Nothing; }
            finally { Gate = gate; }
        }

        public float GateToRoad(Alignment line, Layout plan, int side, float farther = 0f)
        {
            bool gate = Gate;
            Gate = true;
            Out = farther;
            try { return ToRoad(line, plan, side, true); }
            finally { Gate = gate; Out = 0f; }
        }

        /// <summary>Does a building stand at one of these places?</summary>
        public bool Built(List<float3> places)
        {
            using var points = new NativeList<float3>(places.Count, Allocator.Temp);
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach (float3 p in places) { points.Add(in p); area |= p.xz; }
            return Stands(points, area);
        }

        private bool IsTunnel(Entity e) => m_Entities.HasComponent<Composition>(e) && m_Entities.GetComponentData<Composition>(e).m_Edge is Entity whole && m_Entities.HasComponent<NetCompositionData>(whole)
            && (m_Entities.GetComponentData<NetCompositionData>(whole).m_Flags.m_General & CompositionFlags.General.Tunnel) != 0;

        /// <summary>Does a road, a track, a path or a building lie under these tracks, or right beside where they stand? "own" does not count, nor what is as high as they are: they go on there.</summary>
        public bool Crosses(Bezier4x3[] lines, float half, System.Func<Entity, bool> own)
        {
            using var points = new NativeList<float3>(256, Allocator.Temp);
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach (Bezier4x3 c in lines)
            {
                int n = (int)math.clamp(math.ceil(MathUtils.Length(c) / 2f), 1f, 200f);
                for (int i = 0; i <= n; i++) { float3 p = MathUtils.Position(c, i / (float)n); points.Add(in p); area |= p.xz; }
            }
            area.min -= half; area.max += half;
            using (NativeList<Entity> nets = Find(true, area))
                for (int i = 0; i < nets.Length; i++)
                {
                    if (!IsRoad(nets[i], out Bezier4x3 c, out float wide) || IsTunnel(nets[i])) continue;
                    Bounds2 box = MathUtils.Bounds(c).xz;
                    box.min -= wide + half; box.max += wide + half;
                    if (!MathUtils.Intersect(box, area) || own(nets[i])) continue;
                    for (int j = 0; j < points.Length; j++) if (MathUtils.Intersect(box, points[j].xz) && Under(c, wide + half, points[j], out float y) && y < points[j].y - 2.5f) return true;
                }
            using NativeList<Entity> objects = Find(false, area);
            for (int i = 0; i < objects.Length; i++)
            {
                Entity e = objects[i];
                if (!Real(e) || !m_Entities.HasComponent<Game.Buildings.Building>(e) || !m_Entities.HasComponent<Game.Objects.Transform>(e) || own(e)) continue;
                Entity prefab = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!m_Entities.HasComponent<BuildingData>(prefab)) continue;
                Game.Objects.Transform t = m_Entities.GetComponentData<Game.Objects.Transform>(e);
                float2 lot = (float2)m_Entities.GetComponentData<BuildingData>(prefab).m_LotSize * 4f + half;
                quaternion back = math.inverse(t.m_Rotation);
                for (int j = 0; j < points.Length; j++) if (math.all(math.abs(math.rotate(back, points[j] - t.m_Position).xz) < lot)) return true;
            }
            return false;
        }

        /// <summary>A road or track, but not a mere footpath.</summary>
        private bool IsStreet(Entity e, out Bezier4x3 curve, out float half)
            => IsRoad(e, out curve, out half) && (m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab).m_RequiredLayers & ~Layer.Pathway) != 0;

        private bool Stands(NativeList<float3> points, Bounds2 area)
        {
            using NativeList<Entity> objects = Find(false, area);
            for (int i = 0; i < objects.Length; i++)
            {
                Entity e = objects[i];
                // buildings only: trees give way by themselves, and lamps, masts and signs of roads and tracks do not count
                if (!Real(e) || !m_Entities.HasComponent<Game.Buildings.Building>(e) || !m_Entities.HasComponent<Game.Objects.Transform>(e)) continue;
                Entity prefab = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!m_Entities.HasComponent<BuildingData>(prefab)) continue;
                Game.Objects.Transform t = m_Entities.GetComponentData<Game.Objects.Transform>(e);
                float2 lot = (float2)m_Entities.GetComponentData<BuildingData>(prefab).m_LotSize * 4f;
                quaternion back = math.inverse(t.m_Rotation);
                if (Ways.TryGetValue(prefab, out Library.CoveredWay way))
                {
                    for (int j = 0; j < points.Length; j++) if (Passage.Beside(way.Way, N(math.rotate(back, points[j] - t.m_Position)), 0.3f, 6f, 4f)) return true;
                    continue;
                }
                for (int j = 0; j < points.Length; j++)
                {
                    float3 p = math.rotate(back, points[j] - t.m_Position);
                    if (math.all(math.abs(p.xz) < lot) && math.abs(p.y) < 30f) return true;
                }
            }
            return false;
        }

        public bool IsTrainTrack(Entity e)
        {
            if (!IsRoad(e, out _, out _) || DisplaySystem.OfOther(m_Entities, e)) return false;
            return (m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab).m_RequiredLayers & Rail.Any) != 0;
        }

        private bool OnTrainTrack(Entity e) => Real(e) && m_Entities.HasComponent<NetData>(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab)
            && (m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab).m_RequiredLayers & Rail.Any) != 0;

        public struct Crossed { public TrackPath.Point At; public float Z, Up; }

        /// <summary>A track or road in a tunnel, as it was built.</summary>
        private bool Buried(Entity e) => m_Entities.HasComponent<Composition>(e) && m_Entities.GetComponentData<Composition>(e).m_Edge is Entity part && m_Entities.HasComponent<NetCompositionData>(part)
            && (m_Entities.GetComponentData<NetCompositionData>(part).m_Flags.m_General & CompositionFlags.General.Tunnel) != 0;

        /// <summary>Where other train tracks cross the line; Up: how far over it they are there. Nearly level ones are left out: those are its own.</summary>
        public List<Crossed> Crossings(Alignment line)
        {
            var r = new List<Crossed>();
            var survey = new Survey(line);
            using NativeList<float3> points = Points(line, -2f, 2f, line.Z0, line.Z1, 20f, out Bounds2 area);
            using NativeList<Entity> found = Find(true, area);
            for (int i = 0; i < found.Length; i++)
            {
                if (!IsTrainTrack(found[i]) || !m_Entities.HasComponent<Edge>(found[i]) || !m_Entities.HasComponent<Curve>(found[i])) continue;
                if (Buried(found[i])) continue;       // under the ground there is no station to join, so nothing is said about it
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(found[i]).m_Bezier;
                int n = (int)math.max(4f, math.ceil(MathUtils.Length(c.xz) / 3f));
                float before = float.NaN;
                for (int j = 0; j <= n; j++)
                {
                    float t = j / (float)n;
                    float3 p = MathUtils.Position(c, t);
                    if (!survey.Locate(N(p), out float x, out float up, out float z)) { before = float.NaN; continue; }
                    if (!float.IsNaN(before) && before < 0f != x < 0f && math.abs(before) + math.abs(x) < 12f && math.abs(before) + math.abs(x) > 0.3f)
                    {
                        float at = (j - math.abs(x) / (math.abs(before) + math.abs(x))) / n;
                        float3 there = MathUtils.Position(c, at);
                        if (!survey.Locate(N(there), out _, out float over, out float along)) { over = up; along = z; }
                        if (math.abs(over) > 3f) r.Add(new Crossed { At = new TrackPath.Point { Edge = found[i], T = at, Position = there }, Z = along, Up = over });
                    }
                    before = x;
                }
            }
            return r;
        }

        /// <summary>How far aside to look for the tracks of a station of this layout.</summary>
        public static float Reach(Layout plan) => math.max(62f, Survey.Half(plan) + 25f);

        /// <summary>
        /// Looks at all train tracks beside the line. "nets": what the numbers of the survey's lanes stand for, tracks and the nodes between them. "planned": a station is to be built there;
        /// joints of tracks right behind its ends, where these go to the side, will begin there then, so the tracks are taken as they are without them.
        /// </summary>
        /// "plan": the tracks the station takes in; the joints of others beside them stay as they are.
        public Survey Look(Alignment line, out List<Entity> nets, float reach = 62f, bool planned = false, Layout plan = null)
        {
            nets = new List<Entity>();
            var lanes = new List<Survey.Lane>();
            using NativeList<float3> points = Points(line, -reach, reach, line.Z0, line.Z1, 31f, out Bounds2 area);
            // what begins right behind the ends, too: along an axis of the map the area ends with the platforms
            if (planned) { area.min -= 5f; area.max += 5f; }
            using NativeList<Entity> found = Find(true, area);
            Dictionary<Entity, List<Bezier4x3>> unjoined = null;
            if (planned)
                try { unjoined = Unjoined(line, found, plan); }
                catch (System.Exception e) { if (!s_UnjoinedFailed) Mod.Log.Error(e, "Could not tell what the tracks are like without their joints"); s_UnjoinedFailed = true; }
            List<Survey.Lane> laid = unjoined == null ? null : new List<Survey.Lane>();
            for (int i = 0; i < found.Length; i++)
            {
                Entity net = found[i];
                if (nets.Contains(net) || !OnTrainTrack(net) || !m_Entities.HasBuffer<SubLane>(net)) continue;
                int id = DisplaySystem.OfOther(m_Entities, net) ? -1 : nets.Count;     // tracks of other buildings can only be in the way
                nets.Add(net);
                if (unjoined != null && unjoined.TryGetValue(net, out List<Bezier4x3> rails))
                {
                    foreach (Bezier4x3 c in rails) lanes.Add(new Survey.Lane { A = N(c.a), B = N(c.b), C = N(c.c), D = N(c.d), Id = id });
                    AsLaid(net, id, laid);
                    continue;
                }
                int from = lanes.Count;
                AsLaid(net, id, lanes);
                for (int j = from; laid != null && j < lanes.Count; j++) laid.Add(lanes[j]);
            }
            return new Survey(line, lanes) { Laid = laid };
        }

        private void AsLaid(Entity net, int id, List<Survey.Lane> to)
        {
            DynamicBuffer<SubLane> l = m_Entities.GetBuffer<SubLane>(net, true);
            for (int j = 0; j < l.Length; j++)
            {
                Entity lane = l[j].m_SubLane;
                if (!m_Entities.HasComponent<TrackLane>(lane) || !m_Entities.HasComponent<Curve>(lane)) continue;
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(lane).m_Bezier;
                to.Add(new Survey.Lane { A = N(c.a), B = N(c.b), C = N(c.c), D = N(c.d), Id = id });
            }
        }

        private static bool s_UnjoinedFailed;

        /// <summary>
        /// The nets that lead from a planned station to a node behind its ends where the tracks go to the side, with their rails as they are up to that node, and these nodes without any.
        /// Not where a station stands on the net already.
        /// </summary>
        private Dictionary<Entity, List<Bezier4x3>> Unjoined(Alignment line, NativeList<Entity> found, Layout plan)
        {
            const float inside = 0.3f, farthest = 60f;
            RailLaneSystem rails = m_World.GetOrCreateSystemManaged<RailLaneSystem>();
            JointShapeSystem joints = m_Joints ??= m_World.GetOrCreateSystemManaged<JointShapeSystem>();
            Survey survey = null;
            Dictionary<Entity, List<Bezier4x3>> r = null;
            var ends = new Dictionary<Entity, bool2>();
            for (int i = 0; i < found.Length; i++)
            {
                Entity node = found[i];
                if (!Real(node) || !m_Entities.HasComponent<Game.Net.Node>(node) || !m_Entities.HasBuffer<ConnectedEdge>(node) || r != null && r.ContainsKey(node) || !OnTrainTrack(node) || !rails.GoesAside(node) || !rails.GivesWay(node, Entity.Null)) continue;
                survey ??= new Survey(line);
                DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
                for (int j = 0; j < edges.Length; j++)
                {
                    Entity edge = edges[j].m_Edge;
                    if (!Real(edge) || !IsTrainTrack(edge) || rails.AtStation(edge)) continue;
                    Edge its = m_Entities.GetComponentData<Edge>(edge);
                    bool start = its.m_Start == node;
                    if (!start && its.m_End != node) continue;
                    Bezier4x3 c = m_Entities.GetComponentData<Curve>(edge).m_Bezier;
                    // the net begins at the end of the platforms or behind it, and leads in under them
                    if (!survey.Locate(N(start ? c.a : c.d), out _, out float up, out float z, farthest) || math.abs(up) > 4f || z > line.Z0 + inside && z < line.Z1 - inside) continue;
                    float2 way = start ? MathUtils.StartTangent(c).xz : -MathUtils.EndTangent(c).xz, along = (At(line, 0f, math.clamp(z, line.Z0, line.Z1 - 1f) + 1f) - At(line, 0f, math.clamp(z, line.Z0, line.Z1 - 1f))).xz;
                    if (math.dot(way, along) > 0f != z < line.Mid) continue;
                    if (plan != null && !TakesIn(plan, survey, c, start)) continue;
                    ends.TryGetValue(edge, out bool2 which);
                    if (start) which.x = true; else which.y = true;
                    ends[edge] = which;
                    (r ??= new Dictionary<Entity, List<Bezier4x3>>())[node] = new List<Bezier4x3>();
                }
            }
            foreach (KeyValuePair<Entity, bool2> e in ends)
            {
                List<Bezier4x3> its = e.Value.x ? joints.Unjoined(e.Key, true) : joints.Rest(e.Key, false);
                its.AddRange(e.Value.y ? joints.Unjoined(e.Key, false) : joints.Rest(e.Key, true));
                r[e.Key] = its;
            }
            return r;
        }

        /// <summary>Is this net one of the tracks of the planned station, where it comes in under the platforms? One that never does is not told apart.</summary>
        private static bool TakesIn(Layout plan, Survey survey, Bezier4x3 c, bool start)
        {
            const int n = 64;
            for (int i = 0; i <= n; i++)
            {
                if (!survey.Locate(N(MathUtils.Position(c, start ? i / (float)n : 1f - i / (float)n)), out float x, out _, out float z)) continue;
                float least = float.MaxValue, most = float.MinValue;
                foreach (float t in plan.Tracks) { float at = plan.At(t, z); least = math.min(least, at); most = math.max(most, at); }
                return x > least - 2.5f && x < most + 2.5f;     // a net of several tracks lies between them
            }
            return true;
        }

        private static V3 N(float3 v) => new V3(v.x, v.y, v.z);

        /// <summary>A switch or a level crossing on one of the station's tracks.</summary>
        public bool Switches(Survey survey, Layout plan, List<Entity> nets, TrackPath path)
        {
            foreach (Entity n in nets)
            {
                if (!m_Entities.HasComponent<Game.Net.Node>(n) || !path.Branches(n)) continue;
                if (!survey.Locate(N(m_Entities.GetComponentData<Game.Net.Node>(n).m_Position), out float x, out float up, out float z) || math.abs(up) > 3f) continue;
                float reach = math.max(NetTracks.Usual, NetTracks.HalfAt(m_Entities, n)) + 0.3f;         // the node of a double track lies between its tracks
                foreach (float t in plan.Tracks) if (math.abs(plan.At(t, z) - x) < reach) return true;
            }
            return false;
        }

        /// <summary>The tracks that trains of this station stop on; one that only reaches in by a few metres does not count.</summary>
        public List<Entity> TracksUnder(StationShape shape, bool through = false)
        {
            var r = new List<Entity>();
            Survey survey = Look(shape.Line, out List<Entity> nets, Reach(shape.Plan));
            float[] tracks = through ? shape.Plan.Tracks : shape.Plan.ServedTracks;
            HashSet<int> known = survey.Lanes(shape.Plan, tracks);
            foreach (int id in known) if (IsTrainTrack(nets[id])) r.Add(nets[id]);
            for (int i = 0; i < nets.Count; i++) if (!known.Contains(i) && IsTrainTrack(nets[i]) && Reaches(shape, survey, nets[i], tracks)) r.Add(nets[i]);
            return r;
        }

        private const float LeastUnder = 12f, NoLimit = 1e6f;

        /// <summary>
        /// Enough of this track is under the platforms, by the line it was laid along. Its own rails do not always tell: most of a short one may have gone into the joints at its ends.
        /// Left out, it would leave the end of the station's tracks, with rails from one to the other, between the platforms.
        /// </summary>
        private bool Reaches(StationShape shape, Survey survey, Entity track, float[] tracks)
        {
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
            float length = MathUtils.Length(c.xz), under = 0f, before = float.NaN;
            List<float> at = length < LeastUnder ? null : NetTracks.Across(m_Entities, track);
            if (at == null || at.Count == 0) return false;
            int n = (int)math.clamp(math.ceil(length / 2f), 6f, 400f);
            for (int i = 0; i <= n; i++)
            {
                if (!survey.Locate(N(MathUtils.Position(c, i / (float)n)), out float x, out float up, out float z) || math.abs(up) >= 2f) { before = float.NaN; continue; }
                if (!float.IsNaN(before))
                {
                    float way = z >= before ? 1f : -1f;
                    if (at.Exists(a => System.Array.Exists(tracks, t => math.abs(x + way * a - shape.Plan.At(t, z)) < 1f))) under += length / n;
                }
                before = z;
            }
            return under >= LeastUnder;
        }

        /// <summary>
        /// How many metres from its start and from its end a joint may take of a track of this station: as far as the platforms. NoLimit where the platforms were built along the
        /// rails of such a joint; without it they would not fit any more.
        /// </summary>
        public float2 Free(StationShape shape, Entity track)
        {
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
            var survey = new Survey(shape.Line);
            float length = MathUtils.Length(c.xz);
            int n = (int)math.clamp(math.ceil(length / 2f), 6f, 400f), first = -1, last = -1;
            var there = new (float X, float Z)[n + 1];
            for (int i = 0; i <= n; i++)
            {
                if (!survey.Locate(N(MathUtils.Position(c, i / (float)n)), out float x, out _, out float z)) continue;
                there[i] = (x, z);
                if (first < 0) first = i;
                last = i;
            }
            if (first < 0) return NoLimit;
            // where the platforms begin between the last place behind them and the first one beside them
            float Edge(int off, int on)
            {
                if (off < 0 || off > n) return on < n / 2 ? 0f : length;
                float a = off / (float)n, b = on / (float)n;
                for (int k = 0; k < 12; k++) { float m = (a + b) * 0.5f; if (survey.Locate(N(MathUtils.Position(c, m)), out _, out _, out _)) b = m; else a = m; }
                return MathUtils.Length(c.xz, new Bounds1(0f, (a + b) * 0.5f));
            }
            float each = length / n;
            float2 r = math.max(0f, new float2(first == 0 ? 0f : Edge(first - 1, first), last == n ? 0f : length - Edge(last + 1, last)));
            if (shape.Plan.Spread == null || last - first < 2) return r;

            // Which track of the plan is which of this net, by the place where they fit best; from there on to both ends, how far the platforms' tracks go to the side.
            float way = there[last].Z > there[first].Z ? 1f : -1f;
            List<float> at = NetTracks.Across(m_Entities, track);
            float Off(int i, float a, float t) => math.abs(there[i].X + way * a - shape.Plan.At(t, there[i].Z));
            int best = -1; float least = float.MaxValue; List<(float A, float T)> pairs = null;
            for (int i = first; i <= last; i++)
            {
                var fit = new List<(float, float)>(); float sum = 0f;
                foreach (float a in at) foreach (float t in shape.Plan.Tracks) if (Off(i, a, t) is float off && off < 0.6f) { fit.Add((a, t)); sum += off; break; }
                if (fit.Count == 0) continue;
                sum = sum / fit.Count - fit.Count;      // most of them first
                if (sum < least) { least = sum; best = i; pairs = fit; }
            }
            if (best < 0) return r;
            const float aside = 0.25f, reach = 100f;
            for (int i = first; i < best && i * each < reach; i++) if (pairs.Exists(p => Off(i, p.A, p.T) > aside)) { r.x = NoLimit; break; }
            for (int i = last; i > best && (n - i) * each < reach; i--) if (pairs.Exists(p => Off(i, p.A, p.T) > aside)) { r.y = NoLimit; break; }
            return r;
        }

        /// <summary>
        /// How many metres of the platforms of a station, from the start of its line and from its end, have the rails of a joint under them that was made longer, where trains may change over to
        /// other tracks: what stands on these can only go where that very rail leads. Also for a station that is only planned.
        /// </summary>
        public float2 Taken(StationShape shape)
        {
            float2 r = 0f;
            JointShapeSystem joints = m_Joints ??= m_Entities.World.GetOrCreateSystemManaged<JointShapeSystem>();
            var survey = new Survey(shape.Line);
            float reach = Reach(shape.Plan);
            float Along(float3 p) => survey.Locate(N(p), out float x, out _, out float z, 120f) && math.abs(x) < reach ? z : float.NaN;
            List<Entity> near = joints.Longer().FindAll(n => !float.IsNaN(Along(m_Entities.GetComponentData<Game.Net.Node>(n).m_Position)));
            if (near.Count == 0) return r;
            List<Entity> under = TracksUnder(shape);
            foreach (Entity track in under)
            {
                Edge ends = m_Entities.GetComponentData<Edge>(track);
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
                float2 free = 0f;
                bool known = false;
                foreach (bool start in new[] { true, false })
                {
                    Entity node = start ? ends.m_Start : ends.m_End;
                    if (!near.Contains(node) || !LeadsAway(node, under) || !m_Entities.HasBuffer<SubLane>(track)) continue;
                    // where the rails of the net itself end
                    float mouth = start ? 1f : 0f;
                    DynamicBuffer<SubLane> lanes = m_Entities.GetBuffer<SubLane>(track, true);
                    for (int i = 0; i < lanes.Length; i++)
                    {
                        Entity lane = lanes[i].m_SubLane;
                        if (!m_Entities.HasComponent<TrackLane>(lane) || !m_Entities.HasComponent<Curve>(lane)) continue;
                        Bezier4x3 l = m_Entities.GetComponentData<Curve>(lane).m_Bezier;
                        foreach (float3 p in new[] { l.a, l.d }) { NetTracks.Aside(c, p, out float t); mouth = start ? math.min(mouth, t) : math.max(mouth, t); }
                    }
                    float at = Along(MathUtils.Position(c, mouth)), from = Along(start ? c.a : c.d), middle = Along(MathUtils.Position(c, start ? 0.6f : 0.4f));
                    if (float.IsNaN(at) || float.IsNaN(from) || float.IsNaN(middle)) continue;
                    bool last = from > middle;
                    float taken = last ? shape.Line.Z1 - at : at - shape.Line.Z0;
                    // more than that is no joint at an end, but one where a track turns off along the way
                    if (taken <= 0f || taken > 0.4f * shape.Line.Length) continue;
                    if (!known) { free = Free(shape, track); known = true; }
                    // where the platforms do not follow its rails it makes room for them as soon as they stand
                    if (!joints.IsSwitch(node) && !IsBent(start ? free.x : free.y))
                    {
                        if (m_World.GetOrCreateSystemManaged<RailLaneSystem>().GivesWay(node, track)) continue;
                        taken = math.min(taken, GameJoint);
                    }
                    if (last) r.y = math.max(r.y, taken); else r.x = math.max(r.x, taken);
                }
            }
            return r;
        }

        private JointShapeSystem m_Joints;

        /// <summary>A joint as the game makes it takes about so many metres of a net.</summary>
        private const float GameJoint = 10f;

        /// <summary>A track ends there that is not one of these.</summary>
        private bool LeadsAway(Entity node, List<Entity> these)
        {
            if (!m_Entities.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++) if (!these.Contains(edges[i].m_Edge) && IsTrainTrack(edges[i].m_Edge)) return true;
            return false;
        }

        /// <summary>The platforms were built along the rails of a joint there, see Free.</summary>
        public static bool IsBent(float free) => free >= NoLimit;

        /// <summary>A part of this track is over the hall of the station.</summary>
        public bool OverHall(StationShape shape, Entity track)
        {
            Curve c = m_Entities.GetComponentData<Curve>(track);
            var survey = new Survey(shape.Line);
            float hall = Viaduct.End(shape.Extra) - 1f;
            bool Under(float z) { foreach (StationShape.Section s in shape.Sections) if (s.Elevated && math.abs(z - (s.At - shape.At)) < hall) return true; return false; }
            int n = (int)math.clamp(math.ceil(c.m_Length / 2f), 4f, 400f);
            for (int i = 0; i <= n; i++) if (survey.Locate(N(MathUtils.Position(c.m_Bezier, i / (float)n)), out _, out _, out float z) && Under(z)) return true;
            return false;
        }

        /// <summary>On which sides of this track, seen in its own direction, a platform of the station lies.</summary>
        public void PlatformsAt(StationShape shape, Entity track, out bool left, out bool right)
        {
            left = right = false;
            if (!Beside(shape, track, out float x, out float z, out bool along)) return;
            List<float> at = NetTracks.Across(m_Entities, track);
            if (NetTracks.IsWide(at))
            {
                // only a platform beside its outermost tracks is at its edge; one between its tracks is not
                float far = along ? at[at.Count - 1] : -at[0], near = along ? at[0] : -at[at.Count - 1];
                foreach (Layout.Platform p in shape.Plan.Platforms)
                {
                    if (p.Left >= 0 && math.abs(shape.Plan.At(shape.Plan.Tracks[p.Left], z) - x - far) < 0.6f) { if (along) right = true; else left = true; }
                    if (p.Right >= 0 && math.abs(shape.Plan.At(shape.Plan.Tracks[p.Right], z) - x - near) < 0.6f) { if (along) left = true; else right = true; }
                }
                return;
            }
            // the edge of a single or double track: its rails are at most 2 m from its middle
            foreach (Layout.Platform p in shape.Plan.Platforms)
            {
                if (p.Left >= 0 && math.abs(shape.Plan.At(shape.Plan.Tracks[p.Left], z) - x) < 2.6f) { if (along) right = true; else left = true; }
                if (p.Right >= 0 && math.abs(shape.Plan.At(shape.Plan.Tracks[p.Right], z) - x) < 2.6f) { if (along) left = true; else right = true; }
            }
        }

        /// <summary>Which tracks of a net with more than two have a platform of this station, and where one lies between them; adds to what "wide" knows already, null for other nets.</summary>
        public WideTrack Serve(StationShape shape, Entity track, WideTrack wide)
        {
            if (wide == null)
            {
                List<float> at = NetTracks.Across(m_Entities, track);
                if (!NetTracks.IsWide(at)) return null;
                wide = new WideTrack(at);
            }
            if (!Beside(shape, track, out float x, out float z, out bool along)) return wide;
            float Mine(int t) => (shape.Plan.At(shape.Plan.Tracks[t], z) - x) * (along ? 1f : -1f);
            foreach (Layout.Platform p in shape.Plan.Platforms)
            {
                if (p.Left >= 0) wide.Serve(Mine(p.Left));
                if (p.Right >= 0) wide.Serve(Mine(p.Right));
                if (p.Island) wide.Split(along ? Mine(p.Left) : Mine(p.Right));
            }
            return wide;
        }

        /// <summary>Where the middle of this track is, seen from the station, at the place nearest to the station's own middle; "along": it runs the same way.</summary>
        private bool Beside(StationShape shape, Entity track, out float x, out float z, out bool along)
        {
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
            var survey = new Survey(shape.Line);
            float first = 0f, last = 0f;
            x = z = 0f;
            int n = 0;
            for (int i = 0; i <= 20; i++)
            {
                if (!survey.Locate(N(MathUtils.Position(c, i / 20f)), out float px, out _, out float pz)) continue;
                if (n++ == 0) first = pz;
                last = pz;
                if (n == 1 || math.abs(pz) < math.abs(z)) { x = px; z = pz; }
            }
            along = last > first;
            return n >= 2;
        }

        /// <summary>From the outer edge of the square to the nearest road or footpath on that side.</summary>
        public float ToRoad(Alignment line, Layout plan, int side, bool streets = false)
        {
            float3 from = Low(line, side * (plan.SquareX1 + Out), (SquareZ0 + SquareZ1) / 2f), track = Low(line, 0f, (SquareZ0 + SquareZ1) / 2f);
            return ToRoad(from, math.normalizesafe(from.xz - track.xz), streets);
        }

        /// <summary>Straight on in the direction "away" to the edge of a street, at most so far; -1: there is none.</summary>
        public float Ahead(float3 from, float2 away, float most, float step = 0.1f)
        {
            float best = -1f;
            using NativeList<Entity> nets = Find(true, new Bounds2(from.xz - 60f, from.xz + 60f));
            for (int i = 0; i < nets.Length; i++)
            {
                if (!IsRoad(nets[i], out Bezier4x3 c, out float half)) continue;
                NetData net = m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(nets[i]).m_Prefab);
                if ((net.m_RequiredLayers & Layer.Road) == 0) continue;
                for (float s = 0f; s <= most && (best < 0f || s < best); s += step)
                {
                    float2 p = from.xz + away * s;
                    if (MathUtils.Distance(c.xz, p, out float t) > half || math.abs(MathUtils.Position(c, t).y - from.y) > 7f) continue;    // the game joins what is less than 8 m higher or lower
                    best = s;
                    break;
                }
            }
            return best;
        }

        /// <summary>From the middle of a lot's front edge that looks "away".</summary>
        public float ToRoad(float3 from, float2 away, bool streets)
        {
            float best = float.MaxValue;
            using NativeList<Entity> nets = Find(true, new Bounds2(from.xz - Search, from.xz + Search));
            for (int i = 0; i < nets.Length; i++)
            {
                if (!IsRoad(nets[i], out Bezier4x3 c, out float half)) continue;
                NetData net = m_Entities.GetComponentData<NetData>(m_Entities.GetComponentData<PrefabRef>(nets[i]).m_Prefab);
                if ((net.m_RequiredLayers & (streets ? Layer.Road : Layer.Road | Layer.Pathway)) == 0) continue;
                float d = MathUtils.Distance(c.xz, from.xz, out float t) - half;
                float3 p = MathUtils.Position(c, t);
                if (d > Search || math.abs(p.y - from.y) > 12f || math.dot(p.xz - from.xz, away) < -8f) continue;     // across the track is not reachable from here
                best = math.min(best, math.max(d, 0f));
            }
            return best;
        }
    }
}
