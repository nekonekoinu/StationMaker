using System;
using System.Collections.Generic;
using Game.Areas;
using Game.Buildings;
using Game.Common;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>
    /// The platforms and the squares of a station are areas, which the game cuts into triangles wherever the station stands. Now and then it finds none, because of how the numbers are rounded at just
    /// that place on the map, and then nobody can get to a platform. Only such areas are touched here: they get an outline with fewer corners, or one that begins elsewhere, with which the game does
    /// find triangles.
    /// </summary>
    public sealed class FloorCheck
    {
        private readonly EntityManager m_Entities;

        /// <summary>What was tried for an area: the game may round otherwise than this does, so that it gets another outline each time, but not for ever.</summary>
        private sealed class Tried { public Node[] First, Given; public int Tries; public bool Lost; }

        private readonly Dictionary<Entity, Tried> m_Tried = new Dictionary<Entity, Tried>();
        private const int Most = 8;

        public FloorCheck(EntityManager entities) { m_Entities = entities; }

        public void Forget() => m_Tried.Clear();

        /// <summary>How many areas of this building have a surface again. "with": the buildings that go with it.</summary>
        public int Mend(Entity building, string name, IEnumerable<Entity> with)
        {
            if (!m_Entities.HasBuffer<SubArea>(building)) return 0;
            var empty = new List<Entity>();
            DynamicBuffer<SubArea> areas = m_Entities.GetBuffer<SubArea>(building, true);
            for (int i = 0; i < areas.Length; i++) if (IsEmpty(areas[i].m_Area)) empty.Add(areas[i].m_Area);
            int mended = 0;
            foreach (Entity area in empty)
            {
                Node[] now = m_Entities.GetBuffer<Node>(area, true).AsNativeArray().ToArray();
                // moved since, or another area with the same number: from the beginning
                if (!m_Tried.TryGetValue(area, out Tried t) || !Same(now, t.Given)) m_Tried[area] = t = new Tried { First = now, Given = now };
                if (t.Lost) continue;
                if (t.Tries < Most && Another(area, t))
                {
                    m_Entities.AddComponent<Updated>(area); mended++;
                    Mod.Log.Info($"{name}: the game had found no surface for an area with {t.First.Length} corners; with {t.Given.Length} it does" + (t.Tries > 1 ? $" (outline {t.Tries})" : ""));
                }
                else { t.Lost = true; Put(m_Entities.GetBuffer<Node>(area), t.First); t.Given = t.First; Mod.Log.Warn($"{name}: the game finds no surface for an area with {t.First.Length} corners, so nobody can walk there; building the station anew a little farther on may help"); }
            }
            if (mended == 0) return 0;
            // the ways a building itself is made of are joined to a surface only when the building has changed, those of nets by themselves
            var join = new List<Entity>(with) { building };
            if (m_Entities.HasBuffer<InstalledUpgrade>(building)) foreach (InstalledUpgrade u in m_Entities.GetBuffer<InstalledUpgrade>(building, true)) join.Add(u.m_Upgrade);
            // and its stops and doors, with the lines that call there, to the nearest way, when they have changed
            foreach (Entity e in join.ToArray()) if (m_Entities.HasBuffer<Game.Objects.SubObject>(e)) foreach (Game.Objects.SubObject o in m_Entities.GetBuffer<Game.Objects.SubObject>(e, true))
                if (m_Entities.HasBuffer<Game.Routes.ConnectedRoute>(o.m_SubObject) || m_Entities.HasComponent<Game.Routes.AccessLane>(o.m_SubObject)) join.Add(o.m_SubObject);
            foreach (Entity e in join) if (m_Entities.Exists(e) && !m_Entities.HasComponent<Deleted>(e) && !m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
            return mended;
        }

        /// <summary>Seen from above, as the game cuts it: the heights may follow the ground.</summary>
        private static bool Same(Node[] a, Node[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (math.distancesq(a[i].m_Position.xz, b[i].m_Position.xz) > 1e-6f) return false;
            return true;
        }

        private bool IsEmpty(Entity area)
        {
            if (!m_Entities.HasComponent<Area>(area) || !m_Entities.HasBuffer<Node>(area) || !m_Entities.HasBuffer<Triangle>(area)) return false;
            if (m_Entities.HasComponent<Deleted>(area) || m_Entities.HasComponent<Temp>(area) || m_Entities.HasComponent<Updated>(area)) return false;
            AreaFlags f = m_Entities.GetComponentData<Area>(area).m_Flags;
            return (f & (AreaFlags.Complete | AreaFlags.NoTriangles | AreaFlags.Slave)) == (AreaFlags.Complete | AreaFlags.NoTriangles)
                && m_Entities.GetBuffer<Triangle>(area, true).Length == 0 && m_Entities.GetBuffer<Node>(area, true).Length >= 3;
        }

        /// <summary>The next outline the game should find triangles for; those given before did not do. False: there is none.</summary>
        private bool Another(Entity area, Tried t)
        {
            DynamicBuffer<Node> nodes = m_Entities.GetBuffer<Node>(area);
            DynamicBuffer<Triangle> triangles = m_Entities.GetBuffer<Triangle>(area);
            int skip = t.Tries++;
            foreach (Node[] outline in Outlines(t.First))
            {
                Put(nodes, outline);
                if (!Cut(nodes, triangles) || skip-- > 0) continue;
                t.Given = outline;
                return true;
            }
            triangles.Clear();
            return false;       // the first one is put back
        }

        private static void Put(DynamicBuffer<Node> nodes, Node[] outline) { nodes.Clear(); foreach (Node n in outline) nodes.Add(n); }

        /// <summary>With fewer corners, and begun with each of them; no outline twice.</summary>
        private static IEnumerable<Node[]> Outlines(Node[] all)
        {
            float3 first = all[0].m_Position;        // near to zero the numbers are finer
            V3[] outline = Array.ConvertAll(all, n => { float3 p = n.m_Position - first; return new V3(p.x, p.y, p.z); });
            int before = -1;
            foreach (float off in new[] { 0.02f, 0.05f, 0.1f })
            {
                int[] kept = Corners.Needed(outline, off);
                if (kept.Length < 3 || kept.Length == before) continue;
                before = kept.Length;
                // not one after the other: with the next corner it may go wrong the same way
                for (int k = 0, step = Step(kept.Length); k < kept.Length; k++) { var r = new Node[kept.Length]; for (int i = 0; i < r.Length; i++) r[i] = all[kept[(i + k * step) % r.Length]]; yield return r; }
            }
        }

        /// <summary>About a third of them, and such that each comes once.</summary>
        private static int Step(int n)
        {
            int Common(int a, int b) => b == 0 ? a : Common(b, a % b);
            int s = math.max(1, n / 3); while (Common(n, s) != 1) s++; return s;
        }

        /// <summary>The same the game does with an area that has changed.</summary>
        private static bool Cut(DynamicBuffer<Node> nodes, DynamicBuffer<Triangle> triangles)
        {
            bool left = GeometrySystem.Area(nodes) > 0f;
            var inner = new NativeArray<float3>(nodes.Length, Allocator.Temp);
            NativeArray<Colossal.Mathematics.Bounds2> edges = default;
            try
            {
                for (int i = 0; i < nodes.Length; i++) inner[i] = AreaUtils.GetExpandedNode(nodes, i, -0.1f, true, left);
                int depth = 0;
                if (nodes.Length > 20) GeometrySystem.BuildEdgeBounds(nodes, inner, out edges, out depth);
                GeometrySystem.Triangulate(inner, triangles, edges, depth, left);
                return triangles.Length > 0;
            }
            finally { if (edges.IsCreated) edges.Dispose(); inner.Dispose(); }
        }
    }
}
