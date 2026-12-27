using System;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// One picture with all that is printed or stands on shelves over a hall: sixteen brands, eight posters, rows of books, clothes and goods that repeat
    /// sideways, folded clothes and screens. The same in all languages, so it comes ready made with the mod (Preview/prints.py draws it). All names are made up.
    /// Up to 0.63.x the signs on the closed walls said in the station's language what a shop sells, from top to bottom in Japanese; stations are seen all over the world.
    /// Places are in pixels from the top left.
    /// </summary>
    public static class Prints
    {
        public const int Wide = 2048, High = 4096;
        public const int Brands = 16, Posters = 8, Fronts = 8, Piles = 8, Screens = 4;

        /// <summary>In the order of the picture.</summary>
        public enum Brand { Osvane, Feldway, Verisse, Perlow, Arvel, Pagewell, Sonvale, Korvio, Tarnfell, Lindholt, Irisen, Frescadia, Curavelle, Tumbolo, Nevaro, Orvanne }

        /// <summary>Brands whose colours go well together on one wall.</summary>
        static readonly Brand[][] s_Sets =
        {
            new[] { Brand.Osvane, Brand.Lindholt, Brand.Perlow, Brand.Orvanne, Brand.Tarnfell }, new[] { Brand.Pagewell, Brand.Arvel, Brand.Irisen, Brand.Lindholt, Brand.Sonvale },
            new[] { Brand.Verisse, Brand.Osvane, Brand.Curavelle, Brand.Nevaro, Brand.Orvanne }, new[] { Brand.Tarnfell, Brand.Feldway, Brand.Sonvale, Brand.Frescadia, Brand.Pagewell },
            new[] { Brand.Perlow, Brand.Tumbolo, Brand.Arvel, Brand.Korvio, Brand.Lindholt }, new[] { Brand.Feldway, Brand.Osvane, Brand.Lindholt, Brand.Irisen, Brand.Curavelle },
        };

        /// <summary>The i-th board of a wall.</summary>
        public static Brand Of(int set, int i) { Brand[] s = s_Sets[(set & 0x7fffffff) % s_Sets.Length]; return s[i % s.Length]; }

        static Vector4 In(float x, float y, float w, float h) { const float rim = 1f; return new Vector4(x + rim, y + rim, w - 2f * rim, h - 2f * rim); }
        /// <summary>2 : 1.</summary>
        public static Vector4 Board(Brand b) => In((int)b % 4 * 512, (int)b / 4 * 256, 512, 256);
        /// <summary>2 : 3.</summary>
        public static Vector4 Poster(int i) { i = (i & 0x7fffffff) % Posters; return In(i % 4 * 512, 1024 + i / 4 * 768, 512, 768); }
        /// <summary>Clothes on a hanger from the front, a metre wide and high; the hanger's hook is in the middle of the upper edge.</summary>
        public static Vector4 Front(int i) => In((i & 7) * 256, 3456, 256, 256);
        /// <summary>Folded clothes from above, 4 : 3, and their edges, 4 : 1.</summary>
        public static Vector4 Pile(int i) => In((i & 7) * 128, 3712, 128, 96);
        public static Vector4 Edge(int i) => In((i & 7) * 128, 3808, 128, 32);
        /// <summary>2 : 1.</summary>
        public static Vector4 Screen(int i) => In(1024 + (i & 3) * 256, 3712, 256, 128);

        /// <summary>What stands or hangs side by side: books, books in lighter colours, magazines with their covers forward, short and long clothes, cosmetics, food.</summary>
        public enum Row { Books, Novels, Covers, Tops, Coats, Goods, Food }

        /// <summary>First line, number of lines, pixels a metre.</summary>
        static readonly (int From, int Count, float Metre)[] s_Rows = { (2560, 128, 400f), (2688, 128, 400f), (2816, 128, 400f), (2944, 256, 256f), (3200, 256, 256f), (3840, 128, 400f), (3968, 128, 400f) };

        /// <summary>How high a row is, metres; clothes from the shoulders to a metre below.</summary>
        public static float Tall(Row r) => s_Rows[(int)r].Count / s_Rows[(int)r].Metre;

        /// <summary>along: metres along the row; down: 0 at its upper edge, 1 at the lower one.</summary>
        public static Vector2 UV(Row r, float along, float down) { var (from, count, metre) = s_Rows[(int)r]; const float rim = 1f; return new Vector2(along * metre / Wide, (from + rim + down * (count - 2f * rim)) / High); }
        public static Vector2 UV(Vector4 region, float x, float y) => new Vector2((region.X + region.Z * x) / Wide, (region.Y + region.W * y) / High);
    }
}
