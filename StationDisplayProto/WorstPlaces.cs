using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using static StationDisplayProto.Chinese;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>
    /// The line of a station from the tracks between two points, and the places on it that are in the way of one: where it is too tight or too steep, or where
    /// its tracks could not be made out. They are drawn in dark red across all tracks, and everything else in a fainter red than usual.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private static readonly Color s_BadFull = new Color(1f, .25f, .2f, .5f), s_BadHallFull = new Color(1f, .25f, .2f, .3f), s_BadFaint = new Color(1f, .45f, .4f, .16f), s_Worst = new Color(.8f, 0f, 0f, .95f);

        private readonly List<(float From, float To)> m_Worst = new List<(float, float)>();
        private Alignment m_WorstLine;
        private float m_WorstHalf;

        private Color Bad => m_Worst.Count > 0 ? s_BadFaint : s_BadFull;
        private Color BadHall => m_Worst.Count > 0 ? s_BadFaint : s_BadHallFull;

        /// <summary>The curves of the way found, made smooth where two of them do not quite fit, see Easing.</summary>
        private List<V3> Points()
        {
            var points = new List<V3>(m_Way.Count * 4);
            foreach (Bezier4x3 c in m_Way) { points.Add(N(c.a)); points.Add(N(c.b)); points.Add(N(c.c)); points.Add(N(c.d)); }
            m_Eased = Easing.Ease(points);
            return points;
        }

        private int m_Eased;        // for the log

        private void ShowWorst(Alignment line, float half, List<(float From, float To)> places)
        {
            if (places.Count == 0) return;
            m_Worst.Clear();
            m_Worst.AddRange(places);
            m_WorstLine = line;
            m_WorstHalf = half;
        }

        /// <summary>Where the first of them is, as seen from the nearer end; the start is the one the player clicked first.</summary>
        private void TellWorst()
        {
            if (m_Worst.Count == 0) return;
            (float from, float to) = m_Worst[0];
            FromEnd(from, to, out bool end, out float near, out float far);
            int more = m_Worst.Count - 1;
            string place = Mod.Japanese ? $"{(end ? "終点" : "始点")}から {near:0}〜{far:0} m" : end ? En($"{near:0} to {far:0} m from the end") : En($"{near:0} to {far:0} m from the start");
            Tell($"直す必要がある所を、濃い赤で示しています（{place}{(more > 0 ? $"、ほか {more} か所" : "")}）", En($"Dark red shows what needs to be fixed ({place}{(more > 0 ? En($", and {more} more") : "")})"), TooltipColor.Error);
        }

        private void FromEnd(float from, float to, out bool end, out float near, out float far)
        {
            Alignment line = m_WorstLine;
            bool second = (from + to) / 2f > line.Mid;
            near = math.max(0f, second ? line.Z1 - to : from - line.Z0);
            far = second ? line.Z1 - from : to - line.Z0;
            end = second != m_Turned;
        }

        /// <summary>Is a platform between two tracks too narrow somewhere, as those come together there? Then the place is shown.</summary>
        private void CheckThin(Alignment line, Layout plan, float half)
        {
            foreach (Layout.Platform p in plan.Platforms)
            {
                List<(float A, float C)> thin = plan.Thin(p, Layout.Thinnest);
                if (thin.Count == 0) continue;
                float least = float.MaxValue;
                foreach ((float a, float c) in thin) for (float z = a; z <= c; z += 1f) least = math.min(least, plan.WidthAt(p, z));
                float gap = math.max(0f, least + 2f * Layout.TrackToEdge);
                Refuse($"ホームをはさむ線路の間隔が、狭い所で {gap:0.0} m しかありません（{Survey.LeastGap:0.0} m 以上必要）。駅を短くするか、線路を離してください", En($"The tracks on either side of a platform are only {gap:0.0} m apart at their closest (at least {Survey.LeastGap:0.0} m needed). Make the station shorter, or move the tracks farther apart"));
                if (m_Worst.Count == 0) { ShowWorst(line, half, thin); TellWorst(); }
                return;
            }
        }

        /// <summary>The tracks between the two points could not be followed from one end to the other.</summary>
        private void TellUnread(Survey survey, float own)
        {
            if (float.IsNaN(survey.Lost)) { Tell("線路の並びを読み取れませんでした。位置をずらしてください", En("Could not work out the track layout here; try a slightly different place"), TooltipColor.Error); return; }
            Alignment line = survey.Line;
            ShowWorst(line, math.max(2f, own) + 1.5f, new List<(float, float)> { (math.max(line.Z0, survey.Lost - 5f), math.min(line.Z1, survey.Lost + 5f)) });
            FromEnd(survey.Lost, survey.Lost, out bool end, out float near, out _);
            string place = Mod.Japanese ? $"{(end ? "終点" : "始点")}から約 {near:0} m" : end ? En($"about {near:0} m from the end") : En($"about {near:0} m from the start");
            Tell($"濃い赤の所（{place}）で、線路の並びを読み取れませんでした。線路のつなぎ目が、横や上下にずれていないか確かめてください", En($"The track layout could not be read in the dark red area ({place}). Check that the track nodes line up both horizontally and vertically"), TooltipColor.Error);
        }

        private void DrawWorst(OverlayRenderSystem.Buffer buffer)
        {
            if (m_WorstLine == null) return;
            foreach ((float from, float to) in m_Worst)
            {
                Stripe(buffer, 0f, from, to, m_WorstHalf * 2f);
                // its two ends, a little wider than the tracks
                foreach (float z in new[] { from, to })
                {
                    float3 a = F(StationShape.ToMap(m_WorstLine, m_WorstLine.Map(new V3(-m_WorstHalf - 4f, 0f, z)))), b = F(StationShape.ToMap(m_WorstLine, m_WorstLine.Map(new V3(m_WorstHalf + 4f, 0f, z))));
                    Line3(buffer, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), 0.8f);
                }
            }
        }

        private void Stripe(OverlayRenderSystem.Buffer buffer, float x, float from, float to, float width)
        {
            List<V3> p = StationShape.Beside(m_WorstLine, x, from, to);
            for (int i = 0; i < p.Count; i += 4) Line3(buffer, new Bezier4x3(F(p[i]), F(p[i + 1]), F(p[i + 2]), F(p[i + 3])), width);
        }

        private void Line3(OverlayRenderSystem.Buffer buffer, Bezier4x3 c, float width)
        {
            const float over = 1f;      // clear of the platforms, which are drawn half a metre up
            bool high = Raised || High(c.a) || High(c.d);
            if (high) { c.a.y += over; c.b.y += over; c.c.y += over; c.d.y += over; }
            buffer.DrawCurve(s_Worst, s_Worst, 0f, high ? 0 : OverlayRenderSystem.StyleFlags.Projected, c, width, default);
        }
    }
}
