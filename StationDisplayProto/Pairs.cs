using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Settings.Cross: where another track crosses high over or under the station, it becomes a part of it: one station with platforms on both
    /// (StationStudio.Cross). Whichever track was chosen, the building is that of the upper one; the platforms below have no way in of their own,
    /// people come through a floor of the building between the two (Cross.Room), or where there is no height for that by stairs from the upper platforms
    /// and through a passage from the hall under the viaduct. The hall stands beside the crossing or where the player wants it, see BesideCross. When it cannot be done the station
    /// is worked out as usual, for the chosen track only, and the reason is told.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private enum Role { None, Lower, Upper }

        private Role m_Role;                    // which of the two is being worked out right now
        private StationShape m_Under;           // the lower one, while the upper one is
        private readonly List<StationShape> m_Lowers = new List<StationShape>();     // what it may be: without a footbridge, or with one
        private float3 m_CrossAt;               // on the lower track
        private float m_CrossUp;
        private readonly HashSet<string> m_LastUnder = new HashSet<string>();
        private (string Ja, string En) m_Lack;  // why it cannot be done

        private (Entity, float, Entity, float, int) m_NoPairFor;
        private int m_NoPairAt = -1000;
        private (string Ja, string En) m_NoPair;
        private float m_NoPairUp, m_CrossLength;
        private Entity m_CrossEdge;             // where the other one is crossed
        private string m_PairNote = "";         // the same as it is shown

        /// <summary>The station, together with that of a track that crosses it when the player wants so.</summary>
        private void JudgeAll(bool afresh)
        {
            m_Under = null;
            m_Role = Role.None;
            // while the end follows the cursor it is looked at when that rests: it takes too long for every step
            m_PairNote = "";
            m_NoSize = "";
            m_NoRoom.Clear();
            m_Waiting = m_Paired = false;
            if (!Settings.Cross || !Settings.Building.Can(Form.Cross)) { m_Across.Clear(); m_AcrossNot.Clear(); m_PairDue = false; Judge(afresh); return; }
            if (!m_Fixed && afresh && Glimpse()) return;
            m_PairDue = false;
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp);
            m_AtOnce = m_NoWait || m_Shape?.Cross != null && now.Equals(m_PairFor);       // one that is to be seen already does not vanish while it is looked at again
            if (!now.Equals(m_NoPairFor) || UnityEngine.Time.frameCount - m_NoPairAt > 300)
            {
                int first = m_Lines.Count;
                m_Lack = default;
                m_PairSize = 0;
                bool pair = false;
                TrackPath.Point a = m_Start, b = m_End;
                var more = new List<(float3, float, Aim)>(m_More);
                bool use = m_HallUse, chosen = m_HasHall;
                float3 hall = m_HallNow;
                float trying = m_Trying;
                bool set = m_Fixed;
                m_CrossUp = 0f;
                m_TooLow = false;
                m_CrossEdge = Entity.Null;
                try
                {
                    m_Fixed = true;
                    m_More.Clear();
                    m_Trying = float.NaN;
                    m_HasHall = false;
                    m_PairUse = use;
                    m_PairHall = hall;
                    pair = JudgePair(afresh);
                }
                catch (Exception e)
                {
                    if (!now.Equals(m_NoPairFor)) Mod.Log.Error(e, $"No station for two crossing tracks could be worked out at {a.Position}");
                    m_Lack = ("MOD の内部エラー", En("an internal error in the mod"));
                    m_PairSize = 0;
                }
                finally
                {
                    m_Fixed = set;
                    m_Start = a;
                    m_End = b;
                    m_Role = Role.None;
                    m_Under = null;
                    m_SpotsFor = default;
                    m_Spots = pair ? m_PairSpots : Array.Empty<Spot>();
                    m_HasHall = chosen;
                    m_HallUse = use;
                    m_HallNow = hall;
                    if (!pair) { m_More.AddRange(more); m_Trying = trying; }
                }
                m_Paired = m_CrossEdge != Entity.Null;
                if (m_Waiting)
                {
                    m_Lines.RemoveRange(first, m_Lines.Count - first);
                    m_Shape = null;
                    m_Allowed = false;
                    m_Plan = "";
                    m_NoPairFor = default;
                    Tell("クロスする線路を含めた駅を計算しています…", En("Working out the station with the crossing track…"));
                    m_Looking = true;
                    return;
                }
                if (m_CrossEdge != Entity.Null)
                {
                    m_Known[m_CrossEdge] = (pair, m_TooLow, m_CrossLength, pair || m_Lack.Ja == null ? "" : NotTaken(m_Lack), pair ? 0 : m_PairSize);
                    m_AcrossGood = pair;
                }
                m_PairFor = pair ? now : default;
                if (pair) { m_NoPairFor = default; return; }
                m_Lines.RemoveRange(first, m_Lines.Count - first);
                if (!now.Equals(m_NoPairFor) && m_Lack.Ja != null) Mod.Log.Info($"The crossing track is not part of the station at {a.Position}: {m_Lack.Ja}");
                m_NoPair = m_Lack;
                m_NoPairSize = m_PairSize;
                m_NoPairUp = m_CrossUp;
                m_NoPairFor = now;
                m_NoPairAt = UnityEngine.Time.frameCount;
            }
            int top = m_Lines.Count;
            Judge(afresh);
            if (string.IsNullOrEmpty(m_NoPair.Ja)) return;
            if (m_NoPairSize > 0)
            {
                // the player chose the size: neither a smaller hall nor a station on one of the tracks alone
                m_NoSize = m_NoPairSize == 3 ? Mod.Japanese ? m_NoPair.Ja : char.ToUpperInvariant(m_NoPair.En[0]) + m_NoPair.En.Substring(1) : Mod.Japanese ? $"{m_NoPair.Ja}。{(m_NoPairSize == 2 ? "または、" : "")}「駅舎の大きさ」を小さくするか、「クロスする線路を駅に含める」をオフにしてください"
                    : char.ToUpperInvariant(m_NoPair.En[0]) + m_NoPair.En.Substring(1) + (m_NoPairSize == 2 ? En(". Alternatively, reduce \"Building size\" or turn off \"Include crossing track\"") : En(". Reduce \"Building size\" or turn off \"Include crossing track\""));
                m_Lines.Insert(top, new Line { Text = m_NoSize, Color = TooltipColor.Error });
                m_Allowed = false;
                return;
            }
            // before everything else: the panel has room for a few notes only
            m_PairNote = NotTaken(m_NoPair);
            m_Lines.Insert(top, new Line { Text = m_PairNote, Color = TooltipColor.Warning });
            if (m_Plan.Length > 0) m_Plan += "\nPlanCross\t" + (Mod.Japanese ? "駅に含めません" : En("Not included in the station")) + (m_NoPairUp > 0f ? Mod.Japanese ? $"（高さの差 {m_NoPairUp:0.0} m）" : En($" (height difference {m_NoPairUp:0.0} m)") : "");
        }

        /// <summary>How much higher the upper track has to be for a floor between the two; the height of the lower one differs a little along the station.</summary>
        private static float RoomWants => math.ceil((Cross.RoomNeeds + 0.3f) * 2f) / 2f;

        private (string For, int At) m_NoRise;          // the station for which that was tried in vain
        private float m_HallRose;      // for the log
        private float m_HallRise, m_HallMayRise;       // the floor of the hall over the highest ground in it, and how far it may be

        private int m_NoPairSize;     // as m_PairSize, for m_NoPair
        private bool Not(string ja, string en) { if (m_Lack.Ja == null) m_Lack = (ja, en); return false; }

        // ------------------------------------------------------------ the crossing track while the end follows the cursor

        private const float RestFor = 0.2f;     // seconds the end has to stay where it is
        private const float Enough = Crossing.Joined;     // metres between the tracks; some roofs need more, see BesideCross

        private readonly List<Bezier4x3> m_Across = new List<Bezier4x3>();      // the crossing tracks, as long as the station would be there
        private readonly List<float3> m_AcrossNot = new List<float3>();         // where others cross that are of no use
        private bool m_AcrossGood;
        private bool m_PairDue;                 // only looked at roughly so far
        private float m_JudgedTime;
        private bool m_TooLow;                  // why it was refused: that does not change with the length

        /// <summary>What came out for a crossing track, by its edge there.</summary>
        private readonly Dictionary<Entity, (bool Good, bool Low, float Length, string Note, int Size)> m_Known = new Dictionary<Entity, (bool, bool, float, string, int)>();
        private int m_KnownStamp;

        /// <summary>The crossing track between the ends as they are now that is nearest to the middle; false = none that can be used, and why is noted.</summary>
        private bool LookAcross(out Site.Crossed best, out float length)
        {
            best = default;
            length = 0f;
            m_Across.Clear();
            m_AcrossNot.Clear();
            if (m_KnownStamp != Settings.Stamp) { m_Known.Clear(); m_KnownStamp = Settings.Stamp; }
            if (!m_Path.Find(m_Start, m_End, m_Way, out _, out _)) return false;
            Shorten(Settings.Longest);
            List<V3> points = Points();
            foreach (Bezier4x3 c in m_Way) length += MathUtils.Length(c.xz);
            if (length < 5f) return false;
            var line = new Alignment(points);
            List<Site.Crossed> all = m_Site.Crossings(line), fine = new List<Site.Crossed>();
            float near = float.MaxValue, flat = 0f;
            TrackPath.Kind other = TrackPath.Kind.Fine;
            foreach (Site.Crossed c in all)
            {
                if (math.abs(c.Up) < Crossing.Least) { flat = math.max(flat, math.abs(c.Up)); m_AcrossNot.Add(c.At.Position); continue; }
                TrackPath.Kind kind = m_Path.Check(c.At.Edge);
                if (kind != TrackPath.Kind.Fine) { other = kind; m_AcrossNot.Add(c.At.Position); continue; }
                fine.Add(c);
                float d = math.abs(c.Z - line.Mid);
                if (d < near) { near = d; best = c; }
            }
            if (near == float.MaxValue)
            {
                m_CrossUp = flat;
                if (other == TrackPath.Kind.OfBuilding) Not("クロスしているのは、ほかの駅や建物に付属する線路です", En("it belongs to another station or building"));
                else if (other != TrackPath.Kind.Fine) Not("クロスしている線路の種類には対応していません（車道や路面電車と一緒になっているか、線路どうしの間隔が 3.4 m 未満です）", En("the crossing track is of an unsupported type (it includes a road or tram tracks, or the tracks are less than 3.4 m apart)"));
                else if (flat > 0f) Not($"上下の線路の高さの差が {flat:0.0} m しかありません（10 m くらい必要）", En($"one track is only {flat:0.0} m above the other (about 10 m is needed)"));
                return false;
            }
            m_CrossUp = math.abs(best.Up);

            // it, and those beside it
            float reach = math.min(Settings.Longest, math.max(length, 120f)) / 2f;
            var seen = new List<float3>();
            var way = new List<Bezier4x3>();
            foreach (Site.Crossed c in fine)
            {
                if (math.abs(c.Up - best.Up) > 2f || math.abs(c.Z - best.Z) > 25f || seen.Exists(o => math.distance(o, c.At.Position) < 1.5f)) continue;
                seen.Add(c.At.Position);
                if (m_Path.Find(m_Path.Walk(c.At, false, reach), m_Path.Walk(c.At, true, reach), way, out _, out _)) m_Across.AddRange(way);
            }
            m_AcrossGood = m_Known.TryGetValue(best.At.Edge, out var known) && (known.Good || known.Low || math.abs(known.Length - length) < 6f) ? known.Good : m_CrossUp >= Enough;
            return true;
        }

        /// <summary>While the end moves: the station for the chosen track, when the crossing one cannot be a part of it. False: it may be one, so that both have to be looked at.</summary>
        private bool Glimpse()
        {
            using var took_ = Timing.Of("glimpse");
            m_Lack = default;
            m_CrossUp = 0f;
            m_PairDue = false;
            Site.Crossed best = default;
            float length = 0f;
            bool there = false;
            try { there = LookAcross(out best, out length); }
            catch (ArgumentException) { m_Across.Clear(); }     // a line too short to look along
            if (there && (m_AcrossGood || m_Known.TryGetValue(best.At.Edge, out var was) && was.Size > 0)) return false;
            float up = m_CrossUp;
            (string Ja, string En) lack = m_Lack;
            int top = m_Lines.Count;
            Judge(true);
            if (there)
            {
                m_PairDue = true;
                string note = m_Known.TryGetValue(best.At.Edge, out var known) && known.Note.Length > 0 ? known.Note
                    : Mod.Japanese ? $"クロスする線路との高さの差が {up:0.0} m しかありません（10 m くらい必要）" : En($"The height difference between this track and the crossing track is only {up:0.0} m (about 10 m is needed)");
                m_Lines.Insert(top, new Line { Text = note, Color = TooltipColor.Warning });
            }
            else if (!string.IsNullOrEmpty(lack.Ja)) m_Lines.Insert(top, new Line { Text = NotTaken(lack), Color = TooltipColor.Warning });
            return true;
        }

        private static string NotTaken((string Ja, string En) why) => Mod.Japanese ? "クロス線路は駅に含められません：" + why.Ja : En("The crossing track can't be included in the station: ") + why.En;

        private void DrawAcross(Paint buffer)
        {
            if (m_Shape?.Cross != null) return;     // drawn as it will be
            UnityEngine.Color color = m_AcrossGood ? s_Good : Bad;
            foreach (Bezier4x3 way in m_Across)
            {
                Bezier4x3 c = way;
                bool high = High(c.a) || High(c.d);
                if (high) { c.a.y += OverRail; c.b.y += OverRail; c.c.y += OverRail; c.d.y += OverRail; }
                buffer.DrawCurve(color, color, 0f, high ? 0 : Game.Rendering.OverlayRenderSystem.StyleFlags.Projected, c, 8f, default);
            }
            foreach (float3 at in m_AcrossNot) Circle(buffer, Bad, at, 14f);
        }

        /// <param name="ends">Which of the two is taken up to the end of its track when that ends there (LowerEnd, UpperEnd), see EndOfUpper.cs.</param>
        private bool JudgePair(bool afresh, int ends)
        {
            TrackPath.Point a = m_Start, b = m_End;
            if (!LookAcross(out Site.Crossed best, out float length) || length < TrackRules.MinLength) return false;
            float reach = math.min(Settings.Longest, math.max(length, 120f)) / 2f;
            bool over = best.Up < 0f;       // the chosen track is the upper one
            m_CrossEdge = best.At.Edge;
            m_CrossLength = length;
            m_CrossAt = best.At.Position;
            if (!over) m_CrossAt.y -= best.Up;
            var (below, beyond) = RearReaches(reach, m_CrossAt);
            TrackPath.Point p = m_Path.Walk(best.At, false, over ? below : beyond), q = m_Path.Walk(best.At, true, over ? below : beyond);

            m_Role = Role.Lower;
            m_RearSkew = null;
            m_Lowers.Clear();
            TrackPath.Point first = over ? p : a, last = over ? q : b;
            m_RoleTurned = false;
            if ((ends & LowerEnd) != 0) m_LowerEnds = ToEnd(ref first, ref last, best.At, !over, below, EndsWithin);
            if (!Run(afresh, first, last, out _)) return Not("", "");
            m_LastUnder.RemoveWhere(o =>
            {
                if (m_Lowers.Exists(s => s.Name == o)) return false;
                if (!m_Display.Standing(true).Exists(s => s.Key == o)) m_Footings.Remove(o);
                return true;
            });
            foreach (StationShape s in m_Lowers) m_LastUnder.Add(s.Name);
            if (!FootingsReady(m_Lowers, m_NoWait)) { m_Waiting = true; return false; }

            m_Role = Role.Upper;
            first = over ? a : p;
            last = over ? b : q;
            m_RoleTurned = false;
            if ((ends & UpperEnd) != 0) m_UpperEnds = ToEnd(ref first, ref last, best.At, over, beyond, float.MaxValue / 2f);
            m_HallRose = 0f;
            bool fine = Run(afresh, first, last, out List<Line> above);
            if (m_Waiting) return false;        // the places for the hall are not all looked at yet
            if (fine && m_WrapLost.Ja != null && m_WrapOver > 0f && m_WrapOver <= m_HallMayRise && !(m_NoRise.For == m_Shape.Name && UnityEngine.Time.frameCount - m_NoRise.At < 900))
            {
                // the ground under the lower platforms is higher than where the hall stands: with its floor as high as that, one building may go over both
                var (upEnds, turned) = (m_UpperEnds, m_RoleTurned);
                string plain = m_Shape.Name;
                try { m_HallRise = m_WrapOver; fine = Run(false, first, last, out List<Line> higher) && m_Shape.Cross != null && m_WrapLost.Ja == null; if (fine) { above = higher; m_HallRose = m_HallRise; } }
                catch (Exception e) { fine = false; Mod.Log.Error(e, $"The floor of the hall could not be raised at {m_CrossAt}"); }
                finally { m_HallRise = 0f; }
                if (!fine) m_NoRise = (plain, UnityEngine.Time.frameCount);
                if (!fine) { (m_UpperEnds, m_RoleTurned) = (upEnds, turned); m_Lack = default; fine = Run(false, first, last, out above); }
            }
            if (!fine) return Not("", "");
            if (m_Shape.Cross == null) return Not("上の駅とつなげません", En("it cannot be joined to the upper station"));
            StationShape lower = m_Shape.Cross.Lower;
            int top = m_Lines.Count;
            m_Lines.AddRange(above);
            m_Allowed = true;
            m_Alone = true;
            int down = m_Shape.Cross.Stairs.Length;
            bool room = m_Shape.Cross.Middle != null;
            string stairs = room ? $"、間に乗り換えの階と、下のホームへの階段 {down} か所" : down > 0 ? $"、上のホームとの階段 {down} か所" : "", stairsEn = room ? En($", a transfer floor in between, with {down} set(s) of stairs down to the lower platforms") : down > 0 ? En($", {down} set(s) of stairs to the upper platforms") : "";
            Tell($"クロスする線路も含めて、1 つの駅にします（線路の高さの差 {m_CrossUp:0.0} m。下のホーム {lower.Plan.Platforms.Length} 面{stairs}）", En($"One station that includes the crossing track (height difference {m_CrossUp:0.0} m; {lower.Plan.Platforms.Length} lower platform(s){stairsEn})"), TooltipColor.Success);
            if (m_Shape.Cross.AtBack != null) Tell("駅舎の裏側が下のホームにぴったり付き、そこにある出入口から直接ホームへ出られます", En("The back wall of the hall will fit against the lower platform, with doors opening directly onto it"), TooltipColor.Success);
            if (!room)
            {
                m_PairNote = m_CrossUp < Cross.RoomNeeds + 0.3f
                    ? Mod.Japanese ? $"線路の高さの差を {RoomWants:0.0} m 以上にすると、上下のホームの間に乗り換えの階も作れます（今は {m_CrossUp:0.0} m）" : En($"With a height difference of {RoomWants:0.0} m or more between the tracks, a transfer floor can also be built between the upper and lower platforms (now {m_CrossUp:0.0} m)")
                    : Mod.Japanese ? "この場所では、上下のホームの間に乗り換えの階を作れません（交わる角度が浅いか、駅が短すぎます）" : En("There is no room here for a transfer floor between the upper and lower platforms (the tracks cross at too shallow an angle, or the station is too short)");
                m_Lines.Insert(top, new Line { Text = m_PairNote, Color = TooltipColor.Warning });
            }
            if (m_NoEnd.Ja != null) m_EndLost = m_NoEnd;
            if (m_EndLost.Ja != null && m_WrapLost.Ja == null) m_Lines.Insert(top, new Line { Text = Mod.Japanese ? "下の線路の先に改札口を作れません：" + m_EndLost.Ja : En("No ticket gates can be built beyond the end of the lower tracks: ") + m_EndLost.En, Color = TooltipColor.Warning });
            if (m_NoHigh.Ja != null) m_Lines.Insert(top, new Line { Text = Mod.Japanese ? "上の線路の先で、ホームどうしを接続できません：" + m_NoHigh.Ja : En("Can't connect the upper platforms beyond the end of the tracks: ") + m_NoHigh.En, Color = TooltipColor.Warning });
            if (m_WrapLost.Ja != null) m_Lines.Insert(top, new Line { Text = Mod.Japanese ? "駅舎を下のホームまで広げられないので、高架下だけに建てます：" + m_WrapLost.Ja : En("The station building can't extend over the lower platforms, so it is built only under the elevated track: ") + m_WrapLost.En, Color = TooltipColor.Warning });
            m_Plan = m_Plan.Replace("PlanKind\t高架駅（高さ", "PlanKind\tクロス駅（上の線路の高さ").Replace(En("PlanKind\tElevated station"), En("PlanKind\tCrossing station, upper track"));
            if (m_Shape.HighEnd) m_Plan = m_Plan.Replace("\nPlanTrains\t", (Mod.Japanese ? "（線路の先でつながる）" : En(" (joined beyond the end of the tracks)")) + "\nPlanTrains\t");
            m_Plan += $"\nPlanCross\t{(Mod.Japanese ? $"{(lower.Raised != null ? "下の高架" : "下")}に {lower.Line.Length:0} m・{lower.Plan.Platforms.Length} 面 {lower.Plan.Served} 線" : (lower.Raised != null ? En("Lower level (elevated): ") : En("Lower level: ")) + En($"{lower.Line.Length:0} m long, {lower.Plan.Platforms.Length} platform(s), {lower.Plan.Served} track(s)"))}" + (m_Shape.Cross.Kept.Gates.Count == 0 ? "" : Mod.Japanese ? $"、改札口 {m_Shape.Cross.Kept.Gates.Count} か所" : En($", {m_Shape.Cross.Kept.Gates.Count} set(s) of ticket gates")) + BridgesNote(m_Shape.Cross) + RearNote(m_Shape.Cross) + WrapNote(m_Shape.Cross);
            return true;
        }

        /// <summary>Works out one of the two as Judge does. What it says is given back, not shown.</summary>
        private bool Run(bool afresh, TrackPath.Point from, TrackPath.Point to, out List<Line> said)
        {
            int first = m_Lines.Count;
            m_Start = from;
            m_End = to;
            m_HallUse = false;
            m_SpotsFor = default;
            m_Head = m_AtEnd = false;
            m_Turned = m_RoleTurned;
            m_NoHead = default;
            m_Site.Extra = HallExtra;
            m_NotOnGround = false;
            bool fine = Judge(afresh, from, to, false) && m_Allowed && m_Shape != null && m_Shape.Works;
            said = m_Lines.GetRange(first, m_Lines.Count - first);
            m_Lines.RemoveRange(first, m_Lines.Count - first);
            if (fine) return true;
            string which = m_Role == Role.Lower ? "下の線路：" : "上の線路：", whichEn = m_Role == Role.Lower ? En("the lower track: ") : En("the upper track: ");
            if (m_NotOnGround) which = whichEn = "";      // it says itself which one
            if (m_NoSize.Length > 0) return NotThisSize(which + m_NoSize, whichEn + m_NoSize, 3);       // what can be done is in it
            foreach (Line l in said) if (l.Color == TooltipColor.Error) return Not(which + l.Text, whichEn + l.Text);
            return Not(which + "駅を置けません", whichEn + En("a station cannot be placed there"));
        }

        // ------------------------------------------------------------ the lower one

        private bool m_NotOnGround;     // that is what is wrong with the lower one

        /// <summary>The platforms below have no way in from outside; for the rest they are a station with gates.</summary>
        private StationShape.Hall NoGates(Layout plan, bool ground)
        {
            m_Bridge = 0f;
            if (m_Entry != 0 && ground) return new StationShape.Hall { Gate = true, Front = plan.RightSide || !plan.LeftSide ? 1 : -1, Floor = StationSpec.UsualFloor, Street = -0.4f, StreetBack = -0.4f };
            m_NotOnGround = m_Allowed;
            if (m_Allowed) Refuse("下の線路が地上にも高架にもありません（掘割の上のクロスには、まだ対応していません）", En("the lower track is neither at ground level nor elevated (crossing over a trench is not supported yet)"));
            return null;
        }

        /// <summary>Without a footbridge, and with one for upper stations from which no stairs come down.</summary>
        private void Lowers(Layout plan, Alignment line, Func<StationShape> make)
        {
            m_Lowers.Add(m_Shape);
            if (m_Shape.Raised != null || !ModernStation.BridgeFits(plan, plan.RightSide || !plan.LeftSide ? 1 : -1, false)) return;
            float full = ModernStation.BridgeReach(m_PlatformTop, false);
            try
            {
                foreach (int g in new[] { 1, -1 })
                {
                    if ((g > 0 ? line.Z1 : -line.Z0) < full) continue;
                    m_Bridge = g * ModernStation.BridgeAt(m_PlatformTop, false);
                    m_Lowers.Add(make());
                }
            }
            finally { m_Bridge = 0f; }
        }

        /// <summary>Nothing stands where the passage from the hall to the lower platform would go?</summary>
        private bool WayFree(StationShape upper, Cross.Way w)
        {
            using var took_ = Timing.Of("way free");
            Alignment bent = upper.Bent;
            var places = new List<float3>();
            float a = w.End * w.Hall + 0.5f, c = w.End * w.ZX - 0.8f;
            for (float z = a; z < c + 1f; z += 2f)
                foreach (float t in new[] { 0f, 0.5f, 1f })
                {
                    V3 p = StationShape.ToMap(bent, bent.Map(new V3(math.lerp(w.In, w.Out, t), 0f, w.End * math.min(z, c))));
                    places.Add(new float3(p.X, upper.Line.Origin.Y + upper.Floor, p.Z));
                }
            return places.Count == 0 || m_Site.At(places) == Site.Thing.Nothing;
        }

        // ------------------------------------------------------------ one station

        /// <summary>What joins the upper station to the platforms below; null when it cannot be, and why is noted.</summary>
        private Cross.Record JoinCross(StationShape upper, Dress dress, Func<Cross.Record, StationShape> make)
        {
            using var took_ = Timing.Of("joining");
            m_WrapLost = m_EndLost = default;
            Cross.Record r = Cross.Between(upper, m_Under, w => WayFree(upper, w));
            if (r == null) { Not("上下のホームを階段や通路でつなげません", En("the upper and lower platforms cannot be joined by stairs or a passage")); return null; }
            r.Rear = m_RearSkew;
            LegsAside(upper, r);
            AddWrap(upper, r, dress);
            AddGates(r, make);
            // no shops where the platforms below are, nor in the passage or where the floor between them is
            if (dress != null && dress.Shops)
            {
                var its = new Survey(m_Under.Line);
                Alignment bent = upper.Bent;
                var joined = new Cross(upper, r);
                Cross.Way way = joined.Door;
                Cross.Room room = joined.Middle;
                float beside = r.Lobby != null ? BeforeShop - 0.1f : 0.5f;      // the building goes on up to the first one
                foreach (ModernStation.ShopBay bay in ModernStation.ShopBays(upper.Spec))
                {
                    bool taken = way != null && math.max(bay.Z0 * way.End, bay.Z1 * way.End) > way.Hall * way.End - 1f && math.min(bay.Z0 * way.End, bay.Z1 * way.End) < way.ZX * way.End + 1f;
                    taken |= room != null && math.max(bay.Z0, bay.Z1) > room.Z0 - beside && math.min(bay.Z0, bay.Z1) < room.Z1 + beside;
                    taken |= joined.Fills(bay.Z0, bay.Z1);
                    // the one the building reaches was looked at when it was chosen: neither the building nor the lower station is in its way
                    bool chosen = r.Lobby is Cross.Lobby l && math.min(math.abs(bay.Z0 - l.To), math.abs(bay.Z1 - l.To)) < BeforeShop + 0.1f;
                    float left = ModernStation.ShopFront(upper.Plan, -1) - 1f, right = ModernStation.ShopFront(upper.Plan, 1) + 1f;
                    for (int i = 0; i <= 8 && !taken && !chosen; i++)
                        for (int j = 0; j <= 4 && !taken; j++)
                            taken = Crossing.On(m_Under, its, StationShape.ToMap(bent, bent.Map(new V3(math.lerp(left, right, i / 8f), 0f, math.lerp(bay.Z0, bay.Z1, j / 4f)))), 1f, out _);
                    if ((r.Far != null || r.Lobby != null) && !chosen)
                        for (int i = 0; i <= 12 && !taken; i++)
                            for (int j = 0; j <= 4 && !taken; j++) taken = joined.InFar(math.lerp(left, right, i / 12f), math.lerp(bay.Z0, bay.Z1, j / 4f), 1f);
                    if (r.Ending != null)
                        for (int i = 0; i <= 12 && !taken; i++)
                            for (int j = 0; j <= 4 && !taken; j++) taken = joined.InEnd(math.lerp(left, right, i / 12f), math.lerp(bay.Z0, bay.Z1, j / 4f), 1f);
                    if (r.Gates.Count > 0)
                        for (int i = 0; i <= 12 && !taken; i++)
                            for (int j = 0; j <= 4 && !taken; j++)
                                taken = AtGates(r, StationShape.ToMap(bent, bent.Map(new V3(math.lerp(left, right, i / 12f), 0f, math.lerp(bay.Z0, bay.Z1, j / 4f)))));
                    if (taken && dress.Closed.Add(bay.Number)) m_Shops--;
                }
                if (m_Shops <= 0) { dress.Shops = false; dress.Closed.Clear(); }
            }
            return r;
        }

        // ------------------------------------------------------------ what is shown

        private void DrawCross(Paint buffer, StationShape upper)
        {
            Cross c = upper.Cross;
            Alignment low = c.Lower.Bent;
            float? floor = m_Site.Floor;
            UnityEngine.Color hall = m_Allowed ? s_Building : BadHall, way = m_Allowed ? s_GoodHall : BadHall;
            try
            {
                if (c.Lower.Raised == null) m_Site.Floor = null;       // else it is drawn at the height of its tracks as well
                foreach (Layout.Platform p in c.Lower.Plan.Platforms) Band(buffer, low, p.Middle, low.Z0, low.Z1, p.X1 - p.X0, m_Allowed ? s_Good : Bad);
                foreach (Cross.Stair s in c.Stairs) { float a = s.Z(0f), b = s.Z(s.Length); Band(buffer, low, s.Middle, math.min(a, b), math.max(a, b), s.X1 - s.X0, way); }
                if (c.Lower.Bridge != 0f)
                {
                    Layout plan = c.Lower.Plan;
                    float a = plan.Platforms[0].StairX - 1.4f, b = plan.Platforms[plan.Platforms.Length - 1].StairX + 1.4f;
                    Band(buffer, low, (a + b) / 2f, c.Lower.Bridge - ModernStation.BridgeHalf, c.Lower.Bridge + ModernStation.BridgeHalf, b - a, way);
                }
                DrawWrap(buffer, upper, floor);
                DrawRear(buffer, c, way);
                DrawGates(buffer, c);
                m_Site.Floor = floor;
                if (c.Middle is Cross.Room r) Band(buffer, upper.Bent, (r.X0 + r.X1) / 2f, r.Z0, r.Z1, r.X1 - r.X0, hall, r.Level);
                if (c.Door is Cross.Way w) Band(buffer, upper.Bent, (w.In + w.Out) / 2f, math.min(w.Hall, w.ZX), math.max(w.Hall, w.ZX), math.abs(w.Out - w.In), hall, upper.Floor);
            }
            finally { m_Site.Floor = floor; }
        }
    }
}
