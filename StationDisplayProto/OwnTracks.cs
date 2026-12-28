using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using SubNet = Game.Net.SubNet;
using ObjectUtils = Game.Objects.ObjectUtils;
using Transform = Game.Objects.Transform;

namespace StationDisplayProto
{
    // The tracks of a station can be parts of it, as they are in the game's own stations: whoever demolishes the station or picks it up with another mod has its tracks along. The game knows
    // them as such by two things, which only go together: the net has the station for its owner, and the station has it in its list of nets (made anew from the owners when a city is loaded).
    //
    // A node where tracks from outside end is not a part: the game leaves it there when the station goes, and that works for certain only when it belongs to nobody. It is one as soon as all
    // that ends there belongs to the station.
    public partial class DisplaySystem
    {
        /// <summary>A track that is longer than that behind the platforms stays on its own: it would go with the station. New nodes are made half a metre behind them, 20 m from any other at least (TrackCuts).</summary>
        private const float MostOver = 25f;
        private const float WorthANode = 21f;       // with less of it under the platforms no node was made at their end

        private static DisplaySystem s_This;
        private Site m_TrackSite;
        private readonly Dictionary<Entity, (int Frames, bool Asked)> m_JoinSoon = new Dictionary<Entity, (int, bool)>();
        private readonly Dictionary<Entity, List<Entity>> m_Aside = new Dictionary<Entity, List<Entity>>();
        private bool m_IsAside, m_OwnFailed, m_AsideFailed;
        private int m_Orphans;

        /// <summary>This net belongs to something that is not one of our stations. Their own tracks are tracks like any other for all that the mod does.</summary>
        internal static bool OfOther(EntityManager m, Entity net)
        {
            if (!m.HasComponent<Owner>(net)) return false;
            Entity owner = m.GetComponentData<Owner>(net).m_Owner;
            return s_This == null || !m.Exists(owner) || !m.HasComponent<PrefabRef>(owner) || !s_This.WorkingStations().ContainsKey(m.GetComponentData<PrefabRef>(owner).m_Prefab);
        }

        /// <summary>Nets that belong to something, but only those with rails.</summary>
        internal static EntityQueryDesc[] WithOwned(EntityQueryDesc free, params ComponentType[] more)
        {
            EntityQueryDesc Of(ComponentType kind)
            {
                var all = new List<ComponentType>(free.All) { ComponentType.ReadOnly<Owner>(), kind };
                foreach (ComponentType t in more) all.Add(t);
                return new EntityQueryDesc { All = all.ToArray(), Any = free.Any, None = Array.FindAll(free.None, t => t.TypeIndex != ComponentType.ReadOnly<Owner>().TypeIndex) };
            }
            return new[] { free, Of(ComponentType.ReadOnly<TrainTrack>()), Of(ComponentType.ReadOnly<SubwayTrack>()) };
        }

        private bool IsRail(Entity net) => EntityManager.Exists(net) && !EntityManager.HasComponent<Deleted>(net) && !EntityManager.HasComponent<Temp>(net) && EntityManager.HasComponent<PrefabRef>(net)
            && EntityManager.HasComponent<NetData>(EntityManager.GetComponentData<PrefabRef>(net).m_Prefab) && (EntityManager.GetComponentData<NetData>(EntityManager.GetComponentData<PrefabRef>(net).m_Prefab).m_RequiredLayers & Rail.Any) != 0;

        private bool BelongsTo(Entity net, Entity station) => EntityManager.HasComponent<Owner>(net) && EntityManager.GetComponentData<Owner>(net).m_Owner == station;

        /// <summary>The tracks and nodes that are parts of this station.</summary>
        private List<Entity> OwnRails(Entity station)
        {
            var r = new List<Entity>();
            if (m_Aside.TryGetValue(station, out List<Entity> aside)) r.AddRange(aside.FindAll(n => IsRail(n) && BelongsTo(n, station)));
            if (!EntityManager.HasBuffer<SubNet>(station)) return r;
            DynamicBuffer<SubNet> nets = EntityManager.GetBuffer<SubNet>(station, true);
            for (int i = 0; i < nets.Length; i++) if (IsRail(nets[i].m_SubNet) && BelongsTo(nets[i].m_SubNet, station) && !r.Contains(nets[i].m_SubNet)) r.Add(nets[i].m_SubNet);
            return r;
        }

        /// <summary>Is this one of our stations, and are its tracks parts of it?</summary>
        internal bool IsStation(Entity e, out bool whole)
        {
            whole = false;
            if (e == Entity.Null || !Stands(e) || !EntityManager.HasComponent<PrefabRef>(e) || !WorkingStations().ContainsKey(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab)) return false;
            whole = OwnRails(e).Exists(EntityManager.HasComponent<Edge>);
            return true;
        }

        /// <summary>The shape of a station as it stands there now; null when it has gone or is none of ours.</summary>
        internal StationShape ShapeOf(Entity station) => Stands(station) && EntityManager.HasComponent<PrefabRef>(station) && WorkingStations().TryGetValue(EntityManager.GetComponentData<PrefabRef>(station).m_Prefab, out StationShape s) ? Now(station, s) : null;

