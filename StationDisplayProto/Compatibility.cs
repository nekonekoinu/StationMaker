using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Colossal.IO.AssetDatabase;
using Game.Common;
using Game.Modding;
using Game.SceneFlow;
using Game.UI.Localization;
using Unity.Entities;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Which other mods change the parts of the game that stations are made with? They are found by looking, not by a list of names: what was patched with Harmony, which systems were switched off, as
    /// a mod does that brings its own in their place, and which systems of mods act on stops that were just built, as Platform Switcher did when it took those of our stations away. None of that need
    /// be a problem, but it is where to look when something about a station is odd. It is shown in the options and written into problem reports. Nothing is changed.
    /// </summary>
    public static class Compatibility
    {
        private enum Part { Placing, Tracks, Stops, Trains, Buildings, Saves }

        // by name: when a new version of the game has one no more, only that one is left out
        private static readonly (Part, string)[] s_Names =
        {
            (Part.Placing, "Game.Tools.ValidationSystem"), (Part.Placing, "Game.Tools.ObjectToolSystem"), (Part.Placing, "Game.Tools.GenerateObjectsSystem"), (Part.Placing, "Game.Tools.ApplyObjectsSystem"),
            (Part.Tracks, "Game.Tools.NetToolSystem"), (Part.Tracks, "Game.Tools.GenerateNodesSystem"), (Part.Tracks, "Game.Tools.GenerateEdgesSystem"), (Part.Tracks, "Game.Tools.ApplyNetSystem"),
            (Part.Tracks, "Game.Tools.NodeReductionSystem"), (Part.Tracks, "Game.Net.CompositionSelectSystem"), (Part.Tracks, "Game.Net.GeometrySystem"), (Part.Tracks, "Game.Net.LaneSystem"),
            (Part.Tracks, "Game.Net.LaneReferencesSystem"), (Part.Tracks, "Game.Simulation.GroundHeightSystem"),
            (Part.Stops, "Game.Objects.AttachSystem"), (Part.Stops, "Game.Objects.AttachPositionSystem"), (Part.Stops, "Game.Routes.WaypointConnectionSystem"), (Part.Stops, "Game.Simulation.TransportStopSystem"),
            (Part.Stops, "Game.Simulation.TransportLineSystem"),
            (Part.Trains, "Game.Simulation.TransportTrainAISystem"), (Part.Trains, "Game.Simulation.TrainNavigationSystem"), (Part.Trains, "Game.Simulation.TrainMoveSystem"),
            (Part.Buildings, "Game.Buildings.RoadConnectionSystem"), (Part.Buildings, "Game.Objects.SubObjectSystem"), (Part.Buildings, "Game.Objects.SecondaryObjectSystem"),
            (Part.Saves, "Game.Serialization.SerializerSystem"), (Part.Saves, "Game.Serialization.BeginPrefabSerializationSystem"), (Part.Saves, "Game.Serialization.EndPrefabSerializationSystem"),
        };

        private sealed class Found
        {
            public string Name;                     // as the options show it
            public string Id = "";                  // on Paradox Mods
            public bool Named;                      // in the options by its name; otherwise only counted there
            public readonly SortedSet<Part> Parts = new SortedSet<Part>();
            public readonly SortedSet<string> Notes = new SortedSet<string>(StringComparer.Ordinal);
        }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const int Shown = 25;               // more would only push the rest of the page away; the report has them all
        private const float Fresh = 1f;             // seconds in which nobody asked: the page has been opened again

        private static List<Found> s_Found;
        private static readonly List<string> s_Troubles = new List<string>(), s_Off = new List<string>();
        private static string s_Text, s_Tongue;
        private static float s_Asked = float.MinValue;
        private static int s_Frame = -10, s_Lost;

        /// <summary>For the page in the options, which asks in every frame.</summary>
        public static LocalizedString Text()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            int frame = UnityEngine.Time.frameCount;
            bool again = now - s_Asked > Fresh && frame - s_Frame > 2;       // not when only the frames take that long
            s_Asked = now;
            s_Frame = frame;
            try
            {
                string tongue = GameManager.instance.localizationManager.activeLocaleId;
                if (s_Found == null || again) Look();
                if (s_Text == null || s_Tongue != tongue) { s_Tongue = tongue; s_Text = Write(); }
            }
            catch (Exception e) { s_Text = "-"; s_Found = s_Found ?? new List<Found>(); Mod.Log.Warn(e, "The page about other mods could not be written"); }
            return LocalizedString.Value(s_Text);
        }

        /// <summary>When the main menu or a city has been opened: by then all mods are there. What was found goes to the log.</summary>
        public static void Note()
        {
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Look();
                Mod.Log.Info($"Other mods that change what stations are made with: {s_Found.Count(f => f.Named)}, and {s_Found.Count(f => !f.Named)} of less weight ({watch.ElapsedMilliseconds} ms)\n{Lines()}");
            }
            catch (Exception e) { Mod.Log.Warn(e, "Other mods could not be looked at"); }
        }

        /// <summary>For a problem report, in English.</summary>
        public static string Report() { Look(); return Lines(); }

        private static string Lines()
        {
            var t = new StringBuilder();
            if (s_Lost > 0) t.AppendLine($"  {s_Lost} stations have lost their stops");
            foreach (Found f in s_Found) t.AppendLine($"  {(f.Named ? "changes" : "touches")}: {f.Name}{(f.Id == "" ? "" : " [" + f.Id + "]")}: {string.Join(", ", f.Notes)}");
            foreach (string off in s_Off) t.AppendLine("  switched off, not known by whom: " + off);
            foreach (string trouble in s_Troubles) t.AppendLine("  not looked at: " + trouble);
            return t.Length == 0 ? "  none" : t.ToString().TrimEnd();
        }

        // ------------------------------------------------------------ looking

        private static void Look()
        {
            s_Text = null;
            s_Troubles.Clear();
            s_Off.Clear();
            s_Lost = 0;
            Try("the stops of the stations", () => s_Lost = World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<DisplaySystem>()?.WithoutStops() ?? 0);
            var parts = new Dictionary<Type, Part>();
            Assembly game = typeof(Game.GameSystemBase).Assembly;
            foreach ((Part part, string name) in s_Names) if (game.GetType(name, false) is Type t) parts[t] = part; else s_Troubles.Add(name + " (not in this version of the game)");
            var found = new Dictionary<object, Found>();
            var mods = new Dictionary<Assembly, ExecutableAsset>();
            Try("the list of mods", () => { foreach (ModManager.ModInfo info in GameManager.instance.modManager) if (info.asset?.assembly is Assembly a) mods[a] = info.asset; });
            Try("patches", () => Patched(found, mods, parts));
            Try("systems switched off", () => Stopped(found, mods, parts));
            Try("systems for new stops", () => Acting(found, mods));
            s_Found = found.Values.OrderBy(f => !f.Named).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>What goes wrong with one is noted, and the others are looked at all the same.</summary>
        private static void Try(string what, Action look)
        {
            try { look(); }
            catch (Exception e)
            {
                Exception first = e.GetBaseException();
                if (s_Troubles.Count < 20) s_Troubles.Add($"{what} ({first.GetType().Name}: {first.Message})");
            }
        }

        private static Found Of(Dictionary<object, Found> found, Dictionary<Assembly, ExecutableAsset> mods, Assembly by, string otherwise)
        {
            object key = (object)by ?? otherwise;
            if (found.TryGetValue(key, out Found f)) return f;
            found[key] = f = new Found { Name = by == null ? otherwise : by.GetName().Name + " " + by.GetName().Version };
            if (by == null || !mods.TryGetValue(by, out ExecutableAsset asset)) return f;
            try { f.Id = asset.isLocal ? "local" : asset.GetMeta().platformID ?? ""; } catch (Exception) { /* the name will do */ }
            return f;
        }

        private static void Patched(Dictionary<object, Found> found, Dictionary<Assembly, ExecutableAsset> mods, Dictionary<Type, Part> parts)
        {
            // there may be several versions of Harmony, some of them inside of a mod; each is asked, as this mod brings none itself
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic) continue;
                Try("patches by " + a.GetName().Name, () =>
                {
                    Type main = a.GetType("HarmonyLib.Harmony", false);
                    MethodInfo all = main?.GetMethod("GetAllPatchedMethods", Type.EmptyTypes), about = main?.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) });
                    if (all == null || about == null) return;
                    foreach (MethodBase method in ((IEnumerable<MethodBase>)all.Invoke(null, null)).ToList())
                    {
                        Type of = method?.DeclaringType;
                        while (of?.DeclaringType != null) of = of.DeclaringType;        // jobs are inside of their systems
                        if (of != null && parts.TryGetValue(of, out Part part)) Try($"{of.Name}.{method.Name}", () => Patches(method, about.Invoke(null, new object[] { method }), part));
                    }
                });
            }

            void Patches(MethodBase method, object patches, Part part)
            {
                if (patches == null) return;
                foreach (string kind in new[] { "Prefixes", "Postfixes", "Transpilers", "Finalizers" })
                {
                    if (!(patches.GetType().GetField(kind, Any)?.GetValue(patches) is System.Collections.IEnumerable list)) continue;
                    foreach (object patch in list) Try("a patch of " + method.Name, () =>
                    {
                        var theirs = patch.GetType().GetProperty("PatchMethod", Any)?.GetValue(patch) as MethodInfo;
                        Assembly by = theirs?.DeclaringType?.Assembly;
                        if (by == typeof(Mod).Assembly) return;
                        Found f = Of(found, mods, by, patch.GetType().GetField("owner", Any)?.GetValue(patch) as string ?? "?");
                        f.Parts.Add(part);
                        f.Named |= kind == "Transpilers" || kind == "Prefixes" && theirs?.ReturnType == typeof(bool);      // these can keep the game's own from running
                        f.Notes.Add($"{(method.DeclaringType?.FullName ?? "").Replace('+', '.')}.{method.Name} ({kind.ToLowerInvariant()})");
                    });
                }
            }
        }

        private static void Stopped(Dictionary<object, Found> found, Dictionary<Assembly, ExecutableAsset> mods, Dictionary<Type, Part> parts)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            foreach (KeyValuePair<Type, Part> p in parts)
            {
                if (typeof(Game.Tools.ToolBaseSystem).IsAssignableFrom(p.Key)) continue;       // the game itself switches tools on and off
                if (!(world.GetExistingSystemManaged(p.Key) is ComponentSystemBase system) || system.Enabled) continue;
                List<Type> others = OfMods(world).Where(s => s.Enabled).Select(s => s.GetType()).ToList();
                List<Type> instead = Instead(others, p.Key);
                foreach (Type t in instead)
                {
                    Found f = Of(found, mods, t.Assembly, "?");
                    f.Parts.Add(p.Value);
                    f.Named = true;
                    f.Notes.Add($"{p.Key.FullName} is switched off, {t.FullName} runs");
                }
                if (instead.Count > 0) continue;
                List<string> alike = others.Where(t => t.Name.IndexOf(p.Key.Name, StringComparison.Ordinal) >= 0).Select(t => $"{t.FullName} of {t.Assembly.GetName().Name}").ToList();
                s_Off.Add(p.Key.FullName + (alike.Count == 0 ? "" : $" (names alike: {string.Join(", ", alike)})"));
            }
        }

        /// <summary>Who has one made from it, of the very same name, or copied from it? A name that is only alike says nothing: the report has it as a hint.</summary>
        private static List<Type> Instead(List<Type> others, Type ours)
        {
            List<Type> r = others.Where(ours.IsAssignableFrom).ToList();
            return r.Count > 0 ? r : others.Where(t => t.Name == ours.Name || IsCopy(t, ours)).ToList();
        }

        /// <summary>Mods that change a system of the game often bring a copy of it, and the jobs inside keep their names. One such name alone says little, unless that of the system is alike as well.</summary>
        private static bool IsCopy(Type theirs, Type ours)
        {
            List<string> Inside(Type t) => t.GetNestedTypes(Any).Select(n => n.Name).Where(n => n != "TypeHandle" && n[0] != '<' && n[0] != '_').ToList();
            List<string> game = Inside(ours);
            int same;
            try { same = game.Intersect(Inside(theirs)).Count(); } catch (Exception) { return false; }       // made for something that is not there
            return same > 0 && same * 2 >= game.Count && (same >= 3 || theirs.Name.IndexOf(ours.Name, StringComparison.Ordinal) >= 0);
        }

        /// <summary>Systems of mods that wait for stops which were just built. What they do with them cannot be seen from here.</summary>
        private static void Acting(Dictionary<object, Found> found, Dictionary<Assembly, ExecutableAsset> mods)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            var stops = new HashSet<Type> { typeof(Game.Routes.TransportStop), typeof(Game.Routes.TrainStop), typeof(Game.Routes.SubwayStop) };
            var marks = new HashSet<Type> { typeof(Created), typeof(Updated), typeof(Applied), typeof(Deleted) };
            foreach (ComponentSystemBase s in OfMods(world))
                Try(s.GetType().FullName, () =>
                {
                    foreach (EntityQuery query in s.EntityQueries)
                        foreach (EntityQueryDesc d in query.GetEntityQueryDescs())
                        {
                            // "any of" counts only when each of them would do
                            List<Type> all = d.All.Concat(d.Present).Select(c => c.GetManagedType()).ToList(), any = d.Any.Select(c => c.GetManagedType()).ToList();
                            bool anyNew = any.Contains(typeof(Created)) && any.TrueForAll(marks.Contains), anyStop = any.Count > 0 && any.TrueForAll(stops.Contains);
                            if (!(all.Contains(typeof(Created)) || anyNew) || !(all.Exists(stops.Contains) || anyStop)) continue;
                            Found f = Of(found, mods, s.GetType().Assembly, "?");
                            f.Parts.Add(Part.Stops);
                            f.Named |= s.Enabled;
                            f.Notes.Add(s.GetType().FullName + " waits for new stops" + (s.Enabled ? "" : " (off now)"));
                        }
                });
        }

        private static List<ComponentSystemBase> OfMods(World world)
        {
            var all = new List<ComponentSystemBase>();
            Assembly game = typeof(Game.GameSystemBase).Assembly;
            foreach (ComponentSystemBase s in world.Systems)
            {
                Assembly a = s.GetType().Assembly;
                if (a == game || a == typeof(Mod).Assembly || a.GetName().Name.StartsWith("Unity.", StringComparison.Ordinal) || a.GetName().Name.StartsWith("Colossal.", StringComparison.Ordinal)) continue;
                all.Add(s);
            }
            return all;
        }

        // ------------------------------------------------------------ in the options

        private static string Write()
        {
            bool ja = Mod.Japanese;
            string Name(Part p)
            {
                switch (p)
                {
                    case Part.Placing: return ja ? "建物の配置・再配置" : En("placing and relocating buildings");
                    case Part.Tracks: return ja ? "線路・道路" : En("tracks and roads");
                    case Part.Stops: return ja ? "停留所・路線" : En("stops and lines");
                    case Part.Trains: return ja ? "列車" : En("trains");
                    case Part.Buildings: return ja ? "建物" : En("buildings");
                    default: return ja ? "セーブ・ロード" : En("saving and loading");
                }
            }
            List<Found> named = s_Found.Where(f => f.Named).ToList();
            int others = s_Found.Count - named.Count;
            var lines = new List<string>();
            if (s_Lost > 0) lines.Add(ja
                ? $"停留所がなくなった駅：{s_Lost} 駅。ほかの MOD の影響で停留所が消えた可能性があります。この一覧に「停留所・路線」と書かれた MOD があれば、まず確認してください。"
                : En($"Stations that have lost their stops: {s_Lost}. Another mod may have removed the stops. If any mods in this list are marked \"stops and lines\", check those first."));
            if (named.Count == 0) lines.Add(ja ? "競合する可能性のある MOD は見つかりませんでした。" : En("No potentially conflicting mods were found."));
            else
            {
                lines.Add(ja ? $"競合する可能性のある MOD：{named.Count} 個" : En($"Potentially conflicting mods: {named.Count}"));
                foreach (Found f in named.Take(Shown))
                {
                    string parts = string.Join(ja ? "、" : ", ", f.Parts.Select(Name));
                    lines.Add(ja ? $"・{f.Name}（{parts}）" : $"- {f.Name} ({parts})");
                }
                if (named.Count > Shown) lines.Add(ja ? $"・ほか {named.Count - Shown} 個" : "- " + En($"{named.Count - Shown} more"));
                lines.Add(ja
                    ? "これらの MOD は、Station Maker が使うゲームの機能を変えたり、新しくできた停留所に手を加えたりすることがあります。必ず問題が起きるわけではありません。駅や列車がおかしいときに、原因を探す手がかりにしてください。"
                    : En("These mods may change game features that Station Maker uses or make changes to newly built stops. This doesn't mean they will cause problems. If stations or trains aren't working properly, this list may help you find the cause."));
            }
            if (s_Off.Count > 0) lines.Add(ja
                ? $"無効になっているゲームの機能：{s_Off.Count} 個（どの MOD によるものかは不明）"
                : En($"Disabled game features: {s_Off.Count} (the mod responsible is unknown)"));
            if (others > 0) lines.Add(ja
                ? $"同じ機能に関わっていて、影響が小さいと思われる MOD：{others} 個。くわしい内容は、「不具合を報告」で作られる zip ファイルで確認できます。"
                : En($"Other mods that affect the same features, likely with less impact: {others}. See the zip file created by \"Report a problem\" for details."));
            if (s_Troubles.Count > 0) lines.Add(ja ? "一部は調べられませんでした。" : En("Some checks could not be completed."));
            return string.Join("\n", lines);
        }
    }
}
