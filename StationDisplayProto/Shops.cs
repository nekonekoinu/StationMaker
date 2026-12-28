using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Game.Buildings;
using Game.Common;
using Game.Economy;
using Game.Effects;
using Game.Objects;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Building = Game.Buildings.Building;

namespace StationDisplayProto
{
    /// <summary>
    /// The store beside the station as a building of its own, where a company moves in: made like the game's own signature buildings of the
    /// commercial zones, so it needs no zone under it, and the game takes care of customers, staff, rent, taxes, electricity and water.
    /// A save knows it by its name, which is made from that of the station; the station's record tells how it looks.
    /// </summary>
    public static class Shops
    {
        private static ZonePrefab s_Zone, s_Low;

        /// <summary>Can companies move into the shops under the tracks? They count as commerce of low density.</summary>
        public static bool CanLet => s_Low != null;

        /// <summary>False: the game lacks what it takes, and the store is a part of the station for looks only, as before 0.36.</summary>
        public static bool Possible => s_Zone != null;

        public static void Find(PrefabSystem prefabs)
        {
            s_Zone = prefabs.TryGetPrefab(new PrefabID("ZonePrefab", "Commercial High"), out PrefabBase p) ? p as ZonePrefab : null;
            s_Low = prefabs.TryGetPrefab(new PrefabID("ZonePrefab", "Commercial Low"), out PrefabBase low) ? low as ZonePrefab : null;
            if (s_Low == null) Mod.Log.Warn("The game has no zone \"Commercial Low\": shops under tracks are for looks only");
            if (s_Zone == null) Mod.Log.Warn("The game has no zone \"Commercial High\": stores beside stations are for looks only");
        }

        public static string Name(string station) => station.Replace(" Shape ", " Shop ");

        /// <summary>Shops under the tracks, see Library.MakeRow.</summary>
        public static string RowName(string station, int number) => station.Replace(" Shape ", " Row ") + " " + (number + 1);

        private static readonly ResourceInEditor[] s_RowGoods = { ResourceInEditor.Food, ResourceInEditor.Beverages, ResourceInEditor.ConvenienceFood, ResourceInEditor.Paper, ResourceInEditor.Meals, ResourceInEditor.Textiles };

        /// <summary>
        /// Some of the shops under a station: a building on the station's own lot, as MakeTower, so that it is entered over the same street.
        /// floors: storeys of all bays together; each has about as much room as one and a half cells.
        /// </summary>
        public static BuildingPrefab MakeRow(int number, int floors, Walkways w)
        {
            BuildingPrefab b = MakeTower(1, w);
            b.GetComponent<PlaceableZonedBuilding>().m_ZoneType = s_Low;
            BuildingProperties p = b.GetComponent<BuildingProperties>();
            p.m_AllowedSold = new[] { s_RowGoods[number % s_RowGoods.Length] };
            p.m_SpaceMultiplier = math.max(0.05f, floors * 1.5f / (w.LotW * w.LotD));
            return b;
        }

        /// <summary>The storeys over a station, see Library.MakeTower.</summary>
        public static string TowerName(string station) => station.Replace(" Shape ", " Tower ");

        /// <summary>
        /// What is sold there. One thing only: for such a building the game itself founds a company that sells it and prefers this
        /// place. With several to choose from it would stand empty until some company happens to look for a place.
        /// </summary>
        public static ResourceInEditor Goods(int storeys) => storeys < 5 ? ResourceInEditor.Food : storeys < 8 ? ResourceInEditor.Textiles : storeys < 13 ? ResourceInEditor.Electronics : ResourceInEditor.Meals;

        /// <summary>How much room there is for each cell of the lot, which decides on staff and rent. The game's own high commercial buildings have 3.</summary>
        private static float Space(int storeys) => storeys <= 6 ? storeys * 0.5f : math.min(4f, 3f + (storeys - 6) * 0.12f);

        public static BuildingPrefab Make(Mall m, bool head)
        {
            var b = ScriptableObject.CreateInstance<BuildingPrefab>();
            b.m_LotWidth = Mall.Across;
            b.m_LotDepth = m.Deep;
            b.m_AccessType = BuildingAccessType.Front;
            b.AddComponent<PlaceableZonedBuilding>().m_ZoneType = s_Zone;
            BuildingProperties p = b.AddComponent<BuildingProperties>();
            p.m_AllowedSold = new[] { Goods(m.Storeys) };
            p.m_AllowedInput = p.m_AllowedManufactured = p.m_AllowedStored = Array.Empty<ResourceInEditor>();
            p.m_SpaceMultiplier = Space(m.Storeys);
            b.AddComponent<ObjectSubAreas>().m_SubAreas = new[] { new ObjectSubAreaInfo { m_AreaPrefab = Working.Paving, m_NodePositions = Ground(m, head), m_ParentMeshes = new[] { -1, -1, -1, -1 } } };
            return b;
        }

