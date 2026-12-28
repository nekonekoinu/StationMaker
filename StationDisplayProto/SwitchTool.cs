using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
using Edge = Game.Net.Edge;
using Node = Game.Net.Node;
using Line = StationDisplayProto.StationToolSystem.Line;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Crossovers: two clicks on a track say from where to where, the menu says which tracks are linked and how, and its button makes it. In the middle the track gets a node, unless
    /// there is one; the rest is done by SwitchRecords, RailLaneSystem and JointShapeSystem. A click on one that is there takes it up, to change it or to take it away again.
    /// </summary>
    public partial class SwitchToolSystem : ToolBaseSystem
    {
        /// <summary>A part of a track, over one node or none, and what is wrong with it.</summary>
        private sealed class Stretch
        {
            public readonly List<(Entity Edge, bool Forward, float From, float Length)> Way = new List<(Entity, bool, float, float)>();
            public float Start, End, At, Total;                     // metres along these nets
            public Entity Node;                                     // in the middle; none: it is to be made there
            public readonly List<float> Nodes = new List<float>();  // others that have to be made, between this and a station on the same net
            public int[] Ways = Array.Empty<int>(); public float[] Across = Array.Empty<float>();
            public Bezier4x3 Line;
            public float Bend;                                      // radians per metre
            public readonly List<(string Ja, string En)> Wrong = new List<(string, string)>();
            public bool Shorter;
            public float Length => End - Start;
            public float Half => Across.Length == 0 ? 2f : math.max(math.abs(Across[0]), math.abs(Across[Across.Length - 1]));
        }

        private const float Near = 8f;          // a node so close to an end of the stretch moves that end
        private const float Clear = 7f;         // metres from the end of a platform
        private const float Straying = 1f, Rising = 0.5f, Turning = 0.7f;      // how far the way may leave the curve the rails will lie on; radians

        private static readonly Color s_Good = new Color(.25f, .75f, 1f, .32f), s_Bad = new Color(1f, .25f, .2f, .42f), s_End = new Color(.25f, .75f, 1f, .75f), s_BadEnd = new Color(1f, .25f, .2f, .75f), s_Link = new Color(1f, 1f, 1f, .85f), s_There = new Color(.35f, 1f, .45f, .38f);

        private OverlayRenderSystem m_Overlay;
        private TerrainSystem m_Terrain;
        private DisplaySystem m_Display;
        private SwitchRecords m_Records;
        private JointShapeSystem m_Joints;
        private RailLaneSystem m_Rails;
        private TrackPath m_Path;
        private TrackCuts m_Cuts;
        private EntityQuery m_OldOrders;

        private int m_Fresh, m_JudgedAt;
        private bool m_HasStart, m_Fixed;
        private TrackPath.Point m_Start, m_End;
        private (Entity, float, Entity, float, string) m_Judged;
        private Stretch m_Stretch;
        private Stretch m_Seen;                                     // only what the tracks are like that were last pointed at, before there is a start
        private Entity m_Picked;                                    // the node of one that is there
        private string m_Kind = "";                                 // the tracks that the links were chosen for
        private readonly HashSet<(int A, int B)> m_Off = new HashSet<(int, int)>();
        private readonly List<string> m_Asked = new List<string>();
        private readonly List<Line> m_Lines = new List<Line>();
        private Line m_News; private float m_NewsUntil;
        private Stretch m_Making; private List<TrackCuts.Cut> m_Cutting; private int m_Frames;

        /// <summary>What to show at the cursor.</summary>
        public List<Line> Lines => m_Lines;

        public override string toolID => "StationDisplay Crossover";
        public override PrefabBase GetPrefab() => null;
        public override bool TrySetPrefab(PrefabBase prefab) => false;

        public bool InUse => m_ToolSystem.activeTool == this;

        /// <summary>Nothing is chosen, and nothing being made.</summary>
        public bool Idle => !m_HasStart && m_Picked == Entity.Null && m_Making == null;

        /// <summary>As a right click on the map does.</summary>
        public void TakeBackLast() { if (InUse) m_TakeBack = true; }
        private bool m_TakeBack;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Records = World.GetOrCreateSystemManaged<SwitchRecords>();
            m_Joints = World.GetOrCreateSystemManaged<JointShapeSystem>();
            m_Rails = World.GetOrCreateSystemManaged<RailLaneSystem>();
            m_Path = new TrackPath(EntityManager);
            m_Cuts = new TrackCuts(World, new Site(World), GetEntityQuery(TrackCuts.Nodes));
            m_OldOrders = GetDefinitionQuery();
        }

        public void TakeUp()
        {
            m_ToolSystem.selected = Entity.Null;
            m_ToolSystem.activeTool = this;
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            secondaryApplyAction.shouldBeEnabled = true;
            m_Fresh = 0;
            m_NewsUntil = 0f;
            m_Seen = null;
            Forget();
        }

        protected override void OnStopRunning()
        {
            m_Cuts.Drop();
            if (m_Making != null) Mod.Log.Info("The crossover was given up while it was made");
            if (m_Making != null && m_Cutting != null && m_Cutting.Count > 0 && m_Frames > 1) try { m_Cuts.Level(m_Cutting); } catch (Exception e) { Mod.Log.Error(e, "Could not look at the nodes for a crossover"); }      // they are made already
            Forget();
            m_Lines.Clear();
            applyMode = ApplyMode.None;
            base.OnStopRunning();       // turns the actions off
        }

        protected override void OnGameLoaded(Colossal.Serialization.Entities.Context context)
        {
            base.OnGameLoaded(context);
            Forget();
            m_Kind = ""; m_Off.Clear();
            m_Seen = null;
            m_TakeBack = false;
        }

        private void Forget()
        {
            m_HasStart = m_Fixed = false;
            m_Picked = Entity.Null;
            m_Stretch = null;
            m_Making = null;
            m_Cutting = null;
            m_Asked.Clear();
            m_Judged = default;
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Net;
            m_ToolRaycastSystem.netLayerMask = Rail.Any;
            m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
        }

        // ------------------------------------------------------------ for the menu

        /// <summary>"shape 3" (see Crossover), "pair 0" (the first of those that can be linked: on or off), "build" and "remove"; done with the tool's next update.</summary>
        public void Ask(string what) { if (InUse && m_Making == null) m_Asked.Add(what ?? ""); }

        /// <summary>0: choose the start, 1: choose the end, 2: the button makes it, 3: not possible here, 4: at work, 5: one that is there.</summary>
        private int Stage => m_Making != null ? 4 : m_Picked != Entity.Null ? 5 : !m_HasStart ? 0 : !m_Fixed ? 1 : Reasons().Count == 0 ? 2 : 3;

        private int Shape => m_Records.At(m_Picked) is Switch s ? s.Shape : Settings.Crossover;

        private Stretch Shown => m_Stretch ?? m_Seen;

        private List<(int A, int B)> Choices => Shown == null ? new List<(int, int)>() : Crossover.Choices(Shown.Ways);

        private List<(int A, int B)> Pairs => m_Records.At(m_Picked) is Switch s ? Choices.FindAll(s.Pairs.Contains) : Choices.FindAll(p => !m_Off.Contains(p));

        private float Aside(IEnumerable<(int A, int B)> pairs) => pairs.Select(p => m_Stretch.Across[p.B] - m_Stretch.Across[p.A]).DefaultIfEmpty(0f).Max();

        private float Least
        {
            get
            {
                if (m_Stretch == null || m_Stretch.Ways.Length == 0) return 0f;
                List<(int, int)> on = Pairs;
                return Crossover.Least(Aside(on.Count > 0 ? on : Choices), m_Stretch.Bend);
            }
        }

        /// <summary>Why the button cannot make it.</summary>
        private List<(string Ja, string En)> Reasons()
        {
            var r = new List<(string, string)>();
            if (m_Stretch == null) return r;
            if (m_Stretch.Wrong.Count > 0) return m_Stretch.Wrong;
            if (Choices.Count == 0)
                r.Add(m_Stretch.Ways.Length < 2 ? ("線路が 1 本しかありません。「1 本にまとめる」で敷いた線路か、複線の線路を選んでください", En("There is only one track. Choose a double track, or one laid with \"One wide track\""))
                    : ("進む向きが逆の線路どうしは結べません。同じ向きの線路が 2 本以上あるか、両方向の線路が必要です", En("Tracks that carry trains in opposite directions cannot be connected. You need at least two tracks that carry trains in the same direction or one track that allows travel in both directions")));
            else if (Pairs.Count == 0) r.Add(("結ぶ線路を選んでください", En("Choose the tracks to link")));
            else if (m_Stretch.Length > Crossover.Longest + 0.5f) r.Add(($"長すぎます。{Crossover.Longest:0} m までにしてください", En($"Too long; {Crossover.Longest:0} m at most")));
            else if (float.IsInfinity(Least)) r.Add(("カーブがきつすぎます。もっとゆるやかな所を選んでください", En("The curve is too tight; choose a place where the track is straighter")));
            else if (m_Stretch.Length < Least - 0.05f) r.Add(($"短すぎます。あと {math.ceil(Least - m_Stretch.Length):0} m 必要です", En($"Too short; {math.ceil(Least - m_Stretch.Length):0} m more needed")));
            return r;
        }

        /// <summary>
        /// Parts by ";": the stage; the shape; the ways of the tracks from left to right, seen from the start to the end (a along, b against, t both ways); their distances in tenths of a metre; those
        /// that can be linked ("0-1,2-3"); which of them are ("1,0"); the length and the least length in metres; how many there are in the city; what there is to say, by line breaks ("!" before what makes it impossible).
        /// Empty while the tool is not in use.
        /// </summary>
        public string State
        {
            get
            {
                if (!InUse) return "";
                int stage = Stage;
                Stretch s = Shown;
                List<(int A, int B)> choices = Choices, on = Pairs;
                string N(float v) => float.IsInfinity(v) ? "0" : math.round(v).ToString(CultureInfo.InvariantCulture);
                var say = new List<string>();
                if (stage == 1 || stage == 3) foreach ((string ja, string en) in Reasons()) say.Add("!" + (Mod.Japanese ? ja : en));
                if (stage == 2 && s != null && s.Shorter) say.Add(" " + (Mod.Japanese ? "線路のつなぎ目や、ほかの渡り線に重ならないように、長さを調整しました。" : En("The length was adjusted to stay clear of nodes and other crossovers.")));
                if (stage != 3 && on.Exists(p => p.B > p.A + 1))
                    say.Add(" " + (Mod.Japanese ? "進む向きが同じ線路どうしを結ぶので、間にある逆向きの線路をまたぎます。" : En("This crossover connects two tracks that carry trains in the same direction, so it crosses the tracks between them that carry trains in the opposite direction.")));
                if (m_NewsUntil > UnityEngine.Time.realtimeSinceStartup) say.Add((m_News.Color == TooltipColor.Error ? "!" : "+") + m_News.Text);
                return string.Join(";", new[]
                {
                    stage.ToString(CultureInfo.InvariantCulture), Shape.ToString(CultureInfo.InvariantCulture),
                    s == null ? "" : new string(s.Ways.Select(w => w == 0 ? 't' : w > 0 ? 'a' : 'b').ToArray()),
                    s == null ? "" : string.Join(",", s.Across.Skip(1).Select((x, i) => ((int)math.round((x - s.Across[i]) * 10f)).ToString(CultureInfo.InvariantCulture))),
                    string.Join(",", choices.Select(p => p.A + "-" + p.B)), string.Join(",", choices.Select(p => on.Contains(p) ? "1" : "0")),
                    s == null ? "0" : N(s.Length), N(Least), m_Records.Count.ToString(CultureInfo.InvariantCulture), string.Join("\n", say),
                });
            }
        }

        // ------------------------------------------------------------ the tool

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
            // Previews left by the tool used before have to be cleared away once.
            applyMode = m_Fresh < 2 ? ApplyMode.Clear : ApplyMode.None;
            m_Fresh++;
            m_Lines.Clear();
            if (m_NewsUntil > UnityEngine.Time.realtimeSinceStartup) m_Lines.Add(m_News);
            if (m_Making != null)
            {
                Tell("渡り線を作っています…", En("Making the crossover…"));
                Make();
                return inputDeps;
            }
            try { Step(); }
            catch (Exception e)
            {
                Mod.Log.Error(e, "The crossover tool stumbled; its points are forgotten");
                Forget();
            }
            return inputDeps;
        }

        private void Step()
        {
            bool build = false, remove = false;
            foreach (string what in m_Asked)
            {
                string[] w = what.Split(' ');
                int n = w.Length == 2 && int.TryParse(w[1], NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : -1;
                if (w[0] == "build") build = true;
                else if (w[0] == "remove") remove = true;
                else if (w[0] == "shape" && n >= Crossover.ToRight && n <= Crossover.Both) SetShape(n);
                else if (w[0] == "pair" && n >= 0) TurnPair(n);
            }
            m_Asked.Clear();
            bool back = m_TakeBack;
            m_TakeBack = false;
            if (back || secondaryApplyAction.WasPressedThisFrame())
            {
                if (m_Fixed) { m_Fixed = false; m_Judged = default; }
                else if (m_HasStart || m_Picked != Entity.Null) Forget();
                return;
            }
            // the track may have been removed or rebuilt meanwhile
            if (m_HasStart && m_Path.Check(m_Start.Edge) != TrackPath.Kind.Fine || m_Fixed && m_Path.Check(m_End.Edge) != TrackPath.Kind.Fine) Forget();
            if (m_Picked != Entity.Null)
            {
                m_Stretch = m_Records.At(m_Picked) is Switch own ? Of(own) : null;
                if (m_Stretch == null) { Forget(); return; }
                if (remove) { Remove(); return; }
            }

            bool onTrack = GetRaycastResult(out Entity hit, out RaycastHit at) & m_Path.TryPoint(hit, at.m_HitPosition, out TrackPath.Point point);
            bool click = !build && applyAction.WasPressedThisFrame();       // the button makes what is shown
            if (!m_HasStart)
            {
                Switch there = onTrack ? Under(point) : null;
                if (there != null && there.Node != m_Picked)
                {
                    Stretch its = Of(there);
                    if (its != null) See(its);
                    Draw(its, there.Pairs, there.Shape, s_There, s_End);
                    Tell("クリックで、この渡り線を選ぶ（変更・削除）", En("Click to select this crossover (change or remove)"));
                    if (click) { Forget(); m_Picked = there.Node; m_Stretch = Of(there); if (m_Stretch == null) m_Picked = Entity.Null; }
                    return;
                }
                if (m_Picked != Entity.Null)
                {
                    Draw(m_Stretch, Pairs, Shape, s_Good, s_End);
                    if (click && onTrack && there == null) Forget();        // and starts another one there
                    else { Tell("メニューで、変更・削除できます　／　右クリックで選択をやめる", En("Change or remove it in the menu / right-click to deselect")); return; }
                }
                if (!onTrack) { Tell("渡り線を作る区間の始点にする線路をクリック　／　右クリックでメニューを閉じる", En("Click a track to set the start point for the crossover / right-click to close the menu")); return; }
                TrackPath.Kind kind = m_Path.Check(point.Edge);
                Mark(point.Position, kind == TrackPath.Kind.Fine);
                if (kind == TrackPath.Kind.OfBuilding) Tell("建物に付属する線路には作れません", En("Tracks that belong to a building cannot be used"), TooltipColor.Error);
                else if (kind != TrackPath.Kind.Fine) Tell("この線路には対応していません（車道や路面電車と一緒になっているか、線路どうしの間隔が 3.4 m 未満です）", En("This track is not supported because it is combined with a road or tram track or because the track spacing is less than 3.4 m"), TooltipColor.Error);
                else
                {
                    var seen = new Stretch();
                    Look(seen, (point.Edge, true, 0f, 0f));
                    See(seen);
                    Tell("クリックで始点を決める", En("Click to set the start"));
                    if (click) { m_Start = point; m_HasStart = true; m_Fixed = false; m_End = default; m_Stretch = null; }
                }
                return;
            }

            bool pinned = click && onTrack && math.distance(point.Position, m_Start.Position) >= 5f;
            if (onTrack && (pinned || !m_Fixed)) m_End = point;
            if (pinned) m_Fixed = true;
            if (m_End.Edge == Entity.Null || math.distance(m_Start.Position, m_End.Position) < 5f)
            {
                m_Stretch = null;
                Mark(m_Start.Position, true);
                Tell("線路の上で終点を選ぶ　／　右クリックで始点を選び直す", En("Choose the end point on the track / right-click to choose the start point again"));
                return;
            }
            if (build) m_Judged = default;      // looked at once more
            Judge();
            List<(string Ja, string En)> wrong = Reasons();
            bool fine = wrong.Count == 0;
            Draw(m_Stretch, Pairs, Shape, fine ? s_Good : s_Bad, fine ? s_End : s_BadEnd);
            if (build && m_Fixed && fine) { Start(); return; }
            if (!m_Fixed)
            {
                foreach ((string ja, string en) in wrong) Tell(ja, en, TooltipColor.Error);
                if (fine) Tell($"クリックで終点を決める（{m_Stretch.Length:0} m）　／　右クリックで始点を選び直す", En($"Click to set the end point ({m_Stretch.Length:0} m) / right-click to choose the start point again"));
                else Tell("右クリックで始点を選び直す", En("Right-click to choose the start point again"));
            }
            else
            {
                foreach ((string ja, string en) in wrong) Tell(ja, en, TooltipColor.Error);
                Tell(fine ? "メニューで形を選び、「渡り線を作る」を押してください　／　右クリックで終点を選び直す" : "右クリックで終点を選び直す", fine ? En("Choose the shape in the menu and press \"Build crossover\" / right-click to choose the end point again") : En("Right-click to choose the end point again"));
                if (pinned && !fine) Mod.Log.Info($"No crossover possible from {m_Start.Position} to {m_End.Position}: {string.Join(" | ", wrong.Select(x => x.En))}");
            }
        }

        private void SetShape(int shape)
        {
            if (!(m_Records.At(m_Picked) is Switch s)) { Settings.SetCrossover(shape); return; }
            if (s.Shape == shape) return;
            s.Shape = shape;
            Changed(s);
        }

        private void TurnPair(int n)
        {
            List<(int A, int B)> all = Choices;
            if (n >= all.Count) return;
            (int A, int B) p = all[n];
            if (!(m_Records.At(m_Picked) is Switch s)) { if (!m_Off.Remove(p)) m_Off.Add(p); return; }
            if (s.Pairs.Contains(p))
            {
                if (Pairs.Count < 2) { Announce("少なくとも 1 組は結びます。なくすには「この渡り線を削除」を押してください", En("At least one pair stays linked; to remove the crossover, press \"Remove this crossover\""), TooltipColor.Error); return; }
                s.Pairs.Remove(p);
            }
            else
            {
                float needed = Crossover.Least(Aside(new[] { p }), m_Stretch.Bend);
                if (m_Stretch.Length < needed - 1f) { Announce($"この組を結ぶには短すぎます。あと {math.ceil(needed - m_Stretch.Length):0} m 必要です", En($"Too short to link this pair; {math.ceil(needed - m_Stretch.Length):0} m more needed"), TooltipColor.Error); return; }
                s.Pairs.Add(p);
            }
            Changed(s);
        }

        private void Changed(Switch s)
        {
            m_Records.Set(s);
            m_Joints.Again(s.Node);
            Mod.Log.Info($"The crossover {s.Node.Index} is changed: shape {s.Shape}, links {string.Join(" ", s.Pairs.Select(p => $"{p.A + 1}-{p.B + 1}"))}");
        }

        private void Remove()
        {
            Entity node = m_Picked;
            m_Records.Remove(node);
            m_Joints.Again(node);
            m_Joints.Later(node);
            Mod.Log.Info($"The crossover {node.Index} is removed; {m_Records.Count} are left");
            Forget();
            Announce("渡り線を削除しました。線路はそのまま残っています", En("Crossover removed; the tracks stay as they are"), TooltipColor.Success);
        }

        // ------------------------------------------------------------ what is there

        /// <summary>The nets on both sides of a crossover that is there. Null when it is no longer whole.</summary>
        private Stretch Of(Switch s)
        {
            if (!EntityManager.Exists(s.Node) || !Ends(s.Node, out Entity a, out Entity b)) return null;
            if (math.dot(Out(a, s.Node), s.Way) > 0f) (a, b) = (b, a);
            var r = new Stretch { Node = s.Node };
            Add(r, a, EntityManager.GetComponentData<Edge>(a).m_End == s.Node);
            Add(r, b, EntityManager.GetComponentData<Edge>(b).m_Start == s.Node);
            r.At = r.Way[0].Length;
            r.Start = math.max(0f, r.At - s.Before);
            r.End = math.min(r.Total, r.At + s.After);
            Look(r, r.Way[0]);
            Lay(r);
            return r;
        }

        private Switch Under(TrackPath.Point p)
        {
            Edge ends = EntityManager.GetComponentData<Edge>(p.Edge);
            foreach (Entity n in new[] { ends.m_Start, ends.m_End })
            {
                if (!(m_Records.At(n) is Switch s) || !(Of(s) is Stretch r)) continue;
                foreach (var w in r.Way) if (w.Edge == p.Edge) { float at = w.From + Along(w.Edge, w.Forward, p.T); if (at > r.Start - 2f && at < r.End + 2f) return s; }
            }
            return null;
        }

        /// <summary>The two nets that end at a node; false when it is not two.</summary>
        private bool Ends(Entity node, out Entity a, out Entity b)
        {
            a = b = Entity.Null;
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (!EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Temp>(e)) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(e);
                if (ends.m_Start != node && ends.m_End != node) continue;
                if (a == Entity.Null) a = e; else if (b == Entity.Null) b = e; else return false;
            }
            return b != Entity.Null;
        }

        private float2 Out(Entity edge, Entity node)
        {
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            return math.normalizesafe(EntityManager.GetComponentData<Edge>(edge).m_Start == node ? MathUtils.StartTangent(c).xz : -MathUtils.EndTangent(c).xz);
        }

        // ------------------------------------------------------------ from one click to the other

        private void Add(Stretch s, Entity edge, bool forward)
        {
            float length = MathUtils.Length(EntityManager.GetComponentData<Curve>(edge).m_Bezier.xz);
            s.Way.Add((edge, forward, s.Total, length));
            s.Total += length;
        }

        /// <summary>From where the way comes to a net to a place on it.</summary>
        private float Along(Entity edge, bool forward, float t) => MathUtils.Length(EntityManager.GetComponentData<Curve>(edge).m_Bezier.xz, forward ? new Bounds1(0f, t) : new Bounds1(t, 1f));

        private (Entity Edge, float T, float3 At, float3 Ahead) Place(Stretch s, float metres)
        {
            int i = s.Way.Count - 1;
            while (i > 0 && s.Way[i].From > metres) i--;
            (Entity edge, bool forward, float from, _) = s.Way[i];
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(edge).m_Bezier;
            float t = TrackPath.Along(c, forward ? 0f : 1f, forward, metres - from);
            float3 ahead = MathUtils.Tangent(c, t);
            return (edge, t, MathUtils.Position(c, t), forward ? ahead : -ahead);
        }

        /// <summary>The nets between two points, straight over the nodes between them; none when there is no such way.</summary>
        private Stretch Walk(TrackPath.Point a, TrackPath.Point b)
        {
            if (a.Edge == b.Edge) { var one = new Stretch(); Add(one, a.Edge, b.T >= a.T); return one; }
            Stretch best = null;
            foreach (bool ahead in new[] { true, false })
            {
                var s = new Stretch();
                Entity e = a.Edge;
                bool forward = ahead;
                while (true)
                {
                    Add(s, e, forward);
                    if (e == b.Edge) { if (best == null || s.Total < best.Total) best = s; break; }
                    if (s.Total > Crossover.Longest * 2f + s.Way[0].Length || s.Way.Count > 40) break;
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    Entity node = forward ? ends.m_End : ends.m_Start;
                    if (!Ends(node, out Entity x, out Entity y)) break;
                    e = x == e ? y : x;
                    if (s.Way.Exists(w => w.Edge == e) || m_Path.Check(e) == TrackPath.Kind.NoTrack) break;
                    forward = EntityManager.GetComponentData<Edge>(e).m_Start == node;
                }
            }
            return best;
        }

        /// <summary>How far from an end of a net the part between it and the next one goes.</summary>
        private float Mouth((Entity Edge, bool Forward, float From, float Length) w, bool behind)
        {
            if (!EntityManager.HasComponent<EdgeGeometry>(w.Edge)) return 0f;
            bool start = behind == w.Forward;
            EdgeGeometry g = EntityManager.GetComponentData<EdgeGeometry>(w.Edge);
            float3 mouth = start ? (g.m_Start.m_Left.a + g.m_Start.m_Right.a) * 0.5f : (g.m_End.m_Left.d + g.m_End.m_Right.d) * 0.5f;
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(w.Edge).m_Bezier;
            MathUtils.Distance(c.xz, mouth.xz, out float t);
            return MathUtils.Length(c.xz, start ? new Bounds1(0f, t) : new Bounds1(t, 1f));
        }

        private void Judge()
        {
            var key = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, "");
            if (m_Stretch != null && key.Equals(m_Judged) && UnityEngine.Time.frameCount - m_JudgedAt < 20) return;
            m_Judged = key;
            m_JudgedAt = UnityEngine.Time.frameCount;
            Stretch s = Walk(m_Start, m_End);
            if (s == null)
            {
                s = new Stretch();
                s.Wrong.Add(("始点と終点の間に分岐や踏切があるか、線路がつながっていません", En("There is a switch or railroad crossing between the start point and the end point, or the tracks are not connected")));
                m_Stretch = s;
                return;
            }
            m_Stretch = s;
            var first = s.Way[0]; var last = s.Way[s.Way.Count - 1];
            s.Start = Along(first.Edge, first.Forward, m_Start.T);
            s.End = last.From + Along(last.Edge, last.Forward, m_End.T);
            float wanted = s.Length;

            // Every node takes some of the nets beside it, and between it and this a piece of the track stays as it is. One close to an end moves that end.
            var nodes = new List<(float At, int Behind)>();         // "Behind": the net before it
            for (int i = 0; i < s.Way.Count; i++) if (i > 0) nodes.Add((s.Way[i].From, i - 1));
            foreach ((float at, int i) in nodes)
            {
                if (at < s.Start + Near) s.Start = math.max(s.Start, at + Mouth(s.Way[i + 1], true) + JointShape.Spare);
                else if (at > s.End - Near) s.End = math.min(s.End, at - Mouth(s.Way[i], false) - JointShape.Spare);
            }
            List<(float At, int Behind)> between = nodes.FindAll(n => n.At > s.Start && n.At < s.End);
            if (between.Count > 1)
            {
                s.At = (s.Start + s.End) * 0.5f;
                Look(s, first);
                if (s.Length <= Crossover.Longest + 0.5f) s.Wrong.Add(($"区間の中に線路のつなぎ目が {between.Count} か所あります。1 か所までの区間を選んでください", En($"This section has {between.Count} nodes; choose a section with at most one")));
                return;
            }
            int a, b;           // the nets beside the middle
            if (between.Count == 1)
            {
                (s.At, a) = between[0];
                b = a + 1;
                Edge ends = EntityManager.GetComponentData<Edge>(s.Way[a].Edge);
                s.Node = s.Way[a].Forward ? ends.m_End : ends.m_Start;
                if (m_Records.At(s.Node) != null) s.Wrong.Add(("この区間には、もう渡り線があります。直すときは、その渡り線をクリックしてください", En("This section already has a crossover; click it to change it")));
                else if (!Alike(s.Way[a], s.Way[b])) s.Wrong.Add(("区間の途中で、線路の並びが変わっています。変わる所を含まない区間を選んでください", En("The track layout changes within this section; choose a section where it does not")));
            }
            else
            {
                float middle = (s.Start + s.End) * 0.5f;
                a = b = math.max(0, s.Way.FindLastIndex(w => w.From <= middle));
            }
            float low = s.Way[a].From + Mouth(s.Way[a], true) + JointShape.Spare, high = s.Way[b].From + s.Way[b].Length - Mouth(s.Way[b], false) - JointShape.Spare;
            s.Start = math.max(s.Start, low); s.End = math.min(s.End, high);
            if (s.Node == Entity.Null) s.At = (s.Start + s.End) * 0.5f;
            else if (s.At < s.Start + 1f || s.At > s.End - 1f) s.End = s.Start;       // no room on one side of the node: too short, as told below
            s.Shorter = wanted - s.Length > 3f;

            Look(s, s.Way[a]);
            Choose(s);
            if (s.Wrong.Count > 0) return;
            if (s.Length < 10f) { s.Wrong.Add(("ここには短すぎて作れません。線路のつなぎ目や、ほかの渡り線から離れた所を選んでください", En("Too short here; choose a place farther from nodes and other crossovers"))); s.End = math.max(s.End, s.Start); return; }
            foreach (int i in new[] { a, b })
            {
                TrackPath.Kind k = m_Path.Check(s.Way[i].Edge);
                if (k == TrackPath.Kind.OfBuilding) { s.Wrong.Add(("建物に付属する線路には作れません", En("Tracks that belong to a building cannot be used"))); return; }
                if (k != TrackPath.Kind.Fine) { s.Wrong.Add(("この線路には対応していません", En("This track is not supported"))); return; }
                if (InTunnel(s.Way[i].Edge)) { s.Wrong.Add(("トンネルの線路には作れません", En("Not possible in a tunnel"))); return; }
            }
            Lay(s);
            Beside(s, a, b);
            Smooth(s);
        }

        /// <summary>For the picture in the menu.</summary>
        private void See(Stretch s) { if (s.Ways.Length == 0) return; m_Seen = s; Choose(s); }

        /// <summary>Which links are wanted is remembered as long as it is about tracks like these.</summary>
        private void Choose(Stretch s)
        {
            string kind = string.Join(" ", s.Ways) + "|" + string.Join(" ", s.Across.Select(x => x.ToString("0.0", CultureInfo.InvariantCulture)));
            if (kind != m_Kind) { m_Kind = kind; m_Off.Clear(); }
        }

        /// <summary>What the tracks are like, as seen along the way.</summary>
        private void Look(Stretch s, (Entity Edge, bool Forward, float From, float Length) w)
        {
            if (!(m_Rails.Tracks(w.Edge, w.Forward) is Straight.Arm arm)) return;
            s.Ways = arm.Ways;
            s.Across = arm.At;
        }

        private bool Alike((Entity Edge, bool Forward, float From, float Length) a, (Entity Edge, bool Forward, float From, float Length) b)
        {
            if (EntityManager.GetComponentData<PrefabRef>(a.Edge).m_Prefab != EntityManager.GetComponentData<PrefabRef>(b.Edge).m_Prefab) return false;
            Straight.Arm x = m_Rails.Tracks(a.Edge, a.Forward), y = m_Rails.Tracks(b.Edge, b.Forward);
            if (x == null || y == null || x.At.Length != y.At.Length) return false;
            for (int i = 0; i < x.At.Length; i++) if (x.Ways[i] != y.Ways[i] || math.abs(x.At[i] - y.At[i]) > 0.3f) return false;
            return true;
        }

        private bool InTunnel(Entity edge)
        {
            if (!EntityManager.HasComponent<Composition>(edge)) return false;
            Composition c = EntityManager.GetComponentData<Composition>(edge);
            return EntityManager.HasComponent<NetCompositionData>(c.m_Edge) && (EntityManager.GetComponentData<NetCompositionData>(c.m_Edge).m_Flags.m_General & CompositionFlags.General.Tunnel) != 0;
        }

        /// <summary>The curve the middle of it will have, the same as JointShape makes.</summary>
        private void Lay(Stretch s)
        {
            (_, _, float3 p, float3 from) = Place(s, s.Start);
            (_, _, float3 q, float3 to) = Place(s, s.End);
            s.Line = NetUtils.FitCurve(p, MathUtils.Normalize(from, from.xz), MathUtils.Normalize(to, to.xz), q);
            float2 x = math.normalizesafe(from.xz), y = math.normalizesafe(to.xz);
            s.Bend = math.acos(math.clamp(math.dot(x, y), -1f, 1f)) / math.max(1f, s.Length);
        }

        /// <summary>Not on the tracks at platforms. A net that goes on to a station gets a node on the way there: its rails are looked after by the station.</summary>
        private void Beside(Stretch s, int a, int b)
        {
            if (!m_Rails.AtStation(s.Way[a].Edge) && !m_Rails.AtStation(s.Way[b].Edge)) return;
            float3 here = Place(s, s.At).At;
            var stations = m_Display.Standing(true).FindAll(x => math.distance(new float2(x.Line.Origin.X, x.Line.Origin.Z), here.xz) < 900f).ConvertAll(x => (Line: x.Line, Survey: new Survey(x.Line)));
            bool At(float metres)
            {
                float3 p = Place(s, metres).At;
                foreach ((Alignment line, Survey survey) in stations)
                    if (survey.Locate(new System.Numerics.Vector3(p.x, p.y, p.z), out float x, out float up, out float z, 30f) && math.abs(x) < 80f && math.abs(up) < 3f && z > line.Z0 - 0.5f && z < line.Z1 + 0.5f) return true;
                return false;
            }
            const float near = Clear - 0.5f;      // see At
            for (float m = s.Start - near; m < s.End + near + 2f; m += 2f)
                if (At(math.clamp(math.min(m, s.End + near), 0f, s.Total))) { s.Wrong.Add(($"駅のホームがある所には作れません。ホームの端から {Clear:0} m 以上離してください", En($"Not possible at station platforms; stay at least {Clear:0} m away from their ends"))); return; }
            if (m_Rails.AtStation(s.Way[a].Edge) && Between(s.Way[a].From, s.Start, At)) s.Nodes.Add(s.Start - JointShape.Spare);
            if (m_Rails.AtStation(s.Way[b].Edge) && Between(s.End, s.Way[b].From + s.Way[b].Length, At)) s.Nodes.Add(s.End + JointShape.Spare);
        }

        private static bool Between(float from, float to, Func<float, bool> at)
        {
            for (float m = from; m <= to; m += 3f) if (at(m)) return true;
            return to - 0.6f > from && at(to - 0.6f);       // the station may end where the track does
        }

        /// <summary>The new rails lie on one curve from end to end; the track has to run nearly like that already.</summary>
        private void Smooth(Stretch s)
        {
            if (s.Bend * s.Length > Turning) { s.Wrong.Add(("カーブがきつすぎます。もっとゆるやかな所か、短い区間を選んでください", En("The curve is too tight; choose a place where the track is straighter, or a shorter section"))); return; }
            float off = 0f, up = 0f;
            for (int i = 1; i < 16; i++)
            {
                float3 p = Place(s, math.lerp(s.Start, s.End, i / 16f)).At;
                off = math.max(off, MathUtils.Distance(s.Line.xz, p.xz, out float t));
                up = math.max(up, math.abs(MathUtils.Position(s.Line, t).y - p.y));
            }
            if (off > Straying) s.Wrong.Add(("区間の途中で、カーブの曲がり方が変わっています。まっすぐな所か、同じカーブが続く所を選んでください", En("The curve changes within this section; choose a place where the track is straight or keeps the same curve")));
            else if (up > Rising) s.Wrong.Add(("区間の途中で、坂の傾きが変わっています。傾きが同じ所を選んでください", En("The slope changes within this section; choose a place where the slope stays the same")));
        }

        // ------------------------------------------------------------ making it

        private void Start()
        {
            Stretch s = m_Stretch;
            m_Cutting = new List<TrackCuts.Cut>();
            // the one in the middle comes first
            foreach (float m in s.Node == Entity.Null ? new[] { s.At }.Concat(s.Nodes) : s.Nodes) { var (edge, t, at, _) = Place(s, m); m_Cutting.Add(new TrackCuts.Cut { Track = edge, T = t, At = at }); }
            m_Making = s;
            m_Frames = m_Cutting.Count > 0 ? 0 : 100;
        }

        /// <summary>Orders the nodes, applies them with the next frame, and looks at the result a little later; as StationToolSystem does.</summary>
        private void Make()
        {
            try
            {
                switch (m_Frames++)
                {
                    case 0: applyMode = ApplyMode.Clear; m_Cuts.Order(m_Cutting); return;
                    case 1:
                        m_Cuts.Drop();
                        EntityManager.DestroyEntity(m_OldOrders);
                        string refused = "";
                        bool fine = m_Cuts.StillThere(m_Cutting) && !m_OriginalDeletedSystem.GetOriginalDeletedResult(0) && m_Cuts.Harmless(m_ErrorQuery, m_Display, m_PrefabSystem, out refused);
                        applyMode = fine ? ApplyMode.Apply : ApplyMode.Clear;
                        if (fine) return;
                        Mod.Log.Warn("The game refused the node for a crossover: " + refused);
                        Announce("ここには作れませんでした。線路の下に新しい柱を立てられない所です。少しずらしてください", En("It could not be built here: a new column cannot be placed under the track. Try a slightly different place"), TooltipColor.Error);
                        break;
                    case 2: case 3: case 4: return;
                    default:
                        int there = m_Cutting.Count > 0 ? m_Cuts.Level(m_Cutting) : 0;
                        Entity node = m_Making.Node != Entity.Null ? m_Making.Node : m_Cuts.NodeAt(m_Cutting[0]);
                        if (node == Entity.Null || there < m_Cutting.Count || !Ends(node, out _, out _))
                        {
                            Mod.Log.Error($"The node for a crossover is not there: {m_Making.At:0.0} m along {m_Making.Way.Count} nets, {there} of {m_Cutting.Count} nodes made");
                            Announce("渡り線を作れませんでした。線路が変わっていないか確かめて、もう一度試してください", En("The crossover could not be built; check whether the track has changed, and try again"), TooltipColor.Error);
                            break;
                        }
                        Finish(node);
                        return;
                }
            }
            catch (Exception e)
            {
                Mod.Log.Error(e, "Could not make the crossover");
                m_Cuts.Drop();
                applyMode = ApplyMode.Clear;
                Announce("渡り線を作れませんでした（理由は Logs/StationMaker.log）", En("The crossover could not be built (reason in Logs/StationMaker.log)"), TooltipColor.Error);
            }
            m_Making = null;
            m_Cutting = null;
        }

        private void Finish(Entity node)
        {
            Stretch s = m_Making;
            float3 ahead = MathUtils.Position(s.Line, 1f) - MathUtils.Position(s.Line, 0f);
            var made = new Switch { Node = node, Way = math.normalizesafe(ahead.xz), Before = s.At - s.Start, After = s.End - s.At, Shape = Settings.Crossover };
            m_Making = null;
            made.Pairs.AddRange(Pairs);
            m_Records.Set(made);
            m_Joints.Again(node);
            m_Joints.Later(node);
            Mod.Log.Info($"A crossover at {EntityManager.GetComponentData<Node>(node).m_Position}, node {node.Index}: {made.Before:0.0} + {made.After:0.0} m, shape {made.Shape}, links {string.Join(" ", made.Pairs.Select(p => $"{p.A + 1}-{p.B + 1}"))} of tracks [{string.Join(" ", s.Ways)}] at [{string.Join(" ", s.Across.Select(x => x.ToString("0.0", CultureInfo.InvariantCulture)))}]{(s.Nodes.Count > 0 ? $", {s.Nodes.Count} more nodes beside a station" : "")}; {m_Records.Count} in this city");
            Forget();
            Announce($"渡り線を作りました（{made.Before + made.After:0} m）", En($"Crossover built ({made.Before + made.After:0} m)"), TooltipColor.Success);
        }

        // ------------------------------------------------------------ drawing and talking

        private void Tell(string ja, string en, TooltipColor color = TooltipColor.Info) => m_Lines.Add(new Line { Text = Mod.Japanese ? ja : en, Color = color });

        private void Announce(string ja, string en, TooltipColor color)
        {
            m_News = new Line { Text = Mod.Japanese ? ja : en, Color = color };
            m_NewsUntil = UnityEngine.Time.realtimeSinceStartup + 7f;
        }

        private const float OverRail = 0.6f;

        private bool High(float3 at)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            return heights.isCreated && at.y - TerrainUtils.SampleHeight(ref heights, at) > 1.5f;
        }

        private void Circle(OverlayRenderSystem.Buffer buffer, Color color, float3 at, float size)
        {
            bool high = High(at);
            if (high) at.y += OverRail;
            buffer.DrawCircle(color, color, 0f, high ? 0 : OverlayRenderSystem.StyleFlags.Projected, new float2(0f, 1f), at, size);
        }

        private void Mark(float3 at, bool good)
        {
            OverlayRenderSystem.Buffer buffer = m_Overlay.GetBuffer(out JobHandle dependencies);
            dependencies.Complete();
            Circle(buffer, good ? s_End : s_BadEnd, at, 7f);
        }

        private void Draw(Stretch s, IEnumerable<(int A, int B)> pairs, int shape, Color band, Color ends)
        {
            OverlayRenderSystem.Buffer buffer = m_Overlay.GetBuffer(out JobHandle dependencies);
            dependencies.Complete();
            if (s == null || s.Way.Count == 0 || s.Length < 5f)
            {
                if (m_HasStart) { Circle(buffer, ends, m_Start.Position, 5f); Circle(buffer, ends, m_End.Position, 5f); }
                return;
            }
            Bezier4x3 line = s.Line;
            if (math.all(line.a == line.d)) { Lay(s); line = s.Line; }
            bool high = High(line.a) || High(line.d) || High(MathUtils.Position(line, 0.5f));
            OverlayRenderSystem.StyleFlags flags = high ? 0 : OverlayRenderSystem.StyleFlags.Projected;
            if (high) line.y += OverRail;
            buffer.DrawCurve(band, band, 0f, flags, line, s.Half * 2f + 3f, default);
            Circle(buffer, ends, s.Line.a, 4f);
            Circle(buffer, ends, s.Line.d, 4f);
            if (s.Across.Length < 2) return;
            float3 from = MathUtils.StartTangent(line), to = MathUtils.EndTangent(line);
            float2 f = math.normalizesafe(from.xz), t = math.normalizesafe(to.xz);
            void One(int i, int j)
            {
                float3 p = line.a, q = line.d;
                p.xz += new float2(f.y, -f.x) * s.Across[i]; q.xz += new float2(t.y, -t.x) * s.Across[j];
                buffer.DrawCurve(s_Link, s_Link, 0f, flags, NetUtils.FitCurve(p, MathUtils.Normalize(from, from.xz), MathUtils.Normalize(to, to.xz), q), 0.9f, default);
            }
            foreach ((int a, int b) in pairs)
            {
                if (a >= s.Across.Length || b >= s.Across.Length) continue;
                if ((shape & Crossover.ToRight) != 0) One(a, b);
                if ((shape & Crossover.ToLeft) != 0) One(b, a);
            }
        }
    }
}
