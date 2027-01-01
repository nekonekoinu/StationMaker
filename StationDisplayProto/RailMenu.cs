using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Colossal.UI.Binding;
using Game;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Routes;
using Game.SceneFlow;
using Game.Tools;
using Game.UI;
using Game.UI.InGame;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.InputSystem;
using InputManager = Game.Input.InputManager;

namespace StationDisplayProto
{
    /// <summary>
    /// The pages of the menu: making stations (our own tool), laying tracks and setting up lines. The last two hand the work to
    /// the game's own tools; its settings for them (height, curve, snapping) appear at the lower left as always, and the menu
    /// leaves that place free.
    /// </summary>
    public partial class RailMenu
    {
        public const int Stations = 0, Tracks = 1, Lines = 2;
        private string UsualTrack => m_Ways[2];

        /// <summary>The page of tracks shows those of the underground instead of the railway.</summary>
        public bool Metro { get; private set; }

        public void SetMetro(bool metro)
        {
            if (metro == Metro || !Open || Page != Tracks) return;
            int way = Way, count = CanAbreast ? Count : m_LastCount;
            float gap = CanAbreast ? Gap : m_LastGap;
            Metro = metro;
            m_Stale = true;
            m_LastTrack = Entity.Null;
            if (AsOne) { m_Wait = m_Tried = 0; return; }
            List<Item> all = FindTracks();
            Item t = all.Find(x => !x.Locked && way >= 0 && x.Prefab.name == m_Ways[way]) ?? all.Find(x => !x.Locked && x.Prefab.name == UsualTrack) ?? all.Find(x => !x.Locked);
            if (CanAbreast) m_Net.parallelCount = 0;       // the game keeps the number for each group of tracks
            if (t == null) { m_Tools.activeTool = m_Default; return; }      // nothing of this kind can be laid yet
            Take(t);
            Abreast(count, gap);
        }

        private readonly World m_World;
        private readonly StationToolSystem m_Station;
        private readonly ToolSystem m_Tools;
        private readonly DefaultToolSystem m_Default;
        private readonly NetToolSystem m_Net;
        private readonly SwitchToolSystem m_Switches;
        private readonly PrefabSystem m_Prefabs;
        private readonly NameSystem m_Names;
        private readonly GamePanelUISystem m_Panels;
        private readonly EntityQuery m_TrackPrefabs, m_LinePrefabs, m_AllLines;
        private readonly ValueBinding<Entity> m_GameAsset, m_GameMenu;      // what the game's own toolbar shows as chosen

        public bool Open { get; private set; }
        public int Page { get; private set; }

