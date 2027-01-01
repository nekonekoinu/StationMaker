using System;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    // The signs of the classic building, after those of the great American stations: plain white letters on slate in frames of bronze, the number of a track
    // once more on an oval above, and the way out in red. They are in the station's own picture, below its name; English first, what the player chose small below it.
    public static partial class SignArt
    {
        /// <summary>How high the picture of a classic station is; its first 512 lines are the same as in all others.</summary>
        public const int TabletH = 2048;
        public static int High(bool classic) => classic ? TabletH : PlateH;

        /// <summary>Parts of that picture: "Track" with the letters at its right end, "Tracks", a dash between two numbers, an arrow that points up, and plain slate.</summary>
        public static readonly Vector4 TrackWord = new Vector4(0, 1280, 448, 192), TracksWord = new Vector4(448, 1280, 448, 192), TrackDash = new Vector4(896, 1280, 128, 192), TrackArrow = new Vector4(768, 1024, 256, 256), Slate = new Vector4(40, 1060, 200, 180);
        /// <summary>The number of a track as it stands behind the word, and on an oval.</summary>
        public static Vector4 TrackDigits(int track) { int i = (Math.Max(1, track) - 1) % Numbers; return new Vector4(i % 8 * 128, 1472 + i / 8 * 192, 128, 192); }
        public static Vector4 Oval(int track) { int i = (Math.Max(1, track) - 1) % Numbers; return new Vector4(i % 8 * 128, 1856 + i / 8 * 96, 128, 96); }

        /// <summary>Where the picture of a classic station has what stands in this place of the common one; false = it has nothing of its own for it. The ways out and the ways to the trains are as large there.</summary>
        public static bool ToTablet(ref float x, ref float y)
        {
            if (y < 512f || y >= 768f) return false; if (x >= 1024f) { x -= 1024f; y += 256f; } return true;
        }

        /// <summary>Plain bold letters, whatever the language.</summary>
        public static Fonts PlainFor(string language, string folder) => new Fonts(FontsFor(language, folder), "arialbd.ttf", folder);

        const int Board = 0x2A2E32, Chalk = 0xF3F1EA, Soft = 0xC4C6C4, Dark = 0x14120F, Red = 0xF0301E, Brass = 0xB58E55, Copper = 0x6E4B2A;

        static void TabletSigns(Canvas c, string language, Fonts f)
        {
            Words w = s_Words[Known(language)], e = s_Words["en-US"]; bool en = w == e; const float Up = 0.21f, size1 = 130f; float line = en ? 0f : size1 * Up;
            void Two(string large, string small, float x, float y, float widest, float size, int rgb, int rgb2, float anchor) { if (en || small == large) { f.Text(c, large, x, y, size, rgb, anchor, widest); return; } f.Text(c, large, x, y - size * Up, size, rgb, anchor, widest); f.Text(c, small, x, y + size * 0.56f, size * 0.37f, rgb2, anchor, widest); }
            // the way out; its arrow is in the middle of a square that can be turned
            c.Rect(0, 512, PlateW, 768, Dark); Arrow(c, 128, 640, 142, Red, false); Two("EXIT", w.Exit, 620, 640, 660, en ? 186 : 158, Red, Chalk, 0.5f);
            c.Rect(0, 768, PlateW, 1024, Board); Two("To Trains", w.Gates, 66, 896, 680, 138, Chalk, Soft, 0f); Arrow(c, 886, 896, 142, Chalk, false);
            c.Rect(0, 1024, PlateW, TabletH, Board); Arrow(c, 896, 1152, 150, Chalk, false);
            Two("Track", w.Platform, 430, 1376, 410, size1, Chalk, Soft, 1f); Two("Tracks", w.Platform, 878, 1376, 420, size1, Chalk, Soft, 1f); c.Rect(926, 1369 - (int)line, 994, 1383 - (int)line, Chalk);
            for (int i = 0; i < Numbers; i++)
            {
                string n = (i + 1).ToString(); Vector4 d = TrackDigits(i + 1), o = Oval(i + 1); f.Text(c, n, d.X + (i < 9 ? 12 : 4), d.Y + 96 - line, size1, Chalk, 0f, 118);
                c.Rect((int)o.X, (int)o.Y, (int)(o.X + o.Z), (int)(o.Y + o.W), Brass); c.Fill(new Figure().Ellipse(o.X + 7, o.Y + 6, o.X + 121, o.Y + 90), Copper); f.Text(c, n, o.X + 64, o.Y + 48, 64, Chalk, 0.5f, 80);
            }
        }
    }

    public sealed partial class MeshBuilder
    {
        /// <summary>A picture out of the station's own, as SignFace.</summary>
        public void TabletFace(Vector3 c, Vector3 n, float w, float h, Vector4 r) { const float W = SignArt.PlateW, H = SignArt.TabletH; Face(c, n, w, h, r.X / W, (r.X + r.Z) / W, r.Y / H, (r.Y + r.W) / H, Mat.Name); }

        /// <summary>The same in an oval.</summary>
        public void OvalFace(Vector3 c, Vector3 n, float w, float h, Vector4 r, int parts)
        {
            const float W = SignArt.PlateW, H = SignArt.TabletH; Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, -n)) * (w / 2f), up = Vector3.UnitY * (h / 2f); float side = Mirrored ? -1f : 1f; Vector2 At(float x, float y) => new Vector2((r.X + r.Z * (0.5f + side * x * 0.49f)) / W, (r.Y + r.W * (0.5f - y * 0.49f)) / H);
            for (int i = 0; i < parts; i++) { float a = 2f * MathF.PI * i / parts, d = 2f * MathF.PI * (i + 1) / parts, x0 = MathF.Cos(a), y0 = MathF.Sin(a), x1 = MathF.Cos(d), y1 = MathF.Sin(d); Emit(c, c + right * x0 + up * y0, c + right * x1 + up * y1, n, n, n, At(0f, 0f), At(x0, y0), At(x1, y1), Mat.Name); }
        }
    }

    public static partial class ModernStation
    {
        /// <summary>How long a classic sign for so many tracks is, as often as it is high.</summary>
        const float SignPad = 0.16f, SignWord = 448f / 192f, SignDigit = 128f / 192f;
        static float SignLong(bool two, bool arrow) => 2f * SignPad + SignWord + (two ? 3f : 1f) * SignDigit + (arrow ? 1f : 0f);

        /// <summary>"Track 3", or "Tracks 3 - 4", and an arrow.</summary>
        static void ClassicTracks(MeshBuilder b, Vector3 c, float h, int first, int second, float rod, int way, Func<float, float> ceiling)
        {
            bool two = second > 0, arrow = way != NoWay; float wide = h * SignLong(two, arrow); SignBox(b, c, wide, h, rod, ceiling);
            foreach (int g in new[] { -1, 1 })
            {
                float left = b.Mirrored ? -g : g, z = c.Z + g * (SignHalf + 0.004f), x = c.X + left * wide / 2f; Vector3 n = P(0, 0, g); void Piece(float w, Vector4 r) { b.TabletFace(P(x - left * w / 2f, c.Y, z), n, w, h, r); x -= left * w; }
                Piece(h * SignPad, SignArt.Slate); Piece(h * SignWord, two ? SignArt.TracksWord : SignArt.TrackWord); Piece(h * SignDigit, SignArt.TrackDigits(first)); if (two) { Piece(h * SignDigit, SignArt.TrackDash); Piece(h * SignDigit, SignArt.TrackDigits(second)); }
                if (arrow) { int points = way == WayAhead ? (g > 0 ? WayUp : -1) : way == WayAheadBack ? (g < 0 ? WayUp : -1) : way; if (points < 0) Piece(h, SignArt.Slate); else { b.TurnedTablet(P(x - left * h / 2f, c.Y, z), n, h, SignArt.TrackArrow, points); x -= left * h; } }
                Piece(h * SignPad, SignArt.Slate);
            }
        }

        /// <summary>The sign of one track over its platform: the number once more on an oval of bronze above it.</summary>
        static void ClassicTrack(MeshBuilder b, Vector3 c, float h, int track, Func<float, float> ceiling)
        {
            ClassicTracks(b, c, h, track, 0, 0f, NoWay, ceiling); if (b.Lod == 2) return; const float w = 0.38f, high = 0.285f, deep = SignHalf + 0.03f; int n = b.Lod == 0 ? 24 : 12; Vector3 m = c + P(0f, h / 2f + 0.05f, 0f);
            foreach (int g in new[] { -1, 1 }) b.OvalFace(m + P(0f, 0f, g * (deep + 0.002f)), P(0, 0, g), w, high, SignArt.Oval(track), n);
            for (int i = 0; i < n; i++) { float a = 2f * MathF.PI * i / n, d = 2f * MathF.PI * (i + 1) / n; Vector3 At(float t, float z) => m + P(MathF.Cos(t) * w / 2f, MathF.Sin(t) * high / 2f, z); Vector3 N(float t) => Vector3.Normalize(P(MathF.Cos(t) / w, MathF.Sin(t) / high, 0f)); b.Quad(At(a, -deep), At(d, -deep), At(d, deep), At(a, deep), N(a), N(d), N(d), N(a), A.Bronze); }
        }

        /// <summary>Over the middle of a narrow island: both numbers on one sign, each in its oval on the side of its track. "right" lies towards -x here.</summary>
        static void ClassicBoth(MeshBuilder b, Vector3 c, int right, int left, Func<float, float> ceiling)
        {
            const float h = 0.42f; float wide = h * (SignWord + 2f); SignBox(b, c, wide, h, 0f, ceiling);
            foreach (int g in new[] { -1, 1 })
            {
                float z = c.Z + g * (SignHalf + 0.004f); Vector3 n = P(0, 0, g); b.TabletFace(P(c.X, c.Y, z), n, wide, h, SignArt.Slate); z += g * 0.002f;
                b.TabletFace(P(c.X, c.Y, z), n, h * SignWord, h, SignArt.TracksWord); foreach (int e in new[] { -1, 1 }) b.OvalFace(P(c.X + e * (wide / 2f - h * 0.50f), c.Y, z), n, h * 0.84f, h * 0.63f, SignArt.Oval(e < 0 ? right : left), b.Lod == 0 ? 24 : 12);
            }
        }
    }
}
