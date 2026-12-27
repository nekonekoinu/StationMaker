using System.Collections.Generic;
using System.Linq;
using Game.Common;
using Game.Net;
using Game.Pathfind;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using CarLane = Game.Net.CarLane;
using ConnectionLane = Game.Net.ConnectionLane;
using Edge = Game.Net.Edge;
using SubLane = Game.Net.SubLane;
using SubNet = Game.Net.SubNet;

namespace StationDisplayProto
{
    /// <summary>
    /// The lanes for buses and taxis beside a station. The game joins them to a street by itself, also when the street comes later, but then it
    /// may make only some of the pieces anew: the ends touch the street and yet no lane leads from one piece to the next. The game shows that
    /// as "no car access" in the middle of every piece. So this looks as the game does (ConnectionWarningSystem) whether one can drive from the
    /// street through every piece and back to the street, and where not, has the lanes, the street and its nodes made anew together.
    /// </summary>
    public sealed class Drives
    {
        private const int Most = 3, MostEver = 9;       // times one place is made anew: for the same streets, and in a session

        private sealed class Place { public int Times, Ever; public string Streets = "", Said = ""; }

        private readonly EntityManager m_Entities;
        private readonly PrefabSystem m_Prefabs;
        private readonly Dictionary<Entity, Place> m_Places = new Dictionary<Entity, Place>();

        public Drives(World world)
        {
            m_Entities = world.EntityManager;
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
        }

        public void Forget() => m_Places.Clear();

        private struct Piece { public PathNode Start, Middle, End; public bool Both; public Entity Owner; }

