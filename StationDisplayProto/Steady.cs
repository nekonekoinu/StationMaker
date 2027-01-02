using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace StationDisplayProto
{
    // While the end follows the cursor it is shown what comes after the click, not less. A station on two crossing tracks takes too long for every step of the
    // cursor, so that the end it is shown for stays a little behind: until what there is now has been worked out, and the longer that took the longer. Up to 0.99.19
    // only the chosen track was looked at meanwhile: a large hall that fits beside the crossing was refused (red) until the click.
    public sealed partial class StationToolSystem
    {
        private const float Breath = 5f, MostBehind = 0.5f, Patience = 1.5f, MostPatience = 6f, StaysRed = 0.4f;     // times as long as it took; seconds; seconds for one that is not ready, at first and at most; seconds
        private static readonly Color s_Unsure = new Color(1f, 1f, 1f, .3f);

        private bool m_Paired;              // what is shown was looked at together with a track that crosses
        private TrackPath.Point m_CursorEnd;    // at the cursor
        private TrackPath.Point m_KeptEnd;      // of the picture below
        private bool m_KeptBad, m_WasWaiting;   // something in it was red; the last judgement was not finished
        private float m_WaitingSince, m_UnderSince, m_TakenAt, m_Spent, m_Patience = Patience;
        private readonly List<Paint.Stroke> m_Kept = new List<Paint.Stroke>();       // the last picture that was finished
        private readonly List<Line> m_Said = new List<Line>();                      // and what was told at the cursor then
        private string m_PlanKept = "", m_NotesKept = "";

        /// <summary>The end stays where it is for now, although the cursor is somewhere else.</summary>
        private bool Behind(TrackPath.Point at)
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (Differs(at, m_CursorEnd)) { m_CursorEnd = at; m_UnderSince = now; }
            if (!m_Paired || m_End.Edge == Entity.Null || m_Verdict.Count == 0) return false;
            if (m_Waiting) return now - m_TakenAt < m_Patience && now - m_UnderSince < RestFor;
            return now - m_JudgedTime < math.min(m_Spent * Breath, MostBehind) && now - m_UnderSince < RestFor;
        }

        private static Color White(Color c) => c.r > c.g + 0.25f && c.r > c.b + 0.25f ? new Color(1f, 1f, 1f, c.a) : c;       // of what is red

        private static bool Differs(TrackPath.Point a, TrackPath.Point b) => a.Edge != b.Edge || math.abs(a.T - b.T) > 1e-5f;

        /// <summary>Beside the track, or over the panel: the end still comes to where the cursor left it.</summary>
        private void CatchUp()
        {
            if (m_Fixed || m_End.Edge == Entity.Null || m_CursorEnd.Edge == Entity.Null || !Differs(m_CursorEnd, m_End)) return;
            if (m_Path.Check(m_CursorEnd.Edge) != TrackPath.Kind.Fine) { m_CursorEnd = m_End; return; }
            if (!Behind(m_CursorEnd)) Take(m_CursorEnd);
        }

        /// <summary>After a judgement: what there is now is worked out, or takes longer.</summary>
        private void Finished()
        {
            if (m_Waiting && !m_WasWaiting) m_WaitingSince = UnityEngine.Time.realtimeSinceStartup;
            m_WasWaiting = m_Waiting;
            if (m_Waiting) return;
            m_Patience = Patience;
            m_KeptEnd = m_End;
            m_KeptBad = !m_Allowed || m_Across.Count > 0 && !m_AcrossGood || m_AcrossNot.Count > 0;
        }

        private void Take(TrackPath.Point end) { if (m_Waiting) m_Patience = math.min(m_Patience * 2f, MostPatience); m_End = end; m_Shape = null; m_TakenAt = UnityEngine.Time.realtimeSinceStartup; m_Spent = 0f; }

        /// <summary>It is not known for a while whether the red of the last picture still holds.</summary>
        private bool Unsure => m_Waiting && m_KeptBad && UnityEngine.Time.realtimeSinceStartup - m_WaitingSince > StaysRed;

        private void ForgetKept() { m_Paired = m_Waiting = m_WasWaiting = m_Looking = false; m_Judged = default; m_NoPairFor = default; m_Patience = Patience; m_KeptEnd = default; m_CursorEnd = default; m_Kept.Clear(); m_Said.Clear(); m_PlanKept = m_NotesKept = ""; }

        /// <summary>The last picture, fainter, as long as the next one is worked out; what was red in it turns white when that takes longer.</summary>
        private bool DrawKept(Paint buffer)
        {
            if (!m_Waiting || m_Kept.Count == 0) return false;
            bool white = Unsure;
            foreach (Paint.Stroke s in m_Kept) { Paint.Stroke k = s; if (white) { k.Outline = White(k.Outline); k.Fill = White(k.Fill); } buffer.Again(k, 0.6f); }
            return true;
        }
    }
}
