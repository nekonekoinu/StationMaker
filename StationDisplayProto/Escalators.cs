using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.Rendering;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Mesh = UnityEngine.Mesh;

namespace StationDisplayProto
{
    /// <summary>
    /// The steps of the escalators. The game has nothing that moves like that, so they are drawn here, every frame, for the stations near the
    /// camera; from farther away one sees the slope they run over, which belongs to the model. They keep the game's time: they stand still when it does.
    /// </summary>
    public partial class EscalatorSystem : GameSystemBase
    {
        private const float Near = 180f;        // metres from the camera
        private const int Look = 30;            // frames between two looks at which stations there are

        [StructLayout(LayoutKind.Sequential)]
        private struct Corner { public float3 P, N; public float4 T; public float2 UV; }

        private static readonly VertexAttributeDescriptor[] s_Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
        };

        /// <summary>The escalators of one station, in the building's coordinates.</summary>
        private sealed class Runner
        {
            public Belt[] Belts;
            public Mesh Mesh;
            public NativeArray<Corner> Corners;
            public Entity Prefab;
            public Matrix4x4 At;
            public float3 Middle;       // on the map
            public float Reach;
            public bool Seen, Shown;

            public void Dispose()
            {
                if (Corners.IsCreated) Corners.Dispose();
                if (Mesh != null) UnityEngine.Object.Destroy(Mesh);
            }
        }

