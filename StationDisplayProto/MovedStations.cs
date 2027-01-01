using System;
using System.Collections.Generic;
using Game;
using Game.Areas;
using Game.Buildings;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Building = Game.Buildings.Building;
using SubArea = Game.Areas.SubArea;
using Transform = Game.Objects.Transform;

namespace StationDisplayProto
{
    // Other mods (Move It) pick up a station together with its tracks and put it down somewhere else. Its model, columns, paths and stops go along, as they are parts of it. Two things did not:
    // what the mod knows of the station was where it had been built, and the buildings with companies of their own over, under and beside it stayed behind. They cannot be parts of
    // the station: the game shows the station then when they are clicked, and moves no buildings that are parts of others. So they follow it.
    public partial class DisplaySystem
    {
        /// <summary>A building that goes with a station: which one, where it stands seen from there, and where that was on the map when last looked.</summary>
        private sealed class Tie { public Entity Station, Kind; public Transform Local, At; public float3 Home; /* where it was made, seen from the station */ public bool Away => Station == Entity.Null || math.distance(Local.m_Position.xz, Home.xz) > Apart; }

        private const float Apart = 60f;            // farther from its place beside the station a building goes its own way
        private const int Still = 25;               // frames without a move until all that is slow is worked out anew
        private readonly Dictionary<Entity, Transform> m_Stood = new Dictionary<Entity, Transform>();                       // where the stations were when last looked
        private readonly Dictionary<Entity, Tie> m_Ties = new Dictionary<Entity, Tie>();
        private readonly Dictionary<Entity, (Transform At, StationShape Shape)> m_Copies = new Dictionary<Entity, (Transform, StationShape)>();
        private readonly Dictionary<Entity, Transform> m_MovedFrom = new Dictionary<Entity, Transform>();                   // where those stood that are being moved, until they stay where they are
        private readonly HashSet<Entity> m_Rejoin = new HashSet<Entity>();                                                  // whose paths look for the streets at their new place, once those of the old one are let go
        private int m_CheckMoved;

        private static float Heading(quaternion q) { float3 f = math.mul(q, new float3(0f, 0f, 1f)); return math.atan2(f.x, f.z); }
        private Transform PlaceOf(Entity e) => EntityManager.GetComponentData<Transform>(e);

        /// <summary>The station as it stands: the one it was made as, or a copy of that at the place where it has been put since.</summary>
        internal StationShape Now(Entity building, StationShape made)
        {
            if (!EntityManager.HasComponent<Transform>(building) || !m_Shapes.TryGetValue(made.Name, out StaticObjectPrefab p) || !(Library.Of(p) is Library.Info i)) return made;
            Transform t = PlaceOf(building);
            float turn = (float)Math.IEEERemainder(Heading(t.m_Rotation) - Heading(i.Built.m_Rotation), 2.0 * Math.PI);
            // what a little ground more or less makes of its height is not a move
            if (math.distance(t.m_Position.xz, i.Built.m_Position.xz) < 0.05f && math.abs(turn) < 0.001f && math.abs(t.m_Position.y - i.Built.m_Position.y) < 0.25f) { m_Copies.Remove(building); return made; }
            if (m_Copies.TryGetValue(building, out var copy) && copy.At.Equals(t) && copy.Shape.Name == made.Name) return copy.Shape;
            System.Numerics.Vector3 N(float3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
            StationShape now = made.Moved(N(i.Built.m_Position), N(t.m_Position), turn);
            m_Copies[building] = (t, now);
            return now;
        }

        private void ForgetMoves() { m_Stood.Clear(); m_Ties.Clear(); m_Copies.Clear(); m_MovedFrom.Clear(); m_Rejoin.Clear(); m_PostsSeen.Clear(); m_GroundsSeen.Clear(); m_Bare.Clear(); m_CheckMoved = 0; }

        /// <summary>Notes where the stations stand and which buildings go with them, those that are not known yet.</summary>
        private void Register()
        {
            foreach (Entity e in new List<Entity>(m_Stood.Keys)) if (!Stands(e)) { m_Stood.Remove(e); m_Copies.Remove(e); m_Homes.Remove(e); m_Brought.Remove(e); m_RailLines.Remove(e); }
            foreach (Entity e in new List<Entity>(m_Ties.Keys)) if (!Stands(e)) m_Ties.Remove(e);
            Dictionary<Entity, StationShape> ours = WorkingStations();
            if (ours.Count == 0) return;
            using (NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp))
                foreach (Entity e in stations)
                {
                    if (m_Stood.ContainsKey(e) || !ours.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out StationShape s) || !EntityManager.HasComponent<Transform>(e)) continue;
                    m_Stood[e] = PlaceOf(e);
                    m_HomesOld.Add(e);
                    if (!Now(e, s).IsMoved) continue;
                    // moved with an older version, or just before the city was saved, or a copy: its paths may still lead to the streets of the other place
                    int streets = Reconnect(e);
                    TracksChanged();
                    Mod.Log.Info($"{s.Name} {e.Index} stands at {m_Stood[e].m_Position}; it was built at {Library.Of(m_Shapes[s.Name]).Built.m_Position}; its paths lead to {streets} streets");
                }
            Dictionary<Entity, Entity> kinds = Companions();
            if (kinds.Count == 0) return;
            using NativeArray<Entity> stores = m_Stores.ToEntityArray(Allocator.Temp);
            var met = new List<(Entity, Library.Info)>();
            foreach (Entity e in stores)
            {
                if (m_Ties.ContainsKey(e) || !kinds.TryGetValue(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab, out Entity station) || !ours.TryGetValue(station, out StationShape shape)) continue;
                Library.Info info = Library.Of(m_Shapes[shape.Name]);
                m_Ties[e] = Bind(e, station, info);
                met.Add((e, info));
            }
            foreach ((Entity e, Library.Info info) in met) Fetch(e, m_Ties[e], info);
        }