        /// <summary>
        /// The storeys over a station. The game takes it for a building on the station's own lot, so that it is entered over the same street; it does
        /// nothing to the ground (DisplaySystem.SettleTower).
        /// </summary>
        public static BuildingPrefab MakeTower(int storeys, Walkways w)
        {
            var b = ScriptableObject.CreateInstance<BuildingPrefab>();
            b.m_LotWidth = w.LotW;
            b.m_LotDepth = w.LotD;
            b.m_AccessType = BuildingAccessType.Front;
            b.AddComponent<PlaceableZonedBuilding>().m_ZoneType = s_Zone;
            BuildingProperties p = b.AddComponent<BuildingProperties>();
            p.m_AllowedSold = new[] { Goods(storeys) };
            p.m_AllowedInput = p.m_AllowedManufactured = p.m_AllowedStored = Array.Empty<ResourceInEditor>();
            p.m_SpaceMultiplier = Space(storeys);
            return b;
        }

        /// <summary>The pavement round it. Behind it that of the station goes on, but not beside a terminus.</summary>
        public static float3[] Ground(Mall m, bool head)
        {
            const float inset = 0.3f;
            m.Place(out _, out _, out float back, out _);
            float x = Mall.Across * 4f - inset, z0 = head ? -m.Deep * 4f + inset : back - 0.5f, z1 = m.Deep * 4f - inset;
            return new[] { new float3(-x, 0f, z0), new float3(-x, 0f, z1), new float3(x, 0f, z1), new float3(x, 0f, z0) };
        }
    }

    public static partial class Library
    {
        /// <summary>Its models are made with those of the station.</summary>
        private static async Task<Built> WithShop(Task<Built> station, StationShape shape)
        {
            Task<Built> shop = Build(l => ModernStation.BuildStore(shape.Spec, l), shape.Spec.Look);
            Built b = await station.ConfigureAwait(false);
            b.Shop = await shop.ConfigureAwait(false);
            return b;
        }

        private static async Task<Built> WithTower(Task<Built> station, StationShape shape)
        {
            Task<Built> tower = Build(l => ModernStation.BuildTower(shape.Spec, l), shape.Spec.Look);
            Built b = await station.ConfigureAwait(false);
            b.Tower = await tower.ConfigureAwait(false);
            return b;
        }

        private static async Task<Built> WithRows(Task<Built> station, StationShape shape)
        {
            Task<Built>[] rows = ModernStation.ShopRuns(shape).Select(run => Build(l => ModernStation.BuildShops(shape, run, l), shape.Spec.Look)).ToArray();
            Built b = await station.ConfigureAwait(false);
            b.Rows = await Task.WhenAll(rows).ConfigureAwait(false);
            return b;
        }

        /// <summary>The prefabs of some shops under the tracks; their models lie where those of the station do.</summary>
        private static BuildingPrefab MakeRow(StationShape shape, Walkways ways, Built b, int number, int glass, SurfaceAsset plate, float3 at, quaternion turn, List<PrefabBase> add)
        {
            string name = Shops.RowName(shape.Name, number);
            var parts = new List<ObjectMeshInfo>();
            MakeModels(name, b, glass, plate, true, at, turn, add, parts);
            BuildingPrefab p = Shops.MakeRow(number, ModernStation.ShopFloors(shape, ModernStation.ShopRuns(shape)[number]), ways);
            p.name = name;
            p.m_Meshes = parts.ToArray();
            if (b.Lamps.Count > 0) p.AddComponent<EffectSource>().m_Effects = Lights(b, at, turn);
            add.Add(p);
            Say(name, b);
            return p;
        }