        /// <summary>Looks at the lanes of one building; true when they were made anew and should be looked at again.</summary>
        public bool Update(Entity building, string name, ForecourtRoads roads)
        {
            if (Working.Drive == null || !m_Entities.HasBuffer<SubNet>(building)) return false;
            Entity kind = m_Prefabs.GetEntity(Working.Drive), beside = Working.DriveBay != null ? m_Prefabs.GetEntity(Working.DriveBay) : Entity.Null;
            var bays = new HashSet<Entity>();
            var own = new HashSet<Entity>();
            var ends = new Dictionary<Entity, int>();       // node: how many pieces begin or end there
            var driveAt = new Dictionary<Entity, Entity>();
            foreach (Entity e in Nets(building))
            {
                if (!m_Entities.HasComponent<Edge>(e)) continue;
                Entity made = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
                if (made != kind && (made != beside || beside == Entity.Null)) continue;
                own.Add(e);
                if (made == beside) bays.Add(e);
                Edge edge = m_Entities.GetComponentData<Edge>(e);
                foreach (Entity n in new[] { edge.m_Start, edge.m_End }) { ends.TryGetValue(n, out int k); ends[n] = k + 1; driveAt[n] = e; }
            }
            if (own.Count == 0) return false;

            var mouths = roads.Mouths(building);
            var streets = new HashSet<Entity>();
            var open = new List<Entity>();
            foreach (KeyValuePair<Entity, int> n in ends)
            {
                if (n.Value != 1) continue;
                List<Entity> there = Joined(n.Key).Where(e => !own.Contains(e)).ToList();
                if (mouths != null) roads.Meet(building, n.Key, driveAt[n.Key], mouths, there);
                if (there.Count == 0) open.Add(n.Key); else streets.UnionWith(there);
            }
            if (!m_Places.TryGetValue(building, out Place place)) m_Places[building] = place = new Place();
            string which = string.Join(",", streets.Select(e => e.Index).OrderBy(i => i)) + "/" + open.Count;
            if (which != place.Streets) { place.Streets = which; place.Times = 0; }
            if (open.Count > 0)
            {
                Say(place, $"{name}: {open.Count} ends of the lanes for buses and taxis do not touch a street yet ({string.Join(", ", open.Select(At))})");
                return false;
            }

            var pieces = new List<Piece>();
            foreach (Entity e in own.Concat(ends.Keys)) pieces.AddRange(Lanes(e, true));
            List<Entity> cut = Cut(pieces, own, bays, Outside(streets, own, ends.Keys), out int into, out int away);
            if (cut.Count == 0)
            {
                if (place.Times > 0 || place.Said != "") Say(place, $"{name}: one can drive from the street past the bus stop and back again{(place.Times > 0 ? $", after the lanes were made anew {place.Times} times" : "")}");
                return false;
            }
            string how = $"{cut.Count} of {own.Count} pieces are cut off (no way in {into}, no way out {away})";
            if (place.Times >= Most || place.Ever >= MostEver)
            {
                Say(place, $"{name}: the lanes for buses and taxis: {how}, and making them anew does not help:{Describe(own, ends, pieces)}");
                return false;
            }
            place.Times++;
            place.Ever++;
            Say(place, $"{name}: the lanes for buses and taxis: {how}; made anew together with the street ({place.Times}):{(place.Times == 1 ? Describe(own, ends, pieces) : "")}");
            var all = new HashSet<Entity>(own);
            all.UnionWith(ends.Keys);
            foreach (Entity street in streets)
            {
                all.Add(street);
                foreach (Entity node in Ends(street))
                {
                    all.Add(node);
                    foreach (Entity next in Joined(node)) { all.Add(next); all.UnionWith(Ends(next)); }
                }
            }
            foreach (Entity e in all) if (Real(e) && !m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
            return true;
        }

        private static void Say(Place place, string text)
        {
            if (place.Said == text) return;
            place.Said = text;
            Mod.Log.Info(text);
        }

        /// <summary>The pieces one cannot reach from the street, or cannot leave to it.</summary>
        private static List<Entity> Cut(List<Piece> pieces, HashSet<Entity> own, HashSet<Entity> bays, HashSet<PathNode> outside, out int into, out int away)
        {
            var at = new Dictionary<PathNode, List<int>>();
            void Note(PathNode n, int i) { if (!at.TryGetValue(n, out List<int> l)) at[n] = l = new List<int>(); l.Add(i); }
            for (int i = 0; i < pieces.Count; i++) { Note(pieces[i].Start, i); Note(pieces[i].Middle, i); Note(pieces[i].End, i); }
            HashSet<int> Follow(bool back)
            {
                var seen = new HashSet<int>();
                var done = new HashSet<PathNode>();
                var next = new Stack<PathNode>();
                foreach (Piece p in pieces) { if ((p.Both || !back) && outside.Contains(p.Start)) next.Push(p.Start); if ((p.Both || back) && outside.Contains(p.End)) next.Push(p.End); }
                while (next.Count > 0)
                {
                    PathNode n = next.Pop();
                    if (!done.Add(n) || !at.TryGetValue(n, out List<int> here)) continue;
                    foreach (int i in here)
                    {
                        Piece p = pieces[i];
                        PathNode first = back ? p.End : p.Start, last = back ? p.Start : p.End;
                        if (n.Equals(first) || n.Equals(p.Middle)) { seen.Add(i); next.Push(p.Middle); next.Push(last); if (p.Both) next.Push(first); }
                        else if (p.Both) { seen.Add(i); next.Push(p.Middle); next.Push(first); }
                    }
                }
                return seen;
            }
            HashSet<int> can = Follow(false), leave = Follow(true);
            var cut = new List<Entity>();
            into = away = 0;
            foreach (Entity e in own)
            {
                bool any = false, i0 = false, a0 = false, through = false;
                for (int i = 0; i < pieces.Count; i++) if (pieces[i].Owner == e) { any = true; i0 |= !can.Contains(i); a0 |= !leave.Contains(i); through |= can.Contains(i) && leave.Contains(i); }
                if (bays.Contains(e) && through) i0 = a0 = false;      // the lane along the kerb begins and ends there: one changes to it from the other
                if (!any) i0 = a0 = true;
                if (i0) into++;
                if (a0) away++;
                if (i0 || a0) cut.Add(e);
            }
            return cut;
        }

        /// <summary>Everything of the streets a lane may begin or end at.</summary>
        private HashSet<PathNode> Outside(HashSet<Entity> streets, HashSet<Entity> own, ICollection<Entity> nodes)
        {
            var nets = new HashSet<Entity>();
            void Add(Entity e) { if (Real(e) && !own.Contains(e) && !nodes.Contains(e)) nets.Add(e); }
            foreach (Entity street in streets)
            {
                Add(street);
                foreach (Entity node in Ends(street)) { Add(node); foreach (Entity e in Joined(node)) Add(e); }
                if (!m_Entities.HasBuffer<ConnectedNode>(street)) continue;
                using NativeArray<ConnectedNode> between = m_Entities.GetBuffer<ConnectedNode>(street, true).ToNativeArray(Allocator.Temp);
                foreach (ConnectedNode c in between) Add(c.m_Node);
            }
            var r = new HashSet<PathNode>();
            foreach (Entity e in nets) foreach (Piece p in Lanes(e, false)) { r.Add(p.Start); r.Add(p.Middle); r.Add(p.End); }
            return r;
        }

        private List<Piece> Lanes(Entity net, bool cars)
        {
            var r = new List<Piece>();
            if (!Real(net) || !m_Entities.HasBuffer<SubLane>(net)) return r;
            DynamicBuffer<SubLane> lanes = m_Entities.GetBuffer<SubLane>(net, true);
            for (int i = 0; i < lanes.Length; i++)
            {
                Entity l = lanes[i].m_SubLane;
                if (!m_Entities.Exists(l) || !m_Entities.HasComponent<Lane>(l)) continue;
                bool car = m_Entities.HasComponent<CarLane>(l), join = m_Entities.HasComponent<ConnectionLane>(l) && (m_Entities.GetComponentData<ConnectionLane>(l).m_Flags & ConnectionLaneFlags.Road) != 0;
                if (cars && (!car && !join || m_Entities.HasComponent<SlaveLane>(l))) continue;
                Lane lane = m_Entities.GetComponentData<Lane>(l);
                r.Add(new Piece
                {
                    Start = lane.m_StartNode.StripCurvePos(),
                    Middle = lane.m_MiddleNode.StripCurvePos(),
                    End = lane.m_EndNode.StripCurvePos(),
                    Both = join || car && (m_Entities.GetComponentData<CarLane>(l).m_Flags & Game.Net.CarLaneFlags.Twoway) != 0,
                    Owner = net,
                });
            }
            return r;
        }

        // ------------------------------------------------------------ for the log

        private string At(Entity node) => m_Entities.HasComponent<Node>(node) ? $"({m_Entities.GetComponentData<Node>(node).m_Position.x:0.0}, {m_Entities.GetComponentData<Node>(node).m_Position.z:0.0})" : "?";

        private string Describe(HashSet<Entity> own, Dictionary<Entity, int> ends, List<Piece> pieces)
        {
            string N(PathNode n) => $"{n.GetOwnerIndex()}:{n.GetLaneIndex()}";
            string text = "";
            foreach (Entity e in own)
            {
                Edge edge = m_Entities.GetComponentData<Edge>(e);
                text += $"\n  piece {e.Index} from {edge.m_Start.Index} to {edge.m_End.Index}, lanes {string.Join(" ", pieces.Where(p => p.Owner == e).Select(p => N(p.Start) + ">" + N(p.End)))}";
            }
            foreach (KeyValuePair<Entity, int> n in ends)
            {
                text += $"\n  node {n.Key.Index} at {At(n.Key)}, lanes {string.Join(" ", pieces.Where(p => p.Owner == n.Key).Select(p => N(p.Start) + (p.Both ? "=" : ">") + N(p.End)))}";
                if (n.Value != 1) continue;
                foreach (Entity street in Joined(n.Key))
                {
                    if (own.Contains(street) || !m_Entities.HasComponent<Curve>(street)) continue;
                    float along = -1f;
                    if (m_Entities.HasBuffer<ConnectedNode>(street))
                    {
                        DynamicBuffer<ConnectedNode> between = m_Entities.GetBuffer<ConnectedNode>(street, true);
                        for (int i = 0; i < between.Length; i++) if (between[i].m_Node == n.Key) along = between[i].m_CurvePosition;
                    }
                    Entity prefab = m_Entities.GetComponentData<PrefabRef>(street).m_Prefab;
                    float width = m_Entities.HasComponent<NetGeometryData>(prefab) ? m_Entities.GetComponentData<NetGeometryData>(prefab).m_DefaultWidth : 0f;
                    text += $"\n    on street {street.Index} ({(m_Prefabs.TryGetPrefab(prefab, out PrefabBase p) ? p.name : "?")}, {width:0.0} m wide, {m_Entities.GetComponentData<Curve>(street).m_Length:0.0} m long) at {along:0.000}";
                    foreach (Entity node in Ends(street)) text += $", {math.distance(m_Entities.GetComponentData<Node>(node).m_Position.xz, m_Entities.GetComponentData<Node>(n.Key).m_Position.xz):0.0} m from its node {node.Index} with {Joined(node).Count} streets";
                    var touching = Lanes(street, true).Concat(Ends(street).SelectMany(x => Lanes(x, true))).Where(l => l.Start.GetOwnerIndex() == n.Key.Index || l.End.GetOwnerIndex() == n.Key.Index || own.Any(o => l.Start.GetOwnerIndex() == o.Index || l.End.GetOwnerIndex() == o.Index));
                    text += $"; lanes there: {string.Join(" ", touching.Select(l => N(l.Start) + (l.Both ? "=" : ">") + N(l.End)))}";
                }
            }
            return text;
        }

        // ------------------------------------------------------------ the game's lists

        private bool Real(Entity e) => m_Entities.Exists(e) && m_Entities.HasComponent<PrefabRef>(e) && !m_Entities.HasComponent<Temp>(e) && !m_Entities.HasComponent<Deleted>(e);

        private List<Entity> Nets(Entity building)
        {
            var r = new List<Entity>();
            DynamicBuffer<SubNet> nets = m_Entities.GetBuffer<SubNet>(building, true);
            for (int i = 0; i < nets.Length; i++) if (Real(nets[i].m_SubNet)) r.Add(nets[i].m_SubNet);
            return r;
        }

        private Entity[] Ends(Entity edge)
        {
            Edge e = m_Entities.GetComponentData<Edge>(edge);
            return new[] { e.m_Start, e.m_End };
        }

        private List<Entity> Joined(Entity node)
        {
            var r = new List<Entity>();
            if (!m_Entities.Exists(node) || !m_Entities.HasBuffer<ConnectedEdge>(node)) return r;
            DynamicBuffer<ConnectedEdge> edges = m_Entities.GetBuffer<ConnectedEdge>(node, true);
            for (int i = 0; i < edges.Length; i++) if (Real(edges[i].m_Edge) && m_Entities.HasComponent<Edge>(edges[i].m_Edge)) r.Add(edges[i].m_Edge);
            return r;
        }
    }
}
