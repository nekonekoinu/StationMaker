using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.PSI.Common;
using UnityEngine;

namespace StationDisplayProto
{
    /// <summary>
    /// The asset database for generated models. The game streams meshes and pictures from files, so they are
    /// written to a folder under %TEMP% that lives as long as the game runs.
    /// </summary>
    public readonly struct StationDb : IAssetDatabaseDescriptor<StationDb>, IEquatable<StationDb>
    {
        private static string s_Base, s_Root;
        public static string Root => s_Root;

        public string name => "StationDisplayProto";
        public bool canWriteSettings => false;
        public DlcId dlcId => DlcId.Virtual;
        public IAssetFactory assetFactory => DefaultAssetFactory.instance;
        public IDataSourceProvider dataSourceProvider => new FileSystemDataSource(name, s_Root, assetFactory, 0L);

        public bool Equals(StationDb other) => true;
        public override bool Equals(object obj) => obj is StationDb;
        public override int GetHashCode() => GetType().GetHashCode();

        public static Task Register()
        {
            s_Base = Path.Combine(Application.temporaryCachePath, "StationDisplayProto");
            s_Root = Path.Combine(s_Base, "session_" + Process.GetCurrentProcess().Id);
            string last = LastSession();
            RemoveOldSessions(last);
            Directory.CreateDirectory(s_Root);
            AssetDatabase<StationDb> db = AssetDatabase<StationDb>.instance;
            return AssetDatabase.global.RegisterDatabase(db).ContinueWith(t =>
            {
                if (t.IsFaulted) throw t.Exception;
                (db.dataSource as FileSystemDataSource)?.SetAutoReloadMode(AssetDatabase.AutoReloadMode.None);
                if (last != null) Adopt(last);        // not before: the database would list the files under numbers of its own
                Mod.Log.Info("Model files go to " + s_Root);
            });
        }

        /// <summary>The folder of the last game in which the models of stations were kept, or null.</summary>
        private static string LastSession()
        {
            if (!Directory.Exists(s_Base)) return null;
            string last = null;
            foreach (string dir in Directory.GetDirectories(s_Base, "session_*", SearchOption.TopDirectoryOnly))
                if (Settings.KeepModels && dir != s_Root && Directory.Exists(Path.Combine(dir, "Kept")) && (last == null || Directory.GetLastWriteTimeUtc(dir) > Directory.GetLastWriteTimeUtc(last))) last = dir;
            return last;
        }

        /// <summary>Its models become ours. When only some of it works, Library.Kept finds the rest missing and has it made again.</summary>
        private static void Adopt(string last)
        {
            try
            {
                foreach (string part in new[] { "Geometry", "Kept" }) if (Directory.Exists(Path.Combine(last, part))) Directory.Move(Path.Combine(last, part), Path.Combine(s_Root, part));
                Directory.Delete(last, true);
            }
            catch (Exception e) { Mod.Log.Info($"Not everything of the last session could be taken over from {last} ({e.Message})"); }
        }

        /// <summary>Only folders this mod made: direct children of its own folder named session_*.</summary>
        private static void RemoveOldSessions(string but)
        {
            if (!Directory.Exists(s_Base)) return;
            foreach (string dir in Directory.GetDirectories(s_Base, "session_*", SearchOption.TopDirectoryOnly))
            {
                if (dir == but) continue;
                try { Directory.Delete(dir, true); }
                catch (Exception e) { Mod.Log.Info($"Left an old folder in place: {dir} ({e.Message})"); }
            }
        }
    }
}
