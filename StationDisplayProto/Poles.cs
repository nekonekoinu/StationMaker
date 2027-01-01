using System.Collections.Generic;
using Colossal.Collections;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>
    /// Hides the game's masts for overhead wires where a station stands: they would come up through the platforms and the
    /// canopies. The wires are not part of the masts and stay; the station has beams of its own to carry them. The game
    /// hides things that something else has taken the place of (a tree under a building) with the mark used here, and it
    /// takes the mark off whenever it looks at the mast again, so this runs right after that.
    /// </summary>
    public partial class PoleSystem : GameSystemBase
    {
        private const float Reach = 3.6f;   // masts stand 2.7 to 2.9 m from the track next to them

        private readonly struct Place
        {
            public readonly Survey Line; public readonly Layout Plan; public readonly bool Elevated; public readonly float Reach, Hall, Over; public readonly float[] Halls;
            /* between the walls of a cutting there is no ground for trees */ public readonly bool Deep; public readonly float Left, Right, HallLeft, HallRight, HallEnd; public readonly float[] All;
            /* platforms under another station: its viaduct's pillars and trees must not stand on them, nor in the way to them */ public readonly bool Below; /* before the way in at an end of the first hall */ public readonly int Toward; public readonly Cross.Way Way; /* the floor between it and the lower tracks */ public readonly Cross.Room Room; /* the lower tracks when they are elevated, too */ public readonly Survey Low; /* the building round both tracks */ public readonly Cross Round; public readonly (float X0, float X1, float Z0, float Z1)? Span; /* over a road, what stands on its pavements */ public readonly StationShape Road;
            private static bool Doors(StationShape s, int side) => s.Sections.Exists(o => o.Spec.FrontDoor(side));       // nothing in the way there
            /// <summary>The floor beyond the end of elevated tracks: the end of the platforms there, which way is on, half its width.</summary>
            public readonly (V3 At, V3 Way, float Half)? High;
            private static (V3, V3, float)? HighEnd(StationShape s)
            {
                StationShape.Section o = s.HighEnd ? s.Sections.Find(q => q.Spec.HighEnd) : null;
                if (o == null) return null;
                V3 At(float u) => StationShape.ToMap(o.Line, ModernStation.HighEndPlace(o.Spec, u, 0f, 0f));
                V3 at = At(0f);
                return (at, At(1f) - at, ModernStation.HighEndHalf(o.Plan, out _));
            }
            /// <summary>Classic halls beside the tracks: they are much larger than the ground the game keeps clear for the building. Where their columns are, and which way is right and in.</summary>
            public readonly List<(float3 At, float2 Right, float2 In, ClassicForm Form)> Houses;
            public bool InHouse(float3 p)
            {
                const float wall = 2f;      // branches must not come through it
                foreach ((float3 at, float2 right, float2 into, ClassicForm f) in Houses)
                {
                    float x = math.dot(p.xz - at.xz, right), z = math.dot(p.xz - at.xz, into), up = p.y - at.y, far = math.abs(x);
                    if (up < -6f || up > 2f) continue;
                    if (z > -f.Porch - wall && z < f.Back + 0.7f && far < f.Ends + wall) return true;
                    if (f.Wing > 0f && z > f.WingFront - wall && z < f.WingBack + 0.7f && far < f.Half + wall) return true;
                    if (f.Turn != 0 ? x * f.GateEnd > f.Half && x * f.GateEnd < f.Half + Flank.Lobby + 0.7f && math.abs(z - f.GateMid) < Flank.Half + 0.7f : z > f.Back && z < f.Back + Flank.Lobby + 0.7f && far < Flank.Half + 0.7f) return true;
                    ClassicForm.EndDoor way = f.End(x > 0f ? 1 : -1);
                    if (way != null && far > f.Half && math.abs(z - f.GateMid) < ClassicForm.EndDoor.Wide + 0.3f && far < f.Half + way.Foot + way.To(z - f.GateMid)) return true;
                }
                return false;
            }
            private static float Around(StationShape s, List<(float3 At, float2 Right, float2 In, ClassicForm Form)> houses)
            {
                float far = 0f;
                var middle = new float2(s.Line.Origin.X, s.Line.Origin.Z);
                foreach ((float3 at, float2 right, float2 into, ClassicForm f) in houses)
                    foreach (int g in new[] { -1, 1 }) foreach (float z in new[] { -f.Porch, f.Back + Flank.Lobby }) far = math.max(far, math.distance(middle, at.xz + right * (g * (f.Half + 30f)) + into * z) + 3f);
                return far;
            }
            public bool Any => Elevated || Deep || Below || Houses.Count > 0;

            /// <summary>Where the stone of a classic station carries its tracks, and not the game's pillars: for every such part its line, from where to where along it, and how far to both sides.</summary>
            public readonly List<(Survey Line, List<(float From, float To)> Along, Layout Plan)> Stone;
            /// <summary>The columns beside a road.</summary>
            public readonly List<V3> Strides;
            private static List<(Survey, List<(float, float)>, Layout)> Carried(StationShape s)
            {
                var r = new List<(Survey, List<(float, float)>, Layout)>();
                foreach (StationShape.Section o in s.Sections)
                {
                    List<(float From, float To)> along = ModernStation.Carried(o.Spec);
                    if (along.Count == 0) continue;
                    r.Add((new Survey(o.Line), along, o.Plan));
                }
                return r;
            }
            /// <summary>Is a pillar there, or right at the end, of tracks that it reaches up to?</summary>
            public bool OnStone(V3 p, System.Func<Survey, bool> reaches)
            {
                foreach ((Survey line, List<(float From, float To)> along, Layout plan) in Stone)
                {
                    if (!line.Locate(p, out float x, out float up, out float z) || up > 3f) continue;
                    (float left, float right) = ModernStation.StoneSides(plan);
                    if (x < plan.At(left, z) - 1f || x > plan.At(right, z) + 1f) continue;
                    foreach ((float from, float to) in along) if (z > from - 2f && z < to + 2f && reaches(line)) return true;      // another part may be over or under this one
                }
                return false;
            }

            public Place(StationShape s) { Stone = Carried(s); Strides = s.Over == null ? null : ModernStation.StoneSpots(s.Spec)?.ConvertAll(v => StationShape.ToMap(s.Line, s.Line.Map(new V3(v.X, 0f, v.Z)))); Houses = Walkways.Halls(s).ConvertAll(h => (new float3(h.At.X, h.At.Y, h.At.Z), new float2(h.Right.X, h.Right.Z), new float2(h.In.X, h.In.Z), h.Form)); High = HighEnd(s); Road = s.Over != null && (s.Over.WalkRight > 0f || s.Over.WalkLeft > 0f) ? s : null; Below = s.Shut; Toward = s.Toward; Way = s.Cross?.Door; Round = s.Shut ? s.Spec.Under : s.Cross; if (Round?.Around == null) Round = null; Span = Round != null && !s.Shut && Round.Around.Joined ? Round.HallSpan() : ((float, float, float, float)?)null; Room = s.Cross?.Middle; Low = s.Cross != null && s.Cross.Lower.Raised != null ? new Survey(s.Cross.Lower.Line) : null; Deep = s.Cut != null; Left = Cut.Wall(s.Plan, -1) + Cut.Thick + 1f; Right = Cut.Wall(s.Plan, 1) + Cut.Thick + 1f; HallLeft = s.Plan.HallX + (Doors(s, -1) ? 4.6f : 1f); HallRight = s.Plan.HallX + (Doors(s, 1) ? 4.6f : 1f); HallEnd = s.Spec.HallEnd + 2f; All = s.Sections.ConvertAll(o => o.At - s.At).ToArray(); Over = !s.Spec.Ends ? 2.9f : ModernStation.HeadTrack + 1.5f /* the last one stands where the tracks end */; Line = new Survey(s.Line); Plan = s.Plan; Elevated = s.AnyElevated; Hall = s.Guest?.Half ?? Viaduct.End(s.Extra); Halls = s.Sections.FindAll(o => o.Elevated).ConvertAll(o => o.At - s.At).ToArray(); Reach = math.max(s.Line.Length / 2f + math.abs(s.Line.Mid) + (s.Spec.Under?.Kept.Ending != null ? 40f : 20f) + Survey.Half(s.Plan), Around(s, Houses)); }
        }

        private Game.Objects.SearchSystem m_Search;
        private EntityQuery m_Seen, m_All, m_Hidden, m_SeenOther;
        private List<Place> m_Lines = new List<Place>();
        private bool m_Tell;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Search = World.GetOrCreateSystemManaged<Game.Objects.SearchSystem>();
            ComponentType[] mast = { ComponentType.ReadOnly<Game.Objects.UtilityObject>(), ComponentType.ReadOnly<Secondary>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Transform>(), ComponentType.ReadOnly<Updated>() };
            m_Seen = GetEntityQuery(new EntityQueryDesc { All = mast, None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Overridden>() } });
            m_All = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { mast[0], mast[1], mast[2], mast[3] },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Overridden>(), ComponentType.ReadOnly<Game.Tools.Temp>(), ComponentType.ReadOnly<Updated>() },
            });
            m_Hidden = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { mast[0], mast[1], mast[2], mast[3], ComponentType.ReadOnly<Overridden>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Game.Tools.Temp>() },
            });
            // elevated stations: the viaduct's pillars where the hall is, and trees that would come up through the platforms
            m_SeenOther = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Transform>(), ComponentType.ReadOnly<Updated>() },
                Any = new[] { ComponentType.ReadOnly<Pillar>(), ComponentType.ReadOnly<Tree>(), ComponentType.ReadOnly<Plant>(), ComponentType.ReadOnly<StreetLight>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Overridden>(), ComponentType.ReadOnly<Game.Tools.Temp>() },
            });
            RequireAnyForUpdate(m_Seen, m_SeenOther);
        }

        private struct Around : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds2 Area;
            public NativeList<Entity> Found;
            public bool Intersect(QuadTreeBoundsXZ bounds) => MathUtils.Intersect(bounds.m_Bounds.xz, Area);
            public void Iterate(QuadTreeBoundsXZ bounds, Entity e) { if (Intersect(bounds)) Found.Add(in e); }
        }

        /// <summary>Pillars and trees in the way of these stations, hidden or not.</summary>
        private HashSet<Entity> Others(List<Place> places)
        {
            var r = new HashSet<Entity>();
            foreach (Place s in places)
            {
                if (!s.Any) continue;
                var middle = new float2(s.Line.Line.Origin.X, s.Line.Line.Origin.Z);
                var it = new Around { Area = new Bounds2(middle - s.Reach, middle + s.Reach), Found = new NativeList<Entity>(256, Allocator.Temp) };
                NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = m_Search.GetStaticSearchTree(true, out JobHandle wait);
                wait.Complete();
                tree.Iterate(ref it);
                foreach (Entity e in it.Found) if (EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e) && IsOther(e, s)) r.Add(e);
                it.Found.Dispose();
            }
            return r;
        }

        private bool IsOther(Entity e, List<Place> places)
        {
            foreach (Place s in places) if (s.Any && IsOther(e, s)) return true;
            return false;
        }

        private bool IsOther(Entity e, Place s)
        {
            bool pillar = EntityManager.HasComponent<Pillar>(e), lamp = EntityManager.HasComponent<StreetLight>(e);
            if (lamp && (s.Road == null || !OfStreet(e)) || !lamp && !pillar && !EntityManager.HasComponent<Tree>(e) && !(EntityManager.HasComponent<Plant>(e) && !EntityManager.HasComponent<Owner>(e)) /* a bush */ || !EntityManager.HasComponent<Transform>(e)) return false;
            float3 p = EntityManager.GetComponentData<Transform>(e).m_Position;
            if (!pillar && !lamp && s.InHouse(p)) return true;
            if (!s.Elevated && !s.Deep && !s.Below) return false;       // the game itself sees to the rest
            if (pillar && s.Stone.Count > 0 && s.OnStone(new V3(p.x, p.y, p.z), own => math.abs(Above(e, own)) < 1.5f) && OfTrack(e)) return true;      // its own tracks rest on the piers
            if (!pillar && s.Strides != null && s.Strides.Exists(v => math.distancesq(new float2(v.X, v.Z), p.xz) < 1.2f * 1.2f)) return true;      // a tree or a lamp where a column stands
            // neither a room beyond the lower platforms nor one along the upper ones is farther away than that
            if (s.Below && math.distance(p.xz, new float2(s.Line.Line.Origin.X, s.Line.Line.Origin.Z)) > s.Reach + 500f) return false;
            if (s.Below && s.Round != null && s.Round.Kept.Ending != null && s.Round.InEnd(new V3(p.x, p.y, p.z), 0.7f))
            {
                float over = p.y - s.Round.EndAt(0f, 0f).Y;
                return over > -4f && over < (pillar ? 24f : 2f) && (!pillar || OfTrack(e));
            }
            if (s.Below && s.Round != null && s.Round.Kept.Lobby != null && s.Round.Kept.Clear && s.Round.InLobby(new V3(p.x, p.y, p.z), pillar ? 1.9f : 0.7f))
            {
                // also beyond the ends of the lower platforms
                float over = p.y - s.Line.Line.Origin.Y;
                if (over > (s.Elevated ? -40f : -4f) && over < (pillar ? 24f : 2f)) return !pillar || OfTrack(e);
            }
            if (!pillar && !lamp && s.High is (V3 At, V3 Way, float Half) end)
            {
                // on the floor beyond the end of the upper tracks
                V3 q = new V3(p.x, p.y, p.z) - end.At;
                float u = q.X * end.Way.X + q.Z * end.Way.Z, v = math.abs(q.Z * end.Way.X - q.X * end.Way.Z);
                if (u > -ModernStation.HeadGap - 0.5f && u < ModernStation.HighEndDeep + 0.7f && v < end.Half + 0.7f && q.Y < 0.5f && q.Y > -30f) return true;
            }
            if (math.distance(p.xz, new float2(s.Line.Line.Origin.X, s.Line.Line.Origin.Z)) > s.Reach || !s.Line.Locate(new V3(p.x, p.y, p.z), out float x, out float up, out float z)) return false;
            if (s.Road != null && !pillar)
            {
                if (OnStairs(s.Road, x, up, z)) return true;
                if (lamp) return false;
            }
            if (s.Below)
            {
                // where a pillar is may be told by its top, under the tracks above
                if (z < s.Line.Line.Z0 - 1f || z > s.Line.Line.Z1 + 1f || up < (s.Elevated ? -40f : -4f) || up > (pillar ? 24f : 2f)) return false;
                if (pillar && s.Elevated && s.Round != null && s.Round.Kept.Clear && s.Round.InBase(x, z, 0.7f)) return OfTrack(e);      // the building carries both
                if (pillar && s.Elevated && !(Above(e, s.Line) > 3f)) return false;       // an elevated track keeps its own pillars, and one under it its own
                if (s.Round != null)
                {
                    // nothing grows in it, and the viaduct's pillars stand neither in its walls nor in its second hall; those between the tracks carry it
                    Cross.Cover c = s.Round.Around;
                    float x0 = s.Plan.At(c.X0, z), x1 = s.Plan.At(c.X1, z);
                    if (z > c.Least - 0.7f && z < c.Most + 0.7f && x > x0 - 1.2f && x < x1 + 1.2f && (!pillar || math.min(math.abs(x - x0), math.abs(x - x1)) < 1.2f)) return !pillar || OfTrack(e);
                    if (s.Round.InFarBelow(x, z, 0.7f) || pillar && s.Round.InLobby(new V3(p.x, p.y, p.z), 1.9f)) return !pillar || OfTrack(e);     // up to its end wall
                }
                foreach (Layout.Platform o in s.Plan.Platforms) if (x > s.Plan.At(o.X0, z) - 0.7f && x < s.Plan.At(o.X1, z) + 0.7f) return !pillar || OfTrack(e);
                return false;
            }
            if (s.Way != null)
            {
                float at = z * s.Way.End, a = math.min(s.Way.In, s.Way.Out) - 1.1f, c = math.max(s.Way.In, s.Way.Out) + 1.1f;
                if (up < 2f && x > a && x < c && at > s.Hall - 1f && at < s.Way.ZX * s.Way.End + 1f) return !pillar || OfTrack(e);
            }
            // up to the lower platforms, also where they lie askew
            if (s.Span is (float X0, float X1, float Z0, float Z1) w && up < 2f && x > w.X0 - 0.7f && x < w.X1 + 0.7f && z > w.Z0 - 0.7f && z < w.Z1 + 0.7f && s.Round.BeforeLower(x, z)) return !pillar || OfTrack(e);
            if (s.Deep)
            {
                if (pillar) return false;
                if (z > s.Line.Line.Z0 - 1f && z < s.Line.Line.Z1 + 1f && x > -s.Left && x < s.Right) return true;
                foreach (float at in s.All) if (math.abs(z - at) < s.HallEnd && x > -s.HallLeft && x < s.HallRight) return true;
                return false;
            }
            if (!pillar) return up < 0.5f && math.abs(x) < math.max(Viaduct.HallX(s.Plan), Survey.Half(s.Plan, z)) + 1f;
            // only what carries a train track, and only in the hall
            bool hall = false;
            foreach (float at in s.Halls) hall |= math.abs(z - at) < s.Hall + 0.7f;
            if (s.Toward != 0) hall |= z * s.Toward > 0f && z * s.Toward < s.Hall + EndDoor.Reach + 0.7f;       // its line is counted from that hall
            if (s.Room != null) hall |= z > s.Room.Z0 - 0.7f && z < s.Room.Z1 + 0.7f;
            return hall && math.abs(x) < Viaduct.HallX(s.Plan) + 0.5f && up < 2f && OfTrack(e) && (s.Low == null || Above(e, s.Low) > 3f);
        }

        /// <summary>A tree or lamp of the road where the stairs, lifts and columns stand on its pavement, or a lamp that would come up through the hall.</summary>
        private static bool OnStairs(StationShape s, float x, float up, float z)
        {
            Over o = s.Over;
            if (math.abs(up - o.Street) > 2f) return false;
            float end = Viaduct.End(s.Extra) + 0.5f, far = math.abs(x);
            if (far < Viaduct.HallX(s.Plan) + 0.5f) return math.abs(z) < end;
            int side = x > 0f ? 1 : -1;
            if (!o.OnWalk(side) || far > o.Edge(side) + 0.2f) return false;
            if (side == s.Front || s.Back) return z > Over.FootZ(s.Floor, o.Street) - 1f && z < Over.LiftEnd + 0.6f || s.Extra > 6f && far < o.Reach(side) + 1f && math.abs(math.abs(z) - end + 2f) < 1.2f;
            return far < o.Reach(side) + 1f && (math.abs(math.abs(z) - Over.BeamZ) < 1.2f || s.Extra > 6f && math.abs(math.abs(z) - end + 2f) < 1.2f);
        }

        /// <summary>Belongs to a road, a piece of it or a node.</summary>
        private bool OfStreet(Entity e)
        {
            if (!EntityManager.HasComponent<Owner>(e)) return false;
            Entity owner = EntityManager.GetComponentData<Owner>(e).m_Owner;
            return EntityManager.HasComponent<PrefabRef>(owner) && EntityManager.HasComponent<RoadData>(EntityManager.GetComponentData<PrefabRef>(owner).m_Prefab);
        }

        /// <summary>How far above these tracks is the net this pillar belongs to? Where the pillar itself is does not tell: its foot, or its top. Not a number when it cannot be told.</summary>
        private float Above(Entity e, Survey tracks)
        {
            float3 p = EntityManager.GetComponentData<Transform>(e).m_Position;
            for (int i = 0; i < 3 && EntityManager.HasComponent<Owner>(e); i++)
            {
                e = EntityManager.GetComponentData<Owner>(e).m_Owner;
                if (EntityManager.HasComponent<Curve>(e))
                {
                    Colossal.Mathematics.Bezier4x3 c = EntityManager.GetComponentData<Curve>(e).m_Bezier;
                    MathUtils.Distance(c.xz, p.xz, out float t);
                    p.y = MathUtils.Position(c, t).y;
                }
                else if (EntityManager.HasComponent<Game.Net.Node>(e)) p.y = EntityManager.GetComponentData<Game.Net.Node>(e).m_Position.y;
                else continue;
                return tracks.Locate(new V3(p.x, p.y, p.z), out _, out float up, out _, 60f) ? up : float.NaN;
            }
            return float.NaN;
        }

        /// <summary>Belongs to a train track, a piece of it or a node, maybe through another object.</summary>
        private bool OfTrack(Entity e)
        {
            for (int i = 0; i < 3 && EntityManager.HasComponent<Owner>(e); i++)
            {
                e = EntityManager.GetComponentData<Owner>(e).m_Owner;
                if (!EntityManager.HasComponent<PrefabRef>(e)) return false;
                Entity p = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                if (EntityManager.HasComponent<NetData>(p)) return (EntityManager.GetComponentData<NetData>(p).m_RequiredLayers & Rail.Any) != 0;
            }
            return false;
        }

        /// <summary>
        /// The stations there are now. Masts already standing in one of them are looked at in the same frame, and those of a
        /// station that has gone come back (the game hides them again if something else is in their place).
        /// </summary>
        public void SetStations(List<StationShape> stations)
        {
            List<Place> before = m_Lines;
            m_Lines = stations.ConvertAll(s => new Place(s));
            if (before.Count > 0)
            {
                int back = 0;
                using NativeArray<Entity> hidden = m_Hidden.ToEntityArray(Allocator.Temp);
                foreach (Entity e in hidden)
                {
                    if (!IsUnder(e, before) || IsUnder(e, m_Lines)) continue;
                    EntityManager.RemoveComponent<Overridden>(e);
                    EntityManager.AddComponent<Updated>(e);
                    back++;
                }
                if (back > 0) Mod.Log.Info($"{back} masts for overhead wires are back");
                back = 0;
                foreach (Entity e in Others(before))
                {
                    if (!EntityManager.HasComponent<Overridden>(e) || IsOther(e, m_Lines)) continue;
                    EntityManager.RemoveComponent<Overridden>(e);
                    if (!EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
                    back++;
                }
                if (back > 0) Mod.Log.Info($"{back} pillars and trees are back");
            }
            if (m_Lines.Count == 0) return;
            int found = 0, already = 0;
            using (NativeArray<Entity> all = m_All.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    if (!IsUnder(e, m_Lines)) continue;
                    EntityManager.AddComponent<Updated>(e);
                    found++;
                }
            }
            using (NativeArray<Entity> hidden = m_Hidden.ToEntityArray(Allocator.Temp)) foreach (Entity e in hidden) if (IsUnder(e, m_Lines)) already++;
            foreach (Entity e in Others(m_Lines))
            {
                if (EntityManager.HasComponent<Overridden>(e)) { already++; continue; }
                if (!EntityManager.HasComponent<Updated>(e)) EntityManager.AddComponent<Updated>(e);
                found++;
            }
            m_Tell = found > 0;
            Mod.Log.Info($"Masts, pillars and trees in {m_Lines.Count} stations: {found} to hide, {already} hidden before");
        }

        /// <summary>Before another city is loaded.</summary>
        public void Forget() => m_Lines = new List<Place>();

        private bool m_Said;
        protected override void OnUpdate()
        {
            if (m_Lines.Count == 0) return;
            try { Hide(); }
            catch (System.Exception e) { if (!m_Said) Mod.Log.Error(e, "Could not hide masts, pillars and trees in stations"); m_Said = true; }
        }

        private void Hide()
        {
            var hide = new List<Entity>();
            using (NativeArray<Entity> seen = m_Seen.ToEntityArray(Allocator.Temp)) foreach (Entity e in seen) if (IsUnder(e, m_Lines)) hide.Add(e);
            using (NativeArray<Entity> seen = m_SeenOther.ToEntityArray(Allocator.Temp)) foreach (Entity e in seen) if (IsOther(e, m_Lines)) hide.Add(e);
            if (hide.Count == 0) return;
            NativeQuadTree<Entity, QuadTreeBoundsXZ> tree = m_Search.GetStaticSearchTree(false, out JobHandle wait);
            wait.Complete();
            foreach (Entity e in hide)
            {
                EntityManager.AddComponent<Overridden>(e);
                if (!tree.TryGet(e, out QuadTreeBoundsXZ bounds)) continue;     // a preview has no place in the tree
                bounds.m_Mask &= ~(BoundsMask.AllLayers | BoundsMask.NotOverridden);
                tree.Update(e, bounds);
            }
            if (m_Tell) Mod.Log.Info($"{hide.Count} masts, pillars and trees hidden inside stations");
            m_Tell = false;
        }

        private bool IsUnder(Entity e, List<Place> places)
        {
            // the game counts its masts as poles for low voltage, not for overhead wires; what tells them from street poles is that they belong to a track
            if (!EntityManager.HasComponent<Owner>(e)) return false;
            Entity owner = EntityManager.GetComponentData<Owner>(e).m_Owner;
            if (!EntityManager.HasComponent<PrefabRef>(owner)) return false;
            Entity track = EntityManager.GetComponentData<PrefabRef>(owner).m_Prefab;
            if (!EntityManager.HasComponent<NetData>(track) || (EntityManager.GetComponentData<NetData>(track).m_RequiredLayers & Rail.Any) == 0) return false;
            float3 p = EntityManager.GetComponentData<Transform>(e).m_Position;
            foreach (Place s in places)
            {
                Alignment line = s.Line.Line;
                if (math.distance(p.xz, new float2(line.Origin.X, line.Origin.Z)) > line.Length / 2f + math.abs(line.Mid) + 10f + 10f + Survey.Half(s.Plan)) continue;
                if (!s.Line.Locate(new V3(p.x, p.y, p.z), out float x, out float up, out float z, s.Over) || math.abs(up) > 3f) continue;
                if (x > s.Plan.At(s.Plan.Tracks[0], z) - Reach && x < s.Plan.At(s.Plan.Tracks[s.Plan.Tracks.Length - 1], z) + Reach) return true;
            }
            return false;
        }
    }
}
