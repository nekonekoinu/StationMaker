using System;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What the walls of the storeys over a hall are made of: one picture with bands one above the other, each 12 m long and repeating sideways. Tiles, ribbed
    /// earthenware, stone and sheet metal are 3.6 m high and go on upwards too; each has a second band for the uppermost metre, where the rain runs down from
    /// the coping. Up to 0.62.0 these walls had plain colours without any pattern or relief, and beside the game's own buildings they looked like cardboard.
    /// Texture coordinates are in bands: x = 1 is 12 m, y = 0..1 is from the lower to the upper edge of the band.
    /// </summary>
    public static class Trims
    {
        /// <summary>Metres one repeat of a band is long.</summary>
        public const float Long = 12f;
        /// <summary>Height of the whole picture; the bands' places are in its lines.</summary>
        public const int Lines = 4096, Wide = 2048;
        /// <summary>How high the part of a wall is that goes on, and the part under the coping.</summary>
        public const float Wall = 3.6f, Head = 1.2f;

        public readonly struct Band
        {
            public readonly Mat Mat; public readonly int From, Count; public readonly float High;
            public Band(Mat m, int from, int count, float high) { Mat = m; From = from; Count = count; High = high; }
        }

        /// <summary>First line, number of lines (a multiple of four, as the picture is packed in blocks), height in metres.</summary>
        public static readonly Band[] All =
        {
            new Band(Mat.TrimTile, 0, 616, Wall), new Band(Mat.TrimTileHead, 616, 204, Head), new Band(Mat.TrimClay, 820, 616, Wall), new Band(Mat.TrimClayHead, 1436, 204, Head),
            new Band(Mat.TrimStone, 1640, 616, Wall), new Band(Mat.TrimStoneHead, 2256, 204, Head), new Band(Mat.TrimZinc, 2460, 616, Wall), new Band(Mat.TrimZincHead, 3076, 204, Head),
            new Band(Mat.FrameLight, 3280, 156, 0.9f), new Band(Mat.FrameDark, 3436, 156, 0.9f), new Band(Mat.Spandrel, 3592, 204, 1.2f), new Band(Mat.Soffit, 3796, 256, 1.5f),
            new Band(Mat.TrackWall, 4052, 44, 1.2f),
        };

        public static bool Is(Mat m) => m >= Mat.TrimTile && m <= Mat.Soffit || m == Mat.TrackWall;
        public static Band Of(Mat m) => m == Mat.TrackWall ? All[All.Length - 1] : All[m - Mat.TrimTile];

        /// <summary>From band coordinates to those of the picture.</summary>
        public static Vector2 UV(Mat m, Vector2 uv)
        {
            Band b = Of(m); const float rim = 1f; float v = MathF.Max(0f, MathF.Min(1f, uv.Y)); return new Vector2(uv.X, (b.From + rim + v * (b.Count - 2f * rim)) / Lines);
        }
    }
}
