using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.Mathematics;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Prefabs.Effects;
using Game.Tools;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using GeometryFlags = Game.Objects.GeometryFlags;

namespace StationDisplayProto
{
    public static partial class Library
    {
        private static Task<Built>[] s_AnnexModels;

        /// <summary>What can be added to stations, in the order of Annex.All; an entry is null when it could not be made.</summary>
        public static readonly BuildingPrefab[] Annexes = new BuildingPrefab[Annex.All.Length];
        /// <summary>Their escalators as they run where traffic keeps right; null = none.</summary>
        public static readonly Belt[][] AnnexBelts = new Belt[Annex.All.Length][];

        /// <summary>All of them are made in every session, whatever the city needs: any save may have them.</summary>
        private static void MakeAnnexes(List<PrefabBase> add)
        {
            for (int i = 0; i < Annex.All.Length; i++)
            {
                Annex a = Annex.All[i];
                try
                {
                    Built b = s_AnnexModels[i].Result;
                    var own = new List<PrefabBase>();
                    var parts = new List<ObjectMeshInfo>();
                    // the entrance goes down into the ground: a base under it would fill the stair
                    MakeModels(a.Name, b, Variant.ToolGlass, s_Surfaces[GameMaterials.Name], a.What == Annex.Kind.Subway, float3.zero, quaternion.identity, own, parts);
                    Walkways ways = a.Ways();
                    ways.Widths = b.Widths;
                    BuildingPrefab p = Working.MakeAnnex(a, ways);
                    Working.Put(p, b.Things, float3.zero, quaternion.identity);
                    p.name = a.Name;
                    p.m_Meshes = parts.ToArray();
                    p.AddComponent<EffectSource>().m_Effects = Lights(b, float3.zero, quaternion.identity);
                    UIObject ui = p.AddComponent<UIObject>();
                    ui.m_Priority = a.What == Annex.Kind.Subway ? 20 : a.Deep == 4 ? 10 : 11;
                    ui.m_Icon = "coui://ui-mods/station-display-ui/annex-" + (a.What == Annex.Kind.Subway ? "subway" : a.What == Annex.Kind.Bus ? "bus" : a.Deep == 4 ? "court" : "court-small") + ".png";
                    own.Add(p);
                    add.AddRange(own);
                    Annexes[i] = p;
                    AnnexBelts[i] = b.Belts.Count == 0 ? null : b.Belts.ToArray();
                    Say(a.Name, b);
                }
                catch (Exception e) { Mod.Log.Error(e, "Could not make " + a.Name); }
            }
            s_AnnexModels = null;
        }
    }

    /// <summary>
    /// The game's own list of upgrades, for stations made while it runs: buildings that are placed near a station and count to it from then
    /// on. The game wants both sides to know of each other, which it does itself only for prefabs that name their upgrades from the start.
    /// </summary>
    public sealed class Upgrades
    {
        /// <summary>So far from the station's square it can be placed, in metres.</summary>
        public const float Reach = 300f;

        private readonly World m_World;
        private readonly PrefabSystem m_Prefabs;
        private readonly ToolSystem m_Tools;
        private readonly ObjectToolSystem m_ObjectTool;
        private readonly CityConfigurationSystem m_City;
        private readonly SmallSizes m_Small;
        private readonly Dictionary<Entity, HashSet<Entity>> m_Joined = new Dictionary<Entity, HashSet<Entity>>();     // prefabs of stations, each with itself and those of its columns
        private HashSet<Entity> m_AllJoined;                                    // all of these together; null = to be put together again
        private bool m_Failed;

        private EntityManager EntityManager => m_World.EntityManager;

        public Upgrades(World world, SmallSizes small)
        {
            m_World = world;
            m_Small = small;
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
            m_Tools = world.GetOrCreateSystemManaged<ToolSystem>();
            m_ObjectTool = world.GetOrCreateSystemManaged<ObjectToolSystem>();
            m_City = world.GetOrCreateSystemManaged<CityConfigurationSystem>();
        }

