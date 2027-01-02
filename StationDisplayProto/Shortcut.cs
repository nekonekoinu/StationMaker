using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.IO.AssetDatabase;
using Colossal.Json;
using Colossal.Localization;
using Game;
using Game.Input;
using Game.Modding;
using Game.SceneFlow;
using Game.Settings;
using Game.UI.InGame;
using Game.UI.Localization;
using Game.UI.Menu;
using Game.UI.Widgets;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// The page of the mod in the game's options: the keys, which have to be there for the game to look for other uses of them, and the few choices
    /// that are not about the next station. Those are kept with the others (Settings) and not in the file of this page. The game shows tabs only if there
    /// are two. The name of the class must not be "Setting": the game saves by that name.
    /// </summary>
    [FileLocation("ModsSettings/StationMaker/StationMaker")]
    [SettingsUITabOrder(General, Keys, OtherModsTab)]
    [SettingsUIGroupOrder(Signs, Menu, Help, Others, Bindings, Reset)]
    [SettingsUIShowGroupName(Signs, Menu, Help, Others)]
    public class StationMakerKeys : ModSetting
    {
        public const string General = "General", Keys = "Keybinds", OtherModsTab = "OtherMods";
        public const string Signs = "Signs", Menu = "Menu", Help = "Help", Others = "Others", Bindings = "Bindings", Reset = "Reset";
        public const string Action = "ToggleMenu", Stations = "OpenStations", Tracks = "OpenTracks", Lines = "OpenLines", Crossover = "OpenCrossover", Build = "Build";

        public StationMakerKeys(IMod mod) : base(mod) { }

        // ------------------------------------------------------------ general

        [Exclude]
        [SettingsUISection(General, Signs)]
        [SettingsUIDropdown(typeof(StationMakerKeys), nameof(Languages))]
        public string SignLanguage { get => Settings.Language; set => Settings.SetLanguage(value); }

        public static DropdownItem<string>[] Languages() =>
            Array.ConvertAll(StationStudio.SignArt.Languages, l => new DropdownItem<string> { value = l, displayName = LocalizedString.Value(StationStudio.SignArt.NameOf(l)) });

        [Exclude]
        [SettingsUISection(General, Signs)]
        public bool StationNames { get => Settings.Names; set { if (value != Settings.Names) Settings.ToggleNames(); } }

        [Exclude]
        [SettingsUISection(General, Menu)]
        public bool GuideAgain { get => Settings.GuideAgain; set { if (value != Settings.GuideAgain) Settings.ToggleGuide(); } }

        [Exclude]
        [SettingsUISection(General, Menu)]
        public bool TopIcon { get => Settings.TopIcon; set { if (value != Settings.TopIcon) Settings.ToggleTopIcon(); } }

        [Exclude]
        [SettingsUISection(General, Menu)]
        public bool BarIcon { get => Settings.BarIcon; set { if (value != Settings.BarIcon) Settings.ToggleBarIcon(); } }

        [SettingsUIButton]
        [SettingsUIConfirmation]
        [SettingsUISection(General, Menu)]
        public bool ResetMenu { set => Settings.Reset(); }

        [SettingsUIButton]
        [SettingsUISection(General, Help)]
        public bool ReportProblem { set => BugReport.Make(); }

        [SettingsUIButton]
        [SettingsUISection(General, Help)]
        public bool SuggestIdea { set => BugReport.Suggest(); }

        [Exclude]
        [SettingsUISection(General, Help)]
        public bool Details { get => Settings.Details; set { if (value != Settings.Details) Settings.ToggleDetails(); } }

        [Exclude]
        [SettingsUISection(General, Help)]
        public string Version => Mod.Version;

        /// <summary>Text only: which other mods change what stations are made with.</summary>
        [Exclude]
        [SettingsUIMultilineText]
        [SettingsUIDisplayName(typeof(Compatibility), nameof(Compatibility.Text))]
        [SettingsUISection(OtherModsTab, Others)]
        public string OtherMods => "";

        // ------------------------------------------------------------ keys

        [SettingsUISection(Keys, Bindings)]
        [SettingsUIKeyboardBinding(BindingKeyboard.S, Action, ctrl: true, shift: true)]
        public ProxyBinding ToggleMenu { get; set; }

        [SettingsUISection(Keys, Bindings)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Digit1, Stations, ctrl: true, shift: true)]
        public ProxyBinding OpenStations { get; set; }

        [SettingsUISection(Keys, Bindings)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Digit2, Tracks, ctrl: true, shift: true)]
        public ProxyBinding OpenTracks { get; set; }

        [SettingsUISection(Keys, Bindings)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Digit3, Lines, ctrl: true, shift: true)]
        public ProxyBinding OpenLines { get; set; }

        [SettingsUISection(Keys, Bindings)]
        [SettingsUIKeyboardBinding(BindingKeyboard.Digit4, Crossover, ctrl: true, shift: true)]
        public ProxyBinding OpenCrossover { get; set; }

        [SettingsUISection(Keys, Bindings)]
        [SettingsUIKeyboardBinding(BindingKeyboard.None, Build)]
        public ProxyBinding BuildStation { get; set; }

        [SettingsUIButton]
        [SettingsUISection(Keys, Reset)]
        public bool ResetKeys { set { ResetKeyBindings(); Mod.Log.Info("The keys are the usual ones again"); } }

        public override void SetDefaults() { }
    }

    /// <summary>The keys. The menu shows the one that opens and closes it and can change it, with the game's own dialog; the others are only in the options.</summary>
    public static class Shortcut
    {
        private const float Rest = 0.5f;        // seconds after a change: the new keys are still held down

        private static StationMakerKeys s_Keys;
        private static readonly string[] s_Names = { StationMakerKeys.Action, StationMakerKeys.Stations, StationMakerKeys.Tracks, StationMakerKeys.Lines, StationMakerKeys.Crossover, StationMakerKeys.Build };
        private static ProxyAction[] s_Actions;
        private static float s_Changed = float.MinValue;
        private static int s_Version = -1;
        private static string s_Text = "";

        public static void Start(IMod mod)
        {
            try
            {
                s_Keys = new StationMakerKeys(mod);
                s_Keys.RegisterInOptionsUI();
                foreach (string locale in Mod.Locales) GameManager.instance.localizationManager.AddSource(locale, new MemorySource(Texts(locale)));
                s_Keys.RegisterKeyBindings();
                AssetDatabase.global.LoadSettings("StationMaker", s_Keys, new StationMakerKeys(mod));
                s_Actions = Array.ConvertAll(s_Names, s_Keys.GetAction);
                Mod.Log.Info("Keys: " + string.Join(", ", new[] { s_Keys.ToggleMenu, s_Keys.OpenStations, s_Keys.OpenTracks, s_Keys.OpenLines, s_Keys.OpenCrossover, s_Keys.BuildStation }.Select(b => b.actionName + " " + (b.isSet ? Written(b) : "none"))));
            }
            catch (Exception e) { Mod.Log.Error(e, "There are no keys for the menu"); s_Actions = null; }
        }

        public static void Stop()
        {
            try { s_Keys?.UnregisterInOptionsUI(); } catch (Exception e) { Mod.Log.Error(e, "The page in the options stays"); }
            s_Keys = null;
            s_Actions = null;
        }

        private static Dictionary<string, string> Texts(string locale)
        {
            bool ja = locale == "ja-JP";
            string Or(string english) => Chinese.Find(locale, english) ?? english;
            var r = new Dictionary<string, string>
            {
                [s_Keys.GetSettingsLocaleID()] = "Station Maker",
                [s_Keys.GetBindingMapLocaleID()] = "Station Maker",
                [s_Keys.GetOptionTabLocaleID(StationMakerKeys.General)] = ja ? "全般" : Or("General"),
                [s_Keys.GetOptionTabLocaleID(StationMakerKeys.Keys)] = ja ? "キーバインド" : Or("Keybinds"),
                [s_Keys.GetOptionTabLocaleID(StationMakerKeys.OtherModsTab)] = ja ? "ほかの MOD" : Or("Other mods"),
                [s_Keys.GetOptionGroupLocaleID(StationMakerKeys.Signs)] = ja ? "看板" : Or("Signs"),
                [s_Keys.GetOptionGroupLocaleID(StationMakerKeys.Menu)] = ja ? "メニュー" : Or("Menu"),
                [s_Keys.GetOptionGroupLocaleID(StationMakerKeys.Help)] = ja ? "サポート" : Or("Support"),
                [s_Keys.GetOptionGroupLocaleID(StationMakerKeys.Others)] = ja ? "ほかの MOD との競合の可能性" : Or("Potential conflicts with other mods"),
            };
            void Option(string name, string label, string note)
            {
                r[s_Keys.GetOptionLabelLocaleID(name)] = label;
                r[s_Keys.GetOptionDescLocaleID(name)] = note;
            }
            void Key(string name, string action, string label, string note)
            {
                Option(name, label, note);
                r[s_Keys.GetBindingKeyLocaleID(action)] = label;       // in the game's dialog about keys used twice
                r[s_Keys.GetBindingKeyHintLocaleID(action)] = label;
            }
            Option(nameof(StationMakerKeys.SignLanguage), ja ? "看板の言語" : Or("Language on signs"), ja ? "Station Maker で作ったすべての駅で、看板の言語が変わります。" : Or("Changes the language on the signs of all stations made with Station Maker."));
            Option(nameof(StationMakerKeys.StationNames), ja ? "看板に駅名を出す" : Or("Show station name on signs"), ja ? "駅を選んで名前を付けると、看板に駅名が表示されます。" : Or("Select a station and give it a name, and the name will show on the signs."));
            Option(nameof(StationMakerKeys.GuideAgain), ja ? "使い方の案内を毎回表示" : Or("Always show the guide"), ja ? "オンにすると、メニューを開くたびに使い方の案内を表示します。オフのときも、メニューの右上の「使い方」で開けます。" : Or("Shows the guide every time you open the menu. When this is off, you can still open it with \"Guide\" at the top right of the menu."));
            Option(nameof(StationMakerKeys.TopIcon), ja ? "画面左上のアイコン" : Or("Icon at the top left"), ja ? "画面の左上に Station Maker のアイコンを表示します。オフにしても、ショートカットキーや下のバーのアイコンでメニューを開けます。" : Or("Shows the Station Maker icon at the top left of the screen. When this is off, you can still open the menu with the keyboard shortcut or the icon on the bottom bar."));
            Option(nameof(StationMakerKeys.BarIcon), ja ? "画面下のバーのアイコン" : Or("Icon on the bottom bar"), ja ? "画面の下のバーに Station Maker のアイコンを表示します。オフにしても、ショートカットキーや左上のアイコンでメニューを開けます。場所が足りず、ブルドーザーのアイコンが隠れてしまうときは、画面下のアイコンを自動で隠します。" : Or("Shows the Station Maker icon on the bar at the bottom of the screen. When this is off, you can still open the menu with the keyboard shortcut or the icon at the top left. The Station Maker icon on the bottom bar is hidden automatically when there isn't enough room and it would push the bulldozer icon out of view."));
            Option(nameof(StationMakerKeys.ResetMenu), ja ? "メニューの設定を初期化" : Or("Reset menu settings"), ja ? "メニューで選んだ駅と線路の設定を、すべて初期設定に戻します。すでにある駅と線路、保存した並び、このページの設定、キーバインドは変わりません。" : Or("Restores all station and track settings in the menu to their defaults. Existing stations and tracks, saved layouts, the options on this page, and keybinds are not changed."));
            r[s_Keys.GetOptionWarningLocaleID(nameof(StationMakerKeys.ResetMenu))] = ja ? "メニューの駅と線路の設定を、すべて初期設定に戻しますか？" : Or("Restore all station and track settings in the menu to their defaults?");
            Option(nameof(StationMakerKeys.Details), ja ? "詳しい記録を残す" : Or("Detailed logging"), ja ? "不具合の調査に使う詳しい記録を、ログに残します。オンの間は動作が少し重くなることがあります。普段はオフにしてください。不具合を報告するときは、オンにして不具合を再現してから、「不具合を報告」を押してください。" : Or("Writes more details to the log for investigating problems. The game may run slightly slower while this is on, so normally leave it off. To report a problem, turn this on, make the problem happen again, and then click \"Report a problem\"."));
            Option(nameof(StationMakerKeys.ReportProblem), ja ? "不具合を報告" : Or("Report a problem"), ja ? "報告用の zip をこのパソコンに作成し、ブラウザーで GitHub の報告ページを開きます。自動では何も送りません。" : Or("Creates a zip file for your report on this computer, then opens the GitHub report page in your browser. Nothing is sent automatically."));
            Option(nameof(StationMakerKeys.SuggestIdea), ja ? "要望を送る" : Or("Suggest an idea"), ja ? "ブラウザーで GitHub の要望のページを開きます。" : Or("Opens the GitHub page for ideas in your browser."));
            Option(nameof(StationMakerKeys.Version), ja ? "バージョン" : Or("Version"), ja ? "この MOD のバージョンです。" : Or("The version of this mod."));
            Key(nameof(StationMakerKeys.ToggleMenu), StationMakerKeys.Action, ja ? "メニューを開く・閉じる" : Or("Open or close the menu"), ja ? "Station Maker のメニューを開いたり閉じたりします。このキーは、メニューの右上の「ショートカット」からも変えられます。" : Or("Opens or closes the Station Maker menu. You can also change this key by clicking the shortcut shown at the top right of the menu."));
            Key(nameof(StationMakerKeys.OpenStations), StationMakerKeys.Stations, ja ? "「駅を作る」を開く" : Or("Open \"Build stations\""), ja ? "メニューの「駅を作る」のタブを直接開きます。もう一度押すと、メニューを閉じます。" : Or("Opens the menu on the \"Build stations\" tab. Press the key again to close the menu."));
            Key(nameof(StationMakerKeys.OpenTracks), StationMakerKeys.Tracks, ja ? "「線路を敷く」を開く" : Or("Open \"Lay tracks\""), ja ? "メニューの「線路を敷く」のタブを直接開きます。もう一度押すと、メニューを閉じます。" : Or("Opens the menu on the \"Lay tracks\" tab. Press the key again to close the menu."));
            Key(nameof(StationMakerKeys.OpenLines), StationMakerKeys.Lines, ja ? "「路線を設定」を開く" : Or("Open \"Set up lines\""), ja ? "メニューの「路線を設定」のタブを直接開きます。もう一度押すと、メニューを閉じます。" : Or("Opens the menu on the \"Set up lines\" tab. Press the key again to close the menu."));
            Key(nameof(StationMakerKeys.OpenCrossover), StationMakerKeys.Crossover, ja ? "渡り線を作る" : Or("Build a crossover"), ja ? "「線路を敷く」のタブを開き、渡り線を作るツールを選びます。もう一度押すと、メニューを閉じます。" : Or("Opens the \"Lay tracks\" tab with the crossover tool selected. Press the key again to close the menu."));
            Key(nameof(StationMakerKeys.BuildStation), StationMakerKeys.Build, ja ? "駅を生成" : Or("Build the station"), ja ? "メニューの「生成」ボタンと同じです。始点と終点を選び、駅を作れる状態のときだけ使えます。初期設定ではキーが割り当てられていません。" : Or("Same as the \"Build\" button in the menu. Works only when the start and end points are set and the station can be built. No key is assigned by default."));
            Option(nameof(StationMakerKeys.ResetKeys), ja ? "キーバインドをリセット" : Or("Reset keybinds"), ja ? "Station Maker のキーバインドを、すべて初期設定に戻します。" : Or("Restores all Station Maker keybinds to their defaults."));
            return r;
        }

        /// <summary>As the menu shows it, "Ctrl+Shift+S". Empty: there is none, or keys do not work at all.</summary>
        public static string Text
        {
            get
            {
                if (s_Keys == null || InputManager.instance == null) return "";
                int version = InputManager.instance.actionVersion;
                if (version == s_Version) return s_Text;
                s_Version = version;
                ProxyBinding b = s_Keys.ToggleMenu;
                return s_Text = b.isSet ? Written(b) : "";
            }
        }

        private static string Written(ProxyBinding b) => string.Join("+", b.modifiers.Select(m => Word(m.m_Path)).OrderBy(Order).Append(Word(b.path)));

        private static int Order(string word) => word == "Ctrl" ? 0 : word == "Alt" ? 1 : 2;

        private static string Word(string path)
        {
            string end = path.Substring(path.LastIndexOf('/') + 1);
            if (end == "ctrl" || end == "shift" || end == "alt") return char.ToUpperInvariant(end[0]) + end.Substring(1);
            return end.Length == 1 ? end.ToUpperInvariant() : ControlPath.ToHumanReadablePath(path);
        }

        /// <summary>Once a frame: which of the keys was pressed? Null for none. Only over the city, not in the game's menus and not while a name is typed in.</summary>
        public static string Pressed(World world)
        {
            if (s_Actions == null) return null;
            bool here = GameManager.instance.gameMode == GameMode.Game;
            string pressed = null;
            for (int i = 0; i < s_Actions.Length; i++)
            {
                if (s_Actions[i].shouldBeEnabled != here) s_Actions[i].shouldBeEnabled = here;
                if (here && pressed == null && s_Actions[i].WasPerformedThisFrame()) pressed = s_Names[i];
            }
            if (pressed == null || UnityEngine.Time.realtimeSinceStartup - s_Changed < Rest) return null;
            return world.GetOrCreateSystemManaged<GameScreenUISystem>().activeScreen == GameScreenUISystem.GameScreen.Main ? pressed : null;
        }

        /// <summary>Asks for new keys. The game shows its dialog over everything, and says so when something else has the same ones.</summary>
        public static void Ask(World world)
        {
            if (s_Actions == null) return;
            try
            {
                world.GetOrCreateSystemManaged<InputRebindingUISystem>().Start(s_Keys.ToggleMenu, value =>
                {
                    s_Changed = UnityEngine.Time.realtimeSinceStartup;
                    if (!InputManager.instance.SetBinding(value, out ProxyBinding now)) return;     // the same as before
                    s_Keys.ToggleMenu = now;
                    s_Keys.ApplyAndSave();
                    s_Version = -1;
                    Mod.Log.Info($"New key for the menu: {(Text == "" ? "none" : Text)}");
                });
            }
            catch (Exception e) { Mod.Log.Error(e, "The key for the menu cannot be changed here"); }
        }
    }
}