        /// <summary>The prefabs of the storeys over a station; their models lie where those of the station do.</summary>
        private static BuildingPrefab MakeTower(StationShape shape, Walkways ways, Built b, int glass, SurfaceAsset plate, float3 at, quaternion turn, List<PrefabBase> add)
        {
            string name = Shops.TowerName(shape.Name);
            var parts = new List<ObjectMeshInfo>();
            MakeModels(name, b, glass, plate, true, at, turn, add, parts);
            BuildingPrefab p = Shops.MakeTower(shape.Tower, ways);
            p.name = name;
            p.m_Meshes = parts.ToArray();
            if (b.Lamps.Count > 0) p.AddComponent<EffectSource>().m_Effects = Lights(b, at, turn);
            add.Add(p);
            Say(name, b);
            return p;
        }

        /// <summary>The prefabs of the store: its models and, last, the building.</summary>
        private static BuildingPrefab MakeShop(StationShape shape, Built b, int glass, SurfaceAsset plate, List<PrefabBase> add)
        {
            string name = Shops.Name(shape.Name);
            var parts = new List<ObjectMeshInfo>();
            MakeModels(name, b, glass, plate, false, float3.zero, quaternion.identity, add, parts);
            BuildingPrefab p = Shops.Make(shape.Mall, shape.Head != null);
            p.name = name;
            p.m_Meshes = parts.ToArray();
            p.AddComponent<EffectSource>().m_Effects = Lights(b, float3.zero, quaternion.identity);
            add.Add(p);
            Say(name, b);
            return p;
        }
    }

    public partial class DisplaySystem
    {
        // Stores and whether a company was seen in them; m_CheckShops counts frames until they are looked at again.
        private readonly Dictionary<Entity, Entity> m_Tenants = new Dictionary<Entity, Entity>();
        private int m_CheckShops, m_StoresSeen = -1;
        private const int ShopsEvery = 600;

        private bool ShopReady(BuildingPrefab shop)
        {
            Entity e = m_Prefabs.GetEntity(shop);
            return EntityManager.HasComponent<ObjectGeometryData>(e) && EntityManager.GetComponentData<ObjectGeometryData>(e).m_Size.z > 0f
                && EntityManager.HasComponent<SpawnableBuildingData>(e) && EntityManager.GetComponentData<SpawnableBuildingData>(e).m_ZonePrefab != Entity.Null;
        }

        /// <summary>The store beside the station that is being placed, on its own lot with the same front. It belongs to nobody, like any building of the city.</summary>
        private void PlaceShop(EntityCommandBuffer buffer, StationShape shape, BuildingPrefab shop, float3 station, quaternion turn)
        {
            Entity prefab = m_Prefabs.GetEntity(shop);
            float3 at = station + math.rotate(turn, new float3(shape.Mall.Aside(shape.Spec), 0f, 0f));
            Entity e = buffer.CreateEntity();
            buffer.AddComponent(e, new CreationDefinition { m_Prefab = prefab, m_Flags = CreationFlags.Permanent, m_RandomSeed = 1 });
            buffer.AddComponent(e, new ObjectDefinition { m_ParentMesh = -1, m_Position = at, m_LocalPosition = at, m_Rotation = turn, m_LocalRotation = turn, m_Scale = 1f, m_Intensity = 1f, m_Probability = 100, m_PrefabSubIndex = -1 });
            buffer.AddComponent(e, default(Updated));
            buffer.AddComponent(e, default(Deleted));
            Entity area = buffer.CreateEntity();
            buffer.AddComponent(area, new CreationDefinition { m_Prefab = m_Prefabs.GetEntity(Working.Paving), m_Flags = CreationFlags.Permanent, m_RandomSeed = 2 });
            buffer.AddComponent(area, new OwnerDefinition { m_Prefab = prefab, m_Position = at, m_Rotation = turn });
            buffer.AddComponent(area, default(Updated));
            buffer.AddComponent(area, default(Deleted));
            DynamicBuffer<Game.Areas.Node> nodes = buffer.AddBuffer<Game.Areas.Node>(area);
            float3[] ground = Shops.Ground(shape.Mall, shape.Head != null);
            for (int i = 0; i <= ground.Length; i++) nodes.Add(new Game.Areas.Node(ObjectUtils.LocalToWorld(at, turn, ground[i % ground.Length]), float.MinValue));
            m_CheckShops = 60;
        }

