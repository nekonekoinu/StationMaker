using System.Collections.Generic;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// Lets trains turn round at a station. The game makes the tracks of its own stations usable in both directions (its
    /// track has another piece for "a train stops here"), and where such a track meets a one-way one it leaves room for
    /// rails from each track to the other. Its stops ask for that when they are placed together with tracks of their own;
    /// ours stand at a track that was there before, so the same mark is put on the track here.
    /// </summary>
    public sealed class BothWays
    {
        private const CompositionFlags.Side Mark = CompositionFlags.Side.PrimaryStop;   // players cannot set this one on tracks
        private const CompositionFlags.Side All = Mark | LowParapet.Ours | LowParapet.NoRailing;    // nor the others, see LowParapet

        private readonly EntityManager m_Entities;
        private readonly Site m_Site;
        private readonly EntityQuery m_Marked;
        private readonly HashSet<Entity> m_Renewed = new HashSet<Entity>();    // each track once is enough

        public BothWays(World world, EntityQuery marked)
        {
            m_Entities = world.EntityManager;
            m_Site = new Site(world);
            m_Marked = marked;
        }

        /// <summary>Tracks a player laid that carry anything a player or this mod has added.</summary>
        public static EntityQueryDesc[] Marked => DisplaySystem.WithOwned(new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Upgraded>(), ComponentType.ReadOnly<PrefabRef>() },
            None = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
        });

        /// <summary>Marks the tracks under these stations and takes the mark off tracks whose station is gone. "tracks": all along the platforms, also those without
        /// a stop. "wide": the nets with more than two tracks among them. A station over the tracks of another one comes right before that.</summary>
        public void Update(IEnumerable<StationShape> stations, Dictionary<Entity, TrackEnd> tracks, Dictionary<Entity, WideTrack> wide, out int added, out int removed)
        {
            added = removed = 0;
            var wanted = new Dictionary<Entity, (CompositionFlags.Side Left, CompositionFlags.Side Right)>();
            StationShape over = null;
            foreach (StationShape s in stations)
            {
                bool through = !s.Ends && ((over?.Cross?.Lower == s ? over : s).Dress?.Through ?? false);
                over = s;
                void Know(Entity e, bool stops)
                {
                    var end = new TrackEnd { Stops = stops, Turning = stops && !through, Free = m_Site.Free(s, e) };
                    tracks[e] = tracks.TryGetValue(e, out TrackEnd had) ? TrackEnd.Both(had, end) : end;
                }
                foreach (Entity e in m_Site.TracksUnder(s, true)) Know(e, false);
                foreach (Entity e in m_Site.TracksUnder(s))
                {
                    Know(e, true);
                    wide.TryGetValue(e, out WideTrack before);
                    if (m_Site.Serve(s, e, before) is WideTrack w) wide[e] = w;
                    wanted.TryGetValue(e, out var marks);
                    marks.Left |= Mark;
                    marks.Right |= Mark;
                    if (s.Cut != null)
                    {
                        marks.Left |= LowParapet.NoRailing;
                        marks.Right |= LowParapet.NoRailing;
                    }
                    if (s.AnyElevated)
                    {
                        m_Site.PlatformsAt(s, e, out bool l, out bool r);
                        marks.Left |= LowParapet.Ours | (l ? LowParapet.NoRailing : 0);
                        marks.Right |= LowParapet.Ours | (r ? LowParapet.NoRailing : 0);
                    }
                    wanted[e] = marks;
                }
                // in a cutting no track keeps the game's walls, whether trains stop at it or not
                if (s.Cut != null)
                    foreach (Entity e in m_Site.TracksUnder(s, true))
                    {
                        wanted.TryGetValue(e, out var marks);
                        marks.Left |= LowParapet.NoRailing;
                        marks.Right |= LowParapet.NoRailing;
                        wanted[e] = marks;
                    }
            }
            int more = GoOn(tracks, wide, wanted);
            if (more != m_More) Mod.Log.Info($"{m_More = more} short pieces of track behind island platforms are usable both ways too; trains change over behind them");
            var left = new List<Entity>();
            using (NativeArray<Entity> marked = m_Marked.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in marked) if (!wanted.ContainsKey(e) && Has(e) && m_Site.IsTrainTrack(e)) left.Add(e);
            }
            foreach (KeyValuePair<Entity, (CompositionFlags.Side Left, CompositionFlags.Side Right)> w in wanted)
            {
                Entity e = w.Key;
                Upgraded u = m_Entities.HasComponent<Upgraded>(e) ? m_Entities.GetComponentData<Upgraded>(e) : default;
                if ((u.m_Flags.m_Left & All) == w.Value.Left && (u.m_Flags.m_Right & All) == w.Value.Right) continue;
                u.m_Flags.m_Left = (u.m_Flags.m_Left & ~All) | w.Value.Left;
                u.m_Flags.m_Right = (u.m_Flags.m_Right & ~All) | w.Value.Right;
                if (m_Entities.HasComponent<Upgraded>(e)) m_Entities.SetComponentData(e, u); else m_Entities.AddComponentData(e, u);
                Refresh(e);
                added++;
            }
            Again = left.Exists(m_Unclear.Contains);
            foreach (Entity e in left)
            {
                Upgraded u = m_Entities.GetComponentData<Upgraded>(e);
                u.m_Flags.m_Left &= ~All;
                u.m_Flags.m_Right &= ~All;
                if (u.m_Flags == default) m_Entities.RemoveComponent<Upgraded>(e); else m_Entities.SetComponentData(e, u);
                Refresh(e);
                removed++;
            }
        }

        private int m_More;
        private readonly HashSet<Entity> m_Unclear = new HashSet<Entity>();

        /// <summary>Behind a platform lay only tracks that carried the mark of a station that is gone by now, which hides the ways of their trains. It is off now: to be looked at once more.</summary>
        public bool Again { get; private set; }

        /// <summary>
        /// The game puts a node on elevated tracks every 60 to 80 m, and others lie where players stopped laying. Where one comes soon behind the end of an island platform, there is no room for rails to its other
        /// side. The short piece up to that node counts as a track of the station then, and trains change over at its other end. Returns how many there are.
        /// </summary>
        private int GoOn(Dictionary<Entity, TrackEnd> tracks, Dictionary<Entity, WideTrack> wide, Dictionary<Entity, (CompositionFlags.Side Left, CompositionFlags.Side Right)> wanted)
        {
            const int most = 3;
            var rails = m_Entities.World.GetOrCreateSystemManaged<RailLaneSystem>();
            var joints = m_Entities.World.GetOrCreateSystemManaged<JointShapeSystem>();
            int n = 0; m_Unclear.Clear();
            foreach (Entity under in new List<Entity>(wide.Keys))
                foreach (bool atStart in new[] { true, false })
                {
                    TrackEnd its = tracks[under];
                    float free = atStart ? its.Free.x : its.Free.y;
                    if (!its.Stops || !its.Turning || float.IsNaN(free) || Site.IsBent(free)) continue;
                    // the pieces of the same net behind it that are laid out as it is, one by one; "First": it begins with its start
                    var pieces = new List<(Entity Edge, bool First, float Length)>();
                    Entity at = under, node = Ends(under)[atStart ? 0 : 1];
                    while (pieces.Count <= most && !joints.IsSwitch(node) && Next(at, node) is Entity next && next != Entity.Null && !tracks.ContainsKey(next))
                    {
                        Entity[] ends = Ends(next);
                        if (!rails.Alike(under, atStart, next, ends[0] == node)) break;
                        pieces.Add((next, ends[0] == node, m_Entities.GetComponentData<Curve>(next).m_Length));
                        at = next; node = ends[ends[0] == node ? 1 : 0];
                    }
                    // those that count already can be used both ways: what they were like, the first one behind them tells
                    int plain = pieces.FindIndex(p => !IsMarked(m_Entities, p.Edge));
                    if (plain < 0) { foreach (var p in pieces) m_Unclear.Add(p.Edge); continue; }
                    float aside = rails.PastPlatform(wide[under], under, atStart, pieces[plain].Edge, pieces[plain].First);
                    if (aside <= 0f) continue;
                    int further = WideTrack.Further(free, pieces.ConvertAll(p => p.Length), aside);
                    for (int i = 0; i < further; i++)
                    {
                        (Entity e, bool first, float length) = pieces[i];
                        tracks[e] = new TrackEnd { Stops = true, Turning = true, Free = first ? new float2(0f, length) : new float2(length, 0f) };
                        wide[e] = wide[under].For(first == atStart);
                        wanted[e] = (Mark | LowParapet.Ours, Mark | LowParapet.Ours);
                        n++;
                    }
                }
            return n;
        }

        /// <summary>The one piece of the same net that goes on behind a node, as the player laid it; none where anything else is joined to that.</summary>
        private Entity Next(Entity track, Entity node)
        {
            List<Entity> there = Joined(node);
            Entity next = there.Count == 2 && there.Contains(track) ? there[there[0] == track ? 1 : 0] : Entity.Null;
            if (next == Entity.Null || next == track || System.Array.IndexOf(Ends(next), node) < 0 || Ends(next)[0] == Ends(next)[1] || DisplaySystem.OfOther(m_Entities, next) || !m_Entities.HasComponent<Curve>(next) || !m_Entities.HasComponent<PrefabRef>(next)) return Entity.Null;
            return m_Entities.GetComponentData<PrefabRef>(next).m_Prefab == m_Entities.GetComponentData<PrefabRef>(track).m_Prefab ? next : Entity.Null;
        }

        /// <summary>Tracks marked by an older version still have their footpaths and twisted links; the game makes their lanes anew, and RailLaneSystem sorts them out.</summary>
        public int Renew(IEnumerable<Entity> tracks)
        {
            int n = 0;
            foreach (Entity e in tracks)
            {
                if (!m_Entities.HasBuffer<Game.Net.SubLane>(e) || m_Entities.HasComponent<Updated>(e)) continue;
                bool old = false;
                DynamicBuffer<Game.Net.SubLane> l = m_Entities.GetBuffer<Game.Net.SubLane>(e, true);
                for (int i = 0; i < l.Length && !old; i++) old = m_Entities.HasComponent<Game.Net.PedestrianLane>(l[i].m_SubLane);
                if (!old || !m_Renewed.Add(e)) continue;
                Refresh(e);
                n++;
            }
            return n;
        }

        public void Forget() => m_Renewed.Clear();

        public static bool IsMarked(EntityManager entities, Entity e)
        {
            if (!entities.HasComponent<Upgraded>(e)) return false;
            CompositionFlags f = entities.GetComponentData<Upgraded>(e).m_Flags;
            if ((f.m_Left & f.m_Right & Mark) == 0 || !entities.HasComponent<PrefabRef>(e)) return false;
            // a road that another mod has given the same sign is none of ours
            Entity prefab = entities.GetComponentData<PrefabRef>(e).m_Prefab;
            return entities.HasComponent<NetData>(prefab) && (entities.GetComponentData<NetData>(prefab).m_RequiredLayers & Rail.Any) != 0;
        }

        /// <summary>Carries any mark of ours.</summary>
        private bool Has(Entity e)
        {
            if (IsMarked(m_Entities, e)) return true;
            CompositionFlags f = m_Entities.HasComponent<Upgraded>(e) ? m_Entities.GetComponentData<Upgraded>(e).m_Flags : default;
            return (f.m_Left & f.m_Right & LowParapet.NoRailing) != 0;
        }

        /// <summary>The track, what it is joined to, and the far ends of that: a node keeps links to lanes that no longer exist when only its track is made anew.</summary>
        public void RefreshOne(IEnumerable<StationShape> stations)
        {
            foreach (StationShape s in stations) foreach (Entity e in m_Site.TracksUnder(s)) { Refresh(e); return; }
        }

        public void Refresh(Entity track)
        {
            var all = new HashSet<Entity> { track };
            foreach (Entity node in Ends(track))
            {
                all.Add(node);
                foreach (Entity next in Joined(node))
                {
                    all.Add(next);
                    foreach (Entity far in Ends(next)) all.Add(far);
                }
            }
            foreach (Entity e in all) if (!m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
        }

        /// <summary>The same for a node and all that is joined to it.</summary>
        public void RefreshNode(Entity node)
        {
            var all = new HashSet<Entity> { node };
            foreach (Entity next in Joined(node)) { all.Add(next); foreach (Entity far in Ends(next)) all.Add(far); }
            foreach (Entity e in all) if (!m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
        }

        private Entity[] Ends(Entity track)
        {
            Edge e = m_Entities.GetComponentData<Edge>(track);
            return new[] { e.m_Start, e.m_End };
        }

        private List<Entity> Joined(Entity node)
        {
            var r = new List<Entity>();
            if (!m_Entities.HasBuffer<ConnectedEdge>(node)) return r;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++)
            {
                Entity e = edges[i].m_Edge;
                if (m_Entities.HasComponent<Edge>(e) && !m_Entities.HasComponent<Deleted>(e) && !m_Entities.HasComponent<Temp>(e)) r.Add(e);
            }
            return r;
        }

        /// <summary>For the log: can trains use each track both ways, and can they change over at the ends?</summary>
        public string Describe(StationShape s, System.Func<Entity, string> more)
        {
            List<Entity> tracks = m_Site.TracksUnder(s);
            string text = "";
            var ends = new HashSet<Entity>();
            foreach (Entity t in tracks)
            {
                Count(t, out int lanes, out int both);
                text += $"\n  track {t.Index}: {lanes} lanes, {both} usable both ways{more(t)}";
                foreach (Entity n in Ends(t))
                {
                    bool outer = false;
                    foreach (Entity e in Joined(n)) if (!tracks.Contains(e)) outer = true;
                    if (outer) ends.Add(n);
                }
            }
            foreach (Entity n in ends)
            {
                Count(n, out int links, out _);
                var rails = m_Entities.World.GetOrCreateSystemManaged<RailLaneSystem>();
                int across = rails.Changing(n);
                string here = across > 0 ? "trains can change over" : Joined(n).TrueForAll(rails.AtStation) ? "the tracks go on both ways to the next node" : "trains can only go straight on";
                text += $"\n  end {n.Index} at {m_Entities.GetComponentData<Node>(n).m_Position}: {links} links between tracks, {across} of them to another one ({here})";
            }
            return text;
        }

        private void Count(Entity net, out int lanes, out int both)
        {
            lanes = both = 0;
            if (!m_Entities.HasBuffer<Game.Net.SubLane>(net)) return;
            DynamicBuffer<Game.Net.SubLane> l = m_Entities.GetBuffer<Game.Net.SubLane>(net, true);
            for (int i = 0; i < l.Length; i++)
            {
                if (!m_Entities.HasComponent<Game.Net.TrackLane>(l[i].m_SubLane)) continue;
                lanes++;
                if ((m_Entities.GetComponentData<Game.Net.TrackLane>(l[i].m_SubLane).m_Flags & TrackLaneFlags.Twoway) != 0) both++;
            }
        }
    }

    /// <summary>Notices, at the end of the frame's changes, that tracks were laid or removed or a station was: what is under the stations may be another track now.</summary>
    public partial class ChangeSystem : GameSystemBase
    {
        private DisplaySystem m_Display;
        private EntityQuery m_Gone;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            var changed = new[] { ComponentType.ReadOnly<Created>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Applied>() };
            var watched = new List<EntityQueryDesc>(DisplaySystem.WithOwned(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<Edge>() }, Any = changed, None = new[] { ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Owner>() } }))
            {
                new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<Game.Buildings.TransportStation>() }, Any = changed, None = new[] { ComponentType.ReadOnly<Temp>() } },
            };
            RequireForUpdate(GetEntityQuery(watched.ToArray()));
            m_Gone = GetEntityQuery(ComponentType.ReadOnly<Game.Buildings.TransportStation>(), ComponentType.ReadOnly<Deleted>(), ComponentType.Exclude<Temp>());
        }

        protected override void OnUpdate()
        {
            m_Display.TracksChanged();
            if (!m_Gone.IsEmptyIgnoreFilter) m_Display.StationGone();
            // SupplySystem no longer runs after the last station is bulldozed.
            m_Display.NetsChanged();
        }
    }
}
