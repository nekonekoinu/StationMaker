using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.PSI.Environment;
using Colossal.UI;
using StationStudio;

namespace StationDisplayProto
{
    /// <summary>
    /// Finds the looks other people made (see Plugin): in the mods of the active playset, in local mods, and in a folder for those who
    /// are making one, which is read again when something in it changes while the panel is open. They are read before the stations
    /// of earlier sessions are built, as those may use them.
    /// </summary>
    public static class Plugins
    {
        /// <summary>For plugins in the making, a folder for each.</summary>
        public static string Workshop => Path.Combine(EnvPath.kUserDataPath, "ModsData", "StationMaker", "Plugins");

        private static List<string> s_Mods;             // folders of the mods the player has
        private static Task<List<Plugin>> s_Reading;
        private static Task<string> s_Looking;
        private static string s_State;                  // of the workshop when it was read
        private static float s_Next;
        private static int s_Hosts;
        private static readonly Dictionary<string, string> s_Urls = new Dictionary<string, string>();       // by file

        /// <summary>Goes up when the list of looks has changed.</summary>
        public static int Stamp { get; private set; }
        /// <summary>So many mistakes were found; all of them are in the log.</summary>
        public static int Troubles { get; private set; }
        /// <summary>The first of them in words, one per line, for the panel.</summary>
        public static string Report { get; private set; } = "";

        public static void Start()
        {
            s_Mods = new List<string>();
            try { Directory.CreateDirectory(Workshop); } catch (Exception e) { Mod.Log.Warn(e, "There is no folder for plugins in the making"); }
            try { AddPlayset(); }
            catch (Exception e) { Mod.Log.Error(e, "Could not ask for the mods in the playset; plugins in them are not used"); }
            string local = Path.Combine(EnvPath.kUserDataPath, "Mods");
            try { if (Directory.Exists(local)) s_Mods.AddRange(Directory.GetDirectories(local).Where(d => Path.GetFileName(d)[0] != '.' && Path.GetFileName(d)[0] != '~')); }
            catch (Exception e) { Mod.Log.Warn(e, "Could not look into the folder for mods"); }
            s_Reading = Task.Run(Read);
        }

        private static void AddPlayset()
        {
            if (AssetDatabase<ParadoxMods>.instance?.dataSource is ParadoxModsDataSource mods) foreach (Colossal.PSI.Common.Mod m in mods.GetActiveMods()) if (!string.IsNullOrEmpty(m.path)) s_Mods.Add(m.path);
        }

        /// <summary>For the builders of stations, off the main thread.</summary>
        public static void Wait()
        {
            try { if (s_Reading?.Wait(60000) == false) Mod.Log.Error("The plugins take too long to read; the stations are made without them"); }
            catch (Exception) { /* Watch tells */ }
        }

        private static List<Plugin> Read()
        {
            var folders = s_Mods.Select(m => Path.Combine(m, Plugin.FolderName)).Where(f => File.Exists(Path.Combine(f, Plugin.Manifest))).ToList();
            int published = folders.Count;
            var report = new List<string>();
            s_State = "";
            try { s_State = State(); }
            catch (Exception e) { Say("ModsData/StationMaker/Plugins", Plugin.Said(e), Workshop + ": " + e.Message); }
            if (Directory.Exists(Workshop))
                foreach (string d in Directory.GetDirectories(Workshop).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    string f = File.Exists(Path.Combine(d, Plugin.Manifest)) ? d : Path.Combine(d, Plugin.FolderName);
                    if (File.Exists(Path.Combine(f, Plugin.Manifest))) folders.Add(f);
                    else if (Any(d)) Say(Path.GetFileName(d), $"there is no {Plugin.Manifest}", d);
                }
            var all = new List<Plugin>();
            string own = Path.Combine(Mod.Folder, "looks");
            try
            {
                Plugin p = Plugin.Read(own, true, true);
                foreach (string t in p.Troubles) Mod.Log.Error($"{own}: {t}");
                all.Add(p);
                Mod.Log.Info($"Looks that come with the mod: {string.Join(", ", p.Looks.Select(l => l.Id))}");
            }
            catch (Exception e) { Mod.Log.Error(e, $"The looks that come with the mod cannot be read from {own}"); }
            for (int i = 0; i < folders.Count; i++)
            {
                string f = folders[i];
                try
                {
                    Plugin p = Plugin.Read(f, i >= published);
                    foreach (string t in p.Troubles) Say(p.Id, t, f);
                    if (i >= published) foreach (string t in p.Notes) Mod.Log.Info($"Plugin {p.Id}: {t}");
                    int twice = all.FindIndex(o => o.Id == p.Id);
                    if (twice >= 0) { Mod.Log.Warn($"Plugin {p.Id} is there twice: {f} is used, not {all[twice].Folder}"); all.RemoveAt(twice); }
                    all.Add(p);
                    Mod.Log.Info($"Plugin {p.Id} version {p.Version}, \"{p.TitleEn}\" by {p.Author}: {string.Join(", ", p.Looks.Select(l => l.Id))} ({f})");
                }
                catch (Exception e) { Say(Path.GetFileName(Path.GetFileName(f) == Plugin.FolderName ? Path.GetDirectoryName(f) : f), Plugin.Said(e), f + ": " + e.Message); }
            }
            Troubles = report.Count;
            Report = string.Join("\n", report.Take(8));
            Recipe.Take(all);
            return all;

            bool Any(string d) { try { return Directory.EnumerateFileSystemEntries(d).Any(); } catch (Exception) { return true; } }
            void Say(string who, string what, string where)
            {
                Mod.Log.Warn($"Plugin {who}, {where}: {what}");
                string line = (who + ": " + what).Replace('\n', ' ').Replace('\t', ' ');
                report.Add(line.Length > 300 ? line.Substring(0, 300) + "..." : line);
            }
        }

