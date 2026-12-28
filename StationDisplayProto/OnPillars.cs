using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// The game builds a train track on an embankment between two walls where it is 4 to 8 m above the ground, and on pillars
    /// only from there on. Those walls would stand in the middle of the hall under an elevated station, so the tracks of such a
    /// station get the height at which the game takes pillars. Only that number is changed: the track stays where it is.
    /// The game measures that height when the track is laid and never again, and the player can order such walls at any height as well
    /// ("Upgraded"); so it is not only the number that is looked at but also how far down the ground really is, and the player's walls
    /// are taken off too. Under a track on pillars the game digs the ground away, so where the ground comes up to the tracks at one end
    /// of the station they stay on their embankment; only those over the hall and those that the game itself would put on pillars are changed.
    /// The number is one no track has by itself; by it the tracks are found again, also in a saved city, when the station has gone.
    /// </summary>
    public sealed class OnPillars
    {
        private const float More = 1f / 32f, Walled = 1f / 64f;     // the second is added on the side where the player's wall was taken off

        private readonly EntityManager m_Entities;
        private readonly Site m_Site;
        private readonly TerrainSystem m_Terrain;
        private readonly EntityQuery m_Raised;
        private readonly HashSet<Entity> m_Told = new HashSet<Entity>();

        public OnPillars(World world, EntityQuery raised)
        {
            m_Entities = world.EntityManager;
            m_Site = new Site(world);
            m_Terrain = world.GetOrCreateSystemManaged<TerrainSystem>();
            m_Raised = raised;
        }

        public static EntityQueryDesc[] Raised => DisplaySystem.WithOwned(new EntityQueryDesc
        {
            All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<Elevation>(), ComponentType.ReadOnly<PrefabRef>() },
            None = new[] { ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
        });

        /// <summary>Puts the tracks of these stations on pillars and gives those whose station is gone their own height back. The changed ones have to be made anew.</summary>
        public List<Entity> Update(IEnumerable<StationShape> stations, out int up, out int back)
        {
            up = back = 0;
            var changed = new List<Entity>();
            var wanted = new HashSet<Entity>();
            foreach (StationShape s in stations) if (s.AnyElevated) foreach (Entity e in m_Site.TracksUnder(s, true)) if (HighUp(e) || m_Site.OverHall(s, e)) wanted.Add(e);
            foreach (Entity e in wanted)
            {
                if (!Geometry(e, out NetGeometryData g)) continue;
                CompositionFlags now = NetCompositionHelpers.GetElevationFlags(At(Start(e)), At(e), At(End(e)), g);
                Upgraded u = m_Entities.HasComponent<Upgraded>(e) ? m_Entities.GetComponentData<Upgraded>(e) : default;
                bool left = (u.m_Flags.m_Left & CompositionFlags.Side.Raised) != 0, right = (u.m_Flags.m_Right & CompositionFlags.Side.Raised) != 0;
                if ((now.m_General & CompositionFlags.General.Tunnel) != 0) continue;
                if (!left && !right && (now.m_General & CompositionFlags.General.Elevated) != 0) continue;
                if ((g.m_Flags & GeometryFlags.ElevatedIsRaised) != 0)
                {
                    if (m_Told.Add(e)) Mod.Log.Info($"Track {e.Index} is of a kind that has walls at any height; they stay");
                    continue;
                }
                Taken(At(e).m_Elevation, g, out bool2 before);
                var height = new Elevation(new float2(Mark(g)) + math.select(default, new float2(Walled), new bool2(left, right) | before));
                if (m_Entities.HasComponent<Elevation>(e)) m_Entities.SetComponentData(e, height); else m_Entities.AddComponentData(e, height);
                if (left || right)
                {
                    u.m_Flags.m_Left &= ~CompositionFlags.Side.Raised;
                    u.m_Flags.m_Right &= ~CompositionFlags.Side.Raised;
                    if (u.m_Flags == default) m_Entities.RemoveComponent<Upgraded>(e); else m_Entities.SetComponentData(e, u);
                    Mod.Log.Info($"Track {e.Index} in a station had walls ordered by the player; they are off as long as the station stands");
                }
                changed.Add(e);
                up++;
            }
            using NativeArray<Entity> all = m_Raised.ToEntityArray(Allocator.Temp);
            using NativeArray<Elevation> heights = m_Raised.ToComponentDataArray<Elevation>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                float2 h = heights[i].m_Elevation;
                Entity e = all[i];
                // nearly all tracks and roads fall out with the first
                if (!Rest(h.x) || !Rest(h.y) || wanted.Contains(e) || !m_Site.IsTrainTrack(e) || !Geometry(e, out NetGeometryData g) || !Taken(h, g, out bool2 walls)) continue;
                m_Entities.SetComponentData(e, new Elevation((At(Start(e)).m_Elevation + At(End(e)).m_Elevation) / 2f));
                if (math.any(walls))
                {
                    Upgraded u = m_Entities.HasComponent<Upgraded>(e) ? m_Entities.GetComponentData<Upgraded>(e) : default;
                    if (walls.x) u.m_Flags.m_Left |= CompositionFlags.Side.Raised;
                    if (walls.y) u.m_Flags.m_Right |= CompositionFlags.Side.Raised;
                    if (m_Entities.HasComponent<Upgraded>(e)) m_Entities.SetComponentData(e, u); else m_Entities.AddComponentData(e, u);
                }
                changed.Add(e);
                back++;
            }
            return changed;
        }

        private static bool Rest(float h) { float r = math.frac(h); return r == More || r == More + Walled; }

        /// <summary>Is this height ours, and on which sides was there a wall of the player's?</summary>
        private static bool Taken(float2 h, NetGeometryData g, out bool2 walls)
        {
            float2 more = h - Mark(g);
            walls = more == Walled;
            bool ours = math.all(walls | (more == 0f));
            walls &= ours;
            return ours;
        }

        /// <summary>What was wrong with a track can only be seen in a running game; this goes to the log.</summary>
        public string Describe(Entity e)
        {
            if (!Geometry(e, out _)) return "";
            string flags = "?";
            if (m_Entities.HasComponent<Composition>(e))
            {
                Entity c = m_Entities.GetComponentData<Composition>(e).m_Edge;
                if (m_Entities.HasComponent<NetCompositionData>(c)) { CompositionFlags f = m_Entities.GetComponentData<NetCompositionData>(c).m_Flags; flags = $"{f.m_General} / {f.m_Left} / {f.m_Right}"; }
            }
            Upgraded u = m_Entities.HasComponent<Upgraded>(e) ? m_Entities.GetComponentData<Upgraded>(e) : default;
            return $", {m_Entities.GetComponentData<Curve>(e).m_Length:0} m, height by the game {Text(At(Start(e)).m_Elevation)} {Text(At(e).m_Elevation)} {Text(At(End(e)).m_Elevation)}, really {Text(Real(e, 0f))} {Text(Real(e, 0.5f))} {Text(Real(e, 1f))}, built as {flags}, upgrades {u.m_Flags.m_General} / {u.m_Flags.m_Left} / {u.m_Flags.m_Right}";
        }

        private static string Text(float2 h) => h.x == h.y ? $"{h.x:0.##}" : $"{h.x:0.##}|{h.y:0.##}";

        /// <summary>Both ends well above the ground, or one so far that the game would take pillars if the track were laid now.</summary>
        private bool HighUp(Entity e)
        {
            if (!Geometry(e, out NetGeometryData g)) return false;
            if (math.min(math.cmin(At(Start(e)).m_Elevation), math.cmin(At(End(e)).m_Elevation)) >= g.m_ElevationLimit) return true;
            float a = math.cmin(Real(e, 0f)), b = math.cmin(Real(e, 0.5f)), c = math.cmin(Real(e, 1f));
            return math.min(a, c) >= g.m_ElevationLimit || math.max(math.max(a, b), c) >= g.m_ElevationLimit * 2f;
        }

        /// <summary>How far down the ground is on both sides of the track; the game measures it in the same places.</summary>
        private float2 Real(Entity e, float t)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated || !Geometry(e, out NetGeometryData g)) return default;
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(e).m_Bezier;
            float3 p = MathUtils.Position(c, t), aside = default;
            aside.xz = math.normalizesafe(MathUtils.Right(MathUtils.Tangent(c, t).xz)) * g.m_DefaultWidth * 0.5f;
            return p.y - new float2(TerrainUtils.SampleHeight(ref heights, p - aside), TerrainUtils.SampleHeight(ref heights, p + aside));
        }

        private static float Mark(NetGeometryData g) => g.m_ElevationLimit * 2f + More;

        private bool Geometry(Entity e, out NetGeometryData g)
        {
            Entity prefab = m_Entities.GetComponentData<PrefabRef>(e).m_Prefab;
            g = m_Entities.HasComponent<NetGeometryData>(prefab) ? m_Entities.GetComponentData<NetGeometryData>(prefab) : default;
            return g.m_ElevationLimit > 0f;
        }

        private Entity Start(Entity e) => m_Entities.GetComponentData<Edge>(e).m_Start;
        private Entity End(Entity e) => m_Entities.GetComponentData<Edge>(e).m_End;
        private Elevation At(Entity e) => m_Entities.HasComponent<Elevation>(e) ? m_Entities.GetComponentData<Elevation>(e) : default;
    }
}
