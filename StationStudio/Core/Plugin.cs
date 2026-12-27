using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace StationStudio
{
    /// <summary>
    /// Station buildings and looks somebody else made: a folder "StationMaker" in any mod, with a file plugin.json and a recipe for each look
    /// (see recipes/modern.json), models and pictures beside them. No program is in it, so nothing in it can do more than change how
    /// stations look. Every mistake is said in words and only takes away the look it is in.
    /// </summary>
    public sealed class Plugin
    {
        public const string FolderName = "StationMaker", Manifest = "plugin.json";
        /// <summary>The name of what the program itself brings in this way.</summary>
        public const string Included = "station-maker.looks";

        public string Folder { get; private set; }
        public string Id { get; private set; }
        public int Version { get; private set; }
        public Names Title { get; private set; }
        public string TitleJa => Title.In("ja");
        public string TitleEn => Title.In("en");
        public string Author { get; private set; }
        public readonly List<Recipe> Looks = new List<Recipe>();
        public readonly List<Building> Buildings = new List<Building>();
        /// <summary>What could not be read and why, a line each, for whoever makes the plugin.</summary>
        public readonly List<string> Troubles = new List<string>();

        /// <summary>What was made of the files, for the same people: works, but may not be what they wanted.</summary>
        public readonly List<string> Notes = new List<string>();

        /// <summary>Of what plugin.json and the looks can say. Later programs read those of today, too.</summary>
        public const int Format = 1;
        const int MostLooks = 50, LongestText = 200000;

        /// <summary>Throws when the plugin itself cannot be used; a look or a building that cannot is left out and is in Troubles. mine: it is one somebody is working on, not one out of a mod.</summary>
        public static Plugin Read(string folder, bool mine = true, bool own = false)
        {
            var p = new Plugin { Folder = Path.GetFullPath(folder) };
            var d = Object(Path.Combine(folder, Manifest), Manifest);
            if (!(d.TryGetValue("format", out object f0) && f0 is double format && format >= 1 && format == Math.Floor(format))) throw new InvalidDataException($"{Manifest}: \"format\": {Format} is missing");
            if (format > Format) throw new InvalidDataException($"{Manifest}: this needs a newer version of Station Maker (\"format\" {format}; this one knows {Format})");
            foreach (string k in d.Keys) if (Array.IndexOf(new[] { "format", "id", "version", "title", "author", "buildings" }, k) < 0) throw new InvalidDataException($"{Manifest}: \"{k}\" is not known");
            string Word(Dictionary<string, object> from, string k) => from.TryGetValue(k, out object v) && v is string s && s.Trim().Length > 0 && s.Length <= 100 ? s.Trim() : throw new InvalidDataException($"{Manifest}: \"{k}\" must be a text of up to 100 letters");
            p.Id = Word(d, "id"); if (!GoodId(p.Id, 40) || p.Id.IndexOf('.') < 0) throw new InvalidDataException($"{Manifest}: \"id\" must look like \"your-name.your-pack\": small letters, digits, - and _, with a dot");
            if (own != (p.Id == Included) || !own && p.Id.StartsWith("station-maker.", StringComparison.Ordinal)) throw new InvalidDataException($"{Manifest}: names with \"station-maker.\" are for the program itself; put your own name before the dot");
            if (!mine && p.Id.StartsWith("example.", StringComparison.Ordinal)) throw new InvalidDataException($"{Manifest}: \"{p.Id}\" is the name of an example; give it a name of its own before it is published");
            p.Version = d.TryGetValue("version", out object n) && n is double x && x >= 1 && x <= 999999 && x == Math.Floor(x) ? (int)x : throw new InvalidDataException($"{Manifest}: \"version\" must be a whole number from 1 on");
            try { p.Title = Names.Read(d.TryGetValue("title", out object t) ? t : null, "title"); } catch (InvalidDataException e) { throw new InvalidDataException($"{Manifest}: {e.Message}"); }
            p.Author = Word(d, "author"); var named = !d.TryGetValue("buildings", out object bs) ? new Dictionary<string, object>() : bs as Dictionary<string, object> ?? throw new InvalidDataException($"{Manifest}: \"buildings\" must be {{ ... }}"); if (named.Count > MostLooks) throw new InvalidDataException($"more than {MostLooks} buildings");
            foreach (var e in named)
                try
                {
                    if (!GoodId(e.Key, 20) || e.Key.IndexOf('.') >= 0) throw new InvalidDataException("the name of a building must be small letters, digits, - and _, 20 at most"); if (e.Key == Building.Modern.Id) throw new InvalidDataException("the program has a building of that name");
                    p.Buildings.Add(new Building(p, e.Key, e.Value as Dictionary<string, object> ?? throw new InvalidDataException("{ ... } expected")));
                }
                catch (Exception x1) { p.Troubles.Add($"{Manifest}, building \"{e.Key}\": {Said(x1)}"); }

            var files = Directory.GetFiles(folder, "*.json").Where(f => !string.Equals(Path.GetFileName(f), Manifest, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToArray();
            if (files.Length > MostLooks) throw new InvalidDataException($"more than {MostLooks} looks");
            var texts = new Dictionary<string, Dictionary<string, object>>(Recipe.OwnTexts);
            foreach (string f in files)
            {
                string name = Path.GetFileNameWithoutExtension(f);
                try
                {
                    if (!GoodId(name, 20) || name.IndexOf('.') >= 0) throw new InvalidDataException("the name of the file must be small letters, digits, - and _, 20 at most");
                    if (Recipe.OwnTexts.ContainsKey(name)) throw new InvalidDataException("the program has a look of that name");
                    var o = Object(f, null); if (o.ContainsKey("id")) throw new InvalidDataException("no \"id\" here: it is the name of the file"); if (o.ContainsKey("version")) throw new InvalidDataException($"no \"version\" here: it is that in {Manifest}");
                    o["id"] = p.Id + "." + name; texts.Add(name, o);
                }
                catch (Exception e) { p.Troubles.Add(Path.GetFileName(f) + ": " + Said(e)); }
            }
            // a building nobody made a look for has the colours of the usual one
            foreach (Building b in p.Buildings)
            {
                string name = b.Id.Substring(p.Id.Length + 1); if (texts.Values.Any(o => o.TryGetValue("building", out object of) && of as string == name)) continue; if (texts.ContainsKey(name)) { p.Troubles.Add($"{name}.json: \"building\": \"{name}\" is missing"); continue; }
                texts.Add(name, new Dictionary<string, object> { ["id"] = b.Id, ["base"] = Recipe.Usual, ["building"] = name, ["title"] = ((Dictionary<string, object>)named[name])["title"] });
            }
            foreach (var o in texts)
            {
                if (Recipe.OwnTexts.ContainsKey(o.Key)) continue;
                try { p.Looks.Add(new Recipe(o.Value, texts, p)); }
                catch (Exception e) { p.Troubles.Add(o.Key + ".json: " + Said(e)); }
            }
            if (p.Looks.Count == 0 && p.Troubles.Count == 0) p.Troubles.Add("there is no look in it");
            p._models.Clear(); return p;
        }

        /// <summary>A building by the name a look gives: one of its own, or of the program.</summary>
        internal Building BuildingOf(string name) => Buildings.FirstOrDefault(b => b.Id == Id + "." + name) ?? (name == Building.Modern.Id ? Building.Modern : throw new InvalidDataException($"there is no building \"{name}\" in {Manifest} that can be used"));

        readonly Dictionary<string, Model3> _models = new Dictionary<string, Model3>();
        /// <summary>Each model is read once, however many looks use it.</summary>
        internal Model3 Once(string key, Func<Model3> read) { if (!_models.TryGetValue(key, out Model3 m)) _models[key] = m = read(); return m; }

        Dictionary<string, string> _pictures;
        /// <summary>A picture anywhere in the folder by its bare name, whatever its letters are, small or large; null when there is none.</summary>
        internal Shot Find(string name)
        {
            if (_pictures == null) { _pictures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (string f in Directory.GetFiles(Folder, "*.png", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).Take(1000)) if (!_pictures.ContainsKey(Path.GetFileName(f))) _pictures[Path.GetFileName(f)] = f; }
            if (!_pictures.TryGetValue(name, out string file)) return null; if (new FileInfo(file).Length > MostPicture) throw new InvalidDataException($"\"{name}\" is larger than {MostPicture / 1048576} MB"); return new Shot { Name = name, File = file };
        }
        const long MostPicture = 64 * 1048576L;

        /// <summary>For the panel. What the system says of a file has its whole path in it, and with that the name of the user.</summary>
        public static string Said(Exception e) => e is InvalidDataException ? e.Message : e is IOException || e is UnauthorizedAccessException ? "a file cannot be read (" + e.GetType().Name + ")" : e.GetType().Name;

        static Dictionary<string, object> Object(string file, string name)
        {
            string at = name == null ? "" : name + ": ";
            if (new FileInfo(file).Length > LongestText) throw new InvalidDataException(at + "the file is too long");
            try { return Json.Read(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object> ?? throw new InvalidDataException("{ ... } expected"); }
            catch (InvalidDataException e) { throw new InvalidDataException(at + e.Message); }
        }

        internal static bool GoodId(string s, int most) => s.Length > 0 && s.Length <= most && s[0] != '.' && s[s.Length - 1] != '.' && s.IndexOf("..", StringComparison.Ordinal) < 0 && s.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.' || c == '_');

        internal Shot ShotOf(string name) => new Shot { Name = name, File = PictureOf(name, true) };

        /// <summary>The whole path of a file the plugin names. It must be in the plugin's own folder.</summary>
        internal string FileOf(string name, string ending, long most)
        {
            if (name.Length > 100 || name.Any(c => c < ' ' || c > '~' || "\\:*?\"<>|%#".IndexOf(c) >= 0) || name.Split('/').Any(s => s.Length == 0 || s[0] == '.' || s[0] == ' ' || s[s.Length - 1] == '.' || s[s.Length - 1] == ' ')) throw new InvalidDataException($"\"{name}\" is no name for a file here: letters, digits and / for folders");
            if (!name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"\"{name}\" must end in {ending}");
            string file = Path.Combine(Folder, name.Replace('/', Path.DirectorySeparatorChar)); if (!File.Exists(file)) throw new InvalidDataException($"there is no file \"{name}\"");
            if (new FileInfo(file).Length > most) throw new InvalidDataException($"\"{name}\" is larger than {most / 1048576} MB"); return file;
        }

        /// <summary>The building in each of its forms: { "ground": "a.png", ... }, or "a-*.png" with the word of the form for the star.</summary>
        internal Dictionary<Form, string> PicturesOf(object v)
        {
            var r = new Dictionary<Form, string>();
            if (v is string s)
            {
                if (s.Count(c => c == '*') != 1) throw new InvalidDataException("\"pictures\" must have one * where the form goes, like \"pictures/my-look-*.png\"");
                foreach (Form k in Building.Kinds) { string name = s.Replace("*", Building.Word(k)); if (File.Exists(Path.Combine(Folder, name.Replace('/', Path.DirectorySeparatorChar)))) r[k] = PictureOf(name, false); }
                return r.Count > 0 ? r : throw new InvalidDataException($"there is no file \"{s}\"; for the * put {string.Join(", ", Building.Kinds.Select(Building.Word))}");
            }
            foreach (var e in v as Dictionary<string, object> ?? throw new InvalidDataException("\"pictures\" must be { ... } or a name with a *"))
            {
                Form form = Building.Kinds.FirstOrDefault(k => Building.Word(k) == e.Key); if (form == Form.None) throw new InvalidDataException($"there is no form \"{e.Key}\"; possible are {string.Join(", ", Building.Kinds.Select(Building.Word))}");
                r[form] = PictureOf(e.Value as string ?? throw new InvalidDataException("\"pictures\": names of files expected"), false);
            }
            return r;
        }

        internal string PictureOf(string name, bool tiles)
        {
            string file = FileOf(name, ".png", MostPicture);
            try
            {
                var (w, h) = Png.Look(file);
                if (tiles && (w < 4 || h < 4 || w > 4096 || h > 4096)) throw new InvalidDataException($"it is {w} x {h}; at most 4096 x 4096");      // see Png.Fit
                if (!tiles && (w > 1024 || h > 1024)) throw new InvalidDataException($"it is {w} x {h}; at most 1024 x 1024");
            }
            catch (InvalidDataException e) { throw new InvalidDataException($"\"{name}\": {e.Message}"); }
            return file;
        }
    }

    /// <summary>A plain colour for a material, or the average its picture gets.</summary>
    public sealed class Shade { public Vector3 Rgb; /* 0 to 1, as on a screen */ public float Alpha = 1f; public float? Smooth, Metal; }

    /// <summary>Pictures for a material that is a pattern; Size = metres one picture covers across and along.</summary>
    public sealed class Skin { public Shot Color, Normal, Mask; /* the mask is that of glTF: rough in green, metal in blue, each times the number below */ public bool RoughMetal; public Vector3 Tint = Vector3.One; public float Smooth = 0.3f, Metal; public Vector2 Size; }
}
