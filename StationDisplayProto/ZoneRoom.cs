using System;
using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Game.Zones;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Block = Game.Zones.Block;
using Building = Game.Buildings.Building;
using GeometryFlags = Game.Objects.GeometryFlags;
using Transform = Game.Objects.Transform;

namespace StationDisplayProto
{
    /// <summary>
    /// Leaves the land beside a station to others. For the game a building fills the box around its model: no zone with tall buildings works in it
    /// and no tall building can be placed there. Around tracks that cross, or a long curve, most of that box is empty. So the game does not look at
    /// stations when it works out which cells of a zone are taken. This does it right after the game, by the outline of the station, and has the game's
    /// own job find the free lots once more. And while a building is being placed that does not touch the outline, the station counts as its lot only.
    /// The save has nothing of this but the cells themselves, which the game works out anew whenever something changes beside them.
    /// </summary>
    public partial class ZoneRoomSystem : GameSystemBase
    {
        /// <summary>Something went wrong: from the next city on it is all left to the game again.</summary>
        internal static bool Failed;

        private const float Slack = 0.5f;       // so far a cell may reach under the outline, which is only near the true edge itself
        private const float Around = 60f;       // the lots of a block may reach into the blocks beside it

        private EntityQuery m_Changed, m_Stations, m_Placing, m_Blocks;
        private DisplaySystem m_Own;
        private DisplaySystem m_Display => m_Own ??= World.GetOrCreateSystemManaged<DisplaySystem>();
        private Game.Objects.SearchSystem m_Objects;
        private Game.Zones.SearchSystem m_Zones;
        private ZoneSystem m_ZonePrefabs;
        private readonly HashSet<Entity> m_Fresh = new HashSet<Entity>();
        private readonly List<Bounds2> m_Left = new List<Bounds2>();            // where stations stood that have been moved
        private int m_Wait;

        private struct Stand { public Entity Entity, Prefab; public Transform At; public Bounds2 Box; public ObjectGeometryData Size; public StationShape Shape; public float2[] Lot, All, Ground; public bool Known; public float Limit; }

