using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Effects;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Routes;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;
using GeometryFlags = Game.Objects.GeometryFlags;

namespace StationDisplayProto
{
    /// <summary>
    /// Registers the stations once the game's own prefabs are there, before any save is read: a save looks its
    /// prefabs up by name, so they have to exist by then. Also makes and places the stations ordered with the tool.
    /// </summary>
    public partial class DisplaySystem : GameSystemBase, Game.Serialization.IPreSerialize
    {
        private const float Clear = 7f;     // up to this height over the track a station made along it collides with nothing

        private enum Stage { Building, Registered, Placed, Settling }

        private sealed class Order
        {
            public StationShape Shape;
            public Task<Library.Built> Work;
            public StaticObjectPrefab Prefab;
            public Stage Stage;
            public int Frames;
            public Entity Placed;
            public List<OwnGround.Ends> Held;       // the paths that keep their own height
        }

        private PrefabSystem m_Prefabs;
        private StationToolSystem m_Tool;
        private TerrainSystem m_Terrain;
        private List<StaticObjectPrefab> m_Stations;
        private readonly Dictionary<string, StaticObjectPrefab> m_Shapes = new Dictionary<string, StaticObjectPrefab>();
        private readonly List<Order> m_Orders = new List<Order>();
        private bool m_Failed, m_Reported;
        private int m_Frames, m_Waited, m_SignFrames, m_Lacked;
        private bool m_SignsFailed;
        private NameSystem m_Names;
        private EntityQuery m_Unlit, m_Objects, m_Buildings, m_Sections, m_Stores;
        private BothWays m_BothWays;
        private EndNodes m_EndNodes;
        private OnPillars m_OnPillars;
        private HiddenPaths m_HiddenPaths;
        private ToolSystem m_ToolSystem;
        private Drives m_Drives;
        private ForecourtRoads m_Roads;
        private EntityQuery m_TrafficConfiguration;
        public void PreSerialize(Context context)
        {
            try { m_Roads?.BeforeSave(); World.GetExistingSystemManaged<EntranceSystem>()?.BeforeSave(); }
            finally { World.GetExistingSystemManaged<StationRecords>()?.Collect(); }
        }
        public void EndSave() => m_Roads?.AfterSave();
        private Lamps m_Lamps;
        private int m_DrivesHeld;
        private bool m_LampsFailed, m_GuardFailed;
        private int m_CheckDrives;      // the same for the lanes for buses and taxis
        private int m_CheckPaths;       // the same for the paths at the entrances
        private int m_CheckTracks;      // frames until the tracks under the stations are looked at; 0 = nothing to do

        /// <summary>False when the stations could not be registered: then none can be made in this session.</summary>
        public bool Usable => !m_Failed && m_Stations != null;

        /// <summary>Several tracks laid as one net.</summary>
        public TrackKinds Kinds { get; private set; }

        public bool Busy
        {
            get
            {
                foreach (Order o in m_Orders) if (o.Stage != Stage.Settling) return true;
                return false;
            }
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            Kinds = new TrackKinds(EntityManager, m_Prefabs);
            m_Tool = World.GetOrCreateSystemManaged<StationToolSystem>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Names = World.GetOrCreateSystemManaged<NameSystem>();
            m_Stores = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Game.Buildings.CommercialProperty>(), ComponentType.ReadOnly<Game.Objects.Transform>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Buildings = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            CreateOwn();
            m_BothWays = new BothWays(World, GetEntityQuery(BothWays.Marked));
            m_OnPillars = new OnPillars(World, GetEntityQuery(OnPillars.Raised));
            m_HiddenPaths = new HiddenPaths(World);
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Drives = new Drives(World);
            m_Roads = new ForecourtRoads(World);
            m_TrafficConfiguration = GetEntityQuery(ComponentType.ReadOnly<TrafficConfigurationData>());
            m_Lamps = new Lamps(World);
            m_Exits = new Exits(World);
            Small = new SmallSizes(World);
            m_Upgrades = new Upgrades(World, Small);
            m_Room = World.GetOrCreateSystemManaged<ZoneRoomSystem>();
            m_InnerWays = new InnerWays(World, GetEntityQuery(InnerWays.Marked));
            m_OwnGround = new OwnGround(World);
            m_Sections = GetEntityQuery(ComponentType.ReadWrite<NetSectionPiece>());
            m_Unlit = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Static>(), ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.Exclude<EnabledEffect>(), ComponentType.Exclude<Owner>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Objects = GetEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Static>(), ComponentType.ReadOnly<Game.Objects.Transform>(), ComponentType.ReadOnly<EnabledEffect>(),
                ComponentType.Exclude<Owner>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
        }

        private Exits m_Exits;
        private InnerWays m_InnerWays;     // null = it failed once
        private int m_CheckWarnings;
        private Upgrades m_Upgrades;
        /// <summary>The prefabs of ours that count as little more than nothing right now.</summary>
        internal SmallSizes Small { get; private set; }
        private OwnGround m_OwnGround;
        private int m_CheckExits, m_CheckAnnexes;
        private readonly HashSet<Entity> m_Looked = new HashSet<Entity>();

