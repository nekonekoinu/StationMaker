using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The boards of the shops under the tracks: sixteen shops with a name, colours and a mark of their own, two for each trade
    /// (ModernStation.Trade). All names are made up. They lie below the station's own signs in the same picture, and are the same in all
    /// languages: up to 0.74.0 they had Japanese names where the signs were Japanese. Some are branches of those on the walls of the halls, see Prints.
    /// </summary>
    public static partial class SignArt
    {
        /// <summary>The picture with all signs; its upper half is what "bake" takes in.</summary>
        public const int AtlasW = 2048, AtlasH = 4096;
        public const int Shops = 16;

        /// <summary>The long board over a shop (1024 x 192; what it says is in the middle 640) and the one that sticks out from the wall (128 x 256).</summary>
        public static Vector4 LongBoard(int shop) => new Vector4(shop % 2 * 1024, 2048 + shop / 2 * 192, 1024, 192);
        public static Vector4 SideBoard(int shop) => new Vector4(shop * 128, 3584, 128, 256);

        enum Mark { None, Cup, Bean, Wheat, Loaf, Bloom, Leaves, Book, Lamp, Beer, Wine, Citrus, Dots, Wheel, Rings, Cube, Sun }

        sealed class Brand
        {
            /// <summary>What it sells is in small letters below the name. Face: the file with its letters; Size: of the name, Gap: more space between its letters.</summary>
            public string Name, Sells, Face; public float Size = 84f, Gap = 1f; public Mark Mark; public int Ground, Ink, Spot; /* the second line */ public int Low; /* a stripe along the lower edge; -1 = none */ public int Stripe = -1;
            public Brand(string name, string sells, string face, Mark mark, int ground, int ink, int spot, int low = -1) { Name = name; Sells = sells; Face = face; Mark = mark; Ground = ground; Ink = ink; Spot = spot; Low = low < 0 ? spot : low; }
        }

        const int Cream = 0xF2E9D6;
        /// <summary>In the order of the trades, then a second one of each. Grounds are dark or of middling brightness: the boards are lit at night.</summary>
        static readonly Brand[] s_Brands =
        {
            new Brand("PERLOW", "COFFEE ROASTERS", "georgiab.ttf", Mark.Cup, 0x173B2F, 0xF0E6D0, 0xC9A66B) { Gap = 6f },
            new Brand("Arvel", "BOULANGERIE · PÂTISSERIE", "Gabriola.ttf", Mark.Wheat, 0x1B2A4A, 0xF3E7CC, 0xD9B370) { Size = 138f },
            new Brand("Petalowe", "FLOWERS", "constani.ttf", Mark.Bloom, 0xBC8A92, 0x3A1D22, 0xFFF3E8) { Size = 92f },
            new Brand("Pagewell", "BOOKS & PAPER", "georgia.ttf", Mark.Book, 0x24465C, 0xF4F0E4, 0xE0A33A),
            new Brand("HOPSGARD", "TAPROOM", "bahnschrift.ttf", Mark.Beer, 0x1D1A19, 0xF7EBD3, 0xD9953A) { Gap = 5f, Size = 80f },
            new Brand("Frescadia", "FOOD MARKET", "trebucbd.ttf", Mark.Citrus, 0x2C6B34, 0xFBFBF0, 0xF2C230, 0xCFE3B4),
            new Brand("VELTURO", "CYCLES", "segoeuiz.ttf", Mark.Wheel, 0x16505A, 0xF4F6F4, 0xF08A3C) { Gap = 3f },
            new Brand("OBRAST", "GALLERY", "pala.ttf", Mark.Cube, 0x3A3C40, 0xF2F0EA, 0xC9B27A) { Gap = 12f, Size = 76f },
            new Brand("Brisanto", "ESPRESSO BAR", "segoescb.ttf", Mark.Bean, 0x6E3423, 0xFFF1DE, 0xEDB868) { Size = 76f },
            new Brand("Ovenlow", "BREAD & CAKES", "trebucbd.ttf", Mark.Loaf, 0xB5A27C, 0x4A2412, 0x8F4F1F, 0x6B3418),
            new Brand("Fiorava", "FLORIST", "Gabriola.ttf", Mark.Leaves, 0x1F4A3A, Cream, 0xE8A0A8) { Size = 132f },
            new Brand("INKMOOR", "BOOKSHOP", "constanb.ttf", Mark.Lamp, 0x7A2C2B, 0xFBEFD9, 0xF0C878) { Gap = 5f, Size = 78f },
            new Brand("Cantavo", "WINE BAR", "palai.ttf", Mark.Wine, 0x4A1426, 0xF7E9D6, 0xD9A86C) { Size = 92f },
            new Brand("everlo 24", "EVERYDAY STORE", "segoeuib.ttf", Mark.Dots, 0xAEBBC1, 0x14588C, 0xE9742B, 0x14588C) { Stripe = 0xE9742B },
            new Brand("SPOKENBY", "BIKE SHOP", "bahnschrift.ttf", Mark.Rings, 0xB88F18, 0x23262A, 0x23262A) { Gap = 3f, Size = 78f },
            new Brand("solvenne", "ART + DESIGN", "corbel.ttf", Mark.Sun, 0xA19F99, 0x2F3A45, 0xD9644A, 0x7A2E22) { Size = 92f },
        };

        /// <summary>A sheet for all signs, with the ones that are drawn in already.</summary>
        public static Canvas Sheet(byte[] drawn)
        {
            if (drawn.Length != AtlasW * 2048 * 3) throw new ArgumentException("signs"); var px = new byte[AtlasW * AtlasH * 3]; Buffer.BlockCopy(drawn, 0, px, 0, drawn.Length); return new Canvas(AtlasW, AtlasH, px);
        }

        static void ShopBoards(Canvas c, Fonts f)
        {
            string folder = Folder(f); Fonts Of(string file) => folder == null ? f : new Fonts(f, file, folder);       // its own typeface first, then the usual ones
            Fonts small = Of("corbelb.ttf");
            float Wide(Fonts own, string t, float size, float gap) => own.Width(t, size) + gap * (t.Length - 1);
            // from its left end, with some space between the letters; smaller where there is no room
            void Write(Fonts own, string t, float x, float y, float size, float gap, int rgb) { foreach (char k in t) { string one = k.ToString(); own.Text(c, one, x, y, size, rgb); x += own.Width(one, size) + gap; } }
            void Middle(Fonts own, string t, float x, float y, float size, float gap, int rgb, float most) { float w = Wide(own, t, size, gap), less = MathF.Min(1f, most / w); Write(own, t, x - w * less / 2f, y, size * less, gap * less, rgb); }
            for (int i = 0; i < Shops; i++)
            {
                Brand b = s_Brands[i]; Fonts own = Of(b.Face);
                {
                    Vector4 r = LongBoard(i); int x = (int)r.X, y = (int)r.Y; c.Rect(x, y, x + 1024, y + 192, b.Ground); if (b.Stripe >= 0) c.Rect(x, y + 170, x + 1024, y + 192, b.Stripe);
                    // the mark and beside it the name over what it sells, all of it in the middle
                    const float mark = 118f, gap = 34f, low = 30f, wide = 6f; float mid = y + (b.Stripe >= 0 ? 84f : 96f), most = 636f - mark - gap; if (f.Count == 0) { Draw(c, b, x + 512, mid, mark, b.Ground); continue; }
                    float n = Wide(own, b.Name, b.Size, b.Gap), k = Wide(small, b.Sells, low, wide), w = MathF.Min(most, MathF.Max(n, k)), left = x + 512 - (mark + gap + w) / 2f, at = left + mark + gap + w / 2f; Draw(c, b, left + mark / 2f, mid, mark, b.Ground);
                    Middle(own, b.Name, at, mid - 22f, b.Size, b.Gap, b.Ink, most); Middle(small, b.Sells, at, mid + 52f, low, wide, b.Low, most);
                }
                {
                    Vector4 r = SideBoard(i); int x = (int)r.X, y = (int)r.Y; c.Rect(x, y, x + 128, y + 256, b.Ground); foreach (var (x0, y0, x1, y1) in new[] { (0, 0, 128, 5), (0, 251, 128, 256), (0, 0, 5, 256), (123, 0, 128, 256) }) c.Rect(x + x0, y + y0, x + x1, y + y1, b.Ink);
                    Draw(c, b, x + 64, y + 88, 92f, b.Ground); if (f.Count == 0) continue;
                    Middle(own, b.Name, x + 64, y + 184, b.Size * 0.42f, b.Gap * 0.3f, b.Ink, 108f); Middle(small, b.Sells, x + 64, y + 222, 16f, 1.5f, b.Low, 106f);
                }
            }
        }

        static string Folder(Fonts f) => f.First == null ? null : Path.GetDirectoryName(f.First);

        static int Mix(int a, int b, float t) { int r = 0; for (int s = 0; s < 24; s += 8) r |= (int)MathF.Round((a >> s & 255) * (1f - t) + (b >> s & 255) * t) << s; return r; }

        /// <summary>The mark of a shop in a square of this size.</summary>
        static void Draw(Canvas c, Brand b, float cx, float cy, float size, int ground)
        {
            float u = size / 2f; int ink = b.Ink, spot = b.Spot; Vector2 V(float x, float y) => new Vector2(cx + x * u, cy + y * u);
            void Disc(float x, float y, float r, int rgb) => c.Fill(new Figure().Ellipse(cx + (x - r) * u, cy + (y - r) * u, cx + (x + r) * u, cy + (y + r) * u), rgb);
            void Oval(float x, float y, float rx, float ry, int rgb) => c.Fill(new Figure().Ellipse(cx + (x - rx) * u, cy + (y - ry) * u, cx + (x + rx) * u, cy + (y + ry) * u), rgb);
            void Round(float x0, float y0, float x1, float y1, float r, int rgb) => c.Fill(new Figure().Round(cx + x0 * u, cy + y0 * u, cx + x1 * u, cy + y1 * u, r * u), rgb);
            void Poly(int rgb, params (float X, float Y)[] p) => c.Fill(new Figure().Poly(Array.ConvertAll(p, q => V(q.X, q.Y))), rgb);
            void Bar(float x0, float y0, float x1, float y1, float w, int rgb) { var d = Vector2.Normalize(new Vector2(x1 - x0, y1 - y0)); float nx = -d.Y * w / 2f, ny = d.X * w / 2f; Poly(rgb, (x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny)); }
            void Ring(float x, float y, float r, float w, int rgb) { Disc(x, y, r, rgb); Disc(x, y, r - w, ground); }
            // a leaf from one point to another, bulging to both sides
            void Leaf(float x0, float y0, float x1, float y1, float fat, int rgb) { float dx = x1 - x0, dy = y1 - y0, mx = (x0 + x1) / 2f, my = (y0 + y1) / 2f; var g = new Figure(); g.Move(V(x0, y0)); g.Curve(V(mx - dy * fat, my + dx * fat), V(x1, y1)); g.Curve(V(mx + dy * fat, my - dx * fat), V(x0, y0)); g.Close(); c.Fill(g, rgb); }
            switch (b.Mark)
            {
                case Mark.Cup:
                    Disc(0f, 0f, 1f, ink); Disc(0f, 0f, 0.90f, ground); Disc(0f, 0f, 0.84f, ink); Ring(0.40f, 0.12f, 0.21f, 0.08f, ground); Disc(0.40f, 0.12f, 0.13f, ink);
                    { var g = new Figure(); g.Move(V(-0.48f, -0.10f)); g.Line(V(0.36f, -0.10f)); g.Curve(V(0.36f, 0.50f), V(0.02f, 0.52f)); g.Line(V(-0.14f, 0.52f)); g.Curve(V(-0.48f, 0.50f), V(-0.48f, -0.10f)); g.Close(); c.Fill(g, ground); }
                    Bar(-0.56f, 0.60f, 0.46f, 0.60f, 0.07f, ground); foreach (float x in new[] { -0.28f, -0.06f, 0.16f }) { Bar(x, -0.20f, x + 0.08f, -0.36f, 0.06f, ground); Bar(x + 0.08f, -0.35f, x, -0.52f, 0.06f, ground); } break;
                case Mark.Bean:
                    foreach (var (x, y, t) in new[] { (-0.38f, 0.22f, spot), (0.38f, -0.22f, ink) })
                    {
                        void Slant(float cut, int rgb) { var q = new (float, float)[36]; for (int i = 0; i < 36; i++) { float a = i * MathF.PI / 18f, m = 0.36f * cut * MathF.Cos(a), n = 0.60f * cut * MathF.Sin(a); q[i] = (x + 0.82f * m + 0.57f * n, y + 0.57f * m - 0.82f * n); } Poly(rgb, q); }
                        Slant(1.12f, ground); Slant(1f, t); var bend = new (float X, float Y)[13]; for (int i = 0; i < 13; i++) { float n = 0.60f * (i / 6f - 1f), m = 0.09f * MathF.Sin(i * MathF.PI / 6f); bend[i] = (x + 0.82f * m + 0.57f * n, y + 0.57f * m - 0.82f * n); }
                        for (int i = 0; i < 12; i++) Bar(bend[i].X, bend[i].Y, bend[i + 1].X, bend[i + 1].Y, 0.085f, ground);
                    }
                    break;
                case Mark.Book: Poly(ink, (0f, -0.56f), (-0.46f, -0.78f), (-0.96f, -0.66f), (-0.96f, 0.56f), (-0.46f, 0.44f), (0f, 0.70f)); Poly(spot, (0f, -0.56f), (0.46f, -0.78f), (0.96f, -0.66f), (0.96f, 0.56f), (0.46f, 0.44f), (0f, 0.70f)); Bar(0f, -0.70f, 0f, 0.80f, 0.07f, ground); break;
                case Mark.Beer:
                    Ring(0.52f, 0.20f, 0.40f, 0.14f, ink); Round(-0.66f, -0.40f, 0.50f, 0.90f, 0.10f, spot); foreach (float x in new[] { -0.38f, -0.08f, 0.22f }) Bar(x, -0.05f, x, 0.66f, 0.10f, ground);
                    foreach (var (x, y, r) in new[] { (-0.52f, -0.44f, 0.28f), (-0.16f, -0.60f, 0.34f), (0.26f, -0.48f, 0.32f) }) Disc(x, y, r, ink); Round(-0.72f, -0.46f, 0.54f, -0.18f, 0.12f, ink); break;
                case Mark.Wine:
                    { var g = new Figure(); g.Move(V(-0.46f, -0.95f)); g.Line(V(0.46f, -0.95f)); g.Curve(V(0.66f, 0.08f), V(0f, 0.12f)); g.Curve(V(-0.66f, 0.08f), V(-0.46f, -0.95f)); g.Close(); c.Fill(g, ink); }
                    { var g = new Figure(); g.Move(V(-0.44f, -0.52f)); g.Line(V(0.44f, -0.52f)); g.Curve(V(0.46f, 0.00f), V(0f, 0.02f)); g.Curve(V(-0.46f, 0.00f), V(-0.44f, -0.52f)); g.Close(); c.Fill(g, spot); }
                    Bar(0f, 0.08f, 0f, 0.86f, 0.09f, ink); Oval(0f, 0.88f, 0.42f, 0.09f, ink); break;
                case Mark.Citrus:
                    Disc(0f, 0.12f, 0.86f, spot); Disc(0f, 0.12f, 0.73f, 0xFBE9A0); for (int i = 0; i < 8; i++) { float t = i * MathF.PI / 4f + 0.07f, v = t + MathF.PI / 4f - 0.14f, r = 0.64f; Poly(spot, (0.09f * MathF.Cos((t + v) / 2f), 0.12f + 0.09f * MathF.Sin((t + v) / 2f)), (r * MathF.Cos(t), 0.12f + r * MathF.Sin(t)), (1.03f * r * MathF.Cos((t + v) / 2f), 0.12f + 1.03f * r * MathF.Sin((t + v) / 2f)), (r * MathF.Cos(v), 0.12f + r * MathF.Sin(v))); }
                    Leaf(0.10f, -0.72f, 0.78f, -1.04f, 0.42f, 0x9CCB5A); break;
                case Mark.Wheat: Bar(0f, -0.35f, 0f, 0.98f, 0.09f, spot); Leaf(0f, -0.30f, 0f, -1.0f, 0.42f, spot); for (int i = 0; i < 3; i++) foreach (int s in new[] { -1, 1 }) Leaf(s * 0.05f, 0.08f + i * 0.34f, s * 0.58f, -0.34f + i * 0.34f, 0.36f, spot); { var g = new Figure(); g.Move(V(-0.95f, 0.56f)); g.Line(V(0.95f, 0.56f)); g.Curve(V(0.62f, 1.05f), V(0f, 1.0f)); g.Curve(V(-0.62f, 1.05f), V(-0.95f, 0.56f)); g.Close(); c.Fill(g, ink); } break;
                case Mark.Loaf: Round(-0.86f, -0.30f, 0.86f, 0.70f, 0.14f, spot); foreach (float x in new[] { -0.50f, 0.50f }) Disc(x, -0.26f, 0.40f, spot); Oval(0f, -0.34f, 0.44f, 0.40f, spot); Round(-0.70f, -0.18f, 0.70f, 0.55f, 0.10f, ground); foreach (float x in new[] { -0.36f, 0f, 0.36f }) Bar(x - 0.10f, 0.36f, x + 0.10f, 0.02f, 0.10f, ink); break;
                case Mark.Bloom: for (int i = 0; i < 6; i++) { float t = i * MathF.PI / 3f + 0.3f; Disc(0.52f * MathF.Cos(t), 0.52f * MathF.Sin(t), 0.40f, spot); } Disc(0f, 0f, 0.42f, ink); Disc(0f, 0f, 0.20f, ground); break;
                case Mark.Leaves: Bar(0f, 1.0f, 0f, -0.35f, 0.07f, spot); Leaf(0f, -0.2f, 0f, -1.0f, 0.40f, ink); for (int i = 0; i < 2; i++) foreach (int s in new[] { -1, 1 }) Leaf(0f, 0.45f + i * 0.36f, s * (0.82f - i * 0.15f), -0.25f + i * 0.42f, 0.34f, i == 0 ? ink : spot); break;
                case Mark.Lamp: Poly(ink, (-0.34f, -0.90f), (0.34f, -0.90f), (0.80f, -0.05f), (-0.80f, -0.05f)); Bar(0f, -0.05f, 0f, 0.78f, 0.11f, ink); Round(-0.46f, 0.74f, 0.46f, 0.92f, 0.08f, ink); Oval(0f, 0.10f, 0.34f, 0.17f, spot); break;
                case Mark.Dots: Disc(0f, 0f, 0.95f, ink); Disc(0f, 0f, 0.42f, spot); for (int i = 0; i < 8; i++) { float t = i * MathF.PI / 4f; Disc(0.68f * MathF.Cos(t), 0.68f * MathF.Sin(t), 0.12f, ground); } break;
                case Mark.Wheel: Ring(0f, 0f, 0.95f, 0.15f, ink); for (int i = 0; i < 4; i++) { float t = i * MathF.PI / 4f + 0.2f; Bar(-0.82f * MathF.Cos(t), -0.82f * MathF.Sin(t), 0.82f * MathF.Cos(t), 0.82f * MathF.Sin(t), 0.055f, ink); } Disc(0f, 0f, 0.24f, spot); foreach (float y in new[] { -0.10f, 0.22f }) { } break;
                case Mark.Rings: Ring(-0.46f, 0.18f, 0.52f, 0.13f, ink); Disc(0.48f, 0.18f, 0.52f, ink); Disc(0.48f, 0.18f, 0.39f, ground); Bar(-0.46f, 0.18f, -0.10f, -0.52f, 0.11f, spot); Bar(-0.10f, -0.52f, 0.48f, 0.18f, 0.11f, spot); Bar(-0.28f, -0.56f, 0.12f, -0.56f, 0.13f, spot); break;
                case Mark.Cube: Poly(ink, (0f, -0.95f), (0.84f, -0.48f), (0f, 0f), (-0.84f, -0.48f)); Poly(spot, (-0.84f, -0.36f), (-0.06f, 0.09f), (-0.06f, 0.98f), (-0.84f, 0.52f)); Poly(Mix(ink, ground, 0.35f), (0.84f, -0.36f), (0.06f, 0.09f), (0.06f, 0.98f), (0.84f, 0.52f)); break;
                case Mark.Sun: Disc(0f, 0.10f, 0.78f, spot); c.Fill(new Figure().Poly(V(-1f, 0.12f), V(1f, 0.12f), V(1f, 1f), V(-1f, 1f)), ground); for (int i = 0; i < 3; i++) Bar(-0.90f + i * 0.20f, 0.26f + i * 0.26f, 0.90f - i * 0.20f, 0.26f + i * 0.26f, 0.10f, ink); break;
            }
        }
    }
}
