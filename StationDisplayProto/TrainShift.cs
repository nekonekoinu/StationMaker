using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Simulation;
using Game.Vehicles;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// A train a little longer than the part of a station where trains can turn round: its last car still stands on the rail it came in by, and from there no way leads back, so the game would
    /// take the train away. Where that rail leaves the track along the platforms, others leave it too, and near that place they lie almost on each other. The cars that stand on
    /// the one are put on another one, a bit to the side, and the game searches again. The same for the front of a train that should go on by another rail. Only for trains without any way.
    /// </summary>
    public partial class TrainWatchSystem
    {
        private const float MostAside = 2f;     // metres a car may be put to the side; the next track is 4 m away

        /// <summary>What was tried for a train that finds no way: for which goal, on which rails, and the rails its two ends stood on before the first try.</summary>
        private sealed class Tries { public Entity Goal; public readonly HashSet<Entity> Rails = new HashSet<Entity>(); public Bezier4x3? Front, Back; }

        private readonly Dictionary<Entity, Tries> m_Tried = new Dictionary<Entity, Tries>();

        /// <summary>Puts one end of the train on another rail and lets the game search again. False: there is none left to try, or this is no train at a station of ours.</summary>
        private bool Shift(Entity train, PathOwner owner)
        {
            var cars = new List<Entity>();
            DynamicBuffer<LayoutElement> layout = EntityManager.GetBuffer<LayoutElement>(train, true);
            for (int i = 0; i < layout.Length; i++) cars.Add(layout[i].m_Vehicle);
            foreach (Entity car in cars) if (!EntityManager.HasComponent<TrainCurrentLane>(car) || EntityManager.HasComponent<Deleted>(car)) return false;
            if (cars.Count == 0) return false;
            if (!m_Tried.TryGetValue(train, out Tries t)) m_Tried[train] = t = new Tries();
            Entity goal = EntityManager.GetComponentData<Target>(train).m_Target;
            if (t.Goal != goal) { t.Goal = goal; t.Rails.Clear(); }     // to its depot another rail may do than to its next stop
            HashSet<Entity> tried = t.Rails;
            foreach (bool back in new[] { true, false })
            {
                TrainBogieLane at = back ? EntityManager.GetComponentData<TrainCurrentLane>(cars[cars.Count - 1]).m_Rear : EntityManager.GetComponentData<TrainCurrentLane>(cars[0]).m_Front;
                Entity now = at.m_Lane;
                if (!IsRail(now) || !(EntityManager.GetComponentData<Owner>(now).m_Owner is Entity node) || !EntityManager.HasComponent<Game.Net.Node>(node) || !EntityManager.HasBuffer<SubLane>(node)) continue;
                tried.Add(now);
                Lane rail = EntityManager.GetComponentData<Lane>(now);
                // It goes from x to w on this rail. The rest of the train is ahead of its last car and behind its first one; only when that is on the side of the station
                // is this a train that stands too far out: one that is just coming in or on its way out has the platforms on the other side.
                float4 way = at.m_CurvePosition;
                bool atEnd = back == (way.x == way.w ? Onward(cars[back ? cars.Count - 1 : 0], now, way.y) : way.w > way.x);
                PathNode inner = atEnd ? rail.m_EndNode : rail.m_StartNode;
                if (!AtStation(node, inner)) continue;
                Bezier4x3 first = (back ? t.Back : t.Front) ?? EntityManager.GetComponentData<Curve>(now).m_Bezier;
                var others = new List<(Entity Lane, bool AtEnd)>();
                DynamicBuffer<SubLane> rails = EntityManager.GetBuffer<SubLane>(node, true);
                for (int i = 0; i < rails.Length; i++)
                {
                    Entity e = rails[i].m_SubLane;
                    if (tried.Contains(e) || !IsRail(e)) continue;
                    Lane l = EntityManager.GetComponentData<Lane>(e);
                    bool starts = l.m_StartNode.Equals(inner), ends = l.m_EndNode.Equals(inner);
                    // trains must be able to leave the station on it
                    if (starts || ends && (EntityManager.GetComponentData<Game.Net.TrackLane>(e).m_Flags & TrackLaneFlags.Twoway) != 0) others.Add((e, !starts));
                }
                foreach ((Entity lane, bool end) in others)
                {
                    if (EntityManager.GetBuffer<LaneObject>(lane, true).Length > 0) continue;      // it may be free the next time
                    tried.Add(lane);
                    if (!Put(cars, now, atEnd, lane, end, first, out int moved, out float aside)) continue;
                    if (back) t.Back = first; else t.Front = first;
                    // as the game does for a new destination
                    owner.m_State = (owner.m_State & ~PathFlags.Failed) | PathFlags.Obsolete;
                    EntityManager.SetComponentData(train, owner);
                    if (m_Shifted++ < Most) Mod.Log.Info($"Trains: {train.Index} finds no way; the {(back ? "last" : "first")} {moved} of {cars.Count} cars are put over from rail {now.Index} to {lane.Index} at node {node.Index}, at most {aside:0.00} m aside, to search again");
                    return true;
                }
            }
            return false;
        }

        /// <summary>Does the train go from the start of this rail to its end? For one whose rail was made anew under it, so that it has not gone anywhere on it yet; see TrainWatch.Rail.</summary>
        private bool Onward(Entity car, Entity lane, float at)
        {
            bool along = math.dot(math.forward(EntityManager.GetComponentData<Game.Objects.Transform>(car).m_Rotation), MathUtils.Tangent(EntityManager.GetComponentData<Curve>(lane).m_Bezier, at)) >= 0f;
            return along ^ (EntityManager.GetComponentData<Train>(car).m_Flags & Game.Vehicles.TrainFlags.Reversed) != 0;
        }

        private bool IsRail(Entity lane) => EntityManager.Exists(lane) && EntityManager.HasComponent<Game.Net.TrackLane>(lane) && EntityManager.HasComponent<Lane>(lane) && EntityManager.HasComponent<Curve>(lane)
            && EntityManager.HasComponent<Owner>(lane) && EntityManager.HasBuffer<LaneObject>(lane) && !EntityManager.HasComponent<Deleted>(lane) && !EntityManager.HasComponent<Game.Tools.Temp>(lane);

        /// <summary>Is this the end of a rail on a track along the platforms of one of our stations?</summary>
        private bool AtStation(Entity node, PathNode end)
        {
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++) if (edges[i].m_Edge.Index == end.GetOwnerIndex()) return BothWays.IsMarked(EntityManager, edges[i].m_Edge);
            return false;
        }

        /// <summary>Moves all that stands on one rail to another one that leaves the track at the same place, as far along. Nothing is changed when any of it would come too far to the side of where it stood at first.</summary>
        private bool Put(List<Entity> cars, Entity from, bool fromEnd, Entity to, bool toEnd, Bezier4x3 first, out int moved, out float aside)
        {
            Bezier4x3 a = EntityManager.GetComponentData<Curve>(from).m_Bezier, b = EntityManager.GetComponentData<Curve>(to).m_Bezier;
            float most = 0f;
            float Same(float t)
            {
                if (t == (fromEnd ? 1f : 0f)) return toEnd ? 1f : 0f;
                MathUtils.Distance(b, MathUtils.Position(a, t), out float r);
                return r;
            }
            float Placed(float t)
            {
                float r = Same(t);
                float3 p = MathUtils.Position(b, r);
                most = math.max(most, math.max(math.distance(MathUtils.Position(a, t), p), MathUtils.Distance(first, p, out _)));
                return r;
            }
            var all = new List<(Entity Car, TrainCurrentLane Was, TrainCurrentLane Is)>();
            foreach (Entity car in cars)
            {
                TrainCurrentLane was = EntityManager.GetComponentData<TrainCurrentLane>(car), now = was;
                // y is where it stands, the others how far it goes on this rail
                void Bogie(ref TrainBogieLane l) { if (l.m_Lane == from) { l.m_Lane = to; float4 c = l.m_CurvePosition; l.m_CurvePosition = new float4(Same(c.x), Placed(c.y), Same(c.z), Same(c.w)); } }
                void Cache(ref TrainBogieCache l) { if (l.m_Lane == from) { l.m_Lane = to; l.m_CurvePosition = new float2(Same(l.m_CurvePosition.x), Same(l.m_CurvePosition.y)); } }
                Bogie(ref now.m_Front); Bogie(ref now.m_Rear); Cache(ref now.m_FrontCache); Cache(ref now.m_RearCache);
                if (now.m_Front.m_Lane != was.m_Front.m_Lane || now.m_Rear.m_Lane != was.m_Rear.m_Lane || now.m_FrontCache.m_Lane != was.m_FrontCache.m_Lane || now.m_RearCache.m_Lane != was.m_RearCache.m_Lane) all.Add((car, was, now));
            }
            moved = all.Count; aside = most;
            if (all.Count == 0 || most > MostAside) return false;
            // what lies behind the last bogie on the old rail is no part of its way any more
            Entity last = cars[cars.Count - 1];
            for (int i = 0; i < all.Count; i++)
            {
                (Entity car, TrainCurrentLane was, TrainCurrentLane now) = all[i];
                if (car == last && now.m_Rear.m_Lane == to && now.m_RearCache.m_Lane != to) now.m_RearCache = new TrainBogieCache(now.m_Rear);
                EntityManager.SetComponentData(car, now);
                TrainNavigationHelpers.GetCurvePositions(ref now, out float2 front, out float2 rear);
                // every rail knows what stands on it
                foreach (Entity lane in new HashSet<Entity> { was.m_Front.m_Lane, was.m_Rear.m_Lane }) if (EntityManager.Exists(lane) && EntityManager.HasBuffer<LaneObject>(lane)) NetUtils.RemoveLaneObject(EntityManager.GetBuffer<LaneObject>(lane), car);
                if (EntityManager.Exists(now.m_Front.m_Lane) && EntityManager.HasBuffer<LaneObject>(now.m_Front.m_Lane)) NetUtils.AddLaneObject(EntityManager.GetBuffer<LaneObject>(now.m_Front.m_Lane), car, front);
                if (now.m_Rear.m_Lane != now.m_Front.m_Lane && EntityManager.Exists(now.m_Rear.m_Lane) && EntityManager.HasBuffer<LaneObject>(now.m_Rear.m_Lane)) NetUtils.AddLaneObject(EntityManager.GetBuffer<LaneObject>(now.m_Rear.m_Lane), car, rear);
            }
            return true;
        }
    }
}
