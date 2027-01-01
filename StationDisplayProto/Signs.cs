using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using StationStudio;
using UnityEngine;

namespace StationDisplayProto
{
    /// <summary>
    /// Keeps the pictures on the signs up to date: the words in the chosen language (one picture for all stations) and each
    /// station's name (a picture of its own). They are drawn beside the game; then the pixels of the texture the game already
    /// uses are replaced on the graphics card, so nothing has to be loaded again.
    /// </summary>
    public static class Signs
    {
        private sealed class Sheet
        {
            public string Name;
            public bool Classic;
            public TextureAsset Asset;
            public Texture Live;        // the game's own copy; kept loaded from the first change on
            public string Shown, Drawing;
            public Task<byte[]> Work;
        }

        private static Sheet s_Atlas;
        private static readonly Dictionary<string, Sheet> s_Plates = new Dictionary<string, Sheet>();

        private static string FontFolder => System.IO.Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows", "Fonts");

        private static string Key(string language, string name) => language + "\n" + name;

        public static byte[] DrawAtlas(byte[] pixels, string language, out int mips)
        {
            var c = SignArt.Sheet(pixels);
            SignArt.Atlas(c, language, SignArt.FontsFor(language, FontFolder));
            return Dxt1.WithMips(c, out mips);
        }

        public static byte[] DrawPlate(string name, string language, bool classic, out int mips) => Dxt1.WithMips(SignArt.Plate(name, language, classic ? SignArt.SerifsFor(language, FontFolder) : SignArt.FontsFor(language, FontFolder), classic, classic ? SignArt.PlainFor(language, FontFolder) : null), out mips);

        /// <summary>The picture as it was made at the start, in this language.</summary>
        public static void SetAtlas(TextureAsset asset, string language) => s_Atlas = new Sheet { Name = "words", Asset = asset, Shown = language };

        public static void AddPlate(string station, TextureAsset asset, string language, bool classic) => s_Plates[station] = new Sheet { Name = station, Classic = classic, Asset = asset, Shown = Key(language, null) };

        /// <summary>placed: each station in the city with the name the player gave it, or null.</summary>
        public static void Update(List<KeyValuePair<string, string>> placed)
        {
            string language = Settings.Language;
            if (s_Atlas != null) Advance(s_Atlas, language, () => DrawAtlas(Library.SignPixels(), language, out _));
            var seen = new HashSet<string>();
            foreach (KeyValuePair<string, string> p in placed)
            {
                // copies of a station share its picture: the name of the first one is on all of them, instead of one after the other in turn
                if (!seen.Add(p.Key) || !s_Plates.TryGetValue(p.Key, out Sheet plate)) continue;
                string name = Settings.Names ? p.Value : null;
                Advance(plate, Key(language, name), () => DrawPlate(name, language, plate.Classic, out _));
            }
        }

        private static void Advance(Sheet s, string wanted, Func<byte[]> draw)
        {
            if (s.Work != null)
            {
                if (!s.Work.IsCompleted) return;
                Task<byte[]> work = s.Work;
                s.Work = null;
                s.Shown = s.Drawing;        // also when it failed: once is enough
                try { Replace(s, work.Result); }
                catch (Exception e) { Mod.Log.Error(e, "Could not change the signs: " + s.Name); }
                return;
            }
            if (!ReferenceEquals(s.Live, null) && s.Live == null) { s.Live = null; s.Shown = null; }     // the game threw its copy away
            if (s.Shown == wanted) return;
            s.Drawing = wanted;
            s.Work = Task.Run(draw);
        }

        private static void Replace(Sheet s, byte[] data)
        {
            if (s.Live == null) s.Live = s.Asset.Load();
            int w = s.Asset == s_Atlas?.Asset ? SignArt.AtlasW : SignArt.PlateW, h = s.Asset == s_Atlas?.Asset ? SignArt.AtlasH : SignArt.High(s.Classic);
            var fresh = new Texture2D(w, h, TextureFormat.DXT1, true, false);
            try
            {
                fresh.LoadRawTextureData(data);
                fresh.Apply(false, false);
                // with lower texture quality the game leaves out the largest sizes
                int skip = 0;
                while (skip < fresh.mipmapCount && (w >> skip) > s.Live.width) skip++;
                if (s.Live.graphicsFormat != fresh.graphicsFormat || (w >> skip) != s.Live.width || (h >> skip) != s.Live.height)
                    throw new Exception($"the game's picture is {s.Live.width}x{s.Live.height} {s.Live.graphicsFormat}, the new one {w}x{h} {fresh.graphicsFormat}");
                int sizes = Math.Min(fresh.mipmapCount - skip, s.Live.mipmapCount);
                for (int m = 0; m < sizes; m++) Graphics.CopyTexture(fresh, 0, m + skip, s.Live, 0, m);
                Mod.Log.Info($"Signs changed: {s.Name} -> {s.Shown.Replace("\n", " ")} ({s.Live.width}x{s.Live.height}, {sizes} sizes)");
            }
            finally { UnityEngine.Object.Destroy(fresh); }
        }
    }
}
