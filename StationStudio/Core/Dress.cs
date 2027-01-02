using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace StationStudio
{
    /// <summary>
    /// What a player adds to the looks of a station: a great roof and the like. Nothing here moves a way people walk on, and a station
    /// without any of it is recorded as before. In a record it is one line, "dress" and the words for what there is.
    /// </summary>
    public sealed class Dress
    {
        /// <summary>One arched roof over all tracks in place of the canopies, see ModernStation.GreatRoof.</summary>
        public bool Roof;
        /// <summary>Screens with doors along the edges of the platforms.</summary>
        public bool Doors;
        /// <summary>Shops under elevated tracks, wherever there is height enough, but for the bays in "Closed" (ModernStation.ShopBays), where a street or something else is.</summary>
        public bool Shops; public SortedSet<int> Closed = new SortedSet<int>();

        /// <summary>The shops are buildings of their own where companies move in, see ModernStation.BuildShops; the station itself is without them.</summary>
        public bool Let;

        /// <summary>Escalators beside the stairs between hall and platforms, on the side people keep to: 1 = left, -1 = right, 0 = none.</summary>
        public int Moving;

        /// <summary>Where the fence beside the outermost track (ModernStation.TrackFence) is left out because another track is there: whole metres from the middle of the platforms, in order.</summary>
        public readonly struct Gap { public readonly int Side, From, To; public Gap(int side, int from, int to) { Side = side; From = from; To = to; } }
        public List<Gap> Open = new List<Gap>();

        /// <summary>The columns under elevated platforms are things of their own, which the player can take away one by one; the station itself is without them. Null: they are a part of it, as in all stations up to 0.57.</summary>
        public Posts Posts;

        /// <summary>No rails from one track to the other at its ends: trains go through, and turn round elsewhere. Says nothing about the station itself.</summary>
        public bool Through;

        /// <summary>
        /// Metres from halfway along the platforms to where trains stop, in the direction of the line; 0 = halfway. Where the platforms reach into a joint of the tracks, a train that stops halfway may
        /// still have its last car on one of the rails there, and can then only go back the way it came. 0.1 m.
        /// </summary>
        public float Stop;

        /// <summary>The ground beside the station stays as it is: only before its entrances there is paving, see Walkways.Frontage.</summary>
        public bool Unpaved;

        /// <summary>The building is the classic one: how large it is, and how high its platforms. Null: it is not.</summary>
        public ClassicForm Classic;

        /// <summary>How high the platforms of any other building are, one of Tops. Null: as they were up to 0.99.19, 0.45 m, and 0.85 m where all tracks are those of the underground.</summary>
        public float? Top;
        public static readonly float[] Tops = { 0.45f, ClassicForm.UsualTop, ClassicForm.HighTop };

        public bool Any => Classic != null || Top != null || Roof || Doors || Shops || Moving != 0 || Open.Count > 0 || Posts != null || Through || Unpaved || Stop != 0f;

        public string ToText()
        {
            var r = new List<string>(); if (Roof) r.Add("roof"); if (Doors) r.Add("doors");
            if (Shops) { var w = new List<string> { "shops" }; foreach (int i in Closed) w.Add(i.ToString(CultureInfo.InvariantCulture)); r.Add(string.Join(":", w)); }
            if (Shops && Let) r.Add("let");
            if (Moving != 0) r.Add(Moving > 0 ? "escalators:left" : "escalators:right");
            foreach (Gap g in Open) r.Add(string.Format(CultureInfo.InvariantCulture, "open:{0}:{1}:{2}", g.Side > 0 ? "right" : "left", g.From, g.To));
            if (Posts != null) r.Add(Posts.ToText());
            if (Through) r.Add("through");
            if (Unpaved) r.Add("unpaved");
            if (Classic != null) r.Add(Classic.ToText());
            if (Top != null) r.Add("platforms:" + Top.Value.ToString("0.00", CultureInfo.InvariantCulture));
            if (Stop != 0f) r.Add("stops:" + Stop.ToString("0.0", CultureInfo.InvariantCulture));
            return string.Join(" ", r);
        }

        public static Dress Parse(string text)
        {
            var d = new Dress();
            foreach (string w in text.Split(' '))
            {
                if (w == "roof" && !d.Roof) d.Roof = true; else if (w == "doors" && !d.Doors) d.Doors = true; else if (w == "through" && !d.Through) d.Through = true;
                else if (w == "unpaved" && !d.Unpaved) d.Unpaved = true;
                else if (w == "let" && d.Shops && !d.Let) d.Let = true;
                else if (w.StartsWith("stops:", StringComparison.Ordinal) && d.Stop == 0f)
                {
                    if (!float.TryParse(w.Substring(6), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float at) || !(MathF.Abs(at) >= 0.05f && MathF.Abs(at) <= 300f)) throw new InvalidDataException("dress");
                    d.Stop = at;
                }
                else if (w.StartsWith("platforms:", StringComparison.Ordinal) && d.Top == null)
                {
                    int i = Array.FindIndex(Tops, h => w.Substring(10) == h.ToString("0.00", CultureInfo.InvariantCulture)); if (i < 0) throw new InvalidDataException("dress"); d.Top = Tops[i];
                }
                else if ((w == "escalators:left" || w == "escalators:right") && d.Moving == 0) d.Moving = w == "escalators:left" ? 1 : -1;
                else if (w.StartsWith("classic:", StringComparison.Ordinal) && d.Classic == null) d.Classic = ClassicForm.Parse(w) ?? throw new InvalidDataException("dress");
                else if (w.StartsWith("posts:", StringComparison.Ordinal) && d.Posts == null) d.Posts = Posts.Parse(w) ?? throw new InvalidDataException("dress");
                else if ((w == "shops" || w.StartsWith("shops:", StringComparison.Ordinal)) && !d.Shops)
                {
                    d.Shops = true; string[] p = w.Split(':'); for (int i = 1; i < p.Length; i++) if (!int.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n) || !d.Closed.Add(n)) throw new InvalidDataException("dress");
                }
                else if (w.StartsWith("open:", StringComparison.Ordinal))
                {
                    string[] p = w.Split(':'); if (p.Length != 4 || p[1] != "left" && p[1] != "right" || !int.TryParse(p[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int a) || !int.TryParse(p[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int c) || a >= c) throw new InvalidDataException("dress");
                    d.Open.Add(new Gap(p[1] == "right" ? 1 : -1, a, c));
                }
                else throw new InvalidDataException("dress");
            }
            return d;
        }
    }
}
