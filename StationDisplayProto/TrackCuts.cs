using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// Nodes on elevated tracks right behind the ends of a station. A viaduct has its railing or not from node to node; without
    /// these the railing taken off beside the platforms was missing far beyond them too. Where the ground comes up to the tracks at
    /// one end, there is a node beside the hall as well: from there on the tracks stay on their embankment (OnPillars). The nodes are the game's own "add a
    /// node to a track", ordered here and then built or refused by the game like anything a player lays.
    /// </summary>
    public sealed partial class TrackCuts
    {
        public struct Cut { public Entity Track; public float T; public float3 At; public HashSet<Entity> Others; }     // the last: nodes that were near there before it was made, of tracks over or under this one

        private const float Beyond = 0.5f;      // the node lies this far behind the platform's end
        private const float Least = 20f;        // shorter pieces are not cut off: the game needs 8 m on both sides of a node for its rails

        private const float LeastDeep = TrackPath.LeastPiece;    // in a cutting a gap in the wall is worse than a short piece, and so is a short piece under the platforms than a track that cannot be a part of its station
        private const float LeastToJoint = 22.5f; // behind the platforms, up to where other tracks begin: the rails need the room, and as far as that a track is a part of the station with all of it

        private readonly EntityManager m_Entities;
        private readonly Site m_Site;
        private readonly TerrainSystem m_Terrain;
        private readonly WaterSystem m_Water;
        private readonly EntityQuery m_Nodes;
        private readonly JointShapeSystem m_Joints;
        private readonly List<Entity> m_Orders = new List<Entity>();

        public TrackCuts(World world, Site site, EntityQuery nodes)
        {
            m_Entities = world.EntityManager;
            m_Site = site;
            m_Terrain = world.GetOrCreateSystemManaged<TerrainSystem>();
            m_Water = world.GetOrCreateSystemManaged<WaterSystem>();
            m_Nodes = nodes;
            m_Joints = world.GetOrCreateSystemManaged<JointShapeSystem>();
        }

        public static EntityQueryDesc[] Nodes => DisplaySystem.WithOwned(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<Node>() }, None = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() } });

        /// <summary>Where the tracks of this station go on behind its ends without a node. "all": wherever they do, as they are to be parts of the station; else only where its looks need one.</summary>
        public List<Cut> Find(StationShape shape, bool all = false)
        {
            var r = new List<Cut>();
            bool deep = shape.Cut != null;      // there the game's walls go on up to the next node, or are missing
            if (!shape.AnyElevated && !deep && !all) return r;
            var survey = new Survey(shape.Line);
            float hall = Viaduct.End(shape.Extra) + 1f;
            foreach (Entity track in m_Site.TracksUnder(shape, deep || all))
            {
                m_Site.PlatformsAt(shape, track, out bool left, out bool right);
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
                bool Along(float t, out float z) => survey.Locate(N(MathUtils.Position(c, t)), out _, out _, out z, 60f);
                var places = new List<float>();
                if (left || right || deep || all)      // else its railing stays
                {
                    // not where the platforms were built along the rails of a joint: a node there would leave no room for it
                    float2 free = deep ? 0f : m_Site.Free(shape, track);
                    bool along = Along(0f, out float from0) && Along(1f, out float to0) ? to0 > from0 : math.dot(MathUtils.Tangent(c, 0.5f).xz, Direction(shape.Line)) > 0f;
                    if (!Site.IsBent(along ? free.x : free.y)) places.Add(shape.Line.Z0 - Beyond);
                    if (!Site.IsBent(along ? free.y : free.x)) places.Add(shape.Line.Z1 + Beyond);
                }
                int atEnds = places.Count;
                foreach (StationShape.Section s in shape.Sections)
                {
                    if (!s.Elevated) continue;
                    // up to the ends of the station or the next hall on the ground under the tracks
                    float at = s.At - shape.At, from = shape.Line.Z0, to = shape.Line.Z1;
                    foreach (StationShape.Section o in shape.Sections)
                    {
                        if (!o.Elevated || o == s) continue;
                        float there = o.At - shape.At;
                        if (there > at) to = math.min(to, there - hall); else from = math.max(from, there + hall);
                    }
                    if (at - hall - from >= Least && Low(c, z => z < at - hall && z > from, Along)) places.Add(at - hall);
                    if (to - at - hall >= Least && Low(c, z => z > at + hall && z < to, Along)) places.Add(at + hall);
                }
                foreach (StationShape.Section s in shape.Sections)
                {
                    if (!s.Bare) continue;
                    // from the place on where the game itself would build a viaduct; before it the track stays on its embankment
                    float at = s.At - shape.At;
                    foreach (int g in new[] { 1, -1 })
                    {
                        if ((g > 0 ? s.From : s.To) == null) continue;
                        float begin = at + (g > 0 ? s.Spec.Z0 : s.Spec.Z1), end = at + (g > 0 ? s.Spec.Z1 : s.Spec.Z0), d = 0f;
                        while (d < math.abs(end - begin) && Down(shape.Line, begin + g * d) < Embankment + 0.2f) d += 1f;
                        float place = begin + g * d;
                        if (d < math.abs(end - begin) && places.TrueForAll(q => math.abs(q - place) >= Least)) places.Add(place);
                    }
                }
                for (int number = 0; number < places.Count; number++)
                {
                    float place = places[number];
                    const int n = 200;
                    bool had = Along(0f, out float before);
                    for (int i = 1; i <= n; i++)
                    {
                        bool has = Along(i / (float)n, out float z);
                        if (had && has && (before - place) * (z - place) <= 0f && before != z)
                        {
                            float a = (i - 1) / (float)n, b = i / (float)n;
                            bool rising = z > before;
                            for (int k = 0; k < 20; k++)
                            {
                                float m = (a + b) / 2f;
                                Along(m, out float zm);
                                if ((before - place) * (zm - place) <= 0f) b = m; else { a = m; before = zm; }
                            }
                            float t = (a + b) / 2f;
                            float least = deep || all && number < atEnds ? LeastDeep : Least, first = MathUtils.Length(c, new Bounds1(0f, t)), rest = MathUtils.Length(c, new Bounds1(t, 1f));
                            bool fine = first >= least && rest >= least;
                            if (fine && !deep && number < atEnds)
                            {
                                Edge ends = m_Entities.GetComponentData<Edge>(track);
                                bool behind = place > shape.Line.Mid == rising;     // the platforms end there, and the track goes on to its end
                                fine = IsEnough(behind ? rest : first, shape, track, behind ? ends.m_End : ends.m_Start);
                            }
                            if (fine)
                                r.Add(new Cut { Track = track, T = t, At = MathUtils.Position(c, t) });
                            break;
                        }
                        had = has;
                        before = z;
                    }
                }
            }
            return r;
        }

        /// <summary>In a cutting: 0 when all tracks of this station have a node behind its ends, or get one; else how far from a node an end has to be for that.</summary>
        public float NoRoom(StationShape shape)
        {
            float r = 0f;
            var survey = new Survey(shape.Line);
            foreach (Entity track in m_Site.TracksUnder(shape, true))
            {
                Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
                float near = TrackPath.Near(m_Entities, track), needs = TrackPath.Needs(near);
                foreach (float place in new[] { shape.Line.Z0 - Beyond, shape.Line.Z1 + Beyond })
                {
                    const int n = 32;
                    bool Along(float t, out float z) => survey.Locate(N(MathUtils.Position(c, t)), out _, out _, out z, 60f);
                    bool had = Along(0f, out float before);
                    for (int i = 1; i <= n; i++)
                    {
                        bool has = Along(i / (float)n, out float z);
                        if (had && has && before != z && (before - place) * (z - place) <= 0f)
                        {
                            float t = (i - 1f + (place - before) / (z - before)) / n, first = MathUtils.Length(c, new Bounds1(0f, t)), rest = MathUtils.Length(c, new Bounds1(t, 1f));
                            if (math.min(first, rest) > 0.6f && math.min(first, rest) < needs - 0.05f) r = math.max(r, near);
                            break;
                        }
                        had = has;
                        before = z;
                    }
                }
            }
            return r;
        }

        /// <summary>The way a station's line goes in its middle.</summary>
        private static float2 Direction(Alignment line)
        {
            float3 At(float z) => Working.F(StationShape.ToMap(line, line.Map(new System.Numerics.Vector3(0f, 0f, z))));
            return math.normalizesafe((At(line.Mid + 1f) - At(line.Mid - 1f)).xz);
        }

        /// <summary>From the track down to the ground, at z of the station.</summary>
        private float Down(Alignment line, float z)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            float3 p = Working.F(StationShape.ToMap(line, line.Map(new System.Numerics.Vector3(0f, 0f, z))));
            return heights.isCreated ? p.y - TerrainUtils.SampleHeight(ref heights, p) : 0f;
        }

        private delegate bool Finder(float t, out float z);

        /// <summary>The game would build an embankment somewhere on this part of the track, or lay it on the ground.</summary>
        private bool Low(Bezier4x3 c, Predicate<float> part, Finder along)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return false;
            for (int i = 0; i <= 100; i++)
            {
                if (!along(i / 100f, out float z) || !part(z)) continue;
                float3 p = MathUtils.Position(c, i / 100f);
                if (p.y - TerrainUtils.SampleHeight(ref heights, p) < Embankment) return true;
            }
            return false;
        }

        private const float Embankment = 3.9f;      // the game's limit is 4 m

        /// <summary>Is there enough of a track from the end of the platforms to this node, at its end, for one more node between them?</summary>
        private bool IsEnough(float rest, StationShape shape, Entity track, Entity node)
            => rest >= LeastDeep && (shape.Cut != null || rest >= LeastToJoint || rest >= Least && !m_Joints.IsLong(node) || UnderAnother(shape, track, node));

        /// <summary>A track that goes on under the platforms of another station, up to this node, can be a part of neither, unless it is cut between them.</summary>
        private bool UnderAnother(StationShape shape, Entity track, Entity node)
        {
            float3 end = m_Entities.GetComponentData<Node>(node).m_Position;
            m_Display ??= m_Entities.World.GetOrCreateSystemManaged<DisplaySystem>();
            foreach (StationShape s in m_Display.Standing())
                foreach (StationShape o in new[] { s, s.Cross?.Lower })
                    if (o != null && o.Name != shape.Name && math.distance(new float2(o.Line.Origin.X, o.Line.Origin.Z), new float2(shape.Line.Origin.X, shape.Line.Origin.Z)) < o.Line.Length + shape.Line.Length + 200f
                        && new Survey(o.Line).Locate(N(end), out float x, out _, out _, 1f) && math.abs(x) < Survey.Half(o.Plan) && m_Site.TracksUnder(o, true).Contains(track)) return true;
            return false;
        }
        private DisplaySystem m_Display;

        /// <summary>Asks the game for the nodes; it shows them as its tools do, to be applied with the next frame. "room": also where a long joint is.</summary>
        public void Order(List<Cut> cuts, bool room = false)
        {
            Drop();
            if (room) m_Joints.Shorten(cuts.ConvertAll(c => c.Track));
            using NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < cuts.Count; i++)
            {
                Cut cut = cuts[i];
                cut.Others = new HashSet<Entity>();
                foreach (Entity n in nodes) if (IsNear(m_Entities.GetComponentData<Node>(n).m_Position, cut.At)) cut.Others.Add(n);
                cuts[i] = cut;
                var point = new CoursePos
                {
                    m_Entity = cut.Track,
                    m_Position = cut.At,
                    m_Rotation = NetUtils.GetNodeRotation(MathUtils.Tangent(m_Entities.GetComponentData<Curve>(cut.Track).m_Bezier, cut.T)),
                    m_SplitPosition = cut.T,
                    m_Flags = CoursePosFlags.IsFirst | CoursePosFlags.IsLast,
                    m_ParentMesh = -1,
                    m_Elevation = new float2(Height(cut.At)),   // the game puts the node this far above the ground
                };
                var course = new NetCourse { m_Curve = new Bezier4x3(cut.At, cut.At, cut.At, cut.At), m_FixedIndex = -1, m_StartPosition = point, m_EndPosition = point };
                course.m_EndPosition.m_CourseDelta = 1f;
                Entity e = m_Entities.CreateEntity();
                m_Orders.Add(e);
                m_Entities.AddComponentData(e, new CreationDefinition { m_Prefab = m_Entities.GetComponentData<PrefabRef>(cut.Track).m_Prefab, m_RandomSeed = 1 + cut.Track.Index, m_Flags = CreationFlags.SubElevation });
                m_Entities.AddComponentData(e, course);
                m_Entities.AddComponent<Updated>(e);
            }
        }

        /// <summary>The orders themselves are not needed after the frame they were given in.</summary>
        public void Drop()
        {
            foreach (Entity e in m_Orders) if (m_Entities.Exists(e)) m_Entities.DestroyEntity(e);
            m_Orders.Clear();
        }

        /// <summary>The track may have been changed while the game looked at the orders.</summary>
        public bool StillThere(List<Cut> cuts)
        {
            foreach (Cut c in cuts) if (!m_Entities.Exists(c.Track) || m_Entities.HasComponent<Deleted>(c.Track) || !m_Entities.HasComponent<Edge>(c.Track)) return false;
            return true;
        }

        private float Height(float3 p)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return 0f;
            WaterSurfaceData<SurfaceWater> water = m_Water.GetSurfaceData(out Unity.Jobs.JobHandle ready);
            ready.Complete();
            return p.y - (water.isCreated ? WaterUtils.SampleHeight(ref water, ref heights, p) : TerrainUtils.SampleHeight(ref heights, p));
        }

        private static bool IsNear(float3 node, float3 cut) => math.distance(node.xz, cut.xz) <= 1.5f && math.abs(node.y - cut.y) <= 5f;

        /// <summary>The node that was made for a cut, joining two or more tracks; none if there is no such.</summary>
        public Entity NodeAt(Cut cut)
        {
            using NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp);
            return NodeAt(cut, nodes, out _);
        }

        private Entity NodeAt(Cut cut, NativeArray<Entity> nodes, out List<Entity> tracks)
        {
            // a track that passes over or under this one may have a node there as well
            tracks = null;
            Entity best = Entity.Null;
            float least = float.MaxValue;
            foreach (Entity e in nodes)
            {
                Node node = m_Entities.GetComponentData<Node>(e);
                float away = math.distance(node.m_Position, cut.At);
                if (away >= least || !IsNear(node.m_Position, cut.At) || cut.Others != null && cut.Others.Contains(e) || !m_Entities.HasBuffer<ConnectedEdge>(e)) continue;
                var its = new List<Entity>();
                DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(e, true);
                for (int i = 0; i < edges.Length; i++) if (m_Site.IsTrainTrack(edges[i].m_Edge)) its.Add(edges[i].m_Edge);
                if (its.Count < 2) continue;
                best = e; least = away; tracks = its;
            }
            return best;
        }

        /// <summary>How many of the nodes are there now; those the game has set a little too high or low go back to the track's height.</summary>
        public int Level(List<Cut> cuts)
        {
            int found = 0;
            if (cuts.Count == 0) return 0;
            using NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp);
            foreach (Cut cut in cuts)
            {
                Entity e = NodeAt(cut, nodes, out List<Entity> tracks);
                if (e == Entity.Null) continue;
                found++;
                Node node = m_Entities.GetComponentData<Node>(e);
                float off = node.m_Position.y - cut.At.y;
                if (math.abs(off) < 0.03f) continue;
                node.m_Position.y = cut.At.y;
                m_Entities.SetComponentData(e, node);
                var touched = new HashSet<Entity> { e };
                foreach (Entity track in tracks)
                {
                    Edge ends = m_Entities.GetComponentData<Edge>(track);
                    Curve curve = m_Entities.GetComponentData<Curve>(track);
                    if (ends.m_Start == e) curve.m_Bezier.a.y = cut.At.y;
                    if (ends.m_End == e) curve.m_Bezier.d.y = cut.At.y;
                    curve.m_Length = MathUtils.Length(curve.m_Bezier);
                    m_Entities.SetComponentData(track, curve);
                    touched.Add(track); touched.Add(ends.m_Start); touched.Add(ends.m_End);
                }
                foreach (Entity t in touched) if (m_Entities.Exists(t) && !m_Entities.HasComponent<Updated>(t)) m_Entities.AddComponent<Updated>(t);
                Mod.Log.Info($"The node at {cut.At} was {off:+0.00;-0.00} m off the track's height; put back");
            }
            return found;
        }

        /// <summary>
        /// A node changes nothing about where the track runs, so what the game says about the track itself or about our own
        /// station over it was so before. Only a new pillar standing in something else is a reason not to do it.
        /// </summary>
        public bool Harmless(EntityQuery errors, DisplaySystem display, PrefabSystem prefabs, out string refused)
        {
            refused = "the track has changed";
            if (errors.IsEmptyIgnoreFilter) return true;
            bool pillar = false, ours = false, other = false;
            var names = new List<string>();
            using NativeArray<Entity> bad = errors.ToEntityArray(Allocator.Temp);
            foreach (Entity e in bad)
            {
                bool net = m_Entities.HasComponent<Edge>(e) || m_Entities.HasComponent<Node>(e);
                if (m_Entities.HasComponent<Temp>(e)) { if (!net && m_Entities.GetComponentData<Temp>(e).m_Original == Entity.Null) pillar = true; }
                else if (display.IsOurs(e)) ours = true;
                else if (!net) other = true;
                if (names.Count < 8) names.Add(m_Entities.HasComponent<PrefabRef>(e) && prefabs.TryGetPrefab(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab, out PrefabBase p) ? p.name : e.ToString());
            }
            refused = string.Join(", ", names);
            bool fine = !pillar || (ours && !other);
            Mod.Log.Info($"The game objects to nodes on the track ({refused}); {(fine ? "nothing new, so they are made" : "a new pillar would stand in something")}");
            return fine;
        }

        private static System.Numerics.Vector3 N(float3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
    }
}
