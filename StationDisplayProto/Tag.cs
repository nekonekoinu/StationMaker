using Colossal.Mathematics;
using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Mathematics;
using UnityEngine;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;
using StationStudio;

namespace StationDisplayProto
{
    // What the station would be and why it cannot be built, beside its preview (Tag in StationDisplayProto.ui.js). The game's own tips are gone as long as the
    // cursor is over the menu, just when the settings are changed; many players did not notice the reasons at the right edge of the menu.
    public sealed partial class StationToolSystem
    {
        private float3 m_TagAt;
        private bool m_TagSet;      // for the end that is chosen now
        private readonly List<(Bezier4x3 Way, float Wide)> m_Painted = new List<(Bezier4x3, float)>();     // the preview as it is drawn now
        private readonly Screened m_Screened = new Screened();

        private const int MostTold = 12;
        private int m_TagsTold;
        private bool m_NoCameraTold;

        /// <summary>The one the player looks through; another mod may have taken the mark off it that Camera.main goes by.</summary>
        private Camera Eyes { get { Camera c = World.GetExistingSystemManaged<Game.Rendering.CameraUpdateSystem>()?.activeCamera; return c != null ? c : Camera.main; } }

        /// <summary>Where the label came to lie on the screen: "left top width height; more about it", in pixels. For the log and the tests.</summary>
        public string TagWhere { get; private set; } = "";

        /// <summary>From the panel, once for every label.</summary>
        public void TagSeen(string where) { TagWhere = where; if (m_TagsTold >= MostTold) return; m_TagsTold++; Mod.Log.Info($"The label beside the preview: {where}"); }

        /// <summary>The place on the screen it is about: "across down away", the first two from 0 to 1, the last 1 when the place itself is out of sight. Empty: nothing to tell yet.</summary>
        public string TagAt
        {
            get
            {
                Camera camera = Eyes;
                if (!InUse || !m_HasStart || !m_Fixed) { m_TagSet = false; m_Painted.Clear(); return ""; }
                if (camera == null && !m_NoCameraTold) { m_NoCameraTold = true; Mod.Log.Info("The label beside the preview: none, as there is no camera"); }
                if (m_Verdict.Count == 0 || camera == null) return "";
                if (!m_Waiting || !m_TagSet) { m_TagAt = PlaceOfTag(); m_TagSet = true; }      // while it is being worked out there is no station to go by
                Vector3 p = camera.WorldToScreenPoint(m_TagAt);
                float x = p.x / Screen.width, y = 1f - p.y / Screen.height;
                bool behind = p.z <= 0f;
                if (behind) { x = 0.5f; y = 1f; }
                float left = math.saturate(x), down = math.saturate(y);
                return string.Format(CultureInfo.InvariantCulture, "{0:0.####} {1:0.####} {2}", left, down, behind || left != x || down != y ? 1 : 0);
            }
        }

        /// <summary>Where the preview is on the screen (see Screened): the label goes beside it. It is told together with TagAt, so that the two never differ.</summary>
        public string TagClear
        {
            get
            {
                Camera camera = Eyes;
                return !InUse || !m_HasStart || !m_Fixed || m_Verdict.Count == 0 || camera == null ? "" : m_Screened.Of(camera, m_Painted);
            }
        }

        /// <summary>Kind and height, length and platforms, trains: three lines for the cursor, out of the overview in the panel.</summary>
        private IEnumerable<string> Brief()
        {
            string Of(string key) { foreach (string l in m_Plan.Split('\n')) if (l.StartsWith(key + "\t")) return l.Substring(key.Length + 1); return ""; }
            yield return Of("PlanKind");
            yield return Mod.Japanese ? $"長さ {Of("PlanLength")}　ホーム {Of("PlanPlatforms")}" : En($"Length {Of("PlanLength")}, platforms {Of("PlanPlatforms")}");
            yield return Mod.Japanese ? $"収まる列車　{Of("PlanTrains")}" : En($"Trains that fit: {Of("PlanTrains")}");
        }

        /// <summary>The place that is wrong, else the middle of the station.</summary>
        private float3 PlaceOfTag()
        {
            if (!m_Allowed)
            {
                if (m_Worst.Count > 0 && m_WorstLine != null) return F(StationShape.ToMap(m_WorstLine, m_WorstLine.Map(new V3(0f, 0f, (m_Worst[0].From + m_Worst[0].To) / 2f))));
                if (m_NoRoom.Count > 0) return math.lerp(m_NoRoom[0].A, m_NoRoom[0].B, 0.5f);
            }
            if (m_Shape != null) return PlaceOf(0f);
            if (m_Way.Count > 0) return MathUtils.Position(m_Way[m_Way.Count / 2], m_Way.Count % 2 == 0 ? 0f : 0.5f);
            return math.lerp(m_Start.Position, m_End.Position, 0.5f);
        }
    }
}
