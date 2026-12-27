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
    /// The records of stations that versions up to 0.60 kept beside the saves, one small text file each, for all cities together. Now each city carries its
    /// own, see StationRecords. The files are only read, for cities that were last saved with such a version; nothing is written here or taken away.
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

        private static string[] Names() => Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.txt").Select(Path.GetFileNameWithoutExtension).ToArray() : Array.Empty<string>();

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