        // ------------------------------------------------------------ which tracks

        /// <summary>How much of a track is beside the platforms, and how far it goes on behind them at the one end or the other. By the line it was laid along, not its rails.</summary>
        private (float Under, float Over) Extent(StationShape s, Survey survey, Entity track)
        {
            Bezier4x3 c = EntityManager.GetComponentData<Curve>(track).m_Bezier;
            float length = MathUtils.Length(c), wide = Survey.Half(s.Plan) + 3f;
            int n = (int)math.clamp(math.ceil(length), 8f, 800f), first = -1, last = -1;
            for (int i = 0; i <= n; i++)
            {
                float3 p = MathUtils.Position(c, i / (float)n);
                if (!survey.Locate(new System.Numerics.Vector3(p.x, p.y, p.z), out float x, out float up, out float z) || z < s.Line.Z0 || z > s.Line.Z1 || math.abs(up) > 3f || math.abs(x) > wide + math.abs(s.Line.Length) * 0.02f) continue;
                if (first < 0) first = i;
                last = i;
            }
            return first < 0 ? (0f, length) : (MathUtils.Length(c, new Bounds1(first / (float)n, last / (float)n)), math.max(MathUtils.Length(c, new Bounds1(0f, first / (float)n)), MathUtils.Length(c, new Bounds1(last / (float)n, 1f))));
        }

        /// <summary>The tracks under a station; worked out once while all stations are looked at, as each asks for those of its neighbours too.</summary>
        private List<Entity> Under(StationShape s)
        {
            if (m_Under == null) return m_TrackSite.TracksUnder(s, true);
            if (!m_Under.TryGetValue(s, out List<Entity> r)) m_Under[s] = r = m_TrackSite.TracksUnder(s, true);
            return r;
        }
        private Dictionary<StationShape, List<Entity>> m_Under;

        /// <summary>The tracks that can be parts of this station. "stuck": how many go on too far behind its ends. "shared": gets those another station stands on as well; they go with neither. "settled": a station that was moved may be here only for the moment, it takes nothing away; "claimed" gets what it stands on.</summary>
        private List<Entity> Wanted(Entity station, StationShape shape, out int stuck, HashSet<Entity> shared = null, bool settled = false, HashSet<Entity> claimed = null)
        {
            m_TrackSite ??= new Site(World);
            var held = new HashSet<Entity>();
            var r = new List<Entity>();
            foreach (StationShape s in shape.Cross == null ? new[] { shape } : new[] { shape, shape.Cross.Lower })
            {
                var survey = new Survey(s.Line);
                foreach (Entity track in Under(s))
                {
                    if (r.Contains(track) || EntityManager.HasComponent<Owner>(track) && !BelongsTo(track, station)) continue;
                    (float under, float over) = Extent(s, survey, track);
                    if (under < 1f) continue;
                    if (over <= MostOver) r.Add(track); else if (under >= WorthANode) held.Add(track);
                }
            }
            // what another station stands on as well stays on its own
            foreach (StationShape s in Standing(true))
            {
                if (s.Name == shape.Name && s.Line.Origin == shape.Line.Origin || shape.Cross != null && s.Name == shape.Cross.Lower.Name && s.Line.Origin == shape.Cross.Lower.Line.Origin) continue;
                if (System.Numerics.Vector3.Distance(s.Line.Origin, shape.Line.Origin) > s.Line.Length + shape.Line.Length + 200f) continue;
                if (settled && s.IsMoved) { claimed?.UnionWith(Under(s)); continue; }
                foreach (Entity track in Under(s)) { r.Remove(track); held.Remove(track); shared?.Add(track); }
            }
            stuck = held.Count;
            return r;
        }

        // ------------------------------------------------------------ taking them in, letting them go

        private void Own(Entity net, Entity station)
        {
            if (!BelongsTo(net, station)) m_HomesOld.Add(station);
            if (EntityManager.HasComponent<Owner>(net)) EntityManager.SetComponentData(net, new Owner(station)); else EntityManager.AddComponentData(net, new Owner(station));
            Fasten(new List<Entity> { net });
            if (m_IsAside) { if (!m_Aside.TryGetValue(station, out List<Entity> aside)) m_Aside[station] = aside = new List<Entity>(); if (!aside.Contains(net)) aside.Add(net); return; }
            DynamicBuffer<SubNet> nets = EntityManager.GetBuffer<SubNet>(station);
            for (int i = 0; i < nets.Length; i++) if (nets[i].m_SubNet == net) return;
            nets.Add(new SubNet(net));
        }

        private void Free(Entity net, Entity station)
        {
            m_HomesOld.Add(station);
            if (EntityManager.HasComponent<Owner>(net)) EntityManager.RemoveComponent<Owner>(net);
            if (m_Aside.TryGetValue(station, out List<Entity> aside)) aside.Remove(net);
            if (!EntityManager.HasBuffer<SubNet>(station)) return;
            DynamicBuffer<SubNet> nets = EntityManager.GetBuffer<SubNet>(station);
            for (int i = nets.Length - 1; i >= 0; i--) if (nets[i].m_SubNet == net) nets.RemoveAt(i);
        }