        public RailMenu(World world, StationToolSystem station)
        {
            m_World = world;
            m_Station = station;
            m_Tools = world.GetOrCreateSystemManaged<ToolSystem>();
            m_Default = world.GetOrCreateSystemManaged<DefaultToolSystem>();
            m_Net = world.GetOrCreateSystemManaged<NetToolSystem>();
            m_Switches = world.GetOrCreateSystemManaged<SwitchToolSystem>();
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
            m_Names = world.GetOrCreateSystemManaged<NameSystem>();
            m_Panels = world.GetOrCreateSystemManaged<GamePanelUISystem>();
            EntityManager e = world.EntityManager;
            m_TrackPrefabs = e.CreateEntityQuery(ComponentType.ReadOnly<TrackData>(), ComponentType.ReadOnly<UIObjectData>(), ComponentType.ReadOnly<PrefabData>());
            m_LinePrefabs = e.CreateEntityQuery(ComponentType.ReadOnly<TransportLineData>(), ComponentType.ReadOnly<PrefabData>());
            m_AllLines = e.CreateEntityQuery(ComponentType.ReadOnly<Route>(), ComponentType.ReadOnly<TransportLine>(), ComponentType.ReadOnly<RouteWaypoint>(), ComponentType.ReadOnly<RouteSegment>(), ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            ToolbarUISystem bar = world.GetOrCreateSystemManaged<ToolbarUISystem>();
            m_GameAsset = Field(bar, "m_SelectedAssetBinding");
            m_GameMenu = Field(bar, "m_SelectedAssetMenuBinding");
            if (m_GameAsset == null || m_GameMenu == null) Mod.Log.Warn("The game's toolbar has changed; its list of tracks will open and the menu close when a track is chosen");
        }

        private static ValueBinding<Entity> Field(object of, string name) => of.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(of) as ValueBinding<Entity>;

        // ------------------------------------------------------------ opening, closing, turning pages

        public void Toggle()
        {
            if (Open) Close(true); else Turn(Stations);
        }

        /// <summary>The key of a page: opens the menu there, turns to it, or closes the menu if it is open there.</summary>
        public void Show(int page)
        {
            if (Open && page == Page && !Crossing) { Close(true); return; }
            if (Crossing) Close(false);        // back from the crossovers to the tracks
            Turn(page);
        }

        /// <summary>The same for the crossovers.</summary>
        public void ShowCross()
        {
            if (Crossing) { Close(true); return; }
            Turn(Tracks);
            Cross();
        }

        /// <summary>Before the settings are the usual ones again: the tracks in hand were chosen by the old ones.</summary>
        public void BeforeReset() { if (Open && Page == Tracks) Close(true); m_LastCount = 1; m_LastGap = 8f; m_LastTrack = Entity.Null; }

        /// <summary>Before another city is loaded.</summary>
        public void Forget() { if (Open) Close(false); m_Stale = true; m_TrackList = m_KindList = m_LineList = ""; m_LastTrack = Entity.Null; m_LastCount = 1; m_LastGap = 8f; m_Tried = 0; }

        private void Close(bool layDown)
        {
            Leave();
            Open = false;
            if (layDown && m_Tools.activeTool != m_Default) m_Tools.activeTool = m_Default;
        }

        public void Turn(int page)
        {
            if (Open && page == Page) return;
            if (Open) Leave();
            Open = true;
            Page = page;
            m_Tools.selected = Entity.Null;
            if (page == Stations) { if (!m_Station.InUse) m_Station.Toggle(); return; }
            m_Stale = true;
            if (page == Tracks && AsOne) m_Wait = m_Tried = 0;       // the net is taken as soon as it is there
            else if (page == Tracks)
            {
                List<Item> all = FindTracks();
                Item first = all.Find(t => !t.Locked && t.Entity == m_LastTrack) ?? all.Find(t => !t.Locked && t.Prefab.name == UsualTrack) ?? all.Find(t => !t.Locked);
                if (first != null) { Take(first); if (m_LastTrack == first.Entity) Abreast(m_LastCount, m_LastGap); return; }
            }
            m_Tools.activeTool = m_Default;     // lines: the kind is chosen first
        }

        // ------------------------------------------------------------ the right button

        /// <summary>
        /// A right click takes back what was done last, and with nothing to take back it closes the menu. As of the frame before: by the time the menu is looked at, the tool has done its part of this click.
        /// </summary>
        public bool TakesBack { get; private set; }

        private static readonly Func<ToolBaseSystem, IProxyAction>[] s_Backs = { Getter("secondaryApplyAction"), Getter("cancelAction") };

        internal static Func<ToolBaseSystem, IProxyAction> Getter(string name)
        {
            try
            {
                MethodInfo get = typeof(ToolBaseSystem).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetGetMethod(true);
                return (Func<ToolBaseSystem, IProxyAction>)Delegate.CreateDelegate(typeof(Func<ToolBaseSystem, IProxyAction>), get);
            }
            catch (Exception e) { Mod.Log.Warn($"The game's tools have changed ({name}: {e.Message}); a right click does not close the menu while they are in use"); return null; }
        }

        /// <summary>Has the tool in hand something that a right click would undo: a track half drawn, a stop of a line under the cursor?</summary>
        private bool Undoes()
        {
            ToolBaseSystem tool = m_Tools.activeTool;
            if (tool == m_Station) return !m_Station.Idle;
            if (tool == m_Switches) return !m_Switches.Idle;
            if (tool == null || tool == m_Default) return m_Tools.selected != Entity.Null;       // what is selected is let go of
            // the game's tools want these buttons just as long as there is something
            foreach (Func<ToolBaseSystem, IProxyAction> of in s_Backs) if (of == null || of(tool).shouldBeEnabled) return true;
            return false;
        }

        /// <summary>A right click on the menu itself, which the tools do not get to know of.</summary>
        public void Back()
        {
            if (!Open) return;
            // (a line or a track half drawn is left alone; the game takes back its last point only over the map)
            if (!Undoes() || m_Tools.activeTool == m_Default) Close(true);
            else if (m_Station.InUse) m_Station.TakeBackLast();
            else if (m_Switches.InUse) m_Switches.TakeBackLast();
        }

        /// <summary>Once a frame: the menu goes when the player does something else with the game's own menus.</summary>
        public void Watch()
        {
            bool takes = TakesBack;
            TakesBack = Open && Undoes();
            if (Open && !takes && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && InputManager.instance.controlOverWorld) { Close(true); return; }
            if (m_Station.InUse) { if (Open && Page != Stations) Leave(); Open = true; Page = Stations; return; }
            if (m_Undo && !(Open && Page == Tracks) && IsTrainTrack(m_Net.prefab)) { m_Undo = false; m_Net.parallelCount = 0; }
            if (!Open) { m_Wait = -1; return; }
            if (Page == Stations) { Close(false); return; }
            HoldOne();
            ToolBaseSystem tool = m_Tools.activeTool;
            bool ours = tool == m_Default || tool is BulldozeToolSystem || Page == Tracks && tool == m_Switches || (Page == Tracks ? IsTrainTrack(tool.GetPrefab()) : tool.GetPrefab() is TransportLinePrefab);     // whichever tool it is: other mods have their own
            if (!ours || (m_GameMenu != null && m_GameMenu.value != Entity.Null)) Close(false);
        }

        /// <summary>Something of the game is shown where the menu is: the panel of what is selected, or a large one.</summary>
        public bool Aside => Open && Page != Stations && ((m_Tools.activeTool == m_Default && m_Tools.selected != Entity.Null) || m_Panels.activePanel != null);

        private bool IsTrainTrack(PrefabBase prefab) => prefab != null && m_Prefabs.TryGetComponentData(prefab, out TrackData d) && (d.m_TrackType & (TrackTypes.Train | TrackTypes.Subway)) != 0;

        // ------------------------------------------------------------ what there is to choose

        private class Item { public Entity Entity; public PrefabBase Prefab; public bool Locked, Cargo; public int Group, Priority; }

        private Entity m_LastTrack;
        private bool m_Stale = true;
        private int m_Frame;
        private string m_TrackList = "", m_KindList = "", m_LineList = "";

        private EntityManager Entities => m_World.EntityManager;

        private Item Describe(Entity e)
        {
            if (!m_Prefabs.TryGetPrefab(e, out PrefabBase prefab)) return null;
            var r = new Item { Entity = e, Prefab = prefab, Locked = Entities.HasComponent<Locked>(e) && Entities.IsComponentEnabled<Locked>(e) };
            if (Entities.HasComponent<UIObjectData>(e))
            {
                UIObjectData ui = Entities.GetComponentData<UIObjectData>(e);
                r.Priority = ui.m_Priority;
                r.Group = ui.m_Group != Entity.Null && Entities.HasComponent<UIObjectData>(ui.m_Group) ? Entities.GetComponentData<UIObjectData>(ui.m_Group).m_Priority : int.MaxValue;
                if (ui.m_Group == Entity.Null) r.Group = -1;        // in no list of the game
            }
            return r;
        }

        private bool m_Told;

        /// <summary>A bridge of its own shape, or a track that belongs to a road: no station goes there.</summary>
        private bool IsBridge(Entity e) => Entities.HasComponent<BridgeData>(e) || Entities.HasComponent<FixedNetElement>(e) || Entities.HasComponent<RoadData>(e)
            || (Entities.HasBuffer<AuxiliaryNet>(e) && Entities.GetBuffer<AuxiliaryNet>(e, true).Length > 0);

        private List<Item> FindTracks()
        {
            var r = new List<Item>();
            var bridges = new List<Item>();
            using NativeArray<Entity> all = m_TrackPrefabs.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
                if ((Rail.MadeAs(Entities, e) & (Metro ? TrackTypes.Subway : TrackTypes.Train)) != 0 && Describe(e) is Item t && t.Group != -1) (IsBridge(e) ? bridges : r).Add(t);
            Sort(r);
            if (!m_Told)
            {
                m_Told = true;
                Mod.Log.Info($"Tracks in the menu: {string.Join(", ", r.ConvertAll(t => t.Prefab.name))}; left out as bridges or parts of roads: {string.Join(", ", bridges.ConvertAll(t => t.Prefab.name))}");
            }
            return r;
        }

        private List<Item> FindKinds()
        {
            var r = new List<Item>();
            using NativeArray<Entity> all = m_LinePrefabs.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                TransportLineData d = Entities.GetComponentData<TransportLineData>(e);
                if (d.m_TransportType != TransportType.Train && d.m_TransportType != TransportType.Subway || !(Describe(e) is Item t)) continue;
                t.Cargo = d.m_CargoTransport && !d.m_PassengerTransport;
                r.Add(t);
            }
            Sort(r);
            // the underground last, and ordinary trains before goods trains
            int Order(Item i) => i.Prefab is TransportLinePrefab l && l.m_TransportType == TransportType.Subway ? 2 : i.Cargo ? 1 : 0;
            r = r.OrderBy(Order).ToList();
            return r;
        }

