using System;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The outside of the buildings: one picture with bands one above the other, each of them 24 m (16 windows) long and repeating
    /// sideways only. So a whole storey is one flat face, and yet no window is like the next: other blinds, other lights, a slightly
    /// different tilt that breaks up what it mirrors.
    /// Texture coordinates of these materials are in bands: x = 1 is 16 windows, y = 0..1 is from the lower to the upper edge of the band.
    /// </summary>
    public static class Strips
    {
        public const int Bays = 16;
        /// <summary>Metres one repeat of a band is long, and one window wide.</summary>
        public const float Long = 24f, Bay = Long / Bays;
        /// <summary>Height of the whole picture; the bands' places are in its lines.</summary>
        public const int Lines = 2048;

        public readonly struct Band
        {
            public readonly Mat Mat; public readonly int From, Count; public readonly float High;
            public Band(Mat m, int from, int count, float high) { Mat = m; From = from; Count = count; High = high; }
        }

        /// <summary>First line, number of lines, height in metres. Lines 0..31 are the two plain cells, see GameMaterials.SoftUV.</summary>
        public static readonly Band[] All =
        {
            new Band(Mat.WindowA, 32, 256, 3.0f), new Band(Mat.WindowB, 288, 256, 3.0f), new Band(Mat.WindowC, 544, 256, 3.0f), new Band(Mat.Display, 800, 256, 3.0f),
            new Band(Mat.CladLight, 1056, 256, 3.9f), new Band(Mat.CladStone, 1312, 192, 3.0f), new Band(Mat.CladDark, 1504, 128, 1.5f), new Band(Mat.Louvre, 1632, 128, 1.5f),
            new Band(Mat.GlowBand, 1760, 64, 0.5f), new Band(Mat.CladGlass, 1824, 128, 1.2f),
        };
        public const int Cells = 32;

        public static bool Is(Mat m) => m >= Mat.WindowA && m <= Mat.CladGlass;
        public static Band Of(Mat m) { foreach (Band b in All) if (b.Mat == m) return b; throw new ArgumentException(m.ToString()); }

        /// <summary>From band coordinates to those of the picture.</summary>
        public static Vector2 UV(Mat m, Vector2 uv)
        {
            Band b = Of(m); const float rim = 1.5f; float v = MathF.Max(0f, MathF.Min(1f, uv.Y)); return new Vector2(uv.X, (b.From + rim + v * (b.Count - 2f * rim)) / Lines);
        }
    }
}