        /// <summary>The nodes between the tracks of a station belong to it, those where others end do not.</summary>
        private int SetNodes(Entity station, List<Entity> tracks, bool onlyFree = false)
        {
            var nodes = new HashSet<Entity>();
            foreach (Entity e in tracks) { Edge ends = EntityManager.GetComponentData<Edge>(e); nodes.Add(ends.m_Start); nodes.Add(ends.m_End); }
            foreach (Entity e in OwnRails(station)) if (EntityManager.HasComponent<Node>(e)) nodes.Add(e);
            int changed = 0;
            foreach (Entity node in nodes)
            {
                if (!IsRail(node) || !EntityManager.HasBuffer<ConnectedEdge>(node)) continue;
                bool all = true, any = false;
                DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
                for (int i = 0; i < edges.Length; i++)
                {
                    Entity e = edges[i].m_Edge;
                    if (!EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Temp>(e)) continue;
                    any = true;
                    all &= BelongsTo(e, station);
                }
                bool now = BelongsTo(node, station);
                if (now == (all && any) || !now && (onlyFree || EntityManager.HasComponent<Owner>(node))) continue;
                if (now) Free(node, station); else Own(node, station);
                changed++;
            }
            return changed;
        }

        /// <summary>A little later the tracks of this station become parts of it. "asked": by the player, who is told when that is not possible.</summary>
        internal void JoinSoon(Entity station, bool asked) => m_JoinSoon[station] = (asked ? 10 : 2, asked);

        private void Join(Entity station, bool asked)
        {
            if (!Stands(station) || !EntityManager.HasBuffer<SubNet>(station) || !(ShapeOf(station) is StationShape shape)) return;
            List<Entity> wanted = Wanted(station, shape, out int stuck);
            if (stuck > 0 || wanted.Count == 0)
            {
                Mod.Log.Info($"{shape.Name} {station.Index}: its tracks stay on their own, {stuck} go on too far behind its ends, {wanted.Count} would do");
                if (asked)
                    BugReport.Say(Mod.Japanese
                        ? "この駅の線路は、駅の一部にできませんでした。\n\nホームの端の近くに、線路を区切るつなぎ目を作れなかったためです。線路は今のままで、駅もこれまでどおり使えます。"
                        : Chinese.En("The tracks of this station could not be made part of it.\n\nNo node could be added to divide the tracks near the ends of the platforms. The tracks have not been changed, and the station works as before."));
                return;
            }
            foreach (Entity e in wanted) Own(e, station);
            int nodes = SetNodes(station, wanted);
            NoteLines(station, wanted);
            Mod.Log.Info($"{shape.Name} {station.Index}: {wanted.Count} tracks and {nodes} nodes are parts of the station now");
        }

        /// <summary>The tracks of this station are tracks on their own again.</summary>
        internal void Part(Entity station)
        {
            List<Entity> own = OwnRails(station);
            foreach (Entity e in own) Free(e, station);
            m_RailLines.Remove(station);
            Mod.Log.Info($"Station {station.Index}: {own.Count} tracks and nodes are on their own again");
        }

        private readonly Dictionary<Entity, List<(Entity Track, float3[] Line)>> m_RailLines = new Dictionary<Entity, List<(Entity, float3[])>>();       // where the own tracks of a station ran when they became parts of it, seen from it

        private void NoteLines(Entity station, List<Entity> tracks)
        {
            Transform back = ObjectUtils.InverseTransform(PlaceOf(station));
            m_RailLines[station] = tracks.ConvertAll(e => (e, LineOf(e, back)));
        }

        private float3[] LineOf(Entity track, Transform back) => Array.ConvertAll(Points(EntityManager.GetComponentData<Curve>(track).m_Bezier), p => ObjectUtils.WorldToLocal(back, p));

        private static bool On(float3[] line, float3 p)
        {
            for (int i = 1; i < line.Length; i++) if (MathUtils.DistanceSquared(new Line2.Segment(line[i - 1].xz, line[i].xz), p.xz, out float t) < 1f && math.abs(math.lerp(line[i - 1].y, line[i].y, t) - p.y) < 3f) return true;
            return false;
        }

        private static float3[] Points(Bezier4x3 c)
        {
            var r = new float3[(int)math.clamp(math.ceil(MathUtils.Length(c) / 4f), 4f, 120f) + 1];
            for (int i = 0; i < r.Length; i++) r[i] = MathUtils.Position(c, i / (r.Length - 1f));
            return r;
        }

        private readonly HashSet<Entity> m_Relocated = new HashSet<Entity>();       // stations the player has relocated since the city was opened: there may be tracks of others under them, even back where they were built

        /// <summary>Does the middle of this track lie on one of these?</summary>
        private bool IsCovered(Entity track, List<Entity> own, out float3 middle)
        {
            middle = MathUtils.Position(EntityManager.GetComponentData<Curve>(track).m_Bezier, 0.5f);
            foreach (Entity e in own)
            {
                Bezier4x3 c = EntityManager.GetComponentData<Curve>(e).m_Bezier;
                if (MathUtils.Distance(c.xz, middle.xz, out float t) < 1f && math.abs(MathUtils.Position(c, t).y - middle.y) < 3f) return true;
            }
            return false;
        }

