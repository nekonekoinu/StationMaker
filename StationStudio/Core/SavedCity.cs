using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StationStudio
{
    /// <summary>
    /// What the mod puts into a saved city: the record of every station that stands there, see StationDisplayProto.StationRecords. A mark, the version, the
    /// length, the entries and a sum over them. How entries are written never changes; what a program does not know it hands on as it is.
    /// </summary>
    public static class StationBox
    {
        public readonly struct Entry
        {
            public readonly string Kind, Name, Text;
            public Entry(string kind, string name, string text) { Kind = kind; Name = name; Text = text; }
        }

        /// <summary>The kind of the record of a station: its name and StationShape.ToText.</summary>
        public const string Station = "station";
        /// <summary>The kind of a box that could not be read: handed on as it was, as base 64.</summary>
        public const string Unread = "unread";

        public const int Version = 1, Head = 24, Tail = 4;
        private const int Most = 256 * 1024 * 1024;
        private static readonly byte[] s_Mark = Encoding.ASCII.GetBytes("StationMaker box");

        public static byte[] Pack(IReadOnlyCollection<Entry> entries)
        {
            var data = new MemoryStream();
            using (var w = new BinaryWriter(data, new UTF8Encoding(false), true))
            {
                w.Write(s_Mark);
                w.Write(Version);
                w.Write(0);
                w.Write(entries.Count);
                foreach (Entry e in entries) { w.Write(e.Kind); w.Write(e.Name); w.Write(e.Text); }
                w.Flush();
                int length = (int)data.Length - Head;
                data.Position = Head - 4;
                w.Write(length);
                w.Flush();
                data.Position = data.Length;
                w.Write(Sum(data.GetBuffer(), Head, length));
            }
            return data.ToArray();
        }

        /// <summary>How many bytes follow a head; -1 = this is none.</summary>
        public static int LengthOf(byte[] head)
        {
            if (head.Length < Head) return -1;
            for (int i = 0; i < s_Mark.Length; i++) if (head[i] != s_Mark[i]) return -1;
            int length = BitConverter.ToInt32(head, Head - 4);
            return length < 4 || length > Most ? -1 : length + Tail;
        }

        /// <summary>Throws when anything about it is not as it was written.</summary>
        public static List<Entry> Unpack(byte[] box)
        {
            int rest = LengthOf(box);
            if (rest < 0) throw new InvalidDataException("it has no head");
            if (box.Length < Head + rest) throw new InvalidDataException("it ends too early");
            int version = BitConverter.ToInt32(box, 16);
            if (version != Version) throw new InvalidDataException("it is of version " + version);
            int length = rest - Tail;
            if (BitConverter.ToUInt32(box, Head + length) != Sum(box, Head, length)) throw new InvalidDataException("its sum is not right");
            using (var r = new BinaryReader(new MemoryStream(box, Head, length), new UTF8Encoding(false, true)))
            {
                int count = r.ReadInt32();
                if (count < 0 || count > length) throw new InvalidDataException("the number of entries is not right");
                var list = new List<Entry>();
                try { for (int i = 0; i < count; i++) list.Add(new Entry(r.ReadString(), r.ReadString(), r.ReadString())); }
                catch (Exception e) when (!(e is InvalidDataException)) { throw new InvalidDataException("an entry cannot be read", e); }
                if (r.BaseStream.Position != length) throw new InvalidDataException("something is left over");
                return list;
            }
        }

        private static uint[] s_Table;

        /// <summary>CRC-32.</summary>
        private static uint Sum(byte[] data, int at, int length)
        {
            if (s_Table == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[i] = c; }
                s_Table = t;
            }
            uint sum = uint.MaxValue;
            for (int i = at; i < at + length; i++) sum = s_Table[(sum ^ data[i]) & 255] ^ (sum >> 8);
            return ~sum;
        }
    }

    /// <summary>Which of the records that older versions kept beside the saves a city needs. It knows only the names of the things that were made of them.</summary>
    public static class OldRecords
    {
        public const string Post = "StationDisplay Post ";

        /// <summary>What the game calls a column: the same for all stations that have one of this form.</summary>
        public static string PostName(StationShape shape, string kind) => Post + shape.Template + " " + kind;

        /// <summary>read gives the text of a record, or null when it is damaged. What is not covered in the end is in lost.</summary>
        public static List<StationBox.Entry> For(IEnumerable<string> things, IReadOnlyCollection<string> records, Func<string, string> read, out List<string> lost)
        {
            var wanted = new HashSet<string>();
            var posts = new HashSet<string>();
            foreach (string name in things)
            {
                if (name.StartsWith(Post, StringComparison.Ordinal)) posts.Add(name);
                else if (StationOf(name) is string station) wanted.Add(station);
            }
            var there = new Dictionary<string, string>();
            if (wanted.Count > 0) foreach (string name in records) if (wanted.Contains(name) && read(name) is string text) { there.Add(name, text); wanted.Remove(name); }
            // columns come with any station that has the same ones: first of all with those that are needed anyway
            foreach (string text in there.Values) Without(posts, text);
            if (posts.Count > 0)
                foreach (string name in records)
                {
                    if (posts.Count == 0) break;
                    if (there.ContainsKey(name) || !(read(name) is string text)) continue;
                    int before = posts.Count;
                    Without(posts, text);
                    if (posts.Count < before) there.Add(name, text);
                }
            lost = wanted.Concat(posts).ToList();
            return there.Select(t => new StationBox.Entry(StationBox.Station, t.Key, t.Value)).ToList();
        }

        /// <summary>The station that a thing is, or belongs to; null for others, and for columns, which many may have.</summary>
        public static string StationOf(string thing)
        {
            string[] w = thing.Split(' ');
            return w.Length >= 3 && w[0] + " " == "StationDisplay " && (w[1] == "Shape" || w[1] == "Shop" || w[1] == "Tower" || w[1] == "Row") ? StationShape.Prefix + w[2] : null;
        }

        private static void Without(HashSet<string> posts, string text)
        {
            if (posts.Count == 0 || text.IndexOf("posts:", StringComparison.Ordinal) < 0) return;
            StationShape s = StationShape.Parse(text);
            foreach (Post p in ModernStation.PostsOf(s)) posts.Remove(PostName(s, p.Kind));
        }
    }

    /// <summary>
    /// Looks into a saved city before the game loads it: the game asks for its prefabs while it reads, so the stations of that city have to be there
    /// before. The file is a row of boxes: one with the version, one with the kinds of components, one with the names of the game's parts ("systems"), one
    /// with the archetypes, one for each of these, and one for each system. Only reads, and only the boxes that are asked for.
    /// </summary>
    public sealed class SavedCity : IDisposable
    {
        /// <summary>Format as in the game (1 LZ4, 2 zstd), what is packed, how long it has to be.</summary>
        public delegate byte[] Unpacker(int format, byte[] packed, int size);

        private const int Most = 1 << 30;
        private readonly Stream m_File;
        private readonly Unpacker m_Unpack;
        private readonly List<(long At, int Packed, int Size)> m_Boxes = new List<(long, int, int)>();
        private readonly int m_Format;
        private readonly List<string> m_Systems = new List<string>();

        /// <summary>The systems this city has a box for, as the program calls them.</summary>
        public IReadOnlyList<string> Systems => m_Systems;
        public int Boxes => m_Boxes.Count;

        /// <summary>size -1 = to the end of the file. Throws when it is not built as expected.</summary>
        public SavedCity(Stream file, long at, long size, Unpacker unpack)
        {
            m_File = file;
            m_Unpack = unpack;
            long end = size < 0 ? file.Length : at + size;
            if (at < 0 || end > file.Length) throw new InvalidDataException("the city is not inside its file");
            file.Position = at;
            int first = Int();
            if (first < 0 || first > 1 << 20 || at + 4 + first > end) throw new InvalidDataException("the first box is not right");
            m_Format = FormatOf(Bytes(first));
            if (m_Format < 0) return;       // written before there was a box for each system, and before this mod
            for (long p = file.Position; p < end;)
            {
                file.Position = p;
                int length = Int(), packed = m_Format == 0 ? length : Int();
                long data = file.Position;
                if (length < 0 || packed < 0 || length > Most || data + packed > end) throw new InvalidDataException($"box {m_Boxes.Count} is not right");
                m_Boxes.Add((data, packed, length));
                p = data + packed;
            }
            if (m_Boxes.Count < 3) throw new InvalidDataException("there are not enough boxes");
            byte[] names = Box(1);
            int count = BitConverter.ToInt32(names, 0), place = 4;
            if (count < 0 || count > m_Boxes.Count) throw new InvalidDataException("the number of systems is not right");
            for (int i = 0; i < count; i++)
            {
                int block = BitConverter.ToInt32(names, place), letters = BitConverter.ToInt32(names, place + 4);
                if (block < 4 || letters < 0 || letters > block - 4 || place + 4 + block > names.Length) throw new InvalidDataException("the name of a system is not right");
                m_Systems.Add(Encoding.UTF8.GetString(names, place + 8, block - 4));
                place += 4 + block;
            }
            int archetypes = BitConverter.ToInt32(Box(2), 0);
            if (3L + archetypes + count != m_Boxes.Count) throw new InvalidDataException($"{m_Boxes.Count} boxes for {archetypes} archetypes and {count} systems");
        }

        public void Dispose() => m_File.Dispose();

        /// <summary>What a system wrote, without the length the game puts before it. Null: this city has nothing of it.</summary>
        public byte[] Of(string system)
        {
            int i = m_Systems.FindIndex(s => s.StartsWith(system + ",", StringComparison.Ordinal));
            if (i < 0) return null;
            byte[] box = Box(m_Boxes.Count - m_Systems.Count + i);
            if (box.Length < 4 || BitConverter.ToInt32(box, 0) != box.Length - 4) throw new InvalidDataException("the box of " + system + " is not right");
            return box.AsSpan(4).ToArray();
        }

        /// <summary>All words in a box that start like this. The game writes how many letters they have before them.</summary>
        public static List<string> Names(byte[] box, string start)
        {
            var found = new List<string>();
            byte[] first = Encoding.ASCII.GetBytes(start);
            for (int i = 4; i + first.Length <= box.Length; i++)
            {
                if (box[i] != first[0]) continue;
                int k = 1;
                while (k < first.Length && box[i + k] == first[k]) k++;
                if (k < first.Length) continue;
                int letters = BitConverter.ToInt32(box, i - 4);
                if (letters < first.Length || letters > 1000 || i + letters > box.Length) continue;
                bool plain = true;
                for (int j = i; j < i + letters && plain; j++) plain = box[j] >= 32 && box[j] < 127;
                if (!plain) continue;
                found.Add(Encoding.ASCII.GetString(box, i, letters));
                i += letters - 1;
            }
            return found;
        }

        private byte[] Box(int i)
        {
            (long at, int packed, int size) = m_Boxes[i];
            m_File.Position = at;
            byte[] data = Bytes(packed);
            if (m_Format != 0) data = size == 0 ? Array.Empty<byte>() : m_Unpack(m_Format, data, size);
            if (data.Length != size) throw new InvalidDataException($"box {i} has {data.Length} bytes instead of {size}");
            return data;
        }

        /// <summary>The first box: the version (13 bytes since its form 1), the format, the number of tags and these. -1: it has only the version.</summary>
        private static int FormatOf(byte[] meta)
        {
            const int at = 13;
            if (meta.Length < 1 || meta[0] > 1) throw new InvalidDataException("the version of the city is written in a new way");
            if (meta[0] == 0 || meta.Length <= at) return -1;
            int format = meta[at];
            if (format > 2) throw new InvalidDataException("format " + format + " is not known");
            return format;
        }

        private byte[] Bytes(int count)
        {
            var data = new byte[count];
            for (int got = 0; got < count;)
            {
                int n = m_File.Read(data, got, count - got);
                if (n <= 0) throw new EndOfStreamException();
                got += n;
            }
            return data;
        }

        private int Int() => BitConverter.ToInt32(Bytes(4), 0);
    }
}