        protected override void OnCreate()
        {
            base.OnCreate();

            m_Objects = World.GetOrCreateSystemManaged<Game.Objects.SearchSystem>();
            m_Zones = World.GetOrCreateSystemManaged<Game.Zones.SearchSystem>();
            m_ZonePrefabs = World.GetOrCreateSystemManaged<ZoneSystem>();
            m_Changed = GetEntityQuery(ComponentType.ReadOnly<Block>(), ComponentType.ReadOnly<ValidArea>(), ComponentType.ReadOnly<BuildOrder>(), ComponentType.ReadOnly<Cell>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Blocks = GetEntityQuery(ComponentType.ReadOnly<Block>(), ComponentType.ReadOnly<Cell>(), ComponentType.Exclude<Updated>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Stations = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Transform>(), ComponentType.Exclude<Owner>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Placing = GetEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Transform>(), ComponentType.ReadOnly<Temp>(), ComponentType.Exclude<Owner>(), ComponentType.Exclude<Deleted>());
        }

        /// <summary>Another city comes.</summary>
        public void Forget() { m_Fresh.Clear(); m_Left.Clear(); m_WaysSeen.Clear(); m_WayBoxes.Clear(); m_NewWays.Clear(); m_Wait = 0; Count(null); }

        /// <summary>A station that stood there has been moved: the cells at both places are worked out anew.</summary>
        internal void Moved(Entity station, Transform from)
        {
            ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(EntityManager.GetComponentData<PrefabRef>(station).m_Prefab);
            float2 a = math.min(g.m_Bounds.min.xz, g.m_LegSize.xz * -0.5f), b = math.max(g.m_Bounds.max.xz, g.m_LegSize.xz * 0.5f);
            m_Left.Add(Room.Bounds(Turned(from, new[] { a, new float2(b.x, a.y), b, new float2(a.x, b.y) })));
            m_Fresh.Remove(station);
            m_Wait = 0;
        }

        /// <summary>Between the game's own frames: once the outline of a station is known, the cells beside it are worked out anew.</summary>
        public void Renew()
        {
            if (Failed || m_Wait-- > 0) return;
            m_Wait = 30;
            WaysChanged();
            List<Stand> open = null;
            foreach (Stand s in Standing(true)) if (s.Known && m_Fresh.Add(s.Entity)) (open ??= new List<Stand>()).Add(s);
            if (open == null) { if (m_Left.Count == 0) return; open = new List<Stand>(); }
            // one that was read from a save before its prefab was ready still has the game's mark
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = m_Objects.GetStaticSearchTree(false, out JobHandle wait);
            wait.Complete();
            foreach (Stand s in open) m_NewWays.Add(s.Entity);
            foreach (Entity e in m_NewWays)
                if (tree.TryGet(e, out QuadTreeBoundsXZ b) && (b.m_Mask & BoundsMask.OccupyZone) != 0) { b.m_Mask &= ~BoundsMask.OccupyZone; tree.Update(e, b); }
            m_NewWays.Clear();
            int blocks = 0;
            using (NativeArray<Entity> all = m_Blocks.ToEntityArray(Allocator.Temp))
            using (NativeArray<Block> at = m_Blocks.ToComponentDataArray<Block>(Allocator.Temp))
                for (int i = 0; i < all.Length; i++)
                {
                    Bounds2 b = ZoneUtils.CalculateBounds(at[i]);
                    if (open.Exists(s => MathUtils.Intersect(b, s.Box)) || m_Left.Exists(o => MathUtils.Intersect(b, o))) { EntityManager.AddComponent<Updated>(all[i]); blocks++; }
                }
            m_Left.Clear();
            Mod.Log.Info($"The land beside {open.Count} stations is free for zones: {blocks} blocks looked at again");
        }

        protected override void OnUpdate()
        {
            if (Failed) return;
            try
            {
                Place();
                if (!m_Changed.IsEmptyIgnoreFilter) Take();
            }
            catch (Exception e)
            {
                Failed = true;
                Mod.Log.Error(e, "Could not work out which cells of zones the stations take");
                try { Count(null); CountWays(null); }
                catch (Exception x) { Mod.Log.Error(x, "Could not give the stations their size back"); }
            }
        }

        private List<Stand> Standing(bool quick = false)
        {
            var r = new List<Stand>();
            Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
            if (ours.Count == 0) return r;
            using NativeArray<Entity> all = m_Stations.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!ours.TryGetValue(prefab, out StationShape shape)) continue;
                bool known = Footprints.Outlined(shape.Name, out float2[] whole, out float2[] ground);
                if (quick && (!known || m_Fresh.Contains(e))) continue;
                ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(prefab);
                Transform t = EntityManager.GetComponentData<Transform>(e);
                float2 half = g.m_LegSize.xz * 0.5f - 0.08f;
                var s = new Stand { Entity = e, Prefab = prefab, At = t, Size = g, Shape = shape, Known = known, Limit = t.m_Position.y + g.m_LegSize.y };
                s.Lot = Turned(t, new[] { -half, new float2(half.x, -half.y), half, new float2(-half.x, half.y) });
                float2 a = g.m_Bounds.min.xz, b = g.m_Bounds.max.xz;
                float2[] box = Turned(t, new[] { a, new float2(b.x, a.y), b, new float2(a.x, b.y) });
                s.Box = Room.Bounds(box) | Room.Bounds(s.Lot);
                s.All = whole == null ? box : Turned(t, whole);
                // what stands on the ground keeps everything away; under what is raised low houses may stand, as the game has it
                s.Ground = ground == null ? null : Turned(t, ground);
                r.Add(s);
            }
            return r;
        }

        private static float2[] Turned(Transform t, float2[] ring) => Array.ConvertAll(ring, p => t.m_Position.xz + math.mul(t.m_Rotation, new float3(p.x, 0f, p.y)).xz);

        /// <summary>The cells the game has just worked out: those a station takes.</summary>
        private void Take()
        {
            List<Stand> stations = Standing();
            WaysChanged();                  // what is taken now for a way on its way elsewhere is to be given back later
            AddWays(stations);
            if (stations.Count == 0) return;
            var lots = new NativeList<CellCheckHelpers.SortedEntity>(64, Allocator.TempJob);
            try
            {
                int taken = 0;
                ZonePrefabs zones = default;
                using (NativeArray<Entity> blocks = m_Changed.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in blocks)
                    {
                        Block block = EntityManager.GetComponentData<Block>(e);
                        Bounds2 b = ZoneUtils.CalculateBounds(block), wide = MathUtils.Expand(b, (float2)Around);
                        bool near = false;
                        List<Stand> on = null;
                        foreach (Stand s in stations)
                        {
                            near |= MathUtils.Intersect(wide, s.Box);
                            if (MathUtils.Intersect(b, s.Box)) (on ??= new List<Stand>()).Add(s);
                        }
                        if (near) lots.Add(new CellCheckHelpers.SortedEntity { m_Entity = e });
                        if (on == null) continue;
                        if (taken == 0) zones = m_ZonePrefabs.GetPrefabs();
                        taken++;
                        Take(e, block, on, zones);
                    }
                if (taken > 0) FindLots(lots);
            }
            finally { lots.Dispose(); }
        }

