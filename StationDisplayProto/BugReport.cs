using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Colossal.IO.AssetDatabase;
using Colossal.PSI.Environment;
using Game.Modding;
using Game.SceneFlow;
using Game.UI;
using Game.UI.Localization;
using StationStudio;
using Unity.Entities;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// "Report a problem" in the menu: a zip of the logs and the records of the stations is made on the player's computer and shown in the Explorer, and
    /// the form on GitHub opens in the browser. The mod sends nothing; the player looks at the zip and attaches it.
    /// </summary>
    public static class BugReport
    {
        public const string IssuesUrl = "https://github.com/nekonekoinu/StationMaker/issues";

        private const int Tail = 4 * 1024 * 1024;       // of the logs of the game, which can be long
        private const int Keep = 10;                    // older zips are removed
        private const string Prefix = "StationMaker-report-";

        private static string Folder => Path.Combine(Journal.DataFolder, "Reports");

        public static void Make()
        {
            string zip;
            try { zip = MakeZip(); }
            catch (Exception e)
            {
                Mod.Log.Warn(e, "The zip for a problem report could not be made");
                OpenForm();
                Say(Mod.Japanese
                    ? $"報告用の zip を作れませんでした（{e.Message}）。\n\nブラウザーで GitHub の報告ページを開きました。代わりに Logs フォルダーの StationMaker.log を添付してください（AppData/LocalLow/Colossal Order/Cities Skylines II の中）。"
                    : En($"Could not make the zip for the report ({e.Message}).\n\nThe GitHub report page is now open in your browser. Please attach Logs/StationMaker.log instead (in AppData/LocalLow/Colossal Order/Cities Skylines II)."));
                return;
            }
            string shown = "ModsData/StationMaker/Reports/" + Path.GetFileName(zip);
            Mod.Log.Info("Problem report made: " + shown);
            Show(zip);
            OpenForm();
            Say(Mod.Japanese
                ? $"報告用の zip を保存し、エクスプローラーで表示しました。\n{shown}\n\nブラウザーで GitHub の報告ページを開きました。何が起きたかを書き、この zip を添付してください。書き込みには GitHub のアカウント（無料）が必要です。\n\n自動では何も送っていません。"
                : En($"The zip for the report was saved and shown in File Explorer:\n{shown}\n\nThe GitHub report page is now open in your browser. Describe what happened and attach this zip. You need a free GitHub account to post.\n\nNothing has been sent automatically."));
        }

        /// <summary>"Suggest an idea" in the menu: only the form on GitHub, nothing is collected.</summary>
        public static void Suggest()
        {
            OpenForm("feature_request.yml");
            Say(Mod.Japanese
                ? "ブラウザーで GitHub の要望のページを開きました。アイディアや要望、質問をお寄せください。投稿には GitHub の無料アカウントが必要です。\n\nMOD のページのコメントでも受け付けています。"
                : En("The GitHub page for ideas is now open in your browser. Ideas, requests, and questions are welcome. You need a free GitHub account to post there.\n\nYou can also leave a comment on the mod's page."));
        }

        private static void OpenForm(string form = "bug_report.yml")
        {
            string url = $"{IssuesUrl}/new?template={form}&mod-version={Uri.EscapeDataString(Mod.Version)}";
            if (form == "bug_report.yml") url += "&game-version=" + Uri.EscapeDataString(GameVersion());
            try { UnityEngine.Application.OpenURL(url); }
            catch (Exception e) { Mod.Log.Warn(e, "The browser could not be opened: " + url); }
        }

        private static string MakeZip()
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, Prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
            var notes = new List<string>();
            var clean = new Cleaner();
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                for (int age = 0; age < Journal.Sessions; age++) AddFile(zip, clean, Journal.Of(age), age == 0 ? "mod-this-session.log" : $"mod-{age}-before.log", 4 * Tail, notes);
                AddFile(zip, clean, Path.Combine(EnvPath.kUserDataPath, "Logs", "Modding.log"), "game-Modding.log", Tail, notes);
                AddFile(zip, clean, Path.Combine(EnvPath.kUserDataPath, "Player.log"), "game-Player.log", Tail, notes);
                AddFile(zip, clean, Path.Combine(EnvPath.kUserDataPath, "Player-prev.log"), "game-Player-prev.log", Tail, notes);
                AddFile(zip, clean, Settings.File, "settings.txt", Tail, notes);
                int stations = 0;
                if (World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<StationRecords>() is StationRecords records)
                    foreach (StationBox.Entry s in records.All()) { stations++; Add(zip, "stations/" + (s.Name == "" ? s.Kind + " " + stations : s.Name) + ".txt", clean.Clean(s.Text ?? "")); }
                notes.Add($"stations: {stations} records (tracks and choices of each station of the cities that were open since the game started)");
                Add(zip, "report.txt", clean.Clean(Summary(notes)));
            }
            try { foreach (FileInfo old in new DirectoryInfo(Folder).GetFiles(Prefix + "*.zip").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Keep)) old.Delete(); }
            catch (Exception e) { Mod.Log.Warn(e, "Old problem reports could not be removed"); }
            return path;
        }

        private static string Summary(List<string> notes)
        {
            var t = new StringBuilder();
            t.AppendLine("Station Maker: problem report");
            t.AppendLine($"Made: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (local time)");
            t.AppendLine("Mod: " + Mod.Version);
            t.AppendLine("Game: " + GameVersion());
            Try(t, () => $"System: {UnityEngine.SystemInfo.operatingSystem}; {UnityEngine.SystemInfo.processorType}; {UnityEngine.SystemInfo.systemMemorySize} MB; {UnityEngine.SystemInfo.graphicsDeviceName}");
            Try(t, () => "Language: " + GameManager.instance.localizationManager.activeLocaleId);
            t.AppendLine().AppendLine("Mistakes in plugins: " + Plugins.Troubles);
            t.AppendLine().AppendLine("Mods with a program:");
            Try(t, Mods);
            t.AppendLine().AppendLine("Mods that change the parts of the game stations are made with (\"touches\": probably with less effect):");
            Try(t, Compatibility.Report);
            t.AppendLine().AppendLine("Files:");
            foreach (string note in notes) t.AppendLine("  " + note);
            t.AppendLine().AppendLine("The name of the Windows user, Steam IDs, e-mail addresses and the name of the computer were replaced in every file.");
            return t.ToString();
        }

        private static string Mods()
        {
            var lines = new List<string>();
            foreach (ModManager.ModInfo info in GameManager.instance.modManager)
            {
                try
                {
                    ExecutableAsset a = info.asset;
                    if (!a.isMod) continue;      // a library that came with one
                    string id = "";
                    try { id = a.GetMeta().platformID ?? ""; } catch (Exception) { /* the name will do */ }
                    lines.Add($"  {a.name} {a.version} ({(a.isLocal ? "local" : "Paradox Mods")}{(id == "" ? "" : " " + id)}) {info.state}");
                }
                catch (Exception e) { lines.Add("  (" + e.GetType().Name + ")"); }
            }
            return string.Join("\n", lines);
        }

        private static void Try(StringBuilder t, Func<string> line)
        {
            try { t.AppendLine(line()); }
            catch (Exception e) { t.AppendLine($"  ({e.GetType().Name}: {e.Message})"); }
        }

        private static string GameVersion()
        {
            try { return Game.Version.current.shortVersion; }
            catch (Exception) { return UnityEngine.Application.version; }
        }

        private static void AddFile(ZipArchive zip, Cleaner clean, string path, string name, long limit, List<string> notes)
        {
            if (!File.Exists(path)) { notes.Add(name + ": there is none"); return; }
            string text, note;
            try
            {
                text = clean.Clean(Read(path, limit, out bool cut));
                var info = new FileInfo(path);
                note = $"{name}: written {info.LastWriteTime:yyyy-MM-dd HH:mm:ss}, {info.Length / 1024} KB{(cut ? ", only its end" : "")}";
            }
            catch (Exception e) { notes.Add($"{name}: could not be read ({e.GetType().Name})"); return; }      // the others are worth having
            Add(zip, name, text);
            notes.Add(note);
        }

        /// <summary>A file that may still be written to; with a limit, its end from the start of a line.</summary>
        private static string Read(string path, long limit, out bool cut)
        {
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                cut = s.Length > limit;
                if (cut) s.Seek(-limit, SeekOrigin.End);
                using (var r = new StreamReader(s, Encoding.UTF8, true)) { if (cut) r.ReadLine(); return r.ReadToEnd(); }
            }
        }

        private static void Add(ZipArchive zip, string name, string text)
        {
            using (var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false))) w.Write(text);
        }

        private static void Show(string path)
        {
            try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path.Replace('/', '\\') + "\""); }
            catch (Exception e) { Mod.Log.Warn(e, "The File Explorer could not be opened"); }
        }

        internal static void Say(string text)
        {
            try { GameManager.instance.userInterface.appBindings.ShowMessageDialog(new MessageDialog(LocalizedString.Value("Station Maker"), LocalizedString.Value(text), LocalizedString.Id("Common.OK")), _ => { }); }
            catch (Exception e) { Mod.Log.Warn(e, "The message could not be shown"); }
        }

        /// <summary>Takes who the player is out of a text.</summary>
        private sealed class Cleaner
        {
            private readonly List<(Regex, string)> m_Rules = new List<(Regex, string)>();

            public Cleaner()
            {
                // the folder of the user need not have the name of the user
                m_Rules.Add((new Regex(@"([\\/]Users[\\/]{1,2})(?:[^\\/""'\r\n<>|:*?]|'(?=\w))+", RegexOptions.IgnoreCase), "$1<user>"));
                string user = Environment.UserName, computer = Environment.MachineName;
                if (!string.IsNullOrEmpty(user)) foreach (string form in new[] { user, Uri.EscapeDataString(user) }.Distinct())
                {
                    m_Rules.Add((new Regex(@"(?<=[\\/])" + Regex.Escape(form) + @"(?=[\\/""']|\s|$)", RegexOptions.IgnoreCase | RegexOptions.Multiline), "<user>"));
                    if (form.Length >= 5) m_Rules.Add((new Regex(@"(?<!\w)" + Regex.Escape(form) + @"(?!\w)", RegexOptions.IgnoreCase), "<user>"));       // a short one may be an ordinary word
                }
                if (!string.IsNullOrEmpty(computer) && computer.Length >= 3) m_Rules.Add((new Regex(@"(?<!\w)" + Regex.Escape(computer) + @"(?!\w)", RegexOptions.IgnoreCase), "<computer>"));
                m_Rules.Add((new Regex(@"7656119\d{10}"), "<steam-id>"));
                m_Rules.Add((new Regex(@"(?<![A-Za-z0-9._%+-])[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}"), "<e-mail>"));
            }

            public string Clean(string text)
            {
                foreach ((Regex what, string by) in m_Rules) text = what.Replace(text, by);
                return text;
            }
        }
    }
}
