using System.Collections.Generic;
using System.IO;
using Colossal.Localization;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Serialization;
using StationStudio;

namespace StationDisplayProto
{
    /// <summary>
    /// Prototype: stations made by StationStudio in the game. The tool behind the
    /// button at the top left makes one along a track between two clicks: a building where trains stop and people walk from the street to the platforms.
    /// </summary>
    public class Mod : IMod
    {
        public const string Version = "0.99.20";
        /// <summary>Where the mod lies.</summary>
        public static string Folder { get; private set; } = "";

        /// <summary>The language of the game as plugins write it: "en", "de", "pt-BR" ...</summary>
        public static string Tongue
        {
            get
            {
                string id = GameManager.instance.localizationManager.activeLocaleId ?? "en-US";
                return System.Array.IndexOf(StationStudio.Names.Languages, id) >= 0 ? id : id.Split('-')[0];
            }
        }
        /// <summary>The languages the mod is written in. In all others the game shows the English texts.</summary>
        public static readonly string[] Locales = { "en-US", "ja-JP", Chinese.Simplified, Chinese.Traditional };
        public static bool Japanese => GameManager.instance.localizationManager.activeLocaleId == "ja-JP";

        public static readonly Journal Log = new Journal(LogManager.GetLogger("StationMaker").SetShowsErrorsInUI(false));

        public void OnLoad(UpdateSystem updateSystem)
        {
            Log.Info($"OnLoad v{Version}");
            try { if (GameManager.instance.modManager.TryGetExecutableAsset(this, out Colossal.IO.AssetDatabase.ExecutableAsset asset)) Folder = System.IO.Path.GetDirectoryName(asset.path); }
            catch (System.Exception e) { Log.Error(e, "The folder of the mod is not known"); }
            foreach (string locale in Locales)
            {
                GameManager.instance.localizationManager.AddSource(locale, new MemorySource(Texts(locale)));
            }
            Settings.Load(GameManager.instance.localizationManager.activeLocaleId);
            Log.Info($"Settings: longest {Settings.Longest} m, signs in {Settings.Language}, station names {Settings.Names}, crossing track {Settings.Cross}, ground hall {Settings.Entry}, further {Settings.Further}, footbridge {Settings.FootBridge}, one building {Settings.Wrap}, great roof {Settings.GreatRoof}, paving {Settings.Paving}, doors {Settings.Doors}, turning {Settings.Turning}, tracks parts of it {Settings.Joined}, escalators {Settings.Escalators}, shops {Settings.Shops}, tracks beside {Settings.Neighbours}, platforms outside {Settings.Outside}, stairs inside {Settings.Inside}, halls at the end of tracks {Settings.Terminus}, stories above {Settings.Tower}, stories beside {Settings.Mall}, covered ways {Settings.Links}, over roads {Settings.OverRoad}, hall {Settings.Hall}, look {Settings.Look}");
            Shortcut.Start(this);
            Library.Start();
            // Before PrefabSystem: it sets up prefabs marked Created, and that mark is gone at the end of the frame.
            // Registered after it (0.1.0), the stations were never set up and did not show in the menu.
            updateSystem.UpdateBefore<DisplaySystem, PrefabSystem>(SystemUpdatePhase.MainLoop);
            updateSystem.UpdateBefore<StationRecords, AllowBarrier<DeserializationBarrier>>(SystemUpdatePhase.Deserialize);     // the first of all
            updateSystem.UpdateBefore<PreSerialize<DisplaySystem>, BeginPrefabSerializationSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAfter<ForecourtAfterSave, EndPrefabSerializationSystem>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAt<SwitchRecords>(SystemUpdatePhase.Deserialize);     // does nothing there; the game keeps what registered systems have to say
            updateSystem.UpdateBefore<LevelSystem, Game.Tools.CourseSplitSystem>(SystemUpdatePhase.PostTool);
            updateSystem.UpdateBefore<MovedSystem, AllowBarrier<Game.Common.ModificationBarrier1>>(SystemUpdatePhase.Modification1);     // before anything of the game sees what the tools have done
            updateSystem.UpdateBefore<SwitchGuardSystem, Game.Tools.NodeReductionSystem>(SystemUpdatePhase.Modification2B);
            updateSystem.UpdateAfter<SwitchReleaseSystem, Game.Tools.NodeReductionSystem>(SystemUpdatePhase.Modification2B);
            updateSystem.UpdateAt<StopKeepSystem>(SystemUpdatePhase.Modification4);
            JointUndoSystem.Register(updateSystem);
            updateSystem.UpdateAfter<JointShapeSystem, Game.Net.GeometrySystem>(SystemUpdatePhase.Modification4);
            updateSystem.UpdateBefore<RailLaneSystem, Game.Net.LaneReferencesSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateAfter<DriveForkSystem, Game.Net.LaneReferencesSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateAfter<SupplySystem, Game.Buildings.RoadConnectionSystem>(SystemUpdatePhase.Modification4B);
            updateSystem.UpdateAt<ChangeSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateBefore<ZoneRoomSystem, Game.Tools.ValidationSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateBefore<HoldStopsSystem, Game.Tools.ValidationSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAfter<NetsAgainSystem, Game.Tools.ValidationSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAt<JointGroundSystem>(SystemUpdatePhase.ModificationEnd);     // before TerrainSystem
            updateSystem.UpdateAt<PoleSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAt<EntranceSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateBefore<PavementSystem, Game.Pathfind.LanesModifiedSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAfter<MoveCheckSystem>(SystemUpdatePhase.ModificationEnd);     // behind ModificationEndBarrier
            updateSystem.UpdateAt<EscalatorSystem>(SystemUpdatePhase.Rendering);
            updateSystem.UpdateAt<StationToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<SwitchToolSystem>(SystemUpdatePhase.ToolUpdate);
            updateSystem.UpdateAt<StationToolTooltipSystem>(SystemUpdatePhase.UITooltip);
            updateSystem.UpdateAt<StationPanelSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<StopNameSystem>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAfter<TrainWatchSystem, Game.Pathfind.PathfindResultSystem>(SystemUpdatePhase.MainLoop);     // before the simulation acts on them
        }

        /// <summary>What the game calls a station when nobody gave it a name.</summary>
        /// <summary>Tracks laid as one net, for the panel of what is selected.</summary>
        public static void NameTracks(StationStudio.TrackKind kind)
        {
            foreach (string locale in Locales)
            {
                bool ja = locale == "ja-JP";
                string Or(string english) => Chinese.Find(locale, english) ?? english;
                GameManager.instance.localizationManager.AddSource(locale, new MemorySource(new Dictionary<string, string>
                {
                    [$"Assets.NAME[{kind.Name}]"] = ja ? $"{(kind.Subway ? "地下鉄" : "鉄道")}の線路（{kind.Count} 本）" : string.Format(Or(kind.Subway ? "Subway Tracks ({0})" : "Train Tracks ({0})"), kind.Count),
                    [$"Assets.DESCRIPTION[{kind.Name}]"] = ja ? "何本かの線路を 1 本にまとめた線路です。" : Or("Several tracks laid as one."),
                }));
            }
        }

