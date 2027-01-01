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

        /// <summary>Thin things vanish long before the station they carry, as the game goes by their size; this makes up for most of it (each 1 less doubles the distance; their shadows end sooner).</summary>
        private const float PostFar = -3.5f, PostShadow = 1.5f;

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

        private static StaticObjectPrefab MakePost(string name, Built b, int glass, SurfaceAsset plate, List<PrefabBase> add, float bias = PostFar)
        {
            Dressed look = Dress(b.Look);
            if (!b.Kept) b.Files.Clear();
            // most of a station's materials do not occur in a column
            int[] groups = b.Models[0].Parts.Select(p => p.Group).Where(g => b.Models.Any(m => m.Parts.Any(p => p.Group == g && p.Corners > 3))).ToArray();
            var meshes = new RenderPrefab[Lods];
            for (int l = 0; l < Lods; l++) meshes[l] = MakeMesh(name + " Mesh" + (l == 0 ? "" : "_LOD" + l), b, l, groups, glass, Variant.Glow, plate, look);
            LodProperties far = meshes[0].AddComponent<LodProperties>();
            far.m_LodMeshes = new[] { meshes[1], meshes[2] };
            far.m_Bias = bias;
            far.m_ShadowBias = PostShadow;
            add.Add(meshes[2]); add.Add(meshes[1]); add.Add(meshes[0]);
            StaticObjectPrefab post = ScriptableObject.CreateInstance<StaticObjectPrefab>();
            post.name = name;
            post.m_Meshes = new[] { new ObjectMeshInfo { m_Mesh = meshes[0], m_Position = float3.zero, m_Rotation = quaternion.identity } };
            post.AddComponent<PlaceableObject>().m_ConstructionCost = 0;
            add.Add(post);
            return post;
        }

        /// <summary>
        /// Makes the columns parts of the station, as the game's own stations have them: they go where it goes and come and go with it. -1: they stand on the ground. That alone would put
        /// their feet at the height of the station's square; how they keep their own is up to DisplaySystem.SettlePosts, once the game has taken in their prefabs.
        /// </summary>
        private static void PutPosts(StaticObjectPrefab station, Info info)
        {
            Game.Objects.Transform back = ObjectUtils.InverseTransform(info.Built);
            info.PostPlaces = info.Posts.Select(p => ObjectUtils.WorldToLocal(back, new Game.Objects.Transform(Working.F(p.Post.At), quaternion.RotateY(p.Post.Heading)))).ToArray();
            ObjectSubObjects parts = station.GetComponent<ObjectSubObjects>();
            if (parts == null) { parts = station.AddComponent<ObjectSubObjects>(); parts.m_SubObjects = Array.Empty<ObjectSubObjectInfo>(); }
            parts.m_SubObjects = parts.m_SubObjects.Concat(info.Posts.Select((p, i) => new ObjectSubObjectInfo { m_Object = p.Prefab, m_Position = info.PostPlaces[i].m_Position, m_Rotation = info.PostPlaces[i].m_Rotation, m_ParentMesh = -1, m_Probability = 100 })).ToArray();
        }
    }

    // The columns under elevated platforms. From 0.58 to 0.81 they belonged to nobody, so that the bulldozer took them away one by one. But then they stayed behind when another mod moved the
    // station. Now they are parts of it, as with the game's own stations; single ones can be taken away with a mod that removes parts of buildings.
    public partial class DisplaySystem
    {
        /// <summary>From a column's top down to where the deck of the tracks beside it ends: up there it is no obstacle, or changing a track in the station would be refused.</summary>
        private const float DeckDepth = 1.6f;

        private Site m_Around;
        private readonly HashSet<Entity> m_PostsSeen = new HashSet<Entity>();      // the stations in this city whose columns were looked at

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
            if (!EntityManager.HasComponent<CollisionVolumeData>(e)) EntityManager.AddComponentData(e, new CollisionVolumeData { m_Size = 0.1f });       // see Upgrades.Guard
            return true;
        }

        /// <summary>
        /// The columns of a station and where their feet are. The game puts a part that stands on the ground at the height of its building, unless it hangs by its top: then it goes as far down from
        /// there as it is high, wherever that is. So their places are told by their tops. (As parts in the air they would be under the ground for the game, and not be seen, where that falls away from the square.)
        /// </summary>
        private bool SettlePosts(StaticObjectPrefab station, Library.Info info)
        {
            if (info.Posts.Length == 0) return true;
            var kinds = new HashSet<Entity>();
            foreach ((StaticObjectPrefab prefab, Post post) in info.Posts) { if (!SettlePost(prefab, post)) return false; kinds.Add(m_Prefabs.GetEntity(prefab)); }
            Entity e = m_Prefabs.GetEntity(station);
            if (!EntityManager.HasBuffer<Game.Prefabs.SubObject>(e)) return false;
            DynamicBuffer<Game.Prefabs.SubObject> parts = EntityManager.GetBuffer<Game.Prefabs.SubObject>(e);
            int there = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                Game.Prefabs.SubObject p = parts[i];
                if (!kinds.Contains(p.m_Prefab)) continue;
                there++;
                if ((p.m_Flags & SubObjectFlags.AnchorTop) != 0) continue;       // done already
                float above = EntityManager.HasComponent<PlaceableObjectData>(p.m_Prefab) ? EntityManager.GetComponentData<PlaceableObjectData>(p.m_Prefab).m_PlacementOffset.y : 0f;
                p.m_Flags |= SubObjectFlags.AnchorTop | SubObjectFlags.OnGround;
                p.m_Position.y += EntityManager.GetComponentData<ObjectGeometryData>(p.m_Prefab).m_Bounds.max.y - above;
                parts[i] = p;
            }
            return there > 0;
        }

        /// <summary>The columns that are parts of this station.</summary>
        private List<Entity> OwnPosts(Entity station, HashSet<Entity> kinds)
        {
            var r = new List<Entity>();
            if (!EntityManager.HasBuffer<Game.Objects.SubObject>(station)) return r;
            DynamicBuffer<Game.Objects.SubObject> parts = EntityManager.GetBuffer<Game.Objects.SubObject>(station, true);
            for (int i = 0; i < parts.Length; i++)
            {
                Entity p = parts[i].m_SubObject;
                if (EntityManager.Exists(p) && !EntityManager.HasComponent<Deleted>(p) && EntityManager.HasComponent<PrefabRef>(p) && kinds.Contains(EntityManager.GetComponentData<PrefabRef>(p).m_Prefab)) r.Add(p);
            }
            return r;
        }

        private HashSet<Entity> PostKinds(Library.Info info)
        {
            var r = new HashSet<Entity>();
            foreach ((StaticObjectPrefab prefab, _) in info.Posts) r.Add(m_Prefabs.GetEntity(prefab));
            return r;
        }

        /// <summary>
        /// Once for every station of a city: where the columns of a version before 0.82 stand, which belong to nobody, the station gets its own in their place. Those that are left where
        /// a station was built that has been moved since go as well. A station without any keeps none: somebody took them away.
        /// </summary>
        private void RenewPosts()
        {
            Dictionary<Entity, StationShape> ours = WorkingStations();
            using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
            var elsewhere = new List<(Entity, StationShape, Library.Info)>();
            foreach (Entity e in stations)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s) || !(Library.Of(m_Shapes[s.Name]) is Library.Info i) || i.Posts.Length == 0 || !m_PostsSeen.Add(e)) continue;
                Renew(e, s, i, EntityManager.GetComponentData<Game.Objects.Transform>(e));
                if (Now(e, s).IsMoved) elsewhere.Add((e, s, i));
            }
            // Left behind where the station was built. Only now: a copy of a station must not take the columns from under the one that still stands there.
            foreach ((Entity e, StationShape s, Library.Info i) in elsewhere) Renew(e, s, i, i.Built);

            void Renew(Entity e, StationShape s, Library.Info i, Game.Objects.Transform at)
            {
                List<Entity> loose = PostsAt(i, at);
                if (loose.Count == 0) return;
                int own = OwnPosts(e, PostKinds(i)).Count;
                foreach (Entity p in loose) EntityManager.AddComponent<Deleted>(p);
                if (own == 0 && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
                Mod.Log.Info($"{s.Name} {e.Index}: {loose.Count} columns that belonged to nobody are gone; " + (own == 0 ? $"the station gets {i.Posts.Length} of its own" : $"it has {own} of its own already"));
            }
        }

        /// <summary>A station was put into the city: are its columns there, at the right height?</summary>
        private void SeePosts(Order o)
        {
            if (!(Library.Of(o.Prefab) is Library.Info i) || i.Posts.Length == 0 || o.Placed == Entity.Null || !EntityManager.Exists(o.Placed)) return;
            m_PostsSeen.Add(o.Placed);
            List<Entity> there = OwnPosts(o.Placed, PostKinds(i));
            float off = 0f;
            foreach (Entity e in there)
            {
                float3 at = EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position;
                off = math.max(off, i.Posts.Min(p => math.distance(Working.F(p.Post.At), at)));
            }
            string text = $"{i.Shape.Name}: {there.Count} of {i.Posts.Length} columns stand" + (there.Count == 0 ? "" : $", at most {off:0.00} m from their places; the first is {there[0].Index}, hidden by something else: {there.Count(e => EntityManager.HasComponent<Overridden>(e))}, with an elevation: {there.Count(e => EntityManager.HasComponent<Game.Objects.Elevation>(e))}, "
                + $"seen from level {EntityManager.GetComponentData<ObjectGeometryData>(EntityManager.GetComponentData<PrefabRef>(there[0]).m_Prefab).m_MinLod} on, the station from {EntityManager.GetComponentData<ObjectGeometryData>(m_Prefabs.GetEntity(o.Prefab)).m_MinLod}");
            if (there.Count == i.Posts.Length && off < 0.1f) Mod.Log.Info(text); else Mod.Log.Warn(text);
        }

        /// <summary>The columns that belong to nobody and stand where those of this station would, if it stood there.</summary>
        private List<Entity> PostsAt(Library.Info info, Game.Objects.Transform station)
        {
            var r = new List<Entity>();
            var area = new Bounds2(float.MaxValue, float.MinValue);
            var kinds = new Dictionary<Entity, List<float3>>();
            for (int i = 0; i < info.Posts.Length; i++)
            {
                float3 at = ObjectUtils.LocalToWorld(station, info.PostPlaces[i].m_Position);
                area |= at.xz;
                Entity kind = m_Prefabs.GetEntity(info.Posts[i].Prefab);
                if (!kinds.TryGetValue(kind, out List<float3> places)) kinds[kind] = places = new List<float3>();
                places.Add(at);
            }
            using NativeList<Entity> near = (m_Around ??= new Site(World)).Things(MathUtils.Expand(area, 2f));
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
