using System;
using System.Collections.Generic;
using Game.Rendering;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// The wings of a grand hall have three doors each at their ends. Where a street passes there, they are ways in like those in the front (ClassicForm.EndDoor): with a square from
    /// their steps to the street. Nothing is asked of the player, and nothing is said where there is no street: the doors are only looks then.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private readonly List<(float3 From, float3 To)> m_WingSquares = new List<(float3, float3)>();        // of the station shown, in strips
        private (string Name, int Frame) m_WingsFor;
        private ClassicForm m_WingsFound;

        /// <summary>The same hall with the doors that have a street before them; null = none has.</summary>
        private ClassicForm WingDoors(StationShape shape)
        {
            ClassicForm c = shape.Dress?.Classic;
            if (c == null || !c.Grand || !c.Wings || m_Role == Role.Lower || !shape.Works || shape.Sections.FindAll(o => !o.Bare).Count > 1) { m_WingSquares.Clear(); m_WingsFor = default; return null; }
            if (m_WingsFor.Name == shape.Name && UnityEngine.Time.frameCount - m_WingsFor.Frame < 60) return m_WingsFound;
            using var took_ = Timing.Of("wing doors");
            m_WingSquares.Clear();
            m_WingsFound = null;
            m_WingsFor = (shape.Name, UnityEngine.Time.frameCount);
            TerrainHeightData heights = m_Terrain.GetHeightData();
            var ways = new Walkways(shape);
            if (!heights.isCreated || ways.HallAt(0f, 0f) == null) return null;
            ClassicForm.EndDoor right = c.HasEnd(1) ? WingDoor(shape, ways, c, 1, ref heights) : null, left = c.HasEnd(-1) ? WingDoor(shape, ways, c, -1, ref heights) : null;
            if (right != null || left != null) m_WingsFound = c.WithEnds(right, left);
            return m_WingsFound;
        }

        private ClassicForm.EndDoor WingDoor(StationShape shape, Walkways ways, ClassicForm c, int g, ref TerrainHeightData heights)
        {
            const float wide = ClassicForm.EndDoor.Wide + 0.3f;
            float3 On(float x, float z) => F(ways.HallAt(g * x, c.GateMid + z).Value);
            float floor = On(c.Half, 0f).y, street = 0f, foot = 0f;
            for (int i = 0; i < 2; i++)         // how far the steps go depends on the ground there
            {
                foot = c.Half + ClassicForm.EndDoor.FootOf(street);
                float sum = 0f, low = float.MaxValue, high = float.MinValue;
                int n = 0;
                for (float x = 0.4f; x <= ClassicForm.EndDoor.Least; x += 1f) for (float z = -7f; z <= 7f; z += 3.5f)
                {
                    float h = TerrainUtils.SampleHeight(ref heights, On(foot + x, z)) - floor;
                    sum += h; n++; low = math.min(low, h); high = math.max(high, h);
                }
                if (high - low > 1f || sum / n > 0.15f || sum / n < ClassicForm.EndDoor.Lowest) return null;
                street = math.min(0f, sum / n);
            }
            foot = c.Half + ClassicForm.EndDoor.FootOf(street);
            // mostly there is nothing at all: no street to go to
            const int columns = 11;
            float begin = c.Half + 0.3f, far = foot + ClassicForm.EndDoor.Most;
            float Z(int i) => wide * (i * 2f / (columns - 1) - 1f);
            float3 Low(float x, float z) { float3 p = On(x, z); p.y = floor + street; return p; }
            var places = new List<float3>();
            for (int i = 0; i < columns; i += 2) for (float x = begin; x < far + 1.5f; x += 1.5f) places.Add(Low(x, Z(i)));
            if (m_Site.At(places) == Site.Thing.Nothing) return null;
            // how far it is to the street, all along the width of the square: it may run past aslant. Nothing else may come before it
            float[] First(Func<int, float> from, float step, int n)
            {
                places.Clear();
                for (int i = 0; i < columns; i++) for (int k = 0; k < n; k++) places.Add(Low(from(i) + k * step, Z(i)));
                Site.Thing[] found = m_Site.Streets(places);
                var r = new float[columns];
                for (int i = 0; i < columns; i++)
                {
                    int k = 0;
                    while (k < n && found[i * n + k] == Site.Thing.Nothing) k++;
                    if (k == n || found[i * n + k] != Site.Thing.Road) return null;
                    r[i] = from(i) + k * step;
                }
                return r;
            }
            float[] rough = First(i => begin, 1f, (int)math.ceil(far + 1f - begin) + 1), edge = rough == null ? null : First(i => rough[i] - 1f, 0.2f, 7);
            if (edge == null) return null;
            // a straight line that is nowhere in the street
            float slant = (edge[columns - 1] - edge[0]) / (2f * wide), at = float.MaxValue;
            for (int i = 0; i < columns; i++) at = math.min(at, edge[i] - slant * Z(i));
            at -= foot + 0.2f;
            float reach = at - slant * ClassicForm.EndDoor.Wide, inner = at + slant * ClassicForm.EndDoor.Wide;
            // the game joins a path to a street that is nearly across it, and there has to be one where people come out
            const int mid = columns / 2;
            if (math.abs(slant) > 0.8f || math.abs(edge[mid + 2] - edge[mid - 2]) > 0.85f * (Z(mid + 2) - Z(mid - 2)) || edge[mid] - foot - at > 1f) return null;
            if (!ClassicForm.EndDoor.Fits(reach) || !ClassicForm.EndDoor.Fits(inner)) return null;
            // the ground is even up to there, nothing else is on it, and no other station
            places.Clear();
            for (int i = 0; i < columns; i++) for (float x = begin; x < foot + at + slant * Z(i) - 0.05f; x += i == 0 || i == columns - 1 ? 0.5f : 1.4f) places.Add(Low(x, Z(i)));      // close together at the sides: a corner of a building may come in there
            for (int i = 0; i < columns; i++) places.Add(Low(foot + at + slant * Z(i) - 0.05f, Z(i)));
            for (int i = 0; i < columns; i++) for (float x = foot + 0.4f, to = foot + at + slant * Z(i); x < to; x += 1.4f) { float3 p = Low(x, Z(i)); if (math.abs(TerrainUtils.SampleHeight(ref heights, p) - p.y) > 1f) return null; }
            if (m_Site.At(places) != Site.Thing.Nothing) return null;
            foreach (StationShape o in Near(shape.Line, 60f)) foreach (float3 p in places) if (m_Footings[o.Key].Covers(N(p), 0.3f)) return null;
            for (int i = 0; i < Strips; i++)
            {
                float z = ClassicForm.EndDoor.Wide * ((i * 2f + 1f) / Strips - 1f);
                m_WingSquares.Add((Low(c.Half, z), Low(foot + at + slant * z, z)));
            }
            return new ClassicForm.EndDoor(street, reach, inner);
        }

        private const int Strips = 5;       // that a square is drawn in: its end may be aslant

        private void DrawWings(Paint buffer)
        {
            if (m_Shape.Dress?.Classic?.HasDoors != true) return;
            Color color = m_Allowed ? s_Square : Bad;
            foreach ((float3 a, float3 b) in m_WingSquares) buffer.DrawCurve(color, color, 0f, OverlayRenderSystem.StyleFlags.Projected, new Colossal.Mathematics.Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), ClassicForm.EndDoor.Wide * 2f / Strips, default);
        }
    }
}