        /// <summary>
        /// Does this track run where one of the station's own did when it was first looked at? Then it was made from that, or laid again in its place. A station that is picked up with another mod may come to a stop over tracks that have nothing to do with
        /// it: were these taken in, they would go along from there, and undoing the move would not bring them back.
        /// </summary>
        private bool FromOwn(Entity station, Entity track, List<Entity> own)
        {
            if (!m_RailLines.TryGetValue(station, out List<(Entity Track, float3[] Line)> lines)) return false;
            // Where its own track is still there, this one is another that happens to lie in the same place. That holds as well when its own is bent by now, as it ends at a node that stayed behind.
            if (IsCovered(track, own, out float3 middle)) return false;
            Transform back = ObjectUtils.InverseTransform(PlaceOf(station));
            float3 inside = ObjectUtils.WorldToLocal(back, middle);
            if (lines.Exists(l => own.Contains(l.Track) && On(l.Line, inside) && !Array.TrueForAll(LineOf(l.Track, back), p => On(l.Line, p)))) return false;       // one that is not bent was looked at above already
            float3[] all = LineOf(track, back);
            int on = 0;
            foreach (float3 p in all) if (lines.Exists(l => On(l.Line, p))) on++;
            return on >= all.Length * 0.7f;
        }

        /// <summary>Tracks have changed: what the game made of a station's own ones belongs to it as well, and what lies elsewhere by now does not.</summary>
        private void KeepOwn()
        {
            if (m_OwnFailed) return;
            m_Under = new Dictionary<StationShape, List<Entity>>();
            try
            {
                using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
                // a station that was picked up may be over the tracks of another only for the moment: neither lets go of its own for that
                foreach (Entity e in stations)
                {
                    if (!IsStation(e, out bool whole) || !whole && !m_RailLines.ContainsKey(e) || !(ShapeOf(e) is StationShape shape)) continue;       // its only track may just have been replaced
                    HashSet<Entity> shared = new HashSet<Entity>(), claimed = new HashSet<Entity>();
                    List<Entity> own = OwnRails(e).FindAll(EntityManager.HasComponent<Edge>), wanted = Wanted(e, shape, out _, shape.IsMoved ? null : shared, true, claimed);
                    int taken = 0, let = 0;
                    if (!m_RailLines.ContainsKey(e)) NoteLines(e, own);
                    foreach (Entity track in wanted) if (!own.Contains(track) && (!shape.IsMoved && !claimed.Contains(track) && !(m_Relocated.Contains(e) && IsCovered(track, own, out _)) || FromOwn(e, track, own))) { Own(track, e); own.Add(track); m_RailLines[e].Add((track, LineOf(track, ObjectUtils.InverseTransform(PlaceOf(e))))); taken++; }
                    foreach (Entity track in own.FindAll(t => !wanted.Contains(t)))
                    {
                        bool under = Extent(shape, new Survey(shape.Line), track).Under > 0f || shape.Cross != null && Extent(shape.Cross.Lower, new Survey(shape.Cross.Lower.Line), track).Under > 0f;
                        if (under && !shared.Contains(track)) continue;
                        if (shape.IsMoved && IsHeld(track, e)) continue;       // it only reaches back to the node of a neighbour, and is as it was when the station is put back
                        Free(track, e);
                        own.Remove(track);
                        let++;
                    }
                    int nodes = SetNodes(e, own);
                    if (taken + let + nodes > 0) Mod.Log.Info($"{shape.Name} {e.Index}: {taken} more tracks are parts of the station, {let} no longer, {nodes} nodes changed");
                }
            }
            catch (Exception e) { m_OwnFailed = true; Mod.Log.Error(e, "Could not look at the tracks that are parts of stations"); }
            finally { m_Under = null; }
        }

        // ------------------------------------------------------------ every frame

        private void WatchOwn()
        {
            if (!m_OwnFailed) try { LearnHomes(); } catch (Exception e) { m_OwnFailed = true; Mod.Log.Error(e, "Could not note where the tracks of stations lie"); }
            // these two keep damage out of the saved city, so they go on whatever else has failed
            if (m_Orphans > 0 && --m_Orphans == 0) try { FreeOrphans(); } catch (Exception e) { m_OwnFailed = true; Mod.Log.Error(e, "Could not free the tracks of stations that are gone"); }
            try
            {
                // While a building is added to a station the game lays all nets of the station anew: on the ground at the height of the ground, and none where the new building wants room. Tracks
                // are to stay as they are, so they are out of its sight then.
                m_ToolInHand ??= World.GetOrCreateSystemManaged<ToolSystem>();
                bool aside = m_ToolInHand.activeTool is ObjectToolBaseSystem || m_ToolInHand.activeTool is AreaToolSystem;
                if (aside != m_IsAside) PutAside(aside);
            }
            catch (Exception e) { if (!m_AsideFailed) Mod.Log.Error(e, "Could not take the tracks of stations out of the way of a tool; stations have them again when the city is loaded"); m_AsideFailed = true; }
            if (m_OwnFailed || m_JoinSoon.Count == 0) return;
            try
            {
                foreach (Entity e in new List<Entity>(m_JoinSoon.Keys))
                {
                    (int frames, bool asked) = m_JoinSoon[e];
                    if (frames > 1) { m_JoinSoon[e] = (frames - 1, asked); continue; }
                    m_JoinSoon.Remove(e);
                    Join(e, asked);
                }
            }
            catch (Exception e) { m_OwnFailed = true; m_JoinSoon.Clear(); Mod.Log.Error(e, "Could not make tracks parts of a station"); }
        }

