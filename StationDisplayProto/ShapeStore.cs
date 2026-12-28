using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Colossal.PSI.Environment;
using StationStudio;

namespace StationDisplayProto
{
    /// <summary>
    /// Copies of the records of stations beside the saves, one small text file each, for all cities together. Each city carries its own records, see
    /// StationRecords; up to 0.60 there were only these files. They are read for cities that have none: last saved with such a version, or without this mod,
    /// when the game leaves the records out and keeps the names. A file is written once and never changed or taken away.
    /// </summary>
    public static class ShapeStore
    {
        public static string Folder => Path.Combine(EnvPath.kUserDataPath, "ModsData", "StationDisplayProto", "Stations");

        /// <summary>Those that a city needs which knows these things of the mod by name.</summary>
        public static List<StationBox.Entry> For(IEnumerable<string> things)
        {
            List<StationBox.Entry> found = OldRecords.For(things, Names(), Read, out List<string> lost);
            if (lost.Count > 0) Mod.Log.Warn($"This city knows {lost.Count} things of this mod of which there is no record; what stands there of them will be missing: {string.Join(", ", lost.Take(20))}");
            return found;
        }

        /// <summary>All of them, for when it is not known which.</summary>
        public static List<StationBox.Entry> All() => Names().Select(n => new StationBox.Entry(StationBox.Station, n, Read(n))).Where(e => e.Text != null).ToList();

        private static string[] Names()
        {
            try { return Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.txt").Select(Path.GetFileNameWithoutExtension).ToArray() : Array.Empty<string>(); }
            catch (Exception e) { Mod.Log.Error(e, "Could not look for the copies of the station records"); return Array.Empty<string>(); }
        }

        private static bool s_Failed;
        /// <summary>Another city comes: what kept the copies from being written may be over.</summary>
        public static void Again() => s_Failed = false;

        /// <summary>A copy of a record of a station that was made. Once it is there it stays as it is.</summary>
        public static void Keep(string name, string text)
        {
            if (s_Failed) return;
            try
            {
                string file = Path.Combine(Folder, name + ".txt");
                if (File.Exists(file) || StationShape.Parse(text).Name != name) return;
                Directory.CreateDirectory(Folder);
                File.WriteAllText(file + ".part", text, new UTF8Encoding(false));
                File.Move(file + ".part", file);
            }
            catch (Exception e) { s_Failed = true; Mod.Log.Warn(e, "Could not write a copy of a station record; the save has it all the same"); }
        }

        private static string Read(string name)
        {
            try
            {
                string text = File.ReadAllText(Path.Combine(Folder, name + ".txt"), Encoding.UTF8);
                if (StationShape.Parse(text).Name != name) throw new InvalidDataException("the contents do not belong to this name");
                return text;
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not read the station record " + name); return null; }
        }
    }
}
