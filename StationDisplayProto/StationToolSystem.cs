using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// "Station along a track": the first click on a track sets the start of the station, the second its end; the button in the panel makes it.
    /// In between, the outline of platforms, concourse and the square to the street is shown on the ground, with what
    /// stands in the way. Tracks beside the chosen one
    /// are taken in, with platforms where there is room (Survey, Layout). The square goes to the side with the nearest road; the other side gets an exit when there is room.
    /// The button at the top left of the screen starts it; its settings are in the panel (StationPanelSystem).
    /// </summary>
    public partial class StationToolSystem : ToolBaseSystem
    {
        public struct Line { public string Text; public TooltipColor Color; }

        private const float StairEnd = 23.7f;     // of ModernStation, with the usual hall
        private const float MaxOffGround = 1.5f, UnevenGround = 0.6f;

        private static readonly Color s_Good = new Color(.25f, .75f, 1f, .45f), s_GoodHall = new Color(.25f, .75f, 1f, .30f), s_Square = new Color(.35f, 1f, .45f, .45f);
        // what is what: halls and station houses are yellow, ways in from the street (gates, stairs, squares) green, platforms and the ways between them blue
        private static readonly Color s_Building = new Color(1f, .8f, .05f, .6f), s_Entry = new Color(.15f, .95f, .3f, .6f);

        private OverlayRenderSystem m_Overlay;
        private TerrainSystem m_Terrain;
        private DisplaySystem m_Display;
        private TrackPath m_Path;
        private Site m_Site;

        private bool m_HasStart;
        private TrackPath.Point m_Start, m_End;
        private readonly List<Bezier4x3> m_Way = new List<Bezier4x3>();
        private readonly List<Line> m_Lines = new List<Line>();
        private StationShape m_Shape;       // what the button would make; null = nothing to show
        private bool m_Allowed;
        private string m_Seen = "";         // for the log
        private int m_Fresh;                // frames since the tool was taken up
        private Line m_News; private float m_NewsUntil;
        private (Entity, float, Entity, float, int, float, string) m_Judged;   // what the lines below were found for
        private int m_JudgedAt;
        private readonly List<Line> m_Verdict = new List<Line>();

        /// <summary>For the panel. 0: choose the start, 1: choose the end, 2: the button makes the station, 3: not possible here, 4: at work.</summary>
        public int Stage => m_Display.Busy || m_Cutting != null || m_Next != null ? 4 : !m_HasStart ? 0 : !m_Fixed ? 1 : m_Allowed ? 2 : 3;

        private bool m_Fixed;       // the end is chosen and does not follow the cursor any more
        private bool m_Build;       // the button was pressed
        private bool m_Now;         // it is being built: nothing may be left for a later look

        /// <summary>The button in the panel; the work is done with the tool's next update.</summary>
        public void Build() { if (InUse && Stage == 2) m_Build = true; }

        private string m_Plan = "";
        /// <summary>The station the button would make: "name of a text TAB value" in every line.</summary>
        public string Plan => !m_HasStart ? "" : m_Shape != null ? m_Plan : m_Waiting && !m_Fixed ? m_PlanKept : "";

        /// <summary>What is wrong or worth knowing, one per line; "!" before what makes it impossible, "+" before good news, "?" while that is still being worked out.</summary>
        public string Notes
        {
            get
            {
                // at the cursor nothing is shown as long as it is over the panel
                if (!m_HasStart) return m_NewsUntil > UnityEngine.Time.realtimeSinceStartup ? (m_News.Color == TooltipColor.Error ? "!" : "+") + m_News.Text : "";
                if (m_Verdict.Count == 0) return "";
                if (m_Waiting && !m_Fixed && !Unsure && m_NotesKept.Length > 0) return m_NotesKept;
                string r = "";
                foreach (Line l in m_Verdict) if (l.Color != TooltipColor.Info || m_Waiting) r += (r.Length > 0 ? "\n" : "") + (l.Color == TooltipColor.Info ? "?" : l.Color == TooltipColor.Error ? "!" : l.Color == TooltipColor.Success ? "+" : " ") + l.Text;
                return r;
            }
        }

        /// <summary>What to show at the cursor.</summary>
        public List<Line> Lines => m_Lines;

        public override string toolID => "StationDisplay Along Track";

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Path = new TrackPath(EntityManager);
            m_Site = new Site(World);
            m_Cuts = new TrackCuts(World, m_Site, GetEntityQuery(TrackCuts.Nodes));
            m_OldOrders = GetDefinitionQuery();
        }

        public override PrefabBase GetPrefab() => null;

        public override bool TrySetPrefab(PrefabBase prefab) => false;

        public bool InUse => m_ToolSystem.activeTool == this && m_Joining == Entity.Null;

        /// <summary>Nothing is chosen, and nothing being made.</summary>
        /// <summary>Nodes at the ends of a station were ordered in this very frame, see SwitchGuardSystem.</summary>
        internal bool Ordering => m_Cutting != null && m_CutFrames == 1 && m_ToolSystem.activeTool == this;

        public bool Idle => !m_HasStart && m_Cutting == null && m_Next == null;

        /// <summary>As a right click on the map does.</summary>
        public void TakeBackLast() { if (InUse) m_TakeBack = true; }
        private bool m_TakeBack;

        public void Toggle()
        {
            if (InUse) { m_ToolSystem.activeTool = m_DefaultToolSystem; return; }
            if (m_Joining != Entity.Null)
            {
                if (m_ToolSystem.activeTool == this) return;       // done in a few frames
                LeaveJoin();
            }
            TrainLengths.Measure(EntityManager, m_PrefabSystem);
            m_ToolSystem.selected = Entity.Null;
            m_ToolSystem.activeTool = this;
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            secondaryApplyAction.shouldBeEnabled = true;
            m_Fresh = 0;
            Forget();
        }

        // ------------------------------------------------------------ nodes at the ends of elevated stations

        private TrackCuts m_Cuts;
        private EntityQuery m_OldOrders;
        private List<TrackCuts.Cut> m_Cutting;      // being made right now
        private int m_CutFrames;
        private List<TrackCuts.Cut> m_CutLess;      // when the game refuses these, only those: the ones of the upper track of two crossing elevated ones
        private StationShape m_Next;                // the station to be made when its tracks are ready
        private readonly HashSet<string> m_CutBefore = new HashSet<string>();   // tried once since the game was started

        protected override void OnGameLoaded(Colossal.Serialization.Entities.Context context)
        {
            base.OnGameLoaded(context);
            m_CutBefore.Clear();
            m_Cutting = m_CutLess = null;
            m_Next = null;
            m_Joining = Entity.Null;
        }

        /// <summary>What was ordered was meant for the city that is being left.</summary>
        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Cutting = m_CutLess = null;
            m_Next = null;
            m_Joining = Entity.Null;
            m_EndsFor = default;
            m_NoPairFor = default;
            m_BesideFor = default;
            m_Footings.Clear();
            m_Made.Clear();
            m_MadeOrder.Clear();
            m_OwnFooting = default;
            NoGates();
            Forget();
        }

        private Entity m_Joining;                   // a station that stands already and whose tracks are to be parts of it; the tool is only taken up for the nodes at its ends then
        private int m_JoinRounds;      // how often nodes were asked for: the game may move the next one along when it adds one, so that the other end of the station needs one after all
        private bool m_AllMade;

        /// <summary>Makes the tracks of a station that stands already parts of it.</summary>
        internal void Join(Entity station)
        {
            if (m_ToolSystem.activeTool == this || m_Display.Busy) return;
            LeaveJoin();
            m_Joining = station;
            m_JoinRounds = 0; m_AllMade = true;
            m_ToolSystem.activeTool = this;
        }

        /// <summary>Once a frame, whatever tool is in hand.</summary>
        internal void Watch() { if (m_Joining != Entity.Null && m_ToolSystem.activeTool != this) LeaveJoin(); }

        /// <summary>The nodes are left as they are; the station takes its tracks. Also when another tool was taken up before this one had begun: it would wait for ever.</summary>
        private void LeaveJoin()
        {
            Entity left = m_Joining;
            m_Joining = Entity.Null;
            if (left != Entity.Null && EntityManager.Exists(left) && !EntityManager.HasComponent<Deleted>(left)) m_Display.JoinSoon(left, true);
        }

        private void JoinOn()
        {
            if (m_Cutting != null) { Cut(); return; }
            if (m_JoinRounds < 4 && m_AllMade)
            {
                if (m_Fresh <= 3) return;
                m_JoinRounds++;
                if (m_Display.ShapeOf(m_Joining) is StationShape shape && StartCuts(shape, true)) return;
            }
            LeaveJoin();       // before the tool is put down, which would order it once more
            if (m_ToolSystem.activeTool == this) m_ToolSystem.activeTool = m_DefaultToolSystem;
        }

        private bool StartCuts(StationShape shape, bool join = false)
        {
            try
            {
                if (!m_CutBefore.Add(shape.Name) && !join) return false;
                if (join)
                {
                    SwitchRecords switches = World.GetExistingSystemManaged<SwitchRecords>();
                    int moved = m_Cuts.Shift(shape, switches, m_Display) + (shape.Cross != null ? m_Cuts.Shift(shape.Cross.Lower, switches, m_Display) : 0);
                    if (moved > 0) { m_Cutting = new List<TrackCuts.Cut>(); m_CutFrames = 2; return true; }      // the game gets a few frames for it, then the rest is looked at
                }
                List<TrackCuts.Cut> cuts = m_Cuts.Find(shape, join);
                m_CutLess = null;
                if (shape.Cross != null && (join || shape.Cross.Lower.AnyElevated))
                {
                    List<TrackCuts.Cut> low = m_Cuts.Find(shape.Cross.Lower, join);
                    if (!join && low.Count > 0 && cuts.Count > 0) m_CutLess = new List<TrackCuts.Cut>(cuts);
                    cuts.AddRange(low);
                }
                if (cuts.Count == 0) return false;
                m_Cutting = cuts;
                m_CutFrames = 0;
                Mod.Log.Info($"{shape.Name}: {cuts.Count} nodes wanted at its ends");
                return true;
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not look for the ends of the tracks; the railing stays away up to the next node"); m_Cutting = null; return false; }
        }

        /// <summary>Order, apply with the next frame, look at the result a little later; then the station itself.</summary>
        private void Cut()
        {
            try
            {
                switch (m_CutFrames++)
                {
                    case 0: applyMode = ApplyMode.Clear; m_Cuts.Order(m_Cutting, true); return;
                    case 1:
                        m_Cuts.Drop();
                        EntityManager.DestroyEntity(m_OldOrders);      // and what the game made of them; its own tools do the same
                        string refused = "";
                        bool fine = m_Cuts.StillThere(m_Cutting) && !m_OriginalDeletedSystem.GetOriginalDeletedResult(0) && m_Cuts.Harmless(m_ErrorQuery, m_Display, m_PrefabSystem, out refused);
                        applyMode = fine ? ApplyMode.Apply : ApplyMode.Clear;
                        if (fine) return;
                        if (m_CutLess != null && m_Cuts.StillThere(m_CutLess))
                        {
                            Mod.Log.Info("The game refused the nodes at the ends of the station: " + refused + "; now only those of the upper track");
                            m_Cutting = m_CutLess;
                            m_CutLess = null;
                            m_CutFrames = 0;
                            return;
                        }
                        m_AllMade = false;
                        m_CutLess = null;
                        Mod.Log.Warn("The game refused the nodes at the ends of the station: " + refused + "; the railing stays away up to the next node");
                        break;
                    case 2: case 3: case 4: return;
                    default:
                        int there = m_Cuts.Level(m_Cutting);
                        m_AllMade = there == m_Cutting.Count;
                        if (m_Cutting.Count > 0) Mod.Log.Info($"{there} of {m_Cutting.Count} nodes made at the ends of the station");
                        break;
                }
            }
            catch (Exception e)
            {
                Mod.Log.Error(e, "Could not make the nodes at the ends of the station; the railing stays away up to the next node");
                m_Cuts.Drop();
                applyMode = ApplyMode.Clear;
                m_AllMade = false;
            }
            m_Cutting = m_CutLess = null;
            if (m_Next != null && m_AllMade && m_JoinRounds < 4)
            {
                m_JoinRounds++;
                m_CutBefore.Remove(m_Next.Name);
                if (StartCuts(m_Next, Settings.Joined)) return;
            }
            MakeNext();
        }

        private void MakeNext()
        {
            StationShape next = m_Next;
            m_Next = null;
            if (next != null) m_Display.Make(next);
        }

        protected override void OnStopRunning()
        {
            m_Cuts.Drop();
            if (m_Cutting != null && m_CutFrames > 1) try { m_Cuts.Level(m_Cutting); } catch (Exception e) { Mod.Log.Error(e, "Could not look at the nodes at the ends of the station"); }     // they are made already
            m_Cutting = null;
            try
            {
                try { LeaveJoin(); }
                finally { MakeNext(); }     // ordered already; without the nodes only the railing is missing for longer
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not end what the station tool had begun"); }      // the buttons below have to be let go all the same
            Forget();
            m_Lines.Clear();
            if (Timing.Take() is string took) Mod.Log.Info("The menu took: " + took);
            applyMode = ApplyMode.None;
            base.OnStopRunning();       // turns the actions off
        }

        private void Forget()
        {
            ForgetHall();
            m_HasStart = false;
            m_Fixed = false;
            m_Build = false;
            m_Shape = null;
            m_Worst.Clear();
            m_Allowed = false;
            m_End = default;
            m_Plan = "";
            m_Verdict.Clear();
            m_Known.Clear();
            m_Across.Clear();
            m_AcrossNot.Clear();
            m_PairDue = false;
            ForgetKept();
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Net;
            m_ToolRaycastSystem.netLayerMask = Rail.Any;
            m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
#if UNDERGROUND
            if (Under) m_ToolRaycastSystem.collisionMask = CollisionMask.Underground;
#endif
        }

#if UNDERGROUND
        /// <summary>For trying out stations under the ground (StationMakerTester; build with -p:Underground=true): tracks in tunnels are looked for, and taken as if they were in a trench.</summary>
        internal static bool Under;
#endif

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
#if UNDERGROUND
            requireUnderground = Under;
#endif
            // Previews left by the tool used before have to be cleared away once.
            applyMode = m_Fresh < 2 ? ApplyMode.Clear : ApplyMode.None;
            m_Fresh++;
            m_Lines.Clear();
            if (m_NewsUntil > UnityEngine.Time.realtimeSinceStartup) m_Lines.Add(m_News);
            if (!m_Display.Usable)
            {
                Tell("今回の起動では駅を作れません（理由は Logs/StationMaker.log）", En("Stations cannot be made in this session (see Logs/StationMaker.log)"), TooltipColor.Error);
                return inputDeps;
            }
            if (m_Joining != Entity.Null) { JoinOn(); return inputDeps; }
            if (m_Display.Busy)
            {
                Tell("駅舎を作っています…", En("Building the station hall…"));
                return inputDeps;
            }
            if (m_Cutting != null || m_Next != null)
            {
                Tell("駅の端の線路を整えています…", En("Getting the tracks ready at the ends of the station…"));
                if (m_Cutting != null) Cut(); else MakeNext();
                return inputDeps;
            }
            // stations made before there were such nodes
            if (m_Fresh > 3 && !m_HasStart && m_Fresh % 10 == 0)
                foreach (StationShape s in m_Display.Standing()) if (!s.IsMoved && (s.AnyElevated || s.Cut != null) && !m_CutBefore.Contains(s.Name) && StartCuts(s)) return inputDeps;
            if (m_Fixed) Timing.Frame();
            try { using (Timing.Of("tool")) Step(); }
            catch (Exception e)
            {
                Mod.Log.Error(e, "The station tool stumbled; the start point is forgotten");
                Forget();
            }
            return inputDeps;
        }

        /// <summary>The end follows the cursor again.</summary>
        private void Unpin()
        {
            ForgetHall();
            m_Fixed = false;
            m_Shape = null;
            m_Worst.Clear();
            m_Allowed = false;
            m_End = default;
            m_Verdict.Clear();
            ForgetKept();
        }

        private void Step()
        {
            bool build = m_Build;
            m_Build = false;
            bool back = m_TakeBack;
            m_TakeBack = false;
            if (m_HasStart && (back || secondaryApplyAction.WasPressedThisFrame())) { if (TakeGateBack()) return; if (m_HasHall || m_More.Count > 0) TakeBack(); else if (m_Fixed) Unpin(); else Forget(); return; }
            // The track may have been removed or rebuilt meanwhile.
            if (m_HasStart && m_Path.Check(m_Start.Edge) != TrackPath.Kind.Fine) Forget();
            if (m_Fixed && m_Path.Check(m_End.Edge) != TrackPath.Kind.Fine) Unpin();

            bool onTrack = GetRaycastResult(out Entity hit, out RaycastHit at) & m_Path.TryPoint(hit, at.m_HitPosition, out TrackPath.Point point);
            bool click = !build && applyAction.WasPressedThisFrame();       // the button makes what is shown
            if (!m_HasStart)
            {
                if (!onTrack) { Tell("駅の始点にする線路をクリック（列車用の線路）　／　右クリックでメニューを閉じる", En("Click a train track to set the station's start point / right-click to close the menu")); return; }
                TrackPath.Kind kind = m_Path.Check(point.Edge);
                if (click && kind != TrackPath.Kind.Fine) Mod.Log.Info($"Click refused at {point.Position}: this track is {kind}");
                Mark(point.Position, kind == TrackPath.Kind.Fine);
                if (kind != TrackPath.Kind.Fine) { TellKind(kind); return; }
                Tell("クリックで駅の始点を決める", En("Click to set the start of the station"));
                if (click) { m_Start = point; m_HasStart = true; m_Form = m_FormBefore = Form.None; m_Shape = null; m_Worst.Clear(); m_End = default; }
                return;
            }

            // both ends are there: on the station's own tracks it is the hall that is moved, and once that is chosen another one
            float along = 0f;
            m_Away |= m_Fixed && onTrack && math.distance(point.Position, m_End.Position) > 8f;
            float3 cursor = default;
            float at2 = 0f;
            Aim aim = default;
            bool beside = m_Fixed && !build && AtStation(out cursor, out at2, out aim);
            m_Away |= beside && math.distance(cursor.xz, m_End.Position.xz) > 14f;
            bool placing = m_Fixed && m_Away && onTrack && !build && OnStation(point.Position, out along);
            // beside the tracks it is just as good, and says which side is meant
            if (!placing && beside && m_Away && !onTrack) { placing = true; along = at2; }
            bool another = FirstSet, full = m_More.Count >= MostMore || m_Alone && m_More.Count == 0;
            DoorPlace street = placing && !another ? DoorAt(along) ?? (OnlyDoors ? NearestDoor(along) : null) : null;       // before a street that crosses there
            aim.Look = !placing ? 0 : street != null ? 1 : -1;
            aim.Door = street?.Side ?? 0;
            if (street != null) { along = street.Along; aim.Flank = aim.Sign; aim.Sign = 0; }
            Spot spot = street != null ? street.Fine ? Spot.Fine : Spot.Taken : placing && !(another && full) ? At(along) : Spot.Fine;
            bool trying = placing && spot == Spot.Fine && !(another && full), choosing = trying && click;
            if (trying && !another) { m_HallNow = PlaceOf(along); m_HallNowKey = along; } else { m_HallNow = m_HallAt; m_HallNowKey = m_HasHall ? m_HallKey : float.NaN; }
            m_AimNow = trying && !another ? aim : m_HasHall ? m_HallAim : default;
            m_HallUse = trying && !another || m_HasHall;
            m_Trying = trying && another ? along : float.NaN;
            if (trying && another) m_TryingAt = PlaceOf(along);
            m_TryingAim = trying && another ? aim : default;

            // the backs of the lower platforms of a station on two tracks
            m_GateAim = null;
            bool lower = m_Fixed && !build && !placing && m_Shape?.Cross != null && m_Shape.Cross.Lower.Raised == null;      // high up there are no gates
            if (m_Shape?.Cross?.Lower.Raised != null) NoGates();
            if (lower) { using (Timing.Of("gates")) FindGatePlaces(m_Shape); lower = OverLower(out m_GateAim); }
            bool gate = lower && click && ClickGate();

            bool pinned = click && !placing && !lower && (!m_Fixed || !m_Waiting && m_GateWork?.IsCompleted != false) /* what was clicked at is not to be seen yet */ && onTrack && math.distance(m_Start.Position, point.Position) >= 5f && m_Path.Check(point.Edge) == TrackPath.Kind.Fine;      // also when there is an end already: it moves
            if (onTrack && (pinned || !m_Fixed && !Behind(point)) && Differs(point, m_End)) Take(point);
            else if (!onTrack) CatchUp();
            if (pinned) { m_Fixed = true; m_Away = false; }
            if (m_End.Edge == Entity.Null || math.distance(m_Start.Position, m_End.Position) < 5f) { m_Shape = null; m_Worst.Clear(); m_Allowed = false; m_Verdict.Clear(); ForgetKept(); Mark(m_Start.Position, true); Tell("線路の上で終点を選ぶ", En("Choose the end point on the track")); return; }
            int first = m_Lines.Count;
            m_Now = build;
            m_NoWait = build || choosing || gate;
            JudgeWhenNeeded(pinned || build || choosing || gate);
            if (choosing && m_Allowed)
            {
                if (another) m_More.Add((m_TryingAt, along, m_TryingAim));
                else
                {
                    m_HasHall = true;
                    m_HallAt = m_HallNow;
                    m_HallKey = along;
                    m_HallAim = m_AimNow;
                    m_HallAim.Look = 0;
                    if (street != null) Settings.SetToStreet(1);       // the panel says what was chosen; it is never turned off here
                }
                m_Trying = float.NaN;
                Mod.Log.Info($"{(another ? "Another hall" : "The hall")} is wanted {along:0} m from halfway{(street == null ? "" : ", its way in towards the street " + (street.Side > 0 ? "after it" : "before it"))}");
            }
            else if (choosing && another)
            {
                // it stays where it was; what is in the way is shown for a while
                string reason = "";
                foreach (Line l in m_Verdict) if (l.Color == TooltipColor.Error && reason.Length == 0) reason = l.Text;
                Announce("ここには駅舎を置けません：" + reason, En("The station hall cannot go here: ") + reason, TooltipColor.Error);
            }
            using (Timing.Of("places")) LookOn();
            using (Timing.Of("drawing")) Draw(m_Fixed && !(another && full), placing && spot != Spot.Fine ? along : float.NaN);
            if (m_Fixed)
            {
                // that is over the station (Tag.cs) and in the panel; the cursor tells only what can be done
                m_Lines.RemoveRange(first, m_Lines.Count - first);
                if (m_GateLost.Ja != null && m_Shape?.Cross != null) Tell("地上ホームの改札口を 1 か所、作れなくなりました：" + m_GateLost.Ja, En("One set of ticket gates on a lower platform can no longer be built: ") + m_GateLost.En, TooltipColor.Error);
                if (choosing && m_Allowed) { }
                else if (lower) TellGate();
                else if (street != null && !street.Fine) TellDoor(street);
                else if (placing && spot != Spot.Fine) TellSpot(spot);
                else if (placing && another && full && m_Shape?.Cross != null && m_Shape.Cross.Lower.Raised == null) Tell("駅舎は 1 か所です。地上ホームの白い所には、改札口を足せます", En("There is one hall; ticket gates can be added in the white areas of the lower platforms"));
                else if (placing && another && full && m_Alone) Tell("この形の駅には、2 か所目の駅舎や改札口を付けられません", En("This kind of station cannot have further halls or ticket gates"));
                else if (placing && another && full) Tell($"駅舎と改札口は、合わせて {MostMore + 1} か所までです", En($"There can be at most {MostMore + 1} halls and sets of ticket gates in total"));
                else if (placing && another && m_Allowed) Tell($"クリックで {m_More.Count + 2} か所目の{NameOf(NewKind, true)}をここに置く（{Beside(along)}）", En($"Click to put {NameOf(NewKind, false)} here as number {m_More.Count + 2} ({Beside(along)})"));
                else if (street != null && m_Allowed) Tell($"クリックで、交差する道路に向けて出入口を付ける（{Beside(along)}{(m_Flanks == 1 && aim.Flank != 0 ? "、カーソルの側の側面にも" : "")}）", En($"Click to add an entrance facing the crossing road ({Beside(along)}{(m_Flanks == 1 && aim.Flank != 0 ? En(", plus a side entrance on the cursor's side") : "")})"));
                else if (placing && !another && m_Allowed) Tell($"クリックで駅舎の場所と向きを決める（{Beside(along)}{(aim.Sign != 0 ? "、カーソルの側が正面" : "")}）", En($"Click to choose where the hall goes and which way it faces ({Beside(along)}{(aim.Sign != 0 ? En(", facing the cursor's side") : "")})"));
                else if (placing && !another) Tell("ここには駅舎を置けません", En("The hall cannot be placed here"), TooltipColor.Error);
                else if (FirstSet)
                {
                    if (m_Allowed && !full && Array.IndexOf(m_MoreSpots, Spot.Fine) >= 0) Tell($"線路の白い所をクリックすると、{m_More.Count + 2} か所目の出入口も作れます（省略できます）", En($"Click a white part of the track to add entrance {m_More.Count + 2} too (optional)"));
                    string ja = m_More.Count > 0 ? $"右クリックで {m_More.Count + 1} か所目をやめる" : m_HasHall ? "右クリックで駅舎の場所を選び直す" : "右クリックで終点を選び直す", en = m_More.Count > 0 ? En($"right-click to remove entrance {m_More.Count + 1}") : m_HasHall ? En("right-click to choose the hall's location again") : En("right-click to choose the end point again");
                    Tell(m_Allowed ? "メニューでデザインを選び、「生成」を押してください　／　" + ja : ja, m_Allowed ? En("Choose the design in the menu and press \"Build\" / ") + en : en);
                }
                else if (m_Allowed && m_Shape.Cross != null) Tell("上の線路の白い所をクリックすると、改札のある駅舎の場所を選べます（省略できます）", En("Click a white part of the upper track to choose where the hall with ticket gates goes (optional)"));
                else if (m_Allowed && !OnlyDoors) Tell("線路の白い所の左右どちらかをクリックすると、駅舎や改札口の場所と向きを選べます（省略できます）", En("Click either side of a white part of the track to choose where the hall or ticket gates go and which way they face (optional)"));
                if (m_Allowed && !placing && !FirstSet && m_Shape?.Cross == null && m_Doors.Exists(d => d.Fine)) Tell("線路を横切る白い線をクリックすると、交差する道路に向けて出入口を付けられます", En("Click a white line across the tracks to add an entrance facing the crossing road"));
                if (m_Allowed && !placing && !lower && m_Shape?.Cross != null && m_Shape.Cross.Lower.Raised == null && m_GatesAt.Count < Cross.MostGates && m_GatePlaces.Exists(p => p.Fine)) Tell($"地上ホームの白い所をクリックすると、改札口を足せます（{Cross.MostGates} か所まで。省略できます）", En($"Click a white area on a lower platform to add ticket gates (up to {Cross.MostGates} locations, optional)"));
                if (placing || FirstSet) { }
                else if (m_Allowed) Tell("メニューでデザインを選び、「生成」を押してください　／　右クリックで終点を選び直す", En("Choose the design in the menu and press \"Build\" / right-click to choose the end point again"));
                else Tell("右クリックで終点を選び直す", En("Right-click to choose the end point again"));
            }
            else
            {
                // the end still follows the cursor: only what one goes by, the rest is told once it is chosen
                if (m_Waiting && m_Said.Count > 0 && !Unsure) { m_Lines.RemoveRange(first, m_Lines.Count - first); m_Lines.AddRange(m_Said); }
                else if (m_Shape != null && Plan.Length > 0)
                {
                    m_Lines.RemoveRange(first, m_Lines.Count - first);
                    foreach (Line l in m_Verdict) if (l.Color == TooltipColor.Error) m_Lines.Add(l);
                    foreach (string row in Brief()) Tell(row, row);
                    if (m_PairNote.Length > 0) m_Lines.Add(new Line { Text = m_PairNote, Color = TooltipColor.Warning });
                }
                if (!m_Waiting) { m_Said.Clear(); m_Said.AddRange(m_Lines.GetRange(first, m_Lines.Count - first)); }
                Tell("クリックで終点を決める　／　右クリックで始点を選び直す", En("Click to set the end point / right-click to choose the start point again"));
            }
            if ((pinned || build) && !m_Allowed)
            {
                var why = new List<string>();
                foreach (Line l in m_Verdict) if (l.Color != TooltipColor.Info) why.Add(l.Text);
                Mod.Log.Info($"No station possible at {m_End.Position}: {string.Join(" | ", why)} (hall {Settings.Hall}, outside {Settings.Outside}, neighbours {Settings.Neighbours}, {m_Seen}{(m_Eased == 0 ? "" : $", {m_Eased} joints made smooth")})");
            }
            if (build && m_Fixed && m_Allowed)
            {
                Mod.Log.Info($"{m_Shape.Name}: ordered, {m_Shape.Line.Length:0.0} m, tightest radius {m_Shape.Line.Radius:0}, steepest {m_Shape.Line.Slope * 1000f:0.0} per mille, {m_Way.Count} curves{(m_Eased == 0 ? "" : $", {m_Eased} joints made smooth")}{(m_Raised == 0f ? "" : $", rails up to {m_Raised:+0.00;-0.00} m off the line of the net")}, tracks [{string.Join(" ", m_Shape.Plan.Tracks)}], {m_Shape.Plan.Platforms.Length} platforms, look {m_Shape.Template}, hall {m_Shape.Extra:0.0} m longer at each end{(m_Shape.At == 0f ? "" : $", {m_Shape.At:0} m from halfway")}, middle {m_Shape.Line.Origin}, front {(m_Shape.Front > 0 ? "right" : "left")}{((m_Shape.Dress?.Stop ?? 0f) == 0f ? "" : $", trains stop {m_Shape.Dress.Stop:0.0} m from halfway")}, both sides {m_Shape.Back}, square there {m_Shape.Depth:0.0} m deep{(m_Shape.Tower == 0 ? "" : $", {m_Shape.Tower} stories above")}{(m_Shape.Mall == null ? "" : $", a store of {m_Shape.Mall.Storeys} storeys beside the square, side {m_Shape.Mall.Side}, {m_Shape.Mall.Deep} cells deep")}{(m_Shape.Passages == null ? "" : $", {m_Shape.Passages.Count} covered ways to other stations")}{(m_Shape.Head == null ? "" : $", terminus with the street {m_Shape.Head.Value:0.00} m from the track")}");
                if (m_Shape.Cross is Cross c) Mod.Log.Info($"{m_Shape.Name}: takes in the track that crosses {m_CrossUp:0.0} m under it, {c.Lower.Line.Length:0.0} m, tracks [{string.Join(" ", c.Lower.Plan.Tracks)}], {c.ToLines()[0]}, bridge {c.Lower.Bridge:0.#}{(m_HallRose == 0f ? "" : $", floor of the hall raised {m_HallRose:0.00} m")}");
                Order(m_Shape);
                Forget();
            }
        }

        private void Order(StationShape next)
        {
            m_Next = next;
            m_JoinRounds = 1; m_AllMade = true;
            m_CutBefore.Remove(next.Name);
            if (Settings.Joined || next.AnyElevated || next.Cut != null) StartCuts(next, Settings.Joined);      // then Cut goes on with it
        }

        /// <summary>Looking at everything around takes a few milliseconds: only when something changed, and now and then because the city may have.</summary>
        private void JudgeWhenNeeded(bool afresh)
        {
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp, m_HallNowKey, MoreKey + "g" + m_GateStamp + "s" + m_AimNow.Sign + "d" + m_AimNow.Look + m_AimNow.Door + (Settings.SideDoors == 1 ? "f" + m_AimNow.Flank : ""));
            bool looking = m_Looking;       // for a place for the hall, a little in every frame
            m_Looking = false;
            m_Rests = now.Equals(m_Judged);
            if (!afresh && m_Verdict.Count > 0 && now.Equals(m_Judged) && (UnityEngine.Time.frameCount - m_JudgedAt < 30 || UnityEngine.Time.realtimeSinceStartup - m_JudgedTime < math.min(m_JudgeTook * 25f, 8f)) && !looking && !(m_PairDue && UnityEngine.Time.realtimeSinceStartup - m_JudgedTime > RestFor)) { m_Lines.AddRange(m_Verdict); return; }
            if (m_Rests && looking && !m_NoWait && StillWaiting()) { m_Looking = true; m_Lines.AddRange(m_Verdict); return; }
            if (m_Rests) m_Resting = default;
            // over the station the place at the cursor changes all the time: when that takes long, only where the cursor rests
            if (!afresh && !looking && m_Fixed && m_JudgeTook > 0.025f && m_Verdict.Count > 0 && (now.Item1, now.Item2, now.Item3, now.Item4, now.Item5) == (m_Judged.Item1, m_Judged.Item2, m_Judged.Item3, m_Judged.Item4, m_Judged.Item5) && !now.Equals(m_Judged))
            {
                if (!now.Equals(m_Resting)) { m_Resting = now; m_RestingSince = UnityEngine.Time.realtimeSinceStartup; }
                if (UnityEngine.Time.realtimeSinceStartup - m_RestingSince < 0.12f) { m_Lines.AddRange(m_Verdict); return; }
            }
            double began = UnityEngine.Time.realtimeSinceStartupAsDouble;
            int first = m_Lines.Count;
            try { using (Timing.Of("judging")) JudgeAll(afresh || !now.Equals(m_Judged) || looking && !m_Waiting); }
            catch (Exception e)
            {
                // Both points stay, so that the player sees where it is and can change the settings; into the log only once for the same place.
                if (!now.Equals(m_Judged)) Mod.Log.Error(e, $"No station could be worked out from {m_Start.Position} to {m_End.Position} (hall {Settings.Hall}, outside {Settings.Outside}, inside {Settings.Inside}, neighbours {Settings.Neighbours}, {m_Seen})");
                if (m_More.Count > 0 || !float.IsNaN(m_Trying))
                {
                    if (!float.IsNaN(m_Trying)) { int i = (int)math.round(m_Trying / SpotStep) + m_MoreSpots.Length / 2; if (i >= 0 && i < m_MoreSpots.Length) m_MoreSpots[i] = Spot.Broken; }
                    else m_More.RemoveAt(m_More.Count - 1);
                }
                else if (m_HallUse && !float.IsNaN(m_HallNowKey))
                {
                    // not there again, else it would be tried with every other frame
                    int i = (int)math.round(m_HallNowKey / SpotStep) + m_Spots.Length / 2;
                    if (i >= 0 && i < m_Spots.Length) m_Spots[i] = Spot.Broken;
                    m_HasHall = false;
                }
                m_Shape = null;
                m_Allowed = false;
                m_Plan = "";
                m_Lines.RemoveRange(first, m_Lines.Count - first);
                Tell("MOD の内部エラーで、この場所の駅の形を計算できませんでした。始点・終点か設定を変えてください", En("Internal error in the mod: the station layout could not be calculated here. Change the start point, end point, or settings"), TooltipColor.Error);
            }
            if (m_Form != Form.None) m_FormBefore = m_Form;
            m_Verdict.Clear();
            for (int i = first; i < m_Lines.Count; i++) { string said = m_Lines[i].Text; if (!m_Verdict.Exists(l => l.Text == said)) m_Verdict.Add(m_Lines[i]); }      // the same is only said once
            m_Judged = now;
            m_JudgedAt = UnityEngine.Time.frameCount;
            m_JudgedTime = UnityEngine.Time.realtimeSinceStartup;
            m_JudgeTook = (float)(UnityEngine.Time.realtimeSinceStartupAsDouble - began);
            m_Spent += m_JudgeTook;
            Finished();
            if (!m_Waiting) { m_PlanKept = m_Shape != null ? m_Plan : ""; m_NotesKept = Notes; }
        }
        private float m_JudgeTook, m_RestingSince;       // seconds
        private (Entity, float, Entity, float, int, float, string) m_Resting;

        /// <summary>Works the station out between two points and lists what is wrong with it. "afresh": not only a look whether the city has changed. "head": with its hall at the end; false when that is not possible.</summary>
        private bool Judge(bool afresh, TrackPath.Point a, TrackPath.Point b, bool head)
        {
            using var took_ = Timing.Of("one track");
            m_Allowed = false;
            m_Alone = false;
            m_FreeLater = m_Dodged = false;
            m_NoSize = "";
            m_NoHouse = false;
            m_NoRoom.Clear();
            m_Worst.Clear();
            m_Shape = null;
            m_Form = Form.None;
            if (!m_Path.Find(a, b, m_Way, out Entity junction, out TrackPath.Kind worst))
            {
                m_Way.Clear();
                Tell("始点と終点が、なめらかな一続きの線路でつながっていません", En("No smooth track connects the start and the end"), TooltipColor.Error);
                return false;
            }
            float own = m_Path.Half;
            bool deep = !head && m_Role == Role.None && InGround(a, b);
            bool stops = head || m_Role == Role.Lower && m_LowerEnds || m_Role == Role.Upper && m_UpperEnds;
            if (!stops) EndAtNodes(a, b, deep);
            bool cut = stops ? ShortenToHead() : Shorten(deep ? LongestToNode(Settings.Longest) : LongestToJoint(Settings.Longest));
            if (cut && !head && !deep && junction != Entity.Null && !OnWay(junction)) junction = Entity.Null;       // the station ends before it
            float length = 0f;
            foreach (Bezier4x3 c in m_Way) length += MathUtils.Length(c.xz);
            if (length < 5f) { Tell($"長さ {length:0} m（{TrackRules.MinLength:0} m 以上必要）", En($"Length {length:0} m (at least {TrackRules.MinLength:0} m needed)"), TooltipColor.Error); return false; }

            List<V3> points = Points();
            // which tracks are there, and where platforms fit between and beside them
            float extra = m_Site.Extra = HallExtra;
            Survey survey = m_Site.Look(new Alignment(points), out List<Entity> nets, Settings.Neighbours ? Survey.Widest + 20f : 62f, true);
            survey.Extra = extra;
            Building building = Settings.Building;
            bool pair = m_Role != Role.None;
            m_MostTracks = pair ? math.min(building.MostTracks, Survey.TracksForCrossing) : building.MostTracks;
            m_Widest = pair ? math.min(building.Widest, Survey.ForCrossing) : building.Widest;
            List<V3> found = points;
            List<Survey.Run> tracks = TracksOnRails(ref survey, ref points, own, deep);
            bool planned = tracks.Count > 0;
            if (!planned)
            {
                // or as they are now, with the joints at the ends of the station
                Survey joined = m_Site.Look(new Alignment(found), out List<Entity> its, Settings.Neighbours ? Survey.Widest + 20f : 62f);
                joined.Extra = extra;
                List<Survey.Run> there = TracksOnRails(ref joined, ref found, own, deep);
                if (there.Count > 0) { survey = joined; nets = its; tracks = there; points = found; }
            }
            if (tracks.Count > 0 && tracks.Count < building.LeastTracks)
            {
                m_Seen = tracks.Count + " tracks";
                Tell($"このデザインの駅には、線路が {building.LeastTracks} 本以上必要です（今は {tracks.Count} 本）", En($"This design needs at least {building.LeastTracks} tracks (now {tracks.Count})"), TooltipColor.Error);
                return false;
            }
            if (survey.TooManyOwn > 0)
            {
                m_Seen = survey.TooManyOwn + " tracks on one net";
                string whose = m_Role != Role.None ? "クロス駅" : "このデザインの駅", its = m_Role != Role.None ? En("a crossing station") : En("a station of this design");
                Tell($"この線路には {survey.TooManyOwn} 本が並んでいます。{whose}は {m_MostTracks} 本、両端の線路の間 {m_Widest:0} m までです", En($"There are {survey.TooManyOwn} tracks side by side here; {its} can have at most {m_MostTracks}, with at most {m_Widest:0} m between the outer tracks"), TooltipColor.Error);
                return false;
            }
            var missed = new List<Survey.Miss>(survey.Missed);
            List<V3> clicked = points;
            m_Seen = tracks.Count + " tracks";
            m_Site.Floor = null;
            m_Site.Street = null;
            m_Dug = false;
            bool both = tracks.Count == 1 && Settings.BothSides && m_Role == Role.None, narrow = both && !RoomBothSides(new Alignment(points));
            Layout plan = survey.Plan(tracks, Settings.Outside, ref points, tracks.Count == 1 && PlatformLeft(new Alignment(points)), both && !narrow);
            bool forced = plan == null && !Settings.Outside && (plan = survey.Plan(tracks, true, ref points)) != null;     // else no station at all
            if (plan == null)
            {
                if (worst != TrackPath.Kind.Fine) TellKind(worst);
                else if (junction != Entity.Null) TellSwitch();
                else if (tracks.Count == 0) TellUnread(survey, own);
                else Tell($"ホームを置く場所がありません。線路は {m_MostTracks} 本まで、間隔は {Layout.GapMax:0.0} m 以下です。線路の間にホームを置くには、{Layout.GapMin:0.0} m 以上の間隔が必要です",
                    En($"There is no room for a platform. A station can have up to {m_MostTracks} tracks, at most {Layout.GapMax:0.0} m apart. To fit a platform between two tracks, space them at least {Layout.GapMin:0.0} m apart"), TooltipColor.Error);
                return false;
            }
            m_Site.Floor = null;
            m_Classic = Settings.Building != Building.Classic ? null : head || m_Role == Role.Lower ? Settings.Classic.Straight : Settings.Classic;
            m_Shape = new StationShape(Settings.LookMark, points, plan: plan, dress: Bare(m_Classic, false));
            Alignment line = m_Shape.Line;
            Alignment bent = m_Shape.Bent;      // for places of the station; line for looking at what is there
            if (planned || points != clicked || tracks.Count > 2 || plan.Spread != null) survey = m_Site.Look(line, out nets, Site.Reach(plan), planned, plan);     // from the middle of the station now, where the places of the plan are counted from
            float street = 0f, end = 0f;
            bool[] subway = Rail.Kinds(EntityManager, survey, plan, nets);
            bool[] unwired = Rail.Unwired(EntityManager, survey, plan, nets, line);
            bool metro = subway != null && Array.IndexOf(subway, false) < 0;
            m_PlatformTop = StationShape.TopOf(Bare(m_Classic, metro), metro);
            LookDug(line, plan);
            ChooseEntry(line, plan, head);
            if (m_Entry != 0 || m_Dug && m_Classic != null) extra = m_Site.Extra = 0f;
            if (head && m_Dug) { m_NoHead = ("線路が掘割の中にあります", En("the tracks are in a trench")); return false; }
            if (head && (worst != TrackPath.Kind.Fine || line.Length < TrackRules.MinLength || !HeadFits(points, line, plan, out end, out street))) return false;
            m_Head = head;
            if (head) extra = m_Site.Extra = 0f;
            // the hall goes where the player wants it; else into the middle, or where the ground falls away under the tracks to where they are high enough
            FindSpots(line, plan, points);
            FindDoors(line, plan, points);
            DoorPlace door = head || m_Role != Role.None || m_Classic != null ? null : WantedDoor(line, survey);
            m_ByHand = false;
            bool aside = false;     // from the place the player chose
            float moved = 0f;
            Layout half = plan;     // seen from halfway along
            if (head) moved = end;
            else if (door != null) { moved = door.Along; m_ByHand = true; }
            else if (m_HallUse && survey.Locate(N(m_HallNow), out _, out _, out float wanted, 3f) && (m_ByHand = Nearest(wanted, out moved)))
            {
                float free = FreeByHand(line, plan, points, moved);
                if (free != moved) { moved = free; aside = true; }
            }
            if (!m_ByHand && !head && m_Role != Role.Lower) moved = WhereHall(line, plan, points);
            if (!m_ByHand && m_Slope && WhereGround(line, plan, points, moved, out float low)) moved = low;
            if (m_Role == Role.Lower) { moved = 0f; m_ByHand = false; }
            if (m_Role == Role.Upper && !BesideCross(line, plan, points, out moved)) return false;
            bool under = moved != 0f && !head && Beneath(line, moved);
            if (moved != 0f && !head && (under ? UnderTracks(plan, moved) : plan.Moved(moved, OverExtra)) == null) { moved = 0f; m_ByHand = false; door = null; }       // the tracks have changed since
            m_OnGround = OnGround(line, moved);
            if (m_OnGround && (m_Entry = m_SlopeEntry) != 0) extra = m_Site.Extra = 0f;
            if (moved != 0f)
            {
                plan = head ? plan.ToHead(moved) : under ? UnderTracks(plan, moved) : plan.Moved(moved, OverExtra);
                line = new Alignment(points, line.Length / 2f + moved);
                m_Shape = new StationShape(Settings.LookMark, points, plan: plan, at: moved, dress: Bare(m_Classic, false));
                bent = m_Shape.Bent;
                survey = m_Site.Look(line, out nets, Site.Reach(plan), planned, plan);
            }
            int front = 0;
            bool back = false;
            float depth = Walkways.FullDepth;
            m_Prefer = head ? 0 : Towards(line, m_AimNow);
            m_Guessed = false;
            if (m_Prefer != 0 && plan.Tracks.Length == 1 && plan.LeftSide != plan.RightSide) m_Prefer = plan.LeftSide ? -1 : 1;
            m_Allowed = true;
            m_TooLong = false;
            bool ground = Ground(bent, plan, out float? floor);
            m_Form = head ? Form.Head : m_Dug ? Form.Cut : floor != null ? m_ToGround ? Form.Slope : Form.Elevated : m_OnGround ? Form.Slope : ground ? Form.Ground : Form.None;
            Over over = null;
            bool overBack = false;
            int overFront = 0;
            m_OverLack = 0f;
            m_OverHigh = 0f;
            m_OverSides = m_OverAlone = m_OverShort = m_OverOff = m_OverSaid = false;
            m_OverNeeds = default;
            if (m_Allowed && floor != null && !head && m_Role == Role.None && door == null)
            {
                if (m_Classic != null && m_Classic.Turn != 0) m_Site.Extra = Settings.Extra;       // over a street none is turned, so the length counts
                over = FindOver(bent, plan, out float hung, out overFront, out overBack);
                if (over == null) m_OverNeeds = OverNeeds();
                if (over != null) extra = m_Site.Extra; else m_Site.Extra = extra;
                if (over != null) { floor = hung; m_Form = Form.Road; m_Classic = m_Classic?.Straight; }
                if (UnityEngine.Time.frameCount - m_AlongAt < 60) m_Seen += $", {m_Along * 100f:0}% of it over a road along the tracks";
            }
            m_Posts = over != null ? null : Settings.Posts;
            m_Toward = door != null && floor != null && m_Entry == 0 && EndDoor.Middle(plan, m_Posts, door.Side, extra) != null ? door.Side : 0;
            m_Site.Floor = floor;
            m_Bridge = 0f;
            m_Flanks = 0;
            m_NoFlanks = default;
            m_Small = m_Alone = false;
            float? raised = m_Role == Role.Lower && m_Allowed && !head && !m_Dug && !m_OnGround ? floor : null;       // the ground under the lower one of two crossing tracks when that is elevated, too
            StationShape.Hall gates = m_Role == Role.Lower ? NoGates(plan, raised != null || ground && floor == null) : m_Entry != 0 && ground && m_Allowed ? FirstGates(line, bent, plan) : null;
            // the place was chosen for something smaller
            if (raised != null) { floor = null; ground = true; }
            bool noRoom = m_Entry != 0 && gates == null && moved != 0f && math.min(-line.Z0, line.Z1) < LeastSide(points, half, false);
            if (noRoom) Refuse("ホームの端に近すぎて、線路の上の駅舎は建てられません。場所を中央へ寄せてください", En("Too close to the end of the platforms for a hall over the tracks; choose a place nearer the middle"));
            if (m_Classic != null && gates != null && gates.House) m_Ahead = m_Ahead ?? m_Classic.Ahead;
            else if (m_Classic != null) m_Ahead = m_Classic.Ahead;      // for further ones beside the tracks
            // the classic hall over the tracks: as large as there is room for
            bool grand = m_Classic != null && !head && m_Role == Role.None && !m_Dug && ground && floor == null && raised == null && gates == null && !m_NoHouse;
            if (m_Classic != null && !head && gates == null && floor == null && !m_NoHouse) m_Classic = FormOver(plan);
            if (grand) extra = m_Site.Extra = 0f;        // its size does not come from "Hall length"
            bool dug = m_Dug && m_Classic != null && !head && ground && gates == null && !m_NoHouse;
            if ((grand || dug) && Settings.ClassicSize == 4 && m_Classic.Along && GrandHall.CanLie(plan, m_Classic))
            {
                (string ja, string en) = ("「壮大」の駅舎は、線路の上には建てられません。「駅舎の大きさ」を「特大」以下にするか、駅舎が線路の横に建つようにしてください", En("A \"Grand\" hall cannot be built over the tracks. Set \"Building size\" to \"Huge\" or smaller, or have the hall built beside the tracks"));
                m_NoSize = Mod.Japanese ? ja : en;
                Refuse(ja, en);
            }
            Layout wide = plan;
            if (grand && !noRoom && line.Length >= TrackRules.MinLength) wide = WideOver(line, bent, plan);
            else if (dug && !noRoom && line.Length >= TrackRules.MinLength) wide = WideDug(line, bent, plan);
            m_First = new Place(moved, head ? Kind.Head : floor != null ? Kind.Under : gates == null ? Kind.Over : gates.House ? Kind.House : Kind.Gate, (int)math.sign(m_Bridge));
            if (raised == null) FindMore(points, half, Raised);
            if (noRoom) { }
            else if (line.Length >= TrackRules.MinLength && (ground || floor != null) && !m_NoHouse) front = head ? 1 : m_Toward != 0 ? Flanks(bent, plan, out depth) : over != null ? overFront : gates != null ? gates.Front : grand || dug ? SidesOver(bent, wide, out back, out depth) : HighClassic ? SidesHigh(line, bent, plan, floor.Value, out back, out depth) : Sides(bent, plan, out back, out depth);
            if (gates != null) { back = gates.Back; depth = back ? gates.Depth : Walkways.FullDepth; m_Uneven = false; }
            if (over != null) { back = overBack; m_Uneven = false; }
            if (m_Toward != 0) m_Uneven = false;
            if (dug && front != 0) { if (GrandHall.CanLie(plan, m_Classic)) PrepareDug(survey, line, bent, plan, front, ref back, ref depth); else front = 0; }
            else if (m_Dug && front != 0) PrepareCut(survey, bent, plan, front, back);
            if (floor != null) TellOver(over, overFront, back, front);
            m_Alone |= over != null || HighClassic || dug || m_OnGround && m_Classic != null;
            (string, string) noExit = m_NoExit;
            bool uneven = m_Uneven;
            bool more = front != 0 && m_Allowed && raised == null && Further(points, half, Raised, out _);
            if (!more) { m_Bare.Clear(); m_Others.Clear(); m_CutsAt.Clear(); m_FirstWall = 0f; }
            m_NoExit = noExit;
            m_Uneven = uneven;
            float first = line.Z0, last = line.Z1;      // of the first hall's part of the station
            foreach (float c in m_CutsAt) { float z = c - moved; if (z < 0f) first = math.max(first, z); else last = math.min(last, z); }
            // from the start, as the ground is looked at under these columns
            Dress dress = m_Posts != null && (floor != null || raised != null || more && (m_Bare.Count > 0 || m_Others.Exists(o => o.Kind == Kind.Under))) ? new Dress { Posts = m_Posts } : null;
            if (m_Classic != null) (dress ??= new Dress()).Classic = m_Classic;
            else if (Top(metro) is float tall) (dress ??= new Dress()).Top = tall;
            // a long hall under the tracks has more stairs than those in the middle
            bool high = StairsIn && over == null && m_Role == Role.None && (floor != null || more && m_Others.Exists(o => o.Kind == Kind.Under));
            float[] wells = null;
            float? rising = null;
            bool shut = m_Role == Role.Lower && gates != null;
            bool ends = m_Role == Role.Upper && m_UpperEnds && floor != null && front != 0 && !more && HighEndFree(bent, plan);
            StationShape Make(Mall mall, V3[][] passages = null, Cross.Record cross = null)
            {
                using var took_ = Timing.Of("shape");
                var made = new StationShape(Settings.LookMark, points, front, back, plan: plan, depth: depth, floor: m_Banks != null ? m_CutFloor : floor == null ? StationSpec.UsualFloor : floor.Value - line.Origin.Y, ground: floor == null ? null : Feet(bent, plan, floor.Value, first, last, m_Posts, ends: ends, over: over, front: front, back: back), inside: StairsIn || over != null || m_Role == Role.Upper, extra: extra, at: moved,
                more: more ? MoreParts() : null, cuts: more ? m_CutsAt.ToArray() : null, head: head ? street : (float?)null, shut: shut, cross: cross, wall: m_FirstWall, tower: over != null || HighClassic || gates != null || m_Role != Role.None ? 0 : Settings.Tower, towerApart: Shops.Possible, mall: mall, passages: passages, subway: subway, over: over, halt: gates == null || !m_Small ? ((float, float)?)null : (gates.Street, gates.StreetBack), gates: gates == null || m_Small ? ((float, float)?)null : (gates.Street, gates.StreetBack), house: gates != null && gates.House, ahead: m_Ahead, dress: dress, bridge: gates == null ? 0f : m_Bridge, cut: m_Banks, wells: cross == null ? wells : null, rising: cross == null ? rising : null, toward: m_Toward, flanks: m_Flanks, highEnd: ends, raised: raised == null ? null : Feet(bent, plan, raised.Value, first, last, m_Posts, raised: true), unwired: unwired);
                if (cross == null && RearSkew is float skew) made.Spec.Skew = skew;       // else it is in the record
                return made;
            }
            m_Rises = false;
            if (front != 0) m_Shape = high ? Rising.Best((w, r) => { wells = w; rising = r; return Make(null); }, extra, Settings.Escalators, out m_Rises) : Make(null);
            if (front != 0 && over == null && gates == null && m_Toward == 0 && Settings.Mall > 0 && m_Role == Role.None && m_Classic == null) { Mall mall = FindStore(m_Shape); if (mall != null) m_Shape = Make(mall); }
            if (front != 0 && (dress = Extras(m_Shape, survey)) != null) m_Shape = Make(m_Shape.Mall);
            int wings = 0;
            if (front != 0 && WingDoors(m_Shape) is ClassicForm doors) { (dress ??= new Dress()).Classic = doors; m_Shape = Make(m_Shape.Mall); wings = (doors.Right != null ? 1 : 0) + (doors.Left != null ? 1 : 0); }
            if (floor != null && front != 0) Hall(bent, plan);
            if (floor != null && front != 0 && m_Shape.Tower > 0) Legs(bent, plan, floor.Value);
            if (m_Dug && front != 0 && m_Shape.Works) m_Shape = WithFrontDoors(m_Shape);
            if (m_Dug && front != 0) CheckCut(m_Shape);
            else if (floor == null && moved == 0f && front != 0 && extra > 0f && line.Length < ModernStation.Least(m_Shape.Spec))
            {
                float least = math.ceil(ModernStation.Least(m_Shape.Spec));
                Refuse($"この長さの駅舎には {least:0} m 以上の駅が必要です（今は {line.Length:0} m）", En($"A hall this long needs a station of at least {least:0} m (now {line.Length:0} m)"));
                m_TooLong = true;
            }

            string curve = line.Straight || math.abs(line.Radius) > 5000f || line.Radius == 0f ? (Mod.Japanese ? "直線" : En("straight")) : (Mod.Japanese ? $"最小半径 {math.abs(line.Radius):0} m" : En($"tightest radius {math.abs(line.Radius):0} m"));
            string most = cut ? (Mod.Japanese ? "（最大）" : En(" (longest)")) : "";
            Tell($"長さ {line.Length:0} m{most}　{curve}　勾配 {math.abs(line.Slope) * 1000f:0.0} ‰", En($"Length {line.Length:0} m{most}, {curve}, slope {math.abs(line.Slope) * 100f:0.0}%"));
            string height = floor != null ? (Mod.Japanese ? $"{(over != null ? "高架・道路の上" : m_ToGround ? "高架・片側は地上" : "高架駅")}（高さ {m_Above:0.0} m）" : En($"Elevated station{(over != null ? En(" over a road") : m_ToGround ? En(" with one side at ground level") : "")}, {m_Above:0.0} m high")) : m_Dug ? (Mod.Japanese ? $"掘割の駅（最大 {m_Deepest:0.0} m 下）" : En($"In a trench, up to {m_Deepest:0.0} m deep")) : m_OnGround ? (Mod.Japanese ? $"斜面の駅（地上側に駅舎、最大 {m_Above:0.0} m）" : En($"On a slope, hall on the ground-level side, up to {m_Above:0.0} m high")) : ground ? (Mod.Japanese ? "地上駅" : En("On the ground")) : "－";
            string cars = TrainLengths.Guide(line.Length, metro);
            Tell(cars, cars);
            string sides = wings == 0 ? "" : Mod.Japanese ? (wings == 1 ? " ＋ 側面" : " ＋ 両側面") : wings == 1 ? En(", plus one side") : En(", plus both sides");
            string exits = front == 0 ? "－" : head ? (Mod.Japanese ? "正面" : En("Front")) : m_Toward != 0 ? (Mod.Japanese ? "交差する道路の側" + (m_Flanks == 0 ? "" : m_Flanks == 1 ? " ＋ 側面" : " ＋ 両側面") : En("Facing the crossing road") + (m_Flanks == 0 ? "" : m_Flanks == 1 ? En(", plus one side") : En(", plus both sides"))) : back ? (Mod.Japanese ? "両側" : En("Both sides")) : Mod.Japanese ? "片側" : En("One side");
            m_Plan = $"PlanKind\t{height}\nPlanLength\t{line.Length:0} m\nPlanCurve\t{curve}{(Mod.Japanese ? $" ／ {math.abs(line.Slope) * 1000f:0.0} ‰" : $" / {math.abs(line.Slope) * 100f:0.0}%")}\nPlanPlatforms\t"
                + (Mod.Japanese ? $"{plan.Platforms.Length} 面 {plan.Served} 線" : En($"{plan.Platforms.Length} (tracks: {plan.Served})")) + $"\nPlanTrains\t{TrainLengths.Short(line.Length, metro)}\nPlanHall\t{(gates != null ? FirstName(gates.House) : "")}{(!head ? Beside(moved) : Mod.Japanese ? "線路の先（行き止まり）" : En("Beyond the track ends (terminus)"))}{OtherPlaces()}{(m_Shape.Tower == 0 ? "" : Mod.Japanese ? $" ＋ 上に {m_Shape.Tower} 階のビル{(m_Shape.TowerApart ? "（" + Sold(m_Shape.Tower) + "）" : "")}" : En($", {m_Shape.Tower}-story building above{(m_Shape.TowerApart ? En($" ({Sold(m_Shape.Tower)})") : "")}"))}{(m_Shape.Mall == null ? "" : Mod.Japanese ? $" ＋ {BesideName(m_Shape.Mall)}" : En($", {BesideName(m_Shape.Mall)}"))}\nPlanExits\t{exits}{sides}{OtherExits()}";
            if (head) Tell("行き止まりの駅：線路の先に駅舎を建てます（階段なしで乗れます）", En("Terminus: the hall is built beyond the track ends, so passengers board without stairs"), TooltipColor.Success);
            else if (aside) Tell($"選んだ場所には道路や建物があるので、駅舎は一番近い空いた所（{Beside(moved)}）に置きます", En($"A road or building is in the way at the place you chose, so the hall goes to the nearest free place ({Beside(moved)})"), TooltipColor.Success);
            else if (moved != 0f && !m_ByHand && m_OnGround) Tell($"駅舎は、線路が地面に近い所（{Beside(moved)}）に置きます", En($"The hall goes where the track is close to the ground ({Beside(moved)})"), TooltipColor.Success);
            else if (moved != 0f && !m_ByHand && floor == null) Tell($"駅舎は、カーブと坂がゆるやかな所（{Beside(moved)}）に置きます", En($"The hall goes where curves and slopes are gentle ({Beside(moved)})"), TooltipColor.Success);
            if (subway != null && !metro) Tell("鉄道と地下鉄の両方が止まる駅になります", En("Both railway and subway trains will stop here"), TooltipColor.Success);
            if (narrow) Tell("線路の片側に道路や建物があるので、ホームは片側だけにします", En("A road or building is on one side of the track, so platforms go on one side only"), TooltipColor.Warning);
            else if (plan.TwoSided) Tell("線路の両側にホームを置きます。路線の停留所は、上りと下りで別々のホームを選べます", En("Platforms will be built on both sides of the track. When you set a line's stops, you can choose a different platform for each direction"));
            if (forced) Tell("線路の間にホームを置けないので、外側に置きます", En("There is no room for a platform between the tracks, so the platforms go on the outside"));
            int through = plan.Tracks.Length - plan.Served;
            string kindJa = floor != null ? "高架駅　" : m_Dug ? "掘割の駅　" : m_OnGround ? "斜面の駅　" : ground ? "地上駅　" : "", kindEn = floor != null ? En("Elevated, ") : m_Dug ? En("In a trench, ") : m_OnGround ? En("On a slope, ") : ground ? En("On the ground, ") : "";
            Tell(kindJa + $"ホーム {plan.Platforms.Length} 面 {plan.Served} 線" + (through > 0 ? $"（ほかに通過する線路 {through} 本）" : ""), kindEn + En($"{plan.Platforms.Length} platform(s) for {plan.Served} track(s)") + (through > 0 ? En($", plus {through} track(s) passing through") : ""));
            string tooShort = line.Length >= TrackRules.MinLength ? TrainLengths.TooShort(line.Length, metro) : null;
            if (tooShort != null) Tell(tooShort, tooShort, TooltipColor.Warning);
            foreach ((TrackProblem problem, float at, float value) in TrackRules.Check(line, line.Length, TrackRules.Least(plan))) if (!head || problem != TrackProblem.HallTooTight && problem != TrackProblem.HallTooSteep) Refuse(problem, value, TrackRules.Least(plan));
            ShowWorst(line, math.max(Survey.Half(plan), own + 1.5f), TrackRules.Places(line, line.Length, TrackRules.Least(plan), !head));
            TellWorst();
            CheckThin(line, plan, math.max(Survey.Half(plan), own + 1.5f));
            if (worst != TrackPath.Kind.Fine) { m_Allowed = false; TellKind(worst); }
            if (junction != Entity.Null || m_Site.Switches(survey, plan, nets, m_Path)) { m_Allowed = false; TellSwitch(); }
            if (survey.InTheWay(plan, out float crossing, out bool outer))
            {
                crossing -= line.Mid;
                bool nearEnd = math.abs(crossing) > line.Length / 6f;
                bool inside = outer && Settings.Outside && Array.Exists(plan.Platforms, p => p.Island);      // without the platforms outside there still is a station
                string ja = nearEnd ? (crossing < 0f != m_Turned ? "始点側" : "終点側") : "中央付近", en = nearEnd ? (crossing < 0f != m_Turned ? En("toward the start point") : En("toward the end point")) : En("near the middle");
                Tell($"注意：{ja}で、駅に入らない別の線路がホームに重なります（列車が突き抜けます）。" + (inside ? "駅をずらすか「外側にもホームを置く」をオフに" : "駅をずらすか、その線路を離してください"),
                    En($"Note: {en}, a track that is not part of the station overlaps a platform (its trains would pass through it). ") + (inside ? En("Move the station or turn off \"Add outer platforms\"") : En("Move the station, or move that track away")), TooltipColor.Warning);
            }
            foreach (Survey.Miss m in missed) TellMissed(m);
            if (extra > 0f && !grand && !dug && (m_TooLong || front == 0 && line.Length >= TrackRules.MinLength)) Tell("「駅舎の長さ」を短くすると、建てられることがあります", En("Reducing \"Hall length\" may let you build here"), TooltipColor.Warning);
            if (head) Tell("出入口：線路の先の正面（広場の小道を歩道や道路につなぐと乗客が来ます）", En("Entrance: at the front, beyond the track ends (connect the plaza path to a sidewalk or road so passengers can reach the station)"));
            else if (gates != null) Tell("出入口の前の小道の先を、歩道や道路につなぐと乗客が来ます", En("Connect the end of the path in front of the entrance to a sidewalk or road so passengers can reach the station"));
            else if (front != 0 && m_Toward != 0 && m_Flanks != 0) Tell($"出入口：交差する道路の側（駅舎の端）と、駅舎の側面 {m_Flanks} か所", En("Entrances at the end of the hall facing the crossing road, and on ") + (m_Flanks == 1 ? En("one side") : En("both sides")));
            else if (front != 0 && m_Toward != 0) Tell("出入口：交差する道路の側（駅舎の端）", En("Entrance at the end of the hall, facing the crossing road"));
            else if (front != 0 && !back) Tell("出入口：片側だけ（反対側は" + m_NoExit.Item1 + "）", En("An entrance on one side only (other side: ") + m_NoExit.Item2 + En(")"));
            else if (front != 0 && depth < Walkways.FullDepth) Tell($"出入口：両側（反対側は道路が近いので、広場の奥行きを {depth:0.0} m に狭めます）", En($"Entrances on both sides (a road is close on the other side, so the plaza there is only {depth:0.0} m deep)"));
            else if (front != 0) Tell("出入口：両側（小道の先を歩道や道路につなぐと乗客が来ます）", En("Entrances on both sides (connect the end of each path to a sidewalk or road so passengers can reach the station)"));
            else m_Allowed = false;
            if (m_Fixed && Settings.ToStreet && m_Classic == null && m_AimNow.Look == 0 && m_Toward == 0 && floor != null && over == null && front != 0 && m_Role == Role.None) Tell("交差する道路に向けた出入口は付けられないので、線路の脇に付けます" + (NoDoors.Ja == null ? "" : "：" + NoDoors.Ja), En("The entrance cannot face the crossing road, so it goes beside the tracks") + (NoDoors.En == null ? "" : En(": ") + NoDoors.En), TooltipColor.Warning);
            if (front != 0 && m_Toward == 0 && (m_Shape.Mall != null ? m_Site.ToRoad(m_LotFront, m_LotAway, true) : over != null ? OverToRoad(m_Shape) : ModernStation.IsTurned(m_Shape.Spec, front) ? QuarterToRoad(m_Shape.Spec, bent, front) : gates != null ? m_Site.GateToRoad(bent, plan, front, gates.House ? ModernStation.OutOf(m_Shape.Spec) : 0f) : head ? m_Site.ToRoad(m_HeadFront, m_HeadAway, true) : grand || dug ? RoadOver(bent, dug ? m_Shape.Plan : wide, front) : m_Shape.Spec.Flank is Flank flank ? RoadHigh(bent, plan, front, flank, floor ?? 0f) : m_Site.ToRoad(bent, plan, front, true)) > StreetReach) Tell("注意：駅前広場のすぐそば（8 m 以内）に道路がありません。電気と水道は道路から来るので、後で道路を寄せてください", En("Note: no road within 8 m of the station plaza; electricity and water come from roads, so build a road nearby later"), TooltipColor.Warning);
            if (back && m_Uneven) Tell("注意：反対側の出入口は地面との段差が大きめです。作った後に地面をならしてください", En("Note: there is a large step between the ground and the entrance on the other side; level the ground after building"), TooltipColor.Warning);
            if (line.Length >= TrackRules.MinLength && m_Site.UnderStation(bent, plan, !head && gates == null && !grand && !dug)) Tell("注意：建物と重なっています", En("Note: it overlaps a building"), TooltipColor.Warning);
            if (!m_Fixed && m_Allowed && m_Shape.Works && !m_Looking)
            {
                // the same before the end is chosen, so that a click does not find something new; when that takes long, only once the cursor rests
                if (m_Rests || m_MetTook < MostMeeting) TellMet(Meet(m_Shape), tracks.Count > 2);
                else m_Looking = Near(line, 60f).Count > 0;
            }
            if (m_Fixed && m_Allowed && m_Shape.Works)
            {
                (Crossing.Why Why, float More) met = Meet(m_Shape);
                TellMet(met, tracks.Count > 2);
                if (m_Allowed && m_Role == Role.Upper)
                {
                    Cross.Record cross = JoinCross(m_Shape, dress, r => Make(null, null, r));
                    if (cross == null) return false;
                    if (Settings.Escalators && cross.Stairs.Count > 0) (dress ??= new Dress()).Moving = KeepTo();        // on the stairs between the platforms
                    m_Shape = Make(null, null, cross);
                }
                else if (m_Allowed && Settings.Links && m_Classic == null && over == null && gates == null && !m_Dug && m_Toward == 0)
                {
                    List<V3[]> links = FindLinks(m_Shape, m_Now);
                    TellLinks();
                    if (links.Count > 0) { KeepClear(m_Shape, dress, links); m_Shape = Make(m_Shape.Mall, links.ToArray()); }
                }
            }
            if (shut && front != 0) Lowers(plan, line, () => Make(null));
            if (front != 0) m_Plan += ExtrasText();
            CheckForm();
            return true;
        }

        /// <summary>A track beside that the player may have expected to be part of the station.</summary>
        private void TellMissed(Survey.Miss m)
        {
            string v = $"{math.abs(m.Value):0.0} m";
            bool ends = math.abs(m.Z) > 27f + m_Site.Extra, start = m.Z < 0f != m_Turned;
            string where = !ends ? "中央付近で" : start ? "始点側で" : "終点側で", place = !ends ? En("near the middle") : start ? En("toward the start point") : En("toward the end point");
            (string ja, string en) = m.Why switch
            {
                Survey.Why.Higher => ($"高さが {v} 違います（{Survey.Uneven:0.0} m まで）", En($"its height differs by {v} (at most {Survey.Uneven:0.0} m)")),
                Survey.Why.Ends => ("駅の端まで続いていないか、途中で高さや向きが変わります", En("it does not run along the whole station, or its height or direction changes")),
                Survey.Why.TooMany => ($"{(m_Role != Role.None ? "クロス駅" : Settings.Building.MostTracks < Layout.MostTracks || Settings.Building.Widest < Survey.Widest ? "この駅舎" : "1 つの駅")}は、線路 {m_MostTracks} 本、両端の線路の間 {m_Widest:0} m までです（こちら側の {m.Value:0} 本を外しました）", En($"{(m_Role != Role.None ? En("a crossing station") : En("a station"))} can have at most {m_MostTracks} tracks, with at most {m_Widest:0} m between the outer tracks ({m.Value:0} track(s) on this side left out)")),
                Survey.Why.TooWide => ($"{where}間隔が {v} に広がります（中央で {Layout.GapMax:0.0} m、ほかで {Survey.MostGap:0} m まで）", En($"the gap widens to {v} {place} (at most {Layout.GapMax:0.0} m in the middle, {Survey.MostGap:0} m elsewhere)")),
                Survey.Why.TooNarrow => ($"{where}間隔が {v} しかありません（中央で {Layout.GapMin:0.0} m、端で {Survey.LeastGap:0.0} m 以上必要）", En($"the gap is only {v} {place} (at least {Layout.GapMin:0.0} m needed in the middle, {Survey.LeastGap:0.0} m at the ends)")),
                _ => ($"{where}間隔の変わり方が急すぎます", En($"the gap changes too quickly {place}")),
            };
            Tell("隣の線路は駅に含められません：" + ja, En("The adjacent track can't be included in the station: ") + en, TooltipColor.Warning);
        }

        private int m_MostTracks;               // of a station with the chosen building
        private float m_Widest;
        private bool m_TooLong;                 // refused for something a shorter hall may not have
        private (string, string) m_NoExit;      // why there is none on the other side
        private bool m_Uneven;                  // the ground there is higher or lower than the foot of the stairs

        /// <summary>Which side gets the square to the street: 1 right, -1 left, 0 = there is no room on either. depth: of the square on the other side.</summary>
        private int Sides(Alignment line, Layout plan, out bool back, out float depth)
        {
            depth = Walkways.FullDepth;
            m_Uneven = false;
            Site.Thing right = m_Site.OnSquare(line, plan, 1), left = m_Site.OnSquare(line, plan, -1);
            back = false;
            if (right != Site.Thing.Nothing && left != Site.Thing.Nothing)
            {
                if (m_FreeLater) { depth = Walkways.FullDepth; return Nearer(line, plan); }      // as in Clear
                bool road = right == Site.Thing.Road || left == Site.Thing.Road;
                if (road && RefuseOver()) return 0;
                Tell(road ? "駅前広場（16 m × 8 m）の場所に道路や線路があります。位置をずらすか、道路を離してください" : "駅前広場（16 m × 8 m）の場所に建物があります。位置をずらしてください",
                    road ? En("A road or track is in the way of the station plaza (16 m × 8 m); move the station or move the road away") : En("A building is in the way of the station plaza (16 m × 8 m); move the station"), TooltipColor.Error);
                return 0;
            }
            int front = right != Site.Thing.Nothing ? -1 : left != Site.Thing.Nothing ? 1 : m_Prefer != 0 ? m_Prefer : Nearer(line, plan);
            if (m_Prefer != 0 && front != m_Prefer && !m_Guessed)
            {
                bool street = (m_Prefer > 0 ? right : left) == Site.Thing.Road;
                TellNotThere(street ? "駅前広場（16 m × 8 m）の場所に道路や線路があります" : "駅前広場（16 m × 8 m）の場所に建物があります", street ? En("a road or track is in the way of the station plaza (16 m × 8 m)") : En("a building is in the way of the station plaza (16 m × 8 m)"));
            }
            if ((front > 0 ? left : right) != Site.Thing.Nothing)
            {
                // a street near by: a shallower square will do, only the front one has to have its full size
                depth = math.floor(m_Site.Depth(line, plan, -front) * 10f + 0.01f) / 10f;
                if (depth < Walkways.LeastDepth) { depth = Walkways.FullDepth; m_NoExit = ("道路や線路が近すぎます", En("a road or track is too close")); return front; }
                if (m_Site.Built(line, plan, -front, depth)) { depth = Walkways.FullDepth; m_NoExit = ("建物があります", En("a building is in the way")); return front; }
            }
            if (m_Site.Floor != null || m_Site.Street != null || m_OnGround)
            {
                float here = OffGround(line, plan, front, Walkways.FullDepth);
                if (here > 2f && m_Site.Floor == null) { Tell($"駅前広場の場所の地面に {here:0.0} m の段差があります（2 m まで）。地面をならすか、位置をずらしてください", En($"The ground at the station plaza has a height difference of {here:0.0} m (2 m at most); level it or move the station"), TooltipColor.Error); return 0; }
                if (here > 2f) { Tell($"駅前広場の場所の地面が、駅舎の床と {here:0.0} m ずれています。地面をならすか、位置をずらしてください", En($"The ground at the station plaza and the hall floor differ in height by {here:0.0} m; level the ground or move the station"), TooltipColor.Error); return 0; }
            }
            float off = OffGround(line, plan, -front, depth);     // the ground is made level on the front side only
            back = off <= 2f;
            m_Uneven = off > 1f;
            if (!back) { depth = Walkways.FullDepth; m_NoExit = ($"地面との段差が {off:0.0} m あります。ならすと付けられます", En($"the ground height differs by {off:0.0} m; it can be added once the ground is level")); }
            return front;
        }

        private const float StreetReach = 8.4f;     // the game joins a building to a street this near to the front of its lot

        /// <summary>The better side for the front: a street within reach brings electricity and water, else whatever is nearer.</summary>
        private int Nearer(Alignment line, Layout plan)
        {
            bool right = m_Site.ToRoad(line, plan, 1, true) <= StreetReach, left = m_Site.ToRoad(line, plan, -1, true) <= StreetReach;
            if (right != left) return right ? 1 : -1;
            return m_Site.ToRoad(line, plan, 1) <= m_Site.ToRoad(line, plan, -1) ? 1 : -1;
        }

        /// <summary>How much higher or lower than the foot of the stairs the ground of a square is.</summary>
        private float OffGround(Alignment line, Layout plan, int side, float depth)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return 0f;
            float worst = 0f;
            foreach (float x in new[] { plan.SquareX0, plan.SquareX0 + depth })
                foreach (float z in m_Site.Gate ? new[] { -Walkways.LotWidth * 4f, Walkways.LotWidth * 4f } : m_Site.Floor == null ? new[] { StairEnd + m_Site.Extra, Walkways.SquareZ1(false, m_Site.Extra) } : new[] { Walkways.SquareZ0(true, m_Site.Extra), Walkways.SquareZ1(true, m_Site.Extra) })
                {
                    float3 p = F(StationShape.ToMap(line, line.Map(new V3(side * x, 0f, z))));
                    if (m_Site.Floor != null) p.y = m_Site.Floor.Value;
                    else if (m_Site.Street != null) p.y = side > 0 ? m_Site.Street.Value.Right : m_Site.Street.Value.Left;
                    worst = math.max(worst, math.abs(TerrainUtils.SampleHeight(ref heights, p) - p.y));
                }
            return worst;
        }

        /// <summary>Does the way that is left go over this node, or end at it?</summary>
        private bool OnWay(Entity node)
        {
            float3 at = EntityManager.GetComponentData<Game.Net.Node>(node).m_Position;
            foreach (Bezier4x3 c in m_Way) if (MathUtils.Distance(c, at, out _) < 3f) return true;
            return false;
        }

        /// <summary>Moves the end back so that the station is not longer than allowed.</summary>
        private bool Shorten(float longest)
        {
            float left = longest;
            for (int i = 0; i < m_Way.Count; i++)
            {
                float l = MathUtils.Length(m_Way[i].xz);
                if (l <= left) { left -= l; continue; }
                var part = new Bounds1(0f, 1f);
                MathUtils.ClampLength(m_Way[i].xz, ref part, left);
                m_Way[i] = MathUtils.Cut(m_Way[i], part);
                m_Way.RemoveRange(i + 1, m_Way.Count - i - 1);
                if (left < 0.05f && i > 0) m_Way.RemoveAt(i);
                return true;
            }
            return false;
        }

        private void Refuse(TrackProblem problem, float value, float least)
        {
            m_Allowed = false;
            switch (problem)
            {
                case TrackProblem.TooShort: Tell($"短すぎます（{TrackRules.MinLength:0} m 以上必要）", En($"Too short (at least {TrackRules.MinLength:0} m needed)"), TooltipColor.Error); break;
                case TrackProblem.TooLong: Tell($"長すぎます（{TrackRules.MaxLength:0} m まで）", En($"Too long (at most {TrackRules.MaxLength:0} m)"), TooltipColor.Error); break;
                case TrackProblem.TooTight: Tell($"カーブが急すぎます（半径 {value:0} m、{least:0} m 以上必要" + (least > TrackRules.MinRadius ? "。幅の広い駅ほど、ゆるいカーブが必要です）" : "）"), En($"Curve too tight (radius {value:0} m, at least {least:0} m needed{(least > TrackRules.MinRadius ? En("; wider stations need gentler curves") : "")})"), TooltipColor.Error); break;
                case TrackProblem.TooSteep: Tell($"坂が急すぎます（{value * 1000f:0} ‰、{TrackRules.MaxSlope * 1000f:0} ‰ まで）", En($"Too steep ({value * 100f:0.0}%, at most {TrackRules.MaxSlope * 100f:0.0}%)"), TooltipColor.Error); break;
                case TrackProblem.HallTooTight: Tell($"駅舎の下のカーブが急すぎます（半径 {value:0} m、{TrackRules.HallMinRadius:0} m 以上必要）", En($"Curve too tight under the hall (radius {value:0} m, at least {TrackRules.HallMinRadius:0} m needed)"), TooltipColor.Error); break;
                case TrackProblem.HallTooSteep: Tell($"駅舎の下の坂が急すぎます（{value * 1000f:0} ‰、{TrackRules.HallMaxSlope * 1000f:0} ‰ まで）", En($"Too steep under the hall ({value * 100f:0.0}%, at most {TrackRules.HallMaxSlope * 100f:0.0}%)"), TooltipColor.Error); break;
            }
        }

        /// <summary>
        /// On the ground (true) or on a viaduct ("floor": height of its hall's floor on the map)? Neither when the station cannot stand
        /// here; what is wrong is told. The hall in the middle decides; towards the ends the ground may come near the tracks.
        /// </summary>
        private bool Ground(Alignment line, Layout plan, out float? floor)
        {
            floor = null;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return true;
            if (m_Dug) { m_ToGround = false; return InCutting(line, plan); }
            if (m_OnGround) return GroundOfSlope(ref heights, line, plan);
            Profile(ref heights, line, plan, out float off, out float high, out float low, out m_ToGround);
            m_Seen += $", ground {off:+0.0;-0.0} m from the track, beside it {low:0.0} to {high:0.0} m";
            if (math.abs(off) > MaxOffGround)
            {
                if (line.Length < TrackRules.MinLength) return false;
                // the hall's floor is level with the highest ground in it, so that nothing comes up through it
                HallGround(ref heights, line, plan, 0f, out float top, out float bottom);
                float above = line.Origin.Y - top;
                bool moved = line.Mid != 0f;
                if (off > MaxOffGround || high > MaxOffGround)
                    Refuse($"線路の周りに、線路より {math.max(off, high):0.0} m 高い地面があります。高架と掘割にまたがる駅は作れないので、地面をならすか、場所をずらしてください", En($"In some places, the ground beside the track is {math.max(off, high):0.0} m higher than the track. A station cannot be both elevated and in a trench, so level the ground or choose another location"));
                else if (above < Viaduct.Least && m_Highest >= Viaduct.Least && m_Role != Role.Lower)
                    Refuse($"線路が中央で低く、十分に高い所（{Viaduct.Least:0.0} m 以上）には駅舎を置けません。その場所の地面をならすか、駅を高い側へ延ばしてください",
                        En($"The track is low in the middle, and there is no room for the hall where the track is high enough ({Viaduct.Least:0.0} m or more). Level the ground there or extend the station toward the higher side"));
                else if (above < Viaduct.Least && m_Highest > above + 0.1f && m_Role != Role.Lower)
                    Refuse($"線路が一番高い所でも地面から {m_Highest:0.0} m しかありません（高架駅は {Viaduct.Least:0.0} m 以上の所が必要。地上駅は全体が {MaxOffGround:0.0} m 以内）", En($"Even at its highest, the track is only {m_Highest:0.0} m above the ground (an elevated station needs at least {Viaduct.Least:0.0} m somewhere; a ground station must stay within {MaxOffGround:0.0} m everywhere)"));
                else if (above < Viaduct.Least)
                    Refuse($"線路が中央で地面から {math.max(above, 0f):0.0} m しかありません（高架駅は {Viaduct.Least:0.0} m 以上、地上駅は全体が {MaxOffGround:0.0} m 以内）", En($"In the middle the track is only {math.max(above, 0f):0.0} m above the ground (at least {Viaduct.Least:0.0} m for an elevated station; within {MaxOffGround:0.0} m everywhere for a ground station)"));
                else if (above > Viaduct.Most)
                    Refuse($"線路が高すぎます（中央で地面から {above:0.0} m、{Viaduct.Most:0} m まで）", En($"The track is too high ({above:0.0} m above the ground in the middle, at most {Viaduct.Most:0} m)"));
                else if (m_Role != Role.Lower && top - bottom > UnevenHall && (m_TooLong = true))
                    Refuse($"中央の駅舎が建つ場所の地面に {top - bottom:0.0} m の高低差があります（{UnevenHall:0.0} m まで）。ならしてください", En($"The ground where the hall stands in the middle varies in height by {top - bottom:0.0} m (at most {UnevenHall:0.0} m); level it"));
                else if (Narrow(plan, out float gap))
                    Refuse($"高架駅では、間にホームを置く線路どうしは {IslandGap:0.0} m 以上離れている必要があります（今は {gap:0.0} m）", En($"At an elevated station, tracks with a platform between them must be at least {IslandGap:0.0} m apart (now {gap:0.0} m)"));
                else if (m_Role == Role.Lower)
                {
                    // nothing of it is on the ground but its columns
                    if (m_ToGround) Refuse("駅の範囲が、地上と高架にまたがっています（全体が地上か、全体が高架の所だけ対応しています）", En("the track within the station is partly at ground level and partly elevated (it must be entirely one or the other)"));
                    m_Above = above;
                    floor = top;
                }
                else
                {
                    // a low viaduct leaves little room for the hall: its floor goes down for that, and the game levels the ground to it.
                    // Not with the stairs outside, whose first steps would be in the earth
                    float room = above + ModernStation.Deck(line, m_Site.Extra), lack = ModernStation.GoodRoom - room;
                    float dig = StairsIn ? math.clamp(lack, 0f, MostDig) : 0f;
                    // both what is above it and its walls, which go down to 1.6 m, have to be enough for that
                    m_HallMayRise = m_Role == Role.Upper && StairsIn ? math.min(math.min(1.5f - (top - bottom), -lack), above - Viaduct.Least) : 0f;
                    float rise = m_Role == Role.Upper ? math.clamp(m_HallRise, 0f, math.max(0f, m_HallMayRise)) : 0f;
                    m_Above = above;
                    floor = top - dig + rise;
                    m_Seen += $", elevated, {room:0.00} m under the viaduct, floor {rise - dig:+0.00;-0.00} m";
                    if (dig >= 0.05f) Tell($"線路が低めなので、1 階の床を地面より {dig:0.0} m 下げて天井の高さを確保します", En($"The track is fairly low, so the ground floor of the hall is set {dig:0.0} m below the ground to give enough headroom"));
                    else if (lack > 0.2f) Tell($"注意：1 階の天井が低くなります（約 {room:0.0} m）。「階段を建物の中に入れる」をオンにすると、床を下げて高くできます", En($"Note: the ground floor will have a low ceiling (about {room:0.0} m); turn on \"Stairs inside the station hall\" to lower the floor for more headroom"), TooltipColor.Warning);
                    if (moved && !m_ByHand && m_Dodged && RearSkew == null) Tell($"道路や建物を避けて、駅舎は一番近い空いた所（{Beside(-line.Mid)}）に置きます", En($"To avoid a road or building, the hall goes to the nearest free place ({Beside(-line.Mid)})"), TooltipColor.Success);
                    else if (moved && !m_ByHand)
                    {
                        bool toEnd = line.Mid < 0f;
                        Tell($"駅舎は、線路が十分に高い{(toEnd ? "終点" : "始点")}側（中央から {math.abs(line.Mid):0} m）に置きます", En($"The hall goes where the track is high enough, {math.abs(line.Mid):0} m from the middle toward the {(toEnd ? En("end point") : En("start point"))}"), TooltipColor.Success);
                    }
                    Tell($"高架駅：線路は{(moved ? "駅舎の所" : "中央")}で地面から {above:0.0} m", En($"Elevated station: the track is {above:0.0} m above the ground {(moved ? En("at the hall") : En("in the middle"))}"));
                }
                return false;
            }
            if (high > UnevenGround || low < -UnevenGround)
            {
                Tell($"注意：線路の脇の地面がでこぼこです（最大 +{high:0.0} m ／ {low:0.0} m）。作った後にならすときれいに見えます",
                    En($"Note: the ground beside the track is uneven (up to +{high:0.0} m / {low:0.0} m); level it after building for a better look"), TooltipColor.Warning);
            }
            return true;
        }

        /// <summary>The ground along the whole station: "off" under the tracks, from the highest "high" to the lowest "low" beside them, all from the track's height.</summary>
        private static void Profile(ref TerrainHeightData heights, Alignment line, Layout plan, out float off, out float high, out float low, out bool toGround)
        {
            off = high = low = 0f;
            toGround = false;
            int n = (int)math.ceil(line.Length / 4f);
            var beside = new List<float> { -11f - plan.Shift, 11f + plan.Shift };
            foreach (Layout.Platform p in plan.Platforms) beside.Add(p.Middle);
            for (int i = 0; i <= n; i++)
            {
                float z = line.Z0 + line.Length * i / n, here = 0f;
                foreach (float x in plan.Tracks) { float d = EarthOver(ref heights, line, x, z); if (math.abs(d) > math.abs(here)) here = d; }
                if (math.abs(here) > math.abs(off)) off = here;
                toGround |= math.abs(here) <= MaxOffGround;
                foreach (float x in beside) { float d = EarthOver(ref heights, line, x, z); high = math.max(high, d); low = math.min(low, d); }
            }
        }

        private static float EarthOver(ref TerrainHeightData heights, Alignment line, float x, float z)
            => TerrainUtils.SampleHeight(ref heights, F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z))))) - StationShape.ToMap(line, line.Map(new V3(0f, 0f, z))).Y;

        /// <summary>The highest and the lowest ground where a hall around z would stand.</summary>
        private void HallGround(ref TerrainHeightData heights, Alignment line, Layout plan, float z, out float top, out float bottom)
        {
            top = float.MinValue;
            bottom = float.MaxValue;
            float hall = Viaduct.HallX(plan);
            for (int i = 0; i <= 8; i++)
                for (int j = 0; j <= 6; j++)
                {
                    float y = TerrainUtils.SampleHeight(ref heights, F(StationShape.ToMap(line, line.Map(new V3(hall * (i / 4f - 1f), 0f, z + Viaduct.End(m_Site.Extra) * (j / 3f - 1f))))));
                    top = math.max(top, y);
                    bottom = math.min(bottom, y);
                }
        }

        /// <summary>
        /// How far from halfway along the station the hall goes, towards the end (+) or the start (-): the nearest place where it can stand
        /// under the tracks. 0 as well when there is none, or none is needed because the station is on the ground. "line": counted from its middle.
        /// </summary>
        private float WhereHall(Alignment line, Layout plan, List<V3> points)
        {
            const float step = 2f;
            m_Highest = float.MinValue;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated || line.Length < TrackRules.MinLength) return 0f;
            Profile(ref heights, line, plan, out float off, out _, out _, out _);
            if (m_Dug || math.abs(off) <= MaxOffGround)
            {
                if (!Bends(line, 0f) && (!m_Dug || LookDugAt(ref heights, line, plan, 0f) == Spot.Fine)) return 0f;
                float least = FirstSide(points, plan, false);
                for (float d = step; line.Length / 2f - d >= least; d += step) foreach (float z in new[] { d, -d }) if (Look(ref heights, line, plan, false, least, z) == Spot.Fine) return z;
                return 0f;
            }
            float limit = math.floor((line.Length / 2f - Viaduct.End(m_Site.Extra) - 3f) / step) * step, spare = float.NaN;
            for (float d = 0f; d <= math.max(limit, 0f); d += step)
                foreach (float z in d == 0f ? new[] { 0f } : new[] { d, -d })
                {
                    float under = -EarthOver(ref heights, line, 0f, z);
                    if (under < Viaduct.Least) { m_Highest = math.max(m_Highest, under); continue; }     // no need to look closer
                    if (!float.IsNaN(spare) && !StairsIn && line.Length / 2f - d < StairsNeed(line, z, Viaduct.Least)) continue;       // the stairs do not fit here either
                    HallGround(ref heights, line, plan, z, out float top, out float bottom);
                    float above = StationShape.ToMap(line, line.Map(new V3(0f, 0f, z))).Y - top;
                    m_Highest = math.max(m_Highest, above);
                    if (above < Viaduct.Least || above > Viaduct.Most || top - bottom > UnevenHall || Bends(line, z)) continue;
                    if (z != 0f && plan.Spread != null) { Layout there = UnderTracks(plan, z); if (there == null || Narrow(there, out _)) continue; }
                    if (StairsIn || line.Length / 2f - d >= StairsNeed(line, z, above))
                    {
                        float least = LeastSide(points, plan, true);
                        return FreeHall(ref heights, line, plan, points, z, limit, at => { TerrainHeightData h = m_Terrain.GetHeightData(); return Look(ref h, line, plan, true, least, at) == Spot.Fine; });
                    }
                    if (float.IsNaN(spare)) spare = z;
                }
            return float.IsNaN(spare) ? 0f : spare;       // Hall tells what helps
        }

        private static bool Bends(Alignment line, float z)
        {
            for (float d = -TrackRules.HallHalf; d <= TrackRules.HallHalf; d += 2f)
                if (math.abs(line.Curvature(z + d)) * TrackRules.HallMinRadius > 1f || math.abs(line.Grade(z + d)) > TrackRules.HallMaxSlope) return true;
            return false;
        }

        private float m_Highest;     // the track over the ground, where that is most
        private bool m_ToGround;     // the ground comes up to the tracks of this elevated station somewhere
        private const float MostDig = 1f;
        private float m_Above;       // the track over the ground in the middle
        private const float UnevenHall = 1.2f;      // the hall's base reaches 1.6 m down, and the game levels the ground there
        private const float IslandGap = 9.9f;       // room for stairs between two viaducts

        private static bool Narrow(Layout plan, out float gap)
        {
            gap = 0f;
            foreach (Layout.Platform p in plan.Platforms) if (p.Island && (gap = p.Width + 2f * Layout.TrackToEdge) < IslandGap - 0.02f) return true;
            return false;
        }

        private string m_NoSize = "";       // said below "Building size", too: the panel has room for three lines only
        private bool m_NoHouse;             // the classic hall beside the tracks does not fit; nothing is built in its place
        private readonly List<(float3 A, float3 B, float Wide)> m_NoRoom = new List<(float3, float3, float)>();     // where it would be, to be drawn in red

        /// <summary>The classic hall always has the size the player chose: where that does not fit there is no station. "wide": along its front.</summary>
        private void RefuseSize(float wide, (string Ja, string En) why)
        {
            string ja = $"幅 {wide:0} m の駅舎は、ここに入りません：{why.Ja}。「駅舎の大きさ」を小さくするか、場所を変えてください", en = En($"A hall {wide:0} m wide does not fit here: ") + why.En + En(". Reduce \"Building size\" or choose another place");
            m_NoSize = Mod.Japanese ? ja : en;
            Refuse(ja, en);
        }

        /// <summary>"on": from the plan of the hall, x along its front, z from the columns inwards.</summary>
        private void ShowNoRoom(ClassicForm c, Func<float, float, float3> on)
        {
            float middle = (c.Back - c.Porch) / 2f, wing = (c.WingFront + c.WingBack) / 2f;
            m_NoRoom.Add((on(-c.Ends, middle), on(c.Ends, middle), c.Back + c.Porch));
            if (c.Wing > 0f) foreach (int g in new[] { -1, 1 }) m_NoRoom.Add((on(g * c.Ends, wing), on(g * c.Half, wing), c.WingBack - c.WingFront));
        }

        private void Refuse(string ja, string en)
        {
            m_Allowed = false;
            Tell(ja, en, TooltipColor.Error);
        }

        private Posts m_Posts;      // of the station looked at; null = over a road, where it has its own

        /// <summary>The ground under every row of columns, from the track's height in the middle; not a number where a road is in the way.</summary>
        private float[] Feet(Alignment line, Layout plan, float floor, float from, float to, Posts posts, bool bare = false, bool ends = false, bool raised = false, Over over = null, int front = 1, bool back = false)
        {
            using var took_ = Timing.Of("feet");
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (m_Classic != null && heights.isCreated && over != null) return StrideFeet(line, plan, floor, from, to, over, back, front, ends, ref heights);
            if (m_Classic != null && heights.isCreated && posts?.None != true) return StoneFeet(line, plan, from, to, posts, bare, ends, raised, ref heights);
            float[] rows = Viaduct.Rows(new StationSpec { From = from, To = to, Extra = m_Site.Extra, Bare = bare, HighEnd = ends, Raised = raised, Dress = new Dress { Posts = posts } });
            var at = new List<float3>();
            foreach (float z in rows)
                foreach (Layout.Platform p in plan.Platforms)
                {
                    float3 q = F(StationShape.ToMap(line, line.Map(new V3(Crossing.ColumnX(p, posts), 0f, z))));
                    q.y = heights.isCreated ? TerrainUtils.SampleHeight(ref heights, q) : floor;
                    at.Add(q);
                }
            float more = posts?.More ?? 0f;
            bool[] street = m_Site.OnStreet(at, more);
            KeepOff(at, street, line, more);
            int n = plan.Platforms.Length;
            // raised roads and tracks between the ground there and the platforms: no column goes through one
            float across = math.max(math.abs(plan.Platforms[0].X0), math.abs(plan.Platforms[n - 1].X1)) + 2f;
            List<(Colossal.Mathematics.Bezier4x3 Line, float Half, bool Track)> ways = m_Site.Streets(line, across, math.max(math.abs(from), math.abs(to)) + 2f);
            bool Raised(float3 foot, float z, float around, float least)
            {
                float under = line.Origin.Y + line.Rise(z) + Viaduct.Under;
                foreach (var w in ways) if (Site.Under(w.Line, w.Half + around, foot, out float y) && y > foot.y + least && y < under - 0.3f) return true;
                return false;
            }
            for (int i = 0; i < street.Length; i++) if (!street[i]) street[i] = Raised(at[i], rows[i / n], 0.6f + more, Site.UnderTrack);
            var r = new float[rows.Length];
            for (int i = 0; i < r.Length; i++)
            {
                r[i] = float.MaxValue;
                for (int j = i * n; j < (i + 1) * n; j++) r[i] = street[j] ? float.NaN : math.min(at[j].y - line.Origin.Y, r[i]);    // stays "not a number"
                for (int j = i * n; j < (i + 1) * n; j++) if (street[j]) r[i] = float.NaN;
            }
            return r;
        }

        /// <summary>Is the station long enough for the stairs of this height, and nothing in the way of hall and stairs?</summary>
        private void Hall(Alignment line, Layout plan)
        {
            var v = new Viaduct(m_Shape.Spec);
            if (m_Shape.Sections.Count > 1)
            {
                if (!v.Fits(m_Shape.Spec.Z0, m_Shape.Spec.Z1)) Refuse("駅舎どうしが近すぎて、外の階段が収まりません。離すか、「階段を建物の中に入れる」をオンにしてください", En("The halls are too close together to fit the stairs outside; move them apart or turn on \"Stairs inside the station hall\""));
            }
            else if (line.Mid != 0f && !v.Fits(line.Z0, line.Z1)) Refuse("駅舎を高い側に寄せると、外の階段がホームの端からはみ出します。「階段を建物の中に入れる」をオンにするか、駅を高い側へ延ばしてください", En("With the hall on the higher side, the stairs outside would reach past the end of the platforms; turn on \"Stairs inside the station hall\" or extend the station toward the higher side"));
            else if (v.Needs * 2f > line.Length && line.Mid == 0f) Refuse($"この高さの階段には、長さ {math.ceil(v.Needs * 2f):0} m 以上の駅が必要です", En($"Stairs of this height need a station of at least {math.ceil(v.Needs * 2f):0} m"));
            if (m_Shape.Extra > 0f && ModernStation.Headroom(m_Shape.Spec) < 2.2f)
            {
                Refuse("線路の坂のため、駅舎の端で天井が低くなりすぎます", En("The slope of the track makes the ceiling too low at one end of the hall"));
                m_TooLong = true;
            }
            Clear(line, plan, v, "");
        }

        /// <summary>The walls of the building round it stand outside the platforms, where a street may be.</summary>
        private void Legs(Alignment line, Layout plan, float floor)
        {
            var places = new List<float3>();
            foreach (System.Numerics.Vector2 q in ModernStation.TowerLegs(plan, m_Site.Extra))
            {
                float3 p = F(StationShape.ToMap(line, line.Map(new V3(q.X, 0f, q.Y))));
                foreach (float x in new[] { -0.5f, 0.5f }) foreach (float z in new[] { -0.5f, 0.5f }) places.Add(new float3(p.x + x, floor, p.z + z));
            }
            Site.Thing there = m_Site.At(places);
            if (there == Site.Thing.Nothing) return;
            bool built = there == Site.Thing.Building;
            Refuse((built ? "ビルの壁の場所に建物があります" : "ビルの壁の場所に道路や線路があります") + "。位置をずらすか、「駅の上のビル」を「なし」にしてください", (built ? En("A building") : En("A road or track")) + En(" is where a wall of the building above the station would be; move the station or set \"Building above the station\" to \"None\""));
        }

        /// <summary>Nothing where a hall under the tracks and the foot of its stairs would be?</summary>
        private void Clear(Alignment line, Layout plan, Viaduct v, string which)
        {
            if (m_Shape.Over != null) return;       // looked at already
            float reach = Viaduct.End(m_Site.Extra);
            foreach (Viaduct.Climb c in v.Stairs) { float t = 0f; while (t < c.Length && c.Y(t) < c.Low + 5.2f) t += 0.5f; reach = math.max(reach, c.Foot + t); }
            Site.Thing there = m_Site.InHall(line, plan, reach);
            if (m_FreeLater && which == "") return;      // it goes to a free place as soon as the end is chosen
            m_TooLong |= there != Site.Thing.Nothing;
            if (there == Site.Thing.Road && which == "" && RefuseOver()) return;
            if (there == Site.Thing.Road) Refuse(which + "駅舎や階段の下の部分に、道路や線路が通っています。位置をずらす" + (m_Site.Extra > 0f ? "か、「駅舎の長さ」を短く" : "ように") + "してください（ホームの下を道路が通るのは問題ありません）", En("A road or track runs where the hall or the foot of its stairs would be; choose another place (roads under the platforms are fine)") + (m_Site.Extra > 0f ? En(", or reduce \"Hall length\"") : ""));
            else if (there == Site.Thing.Building) Refuse(which + "駅舎や階段の場所に建物があります。位置をずらしてください", En("A building stands where the hall or its stairs would be; choose another place"));
        }

        // ------------------------------------------------------------ drawing and talking

        private void Mark(float3 at, bool good)
        {
            var buffer = new Paint(m_Overlay.GetBuffer(out JobHandle dependencies), null);
            dependencies.Complete();
            Circle(buffer, good ? s_Good : Bad, at, 9f);
        }

        private void Circle(Paint buffer, Color color, float3 at, float size)
        {
            bool high = High(at);
            if (high) at.y += OverRail;
            buffer.DrawCircle(color, color, 0f, high ? 0 : OverlayRenderSystem.StyleFlags.Projected, new float2(0f, 1f), at, size);
        }

        private const float OverRail = 0.6f;    // clear of the rails and of the viaduct's edge

        /// <summary>Well over the ground, on a viaduct or a bridge: marks laid on the ground would be out of sight below.</summary>
        private bool High(float3 at)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            return heights.isCreated && at.y - TerrainUtils.SampleHeight(ref heights, at) > 1.5f;
        }

        /// <summary>"spots": also where the hall can stand; "none": a place where it cannot, at the cursor.</summary>
        private void Draw(bool spots, float none)
        {
            bool seen = !m_Waiting || m_Painted.Count == 0;       // while it is being worked out the last one counts
            if (seen) m_Painted.Clear();
            if (!m_Waiting) m_Kept.Clear();
            var buffer = new Paint(m_Overlay.GetBuffer(out JobHandle dependencies), seen ? m_Painted : null, m_Waiting ? null : m_Kept);
            dependencies.Complete();
            TrackPath.Point ahead = m_Fixed ? m_Waiting ? m_End : m_KeptEnd : m_CursorEnd;      // where the preview is going to
            if (ahead.Edge != Entity.Null && (m_KeptEnd.Edge == Entity.Null ? m_Fixed && m_Waiting : Differs(ahead, m_KeptEnd))) Circle(buffer.Unseen, s_Unsure, ahead.Position, 5f);
            if (DrawKept(buffer)) return;
            Color bad = m_Waiting ? s_Unsure : Bad;
            Circle(buffer, m_Allowed ? s_Good : bad, m_Start.Position, 5f);
            DrawAcross(buffer);
            DrawWorst(buffer);
            foreach ((float3 p, float3 q, float wide) in m_NoRoom) buffer.DrawCurve(BadHall, BadHall, 0f, OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(p, math.lerp(p, q, 1f / 3f), math.lerp(p, q, 2f / 3f), q), wide, default);
            if (spots) { DrawSpots(buffer); DrawDoors(buffer); }
            if (!float.IsNaN(none) && m_Shape != null) DrawNoHall(buffer.Unseen, none);
            if (m_Shape == null)
            {
                foreach (Bezier4x3 way in m_Way)
                {
                    Bezier4x3 c = way;
                    bool high = High(c.a) || High(c.d);
                    if (high) { c.a.y += OverRail; c.b.y += OverRail; c.c.y += OverRail; c.d.y += OverRail; }
                    buffer.DrawCurve(bad, bad, 0f, high ? 0 : OverlayRenderSystem.StyleFlags.Projected, c, 4f, default);
                }
                return;
            }
            if (m_Shape.Guest != null) { DrawGuest(buffer); return; }
            Alignment line = m_Shape.Bent;
            Layout plan = m_Shape.Plan;
            int pieces = plan.Spread == null ? 1 : (int)math.ceil(line.Length / 8f);      // the width of an island may change on the way
            foreach (Layout.Platform p in plan.Platforms)
                for (int i = 0; i < pieces; i++)
                {
                    float z0 = line.Z0 + line.Length * i / pieces, z1 = line.Z0 + line.Length * (i + 1) / pieces, z = (z0 + z1) / 2f;
                    Band(buffer, line, p.Middle, z0, z1, plan.At(p.X1, z) - plan.At(p.X0, z), m_Allowed ? s_Good : Bad);
                }
            if (line.Length < TrackRules.MinLength) return;
            if (!m_Shape.Works && m_Site.Floor != null) { Band(buffer, line, 0f, math.max(line.Z0, -Viaduct.End(m_Site.Extra)), math.min(line.Z1, Viaduct.End(m_Site.Extra)), Viaduct.HallX(plan) * 2f, BadHall); return; }       // elevated, but there is no room for a square
            foreach (StationShape.Section o in m_Shape.Sections) if (!o.Bare) DrawHall(buffer, o);
            DrawWings(buffer);
            if (m_Shape.Mall != null) DrawStore(buffer);
            if (m_Shape.Passages != null) DrawLinks(buffer);
            if (m_Shape.Cross != null) DrawCross(buffer, m_Shape);
        }

        private void DrawHall(Paint buffer, StationShape.Section o)
        {
            Alignment line = o.Bent;
            Layout plan = o.Plan;
            StationSpec spec = o.Spec;
            Color hall = m_Allowed ? s_Building : BadHall, way = m_Allowed ? s_GoodHall : BadHall, entry = m_Allowed ? s_Entry : BadHall;
            float down = o.Elevated ? o.Floor : 0f;
            if (spec.Head) { DrawHead(buffer, o); return; }
            if (spec.Over != null) { DrawOver(buffer, o); return; }
            if (spec.HighEnd) { float wide = ModernStation.HighEndHalf(plan, out float centre) * 2f; Band(buffer, line, centre, spec.Z1, spec.Last, wide, way); }
            if (o.Gate)
            {
                foreach (int side in new[] { o.Front, -o.Front })
                {
                    if (side != o.Front && !o.Back) break;
                    Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0];
                    bool house = ModernStation.HouseOn(spec, side);
                    float back = side > 0 ? p.X1 : -p.X0, foot = back + ModernStation.GateFoot(spec, side == o.Front ? o.Street : o.StreetBack, house), last = plan.SquareX0 + (house ? ModernStation.OutOf(spec) : 0f) + (m_Shape.GateLot && o == m_Shape.Sections[0] && side == o.Front ? Walkways.FullDepth : o.Depth), z = ModernStation.GateAt(spec), wide = house ? ModernStation.HouseHalf : ModernStation.GateHalf;
                    if (house && ModernStation.IsTurned(spec, side))
                    {
                        DrawQuarter(buffer, spec.Dress.Classic, OnQuarter(spec, line, side), hall, ModernStation.AheadAt(spec, 0f), ClassicForm.GateFace);
                        continue;
                    }
                    float from = house && spec.Ahead != null ? spec.Ahead.Reach(side, -1) : wide, to = house && spec.Ahead != null ? spec.Ahead.Reach(side, 1) : wide;
                    if (house && spec.Ahead != null) DrawAhead(buffer, line, side, back, spec, side == o.Front ? o.Street : o.StreetBack, z, from, to, hall);
                    else Band(buffer, line, side * (back + foot) / 2f, z - from, z + to, foot - back, house ? hall : entry);
                    if (last > foot) Band(buffer, line, side * (foot + last) / 2f, -Walkways.LotWidth * 4f, Walkways.LotWidth * 4f, last - foot, m_Allowed ? s_Square : Bad);
                }
                if (spec.Bridge != 0f)
                {
                    float a = plan.Platforms[0].StairX - 1.4f, c = plan.Platforms[plan.Platforms.Length - 1].StairX + 1.4f;
                    Band(buffer, line, (a + c) / 2f, spec.Bridge - ModernStation.BridgeHalf, spec.Bridge + ModernStation.BridgeHalf, c - a, way);
                }
                return;
            }
            if (spec.Grand != null) { DrawOverTracks(buffer, o, hall, entry); return; }
            if (o.Elevated) { Band(buffer, line, 0f, -Viaduct.End(spec.Extra), Viaduct.End(spec.Extra), Viaduct.HallX(plan) * 2f, hall, down); if (spec.Flank != null) DrawFlank(buffer, o, hall, line.Origin.Y + spec.Floor); }
            else
            {
                float end = spec.HallEnd, foot = StairEnd + spec.Extra;
                Band(buffer, line, 0f, -end, end, plan.HallX * 2f, hall);
                // the stairs to the street are on the side of the end point
                float inner = spec.Outer + plan.Shift, stair = (inner + 0.95f + plan.HallX - 0.35f) / 2f, width = plan.HallX - inner - 1.3f;
                foreach (int side in new[] { 1, -1 })
                    if (spec.FrontDoor(side)) { float deep = FrontDoor.Foot(FrontDoor.Rise(spec, side)) + 0.4f; Band(buffer, line, side * (plan.HallX + deep / 2f), FrontDoor.Z0, FrontDoor.Z1, deep, entry); }
                    else Band(buffer, line, side * stair, end, foot, width, entry);
            }
            if (!m_Shape.Works) return;
            if (spec.Toward != 0) { DrawDoor(buffer, o, down); return; }
            foreach (int side in new[] { o.Front, -o.Front })
            {
                if (side != o.Front && !o.Back) break;
                if (ModernStation.IsTurned(spec, side)) continue;       // with the hall
                float deep = side == o.Front ? Walkways.FullDepth : o.Depth;
                Band(buffer, line, side * (plan.SquareX0 + spec.Aside(side) + deep / 2f), Walkways.SquareZ0(o.Elevated, spec.Extra), Walkways.SquareZ1(o.Elevated, spec.Extra), deep, m_Allowed ? s_Square : Bad, down);
            }
        }

        /// <summary>The building of a plugin, straight as it is, and the way to it.</summary>
        private static void DrawAhead(Paint buffer, Alignment line, int side, float back, StationSpec spec, float street, float z, float from, float to, Color color)
        {
            float near = back + ModernStation.AheadAt(spec, street), deep = spec.Ahead.Deep;
            float3 On(float x) => F(StationShape.ToMap(line, line.Map(new V3(side * x, 0f, z))));
            float3 middle = On(near + deep / 2f), out1 = On(near + deep) - On(near);
            out1.y = 0f;
            out1 = math.normalizesafe(out1);
            var along = new float3(-out1.z, 0f, out1.x) * side;       // the way the track goes
            void Bar(float3 a, float3 b, float wide) => buffer.DrawCurve(color, color, 0f, OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), wide, default);
            Bar(middle - along * from, middle + along * to, deep);
            Bar(On(back), On(near), 4f);
        }

        /// <summary>On the ground, or at the height of the track when that is a viaduct; "down": what lies on the ground under one.</summary>
        private void Band(Paint buffer, Alignment line, float x, float from, float to, float width, Color color, float down = 0f)
        {
            bool high = Raised && down == 0f;
            float lift = high ? 0.5f /* on the platforms */ : down;
            foreach (Bezier4x3 way in CurvesOf(line, x, from, to))
            {
                Bezier4x3 c = way;
                c.a.y += lift; c.b.y += lift; c.c.y += lift; c.d.y += lift;
                buffer.DrawCurve(color, color, 0f, high ? 0 : OverlayRenderSystem.StyleFlags.Projected, c, width, default);
            }
        }

        private static float3 F(V3 v) => new float3(v.X, v.Y, v.Z);

        private static V3 N(float3 v) => new V3(v.x, v.y, v.z);

        private void Tell(string ja, string en, TooltipColor color = TooltipColor.Info) => m_Lines.Add(new Line { Text = Mod.Japanese ? ja : en, Color = color });

        private void TellKind(TrackPath.Kind kind)
        {
            if (kind == TrackPath.Kind.OfBuilding) Tell("建物に付属する線路には作れません", En("Tracks that belong to a building cannot be used"), TooltipColor.Error);
            else Tell("この線路には対応していません（車道や路面電車と一緒になっているか、線路どうしの間隔が 3.4 m 未満です）", En("This track is not supported because it is combined with a road or tram track or because the track spacing is less than 3.4 m"), TooltipColor.Error);
        }

        private void TellSwitch() => Tell("駅の範囲に分岐・踏切・交差点があります", En("There is a switch, railroad crossing or intersection inside the station"), TooltipColor.Error);

        private void Announce(string ja, string en, TooltipColor color)
        {
            m_News = new Line { Text = Mod.Japanese ? ja : en, Color = color };
            m_NewsUntil = UnityEngine.Time.realtimeSinceStartup + 7f;
        }

        /// <summary>The order is done.</summary>
        public void Say(bool failed, bool works = false)
        {
            if (failed) Announce("駅舎を作れませんでした（詳細は Logs/StationMaker.log）", En("The station hall could not be built (see Logs/StationMaker.log)"), TooltipColor.Error);
            else if (works) Announce("駅ができました。駅前の小道の先を歩道や道路につなぐと、乗客が使えます", En("The station is ready. Connect the end of the path in front of it to a sidewalk or road so that passengers can use it"), TooltipColor.Success);
            else Announce("駅舎ができました", En("The station hall is ready"), TooltipColor.Success);
        }
    }

    /// <summary>Shows the tool's lines at the cursor.</summary>
    public partial class StationToolTooltipSystem : TooltipSystemBase
    {
        private ToolSystem m_Tools;
        private StationToolSystem m_Tool;
        private SwitchToolSystem m_Switches;
        private readonly List<StringTooltip> m_Tips = new List<StringTooltip>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tools = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Tool = World.GetOrCreateSystemManaged<StationToolSystem>();
            m_Switches = World.GetOrCreateSystemManaged<SwitchToolSystem>();
        }

        protected override void OnUpdate()
        {
            List<StationToolSystem.Line> lines = m_Tools.activeTool == m_Tool ? m_Tool.Lines : m_Tools.activeTool == m_Switches ? m_Switches.Lines : DisplaySystem.Current?.MovingLines;
            int n = 0;
            for (int i = 0; i < (lines?.Count ?? 0); i++)
                foreach (string part in PartsOf(lines[i].Text))
                {
                    if (n == m_Tips.Count) m_Tips.Add(new StringTooltip { path = "stationDisplayTool" + n });
                    m_Tips[n].value = Game.UI.Localization.LocalizedString.Value(part);
                    m_Tips[n].color = lines[i].Color;
                    AddMouseTooltip(m_Tips[n++]);
                }
        }

        private const int Widest = 84;      // letters; those of Japanese and Chinese count twice
        private readonly Dictionary<string, List<string>> m_Parts = new Dictionary<string, List<string>>();

        /// <summary>The game writes a tip on one line however long it is, and beyond the edge of the screen: one that is too long goes on in the next one.</summary>
        private List<string> PartsOf(string text)
        {
            if (m_Parts.TryGetValue(text, out List<string> r)) return r;
            if (m_Parts.Count > 60) m_Parts.Clear();
            return m_Parts[text] = Wrap(text);
        }

        internal static List<string> Wrap(string text)
        {
            var r = new List<string>();
            int Wide(char c) => c >= '\u2E80' ? 2 : 1;
            int whole = 0;
            foreach (char c in text) whole += Wide(c);
            int from = 0;
            while (whole > Widest)
            {
                // the last end of a sentence that fits, else of a part of one, else between two words
                int best = -1, rank = 0, wide = 0;
                for (int i = from; i < text.Length - 1 && (wide += Wide(text[i])) <= Widest; i++)
                {
                    char c = text[i], next = text[i + 1];
                    int now = c == '。' || c == '.' && next == ' ' ? 3 : c == '：' || c == '、' || c == '，' || c == '；' || (c == ',' || c == ';' || c == ':') && next == ' ' ? 2 : c == ' ' ? 1 : 0;
                    if (now > 0 && wide > Widest / 3 && now >= rank) { best = i; rank = now; }
                }
                if (best < 0) break;
                r.Add(text.Substring(from, best + 1 - from).Trim());
                for (; from <= best; from++) whole -= Wide(text[from]);
            }
            r.Add(text.Substring(from).Trim());
            return r;
        }
    }
}