        private void PutAside(bool aside)
        {
            m_IsAside = aside;
            if (aside)
            {
                using NativeArray<Entity> stations = m_Buildings.ToEntityArray(Allocator.Temp);
                foreach (Entity e in stations)
                {
                    if (!IsStation(e, out _)) continue;
                    List<Entity> own = OwnRails(e);
                    if (own.Count == 0) continue;
                    m_Aside[e] = own;
                    DynamicBuffer<SubNet> nets = EntityManager.GetBuffer<SubNet>(e);
                    for (int i = nets.Length - 1; i >= 0; i--) if (own.Contains(nets[i].m_SubNet)) nets.RemoveAt(i);
                }
                return;
            }
            var back = new Dictionary<Entity, List<Entity>>(m_Aside);
            m_Aside.Clear();
            foreach (KeyValuePair<Entity, List<Entity>> s in back)
                if (Stands(s.Key) && EntityManager.HasBuffer<SubNet>(s.Key)) foreach (Entity net in s.Value) if (IsRail(net) && BelongsTo(net, s.Key)) Own(net, s.Key);
        }

        /// <summary>A station has gone. The game may leave a node behind that still has it for its owner, as it does with its own stations.</summary>
        internal void StationGone() => m_Orphans = 4;

        private void FreeOrphans()
        {
            var orphans = new List<Entity>();
            using (NativeArray<Entity> nets = m_OwnedRails.ToEntityArray(Allocator.Temp))
                foreach (Entity e in nets) if (IsRail(e) && !EntityManager.Exists(EntityManager.GetComponentData<Owner>(e).m_Owner)) orphans.Add(e);
            int tracks = 0;
            foreach (Entity e in orphans) { if (EntityManager.HasComponent<Edge>(e)) tracks++; EntityManager.RemoveComponent<Owner>(e); }
            if (orphans.Count > 0) { TracksChanged(); Mod.Log.Info($"{tracks} tracks and {orphans.Count - tracks} nodes had an owner that is gone; they are on their own now"); }
        }
        private EntityQuery m_OwnedRails;

