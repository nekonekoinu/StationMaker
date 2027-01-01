using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What the signs say, in each of the game's languages, and how it is drawn. The letters come from the player's own
    /// Windows fonts, drawn while the game runs, so a station's name can be shown as soon as it is given.
    /// </summary>
    public static partial class SignArt
    {
        sealed class Words { public string Name, Station, Platform, Exit, Gates, Tickets, Kiosk, Map, Trip, Subway; }

        /// <summary>The game's languages, in the order offered.</summary>
        public static readonly string[] Languages = { "ja-JP", "en-US", "de-DE", "es-ES", "fr-FR", "it-IT", "ko-KR", "pl-PL", "pt-BR", "ru-RU", "zh-HANS", "zh-HANT" };

        static readonly Dictionary<string, Words> s_Words = new Dictionary<string, Words>
        {
            ["ja-JP"] = new Words { Name = "日本語", Station = "駅", Platform = "番線", Exit = "出口", Gates = "改札口", Tickets = "きっぷ", Kiosk = "売店", Map = "路線図", Trip = "季節をめぐる旅", Subway = "地下鉄" },
            ["en-US"] = new Words { Name = "English", Station = "Station", Platform = "Platform", Exit = "Exit", Gates = "Ticket gates", Tickets = "Tickets", Kiosk = "Kiosk", Map = "Route map", Trip = "Travel by train", Subway = "Subway" },
            ["de-DE"] = new Words { Name = "Deutsch", Station = "Bahnhof", Platform = "Gleis", Exit = "Ausgang", Gates = "Zu den Gleisen", Tickets = "Fahrkarten", Kiosk = "Kiosk", Map = "Liniennetz", Trip = "Reisen mit der Bahn", Subway = "U-Bahn" },
            ["es-ES"] = new Words { Name = "Español", Station = "Estación", Platform = "Andén", Exit = "Salida", Gates = "Acceso a andenes", Tickets = "Billetes", Kiosk = "Quiosco", Map = "Plano de la red", Trip = "Viaja en tren", Subway = "Metro" },
            ["fr-FR"] = new Words { Name = "Français", Station = "Gare", Platform = "Voie", Exit = "Sortie", Gates = "Accès aux quais", Tickets = "Billets", Kiosk = "Kiosque", Map = "Plan du réseau", Trip = "Voyagez en train", Subway = "Métro" },
            ["it-IT"] = new Words { Name = "Italiano", Station = "Stazione", Platform = "Binario", Exit = "Uscita", Gates = "Accesso ai binari", Tickets = "Biglietti", Kiosk = "Edicola", Map = "Mappa della rete", Trip = "Viaggia in treno", Subway = "Metropolitana" },
            ["ko-KR"] = new Words { Name = "한국어", Station = "역", Platform = "승강장", Exit = "나가는 곳", Gates = "개찰구", Tickets = "승차권", Kiosk = "매점", Map = "노선도", Trip = "기차 여행", Subway = "지하철" },
            ["pl-PL"] = new Words { Name = "Polski", Station = "Stacja", Platform = "Peron", Exit = "Wyjście", Gates = "Wejście na perony", Tickets = "Bilety", Kiosk = "Kiosk", Map = "Mapa sieci", Trip = "Podróżuj koleją", Subway = "Metro" },
            ["pt-BR"] = new Words { Name = "Português", Station = "Estação", Platform = "Plataforma", Exit = "Saída", Gates = "Acesso às plataformas", Tickets = "Bilhetes", Kiosk = "Quiosque", Map = "Mapa da rede", Trip = "Viaje de trem", Subway = "Metrô" },
            ["ru-RU"] = new Words { Name = "Русский", Station = "Станция", Platform = "Платформа", Exit = "Выход", Gates = "Выход к поездам", Tickets = "Билеты", Kiosk = "Киоск", Map = "Схема линий", Trip = "Путешествуйте поездом", Subway = "Метро" },
            ["zh-HANS"] = new Words { Name = "简体中文", Station = "车站", Platform = "站台", Exit = "出口", Gates = "检票口", Tickets = "售票", Kiosk = "小卖部", Map = "线路图", Trip = "四季之旅", Subway = "地铁" },
            ["zh-HANT"] = new Words { Name = "繁體中文", Station = "車站", Platform = "月臺", Exit = "出口", Gates = "驗票閘門", Tickets = "售票", Kiosk = "販賣部", Map = "路線圖", Trip = "四季之旅", Subway = "地鐵" },
        };

        public static string Known(string language) => language != null && s_Words.ContainsKey(language) ? language : "en-US";
        public static string NameOf(string language) => s_Words[Known(language)].Name;

        static readonly string[] s_Files = { "segoeuib.ttf", "YuGothB.ttc", "meiryob.ttc", "malgunbd.ttf", "msyhbd.ttc", "msjhbd.ttc", "arialbd.ttf" };

        /// <summary>The language's own font first (ideographs look different in Japanese and Chinese), then the others for what it lacks.</summary>
        public static Fonts FontsFor(string language, string folder)
        {
            string first; switch (language) { case "ja-JP": first = "YuGothB.ttc"; break; case "ko-KR": first = "malgunbd.ttf"; break; case "zh-HANS": first = "msyhbd.ttc"; break; case "zh-HANT": first = "msjhbd.ttc"; break; default: first = "segoeuib.ttf"; break; }
            var files = new List<string> { first }; foreach (string f in s_Files) if (f != first) files.Add(f);
            return new Fonts(files.ConvertAll(f => Path.Combine(folder, f)));
        }

        const int Navy = 0x122642, White = 0xF5F6F4, Yellow = 0xFACD14, Ink = 0x1C1E22, Green = 0x00845A, Blue = 0x1460AA, Grey = 0xCDD0D2;
        const int Numbers = 16;
        /// <summary>Where the number of a track is in the atlas.</summary>
        public static Vector4 Number(int track) { int i = (Math.Max(1, track) - 1) % Numbers; return new Vector4(i % 8 * 256, i < 8 ? 0 : AtlasH - 256, 256, 256); }
        static readonly int[] s_Lines = { Green, Blue, 0xD2600A, 0xB0182E, 0x6A3C96, 0x0A7F94, 0x8A5A20, 0x4A525C };

        static void Train(Canvas c, float x, float y, float s, int front, int back)
        {
            float w = s * .72f; c.Fill(new Figure().Round(x, y, x + w, y + s * .82f, s * .14f), front);
            c.Fill(new Figure().Round(x + w * .14f, y + s * .14f, x + w * .86f, y + s * .42f, s * .05f), back); c.Fill(new Figure().Round(x + w * .3f, y + s * .045f, x + w * .7f, y + s * .095f, s * .02f), back);
            foreach (float k in new[] { .24f, .76f }) c.Fill(new Figure().Ellipse(x + w * k - s * .055f, y + s * .56f, x + w * k + s * .055f, y + s * .67f), back);
            float t = s * .038f; foreach (var (a, b) in new[] { (.28f, .08f), (.72f, .92f) }) c.Fill(new Figure().Poly(new Vector2(x + w * a - t, y + s * .84f), new Vector2(x + w * a + t, y + s * .84f), new Vector2(x + w * b + t, y + s), new Vector2(x + w * b - t, y + s)), front);
        }

        static void Arrow(Canvas c, float x, float y, float s, int rgb, bool down)
        {
            var p = new[] { new Vector2(0, -.5f), new Vector2(.42f, -.05f), new Vector2(.2f, -.05f), new Vector2(.2f, .5f), new Vector2(-.2f, .5f), new Vector2(-.2f, -.05f), new Vector2(-.42f, -.05f) };
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(x + p[i].X * s, y + p[i].Y * s * (down ? -1 : 1)); c.Fill(new Figure().Poly(p), rgb);
        }

        /// <summary>The words large, and small below them in English when they are not English.</summary>
        static void Two(Canvas c, Fonts f, string own, string english, float x, float y, float widest, float size, int rgb, int rgb2, float anchor = 0f)
        {
            if (own == english) { f.Text(c, own, x, y, size, rgb, anchor, widest); return; }
            f.Text(c, own, x, y - size * .27f, size, rgb, anchor, widest); f.Text(c, english, x, y + size * .56f, size * .5f, rgb2, anchor, widest);
        }

        /// <summary>Writes the words into the atlas, see Sheet (its regions are in ModernStation).</summary>
        public static void Atlas(Canvas c, string language, Fonts f)
        {
            ShopBoards(c, f);
            if (f.Count == 0) return;   // no fonts: the drawn-in Japanese and English stay
            Words w = s_Words[Known(language)], e = s_Words["en-US"]; bool en = w == e;
            // the words beside a track number; the numbers 1 to 8 are above, 9 to 16 at the very end (ModernStation.TrackSign puts them together)
            {
                const int x = 0; c.Rect(x, 256, x + 1024, 512, Ink); Two(c, f, w.Platform, e.Platform, x + 262, 384, 325, 100, White, Grey); Train(c, x + 625, 309, 150, White, Ink); Arrow(c, x + 896, 384, 150, White, true);
            }
            for (int i = 0; i < Numbers; i++) { Vector4 r = Number(i + 1); int x = (int)r.X, y = (int)r.Y; c.Rect(x, y, x + 256, y + 256, Ink); c.Fill(new Figure().Round(x + 40, y + 34, x + 216, y + 222, 22), s_Lines[i % s_Lines.Length]); f.Text(c, (i + 1).ToString(), x + 128, y + 128, i < 9 ? 170 : 150, White, .5f, 156); }
            // the arrows are in the middle of a square at the end of their signs, which can be turned (ModernStation.Way)
            c.Rect(0, 512, 1024, 768, Yellow); Arrow(c, 128, 640, 150, Ink, false); Two(c, f, w.Exit, e.Exit, 270, 640, 700, 124, Ink, Ink);
            c.Rect(1024, 512, 2048, 768, Ink); Train(c, 1070, 560, 160, White, Ink); Two(c, f, w.Gates, e.Gates, 1240, 640, 560, 112, White, Grey); Arrow(c, 1910, 640, 150, Yellow, false);
            c.Rect(1344, 768, 2048, 868, Navy); f.Text(c, en ? w.Map : w.Map + "  " + e.Map, 1376, 818, 50, White, 0f, 640);
            c.Rect(640, 1660, 1344, 1792, Navy); Two(c, f, w.Trip, e.Trip, 992, 1722, 640, en ? 70 : 62, White, Grey, .5f);
            c.Rect(780, 1804, 1012, 1837, Green); f.Text(c, en ? w.Tickets : w.Tickets + "  " + e.Tickets, 896, 1820, 24, White, .5f, 220);
            c.Rect(1024, 1792, 2048, 1900, 0xEEECE4); f.Text(c, en || w.Kiosk == e.Kiosk ? w.Kiosk : w.Kiosk + "  " + e.Kiosk, 1536, 1846, 80, 0x006042, .5f, 960);
            // the same words everywhere (ModernStation.Turning)
            c.Rect(1024, 1920, 1280, 2048, Blue); f.Text(c, "BUS", 1152, 1984, 104, White, .5f, 220); c.Rect(1280, 1920, 1536, 2048, Yellow); f.Text(c, "TAXI", 1408, 1984, 98, Ink, .5f, 226);
            // the way down to the underground (ModernStation.SubwayEntrance)
            c.Rect(1536, 1920, 2048, 2048, Blue); Train(c, 1562, 1944, 80, White, Blue); Two(c, f, w.Subway, e.Subway, 1640, 1984, 382, 74, White, Grey);
        }

        /// <summary>A station's own picture: above the long sign (1024 x 128), below the board on the platforms (1024 x 384).</summary>
        public const int PlateW = 1024, PlateH = 512, LongH = 128;

        /// <summary>Letters with serifs, for the classic building.</summary>
        public static Fonts SerifsFor(string language, string folder)
        {
            string first; switch (language) { case "ja-JP": first = "yumindb.ttf"; break; case "ko-KR": first = "batang.ttc"; break; case "zh-HANS": first = "msyhbd.ttc"; break; case "zh-HANT": first = "msjhbd.ttc"; break; /* their serifs are too thin for a sign */ default: first = "georgiab.ttf"; break; }
            var files = new List<string> { first, "georgiab.ttf", "timesbd.ttf" }; if (language == "ja-JP") files.Insert(1, "msmincho.ttc"); foreach (string f in s_Files) files.Add(f);
            return new Fonts(files.Distinct().Select(f => Path.Combine(folder, f)));
        }

        const int Lime = 0xD3C9B4, Bronze = 0x4A3826;

        /// <summary>That of the classic building: letters of bronze on a tablet of stone, and boards the colour of cream.</summary>
        static Canvas Tablet(string name, string second, string below, Fonts f, string language, Fonts plain)
        {
            var c = new Canvas(PlateW, TabletH); TabletSigns(c, language, plain); c.Rect(0, 0, PlateW, LongH, Lime); foreach (int y in new[] { 7, LongH - 11 }) c.Rect(8, y, PlateW - 8, y + 4, Bronze); foreach (int x in new[] { 8, PlateW - 12 }) c.Rect(x, 7, x + 4, LongH - 7, Bronze);
            const float size = 76f, gap = 30f; float room = PlateW - 90, a = MathF.Min(f.Width(name, size), second != null ? room * .55f : room), b = second != null ? gap + MathF.Min(f.Width(second, size * .74f), room - a - gap) : 0f, x0 = (PlateW - a - b) / 2; f.Text(c, name, x0, LongH / 2, size, Bronze, 0f, a + .5f); if (second != null) f.Text(c, second, x0 + a + gap, LongH / 2 + 3, size * .74f, Bronze, 0f, b - gap + .5f);
            c.Rect(0, LongH, PlateW, PlateH, 0xE9E1CF); c.Rect(0, 384, PlateW, 390, Bronze); c.Rect(0, 414, PlateW, 420, Bronze); c.Rect(476, 378, 548, 426, Bronze);
            f.Text(c, Short(name), PlateW / 2, 252, 146, Bronze, .5f, PlateW - 90); f.Text(c, below, PlateW / 2, 470, 46, Bronze, .5f, PlateW - 90); return c;

            string Short(string n) => n.Length > 1 && n.EndsWith("駅", StringComparison.Ordinal) ? n.Substring(0, n.Length - 1) : n;
        }

        /// <summary>name = null: the word for station.</summary>
        public static Canvas Plate(string name, string language, Fonts f, bool classic = false, Fonts plain = null)
        {
            Words w = s_Words[Known(language)], e = s_Words["en-US"]; bool own = !string.IsNullOrWhiteSpace(name); name = own ? name.Trim() : w.Station;
            if (classic) return Tablet(name, !own && w != e ? e.Station : null, own ? (w == e ? w.Station : w.Station + "  " + e.Station) : w != e ? e.Station : "", f, language, plain ?? f);
            var c = new Canvas(PlateW, PlateH);
            c.Rect(0, 0, PlateW, LongH, Navy); const float size = 78f, icon = 88f, gap = 26f; bool two = !own && w != e; string second = e.Station;
            float room = PlateW - 60 - icon * .72f - gap, a = MathF.Min(f.Width(name, size), two ? room * .5f : room), b = two ? gap + f.Width(second, size * .74f) : 0f, x = (PlateW - (icon * .72f + gap + a + b)) / 2;
            Train(c, x, (LongH - icon) / 2, icon, White, Navy); x += icon * .72f + gap; f.Text(c, name, x, LongH / 2, size, White, 0f, a + .5f); if (two) f.Text(c, second, x + a + gap, LongH / 2 + 3, size * .74f, White);

            c.Rect(0, LongH, PlateW, PlateH, White); c.Rect(0, 372, PlateW, 428, Green); c.Rect(484, 372, 540, 428, Navy);
            // on the platform "Shinagawa" is enough; the word for station is left out in Japanese
            string board = own && language == "ja-JP" && name.Length > 1 && name.EndsWith("駅", StringComparison.Ordinal) ? name.Substring(0, name.Length - 1) : name;
            f.Text(c, board, PlateW / 2, 252, 150, Ink, .5f, PlateW - 90); if (two) f.Text(c, second, PlateW / 2, 470, 50, Ink, .5f); else f.Text(c, w.Station == name ? "" : e.Station == w.Station ? w.Station : w.Station + "  " + e.Station, PlateW / 2, 470, 42, 0x5A5F66, .5f);
            return c;
        }
    }
}