        /// <summary>Is it offered in this city? Of those for buses there is one for each side traffic keeps to.</summary>
        private bool Fits(int i)
        {
            Annex a = Annex.All[i];
            return a.What == Annex.Kind.Subway ? Working.Underground : a.What == Annex.Kind.Court && Working.Wheels && a.Left == m_City.leftHandTraffic;
        }

        /// <summary>Tells a station's prefab what can be added to it. Again and again: the next city may drive on the other side.</summary>
        public void Join(BuildingPrefab station, Library.Info info)
        {
            if (m_Failed) return;
            try
            {
                Entity e = m_Prefabs.GetEntity(station);
                for (int i = 0; i < Library.Annexes.Length; i++)
                {
                    BuildingPrefab annex = Library.Annexes[i];
                    if (annex == null || !m_Prefabs.TryGetEntity(annex, out Entity a) || !EntityManager.HasBuffer<ServiceUpgradeBuilding>(a)) continue;
                    if (!EntityManager.HasBuffer<BuildingUpgradeElement>(e)) station.AddUpgrade(EntityManager, annex.GetComponent<Game.Prefabs.ServiceUpgrade>());
                    DynamicBuffer<ServiceUpgradeBuilding> stations = EntityManager.GetBuffer<ServiceUpgradeBuilding>(a);
                    bool known = false;
                    for (int k = 0; k < stations.Length; k++) known |= stations[k].m_Building == e;
                    if (!known) stations.Add(new ServiceUpgradeBuilding(e));
                    DynamicBuffer<BuildingUpgradeElement> upgrades = EntityManager.GetBuffer<BuildingUpgradeElement>(e);
                    int at = -1;
                    for (int k = 0; k < upgrades.Length; k++) if (upgrades[k].m_Upgrade == a) at = k;
                    if (Fits(i) && at < 0) upgrades.Add(new BuildingUpgradeElement(a));
                    if (!Fits(i) && at >= 0) upgrades.RemoveAt(at);
                }
                // a lot on the pavement of a road reaches a little beyond it, where houses may stand
                bool inRoad = info.Shape.Over != null && info.Shape.Over.OnWalk(info.Shape.Front);
                if (!EntityManager.HasComponent<CollisionVolumeData>(e)) EntityManager.AddComponentData(e, new CollisionVolumeData { m_Size = inRoad ? new float3(1f, 4f, 1f) : new float3(station.m_LotWidth * 8f - 0.4f, 4f, station.m_LotDepth * 8f - 0.4f) });
                var parts = new HashSet<Entity> { e };
                foreach (var (post, _) in info.Posts) if (m_Prefabs.TryGetEntity(post, out Entity p)) parts.Add(p);
                foreach (var (ground, _) in info.Grounds) if (m_Prefabs.TryGetEntity(ground, out Entity p)) parts.Add(p);
                if (!m_Joined.TryGetValue(e, out HashSet<Entity> before) || !before.SetEquals(parts)) { m_Joined[e] = parts; m_AllJoined = null; }
            }
            catch (Exception x)
            {
                m_Failed = true;        // stations work without
                Mod.Log.Error(x, "Stations cannot have upgrades");
            }
        }

        /// <summary>Stations placed by 0.27.0 or older were saved without a place for upgrades. Returns true when it was missing.</summary>
        public bool Equip(Entity building)
        {
            if (m_Failed || EntityManager.HasBuffer<InstalledUpgrade>(building) || EntityManager.HasComponent<Destroyed>(building)) return false;
            EntityManager.AddBuffer<InstalledUpgrade>(building);
            if (!EntityManager.HasBuffer<Game.Net.SubNet>(building)) EntityManager.AddBuffer<Game.Net.SubNet>(building);
            if (!EntityManager.HasBuffer<Game.Routes.SubRoute>(building)) EntityManager.AddBuffer<Game.Routes.SubRoute>(building);
            return true;
        }