        private void CreateOwn()
        {
            s_This = this;
            m_OwnedRails = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<PrefabRef>() },
                Any = new[] { ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Edge>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            });
        }

        private void ForgetOwn() { m_JoinSoon.Clear(); m_Aside.Clear(); m_IsAside = m_OwnFailed = m_AsideFailed = false; m_Under = null; m_Orphans = 4; m_Homes.Clear(); m_HomesOld.Clear(); m_Brought.Clear(); m_RailLines.Clear(); m_Relocated.Clear(); m_MovedNow.Clear(); m_Joint.Clear(); }       // once in every city: the owners may have gone while it was open without the mod

        // ------------------------------------------------------------ moved together

        /// <summary>One of its ends stays where it is when the station is moved.</summary>
        private bool IsHeld(Entity track, Entity station)
        {
            Edge ends = EntityManager.GetComponentData<Edge>(track);
            foreach (Entity node in new[] { ends.m_Start, ends.m_End }) if (IsRail(node) && !BelongsTo(node, station) && HeldByOther(node, station)) return true;
            return false;
        }

        /// <summary>Where the tracks of another station or building end the node stays, as these lie along platforms too; the tracks of the one that was moved reach back to it. For nodes this one does not own.</summary>
        private bool HeldByOther(Entity node, Entity station, float3? end = null)
        {
            if (EntityManager.HasComponent<Owner>(node)) return true;
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return false;
            DynamicBuffer<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++) if (EntityManager.HasComponent<Edge>(edges[i].m_Edge) && !EntityManager.HasComponent<Deleted>(edges[i].m_Edge) && EntityManager.HasComponent<Owner>(edges[i].m_Edge) && !BelongsTo(edges[i].m_Edge, station)
                && !Together(edges[i].m_Edge)) return true;
            return false;

            // Both were moved in this frame, and the node would go to the same place with either. On a slope one may have been lifted more than the other: it goes along all the same, at the height of one of them. "end": where the track of the station ends by now, once all tracks are in their places.
            bool Together(Entity track)
            {
                Entity other = EntityManager.GetComponentData<Owner>(track).m_Owner;
                if (!m_MovedNow.TryGetValue(other, out Transform was) || !m_MovedNow.TryGetValue(station, out Transform mine)) return false;
                if (end != null)
                {
                    Bezier4x3 c = EntityManager.GetComponentData<Curve>(track).m_Bezier;
                    return math.distance((EntityManager.GetComponentData<Edge>(track).m_Start == node ? c.a : c.d).xz, end.Value.xz) < 0.05f;
                }
                float3 at = EntityManager.GetComponentData<Node>(node).m_Position;
                float3 To(Entity s, Transform from) => ObjectUtils.LocalToWorld(m_Stood[s], ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(from), at));
                return math.distance(To(other, was).xz, To(station, mine).xz) < 0.05f;
            }
        }

        private readonly Dictionary<Entity, Transform> m_MovedNow = new Dictionary<Entity, Transform>();        // the stations that were moved in this frame, and from where
        private readonly Dictionary<Entity, float3> m_Joint = new Dictionary<Entity, float3>();         // the nodes between two of them, and where these go

        /// <summary>
        /// Nodes where this station meets another that was moved in the same way go with both. That is worked out before the tracks are in their places: one that was moved by itself earlier does not end at
        /// the node any more once it has them back as they were. A node that is not at the end of the track any more was picked up as well (Move It sees it, but not the tracks): that is where it belongs already.
        /// </summary>
        private void NoteJoint(Entity station, Transform from)
        {
            foreach (Entity track in OwnRails(station))
            {
                if (!EntityManager.HasComponent<Edge>(track)) continue;
                if (EntityManager.HasComponent<Updated>(track)) continue;       // somebody else takes care of the tracks too
                Edge ends = EntityManager.GetComponentData<Edge>(track);
                Bezier4x3 c = EntityManager.GetComponentData<Curve>(track).m_Bezier;
                foreach (Entity node in new[] { ends.m_Start, ends.m_End })
                {
                    if (!IsRail(node) || BelongsTo(node, station) || m_Joint.ContainsKey(node) || HeldByOther(node, station) || !HeldByOther(node, station, new float3(float.MaxValue))) continue;
                    float3 at = EntityManager.GetComponentData<Node>(node).m_Position;
                    if (math.distance(node == ends.m_Start ? c.a : c.d, at) > 0.05f) continue;
                    m_Joint[node] = ObjectUtils.LocalToWorld(m_Stood[station], ObjectUtils.WorldToLocal(ObjectUtils.InverseTransform(from), at));
                }
            }
        }

        /// <summary>Where a track or node that is part of a station lies, seen from the station.</summary>
        private struct Home { public Bezier4x3 Curve; public float3 At; public quaternion Turn; public float2 Elevation; }

        private readonly Dictionary<Entity, Dictionary<Entity, Home>> m_Homes = new Dictionary<Entity, Dictionary<Entity, Home>>();
        private readonly HashSet<Entity> m_HomesOld = new HashSet<Entity>();                         // stations whose tracks have changed since that was noted
        private readonly Dictionary<Entity, int> m_Brought = new Dictionary<Entity, int>();          // the frame in which a station was moved last

        /// <summary>
        /// Whenever the ground changes anywhere near it, the game takes a track of a building to the height of that building's lot (GroundHeightSystem), wherever no track from outside holds its end: 100 m from the
        /// middle of the station that was 50 m under the ground, which was dug out down to it (0.84.0 to 0.86.0). As with paths (OwnGround) an Elevation is what tells it that the height is meant; all tracks in
        /// the game's own stations have one. 0 means nothing else to it. It may be gone after a tool of the game has worked on the track, so this is done again whenever one has changed, before the game
        /// looks at the ground in the same frame (MovedSystem).
        /// </summary>
        private void Fasten(List<Entity> rails)
        {
            var all = new HashSet<Entity>(rails);
            foreach (Entity e in rails)
                if (EntityManager.HasComponent<Edge>(e)) { Edge ends = EntityManager.GetComponentData<Edge>(e); all.Add(ends.m_Start); all.Add(ends.m_End); }       // also the nodes tracks from outside end at: these may be taken away
            foreach (Entity e in all)
            {
                if (!EntityManager.Exists(e) || EntityManager.HasComponent<Game.Net.Elevation>(e) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Temp>(e)) continue;
                if (!IsRail(e) || EntityManager.HasComponent<Owner>(e) && !IsStation(EntityManager.GetComponentData<Owner>(e).m_Owner, out _)) continue;      // that of another building is its own affair
                EntityManager.AddComponentData(e, default(Game.Net.Elevation));
            }
        }

        /// <summary>The same for those of these that are parts of a station.</summary>
        internal void Fasten(NativeArray<Entity> nets, NativeArray<Owner> owners)
        {
            var ours = new Dictionary<Entity, bool>();
            var rails = new List<Entity>();
            for (int i = 0; i < nets.Length; i++)
            {
                Entity owner = owners[i].m_Owner;
                if (!ours.TryGetValue(owner, out bool its)) ours[owner] = its = IsStation(owner, out _);
                if (its && IsRail(nets[i])) rails.Add(nets[i]);
            }
            if (rails.Count > 0) Fasten(rails);
        }

        /// <summary>Notes how the tracks lie in their stations, for those where that may have changed. Before any tool runs: all is as the last frame left it.</summary>
        private void LearnHomes()
        {
            if (m_HomesOld.Count == 0) return;
            foreach (Entity station in new List<Entity>(m_HomesOld))
            {
                if (!Stands(station)) { m_HomesOld.Remove(station); m_Homes.Remove(station); m_Brought.Remove(station); continue; }
                Fasten(OwnRails(station));
                if (!m_Stood.TryGetValue(station, out Transform at)) continue;       // it is not known yet
                m_HomesOld.Remove(station);
                if (!m_RailLines.ContainsKey(station) && IsStation(station, out bool whole) && whole) NoteLines(station, OwnRails(station).FindAll(EntityManager.HasComponent<Edge>));
                Transform back = ObjectUtils.InverseTransform(at);
                quaternion turn = math.inverse(at.m_Rotation);
                float3 P(float3 p) => ObjectUtils.WorldToLocal(back, p);
                var homes = new Dictionary<Entity, Home>();
                foreach (Entity e in OwnRails(station))
                {
                    var h = new Home();
                    if (EntityManager.HasComponent<Edge>(e)) { Bezier4x3 c = EntityManager.GetComponentData<Curve>(e).m_Bezier; h.Curve = new Bezier4x3(P(c.a), P(c.b), P(c.c), P(c.d)); }
                    else if (EntityManager.HasComponent<Node>(e))
                    {
                        Node n = EntityManager.GetComponentData<Node>(e);
                        h.At = P(n.m_Position);
                        h.Turn = math.mul(turn, n.m_Rotation);
                        if (EntityManager.HasComponent<Game.Net.Elevation>(e)) h.Elevation = EntityManager.GetComponentData<Game.Net.Elevation>(e).m_Elevation;
                    }
                    else continue;
                    homes[e] = h;
                }
                m_Homes[station] = homes;
            }
        }

        /// <summary>These tracks and nodes have changed. Not those of stations that have just been moved: they were put where they belong, and noting that anew each time would add up small errors.</summary>
        internal void RailsChanged(NativeArray<Owner> owners)
        {
            for (int i = 0; i < owners.Length; i++) if (m_Stood.ContainsKey(owners[i].m_Owner) && (!m_Brought.TryGetValue(owners[i].m_Owner, out int at) || at != UnityEngine.Time.frameCount)) m_HomesOld.Add(owners[i].m_Owner);
        }

        /// <summary>
        /// Did somebody move this station, or has only the ground lifted it a little? The latter leaves the tracks where they are, unless it stands on other ground since a moment ago.
        /// </summary>
        private bool WasMoved(Entity station, Transform from, Transform to) => math.distance(from.m_Position.xz, to.m_Position.xz) > 1e-5f || !from.m_Rotation.Equals(to.m_Rotation)
            || OthersTool || m_Brought.TryGetValue(station, out int at) && UnityEngine.Time.frameCount - at < 300;

        /// <summary>The tool in hand is that of another mod.</summary>
        private bool OthersTool => m_ToolInHand?.activeTool != null && m_ToolInHand.activeTool.GetType().Assembly != typeof(ToolSystem).Assembly && m_ToolInHand.activeTool.GetType().Assembly != typeof(DisplaySystem).Assembly;

        /// <summary>
        /// Another mod has moved the station. Its tracks go to where they were as seen from it. That is worked out from what was noted before, not from where they are now: Move It does not see them
        /// (it works as one of the tools they are kept away from, see WatchOwn) and leaves them where they were, while another may have taken them along by itself already.
        /// </summary>
        private void BringTracks(Entity station, Transform from, Transform to)
        {
            // the ground settling under it does not count as one more move, or that would never come to an end
            if (math.distance(from.m_Position.xz, to.m_Position.xz) > 1e-5f || !from.m_Rotation.Equals(to.m_Rotation) || OthersTool || !m_Brought.ContainsKey(station)) m_Brought[station] = UnityEngine.Time.frameCount;
            m_Homes.TryGetValue(station, out Dictionary<Entity, Home> homes);
            if (m_OwnFailed) homes = null;      // it is not kept up to date any more
            Transform back = ObjectUtils.InverseTransform(from);
            float3 P(float3 p) => ObjectUtils.LocalToWorld(to, p);
            float3 Q(float3 p) => ObjectUtils.WorldToLocal(back, p);
            var changed = new HashSet<Entity>();
            foreach (Entity e in OwnRails(station))
            {
                if (homes == null || !homes.TryGetValue(e, out Home h))
                {
                    // it became a part of the station in this very frame
                    h = new Home();
                    if (EntityManager.HasComponent<Edge>(e)) { Bezier4x3 b = EntityManager.GetComponentData<Curve>(e).m_Bezier; h.Curve = new Bezier4x3(Q(b.a), Q(b.b), Q(b.c), Q(b.d)); }
                    else if (EntityManager.HasComponent<Node>(e))
                    {
                        Node b = EntityManager.GetComponentData<Node>(e);
                        h.At = Q(b.m_Position); h.Turn = math.mul(math.inverse(from.m_Rotation), b.m_Rotation);
                        if (EntityManager.HasComponent<Game.Net.Elevation>(e)) h.Elevation = EntityManager.GetComponentData<Game.Net.Elevation>(e).m_Elevation;
                    }
                }
                if (EntityManager.HasComponent<Edge>(e))
                {
                    Curve c = EntityManager.GetComponentData<Curve>(e);
                    var want = new Bezier4x3(P(h.Curve.a), P(h.Curve.b), P(h.Curve.c), P(h.Curve.d));
                    if (math.distance(c.m_Bezier.a, want.a) + math.distance(c.m_Bezier.b, want.b) + math.distance(c.m_Bezier.c, want.c) + math.distance(c.m_Bezier.d, want.d) < 0.0005f) continue;
                    c.m_Bezier = want;
                    c.m_Length = MathUtils.Length(want);
                    EntityManager.SetComponentData(e, c);
                    Edge ends = EntityManager.GetComponentData<Edge>(e);
                    changed.Add(e); changed.Add(ends.m_Start); changed.Add(ends.m_End);
                }
                else
                {
                    Node n = EntityManager.GetComponentData<Node>(e);
                    n.m_Position = P(h.At);
                    n.m_Rotation = math.normalize(math.mul(to.m_Rotation, h.Turn));
                    EntityManager.SetComponentData(e, n);
                    if (EntityManager.HasComponent<Game.Net.Elevation>(e)) EntityManager.SetComponentData(e, new Game.Net.Elevation(h.Elevation));
                    changed.Add(e);
                }
            }
            foreach (Entity e in changed) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
        }

        /// <summary>
        /// A station was picked up and its tracks with it. The nodes at its ends, which belong to the tracks outside as well, and the ends of these follow in the same frame: the tracks outside are
        /// stretched, as if the node had been moved by itself.
        /// </summary>
        private void PullEnds(Entity station)
        {
            var seen = new HashSet<Entity>();
            foreach (Entity track in OwnRails(station))
            {
                if (!EntityManager.HasComponent<Edge>(track)) continue;
                Edge ends = EntityManager.GetComponentData<Edge>(track);
                Bezier4x3 c = EntityManager.GetComponentData<Curve>(track).m_Bezier;
                foreach (bool start in new[] { true, false })
                {
                    Entity node = start ? ends.m_Start : ends.m_End;
                    if (!IsRail(node) || BelongsTo(node, station)) continue;
                    Node n = EntityManager.GetComponentData<Node>(node);
                    float3 to = start ? c.a : c.d;
                    bool held = HeldByOther(node, station, to);
                    if (held && m_Joint.TryGetValue(node, out float3 joint)) { held = false; to = joint; }
                    if (held || math.distance(to, start ? c.a : c.d) > 0.02f)
                    {
                        Curve own = EntityManager.GetComponentData<Curve>(track);
                        Bezier4x3 back = start ? own.m_Bezier : MathUtils.Invert(own.m_Bezier);
                        float3 end = held ? n.m_Position : to, off = end - back.a;
                        if (held && math.length(off) < 0.02f) continue;
                        back.a = end; back.b += off * (2f / 3f); back.c += off / 3f;
                        own.m_Bezier = start ? back : MathUtils.Invert(back);
                        own.m_Length = MathUtils.Length(own.m_Bezier);
                        EntityManager.SetComponentData(track, own);
                        foreach (Entity e in new[] { track, node, ends.m_Start, ends.m_End }) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
                        if (held) continue;
                    }
                    if (!seen.Add(node)) continue;
                    if (math.distance(n.m_Position, to) < 0.02f) continue;
                    n.m_Position = to;
                    n.m_Rotation = NetUtils.GetNodeRotation(start ? MathUtils.StartTangent(c) : MathUtils.EndTangent(c));
                    EntityManager.SetComponentData(node, n);
                    var changed = new List<Entity> { node };
                    using (NativeArray<ConnectedEdge> edges = EntityManager.GetBuffer<ConnectedEdge>(node, true).ToNativeArray(Allocator.Temp))
                        foreach (ConnectedEdge other in edges)
                        {
                            Entity e = other.m_Edge;
                            if (!EntityManager.HasComponent<Edge>(e) || BelongsTo(e, station) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Temp>(e)) continue;
                            Edge its = EntityManager.GetComponentData<Edge>(e);
                            if (its.m_Start != node && its.m_End != node) continue;
                            Curve curve = EntityManager.GetComponentData<Curve>(e);
                            bool first = its.m_Start == node;
                            Bezier4x3 b = first ? curve.m_Bezier : MathUtils.Invert(curve.m_Bezier);
                            float3 by = to - b.a;
                            b.a = to; b.b += by * (2f / 3f); b.c += by / 3f;
                            curve.m_Bezier = first ? b : MathUtils.Invert(b);
                            curve.m_Length = MathUtils.Length(curve.m_Bezier);
                            EntityManager.SetComponentData(e, curve);
                            changed.Add(e); changed.Add(its.m_Start); changed.Add(its.m_End);
                        }
                    foreach (Entity e in changed) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
                }
            }
        }
    }
}
