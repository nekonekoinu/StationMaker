using StationStudio;

namespace StationDisplayProto
{
    /// <summary>
    /// The samples of the first versions. Not on offer any more (0.4.0: stations are made with the tool), but kept for the
    /// saves that have them. A name must never change: saves find a placed station by it.
    /// </summary>
    public sealed class Variant
    {
        public string Name, TitleEn, TitleJa;
        public StationSpec Spec;
        public int Glass = 1;   // which of Glasses

        // Chosen by the user in the game (0.1.4, out of three). Glow is how bright the lamps look; Lux is what they throw
        // on their surroundings, 5 m away (a street light of the game: 10).
        public const float Glow = 2.2f, Lux = 3.5f;

        /// <summary>Tint and strength of the glass: clearer, medium, stronger. The user found .10 (0.1.5) too clear. Assets for the game use .075 for clear and .32 for tinted glass.</summary>
        public static readonly UnityEngine.Color[] Glasses = { new UnityEngine.Color(.42f, .52f, .55f, .18f), new UnityEngine.Color(.34f, .47f, .51f, .28f), new UnityEngine.Color(.26f, .41f, .46f, .40f) };
        public const int ToolGlass = 1;

        public static readonly Variant[] All =
        {
            new Variant { Name = "StationDisplay Straight", Glass = 0, TitleEn = "Station sample: straight (clearer glass)", TitleJa = "駅舎の見本：直線（ガラス薄め）", Spec = new StationSpec() },
            new Variant { Name = "StationDisplay Curve 300", Glass = 1, TitleEn = "Station sample: curve 300 m (medium-tint glass)", TitleJa = "駅舎の見本：カーブ300m（ガラス中間）", Spec = new StationSpec { Radius = 300f } },
            new Variant { Name = "StationDisplay Curve 300 Slope 15", Glass = 2, TitleEn = "Station sample: curve 300 m, 1.5% slope (darker glass)", TitleJa = "駅舎の見本：カーブ300m＋勾配15‰（ガラス濃いめ）", Spec = new StationSpec { Radius = 300f, Slope = 0.015f } },
            new Variant { Name = "StationDisplay Straight Low", TitleEn = "Station sample: straight (old)", TitleJa = "駅舎の見本：直線（旧）", Spec = new StationSpec() },
        };
    }
}