        public static void NameStations(IEnumerable<StaticObjectPrefab> stations)
        {
            var ja = new Dictionary<string, string>();
            var en = new Dictionary<string, string>();
            var posts = new HashSet<string>();
            foreach (StaticObjectPrefab station in stations)
            {
                string n = station.name;
                for (int i = 0; i < (Library.Of(station)?.Rows.Length ?? 0); i++)
                {
                    string row = Shops.RowName(n, i);
                    ja[$"Assets.NAME[{row}]"] = "高架下の店";
                    ja[$"Assets.DESCRIPTION[{row}]"] = "駅の線路の下に入っている店です。";
                    en[$"Assets.NAME[{row}]"] = "Shops under the Tracks";
                    en[$"Assets.DESCRIPTION[{row}]"] = "Shops under the tracks of a station.";
                }
                foreach (Library.CoveredWay way in Library.Of(station)?.Passages ?? System.Array.Empty<Library.CoveredWay>())
                {
                    string w = way.Prefab.name;
                    ja[$"Assets.NAME[{w}]"] = "連絡通路";
                    ja[$"Assets.UPGRADE_NAME[{w}]"] = "連絡通路";
                    ja[$"Assets.DESCRIPTION[{w}]"] = "近くの駅と結ぶ、屋根付きの通路です。";
                    ja[$"Assets.UPGRADE_DESCRIPTION[{w}]"] = "近くの駅と結ぶ、屋根付きの通路です。";
                    en[$"Assets.NAME[{w}]"] = "Covered Walkway";
                    en[$"Assets.UPGRADE_NAME[{w}]"] = "Covered Walkway";
                    en[$"Assets.DESCRIPTION[{w}]"] = "A covered walkway to a nearby station.";
                    en[$"Assets.UPGRADE_DESCRIPTION[{w}]"] = "A covered walkway to a nearby station.";
                }
                foreach (var (post, _) in Library.Of(station)?.Posts ?? System.Array.Empty<(StaticObjectPrefab, StationStudio.Post)>())
                {
                    if (!posts.Add(post.name)) continue;
                    ja[$"Assets.NAME[{post.name}]"] = "駅の柱";
                    ja[$"Assets.DESCRIPTION[{post.name}]"] = "高架のホームを支える柱です。";
                    en[$"Assets.NAME[{post.name}]"] = "Station Column";
                    en[$"Assets.DESCRIPTION[{post.name}]"] = "A column under an elevated platform.";
                }
                foreach (var (ground, _) in Library.Of(station)?.Grounds ?? System.Array.Empty<(StaticObjectPrefab, StationStudio.LevelGround)>())
                {
                    if (!posts.Add(ground.name)) continue;
                    ja[$"Assets.NAME[{ground.name}]"] = "駅舎下の地面";
                    ja[$"Assets.DESCRIPTION[{ground.name}]"] = "駅舎の下の地面を平らにします。";
                    en[$"Assets.NAME[{ground.name}]"] = "Ground under a Station Hall";
                    en[$"Assets.DESCRIPTION[{ground.name}]"] = "Keeps the ground level under the station hall.";
                }
                string shop = Shops.Name(n);       // only some have one
                ja[$"Assets.NAME[{shop}]"] = "駅前ビル";
                ja[$"Assets.DESCRIPTION[{shop}]"] = "駅と一緒に作った商業ビルです。";
                en[$"Assets.NAME[{shop}]"] = "Store Building";
                en[$"Assets.DESCRIPTION[{shop}]"] = "A commercial building made with the station.";
                string tower = Shops.TowerName(n);
                ja[$"Assets.NAME[{tower}]"] = "駅ビル";
                ja[$"Assets.DESCRIPTION[{tower}]"] = "駅の上に建つ商業ビルです。";
                en[$"Assets.NAME[{tower}]"] = "Building above the Station";
                en[$"Assets.DESCRIPTION[{tower}]"] = "A commercial building over the station.";
                ja[$"Assets.NAME[{n}]"] = "駅";
                ja[$"Assets.DESCRIPTION[{n}]"] = "線路に沿って作った駅です。";
                en[$"Assets.NAME[{n}]"] = "Station";
                en[$"Assets.DESCRIPTION[{n}]"] = "A station made along a track.";
            }
            if (ja.Count == 0) return;
            GameManager.instance.localizationManager.AddSource("ja-JP", new MemorySource(ja));
            GameManager.instance.localizationManager.AddSource("en-US", new MemorySource(en));
            foreach (string locale in new[] { Chinese.Simplified, Chinese.Traditional })
            {
                var zh = new Dictionary<string, string>();
                foreach (KeyValuePair<string, string> e in en) zh[e.Key] = Chinese.Find(locale, e.Value) ?? e.Value;
                GameManager.instance.localizationManager.AddSource(locale, new MemorySource(zh));
            }
        }

