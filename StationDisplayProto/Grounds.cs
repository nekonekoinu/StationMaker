using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Colossal.Mathematics;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using GeometryFlags = Game.Objects.GeometryFlags;

namespace StationDisplayProto
{
    // The game levels the ground on a building's lot and up to 8 m beyond, whatever area the building asks for (BuildingTerraformData), and the lot of a station is only the small square before it. So
    // the ground under a hall farther away stayed as it was, up to 0.99.11: over the floor where that had been lowered for the headroom. But the game also levels it for things of its kind "pillar",
    // as wide as those are. So stations that need it carry such things, which nobody sees and nothing collides with, one for each rectangle (StationStudio.LevelGround).
    public static partial class Library
    {
        /// <summary>In this city or another: things of the same size are the same.</summary>
        private static readonly Dictionary<string, StaticObjectPrefab> s_Grounds = new Dictionary<string, StaticObjectPrefab>();

        /// <summary>A save knows them by that, so it stays as it is.</summary>
        private static string GroundName(LevelGround g) => string.Format(CultureInfo.InvariantCulture, "StationDisplay Ground {0} {1}", g.HalfX, g.HalfZ);

        /// <summary>All that this station needs; what the game does not know yet is added to the list.</summary>
        private static (StaticObjectPrefab Prefab, LevelGround At)[] MakeGrounds(StationShape shape, List<PrefabBase> add)
        {
            var r = new List<(StaticObjectPrefab, LevelGround)>();
            var made = new Dictionary<string, StaticObjectPrefab>();
            foreach (LevelGround g in ModernStation.GroundsOf(shape))
            {
                string name = GroundName(g);
                if (!s_Grounds.TryGetValue(name, out StaticObjectPrefab one) && !made.TryGetValue(name, out one))
                {
                    one = ScriptableObject.CreateInstance<StaticObjectPrefab>();
                    one.name = name;
                    one.m_Meshes = Array.Empty<ObjectMeshInfo>();
                    one.AddComponent<PillarObject>().m_Type = PillarType.Base;
                    made[name] = one;
                }
                r.Add((one, g));
            }
            // only when all of them worked
            foreach (var m in made) { s_Grounds[m.Key] = m.Value; add.Add(m.Value); }
            return r.ToArray();
        }

        /// <summary>Makes them parts of the station, as the columns are (PutPosts); how high they lie is up to DisplaySystem.SettleGrounds.</summary>
        private static void PutGrounds(StaticObjectPrefab station, Info info)
        {
            Game.Objects.Transform back = ObjectUtils.InverseTransform(info.Built);
            ObjectSubObjects parts = station.GetComponent<ObjectSubObjects>();
            if (parts == null) { parts = station.AddComponent<ObjectSubObjects>(); parts.m_SubObjects = Array.Empty<ObjectSubObjectInfo>(); }
            parts.m_SubObjects = parts.m_SubObjects.Concat(info.Grounds.Select(g =>
            {
                Game.Objects.Transform at = ObjectUtils.WorldToLocal(back, new Game.Objects.Transform(Working.F(g.At.At), quaternion.RotateY(g.At.Heading)));
                return new ObjectSubObjectInfo { m_Object = g.Prefab, m_Position = at.m_Position, m_Rotation = at.m_Rotation, m_ParentMesh = -1, m_Probability = 100 };
            })).ToArray();
        }
    }

    public partial class DisplaySystem
    {
        /// <summary>How far under the height of the floor the ground is. It has steps of 0.06 m, and must not come up through a floor right on it.</summary>
        private const float GroundUnder = 0.06f;
        /// <summary>How thick such a thing is.</summary>
        private const float GroundThick = 0.1f;

        private readonly HashSet<Entity> m_GroundsSeen = new HashSet<Entity>();      // the stations in this city that were looked at

        /// <summary>One of them: nothing but the ground it levels. False: the game has not set it up yet.</summary>
        private bool SettleGround(StaticObjectPrefab prefab, LevelGround at)
        {
            Entity e = m_Prefabs.GetEntity(prefab);
            if (!EntityManager.HasComponent<ObjectGeometryData>(e)) return false;
            ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e);
            if ((g.m_Flags & GeometryFlags.CanSubmerge) == 0) return false;     // it gives that to all pillars
            float2 half = new float2(at.HalfX, at.HalfZ) / 10f;
            g.m_Bounds = new Bounds3(new float3(-half.x, 0f, -half.y), new float3(half.x, GroundThick, half.y));
            g.m_Size = new float3(half.x * 2f, GroundThick, half.y * 2f);
            // it consists of nothing but "legs", which are ignored
            g.m_LegSize = g.m_Size;
            g.m_LegOffset = default;
            g.m_Flags = GeometryFlags.CanSubmerge | GeometryFlags.Standing | GeometryFlags.IgnoreLegCollision | GeometryFlags.WalkThrough;
            EntityManager.SetComponentData(e, g);
            var t = new BuildingTerraformData { m_FlatX0 = -half.x, m_FlatX1 = half.x, m_FlatZ0 = -half.y, m_FlatZ1 = half.y, m_Smooth = new float4(-half, half) };
            if (EntityManager.HasComponent<BuildingTerraformData>(e)) EntityManager.SetComponentData(e, t); else EntityManager.AddComponentData(e, t);
            return true;
        }

