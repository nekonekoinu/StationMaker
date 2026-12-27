using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Entities;
using Unity.Mathematics;
using AreaNode = Game.Areas.Node;
using Road = Game.Net.Road;
using Transform = Game.Objects.Transform;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>Decorative station paving and the two drive ends that the game
    /// actually joined to a public street. Never replace the street or its lanes.</summary>
    public sealed class ForecourtRoads
    {
        private readonly EntityManager em;
        private readonly PrefabSystem prefabs;
        private readonly DrivewayCurbs curbs;
        private readonly Site site;
        // Part -1 is a driveway, non-negative parts are station frontages.
        private readonly Dictionary<(Entity Owner, int Part), Entity> patches = new Dictionary<(Entity, int), Entity>();
        private readonly HashSet<(Entity Owner, int Part)> present = new HashSet<(Entity, int)>();
        private readonly HashSet<Entity> live = new HashSet<Entity>(), checkedBuildings = new HashSet<Entity>();
        private readonly List<Entity> hidden = new List<Entity>();
        private readonly Dictionary<Entity, string> reports = new Dictionary<Entity, string>();
        private Entity pedestrianWarning;
        private bool again;

        public ForecourtRoads(World world)
        {
            em = world.EntityManager;
            prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
            curbs = new DrivewayCurbs(world);
            site = new Site(world);
        }

        public void Begin(Entity warning) { live.Clear(); present.Clear(); again = false; pedestrianWarning = warning; }

        public (float3 Outer, float3 Inner)[] Mouths(Entity building)
        {
            Entity kind = em.GetComponentData<PrefabRef>(building).m_Prefab;
            if (!prefabs.TryGetPrefab(kind, out BuildingPrefab b) || b == null || !Working.Openings.TryGetValue(b, out var ends)) return null;
            if (checkedBuildings.Add(building))
            {
                // Old saves carry the old sublanes. Let LaneSystem regenerate
                // them from the prefab once, including the walking chain.
                Refresh(building);
                if (em.HasBuffer<Game.Areas.SubArea>(building))
                {
                    var areas = em.GetBuffer<Game.Areas.SubArea>(building, true);
                    var update = new List<Entity>();
                    foreach (var a in areas)
                        if (em.HasComponent<Game.Areas.Space>(a.m_Area)) update.Add(a.m_Area);
                    foreach (var a in update) Refresh(a);
                }
                again = true;
            }
            else Report(building);
            return ends;
        }

        // Keep the game's warnings intact. Record their exact targets, since a
        // warning on a stop and a broken crossing use the same icon.
        private void Report(Entity building)
        {
            if (pedestrianWarning == Entity.Null) return;
            var targets = new List<string>();
            if (em.HasBuffer<Game.Notifications.IconElement>(building))
                foreach (var entry in em.GetBuffer<Game.Notifications.IconElement>(building, true))
                {
                    Entity icon = entry.m_Icon;
                    if (!em.HasComponent<PrefabRef>(icon) || em.GetComponentData<PrefabRef>(icon).m_Prefab != pedestrianWarning
                        || !em.HasComponent<Target>(icon) || em.HasComponent<Deleted>(icon)) continue;
                    Entity e = em.GetComponentData<Target>(icon).m_Target;
                    string name = em.HasComponent<PrefabRef>(e) && prefabs.TryGetPrefab(em.GetComponentData<PrefabRef>(e),
                        out PrefabBase p) ? p.name : "?";
                    targets.Add($"{name} {e.Index}");
                }
            string status = targets.Count == 0 ? "none" : string.Join(", ", targets);
            if (reports.TryGetValue(building, out string last) && last == status) return;
            reports[building] = status;
            Mod.Log.Info($"Forecourt {building.Index}: pedestrian warnings: {status}");
        }

        private void Refresh(Entity e)
        {
            if (em.Exists(e) && !em.HasComponent<Deleted>(e) && !em.HasComponent<Updated>(e)) em.AddComponent<Updated>(e);
        }

        public void Meet(Entity building, Entity node, Entity drive, (float3 Outer, float3 Inner)[] ends, List<Entity> streets)
        {
            if (!em.HasComponent<Node>(node) || !em.HasComponent<Transform>(building)) return;
            float3 at = em.GetComponentData<Node>(node).m_Position;
            Transform frame = em.GetComponentData<Transform>(building);
            float3 World(float3 p) => frame.m_Position + math.rotate(frame.m_Rotation, p);
            float3 outer = default, inner = default;
            float best = 14f;
            foreach (var end in ends)
            {
                float d = math.distance(World((end.Outer + end.Inner) * .5f).xz, at.xz);
                if (d >= best) continue;
                best = d;
                outer = World(end.Outer);
                inner = World(end.Inner);
            }
            if (best >= 14f) return;
            float3 mouth = (outer + inner) * .5f;
            float2 across = math.normalizesafe(inner.xz - outer.xz);
            foreach (Entity road in streets)
            {
                if (!em.HasComponent<Road>(road) || em.HasComponent<Owner>(road) || !em.HasComponent<Curve>(road)
                    || !em.HasComponent<Composition>(road)) continue;
                Bezier4x3 line = em.GetComponentData<Curve>(road).m_Bezier;
                float distance = MathUtils.Distance(line.xz, mouth.xz, out float t);
                float3 center = MathUtils.Position(line, t);
                float2 forward = math.normalizesafe(MathUtils.Tangent(line, t).xz);
                float sign = math.sign(math.dot(MathUtils.Right(forward), mouth.xz - center.xz));
                float2 normal = MathUtils.Right(forward) * sign;
                float alignment = math.dot(across, forward);
                if (math.abs(alignment) < .8f || sign == 0f || math.abs(center.y - at.y) > 3f) continue;
                Entity composition = em.GetComponentData<Composition>(road).m_Edge;
                if (!em.HasComponent<NetCompositionData>(composition)) continue;
                float half = em.GetComponentData<NetCompositionData>(composition).m_Width * .5f;
                if (math.abs(distance - half) > 4f) continue;

                // Fit to this side of the road, including asymmetric sidewalks.
                float width = math.distance(inner.xz, outer.xz) * math.abs(alignment);
                float3 curb = mouth;
                curb.y = at.y;
                // Key by the station's private edge. A shared street node can
                // already own an automatic group in Driveway Entries.
                bool cut = curbs.Fit(drive, road, curb, width, normal, out float3 fit, out bool waiting);
                again |= waiting;
                if (cut) curb = fit;
                else
                {
                    float edge = Carriageway(composition, sign);
                    if (edge <= 0f || edge >= half - .1f) continue;
                    curb.xz = center.xz + normal * edge;
                }
                float depth = math.dot(mouth.xz - curb.xz, normal);
                if (depth < .05f || depth > 14f) continue;
                V3 Point(float3 p) => new V3(p.x, p.y + .25f, p.z);
                var outline = StationStudio.DriveOpening.Asphalt(Point(outer), Point(inner), Point(curb),
                    new System.Numerics.Vector2(normal.x, normal.y));
                if (outline == null) continue;
                live.Add(drive);
                if (Paint((drive, -1), Working.Apron, Array.ConvertAll(outline, Working.F)))
                    Mod.Log.Info($"Forecourt entrance {drive.Index}: asphalt {V3.Distance(outline[0], outline[1]):0.0} m wide, curb fit {cut}");
                return;
            }
        }

        private float Carriageway(Entity composition, float side)
        {
            if (!em.HasBuffer<NetCompositionLane>(composition)) return 0f;
            float extent = 0f;
            foreach (var l in em.GetBuffer<NetCompositionLane>(composition, true))
            {
                if ((l.m_Flags & (LaneFlags.Road | LaneFlags.Parking)) == 0 ||
                    (l.m_Flags & (LaneFlags.Master | LaneFlags.Virtual | LaneFlags.Underground)) != 0 ||
                    !em.HasComponent<NetLaneData>(l.m_Lane)) continue;
                extent = math.max(extent, side * l.m_Position.x + .5f * em.GetComponentData<NetLaneData>(l.m_Lane).m_Width);
            }
            return extent;
        }

        public void Pave(Entity building, float3[][] strips, StationStudio.Walkways.Facing[] facing, ref TerrainHeightData heights)
        {
            if (strips == null || !em.HasComponent<Transform>(building)) return;
            if (!heights.isCreated) { again = true; return; }
            Transform frame = em.GetComponentData<Transform>(building);
            TerrainHeightData ground = heights;
            float Height(System.Numerics.Vector3 p) => TerrainUtils.SampleHeight(ref ground, new float3(p.X, p.Y, p.Z));
            for (int i = 0; i < strips.Length; i++)
            {
                var strip = new System.Numerics.Vector3[strips[i].Length];
                for (int j = 0; j < strip.Length; j++)
                {
                    float3 p = frame.m_Position + math.rotate(frame.m_Rotation, strips[i][j]);
                    strip[j] = new System.Numerics.Vector3(p.x, p.y, p.z);
                }
                // not on slopes
                List<System.Numerics.Vector3[]> parts = StationStudio.Walkways.OnLevel(strip, Height);
                // and up to the pavement of a street near by, without a strip of grass between
                Site.Kerbs kerbs = parts.Count == 0 ? null : site.KerbsAt(strip, StationStudio.Walkways.NearGap + 1f, building);
                for (int k = 0; k < parts.Count && kerbs.Any; k++)
                {
                    // the points of a station on a viaduct are as high as its track
                    var part = Array.ConvertAll(parts[k], p => new System.Numerics.Vector3(p.X, Height(p), p.Z));
                    parts[k] = StationStudio.Walkways.ToStreets(part, facing[i], kerbs.Away, Height, kerbs.Free);
                }
                for (int k = 0; k < parts.Count; k++)
                    Paint((building, i * 1000 + k), Working.Frontage, Array.ConvertAll(parts[k], p => new float3(p.X, Height(p), p.Z)));
            }
        }

        private bool Paint((Entity Owner, int Part) key, SurfacePrefab surface, float3[] outline)
        {
            if (surface == null || !prefabs.TryGetEntity(surface, out Entity paint) ||
                !em.HasComponent<AreaData>(paint)) return false;
            present.Add(key);
            if (!patches.TryGetValue(key, out Entity area) || !em.Exists(area) || em.HasComponent<Deleted>(area))
            {
                area = em.CreateEntity(archetype: em.GetComponentData<AreaData>(paint).m_Archetype);
                patches[key] = area;
                em.SetComponentData(area, new PrefabRef(paint));
                em.SetComponentData(area, new Game.Areas.Area(Game.Areas.AreaFlags.Complete));
                if (key.Part >= 0)
                    em.SetComponentData(area, new Game.Areas.SurfaceLayerData(Game.Areas.SurfaceLayer.Below));
                em.RemoveComponent<Game.Areas.Expand>(area);
            }
            var points = em.GetBuffer<AreaNode>(area);
            bool same = points.Length == outline.Length;
            for (int i = 0; same && i < points.Length; i++) same &= math.distancesq(points[i].m_Position, outline[i]) < .0004f;
            if (same) return false;
            points.Clear();
            foreach (var p in outline) points.Add(new AreaNode(p, 0f));
            Refresh(area);
            return true;
        }

        public bool Finish()
        {
            foreach (var key in patches.Keys.Where(k => !present.Contains(k)).ToArray())
            {
                Entity area = patches[key];
                if (em.Exists(area) && !em.HasComponent<Deleted>(area)) em.AddComponent<Deleted>(area);
                patches.Remove(key);
            }
            curbs.Prune(live);
            return again;
        }

        // These are display-only, derived from the current roads after load.
        // Never save an independent asphalt area that could outlive the station.
        public void BeforeSave()
        {
            AfterSave();
            foreach (Entity area in patches.Values)
                if (em.Exists(area) && !em.HasComponent<Deleted>(area) && !em.HasComponent<Temp>(area))
                {
                    em.AddComponent<Temp>(area);
                    hidden.Add(area);
                }
        }

        public void AfterSave()
        {
            foreach (Entity area in hidden) if (em.Exists(area)) em.RemoveComponent<Temp>(area);
            hidden.Clear();
        }

        public void Forget()
        {
            patches.Clear();
            checkedBuildings.Clear();
            reports.Clear();
            hidden.Clear();
            curbs.Forget();
        }
    }

    public partial class ForecourtAfterSave : GameSystemBase
    {
        protected override void OnUpdate() => World.GetExistingSystemManaged<DisplaySystem>()?.EndSave();
    }
}