        /// <summary>It was moved or turned, not only lifted a little.</summary>
        private static bool Aside(Transform from, Transform to) => math.distance(from.m_Position.xz, to.m_Position.xz) > 0.05f || math.abs(math.dot(from.m_Rotation, to.m_Rotation)) < 0.999999f || math.abs(from.m_Position.y - to.m_Position.y) > 3f;

        private bool Stands(Entity e) => EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e) && EntityManager.HasComponent<Transform>(e);

        /// <summary>The station of this kind beside which this place is the nearest to where its building was made; none within reach: Null.</summary>
        private Entity StationOf(Entity kind, float3 home, float3 at, out float3 off)
        {
            Entity station = Entity.Null;
            float closest = float.MaxValue;
            off = default;
            foreach (KeyValuePair<Entity, Transform> s in m_Stood)
            {
                if (!Stands(s.Key) || EntityManager.GetComponentData<PrefabRef>(s.Key).m_Prefab != kind) continue;
                float3 way = ObjectUtils.LocalToWorld(s.Value, home) - at;
                if (math.length(way.xz) >= Apart || math.length(way) >= closest) continue;          // two may stand one over the other
                closest = math.length(way);
                off = way;
                station = s.Key;
            }
            return station;
        }

        /// <summary>Finds the station of this building, the nearest of its kind.</summary>
        private Tie Bind(Entity e, Entity kind, Library.Info info)
        {
            Transform at = PlaceOf(e);
            float3 home = info.Shop != null && m_Prefabs.GetEntity(info.Shop) == EntityManager.GetComponentData<PrefabRef>(e).m_Prefab ? new float3(info.Shape.Mall.Aside(info.Shape.Spec), 0f, 0f) : float3.zero;
            var t = new Tie { Kind = kind, At = at, Home = home, Station = StationOf(kind, home, at.m_Position, out _) };
            if (t.Station != Entity.Null) t.Local = ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(m_Stood[t.Station]), at);
            return t;
        }

        /// <summary>Was this building left behind where it had been made, when its station was moved with a version before 0.82? Then it is taken there. To be asked once all buildings have their ties.</summary>
        private void Fetch(Entity e, Tie t, Library.Info info)
        {
            float3 left = ObjectUtils.LocalToWorld(info.Built, t.Home) - t.At.m_Position;
            if (math.length(left.xz) > 0.1f) return;
            if (StationOf(t.Kind, t.Home, t.At.m_Position, out float3 off) != Entity.Null && math.length(off.xz) < 0.1f && !(math.abs(left.y) < 0.25f && math.abs(off.y) > 0.25f)) return;       // it is where it belongs
            Entity moved = Entity.Null;
            float nearest = float.MaxValue;
            foreach (KeyValuePair<Entity, Transform> s in m_Stood)
            {
                if (!Stands(s.Key) || EntityManager.GetComponentData<PrefabRef>(s.Key).m_Prefab != t.Kind) continue;
                float away = math.distance(s.Value.m_Position, info.Built.m_Position);
                if (math.distance(s.Value.m_Position.xz, info.Built.m_Position.xz) < 0.05f && math.abs(s.Value.m_Position.y - info.Built.m_Position.y) < 0.25f && math.dot(math.forward(s.Value.m_Rotation), math.forward(info.Built.m_Rotation)) > 0.99999f) return;      // one still stands there
                if (away < nearest) { nearest = away; moved = s.Key; }
            }
            if (moved == Entity.Null) return;
            Entity kind = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
            foreach (KeyValuePair<Entity, Tie> o in m_Ties) if (o.Key != e && o.Value.Station == moved && !o.Value.Away && Stands(o.Key) && EntityManager.GetComponentData<PrefabRef>(o.Key).m_Prefab == kind) return;      // it has one with it
            Transform to = ObjectUtils.LocalToWorld(m_Stood[moved], ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(info.Built), t.At));
            Carry(e, t.At, to);
            Mod.Log.Info($"The building {e.Index} was left behind when station {moved.Index} was moved; it is taken from {t.At.m_Position} to {to.m_Position}");
            t.Station = moved;
            t.At = to;
            t.Local = ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(m_Stood[moved]), to);
        }

        /// <summary>
        /// Something has changed at these buildings: were stations moved? Then what goes with them follows in the same frame. What the player moves together with the station, or by itself, is left
        /// where it was put, and goes along from there the next time.
        /// </summary>
        internal void Follow(NativeArray<Entity> changed)
        {
            if (m_Stood.Count == 0) return;
            HashSet<Entity> moved = null, own = null;
            var from = new Dictionary<Entity, Transform>();
            foreach (Entity e in changed)
            {
                if (m_Stood.TryGetValue(e, out Transform before))
                {
                    Transform now = PlaceOf(e);
                    if (now.Equals(before)) continue;
                    m_Stood[e] = now;
                    from[e] = before;
                    if (!m_MovedFrom.ContainsKey(e)) m_MovedFrom[e] = before;
                    (moved ??= new HashSet<Entity>()).Add(e);
                }
                else if (m_Ties.TryGetValue(e, out Tie t) && !PlaceOf(e).Equals(t.At)) (own ??= new HashSet<Entity>()).Add(e);
            }
            if (moved != null)
            {
                m_MovedNow.Clear();
                m_Joint.Clear();
                foreach (Entity e in moved) m_MovedNow[e] = from[e];
                var turned = new HashSet<Entity>();         // a node may be at the end of two of them
                foreach (Entity e in moved)
                {
                    if (IsRelocated(e, from[e], m_Stood[e]) || !Aside(from[e], m_Stood[e])) continue;
                    if (m_JoinSoon.Remove(e)) Mod.Log.Info($"Station {e.Index} was moved before its tracks were parts of it; they stay on their own");       // others may be under it by now
                    // what was laid anew in the place of a track that has gone is looked for where the station stood, not where it goes
                    if (m_RailLines.TryGetValue(e, out List<(Entity Track, float3[] Line)> lines)) lines.RemoveAll(l => !IsRail(l.Track) || !BelongsTo(l.Track, e));
                }
                // a track may have been laid from a node of its own just before: that stays with what is outside then
                foreach (Entity e in moved) if (!IsRelocated(e, from[e], m_Stood[e])) SetNodes(e, OwnRails(e).FindAll(EntityManager.HasComponent<Game.Net.Edge>), true);
                foreach (Entity e in moved) TurnSwitches(e, from[e], m_Stood[e], turned);
                foreach (Entity e in moved) if (!IsRelocated(e, from[e], m_Stood[e])) NoteJoint(e, from[e]);
                var pull = new List<Entity>();
                foreach (Entity e in moved)
                {
                    if (IsRelocated(e, from[e], m_Stood[e])) { CarryTracks(e, from[e], m_Stood[e]); m_HomesOld.Add(e); m_Brought[e] = UnityEngine.Time.frameCount; continue; }       // the ground may still settle under it
                    if (WasMoved(e, from[e], m_Stood[e])) BringTracks(e, from[e], m_Stood[e]); else m_HomesOld.Add(e);
                    pull.Add(e);
                }
                // once all are in their places: two of them may end at the same node
                foreach (Entity e in pull) PullEnds(e);
                m_MovedNow.Clear();
                m_Joint.Clear();
                foreach (KeyValuePair<Entity, Tie> tie in m_Ties)
                {
                    Tie t = tie.Value;
                    if (!moved.Contains(t.Station) || !Stands(tie.Key)) continue;
                    if (t.Away)                 // it was taken away from its station: the way between them changes, not its place
                    {
                        if (own == null || !own.Contains(tie.Key)) t.Local = ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(m_Stood[t.Station]), t.At);
                        continue;
                    }
                    Transform to = ObjectUtils.LocalToWorld(m_Stood[t.Station], t.Local);
                    if (own != null && own.Contains(tie.Key))
                    {
                        Transform now = PlaceOf(tie.Key);
                        if (math.distance(now.m_Position, to.m_Position) < 0.3f) { t.At = now; own.Remove(tie.Key); }     // it was picked up as well
                        continue;
                    }
                    Carry(tie.Key, t.At, to);
                    t.At = to;
                }
                m_CheckMoved = Still;
            }
            if (own != null)
                foreach (Entity e in own)
                {
                    Tie t = m_Ties[e];
                    t.At = PlaceOf(e);
                    if (!Stands(t.Station)) t.Station = StationOf(t.Kind, t.Home, t.At.m_Position, out _);
                    if (m_Stood.TryGetValue(t.Station, out Transform station)) t.Local = ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(station), t.At);
                }
        }

        /// <summary>Puts a building somewhere else, with the ground around it. The rest is up to the game, as if the player had placed it there.</summary>
        private void Carry(Entity e, Transform from, Transform to)
        {
            EntityManager.SetComponentData(e, to);
            var areas = new List<Entity>();
            if (EntityManager.HasBuffer<SubArea>(e)) foreach (SubArea a in EntityManager.GetBuffer<SubArea>(e, true)) if (EntityManager.Exists(a.m_Area) && EntityManager.HasBuffer<Game.Areas.Node>(a.m_Area) && !EntityManager.HasComponent<Deleted>(a.m_Area)) areas.Add(a.m_Area);
            Transform back = ObjectUtils.InverseTransform(from);
            foreach (Entity a in areas)
            {
                DynamicBuffer<Game.Areas.Node> nodes = EntityManager.GetBuffer<Game.Areas.Node>(a);
                for (int i = 0; i < nodes.Length; i++) { Game.Areas.Node n = nodes[i]; n.m_Position = ObjectUtils.LocalToWorld(to, ObjectUtils.WorldToLocal(back, n.m_Position)); nodes[i] = n; }
                if (!EntityManager.HasComponent<Updated>(a)) EntityManager.AddComponent<Updated>(a);
            }
            if (!EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
            if (!EntityManager.HasComponent<BatchesUpdated>(e)) EntityManager.AddComponent<BatchesUpdated>(e);
        }

        /// <summary>Has the game look again whether the streets that the paths of this station lead to are still beside them, and joins the paths to those that are there a little later. Returns how many streets that were.</summary>
        private int Reconnect(Entity station)
        {
            int streets = m_Exits.Loosen(station);
            if (EntityManager.HasBuffer<InstalledUpgrade>(station))
                using (NativeArray<InstalledUpgrade> upgrades = EntityManager.GetBuffer<InstalledUpgrade>(station, true).ToNativeArray(Allocator.Temp))
                    foreach (InstalledUpgrade u in upgrades) if (EntityManager.Exists(u.m_Upgrade)) streets += m_Exits.Loosen(u.m_Upgrade);
            m_Rejoin.Add(station);
            return streets;
        }

        /// <summary>The buildings that go with a station.</summary>
        private List<Entity> With(Entity station)
        {
            var r = new List<Entity>(); foreach (KeyValuePair<Entity, Tie> t in m_Ties) if (t.Value.Station == station && !t.Value.Away) r.Add(t.Key);
            return r;
        }

        /// <summary>The stations that were moved stay where they are now: all that depends on their places is looked at again.</summary>
        private void AfterMoves()
        {
            bool aside = false;
            foreach (KeyValuePair<Entity, Transform> m in m_MovedFrom)
            {
                if (!Stands(m.Key) || !m_Stood.TryGetValue(m.Key, out Transform now)) continue;
                if (m_RailLines.TryGetValue(m.Key, out List<(Entity Track, float3[] Line)> lines) && Aside(m.Value, now))
                {
                    NoteLines(m.Key, OwnRails(m.Key).FindAll(EntityManager.HasComponent<Game.Net.Edge>));       // they may be bent by now
                    m_RailLines[m.Key].AddRange(lines.FindAll(l => !IsRail(l.Track)));                          // gone since the move: what is laid there next takes its place
                }
                aside |= Aside(m.Value, now);
                m_Room.Moved(m.Key, m.Value);
                m_Exits.Forget(m.Key);
                World.GetExistingSystemManaged<EntranceSystem>()?.Forget(m.Key);
                int streets = Reconnect(m.Key), with = 0;
                foreach (Tie t in m_Ties.Values) if (t.Station == m.Key && !t.Away) with++;
                Mod.Log.Info($"Station {m.Key.Index} was moved from {m.Value.m_Position} to {now.m_Position}, turned by {math.degrees(math.abs(Math.IEEERemainder(Heading(now.m_Rotation) - Heading(m.Value.m_Rotation), 2.0 * Math.PI))):0.0} degrees; {with} buildings go with it, its paths led to {streets} streets");
            }
            if (aside) m_Joints?.Calm();       // not when only the ground lifts one: that may be the very reason why a joint finds no rest
            m_MovedFrom.Clear();
            m_CheckRest = false;        // not before the game has let go of the old streets
            TracksChanged();
            NetsChanged();
        }
    }

    /// <summary>Right after the tools, before the game looks at what they have changed: buildings that go with a station are taken along in the same frame.</summary>
    public partial class MovedSystem : GameSystemBase
    {
        private EntityQuery m_Changed, m_Rails;
        private DisplaySystem m_Display;
        private bool m_Failed, m_FastenFailed;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Changed = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<Transform>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<CommercialProperty>() },
                None = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            m_Rails = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<Game.Net.Edge>(), ComponentType.ReadOnly<Game.Net.Node>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
            RequireAnyForUpdate(m_Changed, m_Rails);
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            m_Failed = m_FastenFailed = false;
        }

        protected override void OnUpdate()
        {
            // this keeps damage out of the city, so it goes on when the rest has failed
            if (!m_FastenFailed && !m_Rails.IsEmptyIgnoreFilter)
                try { using NativeArray<Entity> nets = m_Rails.ToEntityArray(Allocator.Temp); using NativeArray<Owner> by = m_Rails.ToComponentDataArray<Owner>(Allocator.Temp); m_Display.Fasten(nets, by); }
                catch (Exception e) { m_FastenFailed = true; Mod.Log.Error(e, "Could not fix the height of the tracks of stations"); }
            if (m_Failed) return;
            try
            {
                using (NativeArray<Entity> changed = m_Changed.ToEntityArray(Allocator.Temp)) m_Display.Follow(changed);
                if (m_Rails.IsEmptyIgnoreFilter) return;
                using NativeArray<Owner> owners = m_Rails.ToComponentDataArray<Owner>(Allocator.Temp);
                m_Display.RailsChanged(owners);
            }
            catch (Exception e) { m_Failed = true; m_Display.FollowFailed(); Mod.Log.Error(e, "Could not follow a station that was moved"); }
        }
    }
}
