using System;
using System.Globalization;
using System.IO;
using Colossal.PSI.Environment;
using StationStudio;

namespace StationDisplayProto
{
    /// <summary>What the player chose in the panel, kept in a small text file.</summary>
    public static class Settings
    {
        public const int LengthStep = 10;

        /// <summary>A new station ends here at the latest.</summary>
        public static int Longest { get; private set; } = (int)TrackRules.MaxLength;
        /// <summary>Language of the signs. Follows the game's language only until the first start with this mod; from then on it is the player's choice.</summary>
        public static string Language { get; private set; } = "en-US";
        /// <summary>Signs show the name given to the station.</summary>
        public static bool Names { get; private set; } = true;
        /// <summary>Tracks beside the chosen one become part of the station.</summary>
        public static bool Neighbours { get; private set; } = true;
        /// <summary>Platforms outside the outermost tracks where these have none on their other side.</summary>
        public static bool Outside { get; private set; } = true;
        /// <summary>Elevated stations: the stairs go up inside the building instead of along the platforms outside it.</summary>
        public static bool Inside { get; private set; } = true;
        /// <summary>The first way into a station on the ground: 0 a hall over the tracks, 1 a station house beside them, 2 only gates at the back of the platforms.</summary>
        public static int Entry { get; private set; }
        /// <summary>Further places on the ground get: 0 gates at the back of the platforms, 1 a station house beside the tracks, 2 a hall over them.</summary>
        public static int Further { get; private set; }
        /// <summary>Where the tracks end, the hall stands across their end instead of over them.</summary>
        public static bool Terminus { get; private set; } = true;
        /// <summary>Storeys of shops and offices over the hall, 0 = none.</summary>
        public static int Tower { get; private set; }
        /// <summary>A covered way to a station near by. Only when asked for: up to 0.63.x it was on from the start and led to stations eighty metres away nobody had thought of.</summary>
        public static bool Links => CanLink && s_Links;
        /// <summary>Not offered for now: they only go where the mod thinks best. They come back once the player can draw them, raise them and choose how wide they are. Those that stand somewhere go on working.</summary>
        public static readonly bool CanLink = false;
        private static bool s_Links;
        /// <summary>A track that crosses high over or under the station becomes a part of it, see StationToolSystem.JudgeAll.</summary>
        public static bool Cross { get; private set; } = true;
        /// <summary>The platform of a single track goes on the side away from the street.</summary>
        public static bool FarSide { get; private set; }
        /// <summary>A single track gets a platform on either side.</summary>
        public static bool BothSides { get; private set; }
        /// <summary>The hall of an elevated station hangs over a road that is in its way, where there is room for that.</summary>
        public static bool OverRoad { get; private set; } = true;
        /// <summary>The hall of an elevated station has its way in at the end, towards a street that passes under the station, where there is one.</summary>
        public static bool ToStreet { get; private set; }
        /// <summary>Together with that: on how many sides of the hall there is a way in, too.</summary>
        public static int SideDoors { get; private set; }
        /// <summary>Storeys of the store beside the square; 0 = none, or one of StationStudio.Mall.Squares in its place.</summary>
        public static int Mall { get; private set; }
        /// <summary>A small station with several platforms gets a bridge over the tracks.</summary>
        public static bool FootBridge { get; private set; } = true;
        /// <summary>Where tracks cross, the building goes on over the lower platforms, see Cross.Cover.</summary>
        public static bool Wrap { get; private set; } = true;
        /// <summary>One arched roof over all tracks in place of the canopies.</summary>
        public static bool GreatRoof { get; private set; }
        /// <summary>Screens with doors along the edges of the platforms.</summary>
        public static bool Doors { get; private set; }
        /// <summary>Rails from one track to the other at the ends of the next stations, for trains to turn round there.</summary>
        public static bool Turning { get; private set; } = true;
        /// <summary>Half of the stairs between hall and platforms is an escalator.</summary>
        public static bool Escalators { get; private set; } = true;
        /// <summary>The tracks of new stations are parts of them, see OwnTracks.cs.</summary>
        public static bool Joined { get; private set; } = true;
        /// <summary>The ground beside the next stations is paved along the whole station, not only before the entrances.</summary>
        public static bool Paving { get; private set; } = true;
        /// <summary>Shops under elevated tracks where there is room.</summary>
        public static bool Shops { get; private set; }
        /// <summary>The columns under the platforms of elevated stations: which of StationStudio.Posts.Steps, and 0 thin, 1 usual, 2 rather thick, 3 as thick as the game's own pillars.</summary>
        public static int PostStep { get; private set; }
        public static int PostSize { get; private set; } = 1;
        private static readonly string[] s_PostSizes = { "thin", "usual", "thick", "full" };
        /// <summary>0 square, 1 round.</summary>
        public static int PostShape { get; private set; }
        public static Posts Posts => new Posts(Posts.Steps[PostStep], PostSize, PostShape == 1);
        /// <summary>The classic building: 0 small to 3 huge and 4 grand, with low wings or not, and its platforms 0.85 m or 1.10 m over the rails.</summary>
        public static int ClassicSize { get; private set; } = 1;
        private static readonly string[] s_ClassicSizes = { "small", "usual", "large", "huge", "grand" };
        private static readonly int[] s_ClassicBays = { ClassicForm.Least, ClassicForm.Usual, ClassicForm.Large, ClassicForm.Huge, ClassicForm.Usual };
        public static bool ClassicWings { get; private set; } = true;
        /// <summary>Over the tracks: 0 with its front to the street, 1 across the tracks.</summary>
        public static int ClassicTurn { get; private set; }
        /// <summary>Beside the tracks: 0 with its front away from them, or turned by a quarter, seen from above: 1 clockwise, 2 the other way.</summary>
        public static int ClassicQuarter { get; private set; }
        private static readonly string[] s_Quarters = { "none", "right", "left" };
        /// <summary>The same with its front to the street: 0 a second front behind, 1 a plain back.</summary>
        public static int ClassicRear { get; private set; }
        /// <summary>Which of Dress.Tops the platforms get.</summary>
        public static int PlatformHeight { get; private set; } = 1;
        private static readonly string[] s_Heights = { "low", "usual", "high" };
        /// <summary>Beside the tracks or beyond their end.</summary>
        public static ClassicForm Classic => new ClassicForm { Bays = s_ClassicBays[ClassicSize], Grand = ClassicSize == 4, Wings = ClassicWings, High = PlatformHeight == 2, Along = ClassicTurn == 0, Plain = ClassicTurn == 0 && ClassicRear == 1, Turn = ClassicQuarter == 2 ? -1 : ClassicQuarter };
        /// <summary>Over the tracks; there the largest one is the huge one.</summary>
        public static ClassicForm ClassicOver => new ClassicForm { Bays = s_ClassicBays[Math.Min(ClassicSize, 3)], High = PlatformHeight == 2, Along = ClassicTurn == 0, Plain = ClassicTurn == 0 && ClassicRear == 1 };
        /// <summary>The models of the stations are used again the next time the game runs. Only in the file, for when something is wrong with them.</summary>
        public static bool KeepModels { get; private set; } = true;
        /// <summary>How long the hall in the middle is along the track: 0 as usual, up to 4; see s_Extras.</summary>
        public static int Hall { get; private set; }
        /// <summary>The same as metres more than usual at either end.</summary>
        public static float Extra => s_Extras[Hall];
        private static readonly float[] s_Extras = { 0f, StationSpec.Part, 2f * StationSpec.Part, 4f * StationSpec.Part, StationSpec.MostExtra };      // 15, 30, 45, 75 and 120 m
        private const int News = 2;         // goes up with every version that has something new to tell; the words are in Mod.cs ("News…")
        private static int s_NewsSeen;
        private static bool s_NewsAsked;
        /// <summary>What is new opens by itself after an update until the player has closed it once. Whoever is new to the mod is not asked: the guide is for them.</summary>
        public static bool ShowNews => s_NewsAsked || s_NewsSeen < News;
        public static void AskNews() { s_NewsAsked = true; }
        /// <summary>Opened from the guide and left open: it does not follow into the main menu or another city.</summary>
        public static void ForgetNews() { s_NewsAsked = false; }
        public static void NewsDone() { s_NewsAsked = false; if (s_NewsSeen >= News) return; s_NewsSeen = News; Save(); }
        private const int Guide = 1;        // goes up when the guide has something new to say to everybody
        private static int s_GuideSeen;
        /// <summary>The guide opens with the menu until the player has closed it once, or every time if that is wanted.</summary>
        public static bool ShowGuide => GuideAgain || s_GuideSeen < Guide;
        public static void GuideDone() { if (s_GuideSeen >= Guide) return; s_GuideSeen = Guide; Save(); }
        public static bool GuideAgain { get; private set; }
        public static void ToggleGuide() { GuideAgain = !GuideAgain; Save(); }
        /// <summary>The icons that open the menu: at the top left of the screen, and in the bar at the bottom.</summary>
        public static bool TopIcon { get; private set; } = true;
        public static bool BarIcon { get; private set; } = true;
        public static void ToggleTopIcon() { TopIcon = !TopIcon; Save(); }
        public static void ToggleBarIcon() { BarIcon = !BarIcon; Save(); }
        /// <summary>Much more is written to the log. Only in the options.</summary>
        public static bool Details { get; private set; }
        public static void ToggleDetails() { Details = !Details; Save(); Mod.Log.Info("Detailed log: " + (Details ? "on" : "off")); if (Details) foreach (string line in Lines()) Mod.Log.Info("Setting: " + line); }
        /// <summary>What new stations look like, the name of a recipe.</summary>
        private static string s_Look = Recipe.Usual;
        /// <summary>The chosen look; the usual one as long as the plugin of the chosen one is not there.</summary>
        public static string Look => Recipe.Get(s_Look).Id;
        /// <summary>As it goes into the record of a station.</summary>
        public static string LookMark => Recipe.Get(Look).Mark;
        /// <summary>Changes with every choice, so that what was worked out before can be told to be out of date.</summary>
        public static int Stamp { get; private set; }

