using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Stations where the tracks end: the hall stands across their end, and people walk to the trains without a step. One of the two
    /// points has to be at the end of the track. Where there is no room for such a hall, or the player does not want it, the station
    /// gets a hall over the tracks as everywhere else.
    /// </summary>
    public partial class StationToolSystem
    {
        private const float NearEnd = 25f;      // a click this near to the end of the track means the end

        private bool m_Head;                    // the station shown has its hall at the end of the tracks
        private bool m_Turned;                  // and it runs from the second point to the first
        private bool m_AtEnd;                   // the tracks end here, whatever the station looks like
        private (string Ja, string En) m_NoHead;

        /// <summary>For the panel. 0: the tracks go on, 1: the hall is at their end, 2: the player wants it over the tracks, 3: there is no room at the end.</summary>
        public int AtHead => !m_HasStart || !m_AtEnd ? 0 : m_Head ? 1 : Settings.Terminus ? 3 : 2;

        /// <summary>The place of the first hall is settled: by a click, or because it is at the end of the tracks.</summary>
        private bool FirstSet => m_HasHall || m_Head;

        /// <summary>Works the station out, as a terminus when it can be one.</summary>
        private void Judge(bool afresh)
        {
            m_Head = m_Turned = false;
            m_NoHead = default;
            if (Settings.Building.Station is string whole) { JudgeGuest(m_Start, m_End, whole); return; }
            (string Ja, string En) noHouse = default;
            m_Ahead = Settings.Building == Building.Classic ? Settings.Classic.Ahead : Houses.Of(Recipe.Get(Settings.Look), out noHouse);
            int first = m_Lines.Count;
            TrackPath.Point a = m_Start, b = m_End;
            m_AtEnd = m_Path.DeadEnd(ref b, NearEnd) || (m_Turned = m_Path.DeadEnd(ref a, NearEnd));
            if (m_AtEnd && Settings.Terminus && Settings.Building.Can(Form.Head))
            {
                try { if (m_Turned ? Judge(afresh, b, a, true) : Judge(afresh, a, b, true)) return; }
                catch (Exception e) when (m_More.Count == 0 && float.IsNaN(m_Trying))
                {
                    if (m_NoHeadTold != m_End.Position.x) Mod.Log.Error(e, $"No terminus could be worked out from {m_Start.Position} to {m_End.Position}");
                    m_NoHeadTold = m_End.Position.x;
                    m_NoHead = ("MOD の内部エラー", En("an internal error in the mod"));
                }
                m_Lines.RemoveRange(first, m_Lines.Count - first);
            }
            m_Head = m_Turned = false;
            m_Site.Extra = HallExtra;
            Judge(afresh, m_Start, m_End, false);
            if (noHouse.Ja != null) Refuse(noHouse.Ja, En("Not possible: ") + noHouse.En);
            else if (OwnHouse && m_Role == Role.None && m_Allowed && m_Shape != null && m_Shape.Works && !m_Shape.House) Refuse("この駅舎は線路の横に建つので、最初の 1 か所は、線路が地面に近い所を選んでください", En("This hall stands beside the tracks, so the first place you choose must be where the tracks are close to the ground"));
            if (m_NoHead.Ja != null && m_Shape != null) Tell("線路の先には駅舎を建てられないので、線路の上に建てます：" + m_NoHead.Ja, En("The hall cannot be built beyond the track ends, so it will be built over the tracks: ") + m_NoHead.En, TooltipColorWarning);
        }
        private float m_NoHeadTold = float.NaN;
        private const Game.UI.Tooltip.TooltipColor TooltipColorWarning = Game.UI.Tooltip.TooltipColor.Warning;

        /// <summary>The way ends so far before the last node that the tracks reach a little beyond the platforms' line; it is not longer than allowed, seen from there.</summary>
        private bool ShortenToHead()
        {
            bool cut = false;
            float length = 0f;
            foreach (Bezier4x3 c in m_Way) length += MathUtils.Length(c.xz);
            if (length < ModernStation.HeadTrack + 6f) return false;
            Shorten(length - ModernStation.HeadTrack);
            if (length - ModernStation.HeadTrack > Settings.Longest)
            {
                Reverse();
                cut = Shorten(Settings.Longest);
                Reverse();
            }
            return cut;
        }

        private void Reverse()
        {
            m_Way.Reverse();
            for (int i = 0; i < m_Way.Count; i++) m_Way[i] = MathUtils.Invert(m_Way[i]);
        }

        /// <summary>Is there room for the hall at the end? "street": the ground before it, from the track there. "line" is counted from halfway.</summary>
        private bool HeadFits(List<V3> points, Alignment line, Layout half, out float at, out float street)
        {
            at = math.round((line.Length / 2f - ModernStation.HeadAt) * 100f) / 100f;
            street = 0f;
            Layout plan = half.ToHead(at);
            if (plan == null) { m_NoHead = ("線路の端で、線路どうしの間隔が狭すぎるか広すぎます", En("the tracks are too close together or too far apart at their ends")); return false; }
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return false;
            Profile(ref heights, line, half, out float off, out _, out _, out _);
            if (math.abs(off) > MaxOffGround) { m_NoHead = ("線路が地面から離れている所があります（地上の駅だけに対応しています）", En("the tracks are off the ground in places (only ground stations are supported)")); return false; }

            var own = new Alignment(points, line.Length / 2f + at);
            Alignment bent = own.With(plan);
            float back = own.Z1 + ModernStation.HeadGap, wide = ModernStation.HeadHalf(plan, out float middle, m_Classic), aside = bent.Strays ? bent.Stray(new V3(middle, 0f, back)) : 0f, deep = ModernStation.HeadCells(m_Classic) * 8f, track = own.Rise(back);
            float3 On(float x, float z) => F(StationShape.ToMap(own, own.Plain(new V3(middle + aside + x, 0f, back + z))));
            float sum = 0f, top = float.MinValue, bottom = float.MaxValue, ground = StationShape.ToMap(own, new V3(0f, track, 0f)).Y;
            int n = 0;
            for (int i = -2; i <= 2; i++)
                foreach (float z in new[] { deep - 5f, deep - 2.5f, deep })
                {
                    float d = TerrainUtils.SampleHeight(ref heights, On(wide * i / 2f, z)) - ground;
                    sum += d; n++; top = math.max(top, d); bottom = math.min(bottom, d);
                }
            street = math.round(sum / n * 100f) / 100f;
            const float uneven = 2f; float platform = m_PlatformTop;
            if (street > platform + 0.3f) { m_NoHead = ($"線路の先の地面が、ホームより {street - platform:0.0} m 高くなっています", En($"the ground beyond the end of the tracks is {street - platform:0.0} m higher than the platforms")); return false; }
            if (street < -ModernStation.HeadDown) { m_NoHead = ($"線路の先の地面が、線路より {-street:0.0} m 低くなっています（{ModernStation.HeadDown:0.0} m まで）", En($"the ground beyond the end of the tracks is {-street:0.0} m lower than the tracks (up to {ModernStation.HeadDown:0.0} m allowed)")); return false; }
            if (top - bottom > uneven) { m_NoHead = ($"線路の先の地面に {top - bottom:0.0} m の高低差があります（{uneven:0.0} m まで）", En($"the ground beyond the end of the tracks varies in height by {top - bottom:0.0} m (up to {uneven:0.0} m allowed)")); return false; }
            street = math.min(street, platform);

            var places = new List<float3>();
            for (float z = 0.3f; z <= deep; z += 1.98f) for (int i = 0, m = (int)math.ceil(wide); i <= m; i++) places.Add(On(wide * (2f * i / m - 1f), z));
            switch (m_Classic != null ? m_Site.At(places, m_Classic.Tall /* no bridge through its upper parts */) : m_Site.At(places))
            {
                case Site.Thing.Track: m_NoHead = ("線路が駅の先まで続いています。駅に入る線路の端をそろえてください", En("a track extends beyond the station. Line up the ends of all the tracks entering the station")); return false;
                case Site.Thing.Road: m_NoHead = ($"線路の先の {deep + ModernStation.HeadGap - ModernStation.HeadTrack:0} m 以内に道路があります（幅 {wide * 2f:0} m の場所が必要）", En($"a road is within {deep + ModernStation.HeadGap - ModernStation.HeadTrack:0} m beyond the track ends (a space {wide * 2f:0} m wide is needed)")); return false;
                case Site.Thing.Building: m_NoHead = ($"線路の先の {deep + ModernStation.HeadGap - ModernStation.HeadTrack:0} m 以内に建物があります（幅 {wide * 2f:0} m の場所が必要）", En($"a building is within {deep + ModernStation.HeadGap - ModernStation.HeadTrack:0} m beyond the track ends (a space {wide * 2f:0} m wide is needed)")); return false;
            }
            m_HeadFront = On(0f, deep);
            m_HeadAway = math.normalizesafe(On(0f, deep).xz - On(0f, 0f).xz);
            return true;
        }
        private float m_PlatformTop = 0.45f;
        private ClassicForm m_Classic;      // the size of the classic building, null for all others
        private float3 m_HeadFront; private float2 m_HeadAway;      // the middle of the lot's front edge, and which way it looks

        private void DrawHead(Paint buffer, StationShape.Section o)
        {
            StationSpec spec = o.Spec;
            float half = ModernStation.HeadHalf(o.Plan, out float middle, spec.Dress.Classic), back = spec.PlatformEnd, foot = back + ModernStation.HeadFoot(spec);
            Band(buffer, o.Bent, middle, back, foot, half * 2f, m_Allowed ? s_Building : BadHall);
            Band(buffer, o.Bent, middle, foot, back + ModernStation.HeadCells(spec.Dress.Classic) * 8f, half * 2f, m_Allowed ? s_Square : Bad);
        }
    }
}
