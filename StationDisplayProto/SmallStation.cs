using System;
using System.Collections.Generic;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Mathematics;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Stations on the ground whose first way in is not a hall over the tracks: a station house beside them, or gates at the back of the
    /// platforms. A footbridge leads to the other platforms. With nothing but gates it is a small station with short canopies (Halt). Where
    /// none of it can be, there is a hall as usual, and the reason is told.
    /// </summary>
    public partial class StationToolSystem
    {
        private Ahead m_Ahead;      // the building before the gates, when the chosen look brings one of its own

        /// <summary>The chosen building is one that stands before the gates, out of a plugin; nothing else can be the first way in.</summary>
        private static bool OwnHouse => Settings.Building.HasHouse;

        private int m_Entry;        // Settings.Entry where that applies: on the ground, and not at the end of the tracks
        private float m_Bridge;     // where the footbridge of the first way in is; 0 = none
        private bool m_Small;       // only gates, and nothing else
        private bool m_Alone;       // the station shown is of a kind that has no further halls: its hall over a road, or gates without room for more

        /// <summary>Is the station on the ground, so that the player's choice for that counts? Before the place of the hall is looked for.</summary>
        private void ChooseEntry(Alignment line, Layout plan, bool head)
        {
            m_Entry = 0;
            m_Slope = m_OnGround = false;
            m_SlopeEntry = 0;
            m_FirstWall = 0f;
            m_Bare.Clear();
            int entry = m_Role == Role.Lower ? 2 : m_Role == Role.Upper ? 0 : OwnHouse ? 1 : Settings.Entry;
            if (head || line.Length < TrackRules.MinLength) return;
            if (m_Dug) { if (entry != 0) Tell("掘割の駅なので、線路の上に駅舎を建てます", En("In a trench, the hall is built over the tracks"), TooltipColor.Warning); return; }
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return;
            Profile(ref heights, line, plan, out float off, out _, out _, out bool ground);
            if (math.abs(off) <= MaxOffGround || m_Role == Role.Lower) m_Entry = entry;       // the lower one of two has no hall, wherever it is
            else if (m_Role == Role.None && off < 0f && ground) { m_Slope = true; m_SlopeEntry = entry; }
        }

        /// <summary>Metres from the first way in to the nearer end of the station. LeastSide is for a hall over the tracks.</summary>
        private float FirstSide(List<System.Numerics.Vector3> points, Layout plan, bool elevated)
            => m_Entry == 0 || elevated ? LeastSide(points, plan, elevated) : m_Entry == 1 ? ModernStation.SideOf(m_Ahead) : ModernStation.GateSide;

        private StationShape.Hall FirstGates(Alignment line, Alignment bent, Layout plan)
        {
            m_Bridge = 0f;
            m_Small = false;
            void Not(string ja, string en)
            {
                if (OwnHouse) Refuse("この駅舎を建てられません：" + ja, En("This hall cannot be built here: ") + en);
                else Tell((m_Entry == 1 ? "地上駅舎を建てられない" : "改札口だけの駅にできない") + "ので、線路の上に駅舎を建てます：" + ja, En("Your selection for \"Ground station hall\" is not available here, so the hall will be built over the tracks: ") + en, TooltipColor.Warning);
            }
            if (!plan.LeftSide && !plan.RightSide && Settings.Outside)
            {
                // it is on, but islands serve the outermost tracks already
                Not("一番外側の線路の外に、ホームがありません（一番外側の線路は、内側のホームを使うためです。外側に付けるには、となりの線路との間隔を 9.6 m 未満にしてください）", En("there are no platforms outside the outermost tracks, because these already have a platform on the inside. To get one outside, place the outermost track less than 9.6 m from its neighbor"));
                return null;
            }
            if (!plan.LeftSide && !plan.RightSide) { Not("一番外側の線路の外に、ホームがありません（「外側にもホームを置く」をオンにすると作れます）", En("there are no platforms outside the outermost tracks (turn on \"Add outer platforms\" to add them)")); return null; }
            float side = math.min(-line.Z0, line.Z1);
            if (m_Classic != null && m_Entry == 1) m_Ahead = m_Classic.Ahead;
            if (side < ModernStation.GateSide || m_Entry == 1 && side < ModernStation.SideOf(m_Ahead))
            {
                float needs = 2f * ModernStation.SideOf(m_Ahead);
                if (m_Classic != null && m_Entry == 1)
                {
                    NoClassicHouse(bent, plan, line.Length < needs ? ($"{needs:0} m 以上の駅が必要です（今は {line.Length:0} m）", En($"the station must be at least {needs:0} m long (now {line.Length:0} m)")) : ("ホームの端に近すぎます", En("it is too close to the end of the platforms")));
                    return null;
                }
                if (m_Entry == 1 && m_Ahead != null && line.Length < needs) Not($"駅が駅舎より短いです（長さ {m_Ahead.Half * 2f:0} m の駅舎には {needs:0} m 以上の駅が必要。今は {line.Length:0} m）", En($"the station is shorter than the hall (a hall {m_Ahead.Half * 2f:0} m long needs a station of at least {needs:0} m; now {line.Length:0} m)"));
                else Not("ホームの端に近すぎます", En("it is too close to the end of the platforms"));
                return null;
            }
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return null;

            // what is said about the gates is only a remark here
            int first = m_Lines.Count;
            bool allowed = m_Allowed;
            StationShape.Hall gates = Gates(ref heights, line, bent, plan, m_Entry == 1, true);
            bool refused = !m_Allowed;
            m_Allowed = allowed;
            for (int i = first; refused && i < m_Lines.Count; i++) { Line l = m_Lines[i]; l.Color = TooltipColor.Warning; m_Lines[i] = l; }
            if (refused && (OwnHouse || m_NoHouse)) { m_Allowed = false; for (int i = first; i < m_Lines.Count; i++) { Line l = m_Lines[i]; l.Color = TooltipColor.Error; m_Lines[i] = l; } return null; }      // told already
            if (refused) { Not("ホームの裏に場所がありません", En("there is no room behind the platforms")); return null; }

            // the bridge: on the side where there is room for the longer kind, which leaves room for further ways in
            bool further = m_Role != Role.None || m_OnGround || m_More.Count > 0 || !float.IsNaN(m_Trying), small = !gates.House && !further;
            bool reached = Array.TrueForAll(plan.Platforms, p => !p.Island && ((p.Left >= 0 ? 1 : -1) == gates.Front || gates.Back));
            float full = ModernStation.BridgeReach(m_PlatformTop, false), need = ModernStation.BridgeReach(m_PlatformTop, small);
            bool roomy = math.max(line.Z1, -line.Z0) >= full;
            if (Settings.FootBridge && plan.Platforms.Length > 1)
            {
                float least = roomy ? math.max(full, need) : need;      // the stairs of a small station begin farther out
                bool up = line.Z1 >= least, down = -line.Z0 >= least;
                if (m_OnGround)
                {
                    // where the ground stays nearer to the tracks
                    float Deepest(int g) { TerrainHeightData h = heights; float r = 0f; for (float d = 0f; d <= least; d += 3f) r = math.max(r, Drop(ref h, line, plan, g * d, out _)); return r; }
                    float after = up ? Deepest(1) : float.MaxValue, before = down ? Deepest(-1) : float.MaxValue;
                    up = after <= Slope.Most && after <= before;
                    down = before <= Slope.Most;
                }
                m_Bridge = (up ? 1f : down ? -1f : 0f) * ModernStation.BridgeAt(m_PlatformTop, small);
            }
            if (!reached && m_Bridge == 0f)
            {
                if (Settings.FootBridge && m_OnGround) Not("ほかのホームへ行く跨線橋を置ける所がありません（地面が急に下がっているか、ホームの端に近すぎます）", En("there is no place for the footbridge to the other platforms (the ground falls away too steeply, or it is too close to the end of the platforms)"));
                else if (Settings.FootBridge) Not($"ほかのホームへ行く跨線橋には、駅舎や改札口から片側へ {need:0} m 以上のホームが必要です", En($"the footbridge to the other platforms needs at least {need:0} m of platform on one side of the hall or ticket gates"));
                else Not("行けないホームが残ります。「ホーム」のタブの「跨線橋」をオンにしてください", En("some platforms cannot be reached; turn on \"Footbridge\" in the \"Platforms\" tab"));
                return null;
            }
            m_Small = small;
            m_Alone = small && !reached && !roomy;
            string way = m_Bridge != 0f ? "、ホームどうしは跨線橋でつながります" : plan.Platforms.Length > 1 ? "ます（ホームどうしはつながりません）" : "ます", wayEn = m_Bridge != 0f ? En(", and the platforms are joined by a footbridge") : plan.Platforms.Length > 1 ? En(" (the platforms are not joined to each other)") : "";
            if (gates.House) Tell((OwnHouse ? "駅舎" : "地上駅舎") + "：線路の横の駅舎から、改札を通ってそのままホームへ入れます。" + (gates.Back ? "反対側のホームには改札口が付き" : "駅舎は片側に付き") + way, En("Ticket gates in the hall beside the tracks lead straight onto the platform") + (gates.Back ? En("; ticket gates on the opposite platform") : "") + wayEn, TooltipColor.Success);
            else Tell((small ? "駅舎のない小さな駅：" : "改札口の駅：") + (gates.Back ? "両側のホームの裏に改札口が" : "片側のホームの裏に改札口が") + "付き" + way, En("Ticket gates at the back of ") + (gates.Back ? En("the platforms on both sides") : En("the platform on one side")) + wayEn, TooltipColor.Success);
            if (m_Role == Role.None && (Settings.Tower > 0 || Settings.Mall > 0)) Tell("「駅の上のビル」と「駅前」の建物は、線路の上に駅舎がある駅だけに付きます", En("A store building or a building above the station needs a hall over the tracks"), TooltipColor.Warning);
            return gates;
        }
    }
}
