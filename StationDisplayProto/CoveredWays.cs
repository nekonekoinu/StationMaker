using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Game.Buildings;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Building = Game.Buildings.Building;
using GeometryFlags = Game.Objects.GeometryFlags;
using Transform = Game.Objects.Transform;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    // The covered ways to stations near by. Up to 0.82 they were built into the station and could not be taken away without it. Now each is an upgrade of the station, as the game knows them:
    // it goes where the station goes and vanishes with it, but the bulldozer takes away the way alone. Its lanes end in the squares of both stations, where the game joins them to
    // the square whoever it belongs to. A save knows it by its name, which is made from that of the station; the station's record tells where it runs.

    public static partial class Library
    {
        /// <summary>A covered way: its prefab, and its corners as seen from it.</summary>
        public sealed class CoveredWay { public BuildingPrefab Prefab; public V3[] Way; public Transform At; public Bounds3 Bounds; }

        internal static string WayName(string station, int number) => station.Replace(" Shape ", " Link ") + " " + (number + 1);

        /// <summary>Its models are made with those of the station.</summary>
        private static async Task<Built> WithPassages(Task<Built> station, StationShape shape)
        {
            Task<Built>[] ways = shape.Passages.Select((_, i) => Build(l => ModernStation.BuildPassage(shape, i, l), shape.Spec.Look)).ToArray();
            Built b = await station.ConfigureAwait(false);
            b.Passages = await Task.WhenAll(ways).ConfigureAwait(false);
            return b;
        }

        private static CoveredWay MakePassage(StationShape shape, Built b, int number, int glass, SurfaceAsset plate, List<PrefabBase> add)
        {
            string name = WayName(shape.Name, number);
            V3 middle = Passage.Middle(shape.Passages[number]);
            V3[] way = Array.ConvertAll(shape.Passages[number], p => p - middle);
            var parts = new List<ObjectMeshInfo>();
            MakeModels(name, b, glass, plate, true, float3.zero, quaternion.identity, add, parts);
            BuildingPrefab p = ScriptableObject.CreateInstance<BuildingPrefab>();
            p.name = name;
            p.m_LotWidth = p.m_LotDepth = 1;
            p.m_AccessType = BuildingAccessType.Front;
            p.m_Meshes = parts.ToArray();
            Game.Prefabs.ServiceUpgrade u = p.AddComponent<Game.Prefabs.ServiceUpgrade>();
            u.m_Buildings = Array.Empty<BuildingPrefab>();      // not offered anywhere: only the tool for stations makes them
            u.m_UpgradeCost = 0u;
            u.m_MaxPlacementDistance = Upgrades.Reach;
            UIObject ui = p.AddComponent<UIObject>();           // with this the station's panel lists it, with a button to remove it
            ui.m_Priority = 30;
            ui.m_Icon = "coui://ui-mods/station-display-ui/station.svg";
            p.AddComponent<ObjectSubLanes>().m_SubLanes = way.Skip(1).Select((to, i) => new ObjectSubLaneInfo
            {
                m_LanePrefab = Working.Way,
                m_BezierCurve = new Bezier4x3(Working.F(way[i]), Working.F(V3.Lerp(way[i], to, 1f / 3f)), Working.F(V3.Lerp(way[i], to, 2f / 3f)), Working.F(to)),
                m_NodeIndex = new int2(i, i + 1),
                m_ParentMesh = new int2(0, 0),
            }).ToArray();
            if (b.Lamps.Count > 0) p.AddComponent<EffectSource>().m_Effects = Lights(b, float3.zero, quaternion.identity);
            add.Add(p);
            Say(name, b);
            GameModel m = b.Models[0];
            return new CoveredWay { Prefab = p, Way = way, At = new Transform(Working.F(middle), quaternion.identity), Bounds = new Bounds3(Working.F(m.Min), Working.F(m.Max)) };
        }
    }

    public partial class DisplaySystem
    {
        private Dictionary<Entity, Library.CoveredWay> m_WayKinds;
        private HashSet<Entity> m_WaySet;
        private int m_WayKindsOf;
        private EntityQuery m_Ways;
        private int m_WaysAt = -1;
        private List<(Entity Entity, Entity Kind, V3[] Way)> m_WaysThere;

        /// <summary>All covered ways of this session, by the game's number for their prefab.</summary>
        internal Dictionary<Entity, Library.CoveredWay> WayKinds()
        {
            if (m_WayKinds != null && m_WayKindsOf == m_Shapes.Count) return m_WayKinds;        // shapes are only ever added
            var r = new Dictionary<Entity, Library.CoveredWay>();
            foreach (StaticObjectPrefab p in m_Shapes.Values) foreach (Library.CoveredWay w in Library.Of(p)?.Passages ?? Array.Empty<Library.CoveredWay>()) if (m_Prefabs.TryGetEntity(w.Prefab, out Entity e)) r[e] = w;
            m_WayKindsOf = m_Shapes.Count;
            if (m_WaySet == null || !m_WaySet.SetEquals(r.Keys)) m_WaySet = new HashSet<Entity>(r.Keys);
            return m_WayKinds = r;
        }

        /// <summary>The numbers alone. Always the same set until there are more kinds.</summary>
        internal HashSet<Entity> WaySet() { WayKinds(); return m_WaySet; }

        /// <summary>The covered ways that stand in the city, with their corners on the map. Looked up once a frame at most; the list is not to be changed.</summary>
        internal List<(Entity Entity, Entity Kind, V3[] Way)> StandingWays(bool anew = false)
        {
            int frame = UnityEngine.Time.frameCount;
            if (m_WaysAt == frame && !anew) return m_WaysThere;
            m_WaysAt = frame;
            var r = m_WaysThere = new List<(Entity, Entity, V3[])>();
            Dictionary<Entity, Library.CoveredWay> kinds = WayKinds();
            if (kinds.Count == 0) return r;
            if (m_Ways == default) m_Ways = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Buildings.ServiceUpgrade>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Transform>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            using NativeArray<Entity> all = m_Ways.ToEntityArray(Allocator.Temp);
            using NativeArray<PrefabRef> prefabs = m_Ways.ToComponentDataArray<PrefabRef>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                Entity e = all[i], kind = prefabs[i].m_Prefab;
                if (!kinds.TryGetValue(kind, out Library.CoveredWay w)) continue;
                Transform t = PlaceOf(e);
                r.Add((e, kind, Array.ConvertAll(w.Way, p => { float3 q = ObjectUtils.LocalToWorld(t, Working.F(p)); return new V3(q.x, q.y, q.z); })));
            }
            return r;
        }

        /// <summary>
        /// The game sees a box of eight by eight metres in the middle of the way, which levels the ground and takes its zones. Here it does neither; it is no obstacle to anything but a building
        /// that is put on it (ZoneRoomSystem.Place), and which cells it takes is worked out there as well. False: the game has not set it up yet.
        /// </summary>
        private bool SettleWays(Library.Info info)
        {
            foreach (Library.CoveredWay w in info.Passages)
            {
                Entity e = m_Prefabs.GetEntity(w.Prefab);
                if (!EntityManager.HasComponent<ObjectGeometryData>(e)) return false;
                ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e);
                if (g.m_Size.z <= 0f) return false;
                g.m_Bounds = w.Bounds;
                g.m_Size = math.max(ObjectUtils.GetSize(g.m_Bounds), new float3(1f, 1f, 1f));
                g.m_Flags &= ~(GeometryFlags.Overridable | GeometryFlags.Brushable | GeometryFlags.ExclusiveGround | GeometryFlags.OccupyZone | GeometryFlags.HasLot | GeometryFlags.Standing);
                g.m_Flags |= GeometryFlags.WalkThrough | GeometryFlags.HasCollisionVolume;
                EntityManager.SetComponentData(e, g);
                if (!EntityManager.HasComponent<CollisionVolumeData>(e)) EntityManager.AddComponentData(e, new CollisionVolumeData { m_Size = 0.1f });
                BuildingTerraformData t = EntityManager.GetComponentData<BuildingTerraformData>(e);
                t.m_DontRaise = t.m_DontLower = true;
                EntityManager.SetComponentData(e, t);
                // Its lanes lead into the squares of both stations. The game counts a way into an area only where a road or a door is, so it would warn at any way like this that nobody can get there,
                // as it does for all that belongs to a building that needs access. This mark, which it asks for nowhere else, is what it spares things by that need none.
                BuildingData b = EntityManager.GetComponentData<BuildingData>(e);
                b.m_Flags = b.m_Flags & ~(Game.Prefabs.BuildingFlags.RequireRoad | Game.Prefabs.BuildingFlags.RequireAccess) | Game.Prefabs.BuildingFlags.HasResourceNode;
                EntityManager.SetComponentData(e, b);
            }
            return true;
        }

        /// <summary>Once the station stands: its covered ways, which then belong to it.</summary>
        private void PlaceWays(Order o)
        {
            if (!(Library.Of(o.Prefab) is Library.Info info) || info.Passages.Length == 0 || !Stands(o.Placed)) return;
            // the game did not make it, and this is a copy of it that was moved elsewhere?
            if (math.distance(EntityManager.GetComponentData<Transform>(o.Placed).m_Position, info.Built.m_Position) > 1f) { Mod.Log.Warn(o.Shape.Name + ": not where it was built, so it gets no covered ways"); return; }
            if (!EntityManager.HasBuffer<InstalledUpgrade>(o.Placed)) EntityManager.AddBuffer<InstalledUpgrade>(o.Placed);     // the game writes down there what is added
            var buffer = new EntityCommandBuffer(Allocator.Temp);
            int seed = 20;
            foreach (Library.CoveredWay w in info.Passages)
            {
                Entity e = buffer.CreateEntity();
                buffer.AddComponent(e, new CreationDefinition { m_Prefab = m_Prefabs.GetEntity(w.Prefab), m_Owner = o.Placed, m_Flags = CreationFlags.Permanent, m_RandomSeed = seed++ });
                buffer.AddComponent(e, new ObjectDefinition { m_ParentMesh = -1, m_Position = w.At.m_Position, m_LocalPosition = w.At.m_Position, m_Rotation = w.At.m_Rotation, m_LocalRotation = w.At.m_Rotation, m_Scale = 1f, m_Intensity = 1f, m_Probability = 100, m_PrefabSubIndex = -1 });
                buffer.AddComponent(e, default(Updated));
                buffer.AddComponent(e, default(Deleted));
            }
            buffer.Playback(EntityManager);
            buffer.Dispose();
        }

        /// <summary>Do they stand, does the station know of them, and do they lead into a square at both ends?</summary>
        private void SeeWays(Order o)
        {
            if (!(Library.Of(o.Prefab) is Library.Info info) || info.Passages.Length == 0 || !Stands(o.Placed)) return;
            Dictionary<Entity, Library.CoveredWay> kinds = WayKinds();
            var there = new List<Entity>();
            if (EntityManager.HasBuffer<InstalledUpgrade>(o.Placed))
                foreach (InstalledUpgrade u in EntityManager.GetBuffer<InstalledUpgrade>(o.Placed, true)) if (Stands(u.m_Upgrade) && kinds.ContainsKey(EntityManager.GetComponentData<PrefabRef>(u.m_Upgrade).m_Prefab)) there.Add(u.m_Upgrade);
            string text = $"{o.Shape.Name}: {there.Count} of {info.Passages.Length} covered ways stand";
            if (there.Count == info.Passages.Length) Mod.Log.Info(text); else Mod.Log.Warn(text);
            foreach (Entity e in there) Mod.Log.Info($"{NameOf(e)} {e.Index} at {PlaceOf(e).m_Position}, wanted {info.Passages.First(w => w.Prefab.name == NameOf(e)).At.m_Position}, hidden by something else: {EntityManager.HasComponent<Overridden>(e)}:{Inside(e)}");
        }
    }

    public partial class ZoneRoomSystem
    {
        private readonly object m_OfWays = new object();                                                            // who wants them small, see SmallSizes
        private readonly Dictionary<Entity, (Entity Kind, V3 A, V3 B)> m_WaysSeen = new Dictionary<Entity, (Entity, V3, V3)>();
        private readonly Dictionary<Entity, Bounds2> m_WayBoxes = new Dictionary<Entity, Bounds2>();
        private readonly List<Entity> m_NewWays = new List<Entity>();

        private static float2[] RingOf(V3[] way) => Array.ConvertAll(Passage.Ring(way), p => new float2(p.X, p.Y));

        /// <summary>The covered ways as things that take ground.</summary>
        private void AddWays(List<Stand> to)
        {
            foreach (var (e, kind, way) in m_Display.StandingWays())
            {
                float2[] ring = RingOf(way);
                to.Add(new Stand { Entity = e, Prefab = kind, Box = Room.Bounds(ring), Ground = ring, All = ring, Known = true, Limit = float.MaxValue });
            }
        }

        /// <summary>Those that are new, gone or moved since this was asked last: the cells there are to be worked out anew.</summary>
        private void WaysChanged()
        {
            List<(Entity Entity, Entity Kind, V3[] Way)> now = m_Display.StandingWays(true);      // a tool may have moved them since
            if (now.Count == 0 && m_WaysSeen.Count == 0) return;
            var gone = new HashSet<Entity>(m_WaysSeen.Keys);
            foreach (var (e, kind, way) in now)
            {
                gone.Remove(e);
                (Entity, V3, V3) at = (kind, way[0], way[way.Length - 1]);
                if (m_WaysSeen.TryGetValue(e, out var before)) { if (before.Equals(at)) continue; m_Left.Add(m_WayBoxes[e]); }
                else
                {
                    m_NewWays.Add(e);
                    // 0.83.0 let the game put up its warning; it takes it down when it looks at the way again
                    if (EntityManager.HasBuffer<Game.Notifications.IconElement>(e) && EntityManager.GetBuffer<Game.Notifications.IconElement>(e, true).Length > 0) EntityManager.AddComponent<Updated>(e);
                }
                m_WaysSeen[e] = at;
                m_Left.Add(m_WayBoxes[e] = Room.Bounds(RingOf(way)));
            }
            foreach (Entity e in gone) { m_Left.Add(m_WayBoxes[e]); m_WaysSeen.Remove(e); m_WayBoxes.Remove(e); }
        }

        /// <summary>All of them are next to nothing for the game, but for those that a building is being put on.</summary>
        private void CountWays(HashSet<Entity> touched)
        {
            HashSet<Entity> all = m_Display.WaySet();
            if (touched != null && touched.Overlaps(all)) { all = new HashSet<Entity>(all); all.ExceptWith(touched); }
            m_Display.Small.Want(m_OfWays, all);
        }
    }

    public sealed partial class StationToolSystem
    {
        /// <summary>The covered ways of other stations that reach near a line.</summary>
        private List<V3[]> WaysNear(Alignment line, float reach)
        {
            float far = line.Length / 2f + math.abs(line.Mid) + reach;
            return m_Display.StandingWays().FindAll(w => Array.Exists(w.Way, p => V3.Distance(Flat(p), Flat(line.Origin)) < far)).ConvertAll(w => w.Way);
        }

        /// <summary>Would the station stand on a covered way of another one? High above it is fine; what its hall and squares meet is looked at with the buildings (Site.Stands).</summary>
        private bool OnWay(StationShape shape)
        {
            List<V3[]> ways = WaysNear(shape.Line, 60f);
            return ways.Count > 0 && Passage.Hit(ways, FootingOf(shape));
        }
    }
}