        /// <summary>Those of a station and how high they lie: told by their tops, as with the columns (SettlePosts).</summary>
        private bool SettleGrounds(StaticObjectPrefab station, Library.Info info)
        {
            if (info.Grounds.Length == 0) return true;
            var kinds = new HashSet<Entity>();
            foreach ((StaticObjectPrefab prefab, LevelGround at) in info.Grounds) { if (!SettleGround(prefab, at)) return false; kinds.Add(m_Prefabs.GetEntity(prefab)); }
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
                p.m_Flags |= SubObjectFlags.AnchorTop | SubObjectFlags.OnGround;
                p.m_Position.y += GroundThick - GroundUnder;
                parts[i] = p;
            }
            return there > 0;
        }

        private HashSet<Entity> GroundKinds(Library.Info info)
        {
            var r = new HashSet<Entity>();
            foreach ((StaticObjectPrefab prefab, _) in info.Grounds) r.Add(m_Prefabs.GetEntity(prefab));
            return r;
        }

        /// <summary>Stations whose columns somebody took away, while the game looks at them again; and for how many frames more.</summary>
        private readonly List<Entity> m_Bare = new List<Entity>();
        private int m_BareFor;

        /// <summary>Once for every station of a city: those built with an older version have none yet, and the game adds what is missing when it looks at them again.</summary>
        private void RenewGrounds()
        {
            int all = 0, unready = 0;
            Dictionary<Entity, StationShape> ours = WorkingStations();
            using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in stations)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s) || !(Library.Of(m_Shapes[s.Name]) is Library.Info i) || i.Grounds.Length == 0 || !m_GroundsSeen.Add(e)) continue;
                all++;
                // with a wrong size they would level the wrong ground, and stay like that
                if (!SettleGrounds(m_Shapes[s.Name], i)) { m_GroundsSeen.Remove(e); unready++; continue; }
                int own = OwnPosts(e, GroundKinds(i)).Count;
                if (own >= i.Grounds.Length) continue;
                if (!EntityManager.HasComponent<Updated>(e))
                {
                    // the game would put columns back as well that somebody took away
                    if (i.Posts.Length > 0 && OwnPosts(e, PostKinds(i)).Count == 0) { m_Bare.Add(e); m_BareFor = 6; }
                    EntityManager.AddComponent<Updated>(e);
                }
                Mod.Log.Info($"{s.Name} {e.Index}: the ground under its hall gets level ({i.Grounds.Length - own} of {i.Grounds.Length} parts were missing)");
            }
            if (unready > 0) Mod.Log.Warn($"The ground under the halls of {unready} of {all} stations could not be looked at yet");
        }

        /// <summary>A few frames later: the columns that came along go again.</summary>
        private void KeepBare()
        {
            if (m_Bare.Count == 0 || --m_BareFor > 0) return;
            foreach (Entity e in m_Bare)
            {
                if (!EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e) || !EntityManager.HasComponent<PrefabRef>(e)) continue;
                if (!WorkingStations().TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s) || !(Library.Of(m_Shapes[s.Name]) is Library.Info i)) continue;
                List<Entity> back = OwnPosts(e, PostKinds(i));
                foreach (Entity p in back) EntityManager.AddComponent<Deleted>(p);
                Mod.Log.Info($"{s.Name} {e.Index}: it had no columns, and the {back.Count} that came with the ground are gone again");
            }
            m_Bare.Clear();
        }

        /// <summary>A station was put into the city: is the ground under its halls level?</summary>
        private void SeeGrounds(Order o)
        {
            if (!(Library.Of(o.Prefab) is Library.Info i) || i.Grounds.Length == 0 || o.Placed == Entity.Null || !EntityManager.Exists(o.Placed)) return;
            m_GroundsSeen.Add(o.Placed);
            List<Entity> there = OwnPosts(o.Placed, GroundKinds(i));
            float off = there.Count == 0 ? 0f : there.Max(e => i.Grounds.Min(g => math.distance(Working.F(g.At.At) - new float3(0f, GroundUnder, 0f), EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position)));
            string text = $"{i.Shape.Name}: the ground is level under {there.Count} of {i.Grounds.Length} parts of it, at most {off:0.00} m from their places";
            if (there.Count == i.Grounds.Length && off < 0.1f) Mod.Log.Info(text); else Mod.Log.Warn(text);
        }
    }
}
