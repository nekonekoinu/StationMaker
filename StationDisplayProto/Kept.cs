using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using StationStudio;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    public static partial class Library
    {
        /// <summary>
        /// The models of the stations from the last time the game ran. To make them again took a quarter of a second for each station, all of it while
        /// the game waited (0.57.0: 88 stations, 22 s). Beside the files of the models lies a note for each station: what it was made from, and what
        /// is needed of the model without reading it. A station whose note fits what it would be made from now gets the files that are there.
        /// They outlive an update of the mod, unless it changes a file that has a say in the models: up to 0.70.3 every update had all stations made again.
        /// </summary>
        private static class Kept
        {
            private const int Format = 2;

            private static string Folder => Path.Combine(StationDb.Root, "Kept");
            private static string Models => Path.Combine(StationDb.Root, "Geometry");
            private static string FileOf(string model) => Path.Combine(Models, FileName(model) + ".Geometry");

            private static readonly string s_Program = $"{Format} {ModelStamp.Sources} {GameVersion()}";
            private static readonly ConcurrentDictionary<Plugin, string> s_Plugins = new ConcurrentDictionary<Plugin, string>();
            /// <summary>Models that no city has asked for in this time go, and so do the oldest when there are more: which stations there are only the cities know.</summary>
            private const int Days = 60, MostStations = 400;

            private static string GameVersion() { try { return Game.Version.current.fullVersion; } catch (Exception) { return "?"; } }

            /// <summary>Everything that decides what the models are like.</summary>
            private static string KeyOf(StationShape shape)
            {
                Recipe look = Recipe.Get(shape.Template);
                return s_Program + "\n" + look.Id + (look.From == null ? "" : " " + s_Plugins.GetOrAdd(look.From, StateOf)) + "\n" + shape.ToText();
            }

            /// <summary>By what is in the files, as an update puts the same ones into a new folder; only of a very large plugin by their dates.</summary>
            private static string StateOf(Plugin p)
            {
                var t = new StringBuilder();
                string[] files = Directory.GetFiles(p.Folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToArray();
                bool read = files.Sum(f => new FileInfo(f).Length) < 32 << 20;
                using (var sum = System.Security.Cryptography.MD5.Create())
                    foreach (string f in files) t.Append(f.Substring(p.Folder.Length)).Append(' ').Append(new FileInfo(f).Length).Append(' ').Append(read ? Convert.ToBase64String(sum.ComputeHash(File.ReadAllBytes(f))) : File.GetLastWriteTimeUtc(f).Ticks.ToString()).Append('|');
                return t.ToString();
            }

            /// <summary>Off the main thread. Null: it has to be made.</summary>
            public static Built Find(StationShape shape)
            {
                if (!Settings.KeepModels || shape.Guest != null) return null;
                try
                {
                    s_Register.Wait();
                    string file = Path.Combine(Folder, shape.Name);
                    if (!File.Exists(file)) return No("without a note");
                    Built b;
                    using (var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(file)), Encoding.UTF8))
                    {
                        if (r.ReadString() != KeyOf(shape)) return No("made from something else then");
                        b = Read(r, shape.Spec.Look);
                        if (r.ReadInt32() != Format) return No("with a note that is not whole");       // written to the end
                    }
                    if (!Whole(b, new List<string>())) return No("with files that are missing or not whole");
                    if (b.Look != null && ArtOf(b.Look) == null) return No("with pictures that cannot be made now");       // and here is where they get made, not on the main thread
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
                    return b;
                }
                catch (Exception e) { Mod.Log.Warn($"{shape.Name}: its models of last time cannot be used and are made again ({e.GetType().Name}: {e.Message})"); return null; }
            }

            private static readonly ConcurrentDictionary<string, int> s_Why = new ConcurrentDictionary<string, int>();
            private static Built No(string why) { s_Why.AddOrUpdate(why, 1, (_, n) => n + 1); return null; }
            /// <summary>Why stations were not found since this was asked last, for the log. Up to 0.70.4 nobody could see that none ever was.</summary>
            public static string Why()
            {
                string t = string.Join(", ", s_Why.OrderBy(w => w.Key, StringComparer.Ordinal).Select(w => $"{w.Value} {w.Key}"));
                s_Why.Clear();
                return t == "" ? "" : $" ({t})";
            }

            private static bool Whole(Built b, List<string> files)
            {
                foreach ((string name, long size) in b.Files)
                {
                    string f = FileOf(name);
                    var info = new FileInfo(f);
                    if (!info.Exists || info.Length != size || size < 10) return false;
                    using (var r = new BinaryReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) { if (r.ReadUInt16() != 1) return false; int meshes = r.ReadInt32(); if (meshes < 1 || meshes > 64) return false; }
                    files.Add(f);
                }
                return new[] { b.Shop, b.Tower }.Concat(b.Rows ?? Array.Empty<Built>()).Concat(b.Passages ?? Array.Empty<Built>()).Concat(b.Posts?.Values ?? Enumerable.Empty<Built>()).All(o => o == null || Whole(o, files));
            }

            /// <summary>When the game starts, before the first model is made: what is of no use any more goes.</summary>
            public static void Clean()
            {
                // By their names alone: the same file has two paths, C:/ as Unity gives the folder and C:\ as DirectoryInfo does. Up to 0.70.4 they were compared,
                // so that every note was taken for one that nothing needs, and each start of the game made all stations again.
                HashSet<string> models = new HashSet<string>(StringComparer.OrdinalIgnoreCase), notes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int stations = 0;
                if (Directory.Exists(Folder))
                    foreach (FileInfo note in new DirectoryInfo(Folder).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc))
                    {
                        if (!Settings.KeepModels || stations >= MostStations || note.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-Days)) break;
                        try
                        {
                            using var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(note.FullName)), Encoding.UTF8);
                            if (!r.ReadString().StartsWith(s_Program + "\n", StringComparison.Ordinal)) continue;       // of another version of the mod or the game
                            Built b = Read(r, null);
                            var files = new List<string>();
                            if (r.ReadInt32() != Format || !Whole(b, files)) continue;
                            models.UnionWith(files.Select(Path.GetFileName));
                            notes.Add(note.Name);
                            stations++;
                        }
                        catch (Exception) { /* not whole: it goes */ }
                    }
                int gone = 0;
                foreach ((string folder, HashSet<string> used) in new[] { (Models, models), (Folder, notes) })
                {
                    if (!Directory.Exists(folder)) continue;
                    foreach (string f in Directory.GetFiles(folder))
                    {
                        string own = Path.GetFileName(f);
                        if (used.Contains(own.EndsWith(".cid", StringComparison.Ordinal) ? own.Substring(0, own.Length - 4) : own)) continue;
                        try { File.Delete(f); gone++; }
                        catch (Exception e) { Mod.Log.Warn($"An old model could not be removed: {f} ({e.Message})"); }
                    }
                }
                Mod.Log.Info($"The models of {stations} stations are there from earlier sessions" + (gone > 0 ? $"; {gone} files that nothing needs any more were removed" : ""));
            }

            /// <summary>Before a model is written: a shorter one written over a longer one would leave the longer one's end behind it.</summary>
            public static void Forget(string model)
            {
                foreach (string f in new[] { FileOf(model), FileOf(model) + ".cid" }) 
                {
                    if (!File.Exists(f)) continue;
                    try { File.Delete(f); }
                    catch (Exception e) { Mod.Log.Warn($"An old model could not be removed: {f} ({e.Message})"); }
                }
            }

            /// <summary>Off the main thread, when the models of a station are on disk.</summary>
            public static void Write(StationShape shape, Built b)
            {
                if (b.Kept || !Settings.KeepModels || shape.Guest != null) return;
                try
                {
                    Directory.CreateDirectory(Folder);
                    var data = new MemoryStream();
                    using (var w = new BinaryWriter(data, Encoding.UTF8, true)) { w.Write(KeyOf(shape)); Write(w, b); w.Write(Format); }
                    string file = Path.Combine(Folder, shape.Name), part = file + ".part";
                    File.WriteAllBytes(part, data.ToArray());
                    if (File.Exists(file)) File.Delete(file);
                    File.Move(part, file);
                }
                catch (Exception e) { Mod.Log.Warn(e, $"{shape.Name}: its models cannot be kept for the next time"); }
            }

            private static void Put(BinaryWriter w, V3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
            private static V3 Get(BinaryReader r) => new V3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            private static void Put(BinaryWriter w, V3[] all) { w.Write(all.Length); foreach (V3 v in all) Put(w, v); }
            private static V3[] Points(BinaryReader r) => Many(r, () => Get(r));
            private static T[] Many<T>(BinaryReader r, Func<T> one) { int n = r.ReadInt32(); if (n < 0 || n > 10000000) throw new InvalidDataException("a number of things"); var a = new T[n]; for (int i = 0; i < n; i++) a[i] = one(); return a; }

            private static void Write(BinaryWriter w, Built b)
            {
                w.Write(b.Look != null);
                w.Write(b.Around.HasValue);
                if (b.Around is Colossal.Mathematics.Bounds3 a) { Put(w, new V3(a.min.x, a.min.y, a.min.z)); Put(w, new V3(a.max.x, a.max.y, a.max.z)); }
                w.Write(b.Widths != null);
                if (b.Widths != null) { w.Write(b.Widths.Length); foreach (int i in b.Widths) w.Write(i); }
                w.Write(b.Lamps.Count);
                foreach (Lamp l in b.Lamps) { Put(w, l.P); w.Write(l.Power); w.Write(l.Room); }
                w.Write(b.Belts.Count);
                foreach (Belt e in b.Belts) { Put(w, e.Middle); Put(w, e.Side); w.Write(e.Back); }
                w.Write(b.Things.Count);
                foreach (Stand s in b.Things) { w.Write(s.Name); Put(w, s.P); Put(w, s.D); }
                foreach (GameModel m in b.Models)
                {
                    Put(w, m.Min); Put(w, m.Max); w.Write(m.Area); w.Write(m.Vertices); w.Write(m.Indices);
                    w.Write(m.Parts.Count);
                    foreach (GamePart p in m.Parts) { w.Write(p.Group); w.Write(p.Look ?? ""); w.Write(p.Points); w.Write(p.Corners); }
                }
                w.Write(b.Files.Count);
                foreach ((string name, _) in b.Files) { w.Write(name); w.Write(new FileInfo(FileOf(name)).Length); }
                var others = new[] { b.Shop, b.Tower }.Concat(b.Rows ?? Array.Empty<Built>()).ToArray();
                w.Write(b.Rows != null);
                w.Write(others.Length);
                foreach (Built o in others) { w.Write(o != null); if (o != null) Write(w, o); }
                w.Write(b.Posts != null);
                if (b.Posts != null) { w.Write(b.Posts.Count); foreach (KeyValuePair<string, Built> p in b.Posts) { w.Write(p.Key); Write(w, p.Value); } }
                w.Write(b.Passages != null);
                if (b.Passages != null) { w.Write(b.Passages.Length); foreach (Built p in b.Passages) Write(w, p); }
            }

            private static Built Read(BinaryReader r, Recipe look)
            {
                var b = new Built { Kept = true, Look = r.ReadBoolean() ? look : null };
                if (r.ReadBoolean()) { V3 a = Get(r), c = Get(r); b.Around = new Colossal.Mathematics.Bounds3(Working.F(a), Working.F(c)); }
                if (r.ReadBoolean()) b.Widths = Many(r, r.ReadInt32);
                b.Lamps = Many(r, () => new Lamp { P = Get(r), Power = r.ReadSingle(), Room = r.ReadBoolean() }).ToList();
                b.Belts = Many(r, () => new Belt { Middle = Points(r), Side = Points(r), Back = r.ReadBoolean() }).ToList();
                b.Things = Many(r, () => new Stand { Name = r.ReadString(), P = Get(r), D = Get(r) }).ToList();
                b.Models = new GameModel[Lods];
                for (int l = 0; l < Lods; l++)
                {
                    var m = b.Models[l] = new GameModel { Min = Get(r), Max = Get(r), Area = r.ReadSingle(), Vertices = r.ReadInt32(), Indices = r.ReadInt32() };
                    m.Parts.AddRange(Many(r, () => { var p = new GamePart { Group = r.ReadInt32(), Look = r.ReadString(), Points = r.ReadInt32(), Corners = r.ReadInt32() }; if (p.Look == "") p.Look = null; return p; }));
                }
                b.Files = Many(r, () => (r.ReadString(), r.ReadInt64())).ToList();
                bool rows = r.ReadBoolean();
                Built[] others = Many(r, () => r.ReadBoolean() ? Read(r, look) : null);
                b.Shop = others[0]; b.Tower = others[1];
                if (rows) b.Rows = others.Skip(2).ToArray();
                if (r.ReadBoolean()) b.Posts = Many(r, () => (Kind: r.ReadString(), Built: Read(r, look))).ToDictionary(p => p.Kind, p => p.Built);
                if (r.ReadBoolean()) b.Passages = Many(r, () => Read(r, look));
                return b;
            }
        }
    }
}