        private void Take(Entity e, Block block, List<Stand> stations, ZonePrefabs zones)
        {
            int4 area = EntityManager.GetComponentData<ValidArea>(e).m_Area;
            DynamicBuffer<Cell> cells = EntityManager.GetBuffer<Cell>(e);
            for (int x = area.x; x < area.y; x++)
            {
                bool changed = false;
                for (int y = area.z; y < area.w; y++)
                {
                    int i = y * block.m_Size.x + x;
                    Cell c = cells[i];
                    if ((c.m_State & (CellFlags.Blocked | CellFlags.Occupied)) != 0) continue;
                    Quad2 q = MathUtils.Expand(ZoneUtils.CalculateCorners(block, new ValidArea { m_Area = new int4(x, x + 1, y, y + 1) }), -0.01f);
                    float2 low = math.min(math.min(q.a, q.b), math.min(q.c, q.d)), high = math.max(math.max(q.a, q.b), math.max(q.c, q.d));
                    Quad2 inner = MathUtils.Expand(q, -Slack);
                    bool full = false;
                    float limit = float.MaxValue;
                    foreach (Stand s in stations)
                    {
                        if (math.any(low > s.Box.max) || math.any(high < s.Box.min)) continue;
                        if (s.Lot != null && Room.Meet(s.Lot, q) || s.Ground != null && Room.Meet(s.Ground, inner)) { full = true; break; }
                        if (Room.Meet(s.All, inner)) limit = math.min(limit, s.Limit);
                    }
                    if (!full && limit < float.MaxValue)
                    {
                        c.m_Height = (short)math.clamp((int)math.floor(limit), short.MinValue, (int)c.m_Height);
                        ZoneData zone = EntityManager.GetComponentData<ZoneData>(zones[c.m_Zone]);
                        full = math.max((int)zone.m_MinOddHeight, (int)zone.m_MinEvenHeight) > c.m_Height - block.m_Position.y;
                    }
                    else if (!full) continue;
                    if (full) c.m_State |= CellFlags.Occupied;
                    cells[i] = c;
                    changed |= full;
                }
                if (!changed) continue;
                // no lot reaches past a cell that is taken: the game shows those behind it as taken too
                for (int y = area.z + 1; y < area.w; y++)
                {
                    int i = y * block.m_Size.x + x;
                    Cell c = cells[i];
                    if ((c.m_State & (CellFlags.Blocked | CellFlags.Occupied)) != 0 || (cells[i - block.m_Size.x].m_State & (CellFlags.Blocked | CellFlags.Occupied)) != CellFlags.Occupied) continue;
                    c.m_State |= CellFlags.Occupied;
                    cells[i] = c;
                }
            }
        }

        /// <summary>The game has looked for free lots before the stations were in place.</summary>
        private void FindLots(NativeList<CellCheckHelpers.SortedEntity> blocks)
        {
            var buffer = new EntityCommandBuffer(Allocator.TempJob);
            var bounds = new NativeQueue<Bounds2>(Allocator.TempJob);
            try
            {
                NativeQuadTree<Entity, Bounds2> tree = m_Zones.GetSearchTree(true, out JobHandle wait);
                CompleteDependency();
                EntityManager.CompleteDependencyBeforeRW<VacantLot>();
                new LotSizeJobs.UpdateLotSizeJob
                {
                    m_Blocks = blocks.AsDeferredJobArray(),
                    m_ZonePrefabs = m_ZonePrefabs.GetPrefabs(),
                    m_BlockData = GetComponentLookup<Block>(true),
                    m_ValidAreaData = GetComponentLookup<ValidArea>(true),
                    m_BuildOrderData = GetComponentLookup<BuildOrder>(true),
                    m_UpdatedData = GetComponentLookup<Updated>(true),
                    m_ZoneData = GetComponentLookup<ZoneData>(true),
                    m_Cells = GetBufferLookup<Cell>(true),
                    m_SearchTree = tree,
                    m_VacantLots = GetBufferLookup<VacantLot>(),
                    m_CommandBuffer = buffer.AsParallelWriter(),
                    m_BoundsQueue = bounds.AsParallelWriter(),
                }.Schedule(blocks, 1, wait).Complete();
                buffer.Playback(EntityManager);
            }
            finally { buffer.Dispose(); bounds.Dispose(); }
        }

