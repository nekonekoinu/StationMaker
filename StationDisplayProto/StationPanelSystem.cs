using Colossal.UI.Binding;
using Game.SceneFlow;
using Game.UI;
using StationStudio;

namespace StationDisplayProto
{
    /// <summary>
    /// What StationDisplayProto.mjs shows and does (group "StationDisplayProto"): the button at the top left takes the tool
    /// up or lays it down, and the panel is there as long as the tool is in use.
    /// </summary>
    public partial class StationPanelSystem : UISystemBase
    {
        private const string Group = "StationDisplayProto";
        private StationToolSystem m_Tool;
        private RailMenu m_Menu;
        internal bool KeepsLevel => m_Menu != null && m_Menu.KeepsLevel;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tool = World.GetOrCreateSystemManaged<StationToolSystem>();
            m_Menu = new RailMenu(World, m_Tool);
            Settings.BeforeReset = m_Menu.BeforeReset;
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "topIcon", () => Settings.TopIcon));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "barIcon", () => Settings.BarIcon));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "active", () => m_Menu.Open));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "page", () => m_Menu.Page));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "aside", () => m_Menu.Aside));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "tracks", () => m_Menu.TrackList));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "kinds", () => m_Menu.KindList));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "lines", () => m_Menu.LineList));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "chosen", () => m_Menu.Chosen));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "metro", () => m_Menu.Metro));
            AddBinding(new TriggerBinding<bool>(Group, "setMetro", m_Menu.SetMetro));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "way", () => m_Menu.Way));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "waysOff", () => m_Menu.WaysOff));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "canAbreast", () => m_Menu.CanAbreast));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "count", () => m_Menu.Count));
            AddUpdateBinding(new GetterValueBinding<float>(Group, "gap", () => m_Menu.Gap));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "one", () => m_Menu.One));
            AddBinding(new TriggerBinding<bool>(Group, "setOne", m_Menu.SetAsOne));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "level", () => Settings.Level));
            AddBinding(new TriggerBinding<bool>(Group, "setLevel", Settings.SetLevel));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "crossing", () => m_Menu.Crossover));
            AddBinding(new TriggerBinding(Group, "startCrossing", m_Menu.Cross));
            AddBinding(new TriggerBinding<string>(Group, "changeCrossing", m_Menu.ChangeCrossover));
            AddBinding(new TriggerBinding<string>(Group, "changeOne", m_Menu.Change));
            AddBinding(new TriggerBinding<int>(Group, "setWay", m_Menu.SetWay));
            AddBinding(new TriggerBinding<int>(Group, "setCount", m_Menu.SetCount));
            AddBinding(new TriggerBinding<float>(Group, "setGap", m_Menu.SetGap));
            AddBinding(new TriggerBinding<int>(Group, "turn", m_Menu.Turn));
            AddBinding(new TriggerBinding<int>(Group, "choose", m_Menu.Choose));
            AddBinding(new TriggerBinding<int>(Group, "showLine", m_Menu.ShowLine));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "longest", () => Settings.Longest));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "cars", () => m_Tool.InUse ? TrainLengths.Short(Settings.Longest) : ""));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "language", () => SignArt.NameOf(Settings.Language)));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "names", () => Settings.Names));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "look", () => Settings.LookId));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "looks", () => Settings.Looks));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "buildings", () => Settings.Buildings));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "building", () => Settings.Building.Id));
            AddBinding(new TriggerBinding<string>(Group, "setBuilding", Settings.SetBuilding));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "form", () => m_Tool.InUse ? Building.Word(m_Tool.Form) : ""));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "fields", () => m_Tool.InUse ? m_Tool.Fields : ""));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "pluginTroubles", () => Plugins.Troubles));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "pluginReport", () => Plugins.Report));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "whole", () => m_Tool.InUse ? m_Tool.Whole : ""));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "neighbours", () => Settings.Neighbours));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "cross", () => Settings.Cross));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "outside", () => Settings.Outside));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "inside", () => Settings.Inside));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "entry", () => Settings.Entry));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "further", () => Settings.Further));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "hall", () => Settings.Hall));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "tower", () => Settings.Tower));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "links", () => Settings.Links));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "single", () => m_Tool.InUse && m_Tool.Single));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "singleSide", () => Settings.BothSides ? 2 : Settings.FarSide ? 1 : 0));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "overRoad", () => Settings.OverRoad));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "facing", () => Settings.ToStreet ? 1 : 0));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "sideDoors", () => Settings.SideDoors));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "mall", () => Settings.Mall));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "footBridge", () => Settings.FootBridge));
            AddBinding(new TriggerBinding(Group, "toggleFootBridge", Settings.ToggleFootBridge));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "wrap", () => Settings.Wrap));
            AddBinding(new TriggerBinding<bool>(Group, "setWrap", Settings.SetWrap));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "greatRoof", () => Settings.GreatRoof));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "doors", () => Settings.Doors));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "turning", () => Settings.Turning));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "joined", () => Settings.Joined));
            AddBinding(new TriggerBinding(Group, "toggleJoined", Settings.ToggleJoined));
            World.GetOrCreateSystemManaged<StationTracksSection>();
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "shops", () => Settings.Shops));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "paving", () => Settings.Paving));
            AddBinding(new TriggerBinding(Group, "toggleGreatRoof", Settings.ToggleGreatRoof));
            AddBinding(new TriggerBinding(Group, "toggleDoors", Settings.ToggleDoors));
            AddBinding(new TriggerBinding(Group, "toggleTurning", Settings.ToggleTurning));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "escalators", () => Settings.Escalators));
            AddBinding(new TriggerBinding(Group, "toggleEscalators", Settings.ToggleEscalators));
            AddBinding(new TriggerBinding(Group, "toggleShops", Settings.ToggleShops));
            AddBinding(new TriggerBinding(Group, "togglePaving", Settings.TogglePaving));
            AddBinding(new TriggerBinding<int>(Group, "setHall", Settings.SetHall));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "posts", () => Settings.PostStep));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "postSize", () => Settings.PostSize));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "postShape", () => Settings.PostShape));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "classicSize", () => Settings.ClassicSize));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "classicWings", () => Settings.ClassicWings));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "classicTurn", () => Settings.ClassicTurn));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "classicQuarter", () => Settings.ClassicQuarter));
            AddBinding(new TriggerBinding<int>(Group, "setClassicQuarter", Settings.SetClassicQuarter));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "classicRear", () => Settings.ClassicRear));
            AddBinding(new TriggerBinding<int>(Group, "setClassicTurn", Settings.SetClassicTurn));
            AddBinding(new TriggerBinding<int>(Group, "setClassicRear", Settings.SetClassicRear));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "platformHeight", () => Settings.PlatformHeight));
            AddBinding(new TriggerBinding<int>(Group, "setClassicSize", Settings.SetClassicSize));
            AddBinding(new TriggerBinding(Group, "toggleClassicWings", Settings.ToggleClassicWings));
            AddBinding(new TriggerBinding<int>(Group, "setPlatformHeight", Settings.SetPlatformHeight));
            AddBinding(new TriggerBinding<int>(Group, "setPosts", Settings.SetPosts));
            AddBinding(new TriggerBinding<int>(Group, "setPostSize", Settings.SetPostSize));
            AddBinding(new TriggerBinding<int>(Group, "setPostShape", Settings.SetPostShape));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "stage", () => m_Tool.InUse ? m_Tool.Stage : 0));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "hallChosen", () => m_Tool.InUse && m_Tool.HallChosen));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "atEnd", () => m_Tool.InUse ? m_Tool.AtHead : 0));
            AddUpdateBinding(new GetterValueBinding<int>(Group, "moreHalls", () => m_Tool.InUse ? m_Tool.MoreHalls : 0));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "plan", () => m_Tool.InUse ? m_Tool.Plan : ""));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "notes", () => m_Tool.InUse ? m_Tool.Notes : ""));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "tagAt", () => m_Tool.TagAt is string at && at.Length > 0 ? at + " " + m_Tool.TagClear : ""));
            AddBinding(new TriggerBinding<string>(Group, "tagSeen", m_Tool.TagSeen));
            AddBinding(new TriggerBinding(Group, "toggle", m_Menu.Toggle));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "keys", () => Shortcut.Text));
            AddBinding(new TriggerBinding(Group, "askKeys", () => Shortcut.Ask(World)));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "takesBack", () => m_Menu.TakesBack));
            AddBinding(new TriggerBinding(Group, "back", m_Menu.Back));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "guide", () => Settings.ShowGuide));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "guideAgain", () => Settings.GuideAgain));
            AddBinding(new TriggerBinding(Group, "guideDone", Settings.GuideDone));
            AddUpdateBinding(new GetterValueBinding<bool>(Group, "news", () => Calm() && Settings.ShowNews));
            AddUpdateBinding(new GetterValueBinding<string>(Group, "version", () => Mod.Version));
            AddBinding(new TriggerBinding(Group, "askNews", Settings.AskNews));
            AddBinding(new TriggerBinding(Group, "newsDone", Settings.NewsDone));
            AddBinding(new TriggerBinding(Group, "toggleGuide", Settings.ToggleGuide));
            AddBinding(new TriggerBinding(Group, "report", BugReport.Make));
            AddBinding(new TriggerBinding(Group, "idea", BugReport.Suggest));
            AddBinding(new TriggerBinding(Group, "build", m_Tool.Build));
            AddBinding(new TriggerBinding<string>(Group, "setLook", Settings.SetLook));
            AddBinding(new TriggerBinding(Group, "toggleNeighbours", Settings.ToggleNeighbours));
            AddBinding(new TriggerBinding(Group, "toggleCross", Settings.ToggleCross));
            AddBinding(new TriggerBinding(Group, "toggleOutside", Settings.ToggleOutside));
            AddBinding(new TriggerBinding(Group, "toggleInside", Settings.ToggleInside));
            AddBinding(new TriggerBinding<int>(Group, "setEntry", Settings.SetEntry));
            AddBinding(new TriggerBinding(Group, "stepFurther", Settings.StepFurther));
            AddBinding(new TriggerBinding(Group, "toggleTerminus", Settings.ToggleTerminus));
            AddBinding(new TriggerBinding<int>(Group, "setTower", Settings.SetTower));
            AddBinding(new TriggerBinding(Group, "toggleLinks", Settings.ToggleLinks));
            AddBinding(new TriggerBinding<int>(Group, "setSingle", Settings.SetSingle));
            AddBinding(new TriggerBinding(Group, "toggleOverRoad", Settings.ToggleOverRoad));
            AddBinding(new TriggerBinding<int>(Group, "setFacing", Settings.SetToStreet));
            AddBinding(new TriggerBinding<int>(Group, "setSideDoors", Settings.SetSideDoors));
            AddBinding(new TriggerBinding<int>(Group, "setMall", Settings.SetMall));
            AddBinding(new TriggerBinding<int>(Group, "setLongest", Settings.SetLongest));
            AddBinding(new TriggerBinding<int>(Group, "stepLanguage", Settings.StepLanguage));
            AddBinding(new TriggerBinding(Group, "toggleNames", Settings.ToggleNames));
            AddBinding(new TriggerBinding<string>(Group, "log", text => Mod.Log.Info("[UI] " + text)));
        }

        private string m_Seen = "", m_Noted = "";
        private float m_SeenAt;

        /// <summary>For the detailed log: what the menu shows, once it has stayed the same for a moment.</summary>
        private void Note()
        {
            string now = !m_Menu.Open ? "closed" : $"page {m_Menu.Page}" + (m_Menu.Crossing ? ", crossover " + m_Menu.Crossover : "") + (m_Tool.InUse ? $", step {m_Tool.Stage}, {Building.Word(m_Tool.Form)}\n  plan: {m_Tool.Plan}\n  notes: {m_Tool.Notes}\n  not possible: {m_Tool.Fields}" : "");
            float time = UnityEngine.Time.realtimeSinceStartup;
            if (now != m_Seen) { m_Seen = now; m_SeenAt = time; return; }
            if (now == m_Noted || time - m_SeenAt < 0.5f) return;
            m_Noted = now;
            Mod.Log.Info("Menu: " + now.Replace("\n", " | ").Replace('\t', ' '));
        }

        private float m_Calm = -1f;
        /// <summary>
        /// The game has been up for a moment. While it starts, other mods still tell it where their pictures are, and if it looks for one of ours just then it can stop with an error
        /// ("Collection was modified", DefaultResourceHandler.RequestResourceAsync); so nothing with pictures opens by itself before that is over.
        /// </summary>
        private bool Calm()
        {
            GameManager game = GameManager.instance;
            if (game == null || game.state != GameManager.State.WorldReady || game.isGameLoading) { m_Calm = -1f; return false; }
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (m_Calm < 0f) m_Calm = now;
            return now - m_Calm > 3f;
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, Game.GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            Settings.ForgetNews();
            m_Menu.Forget();
        }

        protected override void OnUpdate()
        {
            switch (Shortcut.Pressed(World))
            {
                case StationMakerKeys.Action: m_Menu.Toggle(); break;
                case StationMakerKeys.Stations: m_Menu.Show(RailMenu.Stations); break;
                case StationMakerKeys.Tracks: m_Menu.Show(RailMenu.Tracks); break;
                case StationMakerKeys.Lines: m_Menu.Show(RailMenu.Lines); break;
                case StationMakerKeys.Crossover: m_Menu.ShowCross(); break;
                case StationMakerKeys.Build: m_Tool.Build(); break;
            }
            using var took = Timing.Of("panel");
            Plugins.Watch(m_Menu.Open);
            m_Menu.Watch();
            m_Menu.Refresh();
            if (Settings.Details) Note();
            base.OnUpdate();
        }
    }
}
