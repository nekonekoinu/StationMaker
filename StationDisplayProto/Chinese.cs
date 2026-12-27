using System;
using System.Collections.Generic;
using System.IO;
using Game.SceneFlow;

namespace StationDisplayProto
{
    /// <summary>
    /// The texts in Chinese, simplified and traditional. The code has each text in Japanese and in English; where a text is English it stands in En(...),
    /// which gives the Chinese one instead when the game is in Chinese. The tables (chinese/*.txt) are looked up by the English text as it is
    /// written in the code, with {0}, {1:0.0} ... for what is filled in; texts of the menu by their key, "UI.Title". What is missing stays English.
    /// </summary>
    public static class Chinese
    {
        public const string Simplified = "zh-HANS", Traditional = "zh-HANT";

        private static readonly Dictionary<string, Dictionary<string, string>> s_Tables = new Dictionary<string, Dictionary<string, string>>();

        /// <summary>A text without anything to fill in. Only here so that $"..." reaches En with its parts and not as a finished string.</summary>
        public readonly struct Plain
        {
            public readonly string Text;
            private Plain(string text) { Text = text; }
            public static implicit operator Plain(string text) => new Plain(text);
            public static implicit operator Plain(FormattableString text) => new Plain(text.ToString());
        }

        public static string En(Plain text) => Find(Now, text.Text) ?? text.Text;

        public static string En(FormattableString text)
        {
            string found = Find(Now, text.Format);
            if (found != null) try { return string.Format(found, text.GetArguments()); } catch (FormatException) { }
            return text.ToString();
        }

        /// <summary>The text in this language of the game, by the English one or by its key. Null if there is none, and for languages other than Chinese.</summary>
        public static string Find(string locale, string key)
        {
            if (locale != Simplified && locale != Traditional || key == null) return null;
            if (!s_Tables.TryGetValue(locale, out Dictionary<string, string> table)) s_Tables[locale] = table = Read(locale);
            return table.TryGetValue(key, out string text) ? text : null;
        }

        private static string Now => GameManager.instance.localizationManager.activeLocaleId;

        private static Dictionary<string, string> Read(string locale)
        {
            var r = new Dictionary<string, string>();
            try
            {
                using var file = new StreamReader(typeof(Chinese).Assembly.GetManifestResourceStream(locale + ".txt"));
                for (string line; (line = file.ReadLine()) != null;)
                {
                    int tab = line.IndexOf('\t');
                    if (tab > 0 && line[0] != '#') r[Whole(line.Substring(0, tab))] = Whole(line.Substring(tab + 1));
                }
            }
            catch (Exception e) { Mod.Log.Error(e, $"The texts in {locale} cannot be read"); }
            return r;
        }

        private static string Whole(string s) => s.Replace("\\n", "\n").Replace("\\t", "\t");
    }
}