        /// <summary>
        /// A building being placed or moved. Before the game looks whether it is in the way of something: a station whose outline it does not touch
        /// counts as its lot only, as it does while something is added to it (see Upgrades.Guard).
        /// </summary>
        private void Place()
        {
            if (m_Placing.IsEmptyIgnoreFilter) { Count(null); CountWays(null); return; }
            var clear = new HashSet<Entity>();
            var touched = new HashSet<Entity>();
            List<Stand> stations = null;
            Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
            using (NativeArray<Entity> all = m_Placing.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Entity prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                    if (ours.ContainsKey(prefab) || !EntityManager.HasComponent<ObjectGeometryData>(prefab)) continue;
                    if ((EntityManager.GetComponentData<Temp>(e).m_Flags & (TempFlags.Delete | TempFlags.Cancel)) != 0) continue;
                    ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(prefab);
                    float2 a = g.m_Bounds.min.xz, b = g.m_Bounds.max.xz;
                    if (EntityManager.HasComponent<BuildingData>(prefab)) { float2 lot = (float2)EntityManager.GetComponentData<BuildingData>(prefab).m_LotSize * 4f; a = math.min(a, -lot); b = math.max(b, lot); }
                    a += 0.1f; b -= 0.1f;
                    float2[] r = Turned(EntityManager.GetComponentData<Transform>(e), new[] { a, new float2(b.x, a.y), b, new float2(a.x, b.y) });
                    Bounds2 box = Room.Bounds(r);
                    var q = new Quad2(r[0], r[1], r[2], r[3]);
                    if (stations == null) { stations = Standing(); AddWays(stations); }
                    foreach (Stand s in stations)
                    {
                        if (!s.Known || !MathUtils.Intersect(box, s.Box)) continue;
                        if (Room.Meet(s.All, q) || s.Lot != null && Room.Meet(s.Lot, q)) touched.Add(s.Prefab); else clear.Add(s.Prefab);
                    }
                }
            clear.ExceptWith(touched);
            clear.ExceptWith(m_Display.WaySet());
            Count(clear);
            CountWays(touched);
        }

        private void Count(HashSet<Entity> small) => m_Display.Small.Want(this, small);
    }

    /// <summary>Closed lines and cells on the map.</summary>
    internal static class Room
    {
        public static Bounds2 Bounds(float2[] ring)
        {
            var b = new Bounds2(float.MaxValue, float.MinValue);
            foreach (float2 p in ring) b |= p;
            return b;
        }

        public static bool Inside(float2[] ring, float2 p)
        {
            bool on = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                if (ring[i].y > p.y != ring[j].y > p.y && p.x < (ring[j].x - ring[i].x) * (p.y - ring[i].y) / (ring[j].y - ring[i].y) + ring[i].x) on = !on;
            return on;
        }

        /// <summary>From a place to the nearest point of the line.</summary>
        public static float Far(float2[] ring, float2 p)
        {
            float least = float.MaxValue;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                float2 way = ring[i] - ring[j];
                float t = math.saturate(math.dot(p - ring[j], way) / math.max(1e-6f, math.lengthsq(way)));
                least = math.min(least, math.distance(p, ring[j] + way * t));
            }
            return least;
        }

        /// <summary>Do two of them have any ground in common?</summary>
        public static bool Meet(float2[] a, float2[] b)
        {
            // a little within its corners: those that only touch have none, and those that share a side have
            bool Within(float2[] ring, float2[] other)
            {
                float2 middle = 0f;
                foreach (float2 p in other) middle += p / other.Length;
                foreach (float2 p in other) { float2 q = p + math.normalizesafe(middle - p) * 0.05f; if (Inside(ring, q) && Inside(other, q)) return true; }
                return false;
            }
            if (Within(a, b) || Within(b, a)) return true;
            for (int i = 0, j = a.Length - 1; i < a.Length; j = i++) for (int k = 0, l = b.Length - 1; k < b.Length; l = k++) if (Cross(a[j], a[i], b[l], b[k])) return true;
            return false;
        }

        private static float Side(float2 a, float2 b, float2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        public static bool Cross(float2 a, float2 b, float2 c, float2 d) => Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f;

        /// <summary>Do they have any ground in common?</summary>
        public static bool Meet(float2[] ring, Quad2 q)
        {
            if (Inside(ring, q.a) || Inside(ring, (q.a + q.c) * 0.5f)) return true;
            float2 low = math.min(math.min(q.a, q.b), math.min(q.c, q.d)), high = math.max(math.max(q.a, q.b), math.max(q.c, q.d));
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                float2 a = ring[j], b = ring[i];
                if (math.any(math.max(a, b) < low) || math.any(math.min(a, b) > high)) continue;
                if (Cross(a, b, q.a, q.b) || Cross(a, b, q.b, q.c) || Cross(a, b, q.c, q.d) || Cross(a, b, q.d, q.a)) return true;
            }
            float2 p = ring[0];      // all of it within the cell
            float s1 = Side(q.a, q.b, p), s2 = Side(q.b, q.c, p), s3 = Side(q.c, q.d, p), s4 = Side(q.d, q.a, p);
            return s1 > 0f && s2 > 0f && s3 > 0f && s4 > 0f || s1 < 0f && s2 < 0f && s3 < 0f && s4 < 0f;
        }
    }
}
