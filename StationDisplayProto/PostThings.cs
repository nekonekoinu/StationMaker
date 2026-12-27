using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace StationDisplayProto
{
    public static partial class Library
    {
        // Columns that look the same are the same thing for the game, whichever station they were made for. A save knows them by this name.
        private static readonly Dictionary<string, (StaticObjectPrefab Prefab, Built Built)> s_Posts = new Dictionary<string, (StaticObjectPrefab, Built)>();
        private static string PostName(StationShape shape, string kind) => OldRecords.PostName(shape, kind);

        /// <summary>Thin things vanish long before the station they carry, as the game goes by their size; this makes up for most of it (each 1 doubles the distance).</summary>
        private const float PostFar = 3.5f;

        /// <summary>The models of the columns that are things of their own, one of each kind.</summary>
        private static async Task<Built> WithPosts(Task<Built> station, StationShape shape)
        {
            var kinds = new Dictionary<string, Task<Built>>();
            foreach (Post p in ModernStation.PostsOf(shape)) if (!kinds.ContainsKey(p.Kind)) kinds[p.Kind] = Build(l => ModernStation.BuildPost(p, shape.Spec.Look, l), shape.Spec.Look);
            Built b = await station.ConfigureAwait(false);
            b.Posts = new Dictionary<string, Built>();
            foreach (KeyValuePair<string, Task<Built>> k in kinds) b.Posts[k.Key] = await k.Value.ConfigureAwait(false);
            return b;
        }

        /// <summary>All columns of a station, each with its thing; what the game does not know yet is added to the list.</summary>
        private static (StaticObjectPrefab Prefab, Post Post)[] MakePosts(StationShape shape, Built station, int glass, SurfaceAsset plate, List<PrefabBase> add)
        {
            if (station.Posts == null) return Array.Empty<(StaticObjectPrefab, Post)>();
            var r = new List<(StaticObjectPrefab, Post)>();
            var made = new Dictionary<string, (StaticObjectPrefab Prefab, Built Built)>();
            var own = new List<PrefabBase>();
            foreach (Post p in ModernStation.PostsOf(shape))
            {
                string name = PostName(shape, p.Kind);
                if (!s_Posts.TryGetValue(name, out var one) && !made.TryGetValue(name, out one))
                {
                    if (!station.Posts.TryGetValue(p.Kind, out Built b)) throw new Exception("there is no model for the column " + p.Kind);
                    made[name] = one = (MakePost(name, b, glass, plate, own), b);
                }
                else if (station.Posts.TryGetValue(p.Kind, out Built mine) && mine != one.Built && !mine.Kept) mine.Files = one.Built.Files;     // for the note about this station, see Kept
                r.Add((one.Prefab, p));
            }
            // only when all of them worked
            foreach (var m in made) s_Posts[m.Key] = m.Value;
            add.AddRange(own);
            return r.ToArray();
        }

        private static StaticObjectPrefab MakePost(string name, Built b, int glass, SurfaceAsset plate, List<PrefabBase> add)
        {
            Dressed look = Dress(b.Look);
            if (!b.Kept) b.Files.Clear();
            // most of a station's materials do not occur in a column
            int[] groups = b.Models[0].Parts.Select(p => p.Group).Where(g => b.Models.Any(m => m.Parts.Any(p => p.Group == g && p.Corners > 3))).ToArray();
            var meshes = new RenderPrefab[Lods];
            for (int l = 0; l < Lods; l++) meshes[l] = MakeMesh(name + " Mesh" + (l == 0 ? "" : "_LOD" + l), b, l, groups, glass, Variant.Glow, plate, look);
            LodProperties far = meshes[0].AddComponent<LodProperties>();
            far.m_LodMeshes = new[] { meshes[1], meshes[2] };
            far.m_Bias = PostFar;
            far.m_ShadowBias = PostFar - 1f;
            add.Add(meshes[2]); add.Add(meshes[1]); add.Add(meshes[0]);
            StaticObjectPrefab post = ScriptableObject.CreateInstance<StaticObjectPrefab>();
            post.name = name;
            post.m_Meshes = new[] { new ObjectMeshInfo { m_Mesh = meshes[0], m_Position = float3.zero, m_Rotation = quaternion.identity } };
            post.AddComponent<PlaceableObject>().m_ConstructionCost = 0;
            add.Add(post);
            return post;
        }

        /// <summary>The names of all columns there are.</summary>
        public static IEnumerable<string> PostNames => s_Posts.Keys;
    }

    // The columns under elevated platforms as things of their own (0.58): they belong to nobody, so the game's bulldozer takes them away one by one and
    // nothing brings them back. Only when their station goes do those that are left go with it.
    public partial class DisplaySystem
    {
        /// <summary>From a column's top down to where the deck of the tracks beside it ends: up there it is no obstacle, or changing a track in the station would be refused.</summary>
        private const float DeckDepth = 1.6f;

        private Site m_Around;
        private readonly HashSet<string> m_WithPosts = new HashSet<string>();      // the stations with such columns that stand in this city

        /// <summary>As Settle for a station: neither hidden by what is built over it nor moved with the ground. False: the game has not set it up yet.</summary>
        private bool SettlePost(StaticObjectPrefab prefab, Post post)
        {
            Entity e = m_Prefabs.GetEntity(prefab);
            if (!EntityManager.HasComponent<ObjectGeometryData>(e)) return false;
            ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e);
            if (g.m_Size.z <= 0f) return false;
            g.m_Flags &= ~(GeometryFlags.Overridable | GeometryFlags.Brushable | GeometryFlags.OccupyZone | GeometryFlags.ExclusiveGround);
            float top = math.max(1f, post.High / 10f - DeckDepth);
            g.m_Bounds.min.y = 0f;
            g.m_Bounds.max.y = top;
            g.m_Size.y = top;
            EntityManager.SetComponentData(e, g);
            return true;
        }

        private bool SettlePosts(Library.Info info)
        {
            bool all = true;
            foreach ((StaticObjectPrefab prefab, Post post) in info.Posts) all &= SettlePost(prefab, post);
            return all;
        }

        private void PlacePosts(EntityCommandBuffer buffer, Library.Info info)
        {
            int seed = 100;
            foreach ((StaticObjectPrefab prefab, Post post) in info.Posts)
            {
                float3 at = Working.F(post.At);
                quaternion turn = quaternion.RotateY(post.Heading);
                Entity e = buffer.CreateEntity();
                buffer.AddComponent(e, new CreationDefinition { m_Prefab = m_Prefabs.GetEntity(prefab), m_Flags = CreationFlags.Permanent, m_RandomSeed = seed++ });
                buffer.AddComponent(e, new ObjectDefinition { m_ParentMesh = -1, m_Position = at, m_LocalPosition = at, m_Rotation = turn, m_LocalRotation = turn, m_Scale = 1f, m_Intensity = 1f, m_Probability = 100, m_PrefabSubIndex = -1 });
                buffer.AddComponent(e, default(Updated));
                buffer.AddComponent(e, default(Deleted));
            }
        }

        /// <summary>
        /// Looks which of the stations with columns are gone since the last time and takes away what is left of their columns: those at the very places
        /// where they were put. One that somebody has moved stays, and so do those of a station that was already gone when the city was loaded.
        /// </summary>
        private void DropPosts()
        {
            var standing = new HashSet<Entity>();
            using (NativeArray<PrefabRef> buildings = m_Buildings.ToComponentDataArray<PrefabRef>(Allocator.Temp)) foreach (PrefabRef p in buildings) standing.Add(p.m_Prefab);
            var gone = new List<Library.Info>();
            foreach (StaticObjectPrefab p in m_Shapes.Values)
            {
                if (!(Library.Of(p) is Library.Info i) || i.Posts.Length == 0) continue;
                if (standing.Contains(m_Prefabs.GetEntity(p))) m_WithPosts.Add(p.name);
                else if (m_WithPosts.Remove(p.name)) gone.Add(i);
            }
            foreach (Library.Info i in gone) DropPosts(i);
        }

        private void DropPosts(Library.Info info)
        {
            List<Entity> left = PostsAt(info);
            foreach (Entity e in left) EntityManager.AddComponent<Deleted>(e);
            Mod.Log.Info($"{info.Shape.Name} is gone: {left.Count} of its {info.Posts.Length} columns were still there and go with it");
        }

        /// <summary>A station was put into the city, or the game would not have it.</summary>
        private void SeePosts(Order o, bool made)
        {
            if (!(Library.Of(o.Prefab) is Library.Info i) || i.Posts.Length == 0) return;
            if (!made) { DropPosts(i); return; }
            m_WithPosts.Add(o.Prefab.name);
            List<Entity> there = PostsAt(i);
            Mod.Log.Info($"{i.Shape.Name}: {there.Count} of {i.Posts.Length} columns stand" + (there.Count == 0 ? "" : $"; the first is {there[0].Index}, hidden by something else: {there.Count(e => EntityManager.HasComponent<Overridden>(e))}, with an elevation: {there.Count(e => EntityManager.HasComponent<Game.Objects.Elevation>(e))}, "
                + $"seen from level {EntityManager.GetComponentData<ObjectGeometryData>(EntityManager.GetComponentData<PrefabRef>(there[0]).m_Prefab).m_MinLod} on, the station from {EntityManager.GetComponentData<ObjectGeometryData>(m_Prefabs.GetEntity(o.Prefab)).m_MinLod}"));
        }

        /// <summary>The columns of a station that stand where they were put.</summary>
        private List<Entity> PostsAt(Library.Info info)
        {
            var r = new List<Entity>();
            var area = new Bounds2(float.MaxValue, float.MinValue);
            foreach ((_, Post post) in info.Posts) area |= Working.F(post.At).xz;
            using NativeList<Entity> near = (m_Around ??= new Site(World)).Things(MathUtils.Expand(area, 2f));
            var kinds = new Dictionary<Entity, List<float3>>();
            foreach ((StaticObjectPrefab prefab, Post post) in info.Posts)
            {
                Entity kind = m_Prefabs.GetEntity(prefab);
                if (!kinds.TryGetValue(kind, out List<float3> places)) kinds[kind] = places = new List<float3>();
                places.Add(Working.F(post.At));
            }
            for (int i = 0; i < near.Length; i++)
            {
                Entity e = near[i];
                if (!EntityManager.Exists(e) || !EntityManager.HasComponent<PrefabRef>(e) || !EntityManager.HasComponent<Game.Objects.Transform>(e) || EntityManager.HasComponent<Owner>(e) || EntityManager.HasComponent<Temp>(e) || EntityManager.HasComponent<Deleted>(e)) continue;
                if (!kinds.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out List<float3> places)) continue;
                float3 at = EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position;
                if (places.Exists(p => math.distance(p, at) < 0.5f) && !r.Contains(e)) r.Add(e);
            }
            return r;
        }
    }
}