        /// <summary>The storeys over the station that is being placed: in the same place, as their models are made that way.</summary>
        private void PlaceTower(EntityCommandBuffer buffer, BuildingPrefab tower, float3 at, quaternion turn, int seed)
        {
            Entity e = buffer.CreateEntity();
            buffer.AddComponent(e, new CreationDefinition { m_Prefab = m_Prefabs.GetEntity(tower), m_Flags = CreationFlags.Permanent, m_RandomSeed = seed });
            buffer.AddComponent(e, new ObjectDefinition { m_ParentMesh = -1, m_Position = at, m_LocalPosition = at, m_Rotation = turn, m_LocalRotation = turn, m_Scale = 1f, m_Intensity = 1f, m_Probability = 100, m_PrefabSubIndex = -1 });
            buffer.AddComponent(e, default(Updated));
            buffer.AddComponent(e, default(Deleted));
            m_CheckShops = 60;
        }

        /// <summary>
        /// The storeys over a station stand in the air: they are no obstacle below that, take no ground and do not level any. Otherwise what is
        /// added to the station later, or a path under it, would be in their way. below: shops under the tracks, which are no obstacle but for their top.
        /// </summary>
        private void SettleTower(BuildingPrefab tower, Bounds3 bounds, bool below)
        {
            Entity e = m_Prefabs.GetEntity(tower);
            if (!EntityManager.HasComponent<ObjectGeometryData>(e)) return;
            ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e);
            if (g.m_Size.z <= 0f) return;
            g.m_Bounds = bounds;
            g.m_Size = math.max(ObjectUtils.GetSize(g.m_Bounds), new float3(1f, 5f, 1f));
            g.m_Flags &= ~(GeometryFlags.Overridable | GeometryFlags.Brushable | GeometryFlags.ExclusiveGround | GeometryFlags.OccupyZone | GeometryFlags.HasLot);
            g.m_Flags |= GeometryFlags.Standing | GeometryFlags.IgnoreLegCollision;
            g.m_LegSize = new float3(1f, math.max(1f, below ? bounds.max.y - 0.5f : bounds.min.y), 1f);
            g.m_LegOffset = default;
            EntityManager.SetComponentData(e, g);
            BuildingTerraformData t = EntityManager.GetComponentData<BuildingTerraformData>(e);
            t.m_DontRaise = t.m_DontLower = true;
            EntityManager.SetComponentData(e, t);
            SettleUpkeep(tower, e);
        }

        /// <summary>
        /// The game reckons a building's upkeep from its lot, which here is only the small square before the station, however much room there is. It
        /// has to be that of an ordinary building of the zone with as much room.
        /// </summary>
        private void SettleUpkeep(BuildingPrefab own, Entity e)
        {
            if (!EntityManager.HasComponent<ConsumptionData>(e) || !(own.GetComponent<PlaceableZonedBuilding>()?.m_ZoneType is ZonePrefab zone)) return;
            ZoneServiceConsumption costs = zone.GetComponent<ZoneServiceConsumption>();
            ZoneProperties usual = zone.GetComponent<ZoneProperties>();
            EntityQuery economy = GetEntityQuery(ComponentType.ReadOnly<EconomyParameterData>());
            if (costs == null || usual == null || economy.IsEmptyIgnoreFilter) return;
            EconomyParameterData parameters = economy.GetSingleton<EconomyParameterData>();
            float cells = own.m_LotWidth * own.m_LotDepth * own.GetComponent<BuildingProperties>().m_SpaceMultiplier / math.max(0.1f, usual.m_SpaceMultiplier);
            ConsumptionData c = EntityManager.GetComponentData<ConsumptionData>(e);
            int was = c.m_Upkeep;
            c.m_Upkeep = PropertyRenterSystem.GetUpkeep(5, costs.m_Upkeep, math.max(1, (int)math.round(cells)), Game.Zones.AreaType.Commercial, ref parameters);
            EntityManager.SetComponentData(e, c);
            Mod.Log.Info($"{own.name}: upkeep {was} -> {c.m_Upkeep}, as for {cells:0.0} cells");
        }

        /// <summary>The buildings that belong to stations: the kind of each and the station it was made with.</summary>
        public Dictionary<Entity, Entity> Companions()
        {
            if (m_Companions != null && m_CompanionsOf == m_Shapes.Count) return m_Companions;
            var r = new Dictionary<Entity, Entity>();
            foreach (StaticObjectPrefab p in m_Shapes.Values)
            {
                Library.Info i = Library.Of(p);
                if (i?.Shop != null) r[m_Prefabs.GetEntity(i.Shop)] = m_Prefabs.GetEntity(p);
                if (i != null) foreach (var (own, _, _) in i.Lodgers()) r[m_Prefabs.GetEntity(own)] = m_Prefabs.GetEntity(p);
            }
            m_CompanionsOf = m_Shapes.Count;
            return m_Companions = r;
        }
        private Dictionary<Entity, Entity> m_Companions;
        private int m_CompanionsOf;

