using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace StationStudio
{
    /// <summary>What the chosen tracks make of a station. Nobody chooses it: it follows from the ground and the tracks.</summary>
    [Flags]
    public enum Form { None = 0, Ground = 1, Elevated = 2, Slope = 4, Cut = 8, Cross = 16, Head = 32, /* the hall hangs over a road */ Road = 64, All = 127 }

    /// <summary>A name in the languages of the game; where one is missing the English one is used, or whichever there is.</summary>
    public sealed class Names
    {
        public static readonly string[] Languages = { "en", "ja", "de", "es", "fr", "it", "ko", "pl", "pt-BR", "ru", "zh-HANS", "zh-HANT" };
        readonly Dictionary<string, string> _of = new Dictionary<string, string>();

        public Names(string en, string ja, string simplified, string traditional) { _of["en"] = en; _of["ja"] = ja; _of["zh-HANS"] = simplified; _of["zh-HANT"] = traditional; }
        Names() { }

        /// <summary>One text for all, or { "en": ..., "ja": ... }.</summary>
        public static Names Read(object v, string what)
        {
            var r = new Names(); string Good(object t) => t is string s && s.Trim().Length > 0 && s.Length <= 100 && !s.Any(char.IsControl) ? s.Trim() : throw new InvalidDataException($"\"{what}\" must be a text of up to 100 letters, or {{ \"en\": \"...\", \"ja\": \"...\" }}");
            if (!(v is Dictionary<string, object> d)) { r._of["en"] = Good(v); return r; }
            foreach (var e in d) { if (Array.IndexOf(Languages, e.Key) < 0) throw new InvalidDataException($"\"{e.Key}\" in \"{what}\" is no language of the game; possible are {string.Join(", ", Languages)}"); r._of[e.Key] = Good(e.Value); }
            if (r._of.Count == 0) throw new InvalidDataException($"\"{what}\" is empty"); return r;
        }

        public string In(string language)
        {
            if (language != null && _of.TryGetValue(language, out string s) || _of.TryGetValue("en", out s)) return s;
            foreach (string l in Languages) if (_of.TryGetValue(l, out s)) return s; return "";
        }
    }

    /// <summary>
    /// A kind of station building: the shape, to which the looks (Recipe) give colours and materials. Every look belongs to one.
    /// A building need not be able to stand everywhere: Forms says where it can. The program has its own; a plugin can bring more, and
    /// with "house" they are buildings of another shape altogether (see Ahead).
    /// </summary>
    public sealed class Building
    {
        public string Id { get; }
        public Names Title { get; }
        public string TitleJa => Title.In("ja");
        public string TitleEn => Title.In("en");
        public Form Forms { get; }
        /// <summary>Who brings it; null = the program itself.</summary>
        public Plugin From { get; }
        /// <summary>What the file says of the building that stands before the gates; null = that of the program.</summary>
        internal Dictionary<string, object> House { get; }
        public bool HasHouse => House != null;
        /// <summary>The name of a building of the game that is the whole station, see Guest; null = it is made here.</summary>
        public string Station { get; }
        /// <summary>How many tracks a station with it can have, and how far apart the outermost ones can be.</summary>
        public int LeastTracks { get; private set; } = 1;
        public int MostTracks { get; private set; } = Layout.MostTracks;
        public float Widest { get; private set; } = Survey.Widest;
        /// <summary>Pictures for the list, files: by form, and the one for all others under None.</summary>
        public IReadOnlyDictionary<Form, string> Pictures { get; }

        /// <summary>Where a building of a plugin's own shape can stand.</summary>
        public const Form ForHouses = Form.Ground | Form.Slope;

        /// <summary>Tracks a whole station can be bent along.</summary>
        public const Form ForStations = Form.Elevated | Form.Road;

        private Building(string id, Names title, Form forms) { Id = id; Title = title; Forms = forms; Pictures = new Dictionary<Form, string>(); }

        internal Building(Plugin from, string name, Dictionary<string, object> d)
        {
            From = from; Id = from.Id + "." + name; foreach (string k in d.Keys) if (Array.IndexOf(new[] { "title", "forms", "house", "station", "tracks", "width", "picture", "pictures" }, k) < 0) throw new InvalidDataException($"\"{k}\" is not known here");
            Title = Names.Read(d.TryGetValue("title", out object t) ? t : null, "title"); House = !d.TryGetValue("house", out object h) ? null : h as Dictionary<string, object> ?? throw new InvalidDataException("\"house\" must be { ... }"); Forms = House != null ? ForHouses : Form.All;
            if (d.TryGetValue("station", out object whole))
            {
                if (House != null) throw new InvalidDataException("\"house\" and \"station\" do not go together: one is a part of a station made here, the other is all of it"); var w = whole as Dictionary<string, object> ?? throw new InvalidDataException("\"station\" must be { \"asset\": \"name\" }"); foreach (string k in w.Keys) if (k != "asset") throw new InvalidDataException($"\"{k}\" is not known in \"station\"");
                Station = w.TryGetValue("asset", out object n) && n is string name1 && name1.Trim().Length > 0 && name1.Length <= 200 && !name1.Any(char.IsControl) ? name1.Trim() : throw new InvalidDataException("\"asset\" of \"station\" must be the name of a building in the game"); Forms = ForStations;
            }
            if (d.TryGetValue("forms", out object f))
            {
                Form can = Forms; Forms = Form.None; foreach (object o in f as List<object> ?? throw new InvalidDataException("\"forms\" must be [ ... ]")) { Form one = Named(o as string); if ((can & one) == 0) throw new InvalidDataException($"this building cannot be used for \"{o}\"; possible are {string.Join(", ", Kinds.Where(k => (can & k) != 0).Select(Word))}"); Forms |= one; }
                if (Forms == Form.None) throw new InvalidDataException("\"forms\" is empty");
            }
            if ((d.ContainsKey("tracks") || d.ContainsKey("width")) && Station != null) throw new InvalidDataException("\"tracks\" and \"width\" are not for a \"station\": it always stands on one double track");
            if (d.TryGetValue("tracks", out object many))
            {
                var two = many as List<object> ?? new List<object> { 1d, many }; int Whole(object v) => v is double x && x >= 1 && x <= Layout.MostTracks && x == Math.Floor(x) ? (int)x : throw new InvalidDataException($"\"tracks\" must be the most tracks it can have, 1 to {Layout.MostTracks}, or [least, most]");
                if (two.Count != 2) Whole(null); LeastTracks = Whole(two[0]); MostTracks = Whole(two[1]); if (LeastTracks > MostTracks) Whole(null);
            }
            if (d.TryGetValue("width", out object broad)) Widest = broad is double w1 && w1 >= 4 && w1 <= Survey.Widest ? (float)w1 : throw new InvalidDataException($"\"width\" must be the distance between its outermost tracks, 4 to {Survey.Widest:0} m");
            var p = new Dictionary<Form, string>(); if (d.TryGetValue("picture", out object one1)) p[Form.None] = from.PictureOf(one1 as string ?? throw new InvalidDataException("\"picture\" must be the name of a file"), false);
            if (d.TryGetValue("pictures", out object ps)) foreach (var e in from.PicturesOf(ps)) p[e.Key] = e.Value;
            Pictures = p;
        }

        static Form Named(string s) { foreach (Form k in Kinds) if (Word(k) == s) return k; throw new InvalidDataException($"there is no form \"{s}\"; possible are {string.Join(", ", Kinds.Select(Word))}"); }

        public static readonly Building Modern = new Building("modern", new Names("Modern station", "モダン駅舎", "现代站房", "現代站房"), Form.All);
        /// <summary>A great hall of stone behind giant columns, see ClassicHall. Its size is one of the choices of a station (Dress.Classic).</summary>
        public static readonly Building Classic = new Building("classic", new Names("Classic station", "クラシック駅舎", "古典站房", "古典站房"), Form.Head | Form.Ground | Form.Elevated | Form.Slope | Form.Cut | Form.Cross | Form.Road);
        static volatile IReadOnlyList<Building> s_All = new[] { Modern, Classic };
        /// <summary>In the order of the list.</summary>
        public static IReadOnlyList<Building> All => s_All;

        /// <summary>Takes those of these plugins in that have a look, in place of those of an earlier call.</summary>
        internal static void Take(IEnumerable<Recipe> looks)
        {
            var all = new List<Building> { Modern, Classic }; foreach (Recipe r in looks) if (!all.Contains(r.Building)) all.Add(r.Building); s_All = all;
        }

        public static bool Has(string id) => s_All.Any(b => b.Id == id);
        public static Building Get(string id) => s_All.FirstOrDefault(b => b.Id == id) ?? throw new InvalidDataException($"there is no building \"{id}\"");

        public bool Can(Form form) => (Forms & form) == form;

        /// <summary>One by one, in the order of the list.</summary>
        public static readonly Form[] Kinds = { Form.Ground, Form.Elevated, Form.Road, Form.Slope, Form.Cut, Form.Cross, Form.Head };

        /// <summary>As the panel and the pictures call it.</summary>
        public static string Word(Form form) => form == Form.None ? "" : form.ToString().ToLowerInvariant();
    }
}