        private static void Sort(List<Item> list) => list.Sort((a, b) =>
        {
            int c = a.Group.CompareTo(b.Group);
            if (c == 0) c = a.Priority.CompareTo(b.Priority);
            return c != 0 ? c : string.CompareOrdinal(a.Prefab.name, b.Prefab.name);
        });

        private static string Title(PrefabBase prefab) =>
            GameManager.instance.localizationManager.activeDictionary.TryGetValue("Assets.NAME[" + prefab.name + "]", out string s) && !string.IsNullOrEmpty(s) ? s : prefab.name;

        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');

        private static string Text(List<Item> items) => string.Join("\n", items.ConvertAll(t => t.Entity.Index + "\t" + (t.Locked ? "1" : "0") + "\t" + Clean(Title(t.Prefab)) + "\t" + Clean(ImageSystem.GetThumbnail(t.Prefab))));

        /// <summary>Once a frame, whatever page is shown: the interface asks only for what is on the page it shows.</summary>
        public void Refresh()
        {
            if (!Open || Page == Stations || (!m_Stale && ++m_Frame % 45 != 0)) return;
            m_Stale = false;
            try
            {
                if (Page == Tracks)
                { 
                    List<Item> tracks = FindTracks();
                    int off = 0;
                    for (int i = 0; i < m_Ways.Length; i++) if (!(tracks.Find(t => t.Prefab.name == m_Ways[i]) is Item t) || t.Locked) off |= 1 << i;
                    WaysOff = off;
                    tracks.RemoveAll(t => Array.IndexOf(m_Ways, t.Prefab.name) >= 0);
                    m_TrackList = Text(tracks);
                    return;
                }
                m_KindList = Text(FindKinds());
                var rows = new List<(string, string)>();
                using NativeArray<Entity> all = m_AllLines.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    Entity prefab = Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                    if (!Entities.HasComponent<TransportLineData>(prefab) || !(Entities.GetComponentData<TransportLineData>(prefab).m_TransportType is TransportType kind) || kind != TransportType.Train && kind != TransportType.Subway) continue;
                    int load = 0, room = 0;
                    UnityEngine.Color32 c = Entities.HasComponent<Game.Routes.Color>(e) ? Entities.GetComponentData<Game.Routes.Color>(e).m_Color : new UnityEngine.Color32(255, 255, 255, 255);
                    string name = Clean(m_Names.GetRenderedLabelName(e));
                    float km = TransportUIUtils.GetRouteLength(Entities, e) / 1000f;
                    rows.Add((name, $"{e.Index}\t{c.r},{c.g},{c.b}\t{name}\t{TransportUIUtils.GetStopCount(Entities, e)}\t{km.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}\t{TransportUIUtils.GetRouteVehiclesCount(Entities, e, ref load, ref room)}"));
                }
                rows.Sort((a, b) => string.Compare(a.Item1, b.Item1, StringComparison.CurrentCulture));
                m_LineList = string.Join("\n", rows.ConvertAll(r => r.Item2));
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not list the tracks and lines"); m_Frame = 1; }
        }

