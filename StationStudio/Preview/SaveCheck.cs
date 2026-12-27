using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Reads saved cities the way the mod does before the game loads them, with the game's own program for unpacking. Only reads them.</summary>
static class SaveCheck
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate long Change(IntPtr from, long size, IntPtr to, long room, int format);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate long Press(IntPtr from, long size, IntPtr to, long room, int format, int level);
    static Change s_Unpack;
    static Press s_Pack;

    const string Ours = "StationDisplayProto.StationRecords", Game = "Game.Prefabs.PrefabSystem";

    static byte[] Unpack(int format, byte[] packed, int size)
    {
        var data = new byte[size];
        GCHandle a = GCHandle.Alloc(packed, GCHandleType.Pinned), b = GCHandle.Alloc(data, GCHandleType.Pinned);
        try { long n = s_Unpack(a.AddrOfPinnedObject(), packed.Length, b.AddrOfPinnedObject(), size, format == 1 ? 1 : 0); if (n != size) throw new InvalidDataException($"{n} bytes instead of {size}"); }
        finally { a.Free(); b.Free(); }
        return data;
    }

    static byte[] Pack(byte[] data)
    {
        var room = new byte[data.Length + data.Length / 100 + 1000];
        GCHandle a = GCHandle.Alloc(data, GCHandleType.Pinned), b = GCHandle.Alloc(room, GCHandleType.Pinned);
        try { return room.AsSpan(0, (int)s_Pack(a.AddrOfPinnedObject(), data.Length, b.AddrOfPinnedObject(), room.Length, 0, 1)).ToArray(); }
        finally { a.Free(); b.Free(); }
    }

    public static int Run(string game, string records, string[] cities)
    {
        IntPtr lib = NativeLibrary.Load(Path.Combine(game, "Cities2_Data", "Plugins", "x86_64", "PipelinePlugin.dll"));
        s_Unpack = Marshal.GetDelegateForFunctionPointer<Change>(NativeLibrary.GetExport(lib, "decompress_data"));
        s_Pack = Marshal.GetDelegateForFunctionPointer<Press>(NativeLibrary.GetExport(lib, "compress_data"));
        int bad = 0;
        void Fail(string text) { System.Threading.Interlocked.Increment(ref bad); Console.WriteLine("BAD " + text); }

        // what is written comes back, and nothing damaged is taken for whole
        List<StationBox.Entry> all = Directory.GetFiles(records, "*.txt").Select(f => new StationBox.Entry(StationBox.Station, Path.GetFileNameWithoutExtension(f), File.ReadAllText(f, Encoding.UTF8))).ToList();
        int named = all.Count(e => StationShape.Parse(e.Text).Name == e.Name), same = all.Count(e => StationShape.Parse(e.Text).ToText() == e.Text);
        int rounded = 0;
        foreach (StationBox.Entry e in all)
        {
            StationShape shape = StationShape.Parse(e.Text);
            if (shape.Name == e.Name && shape.ToText() == e.Text) continue;
            // the game's runtime rounds the ninth digit of a half up, this one to the even one: the numbers have to be the same ones
            string[] was = e.Text.Split('\n', ' '), now = shape.ToText().Split('\n', ' ');
            bool Equal(string a, string b) => a == b || float.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out float x) && float.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out float y) && x == y;
            if (was.Length != now.Length || !was.Zip(now).All(p => Equal(p.First, p.Second))) Fail(e.Name + " is not the same any more"); else rounded++;
            if (StationShape.Read(e.Name, e.Text).Name != e.Name) Fail(e.Name + " does not keep its name");
        }
        Console.WriteLine($"{all.Count} records, {named} have the name their contents give, {same} are written again as they were, {rounded} with the same numbers but for the last digit");
        if (named + rounded != all.Count) Fail("records");
        var known = all.ToDictionary(e => e.Name, e => e.Text);
        // the names of everything a station brings along, for the test below
        ILookup<string, string> brings = all.SelectMany(e => ModernStation.PostsOf(StationShape.Parse(e.Text)).Select(p => (OldRecords.PostName(StationShape.Parse(e.Text), p.Kind), e.Name))).Distinct().ToLookup(p => p.Item1, p => p.Name);
        all.Add(new StationBox.Entry("later", "駅の名前", "何か\r\n別の物"));
        byte[] box = StationBox.Pack(all);
        bool Same(List<StationBox.Entry> a, List<StationBox.Entry> b) => a.Count == b.Count && a.Zip(b).All(p => p.First.Kind == p.Second.Kind && p.First.Name == p.Second.Name && p.First.Text == p.Second.Text);
        if (!Same(all, StationBox.Unpack(box)) || !Same(new List<StationBox.Entry>(), StationBox.Unpack(StationBox.Pack(Array.Empty<StationBox.Entry>())))) Fail("round trip");
        byte[] small = StationBox.Pack(all.Take(2).ToArray());
        int caught = 0;
        for (int i = 0; i < small.Length; i++) foreach (byte flip in new byte[] { 1, 128 }) { var b = (byte[])small.Clone(); b[i] ^= flip; try { StationBox.Unpack(b); } catch (InvalidDataException) { caught++; } }
        int cut = Enumerable.Range(0, small.Length).Count(n => { try { StationBox.Unpack(small[..n]); return false; } catch (InvalidDataException) { return true; } });
        Console.WriteLine($"box of {box.Length} bytes, {Pack(box).Length} packed; of {small.Length * 2} damaged ones {caught} are refused, of {small.Length} short ones {cut}");
        if (caught != small.Length * 2 || cut != small.Length) Fail("damaged boxes");

        // the cities
        var lines = new ConcurrentDictionary<string, string>();
        Parallel.ForEach(cities, new ParallelOptions { MaxDegreeOfParallelism = 4 }, path =>
        {
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                (long at, long size) = Inside(path);
                using var city = new SavedCity(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), at, size, Unpack);
                byte[] own = city.Of(Ours), prefabs = city.Of(Game);
                List<string> names = prefabs == null ? new List<string>() : SavedCity.Names(prefabs, "StationDisplay ");
                if (own != null && Environment.GetEnvironmentVariable("TAKEOUT") is string to) foreach (StationBox.Entry e in StationBox.Unpack(own)) if (e.Kind == StationBox.Station) File.WriteAllText(Path.Combine(to, e.Name + ".txt"), e.Text, new UTF8Encoding(false));
                long ms = clock.ElapsedMilliseconds;
                string text = $"{city.Boxes} boxes, {city.Systems.Count} systems, {names.Count} things of this mod [{string.Join(" ", names.GroupBy(n => n.Split(' ')[1]).Select(g => g.Key + "=" + g.Count()))}]"
                    + (own == null ? "" : $", {StationBox.Unpack(own).Count} records") + $", {ms} ms";
                if (names.Count > 0)
                {
                    List<StationBox.Entry> needed = OldRecords.For(names.Distinct(), known.Keys, n => known[n], out List<string> lost);
                    var have = needed.Select(n => n.Name).ToHashSet();
                    text += $", {needed.Count} old records, {lost.Count} lost";
                    if (lost.Count > 0) Fail(path + ": lost " + string.Join(", ", lost.Take(5)));
                    foreach (string n in names)
                        if (n.StartsWith(OldRecords.Post) ? !brings[n].Any(have.Contains) : n.Split(' ')[1] is "Shape" or "Shop" or "Tower" or "Row" && !have.Contains(StationShape.Prefix + n.Split(' ')[2])) Fail(path + ": nothing brings " + n);
                }
                // the same city as if this mod had written its box into it
                if (names.Count > 0 || Math.Abs(Path.GetFileName(path).GetHashCode(StringComparison.Ordinal)) % 8 == 0)
                {
                    byte[] with = With(File.ReadAllBytes(path).AsSpan((int)at, (int)size).ToArray(), box);
                    using var again = new SavedCity(new MemoryStream(with), 0, -1, Unpack);
                    if (!Same(all, StationBox.Unpack(again.Of(Ours)))) Fail(path + ": the box does not come back");
                    if (!SavedCity.Names(again.Of(Game), "StationDisplay ").SequenceEqual(names)) Fail(path + ": the rest changed");
                    foreach (int at2 in new[] { with.Length / 3, with.Length - 5 })
                        try { using var broken = new SavedCity(new MemoryStream(with[..at2]), 0, -1, Unpack); Fail(path + ": a short file is taken for whole"); } catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException) { }
                    text += ", with a box ok";
                }
                lines[path] = text;
            }
            catch (Exception e) { Fail(path + ": " + e.GetType().Name + " " + e.Message); }
        });
        foreach (var l in lines.OrderBy(l => File.GetLastWriteTimeUtc(l.Key))) Console.WriteLine($"{File.GetLastWriteTime(l.Key):yyyy-MM-dd HH:mm} {Path.GetFileName(l.Key)}: {l.Value}");
        Console.WriteLine($"{lines.Count} of {cities.Length} cities read, {bad} bad");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>Where the city lies in its file, which is a zip whose contents are not packed.</summary>
    static (long, long) Inside(string path)
    {
        using var f = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        long n = f.BaseStream.Length, end = n - 22;
        for (; ; end--) { f.BaseStream.Position = end; if (f.ReadUInt32() == 0x06054b50) break; }
        f.BaseStream.Position = end + 10;
        int count = f.ReadUInt16(); f.ReadUInt32(); long p = f.ReadUInt32();
        for (int i = 0; i < count; i++)
        {
            f.BaseStream.Position = p + 10; int how = f.ReadUInt16();
            f.BaseStream.Position = p + 20; long size = f.ReadUInt32(); f.ReadUInt32();
            int a = f.ReadUInt16(), b = f.ReadUInt16(), c = f.ReadUInt16();
            f.BaseStream.Position = p + 42; long local = f.ReadUInt32();
            string name = Encoding.UTF8.GetString(f.ReadBytes(a));
            p += 46 + a + b + c;
            if (!name.EndsWith(".SaveGameData") && !name.EndsWith(".MapData")) continue;
            if (how != 0) throw new InvalidDataException("packed in the zip");
            f.BaseStream.Position = local + 26; int x = f.ReadUInt16(), y = f.ReadUInt16();
            return (local + 30 + x + y, size);
        }
        throw new InvalidDataException("no city in it");
    }

    static byte[] With(byte[] city, byte[] box)
    {
        var r = new BinaryReader(new MemoryStream(city));
        var o = new MemoryStream();
        var w = new BinaryWriter(o);
        int first = r.ReadInt32(); w.Write(first); w.Write(r.ReadBytes(first));
        for (int i = 0; r.BaseStream.Position < city.Length; i++)
        {
            int size = r.ReadInt32(), packed = r.ReadInt32();
            byte[] data = r.ReadBytes(packed);
            if (i == 1)
            {
                byte[] names = Unpack(2, data, size), name = Encoding.UTF8.GetBytes(Ours + ", StationDisplayProto, Version=0.61.0.0, Culture=neutral, PublicKeyToken=null");
                var t = new MemoryStream(); var v = new BinaryWriter(t);
                v.Write(BitConverter.ToInt32(names, 0) + 1); v.Write(names, 4, names.Length - 4); v.Write(name.Length + 4); v.Write(name.Length); v.Write(name);
                names = t.ToArray(); size = names.Length; data = Pack(names);
            }
            w.Write(size); w.Write(data.Length); w.Write(data);
        }
        byte[] own = new byte[box.Length + 4]; BitConverter.TryWriteBytes(own, box.Length); box.CopyTo(own, 4);
        byte[] p = Pack(own); w.Write(own.Length); w.Write(p.Length); w.Write(p);
        return o.ToArray();
    }
}