        /// <summary>What stations placed by an older version lack: staff, upkeep and so on, and the way from the second exit to the street.</summary>
        private void Complete()
        {
            EntityQuery efficiency = GetEntityQuery(ComponentType.ReadOnly<BuildingEfficiencyParameterData>());
            int grace = efficiency.IsEmptyIgnoreFilter ? 0 : efficiency.GetSingleton<BuildingEfficiencyParameterData>().m_ServiceBuildingEfficiencyGracePeriod, equipped = 0, open = 0;
            var ours = new Dictionary<Entity, StationShape>();
            foreach (StaticObjectPrefab p in m_Shapes.Values) { StationShape s = Library.Of(p).Shape; if (s.Works) ours[m_Prefabs.GetEntity(p)] = s; }
            using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in stations)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s)) continue;
                try
                {
                    if (Services.Complete(EntityManager, e, m_Shapes[s.Name], grace)) equipped++;
                    if (m_Upgrades.Equip(e)) open++;
                    if (m_Rejoin.Remove(e) ? m_Exits.JoinAll(e, Now(e, s)) : m_Exits.Join(e, Now(e, s))) m_CheckExits = 10;
                }
                catch (Exception x) { Mod.Log.Error(x, s.Name + ": could not be completed"); }
                try
                {
                    if (Now(e, s).IsMoved) continue;      // the ground is another there; its paths are where they were put
                    int put = m_OwnGround.Hold(e, OwnGround.Known(s), 0.75f, false, out _, out float off);
                    if (put > 0) Mod.Log.Info($"{s.Name}: {put} paths of its entrances are back on the ground there, from which they were up to {off:0.0} m off; {m_OwnGround.Bridges} were bridges");
                }
                catch (Exception x) { Mod.Log.Error(x, s.Name + ": could not look at the heights of its paths"); }
            }
            if (equipped > 0) Mod.Log.Info($"{equipped} stations of older versions got staff, upkeep and the like");
            if (open > 0) Mod.Log.Info($"{open} stations of older versions can have upgrades now");
        }

        private Entity PedestrianWarning() => m_TrafficConfiguration.CalculateEntityCount() == 1
            ? m_TrafficConfiguration.GetSingleton<TrafficConfigurationData>().m_PedestrianConnectionNotification : Entity.Null;

        private readonly HashSet<Entity> m_Planted = new HashSet<Entity>();

        /// <summary>The game puts trees and benches on a building when it is made or changed. Where an older version had models of them they are missing: have the game look at the building again, once.</summary>
        private void Plant()
        {
            int changed = 0;
            using NativeArray<Entity> buildings = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in buildings)
            {
                if (!m_Prefabs.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out BuildingPrefab p) || p == null || !Working.Standing.TryGetValue(p, out float3[] places)) continue;
                if (!EntityManager.HasBuffer<Game.Objects.SubObject>(e) || EntityManager.HasComponent<Updated>(e) || !m_Planted.Add(e)) continue;
                Game.Objects.Transform t = EntityManager.GetComponentData<Game.Objects.Transform>(e);
                DynamicBuffer<Game.Objects.SubObject> parts = EntityManager.GetBuffer<Game.Objects.SubObject>(e, true);
                var there = new List<float2>();
                for (int i = 0; i < parts.Length; i++) if (EntityManager.HasComponent<Game.Objects.Transform>(parts[i].m_SubObject)) there.Add(EntityManager.GetComponentData<Game.Objects.Transform>(parts[i].m_SubObject).m_Position.xz);
                int missing = 0;
                foreach (float3 place in places) { float2 at = ObjectUtils.LocalToWorld(t, place).xz; if (!there.Exists(o => math.distancesq(o, at) < 0.09f)) missing++; }
                if (missing == 0) continue;
                Mod.Log.Info($"{p.name} {e.Index}: {missing} of {places.Length} trees, benches and the like are missing and will be put there");
                EntityManager.AddComponent<Updated>(e);
                changed++;
            }
            if (changed > 0) m_CheckAnnexes = 90;
        }

        /// <summary>Several changes in a row are looked at once, shortly after the last, but not later than a few seconds after the first.</summary>
        public void TracksChanged()
        {
            m_Once = false;
            if (m_CheckTracks == 0) m_TracksHeld = 0;
            if (m_TracksHeld < 200) { m_TracksHeld += 10 - m_CheckTracks; m_CheckTracks = 10; }
            m_CheckAnnexes = 90; m_CheckTowers = 3;
            m_Turns.Clear();
        }
        private int m_CheckTowers, m_TracksHeld;
        private bool m_CheckRest;       // the stations themselves are to be looked at once no other is being built

        /// <summary>Something was built, changed or removed that paths may be joined to.</summary>
        public void NetsChanged()
        {
            if (m_CheckPaths == 0) m_CheckPaths = 15;
            // when all is quiet, but not later than a few seconds after the first change
            if (m_CheckDrives == 0) { m_CheckDrives = 45; m_DrivesHeld = 0; }
            else if (m_DrivesHeld < 200) { m_DrivesHeld += 45 - math.min(45, m_CheckDrives); m_CheckDrives = 45; }
        }

        /// <summary>Can buses and taxis drive in and out? Once all is quiet, as the game makes the lanes some frames after the street.</summary>
        private void CheckDrives()
        {
            m_Roads.Begin(PedestrianWarning());
            TerrainHeightData heights = m_Terrain.GetHeightData();
            Dictionary<Entity, string> annexes = m_Upgrades.All();
            Dictionary<Entity, StationShape> stations = WorkingStations();
            using NativeArray<Entity> buildings = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in buildings)
            {
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                string name = stations.TryGetValue(prefab, out StationShape s) ? s.Name : annexes.TryGetValue(prefab, out string a) ? $"{a} {e.Index}" : null;
                if (s != null) { Library.Info of = Library.Of(m_Shapes[s.Name]); m_Roads.Pave(e, of.Frontage, of.Facing, ref heights); }
                if (name != null && m_Drives.Update(e, name, m_Roads)) m_CheckDrives = 60;
            }
            if (m_Roads.Finish()) m_CheckDrives = 60;
        }

        private void CheckPaths()
        {
            var ours = new HashSet<Entity>(m_Upgrades.All().Keys);
            foreach (StaticObjectPrefab p in m_Shapes.Values) if (Library.Of(p).Shape.Works) ours.Add(m_Prefabs.GetEntity(p));
            int hidden = 0, shown = 0;
            using (NativeArray<Entity> buildings = m_Buildings.ToEntityArray(Allocator.Temp))
                foreach (Entity e in buildings)
                {
                    Entity kind = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                    if (!ours.Contains(kind)) continue;
                    if (m_Prefabs.TryGetPrefab(kind, out BuildingPrefab b) && b != null && Working.CourtPaths.TryGetValue(b, out Walkways.Ground path)
                        && m_Exits.JoinCourt(e, path)) m_CheckExits = 10;
                    else m_HiddenPaths.Update(e, ref hidden, ref shown);
                }
            // The game's list of the places where nets open the ground is made anew only when something that does so has changed. A path that is not
            // seen does not: where no street is near, a hole in the shape of the path stayed in the ground until something else was built.
            if (hidden + shown > 0) m_BothWays.RefreshOne(Standing());
            if (hidden + shown > 0) Mod.Log.Info($"Paths at the entrances: {hidden} are not seen any more, {shown} lead nowhere and are seen while footpaths are drawn");
        }

        /// <summary>The working stations in this city, as they stand there now. "below": also the platforms of one on the track that crosses under it, as if they were a station.</summary>
        public List<StationShape> Standing(bool below = false)
        {
            var shapes = new List<StationShape>();
            if (m_Shapes.Count == 0) return shapes;
            Dictionary<Entity, StationShape> ours = WorkingStations();
            using NativeArray<Entity> placed = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in placed)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape made)) continue;
                StationShape s = Now(e, made);
                shapes.Add(s);
                if (below && s.Cross != null) shapes.Add(s.Cross.Lower);
            }
            return shapes;
        }

        /// <summary>The stations with escalators, by the game's number for their prefab.</summary>
        public Dictionary<Entity, Library.Info> WithBelts()
        {
            var r = new Dictionary<Entity, Library.Info>();
            foreach (StaticObjectPrefab p in m_Shapes.Values) { Library.Info i = Library.Of(p); if (i?.Belts != null) r[m_Prefabs.GetEntity(p)] = i; }
            m_Upgrades.WithBelts(r);
            return r;
        }

        /// <summary>The stations that work and all that belongs to them, by the game's number for their prefab.</summary>
        internal IEnumerable<(Entity Prefab, Library.Info Info)> WithOutlines()
        {
            foreach (StaticObjectPrefab p in m_Shapes.Values) { Library.Info i = Library.Of(p); if (i?.Shape != null && i.Shape.Works) yield return (m_Prefabs.GetEntity(p), i); }
        }
        private bool m_InCity, m_OutlinesFailed;
        private ZoneRoomSystem m_Room;

        /// <summary>The stations that work, by the game's number for their prefab, as they were made. One that stands in the city may have been moved since: see Now.</summary>
        public Dictionary<Entity, StationShape> WorkingStations()
        {
            if (m_Working != null && m_WorkingOf == m_Shapes.Count) return m_Working;       // shapes are only ever added
            var r = new Dictionary<Entity, StationShape>();
            foreach (StaticObjectPrefab p in m_Shapes.Values) { StationShape s = Library.Of(p)?.Shape; if (s != null && s.Works) r[m_Prefabs.GetEntity(p)] = s; }
            m_WorkingOf = m_Shapes.Count;
            return m_Working = r;
        }
        private Dictionary<Entity, StationShape> m_Working;
        private int m_WorkingOf;

        public bool IsOurs(Entity building)
        {
            if (!EntityManager.HasComponent<PrefabRef>(building)) return false;
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(building).m_Prefab;
            foreach (StaticObjectPrefab p in m_Shapes.Values) if (m_Prefabs.GetEntity(p) == prefab) return true;
            return false;
        }

        private LaneWidths m_LaneWidths;

        private void Narrow()
        {
            m_LaneWidths ??= new LaneWidths(World);
            int lanes = 0, stations = 0;
            Dictionary<Entity, StationShape> ours = WorkingStations();
            using (NativeArray<Entity> buildings = m_Buildings.ToEntityArray(Allocator.Temp))
                foreach (Entity e in buildings)
                {
                    if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s)) continue;
                    int n = m_LaneWidths.Update(e, s, Library.Of(m_Shapes[s.Name])?.Widths);
                    if (n > 0) { stations++; lanes += n; }
                }
            if (lanes > 0) Mod.Log.Info($"{lanes} lanes in {stations} stations were wider than the room beside them and are narrower now");
        }

        /// <summary>Once for every city: joints of tracks laid as one that still have the game's rails from every track to every other. From then on they never get them.</summary>
        private void StraightenJoints()
        {
            if (m_Straightened) return;
            m_Straightened = true;
            try
            {
                RailLaneSystem rails = World.GetOrCreateSystemManaged<RailLaneSystem>();
                List<Entity> odd = rails.Uneven();
                foreach (Entity track in odd) m_BothWays.Refresh(track);
                if (odd.Count > 0) Mod.Log.Info($"Tracks laid as one: {odd.Count} have other rails than their kind has, and are made anew");
                List<Entity> crossed = rails.Crossed(out int looked, out int unknown);
                List<Entity> stray = rails.Stray(), stuck = rails.Stuck(out _);
                if (stuck.Count > 0) Mod.Log.Info($"{stuck.Count} ends of stations have no rails on which trains can go out again, left by version 0.70.0; they are made anew");
                foreach (Entity node in new HashSet<Entity>(crossed.Concat(stray).Concat(stuck))) m_BothWays.RefreshNode(node);
                if (stray.Count > 0) Mod.Log.Info($"{stray.Count} joints of tracks have wires without rails, left by an earlier version; they are made anew");
                int other = rails.Misread(out int nets);
                if (other > 0) Mod.Log.Warn($"Tracks laid as one: on {other} of {nets} nets trains go other ways than their kind says");
                if (looked > 0) Mod.Log.Info($"Tracks laid as one: {nets} nets, {looked} joints looked at, {crossed.Count} of them are made anew without rails across others{(unknown > 0 ? $"; {unknown} rails could not be told" : "")}");
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not look for joints of tracks laid as one"); }
        }
        private bool m_Straightened;

        /// <summary>Once the tracks under the stations are made: can trains come in and go out again at every platform? Told only when it is not as last time.</summary>
        private void LookAtEnds()
        {
            try
            {
                List<Entity> stuck = World.GetOrCreateSystemManaged<RailLaneSystem>().Stuck(out int looked);
                string now = $"{looked} {string.Join(" ", stuck.Select(n => n.Index))}";
                if (now == m_EndsTold) return;
                m_EndsTold = now;
                if (stuck.Count == 0) Mod.Log.Info($"Ends of stations on tracks laid as one: {looked}, trains can come in and go out at every platform");
                else Mod.Log.Warn($"Ends of stations on tracks laid as one: at {stuck.Count} of {looked} trains cannot go out again on some track with a platform: {string.Join(", ", stuck.Select(n => $"node {n.Index} at {EntityManager.GetComponentData<Game.Net.Node>(n).m_Position}"))}");
            }
            catch (Exception e) { if (m_EndsTold != "failed") Mod.Log.Error(e, "Could not look at the ends of the stations"); m_EndsTold = "failed"; }
        }
        /// <summary>Does the game know the surface of every platform? Else nobody gets there.</summary>
        private void LookAtFloors()
        {
            try
            {
                Dictionary<Entity, StationShape> ours = WorkingStations();
                using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
                int mended = 0;
                foreach (Entity e in stations) if (ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s)) mended += (m_Floors ??= new FloorCheck(EntityManager)).Mend(e, $"{s.Name} {e.Index}", With(e));
                if (mended > 0) m_CheckEnds = 120;        // and once more, whether the game sees it the same way
            }
            catch (Exception e) { if (!m_FloorsFailed) Mod.Log.Error(e, "Could not look at the surfaces of the platforms"); m_FloorsFailed = true; }
        }
        private FloorCheck m_Floors;
        private bool m_FloorsFailed;

        /// <summary>Stations of earlier versions whose trains stop halfway although a joint reaches in under the platforms, see Dress.Stop.</summary>
        private void LookAtStops()
        {
            try
            {
                var reaching = new List<string>();
                foreach (StationShape s in Standing(true))
                {
                    if (s.Guest != null || s.Cross != null || (s.Dress?.Through ?? false) || (s.Dress?.Stop ?? 0f) != 0f) continue;
                    float2 taken = (m_Reaching ??= new Site(World)).Taken(s);
                    if (math.cmax(taken) > 14f) reaching.Add($"{s.Name} at {s.Line.Origin}, {s.Line.Length:0} m long, {taken.x:0} and {taken.y:0} m of it");
                }
                string now = string.Join("; ", reaching);
                if (now == m_StopsTold) return;
                m_StopsTold = now;
                if (reaching.Count > 0) Mod.Log.Info($"Joints of tracks reach in under the platforms of {reaching.Count} stations where trains stop halfway; long ones cannot go straight back from there until these are built anew: {now}");
            }
            catch (Exception e) { if (m_StopsTold != "failed") Mod.Log.Error(e, "Could not look at where trains stop"); m_StopsTold = "failed"; }
        }
        private Site m_Reaching;
        private string m_StopsTold = "";

        private int m_CheckEnds;
        private string m_EndsTold = "";
        private JointShapeSystem m_Joints;
        private StationToolSystem m_StationTool;

        private bool m_Again, m_Once;       // to be looked at once more, and: that is why it is looked at, nothing else has changed since

        private void CheckTracks()
        {
            KeepOwn();
            List<StationShape> shapes = Standing(true);
            World.GetOrCreateSystemManaged<PoleSystem>().SetStations(shapes);
            try { foreach (Entity e in (m_EndNodes ??= new EndNodes(World)).Update(shapes)) m_BothWays.Refresh(e); }
            catch (Exception e) { Mod.Log.Error(e, "Could not look at the nodes at the ends of the stations"); }
            var tracks = new Dictionary<Entity, TrackEnd>();
            var wide = new Dictionary<Entity, WideTrack>();
            m_BothWays.Update(shapes, tracks, wide, out int added, out int removed);
            if (added + removed > 0) m_Turns.Clear();
            m_Again = m_BothWays.Again;
            Narrow();
            List<Entity> changed = m_OnPillars.Update(shapes, out int up, out int back);
            foreach (Entity e in changed) m_BothWays.Refresh(e);
            if (up + back > 0) Mod.Log.Info($"{up} tracks in elevated stations put on pillars instead of walls, {back} set back");
            World.GetOrCreateSystemManaged<RailLaneSystem>().SetTracks(tracks, wide);
            StraightenJoints();
            m_CheckEnds = 120;
            int renewed = m_BothWays.Renew(tracks.Keys);
            if (renewed > 0) Mod.Log.Info($"{renewed} tracks in stations are made anew without footpaths along the rails");
            if (added + removed > 0) Mod.Log.Info($"{shapes.Count} working stations: {added} tracks made usable both ways, {removed} set back; {tracks.Count} along platforms, {tracks.Values.Count(t => t.Stops && !t.Turning)} without crossovers at their ends, {tracks.Values.Count(t => Site.IsBent(t.Free.x) || Site.IsBent(t.Free.y))} with platforms along a joint");
        }

        protected override void OnUpdate()
        {
            if (m_Failed) return;
            if (m_Stations == null)
            {
                if (Library.Ready) TryCreate();
                return;
            }
            if (!m_Parapet) MakeParapet(false);
            if (m_InCity) { KeepInPlace(); WatchOwn(); KeepBare(); }
            Kinds.Update();
            (m_Joints ??= World.GetOrCreateSystemManaged<JointShapeSystem>()).Settle();
            (m_StationTool ??= World.GetOrCreateSystemManaged<StationToolSystem>()).Watch();
            try { m_Upgrades.Guard(); }
            catch (Exception e) { if (!m_GuardFailed) Mod.Log.Error(e, "Could not look at the upgrades of stations"); m_GuardFailed = true; }
            if (++m_CheckWarnings >= 4)
            {
                m_CheckWarnings = 0;
                try { m_InnerWays?.Clear(PedestrianWarning(), m_Upgrades.All()); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at the warnings of the stations"); m_InnerWays = null; }
            }
            try { m_Lamps.Update(); }
            catch (Exception e) { if (!m_LampsFailed) Mod.Log.Error(e, "Could not dim the lights by day"); m_LampsFailed = true; }
            if (!m_Reported && ++m_Frames >= 5) Report();
            if (m_InCity && !m_OutlinesFailed)
            {
                try { Footprints.Update(this, m_Prefabs); m_Room.Renew(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not work out the outlines of the stations"); m_OutlinesFailed = true; }
            }
            if (m_CheckMoved > 0 && !(Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed)) /* it may go on */ && --m_CheckMoved == 0)
            {
                try { AfterMoves(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at the stations that were moved"); }
            }
            if (m_CheckEnds > 0 && --m_CheckEnds == 0) { LookAtFloors(); LookAtEnds(); LookAtStops(); }
            if (m_CheckTracks > 0 && --m_CheckTracks == 0)
            {
                bool once = m_Once; m_Once = m_Again = false;
                try { CheckTracks(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at the tracks under the stations"); }
                m_CheckRest = true;
                if (m_Again && !once) { TracksChanged(); m_Once = true; }
            }
            if (m_InCity && !Busy)
            {
                try { Kinds.PutUpBeams(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not put up beams over the tracks laid as one"); }
            }
            if (m_CheckRest && !Busy)
            {
                m_CheckRest = false;
                try { Complete(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not complete the stations of older versions"); }
                try { Register(); RenewPosts(); RenewGrounds(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at what goes with the stations"); }
                try { ReturnStops(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look for the stops of the stations"); }
                try { Plant(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look for the trees of the stations"); }
            }
            if (m_CheckStops > 0 && --m_CheckStops == 0)
            {
                try { LookAtReturned(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look for the stops of the stations"); }
            }
            if (m_CheckAnnexes > 0 && --m_CheckAnnexes == 0)
            {
                try { LookAtAnnexes(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at what was added to stations"); }
            }
            if (m_CheckTowers > 0 && --m_CheckTowers == 0)
            {
                try { DropTowers(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look for buildings without their station"); }
            }
            if (m_CheckShops > 0 && --m_CheckShops == 0)
            {
                try { LookAtShops(); }
                catch (Exception e) { m_CheckShops = 0; Mod.Log.Error(e, "Could not look at the stores beside stations"); }
            }
            List<(Entity Station, float2 Out, float2 At)> loose = World.GetOrCreateSystemManaged<EntranceSystem>().Loose;
            if (loose.Count > 0)
            {
                try
                {
                    foreach (var (station, outer, inner) in loose)
                        if (EntityManager.Exists(station) && !EntityManager.HasComponent<Deleted>(station) && m_Exits.JoinFurther(station, outer, inner)) { m_CheckExits = 10; Mod.Log.Info($"The path of the entrance at {outer} of station {station.Index} is joined to the street before it"); }
                }
                catch (Exception e) { Mod.Log.Error(e, "Could not join the path of an entrance to a street"); }
                loose.Clear();
            }
            if (m_CheckExits > 0 && --m_CheckExits == 0) Mod.Log.Info(m_Exits.Result());
            if (m_HiddenPaths.Draw(m_ToolSystem.activeTool is NetToolSystem net && net.prefab is PathwayPrefab)) m_CheckPaths = 1;
            if (m_CheckPaths > 0 && --m_CheckPaths == 0)
            {
                try { CheckPaths(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at the paths of the stations"); }
            }
            if (m_CheckDrives > 0 && --m_CheckDrives == 0)
            {
                try { CheckDrives(); }
                catch (Exception e) { Mod.Log.Error(e, "Could not look at the lanes for buses and taxis"); }
            }
            if (++m_SignFrames >= 20)
            {
                m_SignFrames = 0;
                try { UpdateSigns(); }
                catch (Exception e) { if (!m_SignsFailed) Mod.Log.Error(e, "Could not look at the station names"); m_SignsFailed = true; }
            }
            for (int i = m_Orders.Count - 1; i >= 0; i--)
            {
                bool done;
                try { done = Advance(m_Orders[i]); }
                catch (Exception e) { Mod.Log.Error(e, "Could not make " + m_Orders[i].Shape.Name); m_Tool.Say(true); done = true; }
                if (done) m_Orders.RemoveAt(i);
            }
        }

        private void UpdateSigns()
        {
            var placed = new List<KeyValuePair<string, string>>();
            if (m_Shapes.Count > 0 && !m_Buildings.IsEmptyIgnoreFilter)
            {
                var ours = new Dictionary<Entity, string>();
                foreach (StaticObjectPrefab p in m_Shapes.Values) ours[m_Prefabs.GetEntity(p)] = p.name;
                using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
                foreach (Entity e in stations)
                    if (ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out string shape))
                        placed.Add(new KeyValuePair<string, string>(shape, m_Names.TryGetCustomName(e, out string name) ? name : null));
            }
            Signs.Update(placed);
        }

        // ------------------------------------------------------------ stations along tracks

        public void Make(StationShape shape)
        {
            if (!Usable) { m_Tool.Say(true); return; }
            var order = new Order { Shape = shape };
            if (m_Shapes.TryGetValue(shape.Name, out order.Prefab)) order.Stage = Stage.Registered;
            else order.Work = Library.Build(shape);
            m_Orders.Add(order);
        }

        /// <summary>One step per frame at most: build beside the game, register, wait until the game has set the prefab up, place, look at the result.</summary>
        private bool Advance(Order o)
        {
            switch (o.Stage)
            {
                case Stage.Building:
                    if (!o.Work.IsCompleted) return false;
                    Library.Built built = o.Work.Result;
                    o.Prefab = Library.AddShape(m_Prefabs, o.Shape, built);
                    if (!Registered(o.Prefab)) throw new Exception("the game did not take the station in");
                    World.GetOrCreateSystemManaged<StationRecords>().Made(o.Shape);     // the save takes it from there
                    m_Shapes[o.Shape.Name] = o.Prefab;
                    Mod.NameStations(new[] { o.Prefab });
                    o.Stage = Stage.Registered;
                    return false;

                case Stage.Registered:
                    if (!Settle(o.Prefab) || Library.Of(o.Prefab)?.Shop is BuildingPrefab shop && !ShopReady(shop) || Library.Of(o.Prefab) is Library.Info lodging && (lodging.Lodgers().Any(l => !ShopReady(l.Prefab)) || !SettlePosts(o.Prefab, lodging) || !SettleGrounds(o.Prefab, lodging) || !SettleWays(lodging)))
                    {
                        if (++o.Frames < 60) return false;
                        throw new Exception("the game did not set the prefab up");
                    }
                    Place(o);
                    o.Stage = Stage.Placed;
                    o.Frames = 0;
                    return false;

                case Stage.Placed:
                    if (++o.Frames < 3) return false;
                    bool made = Look(o);
                    try { if (made) { SeePosts(o); SeeGrounds(o); } }
                    catch (Exception e) { Mod.Log.Error(e, "Could not look at the columns of " + o.Shape.Name); }
                    if (made) Hold(o);
                    try { if (made) PlaceWays(o); }
                    catch (Exception e) { Mod.Log.Error(e, "Could not add the covered ways of " + o.Shape.Name); }
                    m_Tool.Say(!made, o.Shape.Works);
                    o.Stage = Stage.Settling;
                    return !made || !o.Shape.Works;

                default:    // the game connects stops and ways one after the other
                    if (++o.Frames < 60) return false;
                    if (Settings.Joined && EntityManager.Exists(o.Placed)) JoinSoon(o.Placed, false);
                    try { Hold(o); LookInside(o); SeeWays(o); }
                    catch (Exception e) { Mod.Log.Error(e, "Could not look at " + o.Shape.Name); }
                    return true;
            }
        }

        /// <summary>
        /// The game treats free-standing objects as something that gives way: hidden where a track crosses them, and moved
        /// up and down with the ground. A station stands on a track and keeps its height, so both marks are taken off. It
        /// collides only from 7 m up (the "legs" below are ignored), so the track under it can still be changed.
        /// </summary>
        private bool Settle(StaticObjectPrefab prefab)
        {
            Entity e = m_Prefabs.GetEntity(prefab);
            if (!EntityManager.HasComponent<ObjectGeometryData>(e)) return false;
            ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e);
            if (g.m_Size.z <= 0f) return false;
            g.m_Flags &= ~(GeometryFlags.Overridable | GeometryFlags.Brushable);
            g.m_Flags |= GeometryFlags.Standing | GeometryFlags.IgnoreLegCollision;
            g.m_LegSize = new float3(1f, Clear, 1f);
            g.m_LegOffset = default;
            Library.Info info = Library.Of(prefab);
            if (info != null && info.Shape.Works) SettleBuilding(e, info, ref g);
            EntityManager.SetComponentData(e, g);
            if (info != null && info.Shape.Works) m_Upgrades.Join((BuildingPrefab)prefab, info);
            if (info != null) foreach (var (own, bounds, below) in info.Lodgers()) SettleTower(own, bounds, below);
            if (info != null) { SettlePosts(prefab, info); SettleGrounds(prefab, info); SettleWays(info); }
            return true;
        }

        /// <summary>
        /// The game cuts a building down to its lot (here the square to the street) and levels the ground under the whole
        /// model. The size has to be the model's, or the station vanishes when the square is out of sight; the ground is
        /// levelled on the square only. Below 7 m the station collides with other things only there.
        /// </summary>
        private void SettleBuilding(Entity e, Library.Info info, ref ObjectGeometryData g)
        {
            var half = (info.Shape.Head == null ? new float2(Walkways.LotWidth, Walkways.LotDepth) : new float2(ModernStation.HeadWidth(info.Shape.Plan, info.Shape.Dress?.Classic), ModernStation.HeadCells(info.Shape.Dress?.Classic))) * 4f;
            Mall mall = info.Shape.Mall;
            if (mall != null) half = new float2(half.x + mall.Cells * 4f, mall.Deep * 4f);
            g.m_Bounds = info.Bounds;
            g.m_Bounds.min.y = math.min(g.m_Bounds.min.y, 0f);
            g.m_Size = math.max(ObjectUtils.GetSize(g.m_Bounds), new float3(1f, 5f, 1f));
            StationShape shape = info.Shape;
            g.m_LegSize = new float3(half.x * 2f - 0.4f, shape.Over != null ? Clear - shape.Over.Street : shape.Elevated ? Clear - shape.Floor : Clear, half.y * 2f - 0.4f);
            g.m_Flags &= ~GeometryFlags.IgnoreLegCollision;
            if (ZoneRoomSystem.Failed) g.m_Flags |= GeometryFlags.OccupyZone; else g.m_Flags &= ~GeometryFlags.OccupyZone;      // see there
            BuildingTerraformData t = EntityManager.GetComponentData<BuildingTerraformData>(e);
            t.m_FlatX0 = -(half.x - 0.2f);
            t.m_FlatX1 = half.x - 0.2f;
            t.m_FlatZ0 = -(half.y - 0.2f);
            t.m_FlatZ1 = half.y - 0.2f;
            t.m_Smooth = new float4(-half, half);
            if (shape.Elevated && shape.Over == null)     // over a road only the lot beside it is levelled
            {
                // the hall lies behind the square, which looks away from the track, and is a little longer than it
                float side = Viaduct.HallZ + 0.4f, far = -(shape.Plan.SquareX + Viaduct.HallX(shape.Plan) + 0.4f);
                t.m_FlatX0 = -side;
                t.m_FlatX1 = side;
                t.m_FlatZ0 = far;
                t.m_Smooth = new float4(-side - 0.2f, far - 0.2f, side + 0.2f, half.y);
                if (mall != null || shape.Toward != 0 /* the hall lies lengthwise behind the square */) SettleStore(shape, half, ref t);
                else if (shape.Spec.Flank != null) SettleFlank(shape, half, ref t);
                else if (shape.Extra > 0f) SettleLong(shape, half, ref t);
            }
            if (shape.Spec.Grand is GrandHall grand) SettleGrand(shape, grand, half, ref t);
            else if (shape.Cut != null) SettleCut(shape, half, ref t);
            if (shape.Over != null && shape.Over.OnWalk(shape.Front))
            {
                // The lot lies on the road: nothing is levelled there, and nothing below 7 m over the tracks collides, so that the road can still be changed.
                // The legs are ignored then; their size says which cells of zones are taken (ZoneRoom): none beside the road.
                g.m_Flags |= GeometryFlags.IgnoreLegCollision;
                g.m_LegSize.x = g.m_LegSize.z = 1f;
                t.m_DontRaise = t.m_DontLower = true;
            }
            EntityManager.SetComponentData(e, t);
        }

        /// <summary>A classic hall over the tracks has rooms at the street on both sides: the ground is levelled under all of it.</summary>
        private static void SettleGrand(StationShape shape, GrandHall hall, float2 half, ref BuildingTerraformData t)
        {
            var ways = new Walkways(shape);
            System.Numerics.Matrix4x4 frame = GrandHall.Frame(shape.Bent);
            float2 low = float.MaxValue, high = float.MinValue;
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    float reach = !hall.Dug ? hall.FaceX : x == shape.Front ? hall.FaceX + GrandHall.Run(hall.Rise(x)) + 0.6f /* with the steps before its front */ : hall.Face(x) + 0.3f;      // those at the back go down to the ground that is there
                    System.Numerics.Vector3 p = ways.ToBuilding(System.Numerics.Vector3.Transform(new System.Numerics.Vector3(x * reach, 0f, z * hall.FaceZ), frame));
                    low = math.min(low, new float2(p.X, p.Z)); high = math.max(high, new float2(p.X, p.Z));
                }
            Level(low, high, half, ref t);
        }

        /// <summary>
        /// Beside a cutting the hall's front stands on the ground as the square does: it is levelled from behind the wall to the square, all
        /// the way from the hall to the foot of the stairs and the end of the square (Cut.Beside knows how far). What lies between the walls is cut out anyway.
        /// </summary>
        private static void SettleCut(StationShape shape, float2 half, ref BuildingTerraformData t)
        {
            var ways = new Walkways(shape);
            Alignment line = shape.Bent;
            float x0 = Cut.Wall(shape.Plan, shape.Front) + Cut.Thick + 0.15f, x1 = shape.Plan.HallX + (shape.Spec.FrontDoor(shape.Front) ? 4.5f /* people walk there */ : 0.4f), z0 = -(shape.Spec.HallEnd + 2f), z1 = Walkways.SquareZ1(false, shape.Extra);
            float2 low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i <= 12; i++)
                foreach (float x in new[] { x0, x1 })
                {
                    System.Numerics.Vector3 p = ways.ToBuilding(line.Map(new System.Numerics.Vector3(shape.Front * x, 0f, math.lerp(z0, z1, i / 12f))));
                    low = math.min(low, new float2(p.X, p.Z)); high = math.max(high, new float2(p.X, p.Z));
                }
            Level(low, high, half, ref t);
        }

        /// <summary>
        /// A longer hall bends with the track, and it reaches farther along the street than the square: the ground is levelled where
        /// the hall is, and from there on narrower towards the front, so that the street beside the square keeps its height.
        /// </summary>
        private static void SettleLong(StationShape shape, float2 half, ref BuildingTerraformData t)
        {
            var ways = new Walkways(shape);
            Alignment line = shape.Bent;
            float x = Viaduct.HallX(shape.Plan), z = Viaduct.End(shape.Extra), left = 0f, right = 0f, back = 0f, front = float.MinValue;
            for (int i = 0; i <= 12; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    System.Numerics.Vector3 p = ways.ToBuilding(line.Map(new System.Numerics.Vector3(side * x, 0f, z * (i / 6f - 1f))));
                    left = math.min(left, p.X); right = math.max(right, p.X); back = math.min(back, p.Z); if (side == shape.Front) front = math.max(front, p.Z);
                }
            const float more = 0.4f;
            left -= more; right += more; back -= more;
            front = math.min(front + more, half.y - 0.2f);
            // corners: where the front side and the sides begin to be cut off
            t.m_FlatX0 = new float3(left, left, -(half.x - 0.2f));
            t.m_FlatX1 = new float3(right, right, half.x - 0.2f);
            t.m_FlatZ0 = back;
            t.m_FlatZ1 = new float3(front, half.y - 0.2f, front);
            t.m_Smooth = new float4(left - 0.2f, back - 0.2f, right + 0.2f, half.y);
        }

        /// <summary>
        /// With a store beside the square: its lot, and the hall behind one end of it. Between them the corner is cut off (the game knows
        /// only one outline with four corners cut), so a part under the platforms is levelled as well.
        /// </summary>
        private static void SettleStore(StationShape shape, float2 half, ref BuildingTerraformData t)
        {
            var ways = new Walkways(shape);
            Alignment line = shape.Bent;
            float x = Viaduct.HallX(shape.Plan), z = Viaduct.End(shape.Extra);
            float2 low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i <= 12; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    System.Numerics.Vector3 p = ways.ToBuilding(line.Map(new System.Numerics.Vector3(side * x, 0f, z * (i / 6f - 1f))));
                    low = math.min(low, new float2(p.X, p.Z)); high = math.max(high, new float2(p.X, p.Z));
                }
            Level(low - 0.4f, high + 0.4f, half, ref t);
        }

        /// <summary>A classic hall stands between the lot and the hall under the tracks, and is far longer than both: its corners towards them are cut off.</summary>
        private static void SettleFlank(StationShape shape, float2 half, ref BuildingTerraformData t)
        {
            var ways = new Walkways(shape);
            Alignment line = shape.Bent;
            Flank q = shape.Spec.Flank;
            if (q.Form.Turn != 0) { SettleQuarter(shape, q, half, ref t); return; }
            float x = Viaduct.HallX(shape.Plan), z = Viaduct.End(shape.Extra);
            float2 low = float.MaxValue, high = float.MinValue;
            void Add(System.Numerics.Vector3 p) { low = math.min(low, new float2(p.X, p.Z)); high = math.max(high, new float2(p.X, p.Z)); }
            for (int i = 0; i <= 12; i++) foreach (int side in new[] { -1, 1 }) Add(ways.ToBuilding(line.Map(new System.Numerics.Vector3(side * x, 0f, z * (i / 6f - 1f)))));
            float left = low.x - 0.4f, right = high.x + 0.4f;
            low = float.MaxValue; high = float.MinValue;
            System.Numerics.Vector3 o = ways.ToBuilding(line.Map(new System.Numerics.Vector3(q.Side * q.Wall, 0f, 0f))), d = ways.ToBuilding(line.Map(new System.Numerics.Vector3(q.Side * (q.Wall + 1f), 0f, 0f))) - o;
            d.Y = 0f;
            d = System.Numerics.Vector3.Normalize(d);
            var along = new System.Numerics.Vector3(-d.Z, 0f, d.X);
            foreach (int g in new[] { -1, 1 }) foreach (float y in new[] { 0f, q.Form.Deep }) Add(o + d * y + along * (g * (q.Form.Half + 0.4f)));
            float2 lot = half - 0.2f, wide = new float2(math.min(low.x, left), math.max(high.x, right));
            float hall = low.y, front = math.min(high.y, lot.y), back = float.MaxValue;
            for (int i = 0; i <= 12; i++) back = math.min(back, ways.ToBuilding(line.Map(new System.Numerics.Vector3(-q.Side * x, 0f, z * (i / 6f - 1f)))).Z);
            back = math.min(back - 0.4f, hall);
            t.m_FlatX0 = new float3(left, wide.x, -lot.x);
            t.m_FlatX1 = new float3(right, wide.y, lot.x);
            t.m_FlatZ0 = new float3(hall, back, hall);
            t.m_FlatZ1 = new float3(front, lot.y, front);
            t.m_Smooth = new float4(wide.x - 0.2f, back - 0.2f, wide.y + 0.2f, half.y);
        }

        /// <summary>
        /// One that is turned: behind the lot is the hall, and the one under the tracks beside it, at the end with the gates. The outline has no corner that goes in, so the
        /// ground under the tracks is levelled from about the hall's front on, but no farther out than the lot (QuarterGround; the tool looks at all of it before).
        /// </summary>
        private static void SettleQuarter(StationShape shape, Flank q, float2 half, ref BuildingTerraformData t)
        {
            var ways = new Walkways(shape);
            Alignment line = shape.Bent;
            TurnedPlace place = ModernStation.Turned(shape.Spec, q.Side, line);
            float2 In(System.Numerics.Vector3 v) { System.Numerics.Vector3 p = ways.ToBuilding(v); return new float2(p.X, p.Z); }
            QuarterGround ground = QuarterGround.Of(q.Form, half, (x, z) => In(place.At(x, z)), (x, z) => In(line.Map(new System.Numerics.Vector3(x, 0f, z))), Viaduct.HallX(shape.Plan), Viaduct.End(shape.Extra));
            t.m_FlatX0 = ground.X0; t.m_FlatX1 = ground.X1; t.m_FlatZ0 = ground.Z0; t.m_FlatZ1 = ground.Z1;
            t.m_Smooth = new float4(math.cmin(ground.X0) - 0.2f, math.cmin(ground.Z0) - 0.2f, math.cmax(ground.X1) + 0.2f, half.y);
        }

        /// <summary>The lot and, behind it, what lies between two corners.</summary>
        private static void Level(float2 low, float2 high, float2 half, ref BuildingTerraformData t)
        {
            float2 lot = half - 0.2f;
            float back = math.min(low.y, -lot.y), front = math.min(high.y, lot.y);
            bool left = low.x < -lot.x, right = high.x > lot.x;       // the hall reaches farther along the street than the lot
            t.m_FlatX0 = left ? new float3(low.x, low.x, -lot.x) : new float3(low.x, -lot.x, -lot.x);
            t.m_FlatX1 = right ? new float3(high.x, high.x, lot.x) : new float3(high.x, lot.x, lot.x);
            t.m_FlatZ0 = new float3(left ? back : -lot.y, back, right ? back : -lot.y);
            t.m_FlatZ1 = new float3(left ? front : lot.y, lot.y, right ? front : lot.y);
            t.m_Smooth = new float4(math.min(low.x, -lot.x) - 0.2f, back - 0.2f, math.max(high.x, lot.x) + 0.2f, half.y);
        }

        private void Place(Order o)
        {
            Alignment line = o.Shape.Line;
            Walkways ways = o.Shape.Works ? new Walkways(o.Shape) : null;
            float3 at = Working.F(ways?.Origin ?? line.Origin);
            quaternion turn = quaternion.RotateY(ways?.Heading ?? line.Heading);
            var buffer = new EntityCommandBuffer(Allocator.Temp);
            Entity e = buffer.CreateEntity();
            buffer.AddComponent(e, new CreationDefinition { m_Prefab = m_Prefabs.GetEntity(o.Prefab), m_Flags = CreationFlags.Permanent, m_RandomSeed = 1 });
            buffer.AddComponent(e, new ObjectDefinition { m_ParentMesh = -1, m_Position = at, m_LocalPosition = at, m_Rotation = turn, m_LocalRotation = turn, m_Scale = 1f, m_Intensity = 1f, m_Probability = 100, m_PrefabSubIndex = -1 });
            buffer.AddComponent(e, default(Updated));
            buffer.AddComponent(e, default(Deleted));   // the order itself is gone at the end of the frame, as the game's own
            if (ways != null) PlaceParts(buffer, o, ways, new OwnerDefinition { m_Prefab = m_Prefabs.GetEntity(o.Prefab), m_Position = at, m_Rotation = turn });
            if (Library.Of(o.Prefab)?.Shop is BuildingPrefab shop) PlaceShop(buffer, o.Shape, shop, at, turn);
            if (Library.Of(o.Prefab) is Library.Info lodging)
            {
                int seed = 3;
                foreach (var (own, _, _) in lodging.Lodgers()) PlaceTower(buffer, own, at, turn, seed++);
            }
            buffer.Playback(EntityManager);
            buffer.Dispose();
        }

        /// <summary>The game's tools order a building's areas and paths together with it, each as an order of its own that names the building.</summary>
        private void PlaceParts(EntityCommandBuffer buffer, Order o, Walkways ways, OwnerDefinition owner)
        {
            int seed = 1;
            Entity Part(PrefabBase prefab)
            {
                Entity e = buffer.CreateEntity();
                buffer.AddComponent(e, new CreationDefinition { m_Prefab = m_Prefabs.GetEntity(prefab), m_Flags = CreationFlags.Permanent, m_RandomSeed = ++seed });
                buffer.AddComponent(e, owner);
                buffer.AddComponent(e, default(Updated));
                buffer.AddComponent(e, default(Deleted));
                return e;
            }
            foreach (Working.Part a in Working.Areas(ways))
            {
                DynamicBuffer<Game.Areas.Node> nodes = buffer.AddBuffer<Game.Areas.Node>(Part(a.Prefab));
                for (int i = 0; i <= a.Nodes.Length; i++)   // the first corner once more closes the area
                {
                    float3 p = a.Nodes[i % a.Nodes.Length];
                    nodes.Add(new Game.Areas.Node(ObjectUtils.LocalToWorld(owner.m_Position, owner.m_Rotation, p), a.OnGround ? float.MinValue : p.y));
                }
            }
            TerrainHeightData heights = m_Terrain.GetHeightData();
            void Course(NetPrefab prefab, Bezier4x3 c, bool hold = false, float3? from = null, float3? to = null)
            {
                var course = new NetCourse { m_Curve = c, m_Length = MathUtils.Length(c), m_FixedIndex = -1 };
                course.m_StartPosition = new CoursePos { m_Position = from ?? c.a, m_Rotation = NetUtils.GetNodeRotation(MathUtils.StartTangent(c), owner.m_Rotation), m_CourseDelta = 0f, m_ParentMesh = hold ? 0 : -1, m_Flags = CoursePosFlags.IsFirst | CoursePosFlags.DisableMerge };
                course.m_EndPosition = new CoursePos { m_Position = to ?? c.d, m_Rotation = NetUtils.GetNodeRotation(MathUtils.EndTangent(c), owner.m_Rotation), m_CourseDelta = 1f, m_ParentMesh = hold ? 0 : -1, m_Flags = CoursePosFlags.IsLast | CoursePosFlags.DisableMerge };
                buffer.AddComponent(Part(prefab), course);
            }
            float lot = ways.LotD * 4f + 0.01f;     // what lies farther out than its front is on the ground as it is
            o.Held = new List<OwnGround.Ends>();
            for (int i = 0; i < ways.Paths.Count; i++)
            {
                bool hold = false;
                Bezier4x3 c = ObjectUtils.LocalToWorld(owner.m_Position, owner.m_Rotation, Working.Curve(ways.Paths[i]));
                if (o.Shape.Over != null && o.Shape.Over.OnWalk(i == 0 ? o.Shape.Front : -o.Shape.Front))
                {
                    // on the pavement of the road: it keeps the height of that, and it is never seen (nor in the way when the road is changed)
                    o.Held.Add(new OwnGround.Ends { A = c.a, D = c.d });
                    Course(Working.Unseen ?? Working.Path, c, true);
                    continue;
                }
                if (i > 0 && heights.isCreated)     // only the front square is levelled
                {
                    float a = TerrainUtils.SampleHeight(ref heights, c.a), d = TerrainUtils.SampleHeight(ref heights, c.d);
                    if (i >= (o.Shape.Back ? 2 : 1)) { if (ways.Paths[i].Level) a = c.a.y; }      // of a further hall
                    else if (o.Shape.Elevated) a = owner.m_Position.y;     // the hall's floor is level
                    c.a.y = a; c.b.y = math.lerp(a, d, 1f / 3f); c.c.y = math.lerp(a, d, 2f / 3f); c.d.y = d;
                    // else the game takes them to the height of the lot; behind a hall on the levelled lot that is right
                    hold = i >= (o.Shape.Back ? 2 : 1) || !o.Shape.Elevated;
                    if (hold) o.Held.Add(new OwnGround.Ends { A = c.a, D = c.d });
                }
                else if (i == 0 && heights.isCreated && o.Shape.Mall != null && ways.Paths[0].D.Z > lot)
                {
                    float d = TerrainUtils.SampleHeight(ref heights, c.d);
                    c.b.y = math.lerp(c.a.y, d, 1f / 3f); c.c.y = math.lerp(c.a.y, d, 2f / 3f); c.d.y = d;
                }
                Course(Working.Path, c, hold);
            }
            // lanes that meet do so in exactly the same place: by that the game knows that they are joined
            if (Working.Wheels)
            {
                // Beside a bay the middle of a piece is not that of the lane that goes on, so ends that belong together may lie 1.5 m apart. Then
                // the node lies between them, as the game's own tool has it (ObjectToolBaseSystem.CreateSubNet), and each piece keeps its curve.
                var nodes = new Dictionary<int, (float3 Sum, int Count)>();
                foreach (Walkways.Way p in ways.Drives)
                {
                    Working.Lane(p, out Bezier4x3 c);
                    foreach (var (n, q) in new[] { (p.From, c.a), (p.To, c.d) }) { nodes.TryGetValue(n, out var before); nodes[n] = (before.Sum + q, before.Count + 1); }
                }
                foreach (Walkways.Way p in ways.Drives)
                {
                    NetPrefab prefab = Working.Lane(p, out Bezier4x3 own);
                    float3? Node(int n, float3 q) { var (sum, count) = nodes[n]; float3 mean = sum / count; return math.distance(mean, q) < 0.01f ? (float3?)null : ObjectUtils.LocalToWorld(owner.m_Position, owner.m_Rotation, mean); }
                    Bezier4x3 c = ObjectUtils.LocalToWorld(owner.m_Position, owner.m_Rotation, own);
                    if (heights.isCreated && p.A.Z > lot) { float a = TerrainUtils.SampleHeight(ref heights, c.a); c.b.y = math.lerp(a, c.d.y, 1f / 3f); c.c.y = math.lerp(a, c.d.y, 2f / 3f); c.a.y = a; }
                    if (heights.isCreated && p.D.Z > lot) { float d = TerrainUtils.SampleHeight(ref heights, c.d); c.b.y = math.lerp(c.a.y, d, 1f / 3f); c.c.y = math.lerp(c.a.y, d, 2f / 3f); c.d.y = d; }
                    Course(prefab, c, false, Node(p.From, own.a), Node(p.To, own.d));
                }
            }
        }

        /// <summary>The paths that lie away from the building's own lot stay on the ground there, see OwnGround. The game may need a moment to make them, so this is done twice.</summary>
        private void Hold(Order o)
        {
            if (o.Held == null || o.Held.Count == 0 || EntityManager.Exists(o.Placed) && Now(o.Placed, o.Shape).IsMoved) return;
            int put = m_OwnGround.Hold(o.Placed, o.Held, 0.05f, true, out int found, out float off);
            Mod.Log.Info($"{o.Shape.Name}: {found} of {o.Held.Count} paths keep their own height, {put} had to be put on the ground there ({off:0.00} m off, {m_OwnGround.Bridges} were bridges)");
        }

        /// <summary>Are the stops at tracks, can people get from the street to the platforms? The answers go to the log.</summary>
        private void LookInside(Order o)
        {
            Entity e = o.Placed;
            if (e == Entity.Null || !EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e)) return;
            Mod.Log.Info(o.Shape.Name + ":" + m_BothWays.Describe(o.Shape, m_OnPillars.Describe) + Inside(e));
            if (o.Shape.Cross != null) Mod.Log.Info(o.Shape.Name + ", the platforms below:" + m_BothWays.Describe(o.Shape.Cross.Lower, m_OnPillars.Describe));
        }

        /// <summary>The same for what was added to a station, once each; and whether the station knows of it.</summary>
        private void LookAtAnnexes()
        {
            Dictionary<Entity, string> ours = m_Upgrades.All();
            using NativeArray<Entity> buildings = m_Buildings.ToEntityArray(Allocator.Temp);
            foreach (Entity e in buildings)
            {
                if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out string name) || !m_Looked.Add(e)) continue;
                Entity station = EntityManager.HasComponent<Owner>(e) ? EntityManager.GetComponentData<Owner>(e).m_Owner : Entity.Null;
                bool installed = false;
                if (EntityManager.HasBuffer<Game.Buildings.InstalledUpgrade>(station))
                {
                    DynamicBuffer<Game.Buildings.InstalledUpgrade> u = EntityManager.GetBuffer<Game.Buildings.InstalledUpgrade>(station, true);
                    for (int i = 0; i < u.Length; i++) installed |= u[i].m_Upgrade == e;
                }
                Mod.Log.Info($"{name} {e.Index} at {EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position}, of {NameOf(station)} {station.Index}, installed {installed}:{Inside(e)}");
            }
        }

        private string Inside(Entity e)
        {
            string text = "";
            int stops = 0, doors = 0;
            if (EntityManager.HasBuffer<Game.Objects.SubObject>(e))
            {
                DynamicBuffer<Game.Objects.SubObject> objects = EntityManager.GetBuffer<Game.Objects.SubObject>(e, true);
                for (int i = 0; i < objects.Length; i++)
                {
                    Entity s = objects[i].m_SubObject;
                    if (EntityManager.HasComponent<Game.Routes.TakeoffLocation>(s))
                    {
                        doors++;
                        if (EntityManager.HasComponent<AccessLane>(s)) text += $"\n  door {s.Index} on {LaneText(EntityManager.GetComponentData<AccessLane>(s).m_Lane)}";
                    }
                    if (EntityManager.HasComponent<Game.Objects.SpawnLocation>(s))
                    {
                        Game.Objects.SpawnLocation l = EntityManager.GetComponentData<Game.Objects.SpawnLocation>(s);
                        if (l.m_GroupIndex != 0) text += $"\n  way under the ground {l.m_GroupIndex} at {EntityManager.GetComponentData<Game.Objects.Transform>(s).m_Position} on {LaneText(l.m_ConnectedLane1)}";
                    }
                    if (!EntityManager.HasComponent<Game.Routes.TransportStop>(s)) continue;
                    stops++;
                    text += $"\n  stop {s.Index} at {EntityManager.GetComponentData<Game.Objects.Transform>(s).m_Position}, train {EntityManager.HasComponent<Game.Routes.TrainStop>(s)}{(EntityManager.HasComponent<Game.Routes.SubwayStop>(s) ? ", for the underground" : "")}{(EntityManager.HasComponent<Game.Routes.BusStop>(s) ? ", for buses" : "")}{(EntityManager.HasComponent<Game.Routes.TaxiStand>(s) ? ", for taxis" : "")}, active {EntityManager.GetComponentData<Game.Routes.TransportStop>(s).m_Flags}";
                    if (EntityManager.HasComponent<RouteLane>(s)) text += $", track lane {LaneText(EntityManager.GetComponentData<RouteLane>(s).m_StartLane)}";
                    if (EntityManager.HasComponent<AccessLane>(s)) text += $", people arrive on {LaneText(EntityManager.GetComponentData<AccessLane>(s).m_Lane)}";
                }
            }
            int lanes = 0, joined = 0;
            if (EntityManager.HasBuffer<Game.Net.SubLane>(e))
            {
                DynamicBuffer<Game.Net.SubLane> l = EntityManager.GetBuffer<Game.Net.SubLane>(e, true);
                for (int i = 0; i < l.Length; i++) { lanes++; if (EntityManager.HasComponent<LaneConnection>(l[i].m_SubLane)) joined++; }
            }
            int areas = 0;
            if (EntityManager.HasBuffer<Game.Areas.SubArea>(e))
            {
                DynamicBuffer<Game.Areas.SubArea> a = EntityManager.GetBuffer<Game.Areas.SubArea>(e, true);
                areas = a.Length;
                for (int i = 0; i < a.Length; i++) text += $"\n  area {NameOf(a[i].m_Area)}: {(EntityManager.HasBuffer<Game.Areas.Triangle>(a[i].m_Area) ? EntityManager.GetBuffer<Game.Areas.Triangle>(a[i].m_Area, true).Length : 0)} triangles";
            }
            int nets = 0;
            if (EntityManager.HasBuffer<Game.Net.SubNet>(e))
            {
                DynamicBuffer<Game.Net.SubNet> n = EntityManager.GetBuffer<Game.Net.SubNet>(e, true);
                for (int i = 0; i < n.Length; i++)
                {
                    Entity net = n[i].m_SubNet;
                    if (EntityManager.HasComponent<Edge>(net)) nets++;
                    if (EntityManager.HasComponent<Game.Net.Node>(net)) text += $"\n  path node{(EntityManager.HasComponent<Game.Net.Marker>(net) ? " (not seen)" : "")} at {EntityManager.GetComponentData<Game.Net.Node>(net).m_Position}{(EntityManager.HasComponent<Game.Net.Elevation>(net) ? $", keeps its height ({EntityManager.GetComponentData<Game.Net.Elevation>(net).m_Elevation.x:0.##})" : "")}, joined to {Joined(net)}";
                }
            }
            text += $"\n  {stops} stops, {doors} doors, {lanes} lanes ({joined} lead into areas), {areas} areas, {nets} paths; road {NameOf(EntityManager.GetComponentData<Game.Buildings.Building>(e).m_RoadEdge)}";
            if (EntityManager.HasComponent<Game.Companies.WorkProvider>(e)) text += $", room for {EntityManager.GetComponentData<Game.Companies.WorkProvider>(e).m_MaxWorkers} workers";
            return text;
        }

        private string Joined(Entity node)
        {
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return "nothing";
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            var names = new List<string>();
            for (int i = 0; i < edges.Length; i++) names.Add(NameOf(edges[i].m_Edge));
            return string.Join(", ", names);
        }

        private string NameOf(Entity e)
        {
            if (e == Entity.Null || !EntityManager.HasComponent<PrefabRef>(e)) return "none";
            return m_Prefabs.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out PrefabBase p) ? p.name : "?";
        }

        private string LaneText(Entity lane) => lane == Entity.Null ? "none" : $"{lane.Index} ({NameOf(lane)}{(EntityManager.HasComponent<Owner>(lane) ? " of " + NameOf(EntityManager.GetComponentData<Owner>(lane).m_Owner) : "")})";

        /// <summary>What became of the order; everything unexpected goes to the log.</summary>
        private bool Look(Order o)
        {
            Entity prefab = m_Prefabs.GetEntity(o.Prefab);
            bool found = false;
            float nearest = float.MaxValue;
            float2 wanted = Library.Of(o.Prefab)?.Built.m_Position.xz ?? default;
            using NativeArray<Entity> objects = m_Objects.ToEntityArray(Allocator.Temp);
            foreach (Entity e in objects)
            {
                if (EntityManager.GetComponentData<PrefabRef>(e).m_Prefab != prefab) continue;
                Game.Objects.Transform t = EntityManager.GetComponentData<Game.Objects.Transform>(e);
                float off = math.distance(t.m_Position.xz, wanted);       // the same station may stand somewhere else as well, moved there
                if (off >= nearest) continue;
                nearest = off;
                found = true;
                o.Placed = e;
                Mod.Log.Info($"{o.Shape.Name}: placed as {e.Index} at {t.m_Position}, wanted {o.Shape.Line.Origin}, hidden by something else: {EntityManager.HasComponent<Overridden>(e)}, elevation {EntityManager.HasComponent<Game.Objects.Elevation>(e)}, lights {EntityManager.GetBuffer<EnabledEffect>(e, true).Length}");
            }
            if (!found) Mod.Log.Error(o.Shape.Name + ": the game did not make the station");
            return found;
        }

        // ------------------------------------------------------------ registration

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Orders.Clear();       // meant for the city that is being left
            m_InCity = m_CheckRest = false;
            // what went wrong in one city need not go wrong in the next
            m_OutlinesFailed = m_GuardFailed = m_LampsFailed = m_SignsFailed = false;
            m_InnerWays ??= new InnerWays(World, GetEntityQuery(InnerWays.Marked));
            Footprints.Forget();
            m_Room.Forget();
            m_Upgrades.Forget();
            m_InnerWays?.Forget();
            m_Planted.Clear();
            m_StopsSeen.Clear();
            m_StopsWanted.Clear();
            m_CheckStops = 0;
            m_StopsLost.Clear();
            m_Turns.Clear();
            m_TurnsFailed = false;
            m_Tenants.Clear();
            ForgetMoves();
            ForgetOwn();
            ForgetMoving();
            m_CheckShops = 0;
            m_Looked.Clear();
            m_BothWays.Forget();
            m_LaneWidths?.Forget();
            m_HiddenPaths.Forget();
            m_CheckPaths = 0;
            m_Drives.Forget();
            m_Roads.Forget();
            m_CheckDrives = m_DrivesHeld = m_CheckTracks = m_CheckTowers = m_CheckAnnexes = m_CheckExits = 0;
            m_Floors?.Forget(); m_FloorsFailed = m_Again = m_Once = false;
            World.GetOrCreateSystemManaged<PoleSystem>().Forget();
            World.GetOrCreateSystemManaged<RailLaneSystem>().SetTracks(null, null);
            m_Straightened = false;
            if (m_Failed) return;
            if (m_Stations != null) { MakeParapet(true); StopLooks.Keep(EntityManager, m_Prefabs, m_Sections); return; }
            Mod.Log.Info("A game is about to load and the stations are not there yet; making them now");
            try { Library.WaitReady(); }
            catch (Exception e) { Fail(e); return; }
            using NewPrefabs.Aside others = NewPrefabs.OthersAside(EntityManager);
            TryCreate(true);
            // This runs somewhere inside a frame, maybe after PrefabSystem's turn; set the new prefabs up right away.
            if (m_Stations != null)
            {
                NewPrefabs.SetUp(EntityManager, m_Prefabs);
                MakeParapet(true);
                StopLooks.Keep(EntityManager, m_Prefabs, m_Sections);
            }
            if (m_Stations == null && !m_Failed) Mod.Log.Warn("The game's own prefabs are not there yet; stations in this save will be missing");
        }

        /// <summary>
        /// Stations of the city that is about to be read, see StationRecords. Returns the names of those that are there now.
        /// </summary>
        public List<string> Bring(List<StationShape> shapes)
        {
            if (shapes.Count == 0) return new List<string>();
            if (!Usable) { Mod.Log.Error($"{shapes.Count} stations of this city cannot be made, as the mod does nothing in this session"); return new List<string>(); }
            List<string> away = Guests.Missing(shapes.SelectMany(Library.BuildingsOf));
            if (away.Count > 0) Mod.Log.Warn("Buildings that stations are made of are not there: " + string.Join(", ", away));
            using NewPrefabs.Aside others = NewPrefabs.OthersAside(EntityManager);
            List<StaticObjectPrefab> made = Library.AddShapes(m_Prefabs, shapes.Where(s => !m_Shapes.ContainsKey(s.Name)).ToList());
            foreach (StaticObjectPrefab p in made.Where(p => !Registered(p)).ToList()) { made.Remove(p); Mod.Log.Error(p.name + ": the game did not take it in"); }
            foreach (StaticObjectPrefab p in made) m_Shapes[p.name] = p;
            Mod.NameStations(made);
            if (made.Count > 0) NewPrefabs.SetUp(EntityManager, m_Prefabs);
            List<string> not = made.Where(p => !SettleSafely(p)).Select(p => p.name).ToList();     // before the buildings of the city are looked at
            if (not.Count > 0) Mod.Log.Error("The game did not set these stations up: " + string.Join(", ", not));
            return shapes.Select(s => s.Name).Where(m_Shapes.ContainsKey).ToList();
        }

        /// <summary>Has the game taken in the station and all that belongs to it? It refuses what lacks something, and only says so in its own log.</summary>
        private bool Registered(StaticObjectPrefab p)
        {
            Library.Info i = Library.Of(p);
            return m_Prefabs.TryGetEntity(p, out _) && (i == null || i.Lodgers().All(l => m_Prefabs.TryGetEntity(l.Prefab, out _)) && (i.Shop == null || m_Prefabs.TryGetEntity(i.Shop, out _)) && i.Posts.All(c => m_Prefabs.TryGetEntity(c.Prefab, out _)) && i.Grounds.All(g => m_Prefabs.TryGetEntity(g.Prefab, out _)) && i.Passages.All(w => m_Prefabs.TryGetEntity(w.Prefab, out _)));
        }

        private bool SettleSafely(StaticObjectPrefab p)
        {
            try { return Settle(p); }
            catch (Exception e) { Mod.Log.Error(e, "Could not set up " + p.name); return false; }
        }

        /// <summary>All stations of this session, of whatever city, with what the game calls their prefabs: the station (null when the game has lost it), the buildings that go with it, and its columns.</summary>
        public IEnumerable<(string Name, Entity Station, List<Entity> Parts, List<Entity> Columns)> Registered()
        {
            foreach (StaticObjectPrefab p in m_Shapes.Values)
            {
                Library.Info i = Library.Of(p);
                var parts = new List<Entity>(); var posts = new List<Entity>();
                foreach (var (own, _, _) in i.Lodgers()) if (m_Prefabs.TryGetEntity(own, out Entity e)) parts.Add(e);
                if (i.Shop != null && m_Prefabs.TryGetEntity(i.Shop, out Entity shop)) parts.Add(shop);
                foreach (Library.CoveredWay w in i.Passages) if (m_Prefabs.TryGetEntity(w.Prefab, out Entity way)) parts.Add(way);
                foreach (var c in i.Posts) if (m_Prefabs.TryGetEntity(c.Prefab, out Entity e) && !posts.Contains(e)) posts.Add(e);
                yield return (p.name, m_Prefabs.TryGetEntity(p, out Entity station) ? station : Entity.Null, parts, posts);
            }
        }

        public string TextOf(string name) => Library.Of(m_Shapes[name]).Shape.ToText();

        /// <summary>Stations placed with 0.1.3 or older were saved without a place for lights; the game does not add it by itself.</summary>
        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            Compatibility.Note();
            if (m_Stations == null || !mode.IsGameOrEditor()) return;
            m_InCity = true;
            foreach (StaticObjectPrefab s in m_Shapes.Values) SettleSafely(s);
            var ours = new HashSet<Entity>();
            foreach (StaticObjectPrefab s in m_Stations) ours.Add(m_Prefabs.GetEntity(s));
            int placed = 0;
            using (NativeArray<Entity> objects = m_Unlit.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in objects)
                {
                    if (!ours.Contains(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab)) continue;
                    EntityManager.AddBuffer<EnabledEffect>(e);
                    EntityManager.AddComponent<Updated>(e);
                    placed++;
                }
            }
            if (placed > 0) Mod.Log.Info($"{placed} stations of older versions got their lights");
            var along = new HashSet<Entity>();
            foreach (StaticObjectPrefab s in m_Shapes.Values) along.Add(m_Prefabs.GetEntity(s));
            int samples = 0, made = 0;
            using (NativeArray<Entity> objects = m_Objects.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in objects)
                {
                    Entity p = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                    if (ours.Contains(p)) samples++; else if (along.Contains(p)) made++;
                }
            }
            Mod.Log.Info($"This city has {samples} samples and {made} stations along tracks");
            m_Exits.Forget();
            m_CheckShops = 120;
            TracksChanged();
            NetsChanged();
        }

        private bool m_Parapet;

        /// <summary>The game's lists of track pieces are filled a little after its prefabs are there; the parapet is made then, and before a city needs it at the latest.</summary>
        private void MakeParapet(bool last)
        {
            if (m_Parapet || m_Stations == null) return;     // the place for its files is ready once the stations are
            try
            {
                using NewPrefabs.Aside others = last ? NewPrefabs.OthersAside(EntityManager) : null;
                m_Parapet = LowParapet.Make(EntityManager, m_Prefabs, m_Sections, last);
                if (m_Parapet && last) NewPrefabs.SetUp(EntityManager, m_Prefabs);
            }
            catch (Exception e)
            {
                m_Parapet = true;       // never again: stations matter more than a railing
                Mod.Log.Error(e, "Could not make the parapet without a railing");
            }
        }

        private void TryCreate(bool last = false)
        {
            if (!last && m_Waited > 600 && ++m_Waited % 60 != 0) return;       // it goes through everything the game has
            Guests.Prefabs = m_Prefabs;
            string missing = Working.Find(m_Prefabs);
            if (missing != null)
            {
                if (++m_Waited == 600) Mod.Log.Error("The game has no " + missing + "; the stations cannot be made");
                return;
            }
            if (Working.Lacking != null)
            {
                // The game takes in its prefabs over many frames. The parts only upgrades of its bus stations use come late, so wait for them:
                // at the latest until a city, or the main menu, is about to load.
                if (!last && ++m_Lacked < 3600) return;
                Mod.Log.Warn("For buses, taxis and the underground the game does not have: " + Working.Lacking);
            }
            else if (!last && m_Lacked > 0 && m_Lacked < 3600 && m_Lacked % 60 != 0) { m_Lacked++; return; }       // it goes through everything the game has
            else if (m_Lacked > 0) Mod.Log.Info($"All parts for buses, taxis and the underground are there after {m_Lacked} more frames");
            try
            {
                m_Stations = Library.Create(m_Prefabs);
            }
            catch (Exception e) { Fail(e); }
        }

        private void Fail(Exception e)
        {
            m_Failed = true;
            Mod.Log.Error(e, "Could not make the stations; the mod does nothing in this session");
        }

        /// <summary>What the game made of the prefabs: distances at which the detail levels change.</summary>
        private void Report()
        {
            m_Reported = true;
            var all = new List<StaticObjectPrefab>(m_Stations);
            all.AddRange(m_Shapes.Values);
            foreach (StaticObjectPrefab s in m_Shapes.Values) Settle(s);
            m_Upgrades.Report();
            foreach (StaticObjectPrefab s in all)
            {
                Entity e = m_Prefabs.GetEntity(s);
                string text = $"{s.name}: entity {e.Index}";
                if (EntityManager.HasComponent<ObjectGeometryData>(e))
                {
                    ObjectGeometryData g = EntityManager.GetComponentData<ObjectGeometryData>(e);
                    if (g.m_Size.z <= 0f) Mod.Log.Error(s.name + ": the game did not set this prefab up; it will not show in the menu");
                    text += $", size {g.m_Size}, flags {g.m_Flags}, min LOD {g.m_MinLod}, layers {g.m_Layers}";
                }
                if (EntityManager.HasBuffer<Effect>(e)) text += $", {EntityManager.GetBuffer<Effect>(e, true).Length} lights";
                Mod.Log.Info(text);
            }
        }
    }
}