        /// <summary>In every line: number, "1" when locked, name, picture.</summary>
        public string TrackList => m_TrackList;
        /// <summary>The same for the kinds of railway lines.</summary>
        public string KindList => m_KindList;
        /// <summary>The lines in the city: number, colour, name, stops, km, vehicles.</summary>
        public string LineList => m_LineList;

        /// <summary>Number of the track or kind of line in hand; 0 = none.</summary>
        public int Chosen
        {
            get
            {
                if (!Open || Page == Stations) return 0;
                PrefabBase p = m_Tools.activePrefab;
                return p != null && m_Prefabs.TryGetEntity(p, out Entity e) ? e.Index : 0;
            }
        }

        // ------------------------------------------------------------ tracks side by side, with the game's own parallel mode

        /// <summary>The usual tracks; the menu draws them as they are laid, by number and distance.</summary>
        private string[] m_Ways => Metro ? s_Under : s_Railway;
        private static readonly string[] s_Railway = { "Twoway Train Track", "Oneway Train Track", "Double Train Track" }, s_Under = { "Twoway Subway Track", "Oneway Subway Track", "Double Subway Track" };
        private const float GapMost = 40f;

        private int m_LastCount = 1;
        private float m_LastGap = 8f;

        /// <summary>Bit i: track i cannot be chosen yet.</summary>
        public int WaysOff { get; private set; }