        private static Dictionary<string, string> Texts(string locale)
        {
            bool ja = locale == "ja-JP";
            string Or(string english) => Chinese.Find(locale, english) ?? english;
            var texts = new Dictionary<string, string>();
            foreach (Variant v in Variant.All)
            {
                texts[$"Assets.NAME[{v.Name}]"] = ja ? v.TitleJa : Or(v.TitleEn);
                texts[$"Assets.DESCRIPTION[{v.Name}]"] = ja
                    ? "自動生成した駅舎の見本です。飾りなので、列車は止まらず、人も入りません。"
                    : Or("A sample of a generated station hall. Decoration only: no trains stop here and nobody walks in.");
            }
            // the game asks for these where it lists a building's upgrades
            foreach (Annex a in Annex.All)
            {
                bool subway = a.What == Annex.Kind.Subway;
                string name = subway ? (ja ? "地下鉄の出入口" : Or("Subway Entrance")) : ja ? "バス・タクシー乗り場" : Or("Bus and Taxi Stops"), text = subway
                    ? ja ? "エスカレーターで地下のホームへ下りる出入口です。地下 20 m に、前の道路と平行な線路 200 m とホームができます。その両端に地下鉄の線路をつなぐと、路線の駅として使えます。" : Or("An entrance with escalators down to an underground platform. It comes with 200 m of track, 20 m deep and parallel to the road in front. Join subway tracks to both ends to use it as a stop on a line.")
                    : ja ? "バスとタクシーが道路から入れる乗り場と、待合所です。" : Or("Stops that buses and taxis can enter from the road, with a waiting room.");
                if (a.What == Annex.Kind.Court)
                {
                    bool small = a.Deep == 3;
                    string size = $"{a.Wide * 8} × {a.Deep * 8} m";
                    name = ja ? small ? "駅前ロータリー（小）" : "駅前ロータリー" : Or(small ? "Station Forecourt (small)" : "Station Forecourt");
                    text = ja ? $"バスとタクシーの乗り場、待合所、広場です。道路に面した {size} の場所に置きます。" : string.Format(Or("Bus and taxi stops, a waiting room and a plaza. Needs {0} along a road."), size);
                }
                foreach (string kind in new[] { "Assets.NAME", "Assets.UPGRADE_NAME" }) texts[$"{kind}[{a.Name}]"] = name;
                foreach (string kind in new[] { "Assets.DESCRIPTION", "Assets.UPGRADE_DESCRIPTION" }) texts[$"{kind}[{a.Name}]"] = text;
            }
            void Ui(string key, string japanese, string english) => texts["StationDisplayProto.UI." + key] = ja ? japanese : Chinese.Find(locale, "UI." + key) ?? english;
            Ui("Title", "Station Maker", "Station Maker");
            Ui("NewsKey", "更新内容", "What's new");
            Ui("NewsTitle", "Station Maker {0} の更新内容", "What's new in Station Maker {0}");
            Ui("News1", "モダン駅舎でもホームの高さを選べます", "Platform height for Modern stations");
            Ui("News1Text", "0.45 m・0.85 m・1.10 m の 3 種類です。新しく建てる駅の標準は 0.85 m で、ゲームの客車の床とほぼ同じ高さです。すでに建てた駅のホームの高さは変わりません。", "Choose 0.45 m, 0.85 m, or 1.10 m. New stations use 0.85 m by default, about level with the floor of the game's passenger trains. Existing stations keep their current platform height.");
            Ui("News2", "高架駅のすき間と、隠れていた店の看板を修正", "Fixed: gaps and hidden shop signs at elevated stations");
            Ui("News2Text", "線路の桁と、店や駅舎の壁の間にあったすき間をなくしました。低い高架の駅で、店の看板が一部隠れていたのも直しました。すでに建てた駅も直ります。", "The walls of the shops and the station hall now reach the underside of the viaduct. Shop signs are no longer partly hidden where the viaduct is low. Existing stations are fixed, too.");
            Ui("NewsFixed", "そのほかの修正", "Other fixes");
            Ui("NewsFixed1", "終点を決める前のプレビューが、決めた後の結果と違うことがある（大きな駅舎のクロス駅など）", "Before you set the end point, the preview could differ from the final result (for example, at crossing stations with a large hall)");
            Ui("NewsFixed2", "画面下の Station Maker のアイコンに押されて、右端のブルドーザーが隠れることがある（場所が足りないときは画面下のアイコンだけを隠します。画面左上のアイコンの表示は変わりません）", "On a crowded bottom bar, the Station Maker icon could push the bulldozer icon out of view (when space is tight, Station Maker now hides only its bottom icon; the one at the top left of the screen is not affected)");
            Ui("NewsFixed3", "「木の折り板屋根」のデザインで、ホームの幅によって天井の照明の一部またはすべてが見えないことがある（すでに建てた駅も直ります）", "With the \"Folded timber roof\" design, some or all of the ceiling lights were not visible over platforms of certain widths (existing stations are fixed, too)");
            Ui("NewsFixed4", "高さが約 6 m の高架駅で、「高架下の店」をオンにしても店が建たない（すでに建てた駅は、建て直すと店が入ります）", "At elevated stations where the tracks were about 6 m above ground, no shops were built even with \"Shops under the tracks\" turned on (rebuild existing stations to add the shops)");
            Ui("NewsFixed5", "地面が線路より 1 m ほど高い場所で、ホームの高さが 1.10 m のクラシック駅舎を建てられないことがある", "Classic stations with 1.10 m platforms sometimes could not be built where the ground was about 1 m higher than the tracks");
            Ui("NewsFixed6", "掘割の駅を建てられる条件の説明が分かりにくい（駅の片方の端は、地面と同じ高さでもかまいません）", "Unclear instructions for trench stations (one end of the station can be at ground level)");
            Ui("NewsMore", "前の版（0.99.19）の主な追加", "Highlights of the previous version (0.99.19)");
            Ui("NewsMore1", "新しいデザイン「クラシック駅舎」", "New design: Classic station");
            Ui("NewsMore2", "クロス駅の拡張（下の線路の高架、上下のホームを収める駅舎、上の線路の「大屋根」）", "More options for crossing stations (elevated lower tracks, one building enclosing the platforms on both levels, \"Arched roof\" over the upper tracks)");
            Ui("NewsMore3", "線路を敷くときの「高さ」に「水平に保つ」を追加", "\"Keep level\" option for \"Height\" when laying tracks");
            Ui("NewsMore4", "プレビュー中の駅のそばに、高さや長さ、建てられない理由を表示", "A label next to the station preview with its height, length, and the reason if it can't be built");
            Ui("NewsMore5", "MOD「Metro Train Through Service」と併用して地下鉄の駅になってしまった駅は、建て直すと鉄道の駅に戻ります", "If a station became a subway station when used with the mod \"Metro Train Through Service\", rebuild it to make it a train station again");
            Ui("NewsKept", "前の版で建てた駅は、そのまま使えます。", "Stations built with earlier versions still work.");
            Ui("GuideKey", "使い方", "Guide");
            Ui("GuideBack", "前へ", "Back");
            Ui("GuideNext", "次へ", "Next");
            Ui("GuideStart", "はじめる", "Start");
            Ui("GuideClose", "閉じる", "Close");
            Ui("GuideAgain", "次回も表示", "Show this next time");
            Ui("Guide1", "線路に沿って、駅を作ります", "Stations that follow your tracks");
            Ui("Guide1a", "カーブでも坂でも", "Curves and slopes");
            Ui("Guide1aText", "カーブや坂のある線路に、そのまま使える駅を作れます。列車が停まり、乗客が乗り降りします。", "Make working stations on curved and sloping tracks. Trains stop there, and people get on and off.");
            Ui("Guide1b", "はじめての方へ", "Before you start");
            Ui("Guide1bText", "ベータ版です。この MOD はセーブデータに影響します。初めて使う前に、都市を別の名前でセーブしておいてください。", "This is a beta version, and it affects your save files. Save your city under another name before you try it.");
            Ui("Guide1c", "この案内は", "This guide");
            Ui("Guide1cText", "メニューの右上の「使い方」で、いつでも開けます。メニューを開くキーは、その並びの「ショートカット」で変えられます。", "Open it again at any time with \"Guide\" at the top right of the menu. \"Shortcut\" beside it changes the keys that open the menu.");
            Ui("Guide1d", "7 種類の駅", "Seven kinds of stations");
            Ui("Guide1dText", "地上・高架・道路の上・斜面・掘割・クロス・行き止まり。次のページで紹介します。", "Ground, elevated, over a road, slope, trench, crossing, and terminus. See the next page.");
            Ui("Guide1e", "線路もまとめて敷けます", "Lay the tracks as well");
            Ui("Guide1eText", "「線路を敷く」のページで、何本も並べて敷いたり、1 本にまとめたり、渡り線を作ったりできます。", "On the \"Lay tracks\" page you can lay several tracks side by side or as one wide track, and build crossovers.");
            Ui("GuideTabWelcome", "はじめに", "Welcome");
            Ui("GuideTabKinds", "駅の種類", "Station types");
            Ui("GuideTabTracks", "線路を敷く", "Laying tracks");
            Ui("GuideTabLimits", "線路の条件", "Limits");
            Ui("GuideTabSteps", "駅を作る", "Building");
            Ui("GuideTabColors", "色の見方", "Colors");
            Ui("GuideTabExtras", "足せるもの", "Extras");
            Ui("GuideTabAfter", "できたら", "After building");
            Ui("GuideKinds", "作れる駅は 7 種類", "Seven kinds of stations");
            Ui("GuideKinds_ground", "地面と同じ高さの線路に。駅舎は線路の上か横、または改札口だけ。", "Tracks at ground level. A hall over or beside them, or ticket gates only.");
            Ui("GuideKinds_elevated", "地面から 5〜20 m の線路に。駅舎は線路の下。", "Tracks 5 to 20 m up. The hall is under them.");
            Ui("GuideKinds_road", "道路に沿って、その上を通る高架に。駅舎が道路をまたぎます。", "Elevated tracks above and along a road. The hall spans the road.");
            Ui("GuideKinds_slope", "片側が地上、反対側が高架になる坂の途中に。", "On a slope where one end is on the ground and the other is elevated.");
            Ui("GuideKinds_cut", "地面より 4〜11 m 低い線路に。上は空に開いています。片方の端は地上の高さでもかまいません。", "Tracks 4 to 11 m below the ground, open to the sky. One end may be at ground level.");
            Ui("GuideKinds_cross", "線路の約 10 m 上を、別の線路が横切る所に。下の線路は地上でも高架でもかまいません。", "Where one track crosses about 10 m above another. The lower track can be on the ground or elevated.");
            Ui("GuideKinds_head", "線路の端に。終点を線路の先端に合わせます。", "At the end of a track. Put the end point where the track ends.");
            Ui("GuideKindsNote", "種類は自動で決まります", "The type is chosen for you");
            Ui("GuideKindsNoteText", "線路の高さと地形から決まります。駅のデザインによっては、作れない種類もあります。", "It depends on the track height and the terrain. Some station designs don't support every type.");
            Ui("GuideTracks", "線路を敷く", "Laying tracks");
            Ui("GuideTracksa", "「線路を敷く」のページを使う", "Use the \"Lay tracks\" page");
            Ui("GuideTracksaText", "単線か複線を選んで敷きます。「1 本にまとめる」にすると、2〜6 本が並んだ線路を 1 本として敷けます。高さは、画面左の欄で変えます。", "Lay single or double tracks. Select \"One wide track\" to lay two to six tracks side by side as a single track. Set the height in the panel on the left of the screen.");
            Ui("GuideTracksb", "線路の間にホームを置くには", "For a platform between tracks");
            Ui("GuideTracksbText", "線路の間隔を 9.6 m 以上（高架は 9.9 m 以上）、19.3 m までにします。0.1 m ずつ変えられます。", "Keep the tracks 9.6 to 19.3 m apart (9.9 to 19.3 m when elevated). The spacing changes in steps of 0.1 m.");
            Ui("GuideTracksc", "間隔が狭いときは", "If the tracks are closer together");
            Ui("GuideTrackscText", "ホームは線路の外側に付きます。「外側にもホームを置く」はオンのままにします。", "The platforms go on the outside of the tracks. Leave \"Add outer platforms\" on.");
            Ui("GuideTrackse", "列車を隣の線路へ移らせるには", "To let trains change tracks");
            Ui("GuideTrackseText", "「渡り線を作る」を選び、線路の上で始点と終点をクリックします。同じ向きの線路が 2 本以上あるか、両方向の線路が必要です。", "Choose \"Build a crossover\" and click its start and end points on a track. You need at least two tracks running in the same direction or one two-way track.");
            Ui("GuideTracksd", "すでにある線路も使えます", "You can also use existing tracks");
            Ui("GuideTracksdText", "ゲームの線路ツールで敷いた線路や、Road Builder で作った複々線にも作れます。1 つの駅にまとめられるのは 16 本、幅 140 m までです。", "Tracks laid with the game's own tools work too, and so do four-track lines made with Road Builder. One station can include up to 16 tracks and be up to 140 m wide.");
            Ui("GuideLimits", "駅を作れる線路の目安", "Which tracks can have a station");
            Ui("GuideLimitsa", "長さ：80〜480 m", "Length: 80 to 480 m");
            Ui("GuideLimitsaText", "始点と終点の間の長さです。列車が何両収まるかは、「駅の最大の長さ」の下に出ます。", "Between the start and end points. How many cars fit is shown under \"Max station length\".");
            Ui("GuideLimitsb", "カーブ：半径 150 m 以上", "Curves: radius 150 m or more");
            Ui("GuideLimitsbText", "線路の上に駅舎を建てる所は 300 m 以上。幅が 80 m を超える駅は、全体で 180 m 以上が目安です。", "Use a curve radius of at least 300 m where the hall spans the tracks. For stations wider than 80 m, aim for a radius of at least 180 m throughout the station.");
            Ui("GuideLimitsc", "坂：3% まで", "Slope: up to 3%");
            Ui("GuideLimitscText", "駅舎を建てる所は 1.5% までです。", "Up to 1.5% where the hall stands.");
            Ui("GuideLimitsd", "高さ：左の図の青い範囲", "Height: the blue ranges on the left");
            Ui("GuideLimitsdText", "高架は 5〜20 m、掘割は 4〜11 m 下。地上の駅は、地面との差が 1.5 m までです。", "Elevated: 5 to 20 m up. Trench: 4 to 11 m down. A ground station may be up to 1.5 m above or below the ground.");
            Ui("GuideLimitse", "合わないときは", "If the track does not fit");
            Ui("GuideLimitseText", "赤くなって理由が出ます。始点と終点の位置をずらすか、地面をならしてください。", "It turns red and says why. Move the start and end points, or level the ground.");
            Ui("GuideExtras", "駅に足せるもの", "What you can add");
            Ui("GuideExtrasa", "ホームと柱", "Platforms and columns");
            Ui("GuideExtrasaText", "跨線橋、エスカレーター、大屋根、ホーム柵。単線は両側にもホームを置けます。高架の柱は、間隔・形・太さを選べます。", "A footbridge, escalators, an arched roof, platform doors; platforms on both sides of a single track. For elevated tracks, choose the spacing, shape and thickness of the columns.");
            Ui("GuideExtrasb", "駅前", "In front of the station");
            Ui("GuideExtrasbText", "バス・タクシー乗り場、5 種類の広場、駐輪場、商業ビルから 1 つ選べます。", "One of these: bus and taxi stops, a plaza (five kinds), bike parking, or a store building.");
            Ui("GuideExtrasc", "店", "Shops");
            Ui("GuideExtrascText", "高架下の店や、駅の上の 5〜20 階のビル。会社が入って営業します。", "Shops under elevated tracks, or a building of 5 to 20 stories above the station. Businesses move in and run them.");
            Ui("GuideExtrasd", "2 か所目の出入口", "A second entrance");
            Ui("GuideExtrasdText", "駅舎の場所を選んだ後、もう一度線路の上をクリックすると、駅舎や改札口を足せます。", "After choosing where the hall goes, click the track again to add another hall or ticket gates.");
            Ui("GuideExtrase", "看板", "Signs");
            Ui("GuideExtraseText", "メニューの右上の「設定」で、看板の言語と駅名の表示を選べます。", "Under \"Settings\" at the top right of the menu, choose the language of the signs and whether to show the station name.");
            Ui("Guide2", "駅の作り方", "How to make a station");
            Ui("Guide2a", "駅のデザインとパターンを選ぶ", "Choose a station design and variant");
            Ui("Guide2aText", "下のメニューの左側です。後で変えても、選んだ線路はそのまま残ります。", "On the left of the menu below. You can change them later; the tracks you chose stay selected.");
            Ui("Guide2b", "線路の上で、始点と終点をクリック", "Click the start and end points on a track");
            Ui("Guide2bText", "敷いてある地上・高架の線路を使います。右クリックで 1 つ前に戻り、何も選んでいないときはメニューを閉じます。トンネルの線路にはまだ作れません。", "Use tracks you have laid, on the ground or elevated. Right-click to go one step back, or to close the menu when nothing is chosen. Tracks in tunnels can't have stations yet.");
            Ui("Guide2c", "この駅の設定を選ぶ", "Choose the settings for this station");
            Ui("Guide2cText", "その駅で使える設定だけが並びます。続けて線路の上をクリックすると、駅舎の場所を選べます。", "Only the settings this station can use are shown. Then click the track to choose where the hall goes.");
            Ui("Guide2d", "赤い「生成」を押す", "Press the red \"Build\" button");
            Ui("Guide2dText", "灰色のときは、まだ作れません。理由は「内容と生成」に出ます。", "While it is gray, the station can't be built yet; \"Overview & build\" says why.");
            Ui("Guide3", "プレビューの色の見方", "What the preview colors mean");
            Ui("Guide3a", "駅舎", "Station hall");
            Ui("Guide3aText", "黄色の所に、駅の建物が建ちます。", "The station hall will be built here.");
            Ui("Guide3b", "出入口", "Entrances");
            Ui("Guide3bText", "乗客が出入りする所です。近くに道路か歩道が必要です。", "Where people come and go. Each needs a road or sidewalk nearby.");
            Ui("Guide3c", "ホームや階段など", "Platforms, stairs, and so on");
            Ui("Guide3cText", "線路に沿って、始点から終点まで延びます。", "They follow the track from the start to the end.");
            Ui("Guide3d", "選べる場所", "Places you can choose");
            Ui("Guide3dText", "クリックすると、駅舎や出入口をそこに置けます。", "Click one to put the hall or an entrance there.");
            Ui("Guide3e", "作れない所", "Where you can't build");
            Ui("Guide3eText", "理由がカーソルのそばとメニューに出ます。", "The reason is shown next to the cursor and in the menu.");
            Ui("Guide4", "駅ができたら", "After you build it");
            Ui("Guide4a", "路線の停車駅にする", "Add it to a line");
            Ui("Guide4aText", "「路線を設定」のページから、ゲームの駅と同じように停車駅に選びます。", "On the \"Set up lines\" page, choose it as a stop, like any other station.");
            Ui("Guide4b", "道路や歩道とつなぐ", "Connect it to a road");
            Ui("Guide4bText", "出入口に、歩行者の道がつながっていないという印が出たら、近くに道路か歩道を敷いてください。", "If an entrance shows the icon for a missing pedestrian connection, build a road or sidewalk near it.");
            Ui("Guide4c", "あとから足す・作り直す", "Add to it or rebuild it");
            Ui("Guide4cText", "駅をクリックすると、バス・タクシー乗り場や地下鉄の出入口を足せます。ほかの設定を変えるときは、駅を撤去して作り直します。", "Click the station to add bus and taxi stops or subway entrances. For other changes, demolish and rebuild the station.");
            Ui("Guide4d", "この MOD を外す前に", "Before you remove this mod");
            Ui("Guide4dText", "Station Maker で作った駅と、「1 本にまとめる」で敷いた線路を、すべて撤去してください。", "Demolish all stations made with Station Maker first, and all tracks laid with \"One wide track\".");
            Ui("Hint", "敷いてある線路の上で、駅の始点と終点をクリックします。", "Click the start and end points of the station on a track you have laid.");
            Ui("Kind", "駅のデザインとパターン", "Station design and variant");
            Ui("SignsTitle", "設定", "Settings");
            Ui("Set", "この駅の設定", "Settings for this station");
            Ui("Set_ground", "地上駅の設定", "Ground station settings");
            Ui("Set_elevated", "高架駅の設定", "Elevated station settings");
            Ui("Set_road", "道路の上の駅の設定", "Settings for a station over a road");
            Ui("Set_slope", "斜面の駅の設定", "Slope station settings");
            Ui("Set_cut", "掘割の駅の設定", "Trench station settings");
            Ui("Set_cross", "クロス駅の設定", "Crossing station settings");
            Ui("Set_head", "行き止まりの駅の設定", "Terminus settings");
            Ui("SetNothing", "このデザインの駅は、元の形のまま建てます。選ぶ設定はありません。", "Stations with this design retain their original shape. There are no settings to adjust.");
            Ui("SetNone", "線路上の始点を選び、線路に沿ってカーソルを終点のほうへ動かしてください。駅が十分な長さになると、その駅で使える設定がここに出ます。", "Choose a start point on a track, then move the cursor along it toward the end point. Once the station is long enough, its settings appear here.");
            Ui("Form_ground", "地上", "Ground");
            Ui("Form_elevated", "高架", "Elevated");
            Ui("Form_road", "道路の上", "Over a road");
            Ui("Form_slope", "斜面", "Slope");
            Ui("Form_cut", "掘割", "Trench");
            Ui("Form_cross", "クロス", "Crossing");
            Ui("Form_head", "行き止まり", "Terminus");
            Ui("Page_Hall", "駅舎", "Hall");
            Ui("Page_Platforms", "ホーム", "Platforms");
            Ui("Page_Posts", "柱", "Columns");
            Ui("Page_Extras", "建物・飾り", "Buildings & extras");
            Ui("Page_Beside", "駅前", "In front");
            Ui("LookBy", "作者：", "by ");
            Ui("PluginsBad", "プラグインのエラー：", "Plugin errors: ");
            Ui("Neighbours", "隣の線路も駅に含める", "Include adjacent tracks");
            Ui("Cross", "クロスする線路を駅に含める", "Include crossing track");
            Ui("NeighboursNote", "線路の間が 9.6〜19.3 m（高架は 9.9 m〜）なら島式ホームを設置。", "Island platforms go in gaps of 9.6 to 19.3 m (from 9.9 m when elevated).");
            Ui("Outside", "外側にもホームを置く", "Add outer platforms");
            Ui("SingleSide", "単線のホーム", "Platforms on a single track");
            Ui("SingleSide0", "片側", "One side");
            Ui("SingleSide1", "反対側", "Other side");
            Ui("SingleSide2", "両側", "Both sides");
            Ui("SingleSideNote0", "線路の片側だけに置きます。線路の左右どちらかをクリックしても選べます。", "On one side only. You can also click beside the track to choose the side.");
            Ui("SingleSideNote1", "「片側」とは反対の側だけに置きます。", "Only on the side opposite to \"One side\".");
            Ui("SingleSideNote2", "両側に置きます。上りと下りで、別々のホームを使えます。", "On both sides, so that each direction can have its own platform.");
            Ui("OutsideNote", "島式ホームに面していない一番外側の線路に、片側ホームを付けます。", "Adds a side platform to outermost tracks that have no island platform.");
            Ui("Inside", "階段を建物の中に入れる", "Stairs inside the station hall");
            Ui("InsideNoteOn", "ホームへの階段が、駅舎の中で折り返しながら上ります。", "The stairs to the platforms zigzag up inside the hall.");
            Ui("InsideNoteOff", "ホームへの階段が、駅舎の外へ長くまっすぐ伸びます。エスカレーターも付けられます。", "Long, straight stairs to the platforms, outside the hall. Escalators can be added too.");
            Ui("Report", "不具合を報告", "Report a problem");
            Ui("Idea", "要望を送る", "Suggest an idea");
            Ui("Hall", "駅舎の長さ", "Hall length");
            Ui("Hall0", "15 m", "15 m");
            Ui("Entry", "地上の駅舎", "Ground station hall");
            Ui("Entry0", "線路の上", "Over the tracks");
            Ui("Entry1", "地上駅舎", "Beside the tracks");
            Ui("Entry2", "改札口だけ", "Ticket gates only");
            Ui("EntryNote0", "線路をまたぐ駅舎です。階段で、どのホームへも下りられます。", "A hall over the tracks, with stairs down to every platform.");
            Ui("EntryNote1", "線路の横に建つ駅舎です。改札口からそのまま手前のホームへ入れます。ほかのホームへは跨線橋で渡ります。", "A hall beside the tracks. The ticket gates lead straight onto the near platform; a footbridge leads to the others.");
            Ui("EntryNote2", "駅舎を建てずに、ホームの裏に改札口だけを置く小さな駅です。ほかのホームへは跨線橋で渡ります。", "No hall: a small station with only ticket gates behind a platform; a footbridge leads to the others.");
            Ui("EntrySlope", "斜面の駅では、地上側に使います。", " On a slope, this applies to the side at ground level.");
            Ui("Hall1", "30 m", "30 m");
            Ui("Hall2", "45 m", "45 m");
            Ui("Hall3", "75 m", "75 m");
            Ui("Hall4", "120 m", "120 m");
            Ui("HallNote0", "標準の長さの駅舎です。短い駅にも建てられます。", "The standard length. Fits short stations too.");
            Ui("HallNote1", "標準の 2 倍の駅舎です。ホームも長めに要ります。", "Twice the standard length; needs longer platforms.");
            Ui("HallNote2", "中に売店とベンチが増えます。長い駅に向いています。", "With more shops and seats inside; for long stations.");
            Ui("HallNote3", "大きな駅舎です。まっすぐに近い、長い駅に向いています。高架駅では、ホームへの階段が 3 か所になります。", "A large hall, for long stations that are nearly straight. At an elevated station, it has stairs to the platforms in three places.");
            Ui("HallNote4", "いちばん長い駅舎です。まっすぐに近い、とても長い駅に向いています。高架駅では、ホームへの階段が 3 か所になります。線路の上の駅舎では、改札口から階段まで少し歩きます。", "The longest hall, for very long stations that are nearly straight. At elevated stations, stairs lead to the platforms in three places. If the hall is over the tracks, it's a short walk from the ticket gates to the stairs.");
            Ui("Tower", "駅の上のビル", "Building above the station");
            Ui("TowerNote0", "ビルは建てません。階数を選ぶと、駅を包むビルになります。", "No building. Choose a number of stories for a building around the station.");
            Ui("TowerNote5", "駅の上に 5 階分のビルが建ちます。駅とは別の商業の建物で、衣料品の店が入ります。", "A 5-story commercial building above the station, separate from it, with clothing stores.");
            Ui("TowerNote10", "駅の上に 10 階分のビルが建ちます。駅とは別の商業の建物で、家電の店が入ります。", "A 10-story commercial building above the station, separate from it, with electronics stores.");
            Ui("TowerNote15", "駅の上に 15 階分のビルが建ちます。駅とは別の商業の建物で、レストランが入ります。", "A 15-story commercial building above the station, separate from it, with restaurants.");
            Ui("TowerNote20", "駅の上に 20 階分のビルが建ちます。駅とは別の商業の建物で、レストランが入ります。", "A 20-story commercial building above the station, separate from it, with restaurants.");
            Ui("Tower0", "なし", "None");
            Ui("Mall", "広場の代わりにビル（階数）", "Building instead of plaza (stories)");
            Ui("MallNote0", "駅前には何も置きません。上の絵か、ビルの階数を選べます。", "Nothing in front of the station. Choose a picture above, or a number of stories for a store building.");
            Ui("MallNote25", "バスとタクシーが実際に使える乗り場です。タクシーには営業所が必要です。", "Working bus and taxi stops. Taxis need a taxi depot.");
            Ui("MallNote1", "花壇のある広場です（飾り）。", "A plaza with flower beds (decorative only).");
            Ui("MallNote21", "石畳と並木の広場です（飾り）。", "A stone-paved plaza lined with trees (decorative only).");
            Ui("MallNote22", "水盤のある広場です（飾り）。", "A plaza with a reflecting pool (decorative only).");
            Ui("MallNote23", "大きな屋根の付いた広場です（飾り）。", "A plaza with a large canopy (decorative only).");
            Ui("MallNote24", "木の床の広場です（飾り）。", "A plaza with a wooden deck (decorative only).");
            Ui("MallNote2", "自転車置き場です（飾り）。", "Bike parking (decorative only).");
            Ui("MallNote3", "3 階建てのビルです。駅とは別の商業の建物で、食料品の店が入ります。", "A 3-story commercial building, separate from the station, with grocery stores.");
            Ui("MallNote6", "6 階建てのビルです。駅とは別の商業の建物で、衣料品の店が入ります。", "A 6-story commercial building, separate from the station, with clothing stores.");
            Ui("MallNote10", "10 階建てのビルです。駅とは別の商業の建物で、家電の店が入ります。", "A 10-story commercial building, separate from the station, with electronics stores.");
            Ui("MallNote15", "15 階建てのビルです。駅とは別の商業の建物で、レストランが入ります。", "A 15-story commercial building, separate from the station, with restaurants.");
            Ui("MallAgain", "もう一度押すと、「なし」に戻ります。", " Click again to return to \"None\".");
            Ui("Square1", "花壇", "Flower beds");
            Ui("Square21", "石畳と並木", "Stone & trees");
            Ui("Square22", "水盤", "Water");
            Ui("Square23", "屋根付き広場", "Canopy");
            Ui("Square24", "木の広場", "Wooden deck");
            Ui("Square2", "駐輪場", "Bike parking");
            Ui("Square25", "バス・タクシー", "Bus and taxi");
            Ui("Links", "近くの駅とつなぐ", "Connect to nearby stations");
            Ui("LinksNote", "オンにすると、120 m 以内にある駅と屋根付きの通路でつなぎます。外へ出ずに乗り換えられます。", "When on, covered walkways link it to stations within 120 m, so passengers can transfer without going outside.");
            Ui("Facing", "出入口の向き", "Entrance facing");
            Ui("Facing0", "線路の脇", "Beside the tracks");
            Ui("Facing1", "交差する道路", "Crossing road");
            Ui("FacingNote0", "線路の脇に付きます。駅舎の場所をクリックするとき、カーソルがある側が正面になります。", "Entrances go beside the tracks. When you click to place the hall, the side your cursor is on becomes the front.");
            Ui("FacingNote1", "駅の下を横切る道路に向けて、駅舎の端に付きます。駅舎は道路のすぐ手前に寄せます。", "Entrances are at the end of the hall facing the road that passes under the station. The hall is placed just before the road.");
            Ui("SideDoors", "側面の出入口", "Side entrances");
            Ui("SideDoors0", "なし", "None");
            Ui("SideDoors1", "片側", "One side");
            Ui("SideDoors2", "両側", "Both sides");
            Ui("SideDoorsNote0", "出入口は、交差する道路の側だけになります。", "Entrances are only on the side of the hall facing the crossing road.");
            Ui("SideDoorsNote1", "駅舎の側面にも、改札口のある出入口を 1 か所付けます。道路の手前の白い線をクリックするとき、カーソルがある側に付きます。", "Adds an entrance with ticket gates on one side of the hall. It goes on the side your cursor is on when you click the white line just before the road.");
            Ui("SideDoorsNote2", "駅舎の両方の側面にも、改札のある出入口を付けます。", "Entrances with ticket gates on both sides of the hall as well.");
            Ui("OverRoad", "道路の上に駅舎を作る", "Station hall over a road");
            Ui("OverRoadNote", "線路の半分以上が、下の道路に沿っているときに使います（高さ約 12 m 以上）。", "Use this when the track is at least about 12 m high and runs directly over a road for at least half its length.");
            Ui("GreatRoof", "大屋根", "Arched roof");
            Ui("GreatRoofCross", "クロス駅では、上の線路とホームだけを覆います。", " At a crossing station, it covers only the upper tracks and platforms.");
            Ui("GreatRoofNoteClassic", "線路とホーム全体を、ガラスの天窓が並ぶ緑の鉄骨の屋根で覆います。", "Covers all tracks and platforms with a roof of green ironwork and long glass skylights.");
            Ui("GreatRoofNote", "線路とホーム全体を、1 つのアーチの屋根で覆います（幅 70 m まで）。", "One arched roof over all tracks and platforms, up to 70 m wide.");
            Ui("Shops", "高架下の店", "Shops under the tracks");
            Ui("ShopsNote", "高架駅の線路の下を、アーチの並ぶ店にします（低密度の商業）。道路の所は空けます。", "Elevated stations: arches with shops under the tracks (low-density commercial). Roads are left clear.");
            Ui("Paving", "駅の両脇の舗装", "Paving beside the station");
            Ui("PavingNoteOn", "駅の両脇の地面を、端から端まで舗装します。", "Paves the ground on both sides of the station, along its full length.");
            Ui("PavingNoteOff", "出入口の前だけを舗装します。ほかの地面はそのまま残ります。", "Paves only the ground in front of the entrances and leaves the rest as it is.");
            Ui("ClassicSize", "駅舎の大きさ", "Building size");
            Ui("ClassicSize0", "小", "Small");
            Ui("ClassicSize1", "標準", "Standard");
            Ui("ClassicSize2", "大", "Large");
            Ui("ClassicSize3", "特大", "Huge");
            Ui("ClassicSize4", "壮大", "Grand");
            Ui("ClassicSizeNote0", "幅は約 50 m、両脇の棟を付けると約 80 m です。", "About 50 m wide, or 80 m with side wings.");
            Ui("ClassicSizeNote1", "幅は約 62 m、両脇の棟を付けると約 92 m です。", "About 62 m wide, or 92 m with side wings.");
            Ui("ClassicSizeNote2", "幅は約 99 m、両脇の棟を付けると約 129 m です。", "About 99 m wide, or 129 m with side wings.");
            Ui("ClassicSizeNote3", "幅は約 136 m、両脇の棟を付けると約 208 m です。", "About 136 m wide, or 208 m with side wings.");
            Ui("ClassicSizeNote4", "「特大」より幅が狭く、背が高く、奥行きも深い駅舎です。両脇の棟を付けると幅は約 152 m（棟なしは約 47 m）、奥行きは約 100 m、高さは約 36 m です。広く平らな土地が必要です。線路の上には建てられません。棟の端から約 24 m 以内に道路があると、そこの扉からも出入りできます。", "Narrower than Huge, but taller and deeper: about 36 m high, 100 m deep and 47 m wide, or 152 m wide with side wings. Needs a large, level site. Cannot be built over the tracks. If a road runs within about 24 m of the outer end of a wing, passengers can also use the doors there.");
            Ui("ClassicWings", "両脇の低い棟", "Low side wings");
            Ui("ClassicWingsNoteOn", "大広間の両脇に、低い棟を付けます。", "Adds a lower wing on each side of the main hall.");
            Ui("ClassicWingsNoteOff", "大広間の建物だけにします。", "Main hall only.");
            Ui("ClassicQuarter", "線路の横の駅舎の向き", "Hall direction (beside tracks)");
            Ui("ClassicQuarter0", "標準", "Standard");
            Ui("ClassicQuarter1", "右に 90 度", "90° right");
            Ui("ClassicQuarter2", "左に 90 度", "90° left");
            Ui("ClassicQuarterNote0", "駅舎の正面（列柱のある側）が、線路と反対の側を向きます。", "The columned front faces away from the tracks.");
            Ui("ClassicQuarterNote1", "駅舎を上から見て右回りに 90 度回し、正面（列柱のある側）を線路に沿う向きにします。改札口は駅舎の線路側の端に付きます。駅舎の正面側に道路が必要です。", "Turns the hall 90° clockwise, seen from above, so that its columned front faces along the tracks. The ticket gates are at the end of the hall next to the tracks, and a road is needed in front of the hall.");
            Ui("ClassicQuarterNote2", "駅舎を上から見て左回りに 90 度回し、正面（列柱のある側）を線路に沿う向きにします。改札口は駅舎の線路側の端に付きます。駅舎の正面側に道路が必要です。", "Turns the hall 90° counterclockwise, seen from above, so that its columned front faces along the tracks. The ticket gates are at the end of the hall next to the tracks, and a road is needed in front of the hall.");
            Ui("ClassicTurn", "線路の上の駅舎の向き", "Hall direction (over tracks)");
            Ui("ClassicTurn0", "線路と平行", "Along tracks");
            Ui("ClassicTurn1", "線路と直角", "Across tracks");
            Ui("ClassicTurnNote0", "列柱のある正面が、線路の横の道路を向きます。駅舎は線路に沿って延びます。線路全体の幅が 60 m 以内のときに使えます。", "The columned front faces the street beside the tracks, and the hall runs along them. Available when the total width of the tracks is 60 m or less.");
            Ui("ClassicTurnNote1", "駅舎が線路をまたぎ、列柱の正面が線路の先を向きます。長さは線路の幅で決まります。", "The hall spans the tracks, and its columned front faces along them. Its length depends on the width of the tracks.");
            Ui("ClassicRear", "駅舎の裏側", "Back of the hall");
            Ui("ClassicRear0", "列柱", "Columns");
            Ui("ClassicRear1", "簡素", "Plain");
            Ui("ClassicRearNote0", "裏側にも、正面と同じ列柱を付けます。", "The back has the same row of columns as the front.");
            Ui("ClassicRearNote1", "裏側は、縦長の窓が並ぶ平らな壁にします。", "The back is a flat wall with a row of tall windows.");
            Ui("PlatformHeight", "ホームの高さ", "Platform height");
            Ui("PlatformHeight0", "0.45 m", "0.45 m");
            Ui("PlatformHeight1", "0.85 m", "0.85 m");
            Ui("PlatformHeight2", "1.10 m", "1.10 m");
            Ui("PlatformHeightNote0", "ゲーム本体の鉄道駅と同じ高さです。", "Same as the game's own train stations.");
            Ui("PlatformHeightNote1", "ゲーム本体の客車の床に合う高さです（標準）。", "Level with the floor of the game's own passenger cars (default).");
            Ui("PlatformHeightNote2", "地下鉄など、床の高い車両に合う高さです。", "Suits subway cars and other high-floor trains.");
            Ui("Posts", "柱の間隔", "Column spacing");
            Ui("Posts0", "10 m", "10 m");
            Ui("Posts1", "15 m", "15 m");
            Ui("Posts2", "20 m", "20 m");
            Ui("Posts3", "なし", "None");
            Ui("PostsNote0", "ホームの下に、約 10 m おきに柱を立てます（標準）。", "Columns under the platforms, about 10 m apart (default).");
            Ui("PostsNote1", "ホームの下に、約 15 m おきに柱を立てます。", "Columns under the platforms, about 15 m apart.");
            Ui("PostsNote2", "ホームの下に、約 20 m おきに柱を立てます。", "Columns under the platforms, about 20 m apart.");
            Ui("PostsNote3", "ホームの下に柱を立てません。線路を支える柱（ゲーム本体のもの）だけになります。", "No columns under the platforms. Only the game's own columns under the tracks remain.");
            Ui("PostShape", "柱の形", "Column shape");
            Ui("PostShape0", "四角", "Square");
            Ui("PostShape1", "丸", "Round");
            Ui("PostShapeNote0", "四角い柱です（標準）。", "Square columns (default).");
            Ui("PostShapeNote1", "丸い柱です。上の端だけ、ホームを受ける四角い台になります。", "Round columns, with a square top under the platform.");
            Ui("PostSize", "柱の太さ", "Column thickness");
            Ui("PostSize0", "細い", "Thin");
            Ui("PostSize1", "標準", "Standard");
            Ui("PostSize2", "やや太い", "Slightly thick");
            Ui("PostSize3", "太い", "Thick");
            Ui("PostSizeNote0", "すっきり見える、細い柱です（約 0.4 m）。", "Thin columns for a cleaner look, about 0.4 m.");
            Ui("PostSizeNote1", "標準の太さの柱です（約 0.6 m）。", "Standard thickness, about 0.6 m.");
            Ui("PostSizeNote2", "標準より少し太い柱です（約 0.9 m）。", "A little thicker than standard, about 0.9 m.");
            Ui("PostSizeNote3", "ゲーム本体の高架線路の柱と同じ太さです（約 2.3 m）。", "As thick as the game's own columns under elevated tracks, about 2.3 m.");
            Ui("Wrap", "駅舎の形", "Building layout");
            Ui("WrapOn", "一体型", "Both levels in one");
            Ui("WrapOff", "高架下のみ", "Under upper tracks");
            Ui("WrapNoteOn", "駅舎を下のホームの上まで広げて、上下のホームと階段を 1 つの建物に収めます。場所があれば、下の線路の反対側や、下の線路が行き止まりならその先にも、改札口ができます。上の線路が行き止まりなら、その先で上のホームどうしがつながります。「高架下の店」もオンで、下の線路のすぐ向こうに店があれば、駅舎はその店の手前まで延びます。", "Extends the station building over the lower platforms, bringing both levels and the stairs between them under one roof. If there is room, ticket gates are also added on the other side of the lower tracks and, if those tracks dead-end here, beyond their end. If the upper tracks dead-end here, a walkway beyond them connects the upper platforms. If \"Shops under the tracks\" is also on and there is a shop just across the lower tracks, the building extends right up to it.");
            Ui("WrapNoteOff", "改札のある駅舎は高架下だけに建てます。下のホームは、屋根だけの普通のホームになります。", "The hall is built only under the elevated track. The lower platforms have just the usual canopies.");
            Ui("FootBridge", "跨線橋", "Footbridge");
            Ui("FootBridgeNote", "駅舎や改札口から、線路をまたいでほかのホームへ渡れます。", "Lets passengers cross over the tracks from the station hall or ticket gates to the other platforms.");
            Ui("Doors", "ホーム柵", "Platform doors");
            Ui("DoorsNote", "扉の付いた胸の高さの柵です。飾りなので、扉は開きません。", "Chest-high barriers with doors. Decorative only, so the doors don't open.");
            Ui("Turning", "折り返し用の渡り線", "Crossovers for turning back");
            Ui("TurningNoteOn", "駅の両端に、列車が反対向きの線路へ移るための渡り線ができます。この駅で折り返す路線に必要です。", "Crossovers at both ends of the station let trains change to the track for the other direction. Lines that turn back here need them.");
            Ui("TurningNoteOff", "渡り線を作りません。この駅で折り返す路線は作れなくなります。列車が通り抜けるだけの駅に向いています。", "No crossovers. Lines cannot turn back here. Best for stations that trains only pass through.");
            Ui("Joined", "線路を駅の一部にする", "Make tracks part of the station");
            Ui("JoinedNoteOn", "駅を撤去すると、駅の中の線路も一緒に撤去されます。駅を再配置すると、線路も一緒に動きます。", "Demolishing the station also removes the tracks inside it. Relocating the station moves these tracks too.");
            Ui("JoinedNew", "これから作る駅に適用されます。前からある駅は変わりません。", "Applies to stations you build from now on. Existing stations don't change.");
            Ui("JoinedNoteOff", "駅を撤去しても、線路は残ります。", "The tracks stay when the station is demolished.");
            Ui("TracksOf", "駅の中の線路", "Tracks inside the station");
            Ui("TracksWhole", "駅の一部", "Part of the station");
            Ui("TracksApart", "駅とは別", "Separate from the station");
            Ui("TracksJoin", "駅の一部にする", "Make part of the station");
            Ui("TracksPart", "切り離す", "Separate");
            Ui("TracksWholeNote", "駅を撤去すると、この線路も一緒に撤去されます。線路を残したいときは、先に切り離してください。", "Demolishing the station also removes these tracks. To keep them, separate them first.");
            Ui("TracksStuck", "列車がここで折り返せないため、経路が見つからない路線があります。駅が線路からずれていないか確かめてください。", "A line has no route because trains cannot turn back here. Check that the station has not shifted off or along its tracks.");
            Ui("TracksApartNote", "駅を撤去しても、この線路は残ります。", "These tracks stay when the station is demolished.");
            Ui("Escalators", "エスカレーター", "Escalators");
            Ui("EscalatorsNote", "ホームへの階段の半分が動きます。階段が建物の中にある駅では、駅舎が長ければ、1 階からホームまで直通のエスカレーターが付きます。", "Half of each staircase to the platforms is an escalator. With the stairs inside the hall, a long enough hall gets escalators from the ground floor straight to the platforms.");
            Ui("PlanExtras", "飾り", "Decorations");
            Ui("Page0", "駅を作る", "Build stations");
            Ui("Page1", "線路を敷く", "Lay tracks");
            Ui("Page2", "路線を設定", "Set up lines");
            Ui("Ways", "線路の種類", "Track type");
            Ui("WaysNote", "本数と間隔を右の欄で変えると、アイコンも変わります。", "The icon changes when you change the number of tracks or the spacing on the right.");
            Ui("Rail0", "鉄道", "Railway");
            Ui("Rail1", "地下鉄", "Subway");
            Ui("Unit0", "単線", "Single");
            Ui("Unit1", "単線", "Single");
            Ui("Unit2", "複線", "Double");
            Ui("Unit0Way", "（両方向）", " (both ways)");
            Ui("Unit1Way", "（一方通行）", " (one way)");
            Ui("Unit2Twice", "複々線", "Double × 2");
            Ui("WayMany", "{0}×{1}", "{0} × {1}");
            Ui("WayIsland", "{0}＋ホーム＋{0}", "{0} + platform + {0}");
            Ui("WayIslands", "{0}×{1}＋ホーム×{2}", "{0} × {1} + platform × {2}");
            Ui("OtherTracks", "ほかの線路", "Other tracks");
            Ui("Abreast", "並べ方", "Arrangement");
            Ui("Count", "並べる本数", "Number of tracks");
            Ui("Doubles", "複線を {0} つ並べます（線路は全部で {1} 本）。", "Lays {0} double tracks side by side ({1} tracks in total).");
            Ui("Gap", "線路の間隔", "Spacing");
            Ui("GapOne", "本数を 2 以上にすると、間隔を決めて同時に敷けます。", "With two or more tracks, choose the spacing and lay them at once.");
            Ui("GapSingle", "1 本でも、片側ホームの駅を作れます。", "Even one track can have a station with a platform on one side.");
            Ui("GapNarrow", "島式ホームを間に置くには、線路の間隔を 9.6 m 以上にしてください。今の間隔では、外側のホームだけの駅になります（3 本以上なら、内側は通過線です）。", "An island platform needs a spacing of at least 9.6 m. With less, there are platforms only on the outside; trains pass through on any inner tracks.");
            Ui("GapIsland", "間に島式ホームを置けます。", "There is room for an island platform between them.");
            Ui("GapViaduct", "地上駅なら、間に島式ホームを置けます。高架駅にするときは、線路の間隔を 9.9 m 以上にしてください。", "At a ground station, there's room for an island platform between the tracks. For an elevated station, set the track spacing to at least 9.9 m.");
            Ui("GapTotal", "全部並べると幅が {0} m になり、1 つの駅にまとめられません（140 m まで）。本数か間隔を減らしてください。", "The total width of {0} m exceeds the 140 m limit for a single station. Reduce the number of tracks or the track spacing.");
            Ui("GapWide", "離れすぎて、1 つの駅にまとめられません（19.3 m まで）。", "Too far apart for one station (up to 19.3 m).");
            Ui("HowApart", "別々の線路", "Separate tracks");
            Ui("HowOne", "1 本にまとめる", "One wide track");
            Ui("HowCross", "渡り線を作る", "Build a crossover");
            Ui("CrossTitle", "渡り線", "Crossover");
            Ui("CrossNote", "列車が隣の線路へ移れる所を、敷いてある線路に作ります。", "Builds a crossover on existing tracks so trains can switch to an adjacent track.");
            Ui("CrossStep0", "線路の上で、渡り線の始点をクリックします。", "Click on a track where the crossover starts.");
            Ui("CrossStep1", "同じ線路の上で、終点をクリックします。長いほど、なだらかになります。", "Click the end point on the same track. The longer the crossover, the gentler its curves.");
            Ui("CrossStep2", "形と結ぶ線路を選んで、「渡り線を作る」を押します。", "Choose the shape and the tracks to connect, and press \"Build crossover\".");
            Ui("CrossStep3", "作った渡り線をクリックすると、後から変更や削除ができます。", "Click an existing crossover to change or remove it.");
            Ui("CrossEnd", "終点", "End");
            Ui("CrossStart", "始点", "Start");
            Ui("CrossPairs", "結ぶ線路", "Tracks to connect");
            Ui("CrossPairsNote", "番号は、始点から終点を見て左からです。", "Numbered from the left, looking from the start to the end.");
            Ui("CrossNoPairs", "結べる線路がありません", "No tracks to connect here");
            Ui("CrossShape", "形", "Shape");
            Ui("CrossShape3", "両渡り", "Double");
            Ui("CrossShape1", "右へ渡る", "To the right");
            Ui("CrossShape2", "左へ渡る", "To the left");
            Ui("CrossLength", "長さ", "Length");
            Ui("CrossLeast", "{0} m 以上必要です", "At least {0} m");
            Ui("CrossStage0", "始点を選んでください", "Choose the start");
            Ui("CrossStage1", "終点を選んでください", "Choose the end");
            Ui("CrossStage2", "作れます", "Ready");
            Ui("CrossStage3", "ここには作れません", "Can't build here");
            Ui("CrossStage4", "作っています…", "Building…");
            Ui("CrossStage5", "選択中の渡り線", "Selected crossover");
            Ui("CrossMake", "渡り線を作る", "Build crossover");
            Ui("CrossRemove", "この渡り線を削除", "Remove this crossover");
            Ui("CrossLive", "変更は、すぐ反映されます。", "Changes take effect at once.");
            Ui("CrossCount", "この都市の渡り線：{0} か所", "Crossovers in this city: {0}");
            Ui("OneTitle", "線路の並び", "Track layout");
            Ui("OneWays", "進む向き", "Directions");
            Ui("OneWay0", "左右で分ける", "Split by side");
            Ui("OneWay1", "交互", "Alternating");
            Ui("OneWay2", "両方向", "Both ways");
            Ui("OneWay3", "一方通行", "One way");
            Ui("OneTurn", "図の矢印を押しても、向きが変わります。", "You can also click the arrows.");
            Ui("OneKept", "保存した並び", "Saved layouts");
            Ui("OneSave", "線路の並びを保存する", "Save this layout");
            Ui("OneSaved", "この並びは保存してあります", "This layout is saved");
            Ui("OneFullList", "保存できるのは 30 個までです", "You can save up to 30");
            Ui("OneLaid", "前に敷いた並び", "Previously laid");
            Ui("OneRemoveHint", "ドラッグで並べ替え、右クリックで削除できます。", "Drag to reorder, right-click to remove.");
            Ui("OneRestore", "最初からある並びを戻す", "Restore built-in layouts");
            Ui("OneRemove", "この並びを、一覧から削除しますか？", "Remove this layout from the list?");
            Ui("OneRemoveNote", "敷いてある線路は、そのまま残ります。", "Tracks already laid stay as they are.");
            Ui("OneRemoveYes", "削除", "Remove");
            Ui("OneRemoveNo", "キャンセル", "Cancel");
            Ui("Joint", "つなぎ目の長さ", "Transition length");
            Ui("JointNote", "並びの違う線路をつないだ所です。長いほど、なだらかに曲がります。", "The part where tracks with different layouts meet. The longer it is, the gentler the bend.");
            Ui("Joint0", "ゲームのまま", "Game default");
            Ui("Joint1", "短め", "Short");
            Ui("Joint2", "標準", "Standard");
            Ui("Joint3", "長め", "Long");
            Ui("OneSet0", "4 線", "4 tracks");
            Ui("OneSet1", "4 線＋中央ホーム", "4 tracks + platform");
            Ui("OneSet2", "4 線＋ホーム 2 面", "4 tracks + 2 platforms");
            Ui("OneSet3", "3 線", "3 tracks");
            Ui("OneSet4", "2 線＋ホーム", "2 tracks + platform");
            Ui("OneSet5", "6 線", "6 tracks");
            Ui("OneCount", "線路の本数", "Number of tracks");
            Ui("OneGapAll", "全部の間隔", "All gaps");
            Ui("OneGapOf", "左から {0} 番目", "Gap {0} from left");
            Ui("OneGaps", "線路の間隔", "Spacing");
            Ui("OneAll", "全部", "All");
            Ui("OneMixed", "混在", "Mixed");
            Ui("OneRoom", "灰色の所には、島式ホームを置けます。", "There is room for an island platform where it is gray.");
            Ui("OneRoomLow", "灰色の所には、地上駅なら島式ホームを置けます。高架駅にするときは、間隔を 9.9 m 以上にしてください。", "Where it is gray, there is room for an island platform at a ground station. For an elevated station, make the gap at least 9.9 m.");
            Ui("Overall", "線路全体の幅", "Total width");
            Ui("OverallLines", "両端の線路の|中心から中心まで", "between the outer|track centers");
            Ui("OverallNote", "両端の線路の中心から中心まで", "between the outer track centers");
            Ui("OneFull", "60 m が上限です", "Maximum: 60 m");
            Ui("OneHighShort", "高架では 40 m までが目安", "elevated: up to about 40 m");
            Ui("OneHigh", "高架では、線路全体の幅は 40 m までが目安です。これを超えると、線路が柱の両側に大きく張り出します。", "Elevated: 40 m or less is recommended. Wider tracks stick far out past the columns on both sides.");
            Ui("OneWait", "線路を用意しています…", "Getting the track ready…");
            Ui("OneFailed", "この並びの線路は作れませんでした。「不具合を報告」からお知らせください。", "Tracks with this layout could not be made. Please let us know via \"Report a problem\".");
            Ui("OneNoRoom", "島式ホームを間に置くには、間隔を 9.6 m 以上（高架は 9.9 m 以上）にしてください。", "To put an island platform between them, make the gap at least 9.6 m (9.9 m if elevated).");
            Ui("Level", "高さ", "Height");
            Ui("Level0", "地形に沿う", "Follow terrain");
            Ui("Level1", "水平に保つ", "Keep level");
            Ui("LevelHint", "「水平に保つ」にすると、丘や谷があっても、始点と同じ高さのまま敷けます。", "Select \"Keep level\" to lay tracks at the height of their start point across hills and valleys.");
            Ui("LevelNote", "始点を置く前に、ゲーム画面の左の欄で高さを決めてください。始点と同じ高さで敷きます。終点を既存の線路につなぐと、始点からそこまで同じ勾配で敷きます。", "Set the height in the game's left panel before placing the start point. The track stays at the height of its start point. If you connect the end to an existing track, the track slopes evenly from start to end.");
            Ui("LevelFirst", "始点を置く前に、ゲーム画面の左の欄で高さを決めてください。", "Set the height in the game's left panel before placing the start point.");
            Ui("TrackNote", "高さ・曲げ方・スナップは、左の欄で変えられます。", "Height, curves and snapping are in the panel on the left.");
            Ui("ToStations", "駅を作る", "Build a station");
            Ui("NewLine", "新しい路線", "New line");
            Ui("AllLines", "この街の鉄道・地下鉄の路線", "Railway and subway lines in this city");
            Ui("LinesNote", "クリックすると、色・名前・車両数などの設定が開きます。", "Click a line to open its settings: color, name, number of vehicles and more.");
            Ui("NoLines", "鉄道・地下鉄の路線はまだありません。", "There are no railway or subway lines yet.");
            Ui("Overview", "交通機関の一覧", "Transportation overview");
            Ui("Stop", "# 駅", "# stop");
            Ui("Stops", "# 駅", "# stops");
            Ui("Vehicle", "# 編成", "# train");
            Ui("Vehicles", "# 編成", "# trains");
            Ui("Locked", "未解放", "Locked");
            Ui("Options", "駅の設定", "Station settings");
            Ui("Choose", "線路", "Tracks");
            Ui("Step1", "始点をクリック", "Click the start point");
            Ui("Step2", "終点をクリック", "Click the end point");
            Ui("StepHall", "駅舎の場所と向き（省略可）", "Hall location and facing (optional)");
            Ui("StepHead", "行き止まりの駅舎", "Terminus hall location");
            Ui("HeadEnd", "線路の先", "Beyond the track ends");
            Ui("HeadOver", "線路の上", "Over the tracks");
            Ui("StepMore", "2 か所目（省略可）", "2nd entrance (optional)");
            Ui("Further0", "改札口", "Ticket gates");
            Ui("Further1", "地上駅舎", "Beside the tracks");
            Ui("Further2", "線路の上", "Over the tracks");
            Ui("Again", "右クリックで 1 つ前へ", "Right-click: one step back");
            Ui("Shut", "右クリックで閉じる", "Right-click: close");
            Ui("Build", "生成", "Build");
            Ui("Plan", "内容と生成", "Overview & build");
            Ui("PlanNone", "線路の始点と終点を選ぶと、ここに内容が出ます。", "Choose the start and end points on a track to see the details here.");
            Ui("PlanKind", "種類", "Type");
            Ui("PlanLength", "長さ", "Length");
            Ui("PlanCurve", "カーブ ／ 勾配", "Curve / slope");
            Ui("PlanPlatforms", "ホーム", "Platforms");
            Ui("PlanTrains", "収まる列車", "Trains that fit");
            Ui("PlanCross", "クロスする線路", "Crossing track");
            Ui("PlanHall", "駅舎の場所", "Hall location");
            Ui("PlanExits", "出入口", "Entrances");
            Ui("Stage0", "始点が未定です", "No start point yet");
            Ui("Stage1", "終点が未定です", "No end point yet");
            Ui("Stage2", "生成できます", "Ready to build");
            Ui("Stage3", "ここには建てられません", "Can't build here");
            Ui("Stage4", "作っています…", "Building…");
            Ui("Keys", "ショートカット：{0}", "Shortcut: {0}");
            Ui("KeysNone", "なし", "none");
            Ui("Fold", "たたむ", "Collapse");
            Ui("Unfold", "ひらく", "Expand");
            Ui("Longest", "駅の最大の長さ", "Max station length");
            Ui("LongestNote", "終点をこれより遠くにしても、この長さで止まります。", "The station won't exceed this length, even if you set the end point farther away.");
            Ui("Language", "看板の言語", "Language on signs");
            Ui("LanguageNote", "このツールで作った駅すべての看板が変わります。", "Changes the signs of all stations made with this tool.");
            Ui("Names", "看板に駅名を出す", "Show station name on signs");
            Ui("Signs", "設定", "Settings");
            Ui("NamesNote", "すべての駅に適用されます。駅を選んで名前を付けると、その名前が看板に出ます。", "Applies to all stations. Select a station and give it a name to show that name on the signs.");
            Ui("On", "オン", "On");
            Ui("Off", "オフ", "Off");
            return texts;
        }

        public void OnDispose()
        {
            Shortcut.Stop();
        }
    }
}
