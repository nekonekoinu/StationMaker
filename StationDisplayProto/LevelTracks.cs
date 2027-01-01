using System.Collections.Generic;
using Colossal.Mathematics;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// Keeps a track at the height of its start while it is laid from our menu, over hills and valleys alike; where it ends at a track that is there already, it leads there with the same slope all the way.
    /// The game's tool hands over what is drawn as courses, and the next system cuts them into pieces and gives them their heights. By itself it follows the ground, or goes over every hill in the way.
    /// It keeps to the straight line between the ends, though, where one end is above the ground and the other below it: this is what it is told here for both. What is a bridge, a cutting or a tunnel it finds out
    /// afterwards from the ground itself. The courses are gone with the next frame, so there is nothing to put back; and the place from which the tool goes on after a piece was laid is given the height of its end,
    /// so that it is right also for the game alone, when this is turned off in the middle.
    /// </summary>
    public partial class LevelSystem : GameSystemBase
    {
        private ToolSystem m_Tools;
        private NetToolSystem m_Net;
        private PrefabSystem m_Prefabs;
        private StationPanelSystem m_Panel;
        private EntityQuery m_Courses;
        private TerrainSystem m_Terrain;
        private float3? m_End;          // of what was drawn last

        private const CreationFlags Other = CreationFlags.Permanent | CreationFlags.Delete | CreationFlags.Upgrade | CreationFlags.Invert | CreationFlags.Align;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tools = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Net = World.GetOrCreateSystemManaged<NetToolSystem>();
            m_Prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Panel = World.GetOrCreateSystemManaged<StationPanelSystem>();
            m_Courses = GetEntityQuery(ComponentType.ReadWrite<NetCourse>(), ComponentType.ReadOnly<CreationDefinition>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<OwnerDefinition>());
        }

        protected override void OnUpdate()
        {
            if (m_Tools.activeTool != m_Net || !m_Panel.KeepsLevel) { m_End = null; return; }
            float3? laid = m_Net.applyMode == ApplyMode.Apply ? m_End : null;
            if (m_Net.applyMode != ApplyMode.None) m_End = null;        // while nothing moves, what is drawn stays as it is: the button may be held down for long
            if (m_Net.prefab == null || !m_Prefabs.TryGetEntity(m_Net.prefab, out Entity net)) return;
            if (laid is float3 on) GoOn(on, net);
            if (m_Courses.IsEmptyIgnoreFilter) return;
            if (!EntityManager.HasComponent<NetData>(net) || !EntityManager.HasComponent<NetGeometryData>(net)) return;
            CompleteDependency();
            using NativeArray<Entity> all = m_Courses.ToEntityArray(Allocator.Temp);
            var ours = new List<Entity>();
            var courses = new List<NetCourse>();
            foreach (Entity e in all)
            {
                CreationDefinition d = EntityManager.GetComponentData<CreationDefinition>(e);
                NetCourse c = EntityManager.GetComponentData<NetCourse>(e);
                if (d.m_Prefab != net || d.m_Original != Entity.Null || d.m_Owner != Entity.Null || (d.m_Flags & Other) != 0 || c.m_StartPosition.m_Position.xz.Equals(c.m_EndPosition.m_Position.xz)) continue;
                ours.Add(e);
                courses.Add(c);
            }
            if (ours.Count == 0 || !Ends(courses, out CoursePos first, out CoursePos last)) return;

            NetData kind = EntityManager.GetComponentData<NetData>(net);
            float from = Fixed(first, kind) ?? (laid is float3 before && math.distance(before.xz, first.m_Position.xz) < 0.5f ? before.y : first.m_Position.y);
            float to = Fixed(last, kind) ?? from;
            m_End = new float3(last.m_Position.x, to, last.m_Position.z);
            float limit = 2f * math.max(1f, EntityManager.GetComponentData<NetGeometryData>(net).m_ElevationLimit);
            float2[] along = Along(courses, first.m_Position.xz, last.m_Position.xz);
            for (int i = 0; i < ours.Count; i++) EntityManager.SetComponentData(ours[i], Set(courses[i], math.lerp(from, to, along[i].x), math.lerp(from, to, along[i].y), limit));
        }

        /// <summary>A piece was laid, and the tool goes on from its end: it took the height of the ground under the cursor there, and not that of the track.</summary>
        private void GoOn(float3 end, Entity net)
        {
            NativeList<ControlPoint> points = m_Net.GetControlPoints(out JobHandle wait);
            wait.Complete();
            CompleteDependency();
            for (int i = 0; i < math.max(1, points.Length - 1) && i < points.Length; i++)       // the last one is where the cursor is
            {
                ControlPoint p = points[i];
                if (i == 0 && math.distance(p.m_Position.xz, end.xz) > 0.5f) return;
                TerrainHeightData heights = m_Terrain.GetHeightData(true);
                p.m_Position.y = end.y;
                p.m_Elevation = end.y - TerrainUtils.SampleHeight(ref heights, p.m_Position);
                // beyond what this track allows the tool would move the point and forget what it is joined to
                if (EntityManager.HasComponent<PlaceableNetData>(net)) { Bounds1 may = EntityManager.GetComponentData<PlaceableNetData>(net).m_ElevationRange; p.m_Elevation = math.clamp(p.m_Elevation, may.min, may.max); }
                points[i] = p;
            }
        }

        /// <summary>Where the track in the hand starts and ends; those beside it go the same way. Not when there are several of them (a grid): these are left alone.</summary>
        private static bool Ends(List<NetCourse> courses, out CoursePos first, out CoursePos last)
        {
            first = last = default;
            bool a = false, b = false;
            foreach (NetCourse c in courses)
                foreach (CoursePos p in new[] { c.m_StartPosition, c.m_EndPosition })
                {
                    if ((p.m_Flags & CoursePosFlags.IsParallel) != 0) continue;
                    if ((p.m_Flags & CoursePosFlags.IsGrid) != 0) return false;
                    if ((p.m_Flags & CoursePosFlags.IsFirst) != 0) { if (a && math.distance(first.m_Position.xz, p.m_Position.xz) > 0.05f) return false; first = p; a = true; }
                    if ((p.m_Flags & CoursePosFlags.IsLast) != 0) { if (b && math.distance(last.m_Position.xz, p.m_Position.xz) > 0.05f) return false; last = p; b = true; }
                }
            return a && b;
        }

        /// <summary>The height of the track that this end is joined to.</summary>
        private float? Fixed(CoursePos p, NetData kind)
        {
            Entity e = p.m_Entity;
            if (e == Entity.Null || !EntityManager.Exists(e) || !EntityManager.HasComponent<PrefabRef>(e)) return null;
            Entity prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
            if (!EntityManager.HasComponent<NetData>(prefab) || !NetUtils.CanConnect(kind, EntityManager.GetComponentData<NetData>(prefab))) return null;
            if (EntityManager.HasComponent<Node>(e)) return EntityManager.GetComponentData<Node>(e).m_Position.y;
            if (EntityManager.HasComponent<Edge>(e) && EntityManager.HasComponent<Curve>(e)) return MathUtils.Position(EntityManager.GetComponentData<Curve>(e).m_Bezier, p.m_SplitPosition).y;
            return null;
        }

        /// <summary>How far along the whole way each of them starts and ends, from 0 to 1. A bend may be several of them, one behind the other.</summary>
        private static float2[] Along(List<NetCourse> courses, float2 a, float2 b)
        {
            var r = new float2[courses.Count];
            float2 way = b - a;
            float Near(float2 p) => math.saturate(math.dot(p - a, way) / math.max(0.01f, math.lengthsq(way)));
            for (int i = 0; i < r.Length; i++) r[i] = new float2(Near(courses[i].m_StartPosition.m_Position.xz), Near(courses[i].m_EndPosition.m_Position.xz));
            // from every beginning to its end; of tracks side by side every other one may be the other way round
            for (int i = 0; i < r.Length; i++)
            {
                bool back = Is(courses[i].m_EndPosition, CoursePosFlags.IsFirst);
                if (!back && !Is(courses[i].m_StartPosition, CoursePosFlags.IsFirst)) continue;
                var chain = new List<(int At, bool Back)> { (i, back) };
                CoursePos Far() => chain[chain.Count - 1] is var l && l.Back ? courses[l.At].m_StartPosition : courses[l.At].m_EndPosition;
                while (!Is(Far(), CoursePosFlags.IsLast))
                {
                    float2 end = Far().m_Position.xz;
                    int next = -1;
                    for (int k = 0; k < r.Length && next < 0; k++)
                    {
                        if (chain.Exists(l => l.At == k)) continue;
                        if (math.distance(courses[k].m_StartPosition.m_Position.xz, end) < 0.05f) { next = k; back = false; }
                        else if (math.distance(courses[k].m_EndPosition.m_Position.xz, end) < 0.05f) { next = k; back = true; }
                    }
                    if (next < 0) break;
                    chain.Add((next, back));
                }
                if (!Is(Far(), CoursePosFlags.IsLast)) continue;
                float all = 0f, at = 0f;
                foreach ((int k, _) in chain) all += MathUtils.Length(courses[k].m_Curve.xz);
                foreach ((int k, bool turned) in chain) { float next = at + MathUtils.Length(courses[k].m_Curve.xz) / math.max(0.01f, all); r[k] = turned ? new float2(next, at) : new float2(at, next); at = next; }
            }
            return r;
        }

        private static bool Is(CoursePos p, CoursePosFlags what) => (p.m_Flags & what) != 0;

        private static NetCourse Set(NetCourse c, float from, float to, float limit)
        {
            c.m_StartPosition.m_Position.y = from;
            c.m_EndPosition.m_Position.y = to;
            c.m_Curve.a.y = from;
            c.m_Curve.b.y = math.lerp(from, to, 1f / 3f);
            c.m_Curve.c.y = math.lerp(from, to, 2f / 3f);
            c.m_Curve.d.y = to;
            c.m_StartPosition.m_Elevation = limit;
            c.m_EndPosition.m_Elevation = -limit;
            c.m_StartPosition.m_Flags &= ~CoursePosFlags.FreeHeight;
            c.m_EndPosition.m_Flags &= ~CoursePosFlags.FreeHeight;
            c.m_Length = MathUtils.Length(c.m_Curve);
            return c;
        }
    }
}
