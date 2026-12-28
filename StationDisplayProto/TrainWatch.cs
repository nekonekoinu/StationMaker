using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Routes;
using Game.Tools;
using Game.Vehicles;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>
    /// For the log: trains at our stations that find no way on, trains that are gone, and, to compare, trains that turned round. The game takes a train away when there is a way neither to
    /// its next stop nor back to its depot. A way begins where its front or its last car stands, and the latter only counts where trains may go back on that very rail.
    /// Those that stand on the wrong rail at the end of a station are helped, see TrainShift.cs. Runs right after the results of searches are written down, before the simulation acts on them.
    /// </summary>
    public partial class TrainWatchSystem : GameSystemBase
    {
        private const int Most = 60;            // lines of each kind for a city
        private const int Every = 30;           // frames between two looks at where trains are
        private const float Beside = 150f;      // metres beyond the ends of a station that still belong to the story

        private sealed class Seen { public string Text; public bool Near; public Entity First; }

        private DisplaySystem m_Display;
        private PrefabSystem m_Prefabs;
        private EntityQuery m_Trains, m_Stations;
        private Site m_Site;
        private int m_Frame, m_Failed, m_Gone, m_Turned, m_Shifted;
        private readonly Dictionary<Entity, Seen> m_Seen = new Dictionary<Entity, Seen>();
        private readonly HashSet<Entity> m_Told = new HashSet<Entity>();
        private readonly Dictionary<StationShape, Survey> m_Surveys = new Dictionary<StationShape, Survey>();
        private readonly HashSet<StationShape> m_Described = new HashSet<StationShape>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Site = new Site(World);
            m_Trains = GetEntityQuery(ComponentType.ReadOnly<Train>(), ComponentType.ReadOnly<TrainCurrentLane>(), ComponentType.ReadOnly<PathOwner>(), ComponentType.ReadOnly<Target>(),
                ComponentType.ReadOnly<LayoutElement>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_Stations = GetEntityQuery(ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            RequireForUpdate(m_Trains);
            RequireForUpdate(m_Stations);
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Seen.Clear(); m_Told.Clear(); m_Tried.Clear(); m_Surveys.Clear(); m_Described.Clear();
            m_Frame = m_Failed = m_Gone = m_Turned = m_Shifted = 0;
            m_Mute = false;
            Enabled = true;     // what went wrong in one city says nothing about the next
        }

        protected override void OnUpdate()
        {
            try { Look(); }
            catch (Exception e) { Enabled = false; Mod.Log.Error(e, "Could not watch the trains"); }
        }

        private void Look()
        {
            bool all = ++m_Frame % Every == 0;
            if (m_Display.WorkingStations().Count == 0) return;
            // Every train at a station is only written down for those who want the long log. Without that: those that found no way, until they are away or have turned round.
            bool every = Settings.Details;
            using NativeArray<Entity> trains = m_Trains.ToEntityArray(Allocator.Temp);
            using NativeArray<PathOwner> ways = m_Trains.ToComponentDataArray<PathOwner>(Allocator.Temp);
            var there = all && (m_Seen.Count > 0 || m_Told.Count > 0 || m_Tried.Count > 0) ? new HashSet<Entity>() : null;
            for (int i = 0; i < trains.Length; i++)
            {
                Entity train = trains[i];
                PathFlags state = ways[i].m_State;
                bool failed = (state & (PathFlags.Failed | PathFlags.Stuck)) != 0;
                there?.Add(train);
                if ((state & (PathFlags.Failed | PathFlags.Pending | PathFlags.Obsolete)) == 0) m_Tried.Remove(train);
                if (!failed) m_Told.Remove(train);
                else if (m_Told.Add(train) && m_Failed < Most && Tell(train, state) is Seen s && s.Near) { m_Failed++; m_Seen[train] = s; Mod.Log.Info($"Trains: {((state & PathFlags.Failed) != 0 ? "no way on" : "held up")} for {s.Text}"); }
                if ((state & (PathFlags.Failed | PathFlags.Stuck)) == PathFlags.Failed && Shift(train, ways[i])) continue;
                if (!all || failed) continue;
                bool known = m_Seen.TryGetValue(train, out Seen had);
                if (!known && !every) continue;
                Seen now = Tell(train, state);
                if (now == null) { m_Seen.Remove(train); continue; }
                bool turned = known && had.Near && now.Near && had.First != now.First;
                if (turned && m_Turned < Most) { m_Turned++; Mod.Log.Info($"Trains: turned round, {now.Text}; before that {had.Text}"); }
                if (every || now.Near && !turned) m_Seen[train] = now; else m_Seen.Remove(train);
            }
            if (there == null) return;
            var gone = new List<Entity>();
            foreach (KeyValuePair<Entity, Seen> s in m_Seen)
            {
                if (there.Contains(s.Key)) continue;
                gone.Add(s.Key);
                bool parked = EntityManager.Exists(s.Key) && EntityManager.HasComponent<ParkedTrain>(s.Key) && !EntityManager.HasComponent<Deleted>(s.Key);
                if (!parked && s.Value.Near && m_Gone < Most) { m_Gone++; Mod.Log.Info($"Trains: gone, {s.Value.Text}"); }
            }
            foreach (Entity e in gone) m_Seen.Remove(e);
            m_Told.RemoveWhere(e => !there.Contains(e));
            foreach (Entity e in new List<Entity>(m_Tried.Keys)) if (!there.Contains(e)) m_Tried.Remove(e);
        }

        private bool m_Mute;

        /// <summary>For the log only: when that goes wrong, the trains are still helped.</summary>
        private Seen Tell(Entity train, PathFlags state)
        {
            if (m_Mute) return null;
            try { return Read(train, state); }
            catch (Exception e) { m_Mute = true; Mod.Log.Error(e, "Could not write down where a train is"); return null; }
        }

        /// <summary>Null: not a whole train.</summary>
        private Seen Read(Entity train, PathFlags state)
        {
            DynamicBuffer<LayoutElement> cars = EntityManager.GetBuffer<LayoutElement>(train, true);
            if (cars.Length == 0) return null;
            Entity first = cars[0].m_Vehicle, last = cars[cars.Length - 1].m_Vehicle;
            if (!EntityManager.HasComponent<TrainCurrentLane>(first) || !EntityManager.HasComponent<TrainCurrentLane>(last)) return null;
            float length = 0f;
            for (int i = 0; i < cars.Length; i++) length += math.csum(EntityManager.GetComponentData<TrainData>(EntityManager.GetComponentData<PrefabRef>(cars[i].m_Vehicle).m_Prefab).m_AttachOffsets);
            TrainBogieLane front = EntityManager.GetComponentData<TrainCurrentLane>(first).m_Front, rear = EntityManager.GetComponentData<TrainCurrentLane>(last).m_Rear;
            StationShape at = null; Entity building = Entity.Null;
            float3 a = EntityManager.GetComponentData<Game.Objects.Transform>(first).m_Position, b = EntityManager.GetComponentData<Game.Objects.Transform>(last).m_Position;
            float za = 0f, zb = 0f, xa = 0f, xb = 0f;
            Dictionary<Entity, StationShape> ours = m_Display.WorkingStations();
            using (NativeArray<Entity> stations = m_Stations.ToEntityArray(Allocator.Temp))
                foreach (Entity e in stations)
                {
                    if (!ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s)) continue;
                    float3 place = EntityManager.GetComponentData<Game.Objects.Transform>(e).m_Position;
                    if (math.min(math.distance(place, a), math.distance(place, b)) > s.Line.Length / 2f + Beside) continue;
                    s = m_Display.Now(e, s);
                    if (m_Surveys.Count > 100) { m_Surveys.Clear(); m_Described.Clear(); }      // a station that is moved again and again is another each time
                    if (!m_Surveys.TryGetValue(s, out Survey survey)) m_Surveys[s] = survey = new Survey(s.Line);
                    bool fa = survey.Locate(N(a), out xa, out _, out za, Beside), fb = survey.Locate(N(b), out xb, out _, out zb, Beside);
                    if (!(fa && math.abs(xa) <= 60f) && !(fb && math.abs(xb) <= 60f)) continue;
                    at = s; building = e;
                    break;
                }
            var r = new Seen { Near = at != null, First = first };
            if (at == null) return r;
            if (m_Described.Add(at))
            {
                float2 taken = m_Site.Taken(at);
                Mod.Log.Info($"Trains: a station they are watched at, {at.Name} ({building.Index}): platforms {at.Line.Length:0} m from {at.Line.Z0:0.#} to {at.Line.Z1:0.#}, joints take {taken.x:0.#} m at the start and {taken.y:0.#} m at the end"
                    + new BothWays(World, m_Stations).Describe(at, t => ""));
            }
            Target target = EntityManager.GetComponentData<Target>(train);
            string kind = EntityManager.HasComponent<Game.Vehicles.PublicTransport>(train) ? EntityManager.GetComponentData<Game.Vehicles.PublicTransport>(train).m_State.ToString() : EntityManager.HasComponent<Game.Vehicles.CargoTransport>(train) ? "cargo " + EntityManager.GetComponentData<Game.Vehicles.CargoTransport>(train).m_State : "";
            string route = EntityManager.HasComponent<CurrentRoute>(train) ? "line " + EntityManager.GetComponentData<CurrentRoute>(train).m_Route.Index : "no line";
            r.Text = $"{train.Index} {Name(train)}, {cars.Length} cars, {length:0} m, {route}, state [{kind}], search [{state}], goes to {Goal(target.m_Target)}; at {at.Name} ({building.Index}): front car at {za:0.#} m along, {xa:0.#} m aside, on {Rail(first, front.m_Lane, front.m_CurvePosition.w, true)}; "
                + $"last car at {zb:0.#} m, {xb:0.#} m aside, on {Rail(last, rear.m_Lane, rear.m_CurvePosition.y, false)}";
            return r;
        }

        private string Name(Entity e) => m_Prefabs.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out PrefabBase p) ? p.name : "?";

        private string Goal(Entity e)
        {
            if (!EntityManager.Exists(e)) return "nothing";
            string r = e.Index.ToString();
            if (EntityManager.HasComponent<Waypoint>(e)) r = $"stop {EntityManager.GetComponentData<Waypoint>(e).m_Index} of the line";
            if (EntityManager.HasComponent<Connected>(e))
            {
                Entity stop = EntityManager.GetComponentData<Connected>(e).m_Connected, owner = stop;
                for (int i = 0; i < 6 && EntityManager.HasComponent<Owner>(owner); i++) owner = EntityManager.GetComponentData<Owner>(owner).m_Owner;
                r += $" ({stop.Index} in {owner.Index})";
            }
            else if (EntityManager.HasComponent<Game.Buildings.TransportDepot>(e)) r = $"depot {r}";
            return r;
        }

        /// <summary>The rail a car stands on, and whether a way may begin there: ahead from the front of the train, back from its last car. As the game sees it, see PathfindTargetSeeker.AddTrainTarget.</summary>
        private string Rail(Entity car, Entity lane, float at, bool ahead)
        {
            if (!EntityManager.Exists(lane) || !EntityManager.HasComponent<Curve>(lane)) return "nothing";
            float3 way = MathUtils.Tangent(EntityManager.GetComponentData<Curve>(lane).m_Bezier, at);
            bool along = math.dot(math.forward(EntityManager.GetComponentData<Game.Objects.Transform>(car).m_Rotation), way) >= 0f;
            along ^= (EntityManager.GetComponentData<Train>(car).m_Flags & Game.Vehicles.TrainFlags.Reversed) != 0 == ahead;
            TrackLaneFlags f = EntityManager.HasComponent<Game.Net.TrackLane>(lane) ? EntityManager.GetComponentData<Game.Net.TrackLane>(lane).m_Flags : default;
            bool both = (f & TrackLaneFlags.Twoway) != 0;
            Entity net = EntityManager.HasComponent<Owner>(lane) ? EntityManager.GetComponentData<Owner>(lane).m_Owner : Entity.Null;
            string of = net == Entity.Null ? "no net" : EntityManager.HasComponent<Game.Net.Node>(net) ? $"node {net.Index}" : EntityManager.HasComponent<Game.Net.Edge>(net) ? $"{(BothWays.IsMarked(EntityManager, net) ? "station track" : "track")} {net.Index}" : $"{Name(net)} {net.Index}";
            return $"{of} ({lane.Index} at {at:0.00}, {(both ? "both ways" : "one way")}, {(ahead ? "ahead" : "back")} {(along || both ? "allowed" : "NOT ALLOWED")})";
        }

        private static V3 N(float3 v) => new V3(v.x, v.y, v.z);
    }
}