        /// <summary>
        /// While an upgrade is placed, the game looks at the station again as if it were placed too, and above 7 m that is a box round all of
        /// it (see DisplaySystem.Settle): beside a bent platform it reaches over the neighbours' houses, and nothing could be added.
        /// So for that time a station counts as its square only, and its columns as next to nothing. The same while the bulldozer is in hand: an upgrade
        /// that is to be taken away has the game look at the station in the same way, which was then in the way of the houses beside it, and could not go without it.
        /// </summary>
        public void Guard()
        {
            HashSet<Entity> small = null;
            if (!m_Failed && m_Joined.Count > 0)
            {
                if (m_Tools.activeTool == m_ObjectTool && m_ObjectTool.prefab is BuildingPrefab p && Array.IndexOf(Library.Annexes, p) >= 0)
                {
                    Entity e = m_Tools.selected;
                    for (int i = 0; i < 8 && EntityManager.Exists(e); i++)
                    {
                        if (EntityManager.HasComponent<PrefabRef>(e) && m_Joined.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out small)) break;
                        if (!EntityManager.HasComponent<Owner>(e)) break;
                        e = EntityManager.GetComponentData<Owner>(e).m_Owner;
                    }
                }
                else if (m_Tools.activeTool != null && m_Tools.activeTool.toolID == BulldozeToolSystem.kToolID)     // or that of another mod which works in its place
                {
                    if (m_AllJoined == null) { m_AllJoined = new HashSet<Entity>(); foreach (HashSet<Entity> of in m_Joined.Values) m_AllJoined.UnionWith(of); }
                    small = m_AllJoined;
                }
            }
            m_Small.Want(this, small);
        }

        /// <summary>Before another city is loaded.</summary>
        public void Forget() { m_Failed = false; m_Small.Want(this, null); }

        /// <summary>Their escalators run too; where traffic keeps left people keep left on a stair as well, so there they run the other way.</summary>
        public void WithBelts(Dictionary<Entity, Library.Info> all)
        {
            for (int i = 0; i < Library.Annexes.Length; i++)
            {
                if (Library.Annexes[i] == null || Library.AnnexBelts[i] == null || !m_Prefabs.TryGetEntity(Library.Annexes[i], out Entity e)) continue;
                Belt[] belts = Library.AnnexBelts[i];
                if (m_City.leftHandTraffic) belts = belts.Select(b => new Belt { Middle = b.Middle, Side = b.Side, Back = !b.Back }).ToArray();
                all[e] = new Library.Info { Bounds = new Bounds3(-1f, 1f), Belts = belts };
            }
        }

        private Dictionary<Entity, string> m_All;
        /// <summary>By the game's number for their prefab.</summary>
        public Dictionary<Entity, string> All()
        {
            int n = 0;
            foreach (BuildingPrefab p in Library.Annexes) if (p != null) n++;
            if (m_All != null && m_All.Count == n) return m_All;
            var r = new Dictionary<Entity, string>();
            foreach (BuildingPrefab p in Library.Annexes) if (p != null && m_Prefabs.TryGetEntity(p, out Entity e)) r[e] = p.name;
            return m_All = r;
        }

        /// <summary>What the game made of them.</summary>
        public void Report()
        {
            foreach (BuildingPrefab p in Library.Annexes)
            {
                if (p == null || !m_Prefabs.TryGetEntity(p, out Entity e)) continue;
                string text = $"{p.name}: entity {e.Index}";
                if (EntityManager.HasComponent<ObjectGeometryData>(e)) { ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e); text += $", size {g.m_Size}, flags {g.m_Flags}"; if (g.m_Size.z <= 0f) Mod.Log.Error(p.name + ": the game did not set this prefab up"); }
                if (EntityManager.HasComponent<BuildingData>(e)) text += $", building {EntityManager.GetComponentData<BuildingData>(e).m_Flags}";
                if (EntityManager.HasComponent<PlaceableObjectData>(e)) text += $", placement {EntityManager.GetComponentData<PlaceableObjectData>(e).m_Flags}";
                text += $", for {EntityManager.GetBuffer<ServiceUpgradeBuilding>(e, true).Length} stations";
                Mod.Log.Info(text);
            }
        }
    }
}
