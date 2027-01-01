using System.Collections.Generic;
using StationStudio;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// The settings the panel shows for the tracks that were chosen. What can never matter for a station of this form is not shown
    /// at all; what only does not go together with another setting is shown in grey, with the reason. The player's choices are kept
    /// in either case.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private Form m_Form;        // found by Judge
        private Form m_FormBefore;  // the last one since the start was chosen: the cursor leaves the track on its way to the panel

        /// <summary>None as long as nothing can be said about it.</summary>
        public Form Form => !m_HasStart ? Form.None : m_Shape?.Cross != null ? Form.Cross : m_Form == Form.None && !m_Fixed ? m_FormBefore : m_Form;

        /// <summary>One name per line; behind a TAB why it has no effect now, behind two TABs what to know about it.</summary>
        public string Fields
        {
            get
            {
                if (!m_HasStart) return "";
                Form form = Form;
                // while the end is still being chosen, too: whether a station fits often depends on them
                if (!m_Fixed && form == Form.None) return "";
                if (Settings.Building.Station != null) return "Nothing";       // it is as it was made
                var r = new List<string>();
                // the words are only looked for where there is a reason
                void Show(string key, params (bool Now, string Ja, string En)[] why)
                {
                    foreach ((bool now, string ja, string en) in why) if (now) { r.Add(key + "\t" + (Mod.Japanese ? ja : en)); return; }
                    r.Add(key == "ClassicSize" && m_NoSize.Length > 0 ? key + "\t\t" + m_NoSize : key);
                }

                bool any = form == Form.None, cross = form == Form.Cross, head = form == Form.Head, cut = form == Form.Cut, road = form == Form.Road;
                bool high = form == Form.Elevated || form == Form.Slope, ground = form == Form.Ground || form == Form.Slope;
                bool shown = m_Shape != null && !any, gates = shown && !cross && m_First.Beside;
                string OverTracksJa = "線路の上に駅舎がある駅だけで使えます", OverTracksEn = En("Only for stations with a hall over the tracks");

                // the hall
                bool classic = Settings.Building == Building.Classic; string OnlyOverJa = "線路の上に駅舎があるときだけ使います", OnlyOverEn = En("Only for a hall over the tracks");
                bool grand = classic && shown && m_Shape.Spec.Grand != null, noQuarter = head || grand || shown && !cross && ground && !gates;
                if (classic && !road)      // over a road there is only the hall under the tracks, no great one
                {
                    Show("ClassicSize", (grand && !m_Shape.Spec.Grand.Along, "線路と直角の駅舎の大きさは、線路の幅で決まります", En("For a hall across the tracks, the size depends on the width of the tracks")));
                    Show("ClassicWings", (grand, "線路の上の駅舎には付きません", En("Not for a hall over the tracks")));
                    if (!cut) Show("ClassicQuarter", (head, "線路の突き当たりに建つ駅舎の向きは変えられません", En("The direction of a hall beyond the track ends cannot be changed")), (noQuarter, "駅舎が線路の横にあるときだけ使えます", En("Only for a hall beside the tracks")));
                    if (cut) Show("ClassicRear");
                    if (ground && !cross)
                    {
                        Show("ClassicTurn", (gates, OnlyOverJa, OnlyOverEn), (grand && Settings.ClassicTurn == 0 && !m_Shape.Spec.Grand.Along, $"線路全体の幅が {GrandHall.WidestBroad:0} m を超えるので、自動で「線路と直角」になります", En($"The total width of the tracks is more than {GrandHall.WidestBroad:0} m, so this is set to \"Across tracks\" automatically")));
                        if (Settings.ClassicTurn == 0) Show("ClassicRear", (gates, OnlyOverJa, OnlyOverEn));
                    }
                }
                bool own = OwnHouse;        // a building of its own shape: nothing about the usual hall matters
                if (!own && (ground || any || road && m_ToGround)) Show("Entry");
                if (!head && !own && !(classic && (cut || grand)) /* its size decides */) Show("Hall", (classic && !road && !noQuarter && Settings.ClassicQuarter != 0 && !gates, "「線路の横の駅舎の向き」が「標準」のときだけ変えられます", En("Can only be changed when \"Hall direction (beside tracks)\" is set to \"Standard\"")), (gates, "地上駅舎と改札口には、長さの設定はありません", En("Halls beside the tracks and ticket gates have no length setting")));
                // over a road the stairs are always inside, where there are none
                if (!head && !road && !own) Show("Escalators", (classic && shown && !gates && m_Shape.Front != 0 && !m_Rises && !ModernStation.CanMove(m_Shape), "この駅舎の階段は途中で折り返すので、エスカレーターは付きません", En("The stairs in this hall double back halfway, so no escalators are added")),
                    (shown && m_Shape.Front != 0 && !m_Rises && !ModernStation.CanMove(m_Shape),
                    gates ? "駅舎への階段がない駅なので、付きません" : "直通のエスカレーターを通すには、駅舎が短すぎます。「駅舎の長さ」を長くするか、「階段を建物の中に入れる」をオフにすると付きます",
                    gates ? En("This station has no stairs to a hall, so no escalators are added") : En("This hall is too short for escalators running straight to the platforms. Increase \"Hall length\" or turn off \"Stairs inside the station hall\"")));
                if (high && !classic) Show("Facing", (m_NoDoors.Ja != null, NoDoors.Ja, NoDoors.En));
                if (high && !classic && Settings.ToStreet && m_NoDoors.Ja == null) Show("SideDoors", (m_NoFlanks.Ja != null, m_NoFlanks.Ja, m_NoFlanks.En));
                if (high && !classic) Show("Inside");
                if (cross && !classic) Show("Wrap", (shown && m_WrapLost.Ja != null, "ここでは使えません：" + m_WrapLost.Ja, En("Not available here: ") + m_WrapLost.En));
                if ((high || road) && Settings.Building.Can(Form.Road)) Show("OverRoad");

                // the platforms
                if (Single && !cross) Show("SingleSide"); else Show("Outside");
                if (cross || ground && shown && m_Shape.Plan.Platforms.Length > 1) Show("FootBridge");
                if (classic) Show("PlatformHeight");
                Show("Doors");
                if (!head) Show("Turning");      // at a terminus trains always go back again
                Show("Joined");

                // the columns under them
                if (high || shown && m_Shape.AnyElevated && m_Shape.Over == null)      // where tracks cross, too
                {
                    Show("Posts");
                    Show("PostShape", (Settings.Posts.None, "「柱の間隔」が「なし」なので、柱は立ちません", En("No columns, as \"Column spacing\" is set to \"None\"")));
                    Show("PostSize", (Settings.Posts.None, "「柱の間隔」が「なし」なので、柱は立ちません", En("No columns, as \"Column spacing\" is set to \"None\"")));
                }

                // what is built over, under and beside them
                if (!cross && !any && !road && !own && !classic) Show("Tower", (gates, OverTracksJa, OverTracksEn));
                if (!any && !cut)      // where tracks cross it is over the upper one
                {
                    float width = shown ? ModernStation.RoofWidth(m_Shape.Plan) : 0f;
                    Show("GreatRoof",
                        (shown && !cross && m_Shape.Halt != null, "改札口だけの小さな駅には付けられません", En("Not for a small station with ticket gates only")),
                        (shown && m_Shape.Elevated && m_Shape.Tower > 0, "高架駅では「駅の上のビル」と一緒には使えません", En("Not with \"Building above the station\" on an elevated station")),
                        (!classic && width > ModernStation.WidestRoof, $"駅の幅が {ModernStation.WidestRoof:0} m を超えるので付けられません（今は {width:0} m）", En($"The station is wider than {ModernStation.WidestRoof:0} m (now {width:0} m)")));
                }
                if (Settings.CanLink && !cross && !any && !cut && !road && !own && !classic) Show("Links", (gates, OverTracksJa, OverTracksEn));
                if (!classic && (high || shown && m_Shape.AnyElevated && m_Shape.Over == null)) Show("Shops");      // where tracks cross, too
                if (!any) Show("Paving");
                if (!cross && !any && !road && !own && !classic) Show("Beside", (gates, OverTracksJa, OverTracksEn));
                return string.Join("\n", r);
            }
        }

        private string m_WholeOf, m_Whole;
        private float m_WholeNext;

        /// <summary>What tracks a station of another maker needs, in place of the choices about tracks: there are none for it. Empty for all other buildings.</summary>
        public string Whole
        {
            get
            {
                if (!(Settings.Building.Station is string asset)) return "";
                string of = asset + "\t" + Mod.Tongue;
                if (of == m_WholeOf && UnityEngine.Time.unscaledTime < m_WholeNext) return m_Whole;
                Guest g = Guests.Measure(asset, out _);
                m_WholeOf = of;
                m_WholeNext = g != null ? float.MaxValue : UnityEngine.Time.unscaledTime + 5f;      // it may still come
                string size = g == null ? "" : Mod.Japanese ? $"長さ：{g.Length:0} m（変えられません）\n高さ：地面から {-g.Ground - Guest.Give:0.0}〜{-g.Ground + Guest.Give:0.0} m\n" : En($"Length: {g.Length:0} m, fixed\nHeight: {-g.Ground - Guest.Give:0.0} to {-g.Ground + Guest.Give:0.0} m above the ground\n");
                return m_Whole = Mod.Japanese ? $"元の駅の形のまま建てるデザインです\n線路：間隔 4 m の複線 1 組だけ。隣の線路やクロスする線路は含められません\n{size}カーブ：半径 {GuestRadius:0} m 以上　坂：{GuestSlope * 1000f:0} ‰ まで"
                    : En($"This design keeps the shape of the original station\nTracks: only one double track, 4 m apart; adjacent or crossing tracks cannot be included\n{size}Curves: radius {GuestRadius:0} m or more; slope: up to {GuestSlope * 100f:0}%");
            }
        }

        /// <summary>The building the player chose is not made for tracks like these.</summary>
        private void CheckForm()
        {
            Building building = Settings.Building;
            if (m_Role != Role.None || m_Form == Form.None || building.Can(m_Form)) return;
            var ja = new List<string>();
            var en = new List<string>();
            foreach (Form form in Building.Kinds) if (building.Can(form)) { ja.Add(NameOf(form).Ja); en.Add(NameOf(form).En); }
            Refuse($"「{building.TitleJa}」は{NameOf(m_Form).Ja}に対応していません（使えるのは{string.Join("・", ja)}）。別の駅のデザインか、別の線路を選んでください",
                En($"\"{building.Title.In(Mod.Tongue)}\" cannot be built {NameOf(m_Form).En}, only {string.Join(En(", "), en)}. Choose another station design or other tracks"));
        }

        private static (string Ja, string En) NameOf(Form form)
        {
            switch (form)
            {
                case Form.Ground: return ("地上駅", En("on the ground"));
                case Form.Elevated: return ("高架駅", En("on an elevated track"));
                case Form.Road: return ("道路の上の駅", En("over a road"));
                case Form.Slope: return ("斜面の駅", En("on a slope"));
                case Form.Cut: return ("掘割の駅", En("in a trench"));
                case Form.Cross: return ("クロス駅", En("where tracks cross"));
                default: return ("行き止まりの駅", En("as a terminus"));
            }
        }
    }
}