        public static string File => System.IO.Path.Combine(EnvPath.kUserDataPath, "ModsData", "StationDisplayProto", "settings.txt");

        public static void Load(string gameLanguage)
        {
            s_Usual = Lines();
            Language = SignArt.Known(gameLanguage);
            try
            {
                if (!System.IO.File.Exists(File)) { s_NewsSeen = News; Save(); return; }
                foreach (string line in System.IO.File.ReadAllLines(File)) Read(line);
                s_Written = Lines();
            }
            catch (Exception e)
            {
                Mod.Log.Warn(e, "Could not read the settings; using the usual ones");
                s_Unread = true;
                s_NewsSeen = News;      // who knows; and closing it would write over the file
                PutAside();
            }
        }

        private static bool s_Unread;      // the file is there but could not be read, and there is no copy of it yet

        /// <summary>The next change writes over the file, so there has to be a copy first. False: it cannot even be copied, another program may hold it.</summary>
        private static bool PutAside()
        {
            if (!s_Unread) return true;
            try { if (System.IO.File.Exists(File)) System.IO.File.Copy(File, File + ".unread", true); s_Unread = false; }
            catch (Exception) { return false; }
            return true;
        }

        private static void Read(string line)
        {
            int i = line.IndexOf('=');
            if (i < 0) return;
            string value = line.Substring(i + 1).Trim();
            switch (line.Substring(0, i).Trim())
            {
                case "longest": if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int l)) Longest = Limit(l); break;
                case "signLanguage": if (Array.IndexOf(SignArt.Languages, value) >= 0) Language = value; break;
                case "stationNames": Names = value != "no"; break;
                case "neighbours": Neighbours = value != "no"; break;
                case "cross": Cross = value != "no"; break;
                case "outside": Outside = value != "no"; break;
                case "stairsInside": Inside = value != "no"; break;
                case "gates": if (value == "no") Further = 2; break;      // up to 0.34
                case "entry": Entry = Math.Max(0, Array.IndexOf(s_Entries, value)); break;
                case "further": Further = Math.Max(0, Array.IndexOf(s_Further, value)); break;
                case "terminus": Terminus = value != "no"; break;
                case "tower": if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int storeys)) Tower = Storeys(storeys); break;
                case "overRoad": OverRoad = value != "no"; break;
                case "toStreet": ToStreet = value == "yes"; break;
                case "sideDoors": SideDoors = value == "2" ? 2 : value == "1" ? 1 : 0; break;
                case "farSide": FarSide = value == "yes"; break;
                case "bothSides": BothSides = value == "yes"; break;
                case "joinNear": s_Links = value == "yes"; break;      // "links" up to 0.63.x: on for everybody, so it says nothing about what is wanted
                case "mall": if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int beside)) Mall = Beside(beside); break;
                case "footBridge": FootBridge = value != "no"; break;
                case "oneBuilding": Wrap = value != "no"; break;
                case "greatRoof": GreatRoof = value == "yes"; break;
                case "keepModels": KeepModels = value != "no"; break;
                case "doors": Doors = value == "yes"; break;
                case "turning": Turning = value != "no"; break;
                case "ownTracks": Joined = value != "no"; break;
                case "escalators": Escalators = value != "no"; break;
                case "paving": Paving = value != "no"; break;
                case "shops": Shops = value == "yes"; break;
                case "postStep": if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int step)) PostStep = Math.Max(0, Array.IndexOf(Posts.Steps, step)); break;
                case "postSize": if (value == "2") PostSize = 3; /* the thickest there was up to 0.59 */ else if (value == "0") PostSize = 0; else PostSize = Array.IndexOf(s_PostSizes, value) is int size && size >= 0 ? size : 1; break;
                case "classicSize": ClassicSize = Array.IndexOf(s_ClassicSizes, value) is int large && large >= 0 ? large : 1; break;
                case "classicWings": ClassicWings = value != "no"; break;
                case "classicQuarter": ClassicQuarter = Math.Max(0, Array.IndexOf(s_Quarters, value)); break;
                case "classicTurn": ClassicTurn = value == "across" ? 1 : 0; break;
                case "classicRear": ClassicRear = value == "plain" ? 1 : 0; break;
                case "platformHeight": PlatformHeight = Array.IndexOf(s_Heights, value) is int top && top >= 0 ? top : 1; break;
                case "postShape": PostShape = value == "round" ? 1 : 0; break;
                case "hallLength": if (value.Length == 1 && value[0] >= '0' && value[0] < '0' + s_Extras.Length) Hall = value[0] - '0'; else if (value == "-1") Entry = 2; /* up to 0.34 */ break;
                case "look": s_Look = value; break;
                case "news": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out s_NewsSeen); break;
                case "guideAgain": GuideAgain = value == "yes"; break;
                case "guide": int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out s_GuideSeen); break;
                case "topIcon": TopIcon = value != "no"; break;
                case "barIcon": BarIcon = value != "no"; break;
                case "details": Details = value == "yes"; break;
                case "tracksAsOne": AsOne = value == "yes"; break;
                case "tracksLevel": Level = value == "yes"; break;
                case "crossover": Crossover = Math.Max(1, Array.IndexOf(s_Crossovers, value)); break;
                case "joints": Joints = Math.Max(0, Array.IndexOf(s_Joints, value)); break;
                case "trackKind": TrackKind = StationStudio.TrackKind.Read(value) ?? TrackKind; break;
                case "trackKindsSaved": s_Saved.Clear(); foreach (string k in value.Split('|')) if (StationStudio.TrackKind.Read(k) is StationStudio.TrackKind kept && s_Saved.Count < MostSaved && !s_Saved.Contains(kept)) s_Saved.Add(kept); break;
                case "trackKindsLaid": foreach (string k in value.Split('|')) if (StationStudio.TrackKind.Read(k) is StationStudio.TrackKind laid && s_Laid.Count < MostLaid && !s_Laid.Contains(laid)) s_Laid.Add(laid); break;
            }
        }

        // ------------------------------------------------------------ the usual ones again

        /// <summary>As they are before the file is read, line by line.</summary>
        private static string[] s_Usual = Array.Empty<string>();
        /// <summary>What is not about the next station or the next tracks is left alone: these are on the page in the options or were gathered over time.</summary>
        private static readonly string[] s_Kept = { "signLanguage", "stationNames", "guide", "news", "guideAgain", "topIcon", "barIcon", "details", "keepModels", "trackKindsLaid", "trackKindsSaved" };
        /// <summary>Called first, for whatever goes by the settings at that moment.</summary>
        public static Action BeforeReset;

        public static void Reset()
        {
            try { BeforeReset?.Invoke(); } catch (Exception e) { Mod.Log.Error(e, "The menu could not be closed before the settings change"); }
            foreach (string line in s_Usual) if (Array.IndexOf(s_Kept, line.Substring(0, line.IndexOf('='))) < 0) Read(line);
            Save();
            Mod.Log.Info("The settings of the menu are the usual ones again");
        }


        private static int Limit(int l) => Math.Max((int)TrackRules.MinLength, Math.Min((int)TrackRules.MaxLength, l));

        /// <summary>Several tracks are laid as one net instead of side by side.</summary>
        public static bool AsOne { get; private set; }
        public static void SetAsOne(bool one) { AsOne = one; Save(); }
        /// <summary>Tracks stay at the height of their start instead of following the ground; see LevelSystem.</summary>
        public static bool Level { get; private set; }
        public static void SetLevel(bool level) { if (level == Level) return; Level = level; Save(); }
        /// <summary>What such a net is like; the same for railway and underground.</summary>
        public static StationStudio.TrackKind TrackKind { get; private set; } = StationStudio.TrackKind.Usual(false);
        public static void SetTrackKind(StationStudio.TrackKind kind) { TrackKind = kind.As(false); Save(); }
        private static readonly string[] s_Crossovers = { "", "right", "left", "both" };
        /// <summary>The shape of the next crossover, see StationStudio.Crossover.</summary>
        public static int Crossover { get; private set; } = 3;
        public static void SetCrossover(int n) { if (n < 1 || n >= s_Crossovers.Length || n == Crossover) return; Crossover = n; Save(); }

        private static readonly string[] s_Joints = { "game", "short", "usual", "long" };
        /// <summary>How long the joints of such nets are where the tracks go to the side: 0 as the game makes them, 1 short, 2 usual, 3 long; see JointShapeSystem.</summary>
        public static int Joints { get; private set; } = 2;
        public static void SetJoints(int n) { if (n < 0 || n >= s_Joints.Length || n == Joints) return; Joints = n; Save(); }
        private const int MostLaid = 6;
        private static readonly System.Collections.Generic.List<StationStudio.TrackKind> s_Laid = new System.Collections.Generic.List<StationStudio.TrackKind>();
        public const int MostSaved = 30;
        private static System.Collections.Generic.IEnumerable<StationStudio.TrackKind> Ready => Array.ConvertAll(new[] { "b 4.0 b 4.0 a 4.0 a", "b 4.0 b 10.0 a 4.0 a", "b 10.0 b 4.0 a 10.0 a", "b 4.0 t 4.0 a", "t 10.0 t", "b 4.0 b 4.0 b 4.0 a 4.0 a 4.0 a" }, n => StationStudio.TrackKind.Read(StationStudio.TrackKind.Prefix + "train " + n));
        private static readonly System.Collections.Generic.List<StationStudio.TrackKind> s_Saved = new System.Collections.Generic.List<StationStudio.TrackKind>(Ready);
        /// <summary>The ones the player keeps, in the player's order; some are there from the start.</summary>
        public static System.Collections.Generic.IReadOnlyList<StationStudio.TrackKind> Saved => s_Saved;
        public static void Keep(StationStudio.TrackKind kind) { kind = kind.As(false); if (s_Saved.Contains(kind) || s_Saved.Count >= MostSaved) return; s_Saved.Insert(0, kind); Save(); }
        public static void Discard(StationStudio.TrackKind kind) { if (s_Saved.Remove(kind.As(false))) Save(); }
        /// <summary>Puts one of them in another place.</summary>
        public static void Place(StationStudio.TrackKind kind, int at)
        {
            kind = kind.As(false);
            if (!s_Saved.Remove(kind)) return;
            s_Saved.Insert(Math.Max(0, Math.Min(s_Saved.Count, at)), kind);
            Save();
        }
        /// <summary>Those that were there from the start and are not any more come back at the end.</summary>
        public static void KeepReady() { foreach (StationStudio.TrackKind k in Ready) if (!s_Saved.Contains(k) && s_Saved.Count < MostSaved) s_Saved.Add(k); Save(); }
        /// <summary>Takes one out of those laid before.</summary>
        public static void Forget(StationStudio.TrackKind kind) { if (s_Laid.Remove(kind.As(false))) Save(); }
        /// <summary>The ones laid last, the last one first.</summary>
        public static System.Collections.Generic.IReadOnlyList<StationStudio.TrackKind> Laid => s_Laid;
        public static void Lay(StationStudio.TrackKind kind)
        {
            kind = kind.As(false);
            if (s_Laid.Count > 0 && s_Laid[0].Equals(kind)) return;
            s_Laid.Remove(kind);
            s_Laid.Insert(0, kind);
            if (s_Laid.Count > MostLaid) s_Laid.RemoveAt(MostLaid);
            Save();
        }

        public static void SetLongest(int metres) { Longest = Limit(metres); Save(); }

        public static void StepLanguage(int by)
        {
            int n = SignArt.Languages.Length, i = Array.IndexOf(SignArt.Languages, Language);
            Language = SignArt.Languages[((i + by) % n + n) % n];
            Save();
        }

        public static void SetLanguage(string language)
        {
            if (language == Language || Array.IndexOf(SignArt.Languages, language) < 0) return;
            Language = language;
            Save();
        }

        public static void ToggleNames() { Names = !Names; Save(); }

        public static void ToggleCross() { Cross = !Cross; Save(); }
        public static void ToggleNeighbours() { Neighbours = !Neighbours; Save(); }

        public static void ToggleOutside() { Outside = !Outside; Save(); }

        public static void ToggleInside() { Inside = !Inside; Save(); }
        public static void SetEntry(int kind) { if (kind < 0 || kind > 2 || kind == Entry) return; Entry = kind; Save(); }
        public static void StepFurther() { Further = (Further + 1) % 3; Save(); }
        private static readonly string[] s_Entries = { "hall", "house", "gates" }, s_Further = { "gates", "house", "hall" };
        public static void SetTower(int storeys) { Tower = Storeys(storeys); Save(); }
        public static void SetMall(int storeys) { Mall = Beside(storeys); Save(); }
        private static int Beside(int n) => System.Array.IndexOf(StationStudio.Mall.Squares, n) >= 0 ? n : n < StationStudio.Mall.LeastStoreys ? 0 : n > StationStudio.Mall.MostStoreys ? StationStudio.Mall.MostStoreys : n;
        private static int Storeys(int n) => n < StationStudio.ModernStation.LeastTower ? 0 : n > StationStudio.ModernStation.MostTower ? StationStudio.ModernStation.MostTower : n;
        public static void SetWrap(bool on) { Wrap = on; Save(); }
        public static void ToggleWrap() => SetWrap(!Wrap);
        public static void ToggleFootBridge() { FootBridge = !FootBridge; Save(); }
        public static void ToggleGreatRoof() { GreatRoof = !GreatRoof; Save(); }
        public static void ToggleDoors() { Doors = !Doors; Save(); }
        public static void ToggleTurning() { Turning = !Turning; Save(); }
        public static void ToggleJoined() { Joined = !Joined; Save(); }
        public static void ToggleEscalators() { Escalators = !Escalators; Save(); }
        public static void TogglePaving() { Paving = !Paving; Save(); }
        public static void ToggleShops() { Shops = !Shops; Save(); }
        public static void ToggleOverRoad() { OverRoad = !OverRoad; Save(); }
        public static void SetSideDoors(int n) { if (n < 0 || n > 2 || n == SideDoors) return; SideDoors = n; Save(); }
        public static void SetToStreet(int on) { if (ToStreet == (on == 1)) return; ToStreet = on == 1; Save(); }
        /// <summary>0: one platform, 1: on the other side, 2: on both.</summary>
        public static void SetSingle(int n) { BothSides = n == 2; if (n != 2) FarSide = n == 1; Save(); }
        public static void ToggleLinks() { s_Links = !s_Links; Save(); }
        public static void ToggleTerminus() { Terminus = !Terminus; Save(); }

        public static void SetPosts(int step) { if (step < 0 || step >= Posts.Steps.Length || step == PostStep) return; PostStep = step; Save(); }
        public static void SetPostSize(int size) { if (size < 0 || size >= s_PostSizes.Length || size == PostSize) return; PostSize = size; Save(); }
        public static void SetClassicSize(int size) { if (size < 0 || size >= s_ClassicSizes.Length || size == ClassicSize) return; ClassicSize = size; Save(); }
        public static void ToggleClassicWings() { ClassicWings = !ClassicWings; Save(); }
        public static void SetClassicQuarter(int to) { if (to < 0 || to >= s_Quarters.Length || to == ClassicQuarter) return; ClassicQuarter = to; Save(); }
        public static void SetClassicTurn(int to) { if (to < 0 || to > 1 || to == ClassicTurn) return; ClassicTurn = to; Save(); }
        public static void SetClassicRear(int to) { if (to < 0 || to > 1 || to == ClassicRear) return; ClassicRear = to; Save(); }
        public static void SetPlatformHeight(int height) { if (height < 0 || height >= s_Heights.Length || height == PlatformHeight) return; PlatformHeight = height; Save(); }
        public static void SetPostShape(int shape) { if (shape < 0 || shape > 1 || shape == PostShape) return; PostShape = shape; Save(); }
        public static void SetHall(int size) { if (size < 0 || size >= s_Extras.Length || size == Hall) return; Hall = size; Save(); }

        public static void SetLook(string id)
        {
            if (!Recipe.Has(id) || id == Look) return;
            s_Look = id;
            Save();
        }

        public static string LookId => Look;

        /// <summary>The one the chosen look belongs to.</summary>
        public static Building Building => Recipe.Get(Look).Building;

        /// <summary>Its first look with it; the points on the tracks stay.</summary>
        public static void SetBuilding(string id)
        {
            if (id == Building.Id) return;
            foreach (Recipe r in Recipe.All) if (r.Building.Id == id) { SetLook(r.Id); return; }
        }

        /// <summary>All buildings for the panel: id, name, the forms it can have, and its pictures with its first look, one for each form; as Looks.</summary>
        public static string Buildings
        {
            get
            {
                int stamp = Plugins.Stamp * 1000 + Guests.Pictures;
                if (s_Buildings != null && s_BuildingsTongue == Mod.Tongue && s_BuildingsStamp == stamp) return s_Buildings;
                s_BuildingsTongue = Mod.Tongue;
                s_BuildingsStamp = stamp;
                var lines = new System.Collections.Generic.List<string>();
                foreach (Building b in Building.All)
                {
                    Recipe first = null;
                    foreach (Recipe r in Recipe.All) if (r.Building == b) { first = r; break; }
                    if (first == null) continue;
                    lines.Add(b.Id + "\t" + Clean(b.Title.In(Mod.Tongue)) + "\t" + string.Join(",", Array.ConvertAll(Array.FindAll(Building.Kinds, f => b.Can(f)), Building.Word)) + "\t" + Plugins.ViewsOf(first));
                }
                return s_Buildings = string.Join("\n", lines);
            }
        }
        private static string s_Buildings, s_BuildingsTongue;
        private static int s_BuildingsStamp;

        /// <summary>All looks for the panel: id, building, name, picture, author and the pictures of the building with it, one per line, apart by tabs.</summary>
        public static string Looks
        {
            get
            {
                if (s_Looks != null && s_LooksTongue == Mod.Tongue && s_LooksStamp == Plugins.Stamp * 1000 + Guests.Pictures) return s_Looks;
                s_LooksTongue = Mod.Tongue;
                s_LooksStamp = Plugins.Stamp * 1000 + Guests.Pictures;
                var lines = new System.Collections.Generic.List<string>();
                foreach (Recipe r in Recipe.All) lines.Add(r.Id + "\t" + r.Building.Id + "\t" + Clean(r.Title.In(Mod.Tongue)) + "\t" + Plugins.UrlOf(r) + "\t" + (r.From == null || r.From.Id == Plugin.Included ? "" : Clean(r.From.Author)) + "\t" + Plugins.ViewsOf(r));
                return s_Looks = string.Join("\n", lines);
            }
        }

        /// <summary>Something else than a setting changed that new stations depend on.</summary>
        public static void Touch() => Stamp++;

        private static string s_Looks;
        private static string s_LooksTongue;
        private static int s_LooksStamp;
        private static string Clean(string s) => s.Replace('\t', ' ').Replace('\n', ' ');

        private static string[] Lines() => new[] { "longest=" + Longest.ToString(CultureInfo.InvariantCulture), "signLanguage=" + Language, "stationNames=" + (Names ? "yes" : "no"), "neighbours=" + (Neighbours ? "yes" : "no"), "cross=" + (Cross ? "yes" : "no"), "entry=" + s_Entries[Entry], "further=" + s_Further[Further], "terminus=" + (Terminus ? "yes" : "no"), "tower=" + Tower.ToString(CultureInfo.InvariantCulture), "joinNear=" + (s_Links ? "yes" : "no"), "overRoad=" + (OverRoad ? "yes" : "no"), "toStreet=" + (ToStreet ? "yes" : "no"), "sideDoors=" + SideDoors.ToString(CultureInfo.InvariantCulture), "farSide=" + (FarSide ? "yes" : "no"), "bothSides=" + (BothSides ? "yes" : "no"), "mall=" + Mall.ToString(CultureInfo.InvariantCulture), "footBridge=" + (FootBridge ? "yes" : "no"), "oneBuilding=" + (Wrap ? "yes" : "no"), "greatRoof=" + (GreatRoof ? "yes" : "no"), "doors=" + (Doors ? "yes" : "no"), "turning=" + (Turning ? "yes" : "no"), "ownTracks=" + (Joined ? "yes" : "no"), "keepModels=" + (KeepModels ? "yes" : "no"), "escalators=" + (Escalators ? "yes" : "no"), "shops=" + (Shops ? "yes" : "no"), "paving=" + (Paving ? "yes" : "no"), "postStep=" + Posts.Steps[PostStep].ToString(CultureInfo.InvariantCulture), "postShape=" + (PostShape == 1 ? "round" : "square"), "postSize=" + s_PostSizes[PostSize], "classicSize=" + s_ClassicSizes[ClassicSize], "classicWings=" + (ClassicWings ? "yes" : "no"), "classicTurn=" + (ClassicTurn == 1 ? "across" : "front"), "classicQuarter=" + s_Quarters[ClassicQuarter], "classicRear=" + (ClassicRear == 1 ? "plain" : "front"), "platformHeight=" + s_Heights[PlatformHeight], "outside=" + (Outside ? "yes" : "no"), "stairsInside=" + (Inside ? "yes" : "no"), "hallLength=" + Hall, "look=" + s_Look, "topIcon=" + (TopIcon ? "yes" : "no"), "barIcon=" + (BarIcon ? "yes" : "no"), "details=" + (Details ? "yes" : "no"), "guide=" + s_GuideSeen.ToString(CultureInfo.InvariantCulture), "news=" + s_NewsSeen.ToString(CultureInfo.InvariantCulture), "guideAgain=" + (GuideAgain ? "yes" : "no"), "tracksAsOne=" + (AsOne ? "yes" : "no"), "tracksLevel=" + (Level ? "yes" : "no"), "joints=" + s_Joints[Joints], "crossover=" + s_Crossovers[Crossover], "trackKind=" + TrackKind.Name, "trackKindsLaid=" + string.Join("|", s_Laid.ConvertAll(k => k.Name)), "trackKindsSaved=" + string.Join("|", s_Saved.ConvertAll(k => k.Name)) };
        private static string[] s_Written;     // as they were written last

        /// <summary>Written beside the file first, so that it is there as it was or as it is to be, not half written; where the system cannot exchange the two, it is copied.</summary>
        internal static void WriteWhole(string file, string[] lines)
        {
            string part = file + ".part";
            System.IO.File.WriteAllLines(part, lines);
            if (!System.IO.File.Exists(file)) { System.IO.File.Move(part, file); return; }
            try { System.IO.File.Replace(part, file, null); }
            catch (Exception) { System.IO.File.Copy(part, file, true); System.IO.File.Delete(part); }
        }

        private static void Save()
        {
            Stamp++;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File));
                if (!PutAside()) { Mod.Log.Warn("The settings are not saved: the file cannot be read, and it is not to be lost"); return; }
                string[] lines = Lines();
                WriteWhole(File, lines);
                if (Details && s_Written != null) foreach (string line in lines) if (Array.IndexOf(s_Written, line) < 0) Mod.Log.Info("Setting: " + line);
                s_Written = lines;
            }
            catch (Exception e) { Mod.Log.Warn(e, "Could not save the settings"); }
        }
    }
}
