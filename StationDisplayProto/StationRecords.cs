using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Colossal.AssetPipeline.Native;
using Colossal.IO.AssetDatabase;
using Colossal.Serialization.Entities;
using Game;
using Game.Prefabs;
using Game.Serialization;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// The records of the stations of a city, inside its save (since 0.61). A save knows a thing only by its name, so the stations have to be there before
    /// the game reads it: this runs first when a city is loaded, looks into the file for the records and has the stations made. When a city is saved, it
    /// gets the records of the stations that stand there and of no others. A record that is of no use in this session, because the building of another mod
    /// is missing, say, is handed on as it was.
    /// </summary>
    public class StationRecords : GameSystemBase, IDefaultSerializable
    {
        private DisplaySystem m_Stations;
        private LoadGameSystem m_Loading;
        private EntityQuery m_Things, m_Changing;
        private readonly Dictionary<string, string> m_Texts = new Dictionary<string, string>();      // of all stations there are in this session, of whatever city
        private readonly List<StationBox.Entry> m_Aside = new List<StationBox.Entry>();              // of this city, without a station in this session
        private readonly List<StationBox.Entry> m_Late = new List<StationBox.Entry>();               // of this city, not found before the game read it
        private List<StationBox.Entry> m_Next;                                                       // for the save that is being written

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Stations = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Loading = World.GetOrCreateSystemManaged<LoadGameSystem>();
            // all that can be made of a thing of this mod, and more; what there are most of is left out
            m_Things = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<PrefabRef>() },
                None = new[] { ComponentType.ReadOnly<Game.Net.Lane>(), ComponentType.ReadOnly<Game.Citizens.Citizen>(), ComponentType.ReadOnly<Game.Citizens.Household>(), ComponentType.ReadOnly<Game.Creatures.Creature>(), ComponentType.ReadOnly<Game.Vehicles.Vehicle>() },
            });
            m_Changing = GetEntityQuery(ComponentType.ReadOnly<Game.Objects.UnderConstruction>());
        }

        /// <summary>A station that was just made.</summary>
        public void Made(StationShape shape) => m_Texts[shape.Name] = shape.ToText();

        /// <summary>For a problem report: the stations of this session, and what this city has without a station.</summary>
        public List<StationBox.Entry> All() => m_Texts.Select(t => new StationBox.Entry(StationBox.Station, t.Key, t.Value)).Concat(m_Aside).ToList();

        // ------------------------------------------------------------ loading

        /// <summary>First of all when a city is loaded: the game knows the file by now but has not begun to read it.</summary>
        protected override void OnUpdate()
        {
            m_Aside.Clear();
            m_Late.Clear();
            m_Next = null;
            AsyncReadDescriptor file = m_Loading.dataDescriptor;
            if (file == AsyncReadDescriptor.Invalid) return;        // a new city without a map, or back to the menu
            var clock = Stopwatch.StartNew();
            List<StationBox.Entry> found;
            List<string> names = null;
            try { found = Look(file, out names); }
            catch (Exception e)
            {
                // the game's files may be built in another way one day: then Deserialize gets the records, too late for this time
                found = ShapeStore.All();
                Mod.Log.Error(e, $"Could not look into the city before the game reads it; {found.Count} records of older versions are used instead");
            }
            try { m_Stations.Kinds.Bring(names ?? TrackKinds.All()); }       // tracks laid as one need no record: the name says it all
            catch (Exception e) { Mod.Log.Error(e, "Could not make the tracks of this city"); }
            try { Take(found, clock); }
            catch (Exception e) { Mod.Log.Error(e, "Could not make the stations of this city"); foreach (StationBox.Entry s in found) if (!m_Texts.ContainsKey(s.Name) && !IsAside(s)) m_Aside.Add(s); }
        }

        /// <summary>"names": all things of this mod that the city knows; null when they could not be read.</summary>
        private static List<StationBox.Entry> Look(AsyncReadDescriptor file, out List<string> names)
        {
            names = null;
            using var city = new SavedCity(new FileStream(file.path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), file.offset, file.size, Unpack);
            try
            {
                byte[] prefabs = city.Of(typeof(PrefabSystem).FullName);
                names = prefabs == null ? new List<string>() : SavedCity.Names(prefabs, "StationDisplay ").Distinct().ToList();
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not read which things of this mod the city has"); }
            byte[] box = city.Of(typeof(StationRecords).FullName);
            if (box != null)
            {
                try { return StationBox.Unpack(box); }
                catch (InvalidDataException e)
                {
                    Mod.Log.Error(e, "The records of stations in this city are damaged; those of older versions are used where there are any");
                    var rest = new List<StationBox.Entry> { new StationBox.Entry(StationBox.Unread, "", Convert.ToBase64String(box)) };
                    rest.AddRange(ShapeStore.All());
                    return rest;
                }
            }
            List<StationBox.Entry> old = names == null ? ShapeStore.All() : ShapeStore.For(names);
            if (old.Count > 0) Mod.Log.Info($"This city was last saved with a version that kept the stations beside the saves: {old.Count} records are read from there. From the next time it is saved it has its own");
            return old;
        }

        private static byte[] Unpack(int format, byte[] packed, int size)
        {
            var data = new byte[size];
            GCHandle from = GCHandle.Alloc(packed, GCHandleType.Pinned), to = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                long n = NativeCompression.DecompressData(from.AddrOfPinnedObject(), packed.Length, to.AddrOfPinnedObject(), size, format == 1 ? CompressionFormat.LZ4 : CompressionFormat.ZSTD);
                if (n != size) throw new InvalidDataException($"{n} bytes instead of {size} in a box");
            }
            finally { from.Free(); to.Free(); }
            return data;
        }

        private void Take(List<StationBox.Entry> found, Stopwatch clock)
        {
            var shapes = new List<StationShape>();
            var texts = new Dictionary<string, StationBox.Entry>();
            int known = 0;
            foreach (StationBox.Entry e in found)
            {
                if (e.Kind != StationBox.Station) { m_Aside.Add(e); continue; }
                if (m_Texts.ContainsKey(e.Name)) { known++; continue; }
                if (texts.ContainsKey(e.Name)) continue;
                try { shapes.Add(StationShape.Read(e.Name, e.Text)); texts.Add(e.Name, e); }
                catch (Exception x) { Mod.Log.Error(x, "Could not read the record of " + e.Name); m_Aside.Add(e); }
            }
            if (found.Count == 0) return;
            foreach (string name in m_Stations.Bring(shapes)) { m_Texts[name] = texts[name].Text; texts.Remove(name); }
            m_Aside.AddRange(texts.Values);
            Mod.Log.Info($"This city brings {found.Count} records of stations: {shapes.Count - texts.Count} are made now, {known} were there, {m_Aside.Count} cannot be used and are kept for its next save; {clock.ElapsedMilliseconds} ms");
        }

        private bool IsAside(StationBox.Entry e) => m_Aside.Exists(a => a.Kind == e.Kind && a.Name == e.Name && a.Text == e.Text);

        /// <summary>The records again, from the game this time. Usually they are all known by now.</summary>
        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            byte[] Bytes(int count)
            {
                using var part = new NativeArray<byte>(count, Allocator.Temp);
                reader.Read(part);
                return part.ToArray();
            }
            byte[] head = Bytes(StationBox.Head);
            int rest = StationBox.LengthOf(head);
            if (rest < 0) { Mod.Log.Error("The records of stations in this city have no head"); return; }
            byte[] box = head.Concat(Bytes(rest)).ToArray();
            try
            {
                foreach (StationBox.Entry e in StationBox.Unpack(box))
                {
                    if (e.Kind == StationBox.Station ? m_Texts.ContainsKey(e.Name) || m_Aside.Exists(a => a.Name == e.Name) : IsAside(e)) continue;
                    m_Aside.Add(e);     // stays there: what is in the city now is not this station but the place of something unknown
                    if (e.Kind == StationBox.Station) m_Late.Add(e);
                }
            }
            catch (InvalidDataException) { var e = new StationBox.Entry(StationBox.Unread, "", Convert.ToBase64String(box)); if (!IsAside(e)) m_Aside.Add(e); }
        }

        /// <summary>The city has none.</summary>
        public void SetDefaults(Context context) { }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            LookForTracks();
            if (m_Late.Count == 0) return;
            List<StationBox.Entry> late = m_Late.ToList();
            m_Late.Clear();
            Mod.Log.Error($"{late.Count} stations of this city were found only after the game had read it, and are missing in it; when it is loaded once more they are there");
            try
            {
                foreach (string name in m_Stations.Bring(late.Select(e => StationShape.Read(e.Name, e.Text)).ToList())) m_Texts[name] = late.First(e => e.Name == name).Text;
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not make them"); }
            BugReport.Say(Mod.Japanese
                ? "この都市の駅を、都市より先に用意できませんでした。今は駅が表示されていません。\n\n保存せずに、同じ都市をもう一度読み込んでください。駅が元どおりに表示されます。"
                : En("The stations of this city could not be prepared before the city was loaded, so they are not shown now.\n\nPlease load the same city again without saving. The stations will be shown as before."));
        }

        /// <summary>Tracks of this mod the game did not find when it read the city. It keeps their names, so nothing is lost as long as the city is loaded once more.</summary>
        private void LookForTracks()
        {
            try { m_Stations.Kinds.LookOver(); }
            catch (Exception e) { Mod.Log.Error(e, "Could not look over the tracks of this city"); }
            List<string> missing;
            try { missing = m_Stations.Kinds.Missing(); }
            catch (Exception e) { Mod.Log.Error(e, "Could not look for tracks that are missing"); return; }
            if (missing.Count == 0) return;
            Mod.Log.Error($"The game did not find these tracks when it read the city: {string.Join(", ", missing)}");
            bool can = missing.TrueForAll(n => TrackKind.Read(n) is TrackKind k && !m_Stations.Kinds.Failed(k));
            try { m_Stations.Kinds.Bring(missing); }
            catch (Exception e) { Mod.Log.Error(e, "Could not make them"); can = false; }
            BugReport.Say(can
                ? Mod.Japanese
                    ? "この都市の線路の一部を、都市より先に用意できませんでした。今はその線路が表示されていません。\n\n保存せずに、同じ都市をもう一度読み込んでください。線路が元どおりに表示されます。"
                    : En("Some tracks of this city could not be prepared before the city was loaded, so they are not shown now.\n\nPlease load the same city again without saving. The tracks will be shown as before.")
                : Mod.Japanese
                    ? "この都市の線路の一部を用意できませんでした。今はその線路が表示されていません。\n\nこの都市を保存せずに、Station Maker が最新の版か確認してください。最新の版でも直らないときは、メニューの「不具合を報告」からお知らせください。"
                    : En("Some tracks of this city could not be prepared, so they are not shown now.\n\nPlease do not save this city, and check that Station Maker is up to date. If it is and the problem remains, please use \"Report a problem\" in the menu."));
        }

        // ------------------------------------------------------------ saving

        /// <summary>Before the game writes a city: which stations does it need?</summary>
        public void Collect()
        {
            m_Next = null;
            var clock = Stopwatch.StartNew();
            var stations = new Dictionary<int, string>();
            var posts = new Dictionary<int, List<string>>();
            int top = 0;
            void Is(Entity e, string name) { stations[e.Index] = name; top = Math.Max(top, e.Index); }
            foreach ((string name, Entity station, List<Entity> parts, List<Entity> columns) in m_Stations.Registered())
            {
                Is(station, name);
                foreach (Entity e in parts) Is(e, name);
                foreach (Entity e in columns) { if (!posts.TryGetValue(e.Index, out List<string> of)) posts[e.Index] = of = new List<string>(); of.Add(name); top = Math.Max(top, e.Index); }
            }
            int looked = 0;
            var needed = new HashSet<string>();
            if (stations.Count > 0)
            {
                var ours = new bool[top + 1];
                foreach (int i in stations.Keys.Concat(posts.Keys)) ours[i] = true;
                var used = new HashSet<int>();
                m_Things.CompleteDependency();
                ComponentTypeHandle<PrefabRef> type = EntityManager.GetComponentTypeHandle<PrefabRef>(true);
                using (NativeArray<ArchetypeChunk> chunks = m_Things.ToArchetypeChunkArray(Allocator.Temp))
                    foreach (ArchetypeChunk chunk in chunks)
                    {
                        NativeArray<PrefabRef> all = chunk.GetNativeArray(ref type);
                        looked += all.Length;
                        for (int i = 0; i < all.Length; i++) { int p = all[i].m_Prefab.Index; if (p <= top && p >= 0 && ours[p]) used.Add(p); }
                    }
                m_Changing.CompleteDependency();
                using (NativeArray<Game.Objects.UnderConstruction> all = m_Changing.ToComponentDataArray<Game.Objects.UnderConstruction>(Allocator.Temp))
                    foreach (Game.Objects.UnderConstruction u in all) { int p = u.m_NewPrefab.Index; if (p <= top && p >= 0 && ours[p]) used.Add(p); }
                foreach (int p in used) if (stations.TryGetValue(p, out string name)) needed.Add(name);
                // a column that is left of a station that is gone: any station with the same one will do
                foreach (int p in used) if (posts.TryGetValue(p, out List<string> of) && !of.Exists(needed.Contains)) needed.Add(of[0]);
            }
            List<StationBox.Entry> next = needed.OrderBy(n => n, StringComparer.Ordinal).Select(Entry).Concat(m_Aside).ToList();
            m_Next = next;
            Mod.Log.Info($"This save gets the records of {needed.Count} stations{(m_Aside.Count > 0 ? $" and {m_Aside.Count} that could not be used" : "")}, of {m_Stations.Registered().Count()} in this session; {looked} things looked at in {clock.ElapsedMilliseconds} ms");
        }

        private StationBox.Entry Entry(string name) => new StationBox.Entry(StationBox.Station, name, m_Texts.TryGetValue(name, out string text) ? text : m_Stations.TextOf(name));

        /// <summary>Must not fail, or the city is saved without its stations: when in doubt it gets the records of all stations of this session.</summary>
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            byte[] box = null;
            if (m_Next != null)
            {
                try { box = StationBox.Pack(m_Next); if (StationBox.Unpack(box).Count != m_Next.Count) box = null; }
                catch (Exception e) { box = null; Mod.Log.Error(e, "The records of stations could not be put together"); }
            }
            m_Next = null;
            if (box == null)
            {
                Mod.Log.Warn("It is not known which stations this save needs; it gets the records of all stations of this session");
                box = StationBox.Pack(m_Stations.Registered().Select(s => Entry(s.Name)).Concat(m_Aside).ToList());
            }
            using var data = new NativeArray<byte>(box, Allocator.Temp);
            writer.Write(data);
        }
    }
}