        private readonly Dictionary<Entity, Runner> m_Runners = new Dictionary<Entity, Runner>();
        private readonly List<Entity> m_Gone = new List<Entity>();
        private EntityQuery m_Stations;
        private DisplaySystem m_Display;
        private RenderingSystem m_Rendering;
        private CameraUpdateSystem m_Camera;
        private ToolSystem m_Tools;
        private Material m_Material;
        private Texture2D m_Picture;
        private int m_Frames;
        private bool m_Failed, m_Told;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Rendering = World.GetOrCreateSystemManaged<RenderingSystem>();
            m_Camera = World.GetOrCreateSystemManaged<CameraUpdateSystem>();
            m_Tools = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Stations = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>(), ComponentType.Exclude<Hidden>());
            RenderPipelineManager.beginContextRendering += Draw;
        }

        /// <summary>Those of the city that is being left; what went wrong there need not go wrong in the next one.</summary>
        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            foreach (Runner r in m_Runners.Values) r.Dispose();
            m_Runners.Clear();
            m_Frames = 0;
            m_Failed = false;
        }

        protected override void OnDestroy()
        {
            RenderPipelineManager.beginContextRendering -= Draw;
            foreach (Runner r in m_Runners.Values) r.Dispose();
            m_Runners.Clear();
            if (m_Material != null) UnityEngine.Object.Destroy(m_Material);
            if (m_Picture != null) UnityEngine.Object.Destroy(m_Picture);
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            if (m_Failed) return;
            try
            {
                if (--m_Frames <= 0) { m_Frames = Look; Find(); }
                if (m_Runners.Count == 0) return;
                // 60 frames are a second to people walking; the steps look the same again after every step's length
                const int again = (int)(Belt.Pitch / Belt.Speed * 60f + 0.5f);
                float moved = math.saturate((m_Rendering.frameIndex % again + m_Rendering.frameTime) / again);
                float3 eye = m_Camera.position;
                foreach (Runner r in m_Runners.Values)
                {
                    r.Shown = math.distance(eye, r.Middle) < r.Reach + Near;
                    if (r.Shown) Fill(r, moved);
                }
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>From then on there are only the slopes.</summary>
        private void Fail(Exception e)
        {
            m_Failed = true;
            Mod.Log.Error(e, "The steps of the escalators cannot be shown");
        }

        private void Find()
        {
            foreach (Runner r in m_Runners.Values) r.Seen = false;
            if (!m_Stations.IsEmptyIgnoreFilter)
            {
                Dictionary<Entity, Library.Info> ours = m_Display.WithBelts();
                if (ours.Count > 0)
                {
                    using NativeArray<Entity> stations = m_Stations.ToEntityArray(Allocator.Temp);
                    foreach (Entity e in stations)
                    {
                        Entity prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                        if (!ours.TryGetValue(prefab, out Library.Info info)) continue;
                        if (m_Runners.TryGetValue(e, out Runner r) && r.Prefab != prefab) { r.Dispose(); r = null; }
                        if (r == null) m_Runners[e] = r = Make(prefab, info);
                        Game.Objects.Transform t = EntityManager.GetComponentData<Game.Objects.Transform>(e);
                        r.Seen = true;
                        r.At = Matrix4x4.TRS(t.m_Position, t.m_Rotation, Vector3.one);
                        r.Middle = r.At.MultiplyPoint3x4(r.Mesh.bounds.center);
                    }
                }
            }
            m_Gone.Clear();
            foreach (KeyValuePair<Entity, Runner> r in m_Runners) if (!r.Value.Seen) m_Gone.Add(r.Key);
            foreach (Entity e in m_Gone) { m_Runners[e].Dispose(); m_Runners.Remove(e); }
        }

        private static float3 F(System.Numerics.Vector3 v) => new float3(v.X, v.Y, v.Z);

        private static Runner Make(Entity prefab, Library.Info info)
        {
            var r = new Runner { Prefab = prefab, Belts = info.Belts };
            int steps = 0;
            foreach (Belt b in r.Belts) steps += b.Steps;
            int faces = steps * Belt.Faces.Length;
            r.Corners = new NativeArray<Corner>(faces * 4, Allocator.Persistent);
            var index = new int[faces * 6];
            int n = 0, face = 0;
            var box = new Bounds();
            bool first = true;
            foreach (Belt b in r.Belts)
            {
                foreach (System.Numerics.Vector3 p in b.Middle) { var q = new Vector3(p.X, p.Y, p.Z); if (first) box = new Bounds(q, Vector3.zero); else box.Encapsulate(q); first = false; }
                b.Step(0, 0.5f, out var _, out var side, out var ahead);
                for (int f = 0; f < Belt.Faces.Length; f++)
                {
                    // which way round, for a belt that may run either way on either side of a platform
                    var (_, a, c, d, _) = Belt.Faces[f];
                    float3 At(System.Numerics.Vector3 v) => F(side) * v.X + new float3(0f, Belt.Front * v.Y, 0f) + F(ahead) * v.Z;
                    float3 normal = f == 0 ? math.up() : F(ahead) * Belt.Faces[f].Normal.Z;
                    bool turn = math.dot(math.cross(At(c) - At(a), At(d) - At(a)), normal) < 0f;
                    for (int k = 0; k < b.Steps; k++)
                    {
                        int at = (face + k * Belt.Faces.Length + f) * 4, i = (face + k * Belt.Faces.Length + f) * 6;
                        index[i] = at; index[i + 1] = at + (turn ? 2 : 1); index[i + 2] = at + (turn ? 1 : 2);
                        index[i + 3] = at; index[i + 4] = at + (turn ? 3 : 2); index[i + 5] = at + (turn ? 2 : 3);
                        n += 6;
                    }
                }
                face += b.Steps * Belt.Faces.Length;
            }
            box.Expand(2f);
            r.Mesh = new Mesh { name = "Escalator Steps", indexFormat = faces * 4 > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            r.Mesh.MarkDynamic();
            r.Mesh.SetVertexBufferParams(faces * 4, s_Layout);
            Write(r, 0f);
            r.Mesh.SetIndices(index, MeshTopology.Triangles, 0, false);
            r.Mesh.bounds = box;
            r.Reach = box.extents.magnitude;
            return r;
        }

        private static void Fill(Runner r, float moved) => Write(r, moved);

        private static void Write(Runner r, float moved)
        {
            NativeArray<Corner> to = r.Corners;
            int n = 0;
            foreach (Belt b in r.Belts)
                for (int k = 0; k < b.Steps; k++)
                {
                    b.Step(k, moved, out var m, out var s, out var a);
                    float3 mid = F(m), side = F(s), ahead = F(a), way = math.normalizesafe(ahead);
                    var along = new float4(math.normalizesafe(side), 1f);
                    for (int f = 0; f < Belt.Faces.Length; f++)
                    {
                        var (normal, p0, p1, p2, p3) = Belt.Faces[f];
                        float3 up = f == 0 ? math.up() : way * normal.Z;
                        to[n++] = Put(p0); to[n++] = Put(p1); to[n++] = Put(p2); to[n++] = Put(p3);
                        // the picture's lower half is the top of a step, its upper half the front
                        Corner Put(System.Numerics.Vector3 c) => new Corner
                        {
                            P = mid + side * c.X + new float3(0f, Belt.Front * c.Y, 0f) + ahead * c.Z, N = up, T = along,
                            UV = new float2(c.X * 0.5f + 0.5f, f == 0 ? 0.02f + 0.46f * (c.Z * 0.5f + 0.5f) : 0.98f + 0.46f * c.Y),
                        };
                    }
                }
            r.Mesh.SetVertexBufferData(to, 0, 0, to.Length, 0, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
        }

        private void Draw(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (m_Failed || m_Runners.Count == 0) return;
            try
            {
                if (m_Tools.activeInfoview != null) return;     // the game paints everything over then
                foreach (Runner r in m_Runners.Values)
                {
                    if (!r.Shown) continue;
                    if (m_Material == null) m_Material = MakeMaterial();
                    foreach (Camera camera in cameras)
                        if (camera.cameraType == CameraType.Game) Graphics.DrawMesh(r.Mesh, r.At, m_Material, 0, camera, 0, null, ShadowCastingMode.Off, true);
                    if (!m_Told) { m_Told = true; Mod.Log.Info($"Escalators: {m_Runners.Count} stations, {r.Belts.Length} in the first one near the camera"); }
                }
            }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>Grooved metal with the yellow edge people are to stay inside of.</summary>
        private Material MakeMaterial()
        {
            Shader shader = Shader.Find("HDRP/Lit");
            if (shader == null) throw new Exception("the game has no HDRP/Lit");
            const int size = 256;
            var p = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool top = y < size / 2;
                    int groove = x % 8 < 3 ? 0 : 1, v = y % (size / 2);
                    byte c = (byte)(top ? groove == 0 ? 34 : 104 : groove == 0 ? 22 : 62);
                    var q = new Color32(c, c, (byte)(c + 3), 255);
                    if (top && (x < 11 || x >= size - 11 || v < 12 || v >= size / 2 - 12) || !top && v >= size / 2 - 9) q = new Color32(214, 168, 38, 255);
                    p[y * size + x] = q;
                }
            m_Picture = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "Escalator Step", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            m_Picture.SetPixels32(p);
            m_Picture.Apply(true, true);
            var m = new Material(shader) { name = "Escalator Step" };
            m.SetTexture("_BaseColorMap", m_Picture);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Metallic", 0.35f);
            m.SetFloat("_Smoothness", 0.45f);
            // the markings on the ground below must not be painted on the steps
            m.SetFloat("_SupportDecals", 0f);
            m.EnableKeyword("_DISABLE_DECALS");
            return m;
        }
    }
}