        /// <summary>
        /// Without its station the storeys over it would hang in the air: they go with it, wherever the two stand. Where that is not known, only when no such station is left anywhere.
        /// </summary>
        private void DropTowers()
        {
            var ours = new Dictionary<Entity, Entity>();
            foreach (StaticObjectPrefab p in m_Shapes.Values) if (Library.Of(p) is Library.Info i) foreach (var (own, _, _) in i.Lodgers()) ours[m_Prefabs.GetEntity(own)] = m_Prefabs.GetEntity(p);
            if (ours.Count == 0) return;
            var standing = new HashSet<Entity>();
            using (NativeArray<PrefabRef> stations = m_Buildings.ToComponentDataArray<PrefabRef>(Allocator.Temp)) foreach (PrefabRef p in stations) standing.Add(p.m_Prefab);
            using NativeArray<Entity> buildings = m_Stores.ToEntityArray(Allocator.Temp);
            foreach (Entity e in buildings)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out Entity station)) continue;
                if (m_Ties.TryGetValue(e, out Tie t) && !t.Away ? Stands(t.Station) : standing.Contains(station)) continue;
                if (t != null && BuiltAgain(t)) { m_Ties.Remove(e); m_CheckRest = true; continue; }
                EntityManager.AddComponent<Deleted>(e);
                Mod.Log.Info($"The building {e.Index} over or under a station goes with it");
            }
        }

        /// <summary>Another station of the kind stands where that of this building stood, as after an undo.</summary>
        private bool BuiltAgain(Tie t)
        {
            using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity s in stations)
            {
                if (EntityManager.GetComponentData<PrefabRef>(s).m_Prefab != t.Kind || !Stands(s)) continue;
                float3 off = ObjectUtils.LocalToWorld(PlaceOf(s), t.Local.m_Position) - t.At.m_Position;
                if (math.length(off.xz) < 1f && math.abs(off.y) < 1f) return true;
            }
            return false;
        }

        /// <summary>Tells the log of each store in the city once, and when a company moves in or out.</summary>
        private void LookAtShops()
        {
            m_CheckShops = ShopsEvery;
            var ours = new Dictionary<Entity, string>();
            foreach (StaticObjectPrefab p in m_Shapes.Values) { BuildingPrefab shop = Library.Of(p)?.Shop; if (shop != null) ours[m_Prefabs.GetEntity(shop)] = shop.name; if (Library.Of(p) is Library.Info i) foreach (var (own, _, _) in i.Lodgers()) ours[m_Prefabs.GetEntity(own)] = own.name; }
            if (ours.Count == 0) return;
            using NativeArray<Entity> buildings = m_Stores.ToEntityArray(Allocator.Temp);
            int seen = 0;
            foreach (Entity e in buildings)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out string name)) continue;
                seen++;
                Entity company = Entity.Null;
                if (EntityManager.HasBuffer<Renter>(e)) { DynamicBuffer<Renter> renters = EntityManager.GetBuffer<Renter>(e, true); if (renters.Length > 0) company = renters[0].m_Renter; }
                if (m_Tenants.TryGetValue(e, out Entity before) && before == company) continue;
                m_Tenants[e] = company;
                string staff = company != Entity.Null && EntityManager.HasComponent<Game.Companies.WorkProvider>(company) ? $", room for {EntityManager.GetComponentData<Game.Companies.WorkProvider>(company).m_MaxWorkers} workers" : "";
                Mod.Log.Info($"{name} {e.Index} at {EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position}: company {NameOf(company)}{staff}, road {NameOf(EntityManager.GetComponentData<Building>(e).m_RoadEdge)}, "
                    + $"looks for a company {EntityManager.HasComponent<PropertyOnMarket>(e) || EntityManager.HasComponent<PropertyToBeOnMarket>(e)}, commercial {EntityManager.HasComponent<CommercialProperty>(e)}, "
                    + $"electricity {EntityManager.HasComponent<ElectricityConsumer>(e)}, water {EntityManager.HasComponent<WaterConsumer>(e)}");
            }
            if (seen != m_StoresSeen) Mod.Log.Info($"{seen} stores of {ours.Count} kinds stand beside, over or under stations");
            m_StoresSeen = seen;
        }
    }
}
