using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using StationStudio;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Mesh = UnityEngine.Mesh;
using V3 = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

namespace StationDisplayProto
{
    /// <summary>
    /// Stations somebody made as buildings of the game, found by their name (see Guest). Nothing of them is changed or kept in a file: their models are read
    /// from the game's memory whenever one is wanted, bent along the tracks, and drawn with their own materials.
    /// </summary>
    public static class Guests
    {
        private static readonly PropertyInfo s_All = typeof(PrefabSystem).GetProperty("prefabs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly Dictionary<string, (Guest Guest, string Trouble)> s_Measured = new Dictionary<string, (Guest, string)>();

        private static readonly Dictionary<string, string> s_Pictures = new Dictionary<string, string>();
        private static float s_NextPicture;
        /// <summary>So many are known.</summary>
        public static int Pictures => s_Pictures.Count;

        public static PrefabSystem Prefabs { get; set; }

        /// <summary>The building of that name; that of a mod before one of the game. Null = there is none (yet).</summary>
        public static BuildingPrefab Find(string name)
        {
            if (Prefabs == null || !(s_All?.GetValue(Prefabs) is IEnumerable<PrefabBase> all)) return null;
            BuildingPrefab found = null;
            foreach (PrefabBase p in all) if (p is BuildingPrefab b && b.name == name && !b.name.StartsWith(StationShape.Prefix, StringComparison.Ordinal) && (found == null || found.asset == null)) found = b;
            return found;
        }

        /// <summary>Those of these names that are not there.</summary>
        public static List<string> Missing(IEnumerable<string> names) => names.Distinct().Where(n => Find(n) == null).ToList();

        /// <summary>The picture the game's own menu shows for it, or "".</summary>
        public static string PictureOf(string name)
        {
            if (s_Pictures.TryGetValue(name, out string known)) return known;
            if (Time.unscaledTime < s_NextPicture) return "";
            BuildingPrefab b = Find(name);
            if (b == null) { s_NextPicture = Time.unscaledTime + 5f; return ""; }        // it may still come
            return s_Pictures[name] = Game.UI.ImageSystem.GetThumbnail(b) ?? "";
        }

        /// <summary>Null with the reason when it cannot be used.</summary>
        public static Guest Measure(string name, out string trouble)
        {
            if (s_Measured.TryGetValue(name, out var known)) { trouble = known.Trouble; return known.Guest; }
            BuildingPrefab b = Find(name);
            if (b == null) { trouble = "there is no building of the name \"" + name + "\" in the game"; return null; }       // it may still come: not kept
            try
            {
                Guest g = Look(b);
                known = (g, null);
                Mod.Log.Info($"The station \"{name}\": {string.Join(" | ", g.ToLines().Where(l => l[0] != 'w'))}, {g.Ways.Count} ways, {g.Waiting.Count} areas to wait in; it needs {g.Length:0} m of track {-g.Ground:0.0} m above the ground");
            }
            catch (InvalidDataException e) { known = (null, e.Message); }
            catch (Exception e) { known = (null, "an error in the mod: " + e.Message); Mod.Log.Error(e, "Could not look at the station " + name); }
            if (known.Trouble != null) Mod.Log.Warn($"The station \"{name}\" cannot be used: {known.Trouble}");
            s_Measured[name] = known;
            trouble = known.Trouble;
            return known.Guest;
        }

        private static V3 N(float3 v) => new V3(v.x, v.y, v.z);

        /// <summary>The parts of its model that always stand there.</summary>
        internal static IEnumerable<(RenderPrefab Mesh, float3 At, quaternion Turn)> Meshes(BuildingPrefab b)
        {
            foreach (ObjectMeshInfo m in b.m_Meshes) if (m.m_Mesh is RenderPrefab r && r.hasGeometryAsset && m.m_RequireState == 0 && !m.m_IsPlaceholder && !r.Has<DecalProperties>()) yield return (r, m.m_Position, m.m_Rotation);
        }

        private static Guest Look(BuildingPrefab b)
        {
            var box = new Bounds3(float.MaxValue, float.MinValue);
            foreach (var (mesh, at, turn) in Meshes(b))
                for (int i = 0; i < 8; i++) box |= at + math.rotate(turn, new float3((i & 1) == 0 ? mesh.bounds.min.x : mesh.bounds.max.x, (i & 2) == 0 ? mesh.bounds.min.y : mesh.bounds.max.y, (i & 4) == 0 ? mesh.bounds.min.z : mesh.bounds.max.z));
            if (box.min.x > box.max.x) throw new InvalidDataException("it has no model");
            var tracks = new List<(V3, V3)>();
            var ways = new List<Guest.Step>();
            var areas = new List<V3[]>();
            var stops = new List<(V3, float, bool)>();
            var used = new List<string>();
            void Way(Bezier4x3 c, int2 node, int2 mesh, int first) => ways.Add(new Guest.Step { A = N(c.a), B = N(c.b), C = N(c.c), D = N(c.d), From = first + node.x, To = first + node.y, DownA = mesh.x < 0 && c.a.y < 1.5f, DownD = mesh.y < 0 && c.d.y < 1.5f });
            if (b.TryGet(out ObjectSubNets nets) && nets.m_SubNets != null)
                foreach (ObjectSubNetInfo n in nets.m_SubNets)
                {
                    if (n.m_NetPrefab == null) continue;
                    if (!used.Contains(n.m_NetPrefab.name)) used.Add(n.m_NetPrefab.name);
                    if (n.m_NetPrefab is TrackPrefab) tracks.Add((N(n.m_BezierCurve.a), N(n.m_BezierCurve.d)));
                    else if (n.m_NetPrefab is PathwayPrefab walk && walk.HasPedestrianLanes()) Way(n.m_BezierCurve, n.m_NodeIndex, n.m_ParentMesh, 0);
                }
            if (b.TryGet(out ObjectSubLanes lanes) && lanes.m_SubLanes != null)
                foreach (ObjectSubLaneInfo n in lanes.m_SubLanes)
                    if (n.m_LanePrefab != null && n.m_LanePrefab.Has<Game.Prefabs.PedestrianLane>()) Way(n.m_BezierCurve, n.m_NodeIndex, n.m_ParentMesh, 100000);
            if (b.TryGet(out ObjectSubAreas spaces) && spaces.m_SubAreas != null)
                foreach (ObjectSubAreaInfo a in spaces.m_SubAreas)
                {
                    if (!(a.m_AreaPrefab is SpacePrefab) || a.m_NodePositions == null || a.m_NodePositions.Length < 3 || a.m_NodePositions.Min(p => p.y) < 1.5f) continue;
                    if (!used.Contains(a.m_AreaPrefab.name)) used.Add(a.m_AreaPrefab.name);
                    areas.Add(Array.ConvertAll(a.m_NodePositions, N));
                }
            if (b.TryGet(out ObjectSubObjects objects) && objects.m_SubObjects != null)
                foreach (ObjectSubObjectInfo o in objects.m_SubObjects)
                {
                    if (o.m_Object == null || !o.m_Object.TryGet(out Game.Prefabs.TransportStop stop) || !stop.m_PassengerTransport || stop.m_TransportType != TransportType.Train && stop.m_TransportType != TransportType.Subway) continue;
                    if (!used.Contains(o.m_Object.name)) used.Add(o.m_Object.name);
                    float3 d = math.rotate(o.m_Rotation, new float3(0f, 0f, 1f));
                    stops.Add((N(o.m_Position), math.atan2(d.x, d.z), stop.m_TransportType == TransportType.Subway));
                }
            Mod.Log.Info($"The building \"{b.name}\" uses {string.Join(", ", used)}");
            return Guest.Of(b.name, N(box.min), N(box.max), tracks, ways, areas, stops);
        }

        // ------------------------------------------------------------ the bent model

        /// <summary>What a station gets of its guest in place of a model made here.</summary>
        public sealed class Dressed { public List<ObjectMeshInfo> Parts = new List<ObjectMeshInfo>(); public List<ObjectSubObjectInfo> Things = new List<ObjectSubObjectInfo>(); public List<EffectSource.EffectSettings> Effects = new List<EffectSource.EffectSettings>(); public Bounds3 Bounds = new Bounds3(float.MaxValue, float.MinValue); }

        /// <summary>Everything of the guest along the tracks of this station. at, turn: where the station's middle is in the building. Null when the guest is not in the game.</summary>
        public static Dressed Make(string name, StationShape shape, float3 at, quaternion turn, List<PrefabBase> add)
        {
            Guest g = shape.Guest;
            BuildingPrefab b = Find(g.Asset);
            if (b == null) { Mod.Log.Error($"{name}: the building \"{g.Asset}\" it is made of is not there; the station gets a plain hall until its mod is back"); return null; }
            var clock = Stopwatch.StartNew();
            var r = new Dressed();
            Alignment line = shape.Line;
            float step = math.max(1.5f, line.Step);
            V3 Fit(V3 p) => g.Fit(p, shape.Over.Street - line.Rise(p.Z));
            int before = 0, after = 0, k = 0;
            foreach (var (mesh, place, facing) in Meshes(b))
            {
                k++;
                var levels = new List<RenderPrefab> { mesh };
                LodProperties lods = mesh.TryGet(out LodProperties l0) ? l0 : null;
                if (lods?.m_LodMeshes != null) levels.AddRange(lods.m_LodMeshes.Where(m => m != null && m.hasGeometryAsset));
                var made = new List<RenderPrefab>();
                foreach (RenderPrefab level in levels)
                {
                    string id = name + " Guest" + k + (made.Count == 0 ? "" : "_LOD" + made.Count);
                    var bodies = Read(level, place, facing);
                    var meshes = new Mesh[bodies.Count];
                    var box = new Bounds3(float.MaxValue, float.MinValue);
                    int vertices = 0, indices = 0;
                    for (int m = 0; m < meshes.Length; m++)
                    {
                        before += bodies[m].I.Count / 3;
                        Whole.Body bent = Whole.Bend(bodies[m], g.Seat, line, step, Fit);
                        var u = new Mesh { name = id + "_" + m, indexFormat = bent.V.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                        u.SetVertices(bent.V.Select(p => new Vector3(p.P.X, p.P.Y, p.P.Z)).ToArray());
                        u.SetNormals(bent.V.Select(p => new Vector3(p.N.X, p.N.Y, p.N.Z)).ToArray());
                        u.SetTangents(bent.V.Select(p => new Vector4(p.T.X, p.T.Y, p.T.Z, p.T.W)).ToArray());
                        u.SetUVs(0, bent.V.Select(p => new Vector2(p.UV.X, p.UV.Y)).ToArray());
                        u.SetTriangles(bent.I, 0, true);
                        meshes[m] = u;
                        vertices += bent.V.Count;
                        indices += bent.I.Count;
                        foreach (Whole.Point p in bent.V) box |= new float3(p.P.X, p.P.Y, p.P.Z);
                    }
                    after += indices / 3;
                    var prefab = ScriptableObject.CreateInstance<RenderPrefab>();
                    prefab.name = id;
                    prefab.geometryAsset = Library.MakeGeometry(id, meshes);
                    prefab.surfaceAssets = level.surfaceAssets.ToArray();
                    prefab.bounds = box;
                    prefab.surfaceArea = level.surfaceArea;
                    prefab.vertexCount = vertices;
                    prefab.indexCount = indices;
                    prefab.indexCountLODOverride = level.GetIndexCountForLOD();
                    prefab.meshCount = meshes.Length;
                    prefab.isImpostor = false;
                    prefab.manualVTRequired = level.manualVTRequired;
                    foreach (ComponentBase c in level.components) if (!(c is LodProperties) && !(c is ObsoleteIdentifiers) && !(c is BaseProperties)) prefab.AddComponentFrom(c);
                    prefab.AddComponent<BaseProperties>();       // an empty one: no wall under it down to the ground, see Library.MakeStation
                    if (made.Count == 0) foreach (float3 p in Corners(box)) r.Bounds |= at + math.rotate(turn, p);
                    made.Add(prefab);
                }
                if (made.Count > 1)
                {
                    LodProperties own = made[0].AddComponent<LodProperties>();
                    own.m_Bias = lods.m_Bias;
                    own.m_ShadowBias = lods.m_ShadowBias;
                    own.m_LodMeshes = made.Skip(1).ToArray();
                }
                for (int i = made.Count - 1; i >= 0; i--) add.Add(made[i]);
                r.Parts.Add(new ObjectMeshInfo { m_Mesh = made[0], m_Position = at, m_Rotation = turn });
            }

            // what stands and hangs in it, each upright as it was and turned with the track there
            quaternion seat = quaternion.RotateY(-math.PI / 2f * g.Seat.Quarters);
            (float3 P, quaternion Q) Moved(float3 p, quaternion q)
            {
                V3 s = g.Seat.Place(N(p)), d = Whole.Along(line, V3.UnitZ, s.Z), m = line.Map(Fit(s));
                return (at + math.rotate(turn, new float3(m.X, m.Y, m.Z)), math.mul(turn, math.mul(quaternion.RotateY(math.atan2(d.X, d.Z)), math.mul(seat, q))));
            }
            int left = 0;
            if (b.TryGet(out ObjectSubObjects objects) && objects.m_SubObjects != null)
                foreach (ObjectSubObjectInfo o in objects.m_SubObjects)
                {
                    if (o.m_Object == null) continue;
                    if (Moves(o.m_Object)) { left++; continue; }     // the station has its own, see Walkways
                    var (p, q) = Moved(o.m_Position, o.m_Rotation);
                    r.Things.Add(new ObjectSubObjectInfo { m_Object = o.m_Object, m_Position = p, m_Rotation = q, m_ParentMesh = o.m_ParentMesh < 0 ? -1 : 0, m_GroupIndex = o.m_GroupIndex, m_Probability = o.m_Probability, m_Age = o.m_Age, m_PreserveAge = o.m_PreserveAge, m_ColorVariation = o.m_ColorVariation });
                }
            if (b.TryGet(out EffectSource effects) && effects.m_Effects != null)
                foreach (EffectSource.EffectSettings e in effects.m_Effects)
                {
                    if (e.m_Effect == null || e.m_AnimationIndex >= 0) continue;
                    var (p, q) = Moved(e.m_PositionOffset, e.m_Rotation);
                    r.Effects.Add(new EffectSource.EffectSettings { m_Effect = e.m_Effect, m_PositionOffset = p, m_Rotation = q, m_Scale = e.m_Scale, m_Intensity = e.m_Intensity });
                }
            Mod.Log.Info($"{name}: \"{g.Asset}\" laid along {line.Length:0} m of track (radius {line.Radius:0} m) in {clock.ElapsedMilliseconds} ms: {r.Parts.Count} models, {before} triangles, {after} after cutting every {step:0.0} m, {r.Things.Count} things ({left} left out), {r.Effects.Count} lights, size {r.Bounds.max - r.Bounds.min}");
            return r;
        }

        internal static IEnumerable<float3> Corners(Bounds3 b) { for (int i = 0; i < 8; i++) yield return new float3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z); }

        /// <summary>Is it for vehicles or people to stop at or come out of, and not a thing to look at?</summary>
        internal static bool Moves(ObjectPrefab o) => o.Has<Game.Prefabs.TransportStop>() || o.Has<Game.Prefabs.SpawnLocation>() || o.Has<Game.Prefabs.TakeoffLocation>();

        /// <summary>The triangles of a model of the game, one body for each material, moved to its place in the building.</summary>
        private static List<Whole.Body> Read(RenderPrefab model, float3 at, quaternion turn)
        {
            GeometryAsset source = model.geometryAsset;
            var data = default(GeometryAsset.Data);         // read on its own, whatever the game is doing with the asset
            var loading = default(GeometryAsset.Loading);
            var r = new List<Whole.Body>();
            try
            {
                GeometryAsset.LoadSync(source.database.GetAsyncReadDescriptor(source.id), uint.MaxValue, ref data, ref loading);
                for (int m = 0; m < data.meshCount; m++)
                {
                    int count = GeometryAsset.GetVertexCount(ref data, m), indices = GeometryAsset.GetIndicesCount(ref data, m);
                    var p = new NativeArray<MeshVertex>(count, Allocator.Temp);
                    using var n = new NativeArray<MeshNormal>(count, Allocator.Temp);
                    using var t = new NativeArray<MeshTangent>(count, Allocator.Temp);
                    using var u = new NativeArray<MeshUV0>(count, Allocator.Temp);
                    using var x = new NativeArray<MeshIndex>(indices, Allocator.Temp);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.Position, out VertexAttributeFormat f, out int d);
                    MeshVertex.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.Position), p, count, f, d);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.Normal, out f, out d);
                    MeshNormal.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.Normal), n, count, f, d);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.Tangent, out f, out d);
                    MeshTangent.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.Tangent), t, count, f, d);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.TexCoord0, out f, out d);
                    MeshUV0.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.TexCoord0), u, count, f, d);
                    MeshIndex.Unpack(GeometryAsset.GetIndices(ref data, m), x, indices, GeometryAsset.GetIndexFormat(ref data, m), 0);
                    var b = new Whole.Body();
                    for (int i = 0; i < count; i++)
                    {
                        float3 v = at + math.rotate(turn, p[i].m_Vertex), o = math.rotate(turn, n[i].m_Normal);
                        float4 s = t[i].m_Tangent;
                        s.xyz = math.rotate(turn, s.xyz);
                        b.V.Add(new Whole.Point { P = N(v), N = N(o), T = new V4(s.x, s.y, s.z, s.w), UV = new System.Numerics.Vector2(u[i].m_Uv.x, u[i].m_Uv.y) });
                    }
                    for (int i = 0; i < indices; i++) b.I.Add(x[i].m_Index);
                    r.Add(b);
                }
            }
            finally
            {
                loading.Dispose();
                data.Dispose();
            }
            return r;
        }
    }
}
