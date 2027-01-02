using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Where one or both of two crossing tracks end: the lower station gets a hall with gates beyond its tracks (EndOfLower.cs), the upper one a floor that joins its
    /// platforms there (StationStudio, HighEnd.cs). Either needs the line to stop a little before the end of the track. When there is no place for what would come there,
    /// that station is worked out again as on a track that goes on; which of them it was is remembered, so that not all is worked out twice all the time.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private const int LowerEnd = 1, UpperEnd = 2;

        private bool m_UpperEnds;               // the upper line runs to the end of its track
        private bool m_RoleTurned;              // the track the player has chosen is taken from the second point to the first
        private (string Ja, string En) m_HighLost;

        private (Entity, float, Entity, float, int) m_EndsFor;
        private int m_EndsAt, m_EndsLeft, m_EndsOther;      // when, what may still be tried, and what after that alone: it may go on in a later frame
        private (string Ja, string En) m_NoEnd, m_NoHigh;
        private bool m_EndsHall, m_ByHall;      // it may be different with the hall of the upper station somewhere else
        private (bool Use, float3 At) m_EndsWith, m_EndsSeen;     // the place it was worked out for, and the one the player points at, since when
        private int m_EndsMoved;

        private bool JudgePair(bool afresh)
        {
            m_LowerEnds = m_UpperEnds = false;
            if (!Settings.Wrap && Settings.Building != Building.Classic /* it has no such choice */) { m_NoEnd = m_NoHigh = m_EndLost = m_HighLost = default; return JudgePair(afresh, 0); }
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp);
            bool Same((bool Use, float3 At) o) => o.Use == m_PairUse && (!m_PairUse || math.distancesq(o.At, m_PairHall) < 0.25f);
            if (!Same(m_EndsSeen)) { m_EndsSeen = (m_PairUse, m_PairHall); m_EndsMoved = UnityEngine.Time.frameCount; }
            bool known = now.Equals(m_EndsFor) && UnityEngine.Time.frameCount - m_EndsAt < 900 &&
                (!m_EndsHall || Same(m_EndsWith) || UnityEngine.Time.frameCount - m_EndsMoved < 20);       // not while the hall is being moved
            if (!known) { m_NoEnd = m_NoHigh = default; m_EndsHall = false; m_EndsFor = default; }
            TrackPath.Point a = m_Start, b = m_End;
            int first = m_Lines.Count, ends = known ? m_EndsLeft : Settings.Building == Building.Classic ? UpperEnd : LowerEnd | UpperEnd, other = known ? m_EndsOther : 0;       // what is still to be tried when one of them alone does not come out either
            while (true)
            {
                m_LowerEnds = m_UpperEnds = m_ByHall = false;
                m_EndLost = m_HighLost = default;
                bool fine = false;
                try { fine = JudgePair(afresh, ends); }
                catch (Exception e) when (m_LowerEnds || m_UpperEnds) { Mod.Log.Error(e, $"What comes at the end of crossing tracks could not be worked out at {a.Position}"); }
                if (m_Waiting) return false;
                int had = (m_LowerEnds ? LowerEnd : 0) | (m_UpperEnds ? UpperEnd : 0), lost = had;
                if (fine)
                {
                    if (m_Shape.Cross.Kept.Ending != null) lost &= ~LowerEnd;
                    if (m_Shape.HighEnd) lost &= ~UpperEnd;
                    if ((lost & LowerEnd) != 0) m_NoEnd = m_EndLost;
                    if ((lost & UpperEnd) != 0) m_NoHigh = m_HighLost;
                }
                if (lost == 0) { m_EndsOther = 0; return fine; }
                m_EndsHall |= !fine || m_ByHall;
                if (fine) ends &= ~lost;
                else if (ends == (LowerEnd | UpperEnd))
                {
                    // which of them is to blame is not known; first without the one whose turn it was
                    other = (had & UpperEnd) != 0 && m_Role == Role.Upper ? UpperEnd : (had & LowerEnd) != 0 ? LowerEnd : UpperEnd;
                    ends &= ~other;
                }
                else { ends = other; other = 0; }
                m_EndsFor = now;
                m_EndsAt = UnityEngine.Time.frameCount;
                m_EndsLeft = ends;
                m_EndsOther = other;
                m_EndsWith = (m_PairUse, m_PairHall);
                m_Start = a;
                m_End = b;
                m_Under = null;
                m_Lack = default;
                m_TooLow = false;
                m_PairNote = "";
                m_Lines.RemoveRange(first, m_Lines.Count - first);
            }
        }

        /// <summary>Settles from where to where a station goes whose track ends on one side of the crossing: up to there, with the end last. False: it does not end, or too far away.</summary>
        private bool ToEnd(ref TrackPath.Point from, ref TrackPath.Point to, TrackPath.Point crossing, bool chosen, float reach, float within)
        {
            float near = chosen ? NearEnd : 1f;
            TrackPath.Point end = to, other = from, start = from;
            bool turned = false;
            float To(ref TrackPath.Point p) => m_Path.DeadEnd(ref p, near) ? math.distance(p.Position.xz, crossing.Position.xz) : float.MaxValue;
            float there = To(ref end), back = To(ref other);
            if (back < there)
            {
                end = other;
                start = to;
                turned = true;
                there = back;
            }
            if (there > within) return false;
            to = end;
            if (chosen) m_RoleTurned = turned;
            // as long as it would be if it went on
            from = chosen ? start : m_Path.Walk(crossing, turned, math.max(reach, math.min(2f * reach, Settings.Longest) - there));
            return true;
        }

        /// <summary>Is there room for the floor between the upper platforms beyond the end of their tracks? With a single platform there is nothing to join.</summary>
        private bool HighEndFree(Alignment line, Layout plan)
        {
            m_HighLost = default;
            if (!ModernStation.HighEndFits(plan)) return false;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) { m_HighLost = ("地面の高さがまだ分かりません", En("the height of the ground is not known yet")); return false; }
            var spec = new StationSpec { From = line.Z0, To = line.Z1, Track = line, Plan = plan, HighEnd = true };
            System.Numerics.Vector2 wide = ModernStation.HighEndSides(spec);
            var sides = new float2(wide.X - 0.5f, wide.Y + 0.5f);
            int n = (int)math.ceil((sides.y - sides.x) / 1.5f);
            List<float3> places = Floor(0.5f, ModernStation.HighEndDeep + 1f);
            List<float3> Floor(float from, float to)
            {
                var r = new List<float3>();
                for (float u = from; u < to; u += 1f)
                    for (int i = 0; i <= n; i++) r.Add(F(StationShape.ToMap(line, ModernStation.HighEndPlace(spec, u, math.lerp(sides.x, sides.y, (float)i / n), 0f))));
                return r;
            }
            Bounds3 land = TerrainUtils.GetBounds(ref heights);
            foreach (float3 p in places)
            {
                if (p.x < land.min.x + 8f || p.z < land.min.z + 8f || p.x > land.max.x - 8f || p.z > land.max.z - 8f) { m_HighLost = ("マップの端に近すぎます", En("the edge of the map is too close")); return false; }
                if (TerrainUtils.SampleHeight(ref heights, p) > p.y + Viaduct.Under - 0.3f) { m_HighLost = ("線路の先の地面が高すぎます", En("the ground beyond the end of the tracks is too high")); return false; }
            }
            List<float3> beside = Floor(0.5f - ModernStation.HeadGap, 0.5f);       // the last of the platforms; the tracks end there
            if (m_Lowers.Count > 0)
            {
                var its = new Survey(m_Lowers[0].Line);
                foreach (float3 p in places) if (Crossing.On(m_Lowers[0], its, new V3(p.x, p.y, p.z), 1.5f, out _)) { m_HighLost = ("下の駅の真上になります", En("it would be right above the lower station")); return false; }
            }
            Site.Thing thing = m_Site.At(places), near = m_Site.At(beside);
            if (thing == Site.Thing.Nothing && near != Site.Thing.Track) thing = near;
            switch (thing)
            {
                case Site.Thing.Track: m_HighLost = ("線路が駅の先まで続いています。駅に入る線路の端をそろえてください", En("a track extends beyond the station. Line up the ends of all the tracks entering the station")); return false;
                case Site.Thing.Road: m_HighLost = ("道路が近すぎます", En("a road is too close")); return false;
                case Site.Thing.Building: m_HighLost = ("建物が近すぎます", En("a building is too close")); return false;
            }
            return true;
        }
    }
}
