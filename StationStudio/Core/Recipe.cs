using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace StationStudio
{
    /// <summary>
    /// What a kind of station looks like, read from a file: which parts it is put together from, what stands on the platforms,
    /// which materials it is made of. See recipes/modern.json. Nothing in here may move a place where people walk or trains
    /// stop: a station whose recipe is missing is shown with the ordinary one and goes on working.
    /// </summary>
    public sealed class Recipe
    {
        public sealed class Item { public string Name; public float[] At; }

        public string Id { get; private set; }
        public int Version { get; private set; }
        public Names Title { get; private set; }
        public string TitleJa => Title.In("ja");
        public string TitleEn => Title.In("en");
        /// <summary>The building it gives colours and materials to.</summary>
        public Building Building { get; private set; }
        /// <summary>The look of the program's own that it goes back to; the pictures of the building from the air are of that one.</summary>
        public string Family { get; private set; }
        public string[] Parts { get; private set; }
        /// <summary>Part of the platform length under the canopy, distance of its columns, distance of the beams for the overhead wires.</summary>
        public float Share { get; private set; }
        public float Bay { get; private set; }
        public float Wires { get; private set; }
        public float Every { get; private set; }
        /// <summary>Strength of the lamps on the floors over the hall of an elevated station; dark walls need less.</summary>
        public float Upstairs { get; private set; }
        public Item[] Side { get; private set; }
        public string[] Island { get; private set; }
        /// <summary>Index = the material a part asks for; null when nothing is replaced.</summary>
        public Mat[] Materials { get; private set; }

        /// <summary>Colours and pictures the look brings along; empty for most.</summary>
        public IReadOnlyDictionary<Mat, Shade> Colors { get; private set; }
        public IReadOnlyDictionary<Mat, Skin> Skins { get; private set; }
        /// <summary>Metres one repeat of a pattern covers, by GameMaterials.Groups; null = as usual, all or this one.</summary>
        public Vector2?[] Tiles { get; private set; }
        /// <summary>Models of a plugin: roofs over side platforms and islands, things for platforms by name; null = the program's own.</summary>
        public CanopyKit SideRoof { get; private set; }
        public CanopyKit IslandRoof { get; private set; }
        /// <summary>Roofs of the hall over the tracks and of the one at the end of the tracks, made of bays across them; and of the small house on the ground.</summary>
        public CanopyKit HallRoof { get; private set; }
        public CanopyKit HeadRoof { get; private set; }
        public Model3 GateRoof { get; private set; }
        /// <summary>The middle of the board with the name in front of that house: from the back of the platform, and above it.</summary>
        public Vector2 GateName { get; private set; }
        /// <summary>The same for the hall at the end of the tracks: from its back, and above its floor.</summary>
        public Vector2 HeadName { get; private set; }
        public IReadOnlyDictionary<string, Model3> Things { get; private set; }
        /// <summary>How many pictures go with its models, see GameMaterials.ModelsFor.</summary>
        public int Own { get; private set; }
        /// <summary>Its pictures are those of ClassicArt, which the program brings in a file of their own.</summary>
        public bool Classic { get; private set; }
        /// <summary>The building of a plugin's own shape; null = that of the program.</summary>
        public HouseModel House { get; private set; }
        /// <summary>The picture for the list, a file; null = station-display-ui/look-name.png of the program.</summary>
        public string Picture { get; private set; }
        /// <summary>The whole building with this look, by form, files; as far as a plugin has them.</summary>
        public IReadOnlyDictionary<Form, string> Pictures { get; private set; } = new Dictionary<Form, string>();
        /// <summary>Who brings it; null = the program itself.</summary>
        public Plugin From { get; private set; }
        /// <summary>What goes into the record of a station: the name, and for a look out of a plugin its version.</summary>
        public string Mark => From == null ? Id : Id + " " + From.Version.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public const string Usual = "modern";
        internal static readonly Dictionary<string, Dictionary<string, object>> OwnTexts = new Dictionary<string, Dictionary<string, object>>();
        static readonly Dictionary<string, Recipe> s_Own = LoadOwn();
        static volatile Dictionary<string, Recipe> s_All = s_Own;       // never changed, only replaced: stations are built beside each other

        /// <summary>Takes the looks of these plugins in, in place of those of an earlier call. With two of one name the later counts.</summary>
        public static void Take(IEnumerable<Plugin> plugins)
        {
            var all = new Dictionary<string, Recipe>(s_Own); foreach (Plugin p in plugins) foreach (Recipe r in p.Looks) all[r.Id] = r; s_All = all; Building.Take(All);
        }

        /// <summary>The usual one first.</summary>
        public static IReadOnlyList<Recipe> All => s_All.Values.OrderBy(r => r.Id == Usual ? 0 : r.From == null ? 1 : 2).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();
        public static bool Has(string id) => id != null && s_All.ContainsKey(id);
        /// <summary>The looks the program brings as files were an example before 0.57.0, and stations of that time say so.</summary>
        const string Before = "example.brick-pack.";
        public static Recipe Get(string id) => id != null && (s_All.TryGetValue(id, out Recipe r) || id.StartsWith(Before, StringComparison.Ordinal) && s_All.TryGetValue(Plugin.Included + "." + id.Substring(Before.Length), out r)) ? r : s_All[Usual];

        static Dictionary<string, Recipe> LoadOwn()
        {
            var texts = OwnTexts; var a = typeof(Recipe).Assembly;
            foreach (string n in a.GetManifestResourceNames())
            {
                if (!n.StartsWith("recipe.", StringComparison.Ordinal)) continue;
                using var r = new StreamReader(a.GetManifestResourceStream(n), Encoding.UTF8);
                var d = Json.Read(r.ReadToEnd()) as Dictionary<string, object> ?? throw new InvalidDataException(n); texts.Add((string)d["id"], d);
            }
            var all = new Dictionary<string, Recipe>();
            foreach (var t in texts) all.Add(t.Key, new Recipe(t.Value, texts));
            return all;
        }

        /// <summary>others: recipes by name, for "base".</summary>
        public Recipe(Dictionary<string, object> file, IReadOnlyDictionary<string, Dictionary<string, object>> others, Plugin from = null)
        {
            From = from;
            // from the base up; a later file replaces whole entries, but for the canopy, whose numbers and roofs count one by one
            var all = new Dictionary<string, object>(); var chain = new List<Dictionary<string, object>> { file };
            while (chain[chain.Count - 1].TryGetValue("base", out object b))
            {
                if (!(b is string name) || !others.TryGetValue(name, out var next)) throw new InvalidDataException($"the base \"{b}\" is not there");
                if (chain.Contains(next)) throw new InvalidDataException("the recipes are each other's base"); chain.Add(next);
            }
            if (from != null && !chain.Exists(c => c.TryGetValue("id", out object o1) && o1 is string s1 && OwnTexts.ContainsKey(s1))) chain.Add(OwnTexts[Usual]);      // who says nothing means the usual one
            if (from != null) foreach (var c in chain) { if (c.TryGetValue("id", out object o2) && o2 is string s2 && OwnTexts.ContainsKey(s2)) continue; if (c.ContainsKey("parts")) throw new InvalidDataException("\"parts\" is not for plugins; \"without\": [ ... ] says what to leave out"); if (c.ContainsKey("atlas")) throw new InvalidDataException("\"atlas\" is now \"own\": { \"name of the material\": { \"color\": ... } }"); }
            if (from != null && !file.ContainsKey("title")) throw new InvalidDataException("\"title\" is missing: the name of this look in the list");
            for (int i = chain.Count - 1; i >= 0; i--) foreach (var e in chain[i])
                if (e.Key == "canopy" && e.Value is Dictionary<string, object> own && all.TryGetValue("canopy", out object under) && under is Dictionary<string, object> below) { var both = new Dictionary<string, object>(below); foreach (var x in own) both[x.Key] = x.Value; all["canopy"] = both; }
                else all[e.Key] = e.Value;
            foreach (string k in all.Keys) if (Array.IndexOf(new[] { "id", "base", "version", "title", "building", "parts", "canopy", "side", "island", "upstairs", "materials", "classic", "picture", "pictures", "colors", "textures", "own", "without", "house", "things", "hall", "gate", "terminus" }, k) < 0) throw new InvalidDataException($"\"{k}\" is not known");

            Id = Word(all, "id"); if (Id.Length == 0 || Id.Length > 60 || Id.Any(c => !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.' || c == '_'))) throw new InvalidDataException("\"id\" may have small letters, digits, - . and _");
            Version = from != null ? from.Version : (int)Number(all, "version", 1, 1000000);
            Title = Names.Read(Need(all, "title"), "title"); string of = all.ContainsKey("building") ? Word(all, "building") : Building.Modern.Id; Building = from != null ? from.BuildingOf(of) : Building.Get(of);
            Family = chain.Select(c => c.TryGetValue("id", out object own1) ? own1 as string : null).FirstOrDefault(n => n != null && OwnTexts.ContainsKey(n)) ?? Usual;
            Parts = Words(all, "parts"); if (all.ContainsKey("without")) { string[] no = Words(all, "without"); foreach (string p in no) if (Array.IndexOf(new[] { "canopy", "furniture" }, p) < 0) throw new InvalidDataException($"\"{p}\" cannot be left out; possible are canopy, furniture"); Parts = Parts.Where(p => Array.IndexOf(no, p) < 0).ToArray(); }
            foreach (string p in Parts) if (!ModernStation.Knows(p)) throw new InvalidDataException($"there is no part \"{p}\"");
            foreach (string need in new[] { "platform", "stairs", "street", "concourse" }) if (!Parts.Contains(need)) throw new InvalidDataException($"people need the part \"{need}\" to get to the trains");
            var c0 = Part(all, "canopy"); Share = Number(c0, "share", 0.5f, 1f); Bay = Number(c0, "bay", 4f, 16f); Wires = Number(c0, "wires", 20f, 60f);
            foreach (string k in c0.Keys) if (Array.IndexOf(new[] { "share", "bay", "wires", "side", "island" }, k) < 0) throw new InvalidDataException($"\"{k}\" is not known in \"canopy\"");
            if (all.ContainsKey("things")) ReadThings(Part(all, "things"));
            var side = Part(all, "side"); Every = Number(side, "every", 20f, 500f); Side = List(side, "items").Select(o =>
            {
                var d = o as Dictionary<string, object> ?? throw new InvalidDataException("\"items\": { ... } expected");
                return new Item { Name = Known(Word(d, "item")), At = List(d, "at").Select(v => v is double x && x >= 24 && x <= 500 ? (float)x : throw new InvalidDataException("\"at\": numbers from 24 on (nearer to the middle are the stairs)")).ToArray() };
            }).ToArray();
            Island = Words(all, "island").Select(Known).ToArray(); Upstairs = all.ContainsKey("upstairs") ? Number(all, "upstairs", 0.1f, 3f) : 0.9f;
            var m = Part(all, "materials"); if (m.Count > 0)
            {
                Materials = new Mat[(int)Mat.Count]; for (int i = 0; i < Materials.Length; i++) Materials[i] = (Mat)i;
                Mat M(string n) => Enum.TryParse(n, out Mat v) && (v < Mat.Ballast || v == Mat.RoofDark || from == null && (Array.IndexOf(StationStudio.Skins.Paints, v) >= 0 || GameMaterials.IsOwn(v))) && !char.IsDigit(n[0]) ? v : throw new InvalidDataException($"there is no material \"{n}\"");
                foreach (var e in m) Materials[(int)M(e.Key)] = M(e.Value as string ?? "?");
            }
            if (all.ContainsKey("picture")) Picture = Ours().PictureOf(Word(all, "picture"), false);
            if (file.TryGetValue("pictures", out object views)) Pictures = Ours().PicturesOf(views);      // not those of its base, which looks different
            if (c0.ContainsKey("side")) SideRoof = ReadKit(Part(c0, "side"), false); if (c0.ContainsKey("island")) IslandRoof = ReadKit(Part(c0, "island"), true);
            if (all.ContainsKey("hall")) HallRoof = ReadRow(Part(all, "hall"), "hall", 15f, 2f, -10.5f, 10.5f, 3f, 10f);
            if (all.ContainsKey("terminus")) HeadRoof = ReadRow(Part(all, "terminus"), "terminus", ModernStation.HeadDeep, 1.3f, -1f, ModernStation.HeadDeep + 6f, 6f, 14f);
            if (all.ContainsKey("gate")) ReadGate(Part(all, "gate"));
            if (all.ContainsKey("house") && !Building.HasHouse) throw new InvalidDataException("\"house\" is for a look of a building of your own that has one, too");
            if (Building.HasHouse) { var h = new Dictionary<string, object>(Building.House); if (all.ContainsKey("house")) { var other = Part(all, "house"); if (other.ContainsKey("model")) h.Remove("asset"); if (other.ContainsKey("asset")) h.Remove("model"); foreach (var e in other) h[e.Key] = e.Value; } ReadHouse(h); }
            var colors = ReadColors(all.ContainsKey("colors") ? Part(all, "colors") : new Dictionary<string, object>()); var skins = ReadSkins(all.ContainsKey("textures") ? Part(all, "textures") : new Dictionary<string, object>());
            if (_models.Count > 0) Paint(all.ContainsKey("own") ? Part(all, "own") : new Dictionary<string, object>(), colors, skins); Colors = colors; Skins = skins; _models = null;
            if (all.ContainsKey("classic")) { if (from != null) throw new InvalidDataException("\"classic\" is not known"); Classic = true; Own = GameMaterials.MostOwn; Tiles = ClassicArt.Tiles(); }
        }

        List<Model3> _models = new List<Model3>();

        /// <summary>Gives the models their materials.</summary>
        void Paint(Dictionary<string, object> own, Dictionary<Mat, Shade> colors, Dictionary<Mat, Skin> skins)
        {
            var said = new Dictionary<string, Skin>(); foreach (var e in own) said[e.Key] = ReadSkin(e.Value as Dictionary<string, object> ?? throw new InvalidDataException($"\"{e.Key}\" in \"own\" must be {{ ... }}"), e.Key, false);
            var painter = new Painter(said, From.Find); var done = new Dictionary<Glb, Glb>();
            foreach (Model3 m in _models) for (int l = 0; l < 3; l++) if (m.Lods[l] != null) { if (!done.TryGetValue(m.Lods[l], out Glb g)) done[m.Lods[l]] = g = m.Lods[l].With(painter); m.Lods[l] = g; }
            foreach (var e in painter.Shades) colors[e.Key] = e.Value; foreach (var e in painter.Skins) skins[e.Key] = e.Value; Own = painter.Skins.Count;
            foreach (string s in painter.Unused) Note($"\"own\" has a picture for the material \"{s}\", but no model has that material"); foreach (string s in painter.Said) Note(s);
        }

        void Note(string s) => From.Notes.Add(Id.Substring(From.Id.Length + 1) + ": " + s);

        void ReadHouse(Dictionary<string, object> d)
        {
            foreach (string n in d.Keys) if (Array.IndexOf(new[] { "asset", "model", "turn", "door", "up", "name", "parts", "back" }, n) < 0) throw new InvalidDataException($"\"{n}\" is not known in \"house\"");
            if (d.ContainsKey("asset") == d.ContainsKey("model")) throw new InvalidDataException("\"house\" needs either \"asset\", the name of a building in the game, or \"model\", a .glb file");
            var h = new HouseModel(); if (d.ContainsKey("turn")) { float t = Number(d, "turn", 0f, 270f); if (t % 90f != 0f) throw new InvalidDataException("\"turn\" must be 0, 90, 180 or 270"); h.Turn = (int)(t / 90f); }
            if (d.ContainsKey("door")) h.Door = Number(d, "door", -Ahead.MostHalf, Ahead.MostHalf); if (d.ContainsKey("up")) h.Up = Number(d, "up", -5f, 5f);
            if (d.ContainsKey("name")) { var n = List(d, "name"); if (n.Count < 2 || n.Count > 3 || !n.All(v => v is double x && x >= -Ahead.MostHalf * 2 && x <= Ahead.MostHalf * 2)) throw new InvalidDataException("\"name\" of \"house\" must be two or three numbers, where the middle of the board is: to the right of the door, above the street, and how far behind the front"); h.Name = new Vector3((float)(double)n[0], (float)(double)n[1], n.Count > 2 ? (float)(double)n[2] : 0f); }
            if (d.ContainsKey("back")) h.Back = Number(d, "back", Ahead.LeastDeep, Ahead.MostDeep);
            if (d.ContainsKey("parts")) { if (!d.ContainsKey("asset")) throw new InvalidDataException("\"parts\" of \"house\" is for an \"asset\"; a \"model\" is used as it is"); var n = List(d, "parts"); if (n.Count == 0 || n.Count > 32 || !n.All(v => v is string x && x.Trim().Length > 0)) throw new InvalidDataException("\"parts\" of \"house\" must be the names of one or more parts of the building's model"); h.Parts = n.Select(v => ((string)v).Trim()).Distinct().ToArray(); }
            if (d.ContainsKey("asset")) { h.Asset = Word(d, "asset").Trim(); if (h.Asset.Length == 0 || h.Asset.Length > 200) throw new InvalidDataException("\"asset\" must be the name of a building in the game"); House = h; return; }
            Model3 m = ReadModel(d, "model", new[] { 100000, 9000, 900 }, true, h.Turn), own = _models[_models.Count - 1]; h.Model = own; Glb g = own.Lods[0]; h.Min = g.Min; h.Max = g.Max; float wide = g.Max.X - g.Min.X, high = g.Max.Y - g.Min.Y;
            string size = FormattableString.Invariant($"{wide:0.#} m wide, {h.Deep:0.#} m deep and {high:0.#} m high");
            if (wide < Ahead.LeastHalf * 2f || wide > Ahead.MostHalf * 2f || h.Deep < Ahead.LeastDeep || h.Deep > Ahead.MostDeep || high > 100f) throw new InvalidDataException(FormattableString.Invariant($"the building is {size}; it may be from {Ahead.LeastHalf * 2f:0} to {Ahead.MostHalf * 2f:0} m wide, from {Ahead.LeastDeep:0} to {Ahead.MostDeep:0} m deep and up to 100 m high{(MathF.Max(wide, h.Deep) > 400f ? " (is it in centimetres?)" : "")}"));
            if (h.Back > g.Max.Z - g.Min.Z + 0.05f) throw new InvalidDataException(FormattableString.Invariant($"\"back\" is {h.Back:0.#} m from the front, but the building is only {g.Max.Z - g.Min.Z:0.#} m deep"));
            if (g.Min.Y < -6f || g.Min.Y > 1f) throw new InvalidDataException(FormattableString.Invariant($"the building goes from {g.Min.Y:0.#} to {g.Max.Y:0.#} m up; 0 must be the height of the street"));
            if (MathF.Abs(h.Door) > wide / 2f - 0.5f) throw new InvalidDataException(FormattableString.Invariant($"\"door\" is {h.Door:0.#} m from the middle, but the building is only {wide:0.#} m wide"));
            Note($"the building is {size}; triangles near {own.Lods[0].Triangles}, in the middle {own.Lods[1]?.Triangles ?? 0}, far away {own.Lods[2]?.Triangles ?? 0}"); House = h;
        }

        /// <summary>most: triangles allowed near, in the middle and far away. What is missing is made out of the level before, see Fewer. small: may be missing far away. turn: quarter turns.</summary>
        Model3 ReadModel(Dictionary<string, object> d, string k, int[] most, bool small, int turn = 0)
        {
            var m = new Model3(); object v = Need(d, k); var names = new string[3]; string[] levels = { "near", "middle", "far" };
            if (v is string one) names[0] = one; else { var o = v as Dictionary<string, object> ?? throw new InvalidDataException($"\"{k}\" must be a file or {{ \"near\": ..., \"middle\": ..., \"far\": ... }}"); foreach (string n in o.Keys) if (Array.IndexOf(levels, n) < 0) throw new InvalidDataException($"\"{n}\" is not known in \"{k}\""); names[0] = Word(o, "near"); for (int i = 1; i < 3; i++) if (o.ContainsKey(levels[i])) names[i] = Word(o, levels[i]); }
            for (int i = 0; i < 3; i++)
            {
                if (names[i] != null)
                {
                    string file = Ours().FileOf(names[i], ".glb", 128 * 1048576L); Glb g; try { g = From.Once(file + "|" + turn, () => { var one1 = new Model3(); one1.Lods[0] = Glb.Read(file).Turned(turn); return one1; }).Lods[0]; } catch (InvalidDataException e) { throw new InvalidDataException($"\"{names[i]}\": {e.Message}"); }
                    if (g.Triangles > most[i]) throw new InvalidDataException($"\"{names[i]}\" has {g.Triangles} triangles; at most {most[i]} are allowed for \"{levels[i]}\""); m.Lods[i] = g;
                }
                else if (m.Lods[i - 1] != null && m.Lods[i - 1].Triangles <= most[i]) m.Lods[i] = m.Lods[i - 1];
                else
                {
                    Glb last = m.Lods[i - 1], g = last == null ? null : From.Once(names[0] + "|" + turn + "|" + string.Join("|", names) + "|" + i + "|" + most[i], () => { var one1 = new Model3(); one1.Lods[0] = last.Simpler(most[i]); return one1; }).Lods[0];
                    if (g != null && g.Triangles <= most[i] * 1.5f) m.Lods[i] = g; else if (!small) throw new InvalidDataException($"\"{k}\" needs a \"{levels[i]}\" model with at most {most[i]} triangles; making one out of the finer one did not work");
                }
            }
            _models.Add(m); return m;
        }

        void ReadThings(Dictionary<string, object> d)
        {
            var r = new Dictionary<string, Model3>();
            foreach (string n in d.Keys)
            {
                if (!Plugin.GoodId(n, 20) || n == "none" || n == "sign" || n == "clock") throw new InvalidDataException($"\"{n}\" is no name for a thing: small letters, digits, - and _, and not none, sign or clock"); Model3 m = ReadModel(d, n, new[] { 2500, 600, 60 }, true); Glb g = m.Lods[0];
                if (g.Min.X < -1.25f || g.Max.X > 0.05f || g.Min.Y < -0.1f || g.Max.Y > 2.6f || MathF.Max(-g.Min.Z, g.Max.Z) > 1.6f) throw new InvalidDataException($"\"{n}\" is too large or not in its place: it may go from -1.25 to 0 across (0 is the back of the platform, the track is on the minus side), from 0 to 2.6 up, and from -1.6 to 1.6 along; it goes from {Say(g.Min)} to {Say(g.Max)}");
                r[n] = m;
            }
            Things = r;
        }

        static string Say(Vector3 v) => FormattableString.Invariant($"({v.X:0.##}, {v.Z:0.##}, {v.Y:0.##})");      // across, along, up: as in Blender

        /// <summary>A roof of bays across the tracks. from, to: how far it may go along the track; low, high: and up.</summary>
        CanopyKit ReadRow(Dictionary<string, object> d, string of, float width, float over, float from, float to, float low, float high)
        {
            bool hall = of == "hall"; foreach (string n in d.Keys) if (Array.IndexOf(new[] { "roof", "end", "length", "over", hall ? "grow" : "name" }, n) < 0) throw new InvalidDataException($"\"{n}\" is not known in \"{of}\"");
            var k = new CanopyKit { Island = hall, Width = width, Length = Number(d, "length", 3f, 20f), Over = d.ContainsKey("over") ? Number(d, "over", 0f, 3f) : over, Roof = ReadModel(d, "roof", new[] { 3000, 800, 150 }, false), Grow0 = 1f, Grow1 = 6f }; if (d.ContainsKey("end")) k.End = ReadModel(d, "end", new[] { 1500, 400, 80 }, true);
            if (d.ContainsKey("grow")) { var g = List(d, "grow"); if (g.Count != 2 || !g.All(v => v is double)) throw new InvalidDataException("\"grow\" must be two numbers"); k.Grow0 = (float)(double)g[0]; k.Grow1 = (float)(double)g[1]; if (!(k.Grow0 >= 0f) || !(k.Grow1 <= 7.5f) || !(k.Grow1 - k.Grow0 >= 1f)) throw new InvalidDataException("\"grow\" of \"hall\" must be two numbers from 0 to 7.5, at least 1 apart: between them the roof gets longer when the hall does"); }
            if (!hall) HeadName = NameAt(d, of, new Vector2(18.7f, 8.05f), 22f, 14f);
            for (int i = 0; i < 6; i++)
            {
                Glb g = i < 3 ? k.Roof.Lods[i] : k.End?.Lods[i - 3]; if (g == null) continue; string what = i < 3 ? "roof" : "end"; const float hair = 0.005f;
                if (g.Min.Z < from - hair || g.Max.Z > to + hair || g.Min.Y < low - hair || g.Max.Y > high + hair) throw new InvalidDataException(FormattableString.Invariant($"the {what} of \"{of}\" may go from {from:0.##} to {to:0.##} along the track and from {low:0.##} to {high:0.##} up; it goes from ") + $"{Say(g.Min)} to {Say(g.Max)}");
                if (i < 3 && (MathF.Abs(g.Min.X + k.Length / 2f) > 0.02f || MathF.Abs(g.Max.X - k.Length / 2f) > 0.02f)) throw new InvalidDataException(FormattableString.Invariant($"the roof of \"{of}\" must go across the tracks from {-k.Length / 2f:0.##} to {k.Length / 2f:0.##}, half of \"length\" either way; it goes from ") + $"{Say(g.Min)} to {Say(g.Max)}");
                if (i >= 3 && (g.Min.X < -1f || g.Max.X > 1f)) throw new InvalidDataException($"the end of \"{of}\" may go from -1 to 1 across the tracks; it goes from {Say(g.Min)} to {Say(g.Max)}");
            }
            return k;
        }

        /// <summary>Where the board with the name is: how far to the front, and how high.</summary>
        static Vector2 NameAt(Dictionary<string, object> d, string of, Vector2 usual, float front, float high)
        {
            if (!d.ContainsKey("name")) return usual; var g = List(d, "name"); if (g.Count == 2 && g[0] is double a && g[1] is double b && a >= 0 && a <= front && b >= 2 && b <= high) return new Vector2((float)a, (float)b);
            throw new InvalidDataException(FormattableString.Invariant($"\"name\" of \"{of}\" must be two numbers, where the middle of the board is: 0 to {front:0.##} to the front, and 2 to {high:0.##} up"));
        }

        void ReadGate(Dictionary<string, object> d)
        {
            foreach (string n in d.Keys) if (n != "roof" && n != "name") throw new InvalidDataException($"\"{n}\" is not known in \"gate\""); GateRoof = ReadModel(d, "roof", new[] { 4000, 1000, 200 }, false); GateName = NameAt(d, "gate", new Vector2(3.6f, 2.45f), 6.5f, 9f);
            foreach (Glb g in GateRoof.Lods) if (g.Min.X < -0.105f || g.Max.X > 6.405f || MathF.Max(-g.Min.Z, g.Max.Z) > 5.505f || g.Min.Y < 2.695f || g.Max.Y > 9.005f) throw new InvalidDataException($"the roof of \"gate\" may go from -0.1 to 6.4 across, from -5.5 to 5.5 along and from 2.7 to 9 up; it goes from {Say(g.Min)} to {Say(g.Max)}");
        }

        CanopyKit ReadKit(Dictionary<string, object> d, bool island)
        {
            string of = island ? "island" : "side"; foreach (string n in d.Keys) if (Array.IndexOf(new[] { "roof", "column", "end", "width", "length", "grow" }, n) < 0) throw new InvalidDataException($"\"{n}\" is not known in \"{of}\"");
            var k = new CanopyKit { Island = island, Width = Number(d, "width", 2f, 20f), Length = Number(d, "length", 2f, 20f), Roof = ReadModel(d, "roof", new[] { 2000, 600, 120 }, false) }; int[] few = { 800, 200, 40 };
            if (d.ContainsKey("column")) k.Column = ReadModel(d, "column", few, true); if (d.ContainsKey("end")) k.End = ReadModel(d, "end", few, true);
            float far = island ? k.Width / 2f : k.Width; k.Grow0 = island ? 0.6f : 0.3f; k.Grow1 = island ? far - 0.2f : far - 2f;
            if (d.ContainsKey("grow")) { var g = List(d, "grow"); if (g.Count != 2 || !g.All(v => v is double)) throw new InvalidDataException("\"grow\" must be two numbers"); k.Grow0 = (float)(double)g[0]; k.Grow1 = (float)(double)g[1]; }
            if (!(k.Grow0 >= 0f) || !(k.Grow1 <= far) || !(k.Grow1 - k.Grow0 >= 0.3f)) throw new InvalidDataException($"\"grow\" of \"{of}\" must be two numbers from 0 to {FormattableString.Invariant($"{far:0.##}")}, at least 0.3 apart: between them the roof gets wider or narrower");
            foreach (Glb g in k.Roof.Lods)
            {
                float least = island ? -far - 0.13f : -0.13f, most = island ? far + 0.13f : far + 1f; const float hair = 0.005f;
                if (g.Min.X < least - hair || g.Max.X > most + hair || g.Min.Y < 2.3f - hair || g.Max.Y > 6.5f + hair) throw new InvalidDataException(FormattableString.Invariant($"the roof of \"{of}\" may go from {least:0.##} to {most:0.##} across and from 2.3 to 6.5 up; it goes from ") + $"{Say(g.Min)} to {Say(g.Max)}");
                if (MathF.Abs(g.Min.Z + k.Length / 2f) > 0.02f || MathF.Abs(g.Max.Z - k.Length / 2f) > 0.02f) throw new InvalidDataException(FormattableString.Invariant($"the roof of \"{of}\" must go along from {-k.Length / 2f:0.##} to {k.Length / 2f:0.##}, half of \"length\" either way; it goes from ") + $"{Say(g.Min)} to {Say(g.Max)}");
            }
            if (k.Column != null) { Glb g = k.Column.Lods[0]; if (g.Min.Y < -0.1f || g.Max.Y > 6f || MathF.Max(-g.Min.Z, g.Max.Z) > 1.2f || g.Min.X < (island ? -1.2f : 1.8f) || g.Max.X > (island ? 1.2f : k.Width)) throw new InvalidDataException($"the column of \"{of}\" is in the way or too large; it goes from {Say(g.Min)} to {Say(g.Max)}"); }
            k.Measure(); return k;
        }

        Plugin Ours() => From ?? throw new InvalidDataException("only a plugin can bring pictures");

        static Mat Material(string n, params Mat[][] of) => Enum.TryParse(n, out Mat v) && !char.IsDigit(n[0]) && of.Any(l => Array.IndexOf(l, v) >= 0) ? v : throw new InvalidDataException($"there is no \"{n}\" here; possible are {string.Join(", ", of.SelectMany(l => l))}");

        Dictionary<Mat, Shade> ReadColors(Dictionary<string, object> d)
        {
            var r = new Dictionary<Mat, Shade>();
            foreach (var e in d)
            {
                Mat m = Material(e.Key, StationStudio.Skins.Plain, StationStudio.Skins.Patterns, new[] { Mat.Glass }, From == null ? StationStudio.Skins.Paints : Array.Empty<Mat>()); var s = new Shade(); string c = e.Value as string;
                if (c == null)
                {
                    var o = e.Value as Dictionary<string, object> ?? throw new InvalidDataException($"\"{e.Key}\" must be a color such as \"#336655\""); foreach (string k in o.Keys) if (k != "color" && k != "smoothness" && k != "metallic") throw new InvalidDataException($"\"{k}\" is not known in \"{e.Key}\"");
                    c = Word(o, "color"); if (o.ContainsKey("smoothness")) s.Smooth = Number(o, "smoothness", 0f, 1f); if (o.ContainsKey("metallic")) s.Metal = Number(o, "metallic", 0f, 1f);
                }
                bool glass = m == Mat.Glass; if (c.Length != (glass ? 9 : 7) || c[0] != '#' || !uint.TryParse(c.Substring(1), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out uint v)) throw new InvalidDataException(glass ? "\"Glass\" must be a color with its strength at the end, such as \"#57788247\"" : $"\"{e.Key}\" must be a color such as \"#336655\"");
                if (glass) { s.Alpha = (v & 255) / 255f; v >>= 8; if (s.Alpha < 0.1f || s.Alpha > 0.9f) throw new InvalidDataException("the strength of \"Glass\", its last two signs, must be from 1a to e5"); if (s.Smooth != null || s.Metal != null) throw new InvalidDataException("\"Glass\" has a color only"); }
                s.Rgb = new Vector3((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f); r[m] = s;
            }
            return r;
        }

        Dictionary<Mat, Skin> ReadSkins(Dictionary<string, object> d)
        {
            var r = new Dictionary<Mat, Skin>(); Mat roof = Materials != null ? Materials[(int)Mat.RoofMetal] : Mat.RoofMetal;
            foreach (var e in d)
            {
                Mat m = Material(e.Key, StationStudio.Skins.Patterns); var o = e.Value as Dictionary<string, object> ?? throw new InvalidDataException($"\"{e.Key}\" must be {{ ... }}");
                int g = GameMaterials.GroupOf(m); Skin s = ReadSkin(o, e.Key, true); s.Size = GameMaterials.PluginTile(g);
                if (o.ContainsKey("size")) { var z = List(o, "size"); if (z.Count != 2 || !z.All(v => v is double x && x >= 0.1 && x <= 50)) throw new InvalidDataException($"\"size\" of \"{e.Key}\" must be two numbers from 0.1 to 50, metres across and along"); s.Size = new Vector2((float)(double)z[0], (float)(double)z[1]); }
                r[m] = s; if (g != GameMaterials.GroupOf(Mat.RoofMetal) || m == roof) (Tiles ??= new Vector2?[GameMaterials.Groups.Length])[g] = s.Size;
            }
            return r;
        }

        Skin ReadSkin(Dictionary<string, object> o, string name, bool size)
        {
            foreach (string k in o.Keys) if (Array.IndexOf(new[] { "color", "normal", "mask", "smoothness", "metallic", "size" }, k) < 0 || k == "size" && !size) throw new InvalidDataException($"\"{k}\" is not known in \"{name}\"");
            var s = new Skin { Color = Ours().ShotOf(Word(o, "color")), Size = Vector2.One }; if (o.ContainsKey("normal")) s.Normal = Ours().ShotOf(Word(o, "normal")); if (o.ContainsKey("mask")) s.Mask = Ours().ShotOf(Word(o, "mask"));
            if (o.ContainsKey("smoothness")) s.Smooth = Number(o, "smoothness", 0f, 1f); if (o.ContainsKey("metallic")) s.Metal = Number(o, "metallic", 0f, 1f); return s;
        }

        string Known(string n) => n == "none" || Things != null && Things.ContainsKey(n) || ModernStation.KnowsThing(n) ? n : throw new InvalidDataException($"there is no \"{n}\" to put on a platform");
        static object Need(Dictionary<string, object> d, string k) => d.TryGetValue(k, out object v) && v != null ? v : throw new InvalidDataException($"\"{k}\" is missing");
        static string Word(Dictionary<string, object> d, string k) => Need(d, k) as string ?? throw new InvalidDataException($"\"{k}\" must be a text");
        static Dictionary<string, object> Part(Dictionary<string, object> d, string k) => Need(d, k) as Dictionary<string, object> ?? throw new InvalidDataException($"\"{k}\" must be {{ ... }}");
        static List<object> List(Dictionary<string, object> d, string k) => Need(d, k) as List<object> ?? throw new InvalidDataException($"\"{k}\" must be [ ... ]");
        static string[] Words(Dictionary<string, object> d, string k) => List(d, k).Select(o => o as string ?? throw new InvalidDataException($"\"{k}\" must be a list of texts")).ToArray();
        static float Number(Dictionary<string, object> d, string k, float least, float most) => Need(d, k) is double v && v >= least && v <= most ? (float)v : throw new InvalidDataException($"\"{k}\" must be a number from {least} to {most}");
    }
}
