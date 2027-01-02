using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace StationDisplayProto
{
    /// <summary>What the station tool paints with: the game's own overlay, and a note of where something was painted, for the label that keeps clear of it.</summary>
    public readonly struct Paint
    {
        private readonly OverlayRenderSystem.Buffer m_To;
        private readonly List<(Bezier4x3 Way, float Wide)> m_Seen;
        private readonly List<Stroke> m_Kept;

        public struct Stroke { public bool Round; public Color Outline, Fill; public float Line, Wide; public OverlayRenderSystem.StyleFlags Style; public Bezier4x3 Way; public float2 Ends; public float3 At; }

        /// <summary>"seen": null for what the label may cover. "kept": everything is noted there, to be painted once more with Again.</summary>
        public Paint(OverlayRenderSystem.Buffer to, List<(Bezier4x3, float)> seen, List<Stroke> kept = null) { m_To = to; m_Seen = seen; m_Kept = kept; }

        public void Again(Stroke s, float faint)
        {
            Color outline = s.Outline, fill = s.Fill; outline.a *= faint; fill.a *= faint;
            if (s.Round) DrawCircle(outline, fill, s.Line, s.Style, s.Ends, s.At, s.Wide); else DrawCurve(outline, fill, s.Line, s.Style, s.Way, s.Wide, s.Ends);
        }

        /// <summary>The same brush for what moves with the cursor: the label would run about.</summary>
        public Paint Unseen => new Paint(m_To, null);

        public void DrawCurve(Color outline, Color fill, float outlineWidth, OverlayRenderSystem.StyleFlags style, Bezier4x3 way, float wide, float2 round)
        {
            m_To.DrawCurve(outline, fill, outlineWidth, style, way, wide, round);
            m_Seen?.Add((way, wide));
            m_Kept?.Add(new Stroke { Outline = outline, Fill = fill, Line = outlineWidth, Style = style, Way = way, Wide = wide, Ends = round });
        }

        public void DrawCircle(Color outline, Color fill, float outlineWidth, OverlayRenderSystem.StyleFlags style, float2 direction, float3 at, float wide)
        {
            m_To.DrawCircle(outline, fill, outlineWidth, style, direction, at, wide);
            m_Kept?.Add(new Stroke { Round = true, Outline = outline, Fill = fill, Line = outlineWidth, Style = style, Ends = direction, At = at, Wide = wide });
            float3 a = at - new float3(wide / 2f, 0f, 0f), d = at + new float3(wide / 2f, 0f, 0f);
            m_Seen?.Add((new Bezier4x3(a, math.lerp(a, d, 1f / 3f), math.lerp(a, d, 2f / 3f), d), wide));
        }
    }

    /// <summary>The screen in cells, with those marked where something of the preview is to be seen.</summary>
    public sealed class Screened
    {
        public const int Across = 64, Down = 36;
        private const float Piece = 12f;        // metres
        private readonly ulong[] m_Rows = new ulong[Down];
        private readonly char[] m_Text = new char[Down * 16];
        private readonly List<float2> m_Corners = new List<float2>(5);
        private float4x4 m_From;
        private int m_Of;
        private string m_Last = "";

        /// <summary>16 letters for every row from the top, the first cell of a row in the highest bit. It is worked out anew only when something has changed.</summary>
        public string Of(Camera camera, List<(Bezier4x3 Way, float Wide)> painted)
        {
            float4x4 to = math.mul((float4x4)camera.projectionMatrix, (float4x4)camera.worldToCameraMatrix);
            int sum = painted.Count;
            foreach ((Bezier4x3 c, float wide) in painted) sum = unchecked(sum * 31 + (int)math.hash(new float4x4(new float4(c.a, wide), new float4(c.b, 0f), new float4(c.c, 0f), new float4(c.d, 0f))));
            if (sum == m_Of && to.Equals(m_From)) return m_Last;
            m_Of = sum;
            m_From = to;
            Array.Clear(m_Rows, 0, Down);
            foreach ((Bezier4x3 c, float wide) in painted) Add(to, c, wide);
            for (int y = 0, n = 0; y < Down; y++) for (int s = 60; s >= 0; s -= 4) m_Text[n++] = "0123456789abcdef"[(int)(m_Rows[y] >> s & 15UL)];
            return m_Last = new string(m_Text);
        }

        private void Add(float4x4 to, Bezier4x3 c, float wide)
        {
            int pieces = math.clamp((int)math.ceil((math.distance(c.a, c.b) + math.distance(c.b, c.c) + math.distance(c.c, c.d)) / Piece), 2, 64);
            Ends(to, c, 0f, wide, out float4 a0, out float4 a1);
            for (int i = 1; i <= pieces; i++)
            {
                Ends(to, c, (float)i / pieces, wide, out float4 b0, out float4 b1);
                Cut(a0, a1, b1, b0);
                a0 = b0;
                a1 = b1;
            }
        }

        /// <summary>The two edges of the stripe at a place along it, as the camera has them (w: how far in front of it).</summary>
        private static void Ends(float4x4 to, Bezier4x3 c, float t, float wide, out float4 left, out float4 right)
        {
            float3 at = MathUtils.Position(c, t), way = MathUtils.Tangent(c, t);
            if (math.lengthsq(way.xz) < 1e-6f) way = c.d - c.a;
            float2 side = math.normalizesafe(new float2(way.z, -way.x), new float2(1f, 0f)) * (wide / 2f);
            left = math.mul(to, new float4(at - new float3(side.x, 0f, side.y), 1f));
            right = math.mul(to, new float4(at + new float3(side.x, 0f, side.y), 1f));
        }

        /// <summary>The part of this area that is in front of the camera, in cells from the upper left corner.</summary>
        private void Cut(float4 a, float4 b, float4 c, float4 d)
        {
            m_Corners.Clear();
            Edge(a, b);
            Edge(b, c);
            Edge(c, d);
            Edge(d, a);
            for (int i = 2; i < m_Corners.Count; i++) Fill(m_Corners[0], m_Corners[i - 1], m_Corners[i], m_Corners[0]);

            void Edge(float4 from, float4 next)
            {
                const float front = 0.5f;
                if (from.w >= front) Corner(from);
                if (from.w >= front != next.w >= front) Corner(math.lerp(from, next, (front - from.w) / (next.w - from.w)));
            }

            void Corner(float4 v) => m_Corners.Add(new float2((v.x / v.w + 1f) / 2f * Across, (1f - v.y / v.w) / 2f * Down));
        }

        /// <summary>Marks all cells this area comes near to.</summary>
        private void Fill(float2 a, float2 b, float2 c, float2 d)
        {
            const float near = 0.5f;
            float2 low = math.min(math.min(a, b), math.min(c, d)) - near, high = math.max(math.max(a, b), math.max(c, d)) + near;
            int x0 = (int)math.clamp(math.floor(low.x), 0f, Across), x1 = (int)math.clamp(math.ceil(high.x), 0f, Across), y0 = (int)math.clamp(math.floor(low.y), 0f, Down), y1 = (int)math.clamp(math.ceil(high.y), 0f, Down);
            if (x0 >= x1 || y0 >= y1) return;
            float turn = Cross(b - a, c - a) + Cross(c - a, d - a) < 0f ? -1f : 1f;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    var p = new float2(x + 0.5f, y + 0.5f);
                    if (Inside(a, b, p, turn) && Inside(b, c, p, turn) && Inside(c, d, p, turn) && Inside(d, a, p, turn)) m_Rows[y] |= 1UL << (Across - 1 - x);
                }

            bool Inside(float2 from, float2 to, float2 p, float way)
            {
                float2 edge = to - from;
                float length = math.length(edge);
                return length < 1e-3f || Cross(edge, p - from) * way >= -near * (math.abs(edge.x) + math.abs(edge.y));       // any part of the cell counts
            }
        }

        private static float Cross(float2 a, float2 b) => a.x * b.y - a.y * b.x;
    }
}