        /// <summary>Changes whenever a file in the workshop does.</summary>
        private static string State()
        {
            if (!Directory.Exists(Workshop)) return "";
            long sum = 0;
            int n = 0;
            foreach (string f in Directory.GetFiles(Workshop, "*", SearchOption.AllDirectories)) { n++; sum = unchecked(sum * 31 + File.GetLastWriteTimeUtc(f).Ticks + f.Length); }
            return n + " " + sum;
        }

        /// <summary>Every frame, on the main thread. open: the panel is there.</summary>
        public static void Watch(bool open)
        {
            if (s_Reading != null)
            {
                if (!s_Reading.IsCompleted) return;
                Task<List<Plugin>> done = s_Reading;
                s_Reading = null;
                if (done.IsFaulted) { Mod.Log.Error(done.Exception, "Could not read the plugins"); Troubles = 1; Report = "plugins: " + Plugin.Said(done.Exception.GetBaseException()); return; }
                foreach (Plugin p in done.Result)
                {
                    var files = new HashSet<string>();
                    foreach (Recipe l in p.Looks) { if (l.Picture != null) files.Add(l.Picture); files.UnionWith(l.Pictures.Values); files.UnionWith(l.Building.Pictures.Values); }
                    if (files.Count == 0) continue;
                    // a name of its own each time: the panel keeps pictures it has seen
                    string host = "station-maker-" + ++s_Hosts;
                    UIManager.defaultUISystem.AddHostLocation(host, p.Folder, false);
                    foreach (string f in files) s_Urls[f] = "coui://" + host + "/" + string.Join("/", f.Substring(p.Folder.Length).Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
                }
                Stamp++;
                Settings.Touch();
                return;
            }
            if (s_Looking != null)
            {
                if (!s_Looking.IsCompleted) return;
                string now = s_Looking.IsFaulted ? s_State : s_Looking.Result;
                s_Looking = null;
                if (now == s_State) return;
                Mod.Log.Info("Something changed in the folder for plugins; reading them again");
                s_Reading = Task.Run(Read);
                return;
            }
            if (!open || UnityEngine.Time.unscaledTime < s_Next) return;
            s_Next = UnityEngine.Time.unscaledTime + 2f;
            s_Looking = Task.Run(State);
        }

        /// <summary>The picture of a look for the panel; "" = it has none.</summary>
        public static string UrlOf(Recipe look) => look.From == null ? "coui://ui-mods/station-display-ui/look-" + look.Id + ".png" : UrlOf(look.Picture);
        private static string UrlOf(string file) => file != null && s_Urls.TryGetValue(file, out string url) ? url : "";

        /// <summary>The building with this look from the air, for the panel: one picture for each form it can have, in their order, apart by blanks.</summary>
        public static string ViewsOf(Recipe look) => string.Join(" ", Building.Kinds.Where(f => look.Building.Can(f)).Select(f => ViewOf(look, f)));

        private static string ViewOf(Recipe look, Form form)
        {
            if (look.Pictures.TryGetValue(form, out string file)) return UrlOf(file);
            if (look.Building.Station != null && look.Building.Pictures.Count == 0 && look.Picture == null) return Guests.PictureOf(look.Building.Station);
            if (look.House?.Asset != null && look.Building.Pictures.Count == 0 && look.Picture == null) return Guests.PictureOf(look.House.Asset);
            if (look.Building.From != null) return UrlOf(look.Building.Pictures.TryGetValue(form, out file) || look.Building.Pictures.TryGetValue(Form.None, out file) ? file : look.Picture);
            // without a picture of its own from the air, a plugin's look has the one of the list: another look's would show other colours
            return look.Picture != null ? UrlOf(look.Picture) : "coui://ui-mods/station-display-ui/air-" + look.Building.Id + "-" + Building.Word(form) + "-" + look.Family + ".png";
        }
    }
}
