using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>What the game does with a plugin, without the game: reads it, makes its pictures, builds stations with its looks. And shows it in the preview.</summary>
static class PluginCheck
{
    static Dictionary<string, GamePicture> _own;
    static GamePicture Own(string n)
    {
        if (_own == null) { using var s = File.OpenRead(Environment.GetEnvironmentVariable("TEXTURES") ?? "StationDisplayProto/textures.bin"); _own = GamePicture.ReadAll(s).ToDictionary(p => p.Name); }
        return _own[n];
    }

    /// <summary>"plugin folder [folder...]": 0 when everything in them can be used.</summary>
    public static int Run(IEnumerable<string> folders)
    {
        int bad = 0;
        if (folders.FirstOrDefault() == "fewer")
        {
            // "plugin fewer <model.glb> <triangles>...": how much of each material is left in a simpler model
            var g = Glb.Read(folders.ElementAt(1)); foreach (int n in new[] { int.MaxValue }.Concat(folders.Skip(2).Select(int.Parse)))
            {
                var t = System.Diagnostics.Stopwatch.StartNew(); Glb s = g.Simpler(n); Console.WriteLine($"{n}: {s.Triangles} triangles in {t.ElapsedMilliseconds} ms, {s.Min} to {s.Max}");
                foreach (var k in Enumerable.Range(0, s.Triangles).GroupBy(i => s.S[i])) Console.WriteLine($"  {g.Stuffs[k.Key].Name,-16} {k.Count(),6} triangles {k.Sum(i => Vector3.Cross(s.V[i * 3 + 1].P - s.V[i * 3].P, s.V[i * 3 + 2].P - s.V[i * 3].P).Length() / 2),8:0.0} m2");
            }
            return 0;
        }
        if (folders.FirstOrDefault() == "colors")
        {
            // the average of every material as it is in the game, for the guide
            foreach (Mat m in Skins.Plain.Concat(Skins.Patterns))
            {
                bool plain = Array.IndexOf(Skins.Plain, m) >= 0; var p = Own(plain ? "Palette.c" : m + ".c"); byte[] px = p.Pixels(); int cell = p.W / GameMaterials.PaletteCells, x0 = plain ? (int)m % GameMaterials.PaletteCells * cell : 0, y0 = plain ? (int)m / GameMaterials.PaletteCells * cell : 0, w = plain ? cell : p.W, h = plain ? cell : p.H; var c = Vector3.Zero;
                for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) { int i = (y * p.W + x) * 4; c += new Vector3(Skins.Lin(px[i] / 255f), Skins.Lin(px[i + 1] / 255f), Skins.Lin(px[i + 2] / 255f)); }
                c /= w * h; string H(float v) => ((int)MathF.Round(Skins.Srgb(v) * 255)).ToString("x2"); var z = GameMaterials.PluginTile(GameMaterials.GroupOf(m)); Console.WriteLine($"{m,-11} #{H(c.X)}{H(c.Y)}{H(c.Z)}{(plain ? "" : $"  {z.X} x {z.Y} m  {p.W}x{p.H}")}");
            }
            return 0;
        }
        foreach (string f in folders)
        {
            Plugin p; try { p = Plugin.Read(f, true, Path.GetFileName(f.TrimEnd('/', '\\')) == "looks"); if (p.Id == Plugin.Included) { Recipe.Take(new[] { p }); foreach (Recipe r in p.Looks) { string was = "example.brick-pack." + r.Id[(Plugin.Included.Length + 1)..]; if (Recipe.Has(was) || Recipe.Get(was) != r) { Console.WriteLine("FAIL " + was + " of older stations is not found"); bad++; } } } } catch (Exception e) { Console.WriteLine($"FAIL {f}\n     {e.Message}"); bad++; continue; }
            Console.WriteLine($"{p.Id} version {p.Version}: {p.TitleEn} / {p.TitleJa}, by {p.Author}"); foreach (string t in p.Troubles) { Console.WriteLine("FAIL " + t); bad++; } foreach (string t in p.Notes) Console.WriteLine("note " + t);
            foreach (Recipe r in p.Looks)
            {
                try
                {
                    var t = System.Diagnostics.Stopwatch.StartNew(); var made = Skins.Make(r, Own); long ms = t.ElapsedMilliseconds; string s = "";
                    foreach (var g in made.Values) { int want = 0; for (int i = 0, w = g.W, h = g.H; i < g.Mips; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) want += g.Format == 0 ? w * h * 4 : (w + 3) / 4 * ((h + 3) / 4) * (g.Format == 1 ? 8 : 16); if (want != g.Data.Length) throw new Exception($"{g.Name}: {g.Data.Length} bytes, {want} expected"); s += $" {g.Name} {g.W}x{g.H}"; }
                    foreach (var spec in new[] { new StationSpec { Look = r }, new StationSpec { Look = r, Floor = -9f, Inside = true, Length = 120, Plan = Layout.Double } })
                        for (int l = 0; l < 3; l++) { var m = ModernStation.Build(spec, l); var g = GameModel.From(m, r, l); if (g.Parts.Count != GameMaterials.Usual + r.Own || g.Parts.Any(q => q.UV.Any(v => !float.IsFinite(v.X + v.Y)))) throw new Exception("the model is not right"); }
                    Console.WriteLine($"ok   {r.Id}: {r.Building.TitleEn} / {r.TitleEn} / {r.TitleJa}, picture {(r.Picture == null ? "none" : Path.GetFileName(r.Picture))}, {made.Count} pictures in {ms} ms{s}");
                }
                catch (Exception e) { Console.WriteLine($"FAIL {r.Id}: {e.Message}"); bad++; }
            }
        }
        Console.WriteLine(bad == 0 ? "all ok" : bad + " failed"); return bad;
    }

    // The game's sun is stronger than the preview's, see GameTextures.Darken; what a plugin brings goes to the game as it is.
    static float Sun(Mat m) => m == Mat.Wood || m == Mat.RoofMetal || m == Mat.RoofDark ? 1 / .8f : Array.IndexOf(Skins.Plain, m) >= 0 ? 1 / .65f : 1 / .6f;

    public static void Dress(Material[] m, Recipe r)
    {
        if (r.Colors.Count + r.Skins.Count == 0) return; var made = Skins.Make(r, Own); if (r.Classic) foreach (GamePicture p in GameTextures.Classic) made[p.Name] = p;
        foreach (var e in r.Colors) if (Array.IndexOf(Skins.Plain, e.Key) >= 0 || Array.IndexOf(Skins.Paints, e.Key) >= 0)
            {
                Material o = m[(int)e.Key]; var c = new Vector3(Skins.Lin(e.Value.Rgb.X), Skins.Lin(e.Value.Rgb.Y), Skins.Lin(e.Value.Rgb.Z)) * Sun(e.Key);
                m[(int)e.Key] = new Material { Base = Vector3.Min(c, new Vector3(.95f)), Rough = e.Value.Smooth is float s ? MathF.Max(.05f, 1 - s) : o.T != null ? .45f : o.Rough, Metal = e.Value.Metal ?? o.Metal, Thin = o.Thin };
            }
        foreach (Mat k in Skins.WithOwn)
        {
            string n = k.ToString(); if (!made.TryGetValue(n + ".c", out var c)) continue; Tex o = m[(int)k].T ?? m[(int)Mat.Panel].T; byte[] px = c.Pixels(); r.Skins.TryGetValue(k, out Skin skin); float sun = Sun(k);
            var t = new Tex { W = c.W, H = c.H, SU = skin?.Size.X ?? r.Tiles?[GameMaterials.GroupOf(k)]?.X ?? o.SU, SV = skin?.Size.Y ?? r.Tiles?[GameMaterials.GroupOf(k)]?.Y ?? o.SV, Color = new Vector4[c.W * c.H], Nrm = new Vector4[c.W * c.H] };
            made.TryGetValue(n + ".n", out var nm); byte[] np = nm?.Pixels(); Png mask = skin?.Mask?.Open(Skins.Kind.Plain); if (mask != null && skin.RoughMetal) for (int q = 0; q < mask.Rgba.Length; q += 4) { byte ro = mask.Rgba[q + 1], me = mask.Rgba[q + 2]; mask.Rgba[q] = (byte)(me * skin.Metal); mask.Rgba[q + 3] = (byte)(255 - ro * (1 - skin.Smooth)); }
            made.TryGetValue(n + ".m", out var mm); byte[] mp = mask == null && mm != null ? mm.Pixels() : null; bool wide = mp != null && mm.W > 4;
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                int i = y * c.W + x; int At(int w, int h) => y * h / c.H * w + x * w / c.W; int was = At(o.W, o.H);
                float rough = mask != null ? 1 - mask.Rgba[At(mask.W, mask.H) * 4 + 3] / 255f : mp != null ? 1 - mp[wide ? At(mm.W, mm.H) * 4 + 3 : 3] / 255f : o.Color[was].W, metal = mask != null ? mask.Rgba[At(mask.W, mask.H) * 4] / 255f : mp != null ? mp[wide ? At(mm.W, mm.H) * 4 : 0] / 255f : o.Nrm[was].Z;
                t.Color[i] = new Vector4(MathF.Min(.95f, Skins.Lin(px[i * 4] / 255f) * sun), MathF.Min(.95f, Skins.Lin(px[i * 4 + 1] / 255f) * sun), MathF.Min(.95f, Skins.Lin(px[i * 4 + 2] / 255f) * sun), Math.Clamp(rough, .03f, 1));
                if (np == null) t.Nrm[i] = o.Nrm[was] with { Z = metal };
                else { int j = At(nm.W, nm.H) * 4; float nx = np[j] / 127.5f - 1, ny = np[j + 1] / 127.5f - 1, nz = MathF.Max(.2f, np[j + 2] / 127.5f - 1); t.Nrm[i] = new Vector4(nx / nz, ny / nz, metal, 0); }
            }
            m[(int)k] = new Material { T = t };
        }
    }
}
