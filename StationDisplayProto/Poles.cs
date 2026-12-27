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
            /* platforms under another station: its viaduct's pillars and trees must not stand on them, nor in the way to them */ public readonly bool Below; /* before the way in at an end of the first hall */ public readonly int Toward; public readonly Cross.Way Way; /* the floor between it and the lower tracks */ public readonly Cross.Room Room; /* over a road, what stands on its pavements */ public readonly StationShape Road;
            private static bool Doors(StationShape s, int side) => s.Sections.Exists(o => o.Spec.FrontDoor(side));       // nothing in the way there
            public Place(StationShape s) { Road = s.Over != null && (s.Over.WalkRight > 0f || s.Over.WalkLeft > 0f) ? s : null; Below = s.Shut; Toward = s.Toward; Way = s.Cross?.Door; Room = s.Cross?.Middle; Deep = s.Cut != null; Left = Cut.Wall(s.Plan, -1) + Cut.Thick + 1f; Right = Cut.Wall(s.Plan, 1) + Cut.Thick + 1f; HallLeft = s.Plan.HallX + (Doors(s, -1) ? 4.6f : 1f); HallRight = s.Plan.HallX + (Doors(s, 1) ? 4.6f : 1f); HallEnd = s.Spec.HallEnd + 2f; All = s.Sections.ConvertAll(o => o.At - s.At).ToArray(); Over = s.Head == null ? 2.9f : ModernStation.HeadTrack + 1.5f /* the last one stands where the tracks end */; Line = new Survey(s.Line); Plan = s.Plan; Elevated = s.AnyElevated; Hall = s.Guest?.Half ?? Viaduct.End(s.Extra); Halls = s.Sections.FindAll(o => o.Elevated).ConvertAll(o => o.At - s.At).ToArray(); Reach = s.Line.Length / 2f + math.abs(s.Line.Mid) + 20f + Survey.Half(s.Plan); }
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
                Any = new[] { ComponentType.ReadOnly<Pillar>(), ComponentType.ReadOnly<Tree>(), ComponentType.ReadOnly<StreetLight>() },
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
                if (!s.Elevated && !s.Deep && !s.Below) continue;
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
            foreach (Place s in places) if ((s.Elevated || s.Deep || s.Below) && IsOther(e, s)) return true;
            return false;
        }

        private bool IsOther(Entity e, Place s)
        {
            bool pillar = EntityManager.HasComponent<Pillar>(e), lamp = EntityManager.HasComponent<StreetLight>(e);
            if (lamp && (s.Road == null || !OfStreet(e)) || !lamp && !pillar && !EntityManager.HasComponent<Tree>(e) || !EntityManager.HasComponent<Transform>(e)) return false;
            float3 p = EntityManager.GetComponentData<Transform>(e).m_Position;
            if (math.distance(p.xz, new float2(s.Line.Line.Origin.X, s.Line.Line.Origin.Z)) > s.Reach || !s.Line.Locate(new V3(p.x, p.y, p.z), out float x, out float up, out float z)) return false;
            if (s.Road != null && !pillar)
            {
                if (OnStairs(s.Road, x, up, z)) return true;
                if (lamp) return false;
            }
            if (s.Below)
            {
                // where a pillar is may be told by its top, under the tracks above
                if (z < s.Line.Line.Z0 - 1f || z > s.Line.Line.Z1 + 1f || up < -4f || up > (pillar ? 24f : 2f)) return false;
                foreach (Layout.Platform o in s.Plan.Platforms) if (x > s.Plan.At(o.X0, z) - 0.7f && x < s.Plan.At(o.X1, z) + 0.7f) return !pillar || OfTrack(e);
                return false;
            }
            if (s.Way != null)
            {
                float at = z * s.Way.End, a = math.min(s.Way.In, s.Way.Out) - 1.1f, c = math.max(s.Way.In, s.Way.Out) + 1.1f;
                if (up < 2f && x > a && x < c && at > s.Hall - 1f && at < s.Way.ZX * s.Way.End + 1f) return !pillar || OfTrack(e);
            }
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
            return hall && math.abs(x) < Viaduct.HallX(s.Plan) + 0.5f && up < 2f && OfTrack(e);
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