        private bool Laying => Open && Page == Tracks && m_Tools.activeTool == m_Net && m_Net.prefab != null;

        /// <summary>What is drawn now is to stay at one height; see LevelSystem.</summary>
        public bool KeepsLevel => Settings.Level && Laying && IsTrainTrack(m_Net.prefab) && m_Net.mode != NetToolSystem.Mode.Replace && m_Net.mode != NetToolSystem.Mode.Point;

        /// <summary>The distance between the facing rails' middles of two tracks laid without any space between them.</summary>
        private float Least()
        {
            float width = m_Net.prefab != null && m_Prefabs.TryGetComponentData(m_Net.prefab, out NetGeometryData d) ? d.m_DefaultWidth : 8f;
            return width >= 11f ? width - 4f : width;       // a double track has 4 m between its two
        }

        public bool CanAbreast => Laying && !AsOne && m_Net.allowParallel;

        /// <summary>How many tracks are laid at once.</summary>
        public int Count => Laying ? m_Net.actualParallelCount + 1 : 1;

        /// <summary>From the middle of a track to the middle of the nearest one of the next.</summary>
        public float Gap => Laying ? m_Net.parallelOffset + Least() : m_LastGap;

        /// <summary>Which of the usual tracks is laid; -1 = another one.</summary>
        public int Way => Laying ? Array.IndexOf(m_Ways, m_Net.prefab.name) : -1;

