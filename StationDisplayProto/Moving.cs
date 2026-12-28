using System;
using System.Collections.Generic;
using System.Reflection;
using Colossal.Mathematics;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Building = Game.Buildings.Building;
using SubNet = Game.Net.SubNet;
using Color = UnityEngine.Color;
using Transform = Game.Objects.Transform;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // The game's own tool for relocating a building, with a station in hand. The game moves the station itself, its columns, paths and stops. Its tracks would be laid anew by the game, on the
    // ground at the height of the ground; so they stay out of the tool's sight (PutAside) and are taken along here, as they are, the moment the station is put down. Tracks from outside stay where
    // they are, and their nodes too: those of the station get nodes of their own there. The buildings that go with the station follow it as ever (Follow).
    //
    // The game looks only at the station's lot when it says whether there is room. What the whole of it needs is looked at here, but the player is only told: stations of every kind can be put down
    // wherever the game lets them, except beyond the edge of the map.
    public partial class DisplaySystem
    {
        /// <summary>A place on the ground that has to suit the station: how much higher the ground is there now. High: under tracks in the air.</summary>
        private struct Spot { public float3 At; public float Off; public bool High, Wet; }
        /// <summary>A place on one of its tracks. Over: beyond the platforms; Tip: near the end of a track that goes on outside.</summary>
        private struct OnRail { public float3 At; public bool Over, Tip, High; }

        private sealed class Moving
        {
            public Entity Station; public Transform From;
            public float2[] Ring; public float2 LotLow, LotHigh;                              // all as seen from the station
            public readonly List<Bezier4x3> Rails = new List<Bezier4x3>();
            public readonly List<OnRail> Places = new List<OnRail>();
            public readonly List<Spot> Spots = new List<Spot>();
            public readonly List<float3> Ends = new List<float3>();                            // where tracks go on outside
            public readonly List<(float3 At, float3 Out)> Tips = new List<(float3, float3)>();  // where its tracks end, whether others go on there or not, and which way they would go on
            public readonly List<float2[]> Lodgers = new List<float2[]>();
            public readonly HashSet<Entity> Own = new HashSet<Entity>();                        // nets and buildings that go along
            public readonly List<float2[]> Locked = new List<float2[]>();                     // map tiles that are not owned, on the map
            public bool OverRoad;                                                             // it is made to stand over one
            public bool Lacks;                                                                // a part of its platforms will have no track
            public bool Tears;                                                                // a crossover where it parts from the tracks outside
            public Entity Marked;                                                             // the preview that got its Error from here
            public Transform Last; public int LookIn; public string Bad; public bool Stop;       // Bad: told about this place, all of it; Stop: it cannot go there
            public List<string> Told = new List<string>();
            public string Objects = ""; public int Noted;                                     // what the game objects to, as last written to the log
        }

        private static readonly FieldInfo s_InHand = typeof(ObjectToolSystem).GetField("m_MovingObject", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly object s_MovesOne = new object();       // who asks for small sizes
        private Moving m_Moving;
        private readonly List<Entity> m_StillHidden = new List<Entity>();        // by this mod: whatever goes wrong, they are seen again
        private int m_LookForLeft;
        private Entity m_LetGo, m_PutDown;
        private int m_LetGoFor;
        private OverlayRenderSystem m_Lines;
        private bool m_MovingFailed, m_FollowFailed;
        /// <summary>Nothing goes along with the stations any more until a city is loaded again.</summary>
        internal void FollowFailed() { m_FollowFailed = true; m_MovedNow.Clear(); m_Joint.Clear(); }

        /// <summary>Its ends have to come away this far from where they were, metres: what is left between them and the tracks outside has to be long enough to lay a track there.</summary>
        private const float Away = 12f;
        /// <summary>Water that counts, metres.</summary>
        private const float Deep = 0.2f;
        private WaterSystem m_Water;
        private EntityQuery? m_Tiles;

        /// <summary>What the player is told at the cursor.</summary>
        internal readonly List<StationToolSystem.Line> MovingLines = new List<StationToolSystem.Line>();

        /// <summary>The station the game's tool has in hand; Null when there is none, or it cannot be told.</summary>
        private Entity InHand() => m_ObjectTool != null && s_InHand?.GetValue(m_ObjectTool) is Entity e ? e : Entity.Null;

        /// <summary>Why this station has to stay where it is; null when it can be moved. "later": it is not because of the station itself, and will pass.</summary>
        private string WhyNot(Entity station, out bool later)
        {
            later = true;
            if (m_MovingFailed || m_FollowFailed || m_OwnFailed || m_AsideFailed)
                return Mod.Japanese ? "線路を一緒に動かす処理が、エラーで止まっているためです。\n\n都市を読み込み直してから、もう一度試してください。"
                    : En("An error has stopped the part of the mod that moves the tracks with the station.\n\nLoad the city again, and then try once more.");
            if (Stands(station) && !m_Stood.ContainsKey(station))
                return Mod.Japanese ? "駅を動かす準備がまだできていないためです。\n\n少し待ってから、もう一度試してください。" : En("The station is not ready to be moved yet.\n\nWait a moment, and then try again.");
            later = false;
            if (!IsStation(station, out bool whole) || ShapeOf(station) == null)
                return Mod.Japanese ? "敷いてある線路の形に合わせて作っているためです。" : En("It is shaped to fit the tracks it stands on.");
            if (!whole)
                return Mod.Japanese ? "駅の一部になっていない線路があるためです。駅を選んで「駅の一部にする」を押すと、再配置できるようになることがあります。"
                    : En("Some of its tracks are not part of the station. Selecting the station and clicking \"Make part of the station\" may make it possible.");
            return null;
        }

        /// <summary>Does a track run along its platforms that will not come with it? It is no reason to leave the station where it is: the player lays one there again.</summary>
        private bool Lacks(Entity station, StationShape shape)
        {
            m_TrackSite ??= new Site(World);
            HashSet<Entity> made = null;       // what the station's own tracks will take the place of
            foreach (StationShape s in Levels(shape))
            {
                var survey = new Survey(s.Line);
                foreach (Entity track in m_TrackSite.TracksUnder(s, true))
                {
                    if (BelongsTo(track, station) || Extent(s, survey, track).Under < 5f) continue;
                    if (made == null) { made = new HashSet<Entity>(); foreach (Longer l in Lengthen(station, shape).Values) made.UnionWith(l.Instead); }
                    if (!made.Contains(track)) return true;
                }
            }
            return false;
        }

        /// <summary>The station, and the platforms below where it stands on two crossing tracks.</summary>
        private static StationShape[] Levels(StationShape shape) => shape.Cross == null ? new[] { shape } : new[] { shape, shape.Cross.Lower };

        /// <summary>A track as it will be when it goes up to the end of the platforms: its curve, and where that starts and ends on the old one (0 to 1).</summary>
        private sealed class Longer { public Bezier4x3 Curve; public float From, To = 1f; public readonly List<Entity> Instead = new List<Entity>(); }

        /// <summary>
        /// A station may reach a little past the last node of its tracks. No node can be made at the end of its platforms then, as that is too near to the other one, and the track beyond stays on its own. When the
        /// station is relocated its own tracks are made longer, up to where the platforms end, along the line of the track they take the place of. Gets those where that can be done.
        /// </summary>
        private Dictionary<Entity, Longer> Lengthen(Entity station, StationShape shape)
        {
            try { return FindLonger(station, shape); }
            catch (Exception e) { Mod.Log.Error(e, $"Could not make the tracks of station {station.Index} longer; they go along as they are"); return new Dictionary<Entity, Longer>(); }
        }

        private Dictionary<Entity, Longer> FindLonger(Entity station, StationShape shape)
        {
            var r = new Dictionary<Entity, Longer>();
            List<Entity> own = OwnRails(station).FindAll(EntityManager.HasComponent<Edge>);
            var mine = new HashSet<Entity>(own);
            (StationShape Shape, Survey Survey)[] levels = Array.ConvertAll(Levels(shape), s => (s, new Survey(s.Line)));
            foreach (Entity track in own)
            {
                (StationShape its, Survey survey) = levels[0];
                float most = 0f;
                foreach ((StationShape s, Survey v) in levels) { float under = Extent(s, v, track).Under; if (under > most) { most = under; its = s; survey = v; } }
                if (most <= 0f) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(track);
                Bezier4x3 c = EntityManager.GetComponentData<Curve>(track).m_Bezier;
                bool Along(float t, out float z) { float3 p = MathUtils.Position(c, t); return survey.Locate(new System.Numerics.Vector3(p.x, p.y, p.z), out _, out _, out z, 60f); }
                foreach (bool start in new[] { true, false })
                {
                    Entity node = start ? ends.m_Start : ends.m_End;
                    if (Outside(node, new HashSet<Entity> { track }).Exists(mine.Contains)) continue;      // it goes on in the station
                    List<Entity> on = Outside(node, mine).FindAll(e => IsRail(e) && EntityManager.HasComponent<Edge>(e));
                    if (on.Count == 0 || !Along(start ? 0f : 1f, out float end) || !Along(start ? 0.05f : 0.95f, out float inner)) continue;
                    float way = end > inner ? 1f : -1f, goal = way > 0f ? its.Line.Z1 + 0.5f : its.Line.Z0 - 0.5f, more = (goal - end) * way;
                    if (more < 1f || more > WorthANode + 1f) continue;
                    float At(float k) => start ? -k : 1f + k;
                    float low = 0f, high = more / math.max(1f, MathUtils.Length(c));
                    bool fits = true;
                    for (int i = 0; i < 8 && (fits = Along(At(high), out float z)) && (z - goal) * way < 0f; i++) { low = high; high *= 1.5f; }
                    if (!fits) continue;
                    for (int i = 0; i < 20; i++) { float k = (low + high) / 2f; if (Along(At(k), out float z) && (z - goal) * way < 0f) low = k; else high = k; }
                    // it has to get there, and without turning back on the way: a curve goes on in its own way outside of its ends
                    float last = end;
                    for (int i = 1; i <= 16 && fits; i++) { fits = Along(At(high * i / 16f), out float z) && (z - last) * way > 0f; last = z; }
                    if (!fits || math.abs(last - goal) > 0.2f) continue;
                    // the platforms were built along the track that lies there
                    List<Entity> instead = on.FindAll(e =>
                    {
                        Bezier4x3 o = EntityManager.GetComponentData<Curve>(e).m_Bezier;
                        for (int i = 1; i <= 8; i++) { float3 p = MathUtils.Position(c, At(high * i / 8f)); if (MathUtils.Distance(o.xz, p.xz, out float t) > 1f || math.abs(MathUtils.Position(o, t).y - p.y) > 0.5f) return false; }
                        return true;
                    });
                    if (instead.Count == 0) continue;
                    if (!r.TryGetValue(track, out Longer l)) r[track] = l = new Longer();
                    if (start) l.From = At(high); else l.To = At(high);
                    l.Instead.AddRange(instead);
                    l.Curve = MathUtils.Cut(c, new float2(l.From, l.To));
                }
            }
            return r;
        }

        /// <summary>The outline of a station of this kind, as seen from it.</summary>
        private float2[] RingOf(Entity prefab, StationShape shape)
        {
            if (Footprints.Outlined(shape.Name, out float2[] ring, out _) || (ring = Footprints.Now(shape)) != null) return ring;
            Bounds3 b = EntityManager.GetComponentData<ObjectGeometryData>(prefab).m_Bounds;
            return new[] { b.min.xz, new float2(b.max.x, b.min.z), b.max.xz, new float2(b.min.x, b.max.z) };
        }

        // ------------------------------------------------------------ picked up and put down

        private void PickUp(Entity station)
        {
            StationShape shape = ShapeOf(station);
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(station).m_Prefab;
            Transform from = PlaceOf(station), back = ObjectUtils.InverseTransform(from);
            var m = new Moving { Station = station, From = from, Ring = RingOf(prefab, shape), OverRoad = shape.Over != null, Lacks = Lacks(station, shape) };
            if (EntityManager.HasComponent<BuildingTerraformData>(prefab)) { BuildingTerraformData flat = EntityManager.GetComponentData<BuildingTerraformData>(prefab); m.LotLow = flat.m_Smooth.xy; m.LotHigh = flat.m_Smooth.zw; }
            TerrainHeightData heights = m_Terrain.GetHeightData();
            float Off(float3 at) { float3 p = ObjectUtils.LocalToWorld(from, at); return heights.isCreated ? TerrainUtils.SampleHeight(ref heights, p) - p.y : 0f; }

            m_Water ??= World.GetOrCreateSystemManaged<WaterSystem>();
            WaterSurfaceData<SurfaceWater> water = m_Water.GetSurfaceData(out JobHandle wait);
            wait.Complete();
            bool Wet(float3 at) { float3 p = ObjectUtils.LocalToWorld(from, at); return water.isCreated && WaterUtils.SampleDepth(ref water, p) > Deep; }

            m.Own.Add(station);
            List<Entity> rails = OwnRails(station);
            var mine = new HashSet<Entity>(rails);
            Dictionary<Entity, Longer> longer = Lengthen(station, shape);
            foreach (Entity e in rails)
            {
                m.Own.Add(e);
                if (!EntityManager.HasComponent<Edge>(e)) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(e);
                Curve curve = EntityManager.GetComponentData<Curve>(e);
                Bezier4x3 was = curve.m_Bezier;
                if (longer.TryGetValue(e, out Longer l)) { curve.m_Bezier = l.Curve; curve.m_Length = MathUtils.Length(l.Curve); }
                Bezier4x3 c = curve.m_Bezier;
                m.Rails.Add(new Bezier4x3(ObjectUtils.WorldToLocal(back, c.a), ObjectUtils.WorldToLocal(back, c.b), ObjectUtils.WorldToLocal(back, c.c), ObjectUtils.WorldToLocal(back, c.d)));
                bool open0 = Outside(ends.m_Start, mine).Count > 0, open1 = Outside(ends.m_End, mine).Count > 0;
                if (!Outside(ends.m_Start, new HashSet<Entity> { e }).Exists(mine.Contains)) m.Tips.Add((m.Rails[m.Rails.Count - 1].a, -MathUtils.StartTangent(m.Rails[m.Rails.Count - 1])));
                if (!Outside(ends.m_End, new HashSet<Entity> { e }).Exists(mine.Contains)) m.Tips.Add((m.Rails[m.Rails.Count - 1].d, MathUtils.EndTangent(m.Rails[m.Rails.Count - 1])));
                if (open0) m.Ends.Add(ObjectUtils.WorldToLocal(back, was.a));
                if (open1) m.Ends.Add(ObjectUtils.WorldToLocal(back, was.d));
                int n = (int)math.clamp(math.ceil(curve.m_Length / 4f), 2f, 200f);
                for (int i = 0; i <= n; i++)
                {
                    float3 at = MathUtils.Position(m.Rails[m.Rails.Count - 1], i / (float)n);
                    float along = curve.m_Length * i / n, off = Off(at);
                    bool high = off < -3.9f;        // the game builds a viaduct from 4 m on
                    m.Places.Add(new OnRail { At = at, Over = !Room.Inside(m.Ring, at.xz), Tip = open0 && along < 6f || open1 && curve.m_Length - along < 6f, High = high });
                    if ((i & 1) == 0) m.Spots.Add(new Spot { At = at, Off = off, High = high, Wet = Wet(at) });
                }
            }
            if (m.Places.Count == 0) throw new InvalidOperationException("the station has no tracks");
            // all round the platforms, at the height of the tracks beside each place
            foreach (float2 p in m.Ring)
            {
                OnRail by = Beside(m, p);
                float3 at = new float3(p.x, by.At.y, p.y);
                m.Spots.Add(new Spot { At = at, Off = Off(at), High = by.High, Wet = Wet(at) });
            }
            // the square and the hall
            for (int i = 0; i <= 4; i++)
                for (int j = 0; j <= 4; j++)
                {
                    float2 p = math.lerp(m.LotLow, m.LotHigh, new float2(i, j) / 4f);
                    var at = new float3(p.x, 0f, p.y);
                    m.Spots.Add(new Spot { At = at, Off = Off(at), Wet = Wet(at) });
                }
            if (EntityManager.HasBuffer<InstalledUpgrade>(station)) foreach (InstalledUpgrade u in EntityManager.GetBuffer<InstalledUpgrade>(station, true)) m.Own.Add(u.m_Upgrade);
            var switches = World.GetExistingSystemManaged<SwitchRecords>();
            foreach (Entity e in rails)
                if (switches != null && EntityManager.HasComponent<Edge>(e))
                {
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    m.Tears |= switches.At(ends.m_Start) != null && Outside(ends.m_Start, mine).Count > 0 || switches.At(ends.m_End) != null && Outside(ends.m_End, mine).Count > 0;
                }
            m_Tiles ??= GetEntityQuery(ComponentType.ReadOnly<Game.Areas.MapTile>(), ComponentType.ReadOnly<Native>(), ComponentType.ReadOnly<Game.Areas.Node>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            using (NativeArray<Entity> tiles = m_Tiles.Value.ToEntityArray(Allocator.Temp))
                foreach (Entity e in tiles)
                {
                    DynamicBuffer<Game.Areas.Node> corners = EntityManager.GetBuffer<Game.Areas.Node>(e, true);
                    if (corners.Length < 3) continue;
                    var tile = new float2[corners.Length];
                    for (int i = 0; i < tile.Length; i++) tile[i] = corners[i].m_Position.xz;
                    m.Locked.Add(tile);
                }
            // those it stands on already do not matter
            m.Locked.RemoveAll(l => m.Spots.Exists(s => Room.Inside(l, ObjectUtils.LocalToWorld(from, s.At).xz)));
            m_Moving = m;       // from here on it has to be let go of again
            foreach (KeyValuePair<Entity, Tie> tie in m_Ties)
            {
                if (tie.Value.Station != station || tie.Value.Away || !Stands(tie.Key)) continue;
                m.Own.Add(tie.Key);
                if (OutlineOf(tie.Key, PlaceOf(tie.Key)) is float2[] its)
                {
                    float y = PlaceOf(tie.Key).m_Position.y;
                    float3[] at = Array.ConvertAll(its, p => ObjectUtils.WorldToLocal(back, new float3(p.x, y, p.y)));
                    m.Lodgers.Add(Array.ConvertAll(at, p => p.xz));
                    foreach (float3 p in at) m.Spots.Add(new Spot { At = p, Off = Off(p), Wet = Wet(p) });
                }
                Hide(tie.Key, 0);         // as the game does with what is being moved: it is in nobody's way, and not seen where it will not be
            }
            // The game takes the station for a box above 7 m, and that would be in the way of what its outline is not.
            Small.Want(s_MovesOne, new HashSet<Entity> { prefab });
            Mod.Log.Info($"{shape.Name} {station.Index} is being relocated: {m.Rails.Count} tracks, {m.Lodgers.Count} buildings go with it");
        }

        private void Hide(Entity e, int depth)
        {
            if (!EntityManager.Exists(e) || EntityManager.HasComponent<Hidden>(e) || EntityManager.HasComponent<Deleted>(e) || depth > 4) return;
            m_StillHidden.Add(e);
            EntityManager.AddComponent<Hidden>(e);
            if (!EntityManager.HasComponent<BatchesUpdated>(e)) EntityManager.AddComponent<BatchesUpdated>(e);
            if (!EntityManager.HasBuffer<Game.Objects.SubObject>(e)) return;
            using NativeArray<Game.Objects.SubObject> parts = EntityManager.GetBuffer<Game.Objects.SubObject>(e, true).ToNativeArray(Allocator.Temp);
            foreach (Game.Objects.SubObject p in parts) Hide(p.m_SubObject, depth + 1);
        }

        /// <summary>The tool has put the station down, or the player has thought better of it.</summary>
        private void LetGo()
        {
            Moving m = m_Moving;
            m_Moving = null;
            MovingLines.Clear();
            if (m == null) return;
            m_LetGo = m.Station;
            m_LetGoFor = 3;
            Small.Want(s_MovesOne, null);
            ShowAgain();
            // in its full size again: trees and the like at its new place are looked at once more
            if (m_PutDown == m.Station && Stands(m.Station) && !EntityManager.HasComponent<Updated>(m.Station)) EntityManager.AddComponent<Updated>(m.Station);
            m_PutDown = Entity.Null;
        }

        private void ShowAgain()
        {
            while (m_StillHidden.Count > 0)
            {
                Entity e = m_StillHidden[m_StillHidden.Count - 1];
                m_StillHidden.RemoveAt(m_StillHidden.Count - 1);
                if (!EntityManager.Exists(e) || !EntityManager.HasComponent<Hidden>(e)) continue;
                EntityManager.RemoveComponent<Hidden>(e);
                if (!EntityManager.HasComponent<BatchesUpdated>(e)) EntityManager.AddComponent<BatchesUpdated>(e);
            }
        }

        /// <summary>
        /// Every second or so while nothing is being relocated: is all that was changed for it as it was before? What is not is put right, and noted, as it should not happen. The game and other mods
        /// use the same things, and would go on with what was left behind.
        /// </summary>
        private void LookForLeftovers()
        {
            if (m_Moving != null || m_LetGoFor > 0 || m_LookForLeft-- > 0) return;
            m_LookForLeft = 60;
            if (m_StillHidden.Count > 0) { Mod.Log.Warn($"{m_StillHidden.Count} objects were still hidden after a station had been relocated; they are shown again"); ShowAgain(); }
            if (Small != null && Small.Wants(s_MovesOne)) { Mod.Log.Warn("A station was still small after it had been relocated; it has its size again"); Small.Want(s_MovesOne, null); }
            if (MovingLines.Count > 0) { Mod.Log.Warn("Texts about a station being relocated were still there"); MovingLines.Clear(); }
        }

        private void ForgetMoving() { m_HeldStops.Clear(); m_SpareNets.Clear(); m_Veiled.Clear(); m_NoteFailed = false; m_StillHidden.Clear(); m_Moving = null; m_LetGo = m_PutDown = Entity.Null; m_LetGoFor = 0; m_MovingFailed = m_FollowFailed = false; MovingLines.Clear(); Small?.Want(s_MovesOne, null); }

        /// <summary>
        /// Tracks carry electricity, and the game keeps a net of its own for that: a point for each track and for each node, and a line between them. The end of this track leads to another node now,
        /// so that needs a point as well. It is not only for the current: when a city is opened, the game takes it for granted that both nodes of such a track have one, and goes down if not.
        /// The same goes for water, should a track ever come with pipes.
        /// </summary>
        private void Wire(Entity old, Entity own, Entity edge)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<ElectricityNodeConnection>(edge))
            {
                ElectricityFlowSystem flow = World.GetOrCreateSystemManaged<ElectricityFlowSystem>();
                if (!em.HasComponent<ElectricityNodeConnection>(own)) em.AddComponentData(own, new ElectricityNodeConnection { m_ElectricityNode = One(flow.nodeArchetype) });
                Entity middle = em.GetComponentData<ElectricityNodeConnection>(edge).m_ElectricityNode, now = em.GetComponentData<ElectricityNodeConnection>(own).m_ElectricityNode;
                Entity before = em.HasComponent<ElectricityNodeConnection>(old) ? em.GetComponentData<ElectricityNodeConnection>(old).m_ElectricityNode : Entity.Null;
                foreach (Entity e in Between(middle))
                {
                    if (!em.HasComponent<ElectricityFlowEdge>(e)) continue;
                    ElectricityFlowEdge f = em.GetComponentData<ElectricityFlowEdge>(e);
                    if (f.m_Start != before && f.m_End != before) continue;
                    em.AddComponent<Deleted>(e);
                    ElectricityGraphUtils.CreateFlowEdge(em, flow.edgeArchetype, f.m_Start == before ? now : f.m_Start, f.m_End == before ? now : f.m_End, f.direction, f.m_Capacity);
                }
            }
            if (em.HasComponent<WaterPipeNodeConnection>(edge))
            {
                WaterPipeFlowSystem flow = World.GetOrCreateSystemManaged<WaterPipeFlowSystem>();
                if (!em.HasComponent<WaterPipeNodeConnection>(own)) em.AddComponentData(own, new WaterPipeNodeConnection { m_WaterPipeNode = One(flow.nodeArchetype) });
                Entity middle = em.GetComponentData<WaterPipeNodeConnection>(edge).m_WaterPipeNode, now = em.GetComponentData<WaterPipeNodeConnection>(own).m_WaterPipeNode;
                Entity before = em.HasComponent<WaterPipeNodeConnection>(old) ? em.GetComponentData<WaterPipeNodeConnection>(old).m_WaterPipeNode : Entity.Null;
                foreach (Entity e in Between(middle))
                {
                    if (!em.HasComponent<WaterPipeEdge>(e)) continue;
                    WaterPipeEdge f = em.GetComponentData<WaterPipeEdge>(e);
                    if (f.m_Start != before && f.m_End != before) continue;
                    em.AddComponent<Deleted>(e);
                    WaterPipeGraphUtils.CreateFlowEdge(em, flow.edgeArchetype, f.m_Start == before ? now : f.m_Start, f.m_End == before ? now : f.m_End, f.m_FreshCapacity, f.m_SewageCapacity);
                }
            }

            Entity One(EntityArchetype kind) { using NativeArray<Entity> one = em.CreateEntity(kind, 1, Allocator.Temp); return one[0]; }

            List<Entity> Between(Entity point)
            {
                var r = new List<Entity>();
                if (em.HasBuffer<ConnectedFlowEdge>(point)) foreach (ConnectedFlowEdge c in em.GetBuffer<ConnectedFlowEdge>(point, true)) if (!em.HasComponent<Deleted>(c.m_Edge)) r.Add(c.m_Edge);
                return r;
            }
        }

        /// <summary>Was it the game's tool that has just moved this station? For any other see BringTracks.</summary>
        private bool IsRelocated(Entity station, Transform from, Transform to) => (math.distance(from.m_Position.xz, to.m_Position.xz) > 0.01f || math.length(math.mul(math.inverse(from.m_Rotation), to.m_Rotation).value.xyz) > 5e-5f)     // the ground may lift it a little while it is in hand
            && (m_Moving != null ? m_Moving.Station == station : m_LetGoFor > 0 && m_LetGo == station);

        /// <summary>
        /// Takes the tracks of a station to where that is now. Their shape and height stay as they are, seen from the station. At a node where tracks from outside end as well they part from these.
        /// </summary>
        private void CarryTracks(Entity station, Transform from, Transform to)
        {
            m_PutDown = station;
            m_Relocated.Add(station);
            m_JoinSoon.Remove(station);         // others may be under it by now
            Transform back = ObjectUtils.InverseTransform(from);
            quaternion turn = math.mul(to.m_Rotation, math.inverse(from.m_Rotation));
            float3 P(float3 p) => ObjectUtils.LocalToWorld(to, ObjectUtils.WorldToLocal(back, p));
            List<Entity> edges = OwnRails(station).FindAll(EntityManager.HasComponent<Edge>);
            var mine = new HashSet<Entity>(edges);
            Dictionary<Entity, Longer> longer = Lengthened(station, from);
            var tips = new Dictionary<Entity, (float3 At, float3 Way)>();        // nodes at the new ends of these
            var nodes = new HashSet<Entity>();
            var changed = new HashSet<Entity>();
            var parted = new Dictionary<Entity, Entity>();
            SwitchRecords switches = World.GetExistingSystemManaged<SwitchRecords>();
            foreach (Entity e in edges)
            {
                Edge ends = EntityManager.GetComponentData<Edge>(e);
                ends.m_Start = Mine(ends.m_Start, e);
                ends.m_End = Mine(ends.m_End, e);
                EntityManager.SetComponentData(e, ends);
                Curve c = EntityManager.GetComponentData<Curve>(e);
                if (longer.TryGetValue(e, out Longer l))
                {
                    c.m_Bezier = l.Curve;
                    c.m_Length = MathUtils.Length(l.Curve);
                    if (l.From < 0f) tips[ends.m_Start] = (l.Curve.a, MathUtils.StartTangent(l.Curve));
                    if (l.To > 1f) tips[ends.m_End] = (l.Curve.d, MathUtils.EndTangent(l.Curve));
                    // stops and the like know their places on it as parts of its length
                    if (EntityManager.HasBuffer<Game.Objects.SubObject>(e))
                        foreach (Game.Objects.SubObject o in EntityManager.GetBuffer<Game.Objects.SubObject>(e, true))
                        {
                            if (!EntityManager.HasComponent<Attached>(o.m_SubObject)) continue;
                            Attached a = EntityManager.GetComponentData<Attached>(o.m_SubObject);
                            if (a.m_Parent != e) continue;
                            a.m_CurvePosition = math.saturate((a.m_CurvePosition - l.From) / (l.To - l.From));
                            EntityManager.SetComponentData(o.m_SubObject, a);
                        }
                }
                c.m_Bezier = new Bezier4x3(P(c.m_Bezier.a), P(c.m_Bezier.b), P(c.m_Bezier.c), P(c.m_Bezier.d));
                EntityManager.SetComponentData(e, c);
                nodes.Add(ends.m_Start); nodes.Add(ends.m_End);
                changed.Add(e);
            }
            foreach (Entity n in nodes)
            {
                Node node = EntityManager.GetComponentData<Node>(n);
                bool tip = tips.TryGetValue(n, out (float3 At, float3 Way) t);
                node.m_Position = P(tip ? t.At : node.m_Position);
                node.m_Rotation = math.normalize(math.mul(turn, tip ? NetUtils.GetNodeRotation(t.Way) : node.m_Rotation));
                EntityManager.SetComponentData(n, node);
                changed.Add(n);
            }
            foreach (Entity e in changed) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
            Fasten(edges);
            NoteLines(station, edges);        // and no longer those that had gone before: a track that lies there at the new place is none of its own
            Mod.Log.Info($"Station {station.Index} was relocated: {edges.Count} tracks went with it, parted from the tracks outside at {parted.Count} nodes; {longer.Count} of them go up to the end of the platforms now");

            // the node this track is to have at its end from now on
            Entity Mine(Entity node, Entity edge)
            {
                if (parted.TryGetValue(node, out Entity own)) { Join(node, own, edge); return own; }
                if (nodes.Contains(node)) return node;
                List<Entity> outside = Outside(node, mine);
                bool its = BelongsTo(node, station);
                if (outside.Count == 0 && (its || !EntityManager.HasComponent<Owner>(node))) { if (!its) Own(node, station); return node; }
                if (its) Free(node, station);       // a track was laid from it since, and it stays with that
                Entity kind = EntityManager.GetComponentData<PrefabRef>(edge).m_Prefab;
                using (NativeArray<Entity> one = EntityManager.CreateEntity(EntityManager.GetComponentData<NetData>(kind).m_NodeArchetype, 1, Allocator.Temp)) own = one[0];
                EntityManager.SetComponentData(own, new PrefabRef(kind));
                EntityManager.SetComponentData(own, EntityManager.GetComponentData<Node>(node));
                if (EntityManager.HasComponent<Game.Net.Elevation>(node)) Put(own, EntityManager.GetComponentData<Game.Net.Elevation>(node));
                if (EntityManager.HasComponent<PseudoRandomSeed>(node) && EntityManager.HasComponent<PseudoRandomSeed>(own)) EntityManager.SetComponentData(own, EntityManager.GetComponentData<PseudoRandomSeed>(node));
                switches?.Remove(node);         // what led across there is torn apart
                parted[node] = own;
                Own(own, station);
                Join(node, own, edge);
                changed.Add(node);
                foreach (Entity e in outside)
                {
                    if (!EntityManager.HasComponent<Edge>(e)) continue;
                    Edge far = EntityManager.GetComponentData<Edge>(e);
                    changed.Add(e); changed.Add(far.m_Start); changed.Add(far.m_End);
                }
                return own;
            }

            void Join(Entity old, Entity own, Entity edge)
            {
                DynamicBuffer<ConnectedEdge> left = EntityManager.GetBuffer<ConnectedEdge>(old);
                for (int i = left.Length - 1; i >= 0; i--) if (left[i].m_Edge == edge) left.RemoveAt(i);
                DynamicBuffer<ConnectedEdge> now = EntityManager.GetBuffer<ConnectedEdge>(own);
                for (int i = 0; i < now.Length; i++) if (now[i].m_Edge == edge) return;
                now.Add(new ConnectedEdge(edge));
                Wire(old, own, edge);
            }

            void Put<T>(Entity e, T data) where T : unmanaged, IComponentData { if (EntityManager.HasComponent<T>(e)) EntityManager.SetComponentData(e, data); else EntityManager.AddComponentData(e, data); }
        }

        /// <summary>The same for a station that has just been moved, but not its tracks yet.</summary>
        private Dictionary<Entity, Longer> Lengthened(Entity station, Transform from)
        {
            Transform now = PlaceOf(station);
            EntityManager.SetComponentData(station, from);
            try { return ShapeOf(station) is StationShape shape ? Lengthen(station, shape) : new Dictionary<Entity, Longer>(); }
            finally { EntityManager.SetComponentData(station, now); }
        }

        /// <summary>The nets at a node other than these.</summary>
        private List<Entity> Outside(Entity node, HashSet<Entity> mine)
        {
            var r = new List<Entity>();
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return r;
            DynamicBuffer<ConnectedEdge> there = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < there.Length; i++) if (!mine.Contains(there[i].m_Edge) && EntityManager.Exists(there[i].m_Edge) && !EntityManager.HasComponent<Deleted>(there[i].m_Edge)) r.Add(there[i].m_Edge);
            return r;
        }

        /// <summary>Crossovers in the station know which way they lead on the map.</summary>
        private void TurnSwitches(Entity station, Transform from, Transform to, HashSet<Entity> turned)
        {
            if (!(World.GetExistingSystemManaged<SwitchRecords>() is SwitchRecords all) || all.Count == 0) return;
            quaternion turn = math.mul(to.m_Rotation, math.inverse(from.m_Rotation));
            var nodes = new HashSet<Entity>();
            foreach (Entity e in OwnRails(station)) if (EntityManager.HasComponent<Edge>(e)) { Edge ends = EntityManager.GetComponentData<Edge>(e); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); }
            foreach (Entity n in nodes)
                if (all.At(n) is Switch s && (BelongsTo(n, station) || !HeldByOther(n, station)) && turned.Add(n)) s.Way = math.normalizesafe(math.mul(turn, new float3(s.Way.x, 0f, s.Way.y)).xz, s.Way);
        }

        // ------------------------------------------------------------ is there room?

        private static OnRail Beside(Moving m, float2 p)
        {
            OnRail best = default;
            float least = float.MaxValue;
            foreach (OnRail r in m.Places) { float d = math.distancesq(r.At.xz, p); if (d < least) { least = d; best = r; } }
            return best;
        }

        /// <summary>What a building takes up on the map. Null: nothing that counts.</summary>
        private float2[] OutlineOf(Entity building, Transform t)
        {
            if (!EntityManager.HasComponent<PrefabRef>(building)) return null;
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(building).m_Prefab;
            float2[] ring;
            if (WorkingStations().TryGetValue(prefab, out StationShape s)) { if (!Footprints.Outlined(s.Name, out ring, out _)) ring = Footprints.Now(s); }
            else ring = WayKinds().TryGetValue(prefab, out Library.CoveredWay w) ? Array.ConvertAll(Passage.Ring(w.Way), p => new float2(p.X, p.Y)) : null;
            if (ring == null)
            {
                if (!EntityManager.HasComponent<BuildingData>(prefab)) return null;
                float2 half = (float2)EntityManager.GetComponentData<BuildingData>(prefab).m_LotSize * 4f - 0.3f;       // side by side is not one in the other
                ring = new[] { -half, new float2(half.x, -half.y), half, new float2(-half.x, half.y) };
            }
            return Array.ConvertAll(ring, p => ObjectUtils.LocalToWorld(t, new float3(p.x, 0f, p.y)).xz);
        }

        private bool GoesAlong(Moving m, Entity e)
        {
            for (int i = 0; i < 6 && e != Entity.Null; i++)
            {
                if (m.Own.Contains(e)) return true;
                if (!EntityManager.HasComponent<Owner>(e)) return false;
                e = EntityManager.GetComponentData<Owner>(e).m_Owner;
            }
            return false;
        }

        /// <summary>Would a part of it be beyond the edge of the map? That is the one place where it must not go: the game knows no ground there.</summary>
        private bool OffMap(Moving m, Transform t)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return false;
            Bounds3 city = TerrainUtils.GetBounds(ref heights);
            bool Out(float2 at) { float2 p = ObjectUtils.LocalToWorld(t, new float3(at.x, 0f, at.y)).xz; return math.any(p < city.min.xz) || math.any(p > city.max.xz); }
            return Array.Exists(m.Ring, Out) || m.Places.Exists(r => Out(r.At.xz)) || m.Lodgers.Exists(l => Array.Exists(l, Out));
        }

        /// <summary>What the player should know about this place.</summary>
        private List<string> Wrong(Moving m, Transform t)
        {
            var all = new List<string>();
            // any end at the place of any other, too: turned round it would seem to be joined to the tracks outside
            if (m.Tips.Exists(e => { float2 p = ObjectUtils.LocalToWorld(t, e.At).xz; return m.Ends.Exists(o => math.distance(p, ObjectUtils.LocalToWorld(m.From, o).xz) < Away); }) || Meets())
                all.Add(Mod.Japanese ? $"ほかの線路の端に近すぎます。駅の両端を、そこから {Away:0} m 以上離してください"
                    : En($"Too close to the end of another track. Keep both ends of the station at least {Away:0} m away from it"));
            TerrainHeightData heights = m_Terrain.GetHeightData();
            float2[] Map(float2[] ring) => Array.ConvertAll(ring, p => ObjectUtils.LocalToWorld(t, new float3(p.x, 0f, p.y)).xz);
            float2[] ring = Map(m.Ring);
            Bounds2 area = Room.Bounds(ring);
            foreach (OnRail r in m.Places) area |= ObjectUtils.LocalToWorld(t, r.At).xz;
            List<float2[]> lodgers = m.Lodgers.ConvertAll(Map);
            foreach (float2[] l in lodgers) area |= Room.Bounds(l);
            if (heights.isCreated)
            {
                foreach (float2[] tile in m.Locked)
                {
                    if (!MathUtils.Intersect(area, Room.Bounds(tile))) continue;
                    if (m.Spots.Exists(s => Room.Inside(tile, ObjectUtils.LocalToWorld(t, s.At).xz))) { all.Add(Mod.Japanese ? "まだ購入していないタイルにはみ出しています" : En("Part of the station would be on a map tile you don't own")); break; }
                }
                WaterSurfaceData<SurfaceWater> water = m_Water.GetSurfaceData(out JobHandle wait);
                wait.Complete();
                if (water.isCreated && m.Spots.Exists(s => !s.High && !s.Wet && WaterUtils.SampleDepth(ref water, ObjectUtils.LocalToWorld(t, s.At)) > Deep)) all.Add(Mod.Japanese ? "水に浸かる所があります" : En("Part of the station would be in water"));
                float worst = 0f;
                foreach (Spot s in m.Spots)
                {
                    float3 p = ObjectUtils.LocalToWorld(t, s.At);
                    float off = TerrainUtils.SampleHeight(ref heights, p) - p.y, more = off - s.Off;
                    // columns reach 1 m into the ground; the tracks need room above it
                    if (s.High ? more < -0.9f || off > math.max(-4.4f, s.Off + 0.3f) : math.abs(more) > 1.5f) if (math.abs(more) > math.abs(worst)) worst = more;
                }
                if (worst != 0f)
                    all.Add(worst > 0f
                        ? Mod.Japanese ? $"ここの地面は、駅に対して元の場所より最大 {worst:0.0} m 高くなります。元の場所と似た形の地面に置いてください" : En($"The ground here is up to {worst:0.0} m too high for the station. Choose a place where the ground is shaped like it is at the original location")
                        : Mod.Japanese ? $"ここの地面は、駅に対して元の場所より最大 {-worst:0.0} m 低くなります。元の場所と似た形の地面に置いてください" : En($"The ground here is up to {-worst:0.0} m too low for the station. Choose a place where the ground is shaped like it is at the original location"));
            }
            area = MathUtils.Expand(area, 3f);
            if (Buildings()) all.Add(Mod.Japanese ? "ほかの建物と重なります。位置をずらしてください" : En("The station would overlap another building. Choose another place"));
            if (Streets()) all.Add(Mod.Japanese ? "ほかの道路や線路と重なります。位置をずらしてください" : En("The station would overlap a road or another track. Choose another place"));
            return all;

            // It is not joined to what it is put down beside; where another track ends there it would only seem to be.
            bool Meets()
            {
                foreach ((float3 e, float3 way) in m.Tips)
                {
                    float3 p = ObjectUtils.LocalToWorld(t, e);
                    float2 on = math.normalizesafe(math.mul(t.m_Rotation, way).xz);
                    foreach ((Entity net, Bezier4x3 _, float _, bool track) in m_TrackSite.Roads(new Bounds2(p.xz - Away, p.xz + Away)))
                    {
                        if (!track || GoesAlong(m, net)) continue;
                        Edge ends = EntityManager.GetComponentData<Edge>(net);
                        foreach (Entity n in new[] { ends.m_Start, ends.m_End })
                        {
                            float3 at = EntityManager.GetComponentData<Node>(n).m_Position;
                            if (math.distance(at.xz, p.xz) < Away && math.abs(at.y - p.y) < Site.UnderTrack && Outside(n, m.Own) is List<Entity> there && (there.Count == 1 || there.Count > 1 && there.TrueForAll(o => Leads(o, n, on)))) return true;
                        }
                    }
                }
                return false;
            }

            // a fork that all leads away from the station, as is left behind where one was
            bool Leads(Entity net, Entity node, float2 on)
            {
                if (!EntityManager.HasComponent<Edge>(net)) return false;
                Edge ends = EntityManager.GetComponentData<Edge>(net);
                if (ends.m_Start != node && ends.m_End != node) return false;
                Bezier4x3 c = EntityManager.GetComponentData<Curve>(net).m_Bezier;
                float3 way = ends.m_Start == node ? MathUtils.StartTangent(c) : -MathUtils.EndTangent(c);
                return math.dot(math.normalizesafe(way.xz), on) > 0.5f;
            }

            bool Buildings()
            {
                using NativeList<Entity> things = m_TrackSite.Things(area);
                for (int i = 0; i < things.Length; i++)
                {
                    Entity e = things[i];
                    if (!EntityManager.Exists(e) || !EntityManager.HasComponent<Building>(e) || !EntityManager.HasComponent<Transform>(e) || EntityManager.HasComponent<Temp>(e) || EntityManager.HasComponent<Deleted>(e) || GoesAlong(m, e)) continue;
                    Transform at = PlaceOf(e);
                    if (math.abs(at.m_Position.y - t.m_Position.y) > 30f || !(OutlineOf(e, at) is float2[] its)) continue;
                    if (!MathUtils.Intersect(area, Room.Bounds(its))) continue;
                    if (Room.Meet(ring, its) || lodgers.Exists(l => Room.Meet(l, its))) return true;
                    foreach (OnRail r in m.Places)
                    {
                        if (!r.Over) continue;
                        float2 p = ObjectUtils.LocalToWorld(t, r.At).xz;
                        if (Room.Inside(its, p) || Room.Far(its, p) < 2f) return true;
                    }
                }
                return false;
            }

            bool Streets()
            {
                Transform back = ObjectUtils.InverseTransform(t);
                foreach ((Entity net, Bezier4x3 c, float half, bool track) in m_TrackSite.Roads(area))
                {
                    if (GoesAlong(m, net)) continue;
                    bool below = m.OverRoad && !track;       // it may go under the hall and the platforms
                    int n = (int)math.clamp(math.ceil(MathUtils.Length(c) / 2f), 2f, 600f);
                    float length = MathUtils.Length(c), rails = 2f;       // from the middle of the net to its outer track: there are up to 16 on one
                    if (track) foreach (float x in NetTracks.Across(EntityManager, net)) rails = math.max(rails, math.abs(x));
                    for (int i = 0; i <= n; i++)
                    {
                        float3 p = MathUtils.Position(c, i / (float)n);
                        if (!MathUtils.Intersect(MathUtils.Expand(area, half), p.xz)) continue;
                        float2 q = ObjectUtils.WorldToLocal(back, p).xz;
                        // the square and a hall under the tracks
                        float2 off = math.max(math.max(m.LotLow - q, q - m.LotHigh), 0f);
                        bool within = math.all(q > m.LotLow + 0.5f) && math.all(q < m.LotHigh - 0.5f);
                        if (!below && (within || !track && math.length(off) < half - 1f) && math.abs(p.y - t.m_Position.y) < Site.UnderTrack) return true;
                        // a track may end right behind the platforms, but not run along beside them
                        bool inside = Room.Inside(m.Ring, q), tip = math.min(i, n - i) * length < 3f * n;
                        float far = Room.Far(m.Ring, q);
                        if (track && tip ? !inside || far < 1f : !inside && far > (track ? rails : half - 1f)) continue;
                        OnRail by = Beside(m, q);
                        float up = p.y - (t.m_Position.y + by.At.y);
                        // its columns stand where nothing was below it at the old place
                        if (up < 6f && (up > -Site.UnderTrack || !below && by.High && (!heights.isCreated || p.y > TerrainUtils.SampleHeight(ref heights, p) - Site.UnderTrack))) return true;
                    }
                    Bounds2 reach = MathUtils.Expand(MathUtils.Bounds(c.xz), half + 3f);
                    foreach (OnRail r in m.Places)
                    {
                        if (!r.Over) continue;
                        float3 p = ObjectUtils.LocalToWorld(t, r.At);
                        if (!MathUtils.Intersect(reach, p.xz)) continue;
                        if (MathUtils.Distance(c.xz, p.xz, out float where) < (track ? rails + 0.5f : half + 1f) && math.abs(MathUtils.Position(c, where).y - p.y) < Site.UnderTrack) return true;
                    }
                    foreach (float2[] l in lodgers)
                        for (int i = 0; i <= n; i++)
                        {
                            float3 p = MathUtils.Position(c, i / (float)n);
                            if (math.abs(p.y - t.m_Position.y) < Site.UnderTrack && (Room.Inside(l, p.xz) || Room.Far(l, p.xz) < (track ? rails + 0.5f : half - 1f))) return true;
                        }
                }
                return false;
            }
        }

        // ------------------------------------------------------------ while it is in hand

        /// <summary>Once a frame, after the game has looked at what its tool shows: "shown" is the station as it would stand.</summary>
        internal void LookAtMove(EntityQuery previews)
        {
            StopsAgain();
            NetsAgain();
            MovingLines.Clear();
            if (!m_AimFailed) try { DrawAimed(); } catch (Exception e) { m_AimFailed = true; Mod.Log.Error(e, "Could not mark the station under the cursor of Move It"); }
            Moving m = m_Moving;
            if (m == null || m_MovingFailed) return;
            Entity shown = Entity.Null;
            using (NativeArray<Entity> all = previews.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Temp temp = EntityManager.GetComponentData<Temp>(e);
                    if (temp.m_Original == m.Station && (temp.m_Flags & (TempFlags.Delete | TempFlags.Cancel)) == 0) shown = e;
                }
            if (shown == Entity.Null) return;
            Transform t = PlaceOf(shown);
            // now and then even while it is held still: the city goes on being built
            if (m.LookIn-- <= 0 || !m.Last.Equals(t))
            {
                if (m.Last.Equals(t) && !m_NoteFailed) try { NoteObjections(m, t); } catch (Exception e) { m_NoteFailed = true; Mod.Log.Warn($"Could not write down what the game objects to: {e.Message}"); }
                m.Stop = OffMap(m, t);
                m.Told = m.Stop ? new List<string> { Mod.Japanese ? "マップの外にはみ出しています" : En("Part of the station would be outside the map") } : Wrong(m, t);
                m.Bad = m.Told.Count == 0 ? null : string.Join(" / ", m.Told);
                m.Last = t;
                m.LookIn = 30;
            }
            if (EntityManager.HasComponent<Updated>(shown)) m.Marked = Entity.Null;      // the game has just looked at it by itself: a mark it has now is the game's
            if (!m.Stop && m.Marked == shown && EntityManager.HasComponent<Error>(shown))      // what was in the way has gone while it was held still
            {
                EntityManager.RemoveComponent<Error>(shown);
                if (!EntityManager.HasComponent<BatchesUpdated>(shown)) EntityManager.AddComponent<BatchesUpdated>(shown);
            }
            if (!m.Stop) m.Marked = Entity.Null;
            // The game takes this mark off by itself when it looks at the preview again, and lets nothing be put down that has it.
            if (m.Stop && !EntityManager.HasComponent<Error>(shown))
            {
                EntityManager.AddComponent<Error>(shown);
                m.Marked = shown;
                if (!EntityManager.HasComponent<BatchesUpdated>(shown)) EntityManager.AddComponent<BatchesUpdated>(shown);
            }
            foreach (string told in m.Told) MovingLines.Add(new StationToolSystem.Line { Text = told, Color = m.Stop ? TooltipColor.Error : TooltipColor.Warning });
            MovingLines.Add(new StationToolSystem.Line
            {
                Text = Mod.Japanese ? "駅の中の線路も一緒に動きます。外の線路は元の場所に残るので、移動した後につなぎ直してください"
                    : En("The tracks inside the station move with it. Tracks outside stay where they are, so reconnect them after the move"),
                Color = TooltipColor.Info,
            });
            if (m.Lacks) MovingLines.Add(new StationToolSystem.Line
            {
                Text = Mod.Japanese ? "駅の一部ではない線路は元の場所に残るため、ホーム脇に線路のない区間ができます。移動後に敷き直してください"
                    : En("Tracks that are not part of the station stay where they are, leaving part of a platform without a track beside it. Lay new track there after the move"),
                Color = TooltipColor.Warning,
            });
            if (m.Tears) MovingLines.Add(new StationToolSystem.Line
            {
                Text = Mod.Japanese ? "駅の端にある渡り線はなくなります。必要なときは、線路をつなぎ直した後に作り直してください"
                    : En("Crossovers at the ends of the station will be lost. If you need them, create them again after reconnecting the tracks"),
                Color = TooltipColor.Warning,
            });
            OverlayRenderSystem.Buffer lines = Lines();
            Color color = m.Stop ? new Color(1f, 0.25f, 0.2f, 0.45f) : m.Bad != null ? new Color(0.95f, 0.75f, 0.2f, 0.45f) : new Color(0.25f, 0.75f, 1f, 0.45f);
            float3 lift = new float3(0f, 0.6f, 0f);
            foreach (Bezier4x3 c in m.Rails)
            {
                var r = new Bezier4x3(ObjectUtils.LocalToWorld(t, c.a) + lift, ObjectUtils.LocalToWorld(t, c.b) + lift, ObjectUtils.LocalToWorld(t, c.c) + lift, ObjectUtils.LocalToWorld(t, c.d) + lift);
                bool high = m.Places.Exists(p => p.High);
                lines.DrawCurve(color, color, 0f, high ? 0 : OverlayRenderSystem.StyleFlags.Projected, r, 2.4f, default);
            }
            foreach (float2[] l in m.Lodgers) DrawRing(lines, l, t, 0.6f, true, color, 0.8f);
        }

        private EntityQuery? m_Objected;
        private bool m_NoteFailed;

        /// <summary>For the log: what the game marks as wrong while the station is held still, with or without Anarchy, and which of that keeps it from being put down.</summary>
        private void NoteObjections(Moving m, Transform t)
        {
            if (m.Noted >= 12) return;
            m_Objected ??= GetEntityQuery(ComponentType.ReadOnly<Error>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>());
            string now = "";
            if (!m_Objected.Value.IsEmptyIgnoreFilter)
            {
                var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
                using NativeArray<Entity> all = m_Objected.Value.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    if (e == m.Marked) continue;      // that is from here
                    string k = m_Prefabs.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(e), out PrefabBase p) ? p.name : "?";
                    if (!EntityManager.HasComponent<Temp>(e)) k += " (standing)";
                    if (LeadsTo(e, m.Station)) k += " (keeps it from being put down)";
                    kinds.TryGetValue(k, out int n);
                    kinds[k] = n + 1;
                }
                foreach (KeyValuePair<string, int> k in kinds) now += $"{(now == "" ? "" : ", ")}{k.Value} x {k.Key}";
            }
            if (now == m.Objects) return;
            m.Objects = now;
            m.Noted++;
            Mod.Log.Info($"Station {m.Station.Index} in hand at {t.m_Position}: the game objects to {(now == "" ? "nothing any more" : now)}");
        }

        /// <summary>Does the game take this for a part of the station in its hand? As it looks at that itself: from a preview to what it stands for, and else to the owner.</summary>
        private bool LeadsTo(Entity e, Entity station)
        {
            for (int n = 0; n < 32; n++)
            {
                if (e == station) return true;
                if (EntityManager.HasComponent<Temp>(e) && EntityManager.GetComponentData<Temp>(e).m_Original is Entity of && of != Entity.Null) { e = of; continue; }
                if (!EntityManager.HasComponent<Owner>(e) || !(EntityManager.GetComponentData<Owner>(e).m_Owner is Entity up) || up == Entity.Null) return false;
                e = up;
            }
            return false;
        }

        private readonly List<(Entity Stop, Entity On, bool Added)> m_HeldStops = new List<(Entity, Entity, bool)>();

        /// <summary>
        /// The game lets a stop of a building be put down only where it hangs on something, or else has a track or road right under it. In a station in hand the tracks are not there yet: they
        /// come along when it is put down. So, just while the game looks at the preview, its stops hang on the preview itself. <see cref="StopsAgain"/> takes that back in the same frame,
        /// before anything of the preview can become real.
        /// </summary>
        internal void HoldStops(EntityQuery stops)
        {
            StopsAgain();
            if (m_Moving == null || m_MovingFailed) return;
            using NativeArray<Entity> all = stops.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if ((EntityManager.GetComponentData<Temp>(e).m_Flags & (TempFlags.Delete | TempFlags.Cancel)) != 0) continue;
                Entity top = e;
                for (int n = 0; n < 8 && EntityManager.HasComponent<Owner>(top); n++) top = EntityManager.GetComponentData<Owner>(top).m_Owner;
                if (top == e || !EntityManager.HasComponent<Temp>(top) || EntityManager.GetComponentData<Temp>(top).m_Original != m_Moving.Station) continue;
                bool has = EntityManager.HasComponent<Attached>(e);
                if (has && EntityManager.GetComponentData<Attached>(e).m_Parent != Entity.Null) continue;
                m_HeldStops.Add((e, top, !has));
                if (!has) EntityManager.AddComponentData(e, new Attached { m_Parent = top });
                else { Attached a = EntityManager.GetComponentData<Attached>(e); a.m_Parent = top; EntityManager.SetComponentData(e, a); }
            }
        }

        private readonly List<Entity> m_SpareNets = new List<Entity>(), m_Veiled = new List<Entity>();
        private const TempFlags Spare = TempFlags.Select;       // the game does not look at what is only chosen

        /// <summary>
        /// The station's own tracks are where they were as long as it is in hand, with their columns. The game knows nothing of them, takes them for something in the way of the streets there, and as
        /// they belong to the station that would keep it from being put down anywhere. So just while the game looks at the preview they count as hidden, as the game does with what it moves itself,
        /// and copies the game makes of them, since their columns stand on a street that was joined to the station, are left out. The same goes for the pavements and the like of the station itself:
        /// they were never made to the rules for what a player draws by hand. <see cref="NetsAgain"/> takes all that back right after the game has looked.
        /// </summary>
        internal void SpareNets(EntityQuery previews)
        {
            NetsAgain();
            // only while the tool really has this station in hand: another one may have been taken up since the last frame, and what it shows has to be looked at
            if (m_Moving == null || m_MovingFailed || m_ToolInHand == null || m_ToolInHand.activeTool != m_ObjectTool || m_ObjectTool.mode != ObjectToolSystem.Mode.Move || InHand() != m_Moving.Station) return;
            if (previews.IsEmptyIgnoreFilter) return;      // the game looks at nothing in this frame
            using NativeArray<Entity> all = previews.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Temp temp = EntityManager.GetComponentData<Temp>(e);
                if ((temp.m_Flags & (TempFlags.Delete | TempFlags.Cancel | Spare)) != 0) continue;
                if (EntityManager.HasComponent<Game.Areas.Area>(e))
                {
                    Entity top = e;
                    for (int n = 0; n < 8 && EntityManager.HasComponent<Owner>(top) && EntityManager.GetComponentData<Owner>(top).m_Owner != Entity.Null; n++) top = EntityManager.GetComponentData<Owner>(top).m_Owner;
                    if (top == e || !EntityManager.HasComponent<Temp>(top) || EntityManager.GetComponentData<Temp>(top).m_Original != m_Moving.Station) continue;
                }
                else
                {
                    // the net it belongs to: a column hangs on a track or on a node. The copy of a column may hang on the track itself
                    Entity net = e;
                    for (int n = 0; n < 8 && !IsNet(net) && EntityManager.HasComponent<Owner>(net); n++) net = EntityManager.GetComponentData<Owner>(net).m_Owner;
                    if (!IsNet(net) || !m_Moving.Own.Contains(EntityManager.HasComponent<Temp>(net) ? EntityManager.GetComponentData<Temp>(net).m_Original : net)) continue;
                }
                m_SpareNets.Add(e);
                temp.m_Flags |= Spare;
                EntityManager.SetComponentData(e, temp);
            }
            var seen = new HashSet<Entity>();
            foreach (Entity e in OwnRails(m_Moving.Station)) Veil(e, 0);
            if (m_Veiled.Count == 0) return;
            using var veiled = new NativeArray<Entity>(m_Veiled.ToArray(), Allocator.Temp);
            EntityManager.AddComponent<Hidden>(veiled);

            bool IsNet(Entity x) => EntityManager.HasComponent<Edge>(x) || EntityManager.HasComponent<Node>(x);

            void Veil(Entity x, int depth)
            {
                if (depth > 4 || !seen.Add(x) || !EntityManager.Exists(x) || EntityManager.HasComponent<Temp>(x) || EntityManager.HasComponent<Deleted>(x)) return;
                if (!EntityManager.HasComponent<Hidden>(x) && !EntityManager.HasComponent<Node>(x)) m_Veiled.Add(x);
                if (!EntityManager.HasBuffer<Game.Objects.SubObject>(x)) return;
                DynamicBuffer<Game.Objects.SubObject> parts = EntityManager.GetBuffer<Game.Objects.SubObject>(x, true);
                for (int i = 0; i < parts.Length; i++) Veil(parts[i].m_SubObject, depth + 1);
            }
        }

        internal void NetsAgain()
        {
            if (m_Veiled.Count > 0)
            {
                m_Veiled.RemoveAll(e => !EntityManager.Exists(e));
                using var veiled = new NativeArray<Entity>(m_Veiled.ToArray(), Allocator.Temp);
                try { EntityManager.RemoveComponent<Hidden>(veiled); }
                catch { m_StillHidden.AddRange(m_Veiled); throw; }      // tried again later, see LookForLeftovers
                finally { m_Veiled.Clear(); }
            }
            while (m_SpareNets.Count > 0)
            {
                Entity e = m_SpareNets[m_SpareNets.Count - 1];
                m_SpareNets.RemoveAt(m_SpareNets.Count - 1);
                if (!EntityManager.Exists(e) || !EntityManager.HasComponent<Temp>(e)) continue;
                Temp temp = EntityManager.GetComponentData<Temp>(e);
                temp.m_Flags &= ~Spare;
                EntityManager.SetComponentData(e, temp);
            }
        }

        private void StopsAgain()
        {
            foreach ((Entity stop, Entity on, bool added) in m_HeldStops)
            {
                if (!EntityManager.Exists(stop) || !EntityManager.HasComponent<Attached>(stop) || EntityManager.GetComponentData<Attached>(stop).m_Parent != on) continue;
                if (added) { EntityManager.RemoveComponent<Attached>(stop); continue; }
                Attached a = EntityManager.GetComponentData<Attached>(stop);
                a.m_Parent = Entity.Null;
                EntityManager.SetComponentData(stop, a);
            }
            m_HeldStops.Clear();
        }

        private OverlayRenderSystem.Buffer Lines()
        {
            m_Lines ??= World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            OverlayRenderSystem.Buffer r = m_Lines.GetBuffer(out JobHandle wait);
            wait.Complete();
            return r;
        }

        private static void DrawRing(OverlayRenderSystem.Buffer lines, float2[] ring, Transform t, float y, bool ground, Color color, float width)
        {
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var line = new Line3.Segment(ObjectUtils.LocalToWorld(t, new float3(ring[j].x, y, ring[j].y)), ObjectUtils.LocalToWorld(t, new float3(ring[i].x, y, ring[i].y)));
                lines.DrawLine(color, color, 0f, ground ? OverlayRenderSystem.StyleFlags.Projected : 0, line, width, new float2(1f, 1f));
            }
        }

        internal void MovingFailed(Exception e)
        {
            if (!m_MovingFailed) Mod.Log.Error(e, "Could not look at a station that is being relocated; it stays where it is");
            m_MovingFailed = true;
            if (m_Moving == null) return;       // the tool has something else in hand
            try { LetGo(); if (m_ToolInHand != null && m_ToolInHand.activeTool == m_ObjectTool && m_ObjectTool != null && m_ObjectTool.mode == ObjectToolSystem.Mode.Move) m_ToolInHand.activeTool = m_NoTool; m_LookAtButtons = 0; }
            catch (Exception x) { Mod.Log.Error(x, "Could not put the station down"); }
        }
    }

    public sealed partial class Site
    {
        /// <summary>All roads and tracks that reach into an area, but no mere footpaths.</summary>
        public List<(Entity Net, Bezier4x3 Line, float Half, bool Track)> Roads(Bounds2 area)
        {
            var r = new List<(Entity, Bezier4x3, float, bool)>();
            using NativeList<Entity> nets = Find(true, area);
            for (int i = 0; i < nets.Length; i++) if (IsStreet(nets[i], out Bezier4x3 c, out float half)) r.Add((nets[i], c, half, OnTrainTrack(nets[i])));
            return r;
        }
    }

    /// <summary>Before the game looks at the preview of a station in hand, see <see cref="DisplaySystem.HoldStops"/>.</summary>
    public partial class HoldStopsSystem : GameSystemBase
    {
        private EntityQuery m_Stops, m_All;
        private DisplaySystem m_Display;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Stops = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Updated>(), ComponentType.ReadOnly<Game.Routes.TransportStop>(), ComponentType.ReadOnly<Owner>(), ComponentType.Exclude<Deleted>());
            m_All = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Game.Objects.Object>(), ComponentType.ReadOnly<Game.Areas.Area>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() },
            });
        }

        protected override void OnUpdate()
        {
            try { m_Display.HoldStops(m_Stops); m_Display.SpareNets(m_All); }
            catch (Exception e) { m_Display.MovingFailed(e); }
        }
    }

    /// <summary>Right after the game has looked at the preview, see <see cref="DisplaySystem.SpareNets"/>.</summary>
    public partial class NetsAgainSystem : GameSystemBase
    {
        private DisplaySystem m_Display;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
        }

        protected override void OnUpdate()
        {
            try { m_Display.NetsAgain(); }
            catch (Exception e) { m_Display.MovingFailed(e); }
        }
    }

    /// <summary>The last in the frame that has a say on what the tools show: whether a station that is being relocated can stand there.</summary>
    public partial class MoveCheckSystem : GameSystemBase
    {
        private EntityQuery m_Previews;
        private DisplaySystem m_Display;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Previews = GetEntityQuery(ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Transform>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>());
        }

        protected override void OnUpdate()
        {
            try { m_Display.LookAtMove(m_Previews); }
            catch (Exception e) { m_Display.MovingFailed(e); }
        }
    }
}
