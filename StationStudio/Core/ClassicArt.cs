using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The pictures of the classic building. They take the places a plugin's own pictures have (Mat.Own to Own4), so the game needs no material
    /// it does not know already: courses of stone, dressed stone, slabs of travertine, and one picture with everything that is an ornament.
    /// The last one is in bands, which go on and on from side to side, and in cells. Written by Preview's "classicbake".
    /// </summary>
    public static class ClassicArt
    {
        public const Mat Block = Mat.Own, Stone = Mat.Own2, Travertine = Mat.Own3, Art = Mat.Own4, Marble = Mat.FloorTile;
        public const Mat Bronze = Mat.Paint1, Gold = Mat.Paint2, Cream = Mat.Paint3, Teal = Mat.Paint4, Red = Mat.Paint5, Steel = Mat.Paint6, Walnut = Mat.Paint7, Leather = Mat.Paint8;
        /// <summary>How high a course of the stone is, and how long a stone.</summary>
        public const float Course = 0.62f, Length = 1.55f;

        /// <summary>Metres one repeat covers, by GameMaterials.Groups.</summary>
        public static Vector2?[] Tiles()
        {
            var r = new Vector2?[GameMaterials.Groups.Length]; r[GameMaterials.Own] = new Vector2(Length * 4f, Course * 5f); r[GameMaterials.Own + 1] = new Vector2(4f, 4f); r[GameMaterials.Own + 2] = new Vector2(9.6f, 9.6f); r[GameMaterials.Own + 3] = Vector2.One;
            r[GameMaterials.GroupOf(Marble)] = new Vector2(6.2f, 6.2f); r[GameMaterials.GroupOf(Mat.Wood)] = new Vector2(4.8f, 4.8f); return r;
        }

        /// <summary>How wide and how high the picture is, in dots. Its upper half is the two bands of old wall.</summary>
        public const int Side = 2048, Tall = 4096;
        /// <summary>Lines of the picture from its lower edge, and how many metres it is from side to side and from edge to edge.</summary>
        public readonly struct Band { public readonly int From, Count, Edge; public readonly float Wide, High; public Band(int from, int count, float wide, float high, int edge = 3) { From = from; Count = count; Wide = wide; High = high; Edge = edge; } }
        public static readonly Band DarkMarble = new Band(0, 256, 6.2f, 0.775f), Wood = new Band(384, 256, 4f, 0.5f), Frieze = new Band(640, 256, 6.4f, 0.8f), Plate = new Band(896, 128, 4f, 0.25f), Flutes = new Band(1024, 128, 32f, 1f);
        /// <summary>Five courses of the stone as they get with the years: under a cornice, black with soot that the rain draws down, and at the foot, where it splashes. Between them the wall is Block.</summary>
        public static readonly Band Eaves = new Band(2048, 1024, Length * 4f, Course * 5f, 16), Foot = new Band(3072, 1024, Length * 4f, Course * 5f, 16);

        /// <summary>x, y from the lower left corner, width, height.</summary>
        public static readonly Vector4 Numbers = new Vector4(0, 256, 1024, 128), Cafe = new Vector4(1024, 256, 512, 128), Tickets = new Vector4(1536, 256, 512, 128),
            Coffer = new Vector4(0, 1152, 512, 512), Clock = new Vector4(512, 1152, 512, 512), Screens = new Vector4(1024, 1152, 1024, 512),
            Led = new Vector4(0, 1664, 768, 384), Board = new Vector4(768, 1664, 768, 384), Sun = new Vector4(1536, 1664, 384, 384),
            // the old metal of the windows of the grand building: panels gone pale green, twisted ribs of light bronze, sashes nearly black
            Patina = new Vector4(1920, 1664, 128, 256), Rope = new Vector4(1920, 1920, 64, 128), Dark = new Vector4(1984, 1920, 64, 128);

        /// <summary>u in repeats, v from 0 to 1.</summary>
        public static Vector2 In(Band b, float u, float v) => new Vector2(u, (b.From + b.Edge + (b.Count - 2f * b.Edge) * v) / Tall);
        public static Vector2 In(Vector4 c, float u, float v) { const float edge = 1.5f; return new Vector2((c.X + edge + (c.Z - 2f * edge) * u) / Side, (c.Y + edge + (c.W - 2f * edge) * v) / Tall); }
    }
}