        /// <summary>Another track, as many and as far apart as before.</summary>
        public void SetWay(int i)
        {
            if (i < 0 || i >= m_Ways.Length) return;
            Item t = FindTracks().Find(x => x.Prefab.name == m_Ways[i]);
            if (t == null || t.Locked) return;
            int count = CanAbreast ? Count : m_LastCount;
            float gap = CanAbreast ? Gap : m_LastGap;
            Take(t);
            Abreast(count, gap);
        }

        public void SetCount(int count) { if (CanAbreast) Abreast(count, Gap); }

        public void SetGap(float gap)
        {
            if (!CanAbreast) return;
            Abreast(Count, (float)Math.Round(gap, 1));
        }

        private void Abreast(int count, float gap)
        {
            if (!Laying) return;
            count = Math.Max(1, Math.Min(4, count));
            float least = Least();
            gap = Math.Max(least, Math.Min(GapMost, gap));
            if (count > 1 && (m_Net.mode == NetToolSystem.Mode.Grid || m_Net.mode == NetToolSystem.Mode.Replace)) m_Net.mode = NetToolSystem.Mode.Straight;
            m_Net.parallelCount = count - 1;
            m_Net.parallelOffset = gap - least;
            m_LastCount = count;
            m_LastGap = gap;
        }

        /// <summary>The game's own track tool should not go on laying two at a time when it is taken up from the toolbar.</summary>
        private bool m_Undo;
        private void Leave()
        {
            if (Page != Tracks || m_Switches.InUse) return;     // for that one it was left already
            if (AsOne) { if (IsTrainTrack(m_Net.prefab)) m_Net.parallelCount = 0; m_Wait = -1; return; }     // it may hold a road by now, which has a number of its own
            if (!IsTrainTrack(m_Net.prefab)) { m_Undo |= m_LastCount > 1; return; }       // the game keeps the number for tracks; see Watch
            m_LastCount = m_Net.parallelCount + 1;
            m_LastGap = m_Net.parallelOffset + Least();
            m_Net.parallelCount = 0;
        }

        // ------------------------------------------------------------ crossovers

        /// <summary>The tool for them is in hand instead of a track.</summary>
        public bool Crossing => Open && Page == Tracks && m_Switches.InUse;

        public void Cross()
        {
            if (!Open || Page != Tracks || Crossing || !m_World.GetOrCreateSystemManaged<DisplaySystem>().Usable) return;
            Leave();
            m_Wait = -1;
            m_GameMenu?.Update(Entity.Null);
            m_GameAsset?.Update(Entity.Null);
            m_Switches.TakeUp();
        }

        /// <summary>See SwitchToolSystem.State.</summary>
        public string Crossover => Crossing ? m_Switches.State : "";

        public void ChangeCrossover(string what) { if (Crossing) m_Switches.Ask(what); }

        // ------------------------------------------------------------ choosing

        public void Choose(int number)
        {
            Item t = (Page == Tracks ? FindTracks() : FindKinds()).Find(i => i.Entity.Index == number);
            if (t == null || t.Locked) return;
            Take(t);
            if (Page == Tracks) Abreast(1, 0f);
        }

        private void Take(Item t)
        {
            m_Tools.selected = Entity.Null;
            // The game opens its own list for whatever its tools hold, unless it takes that for chosen already.
            m_GameMenu?.Update(Entity.Null);
            m_GameAsset?.Update(t.Entity);
            if (!m_Tools.ActivatePrefabTool(t.Prefab)) { Mod.Log.Warn("No tool takes " + t.Prefab.name); return; }
            if (Page == Tracks && !AsOne) m_LastTrack = t.Entity;
        }

        /// <summary>Opens the game's panel of a line: its colour, name, vehicles and times.</summary>
        public void ShowLine(int number)
        {
            using NativeArray<Entity> all = m_AllLines.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (e.Index == number) { m_Tools.activeTool = m_Default; m_Tools.selected = e; return; }
        }
    }
}
