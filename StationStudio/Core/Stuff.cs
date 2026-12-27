using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>A picture of a plugin: a file, or a part of a model's file.</summary>
    public sealed class Shot
    {
        public string Name, File; public byte[] Data;
        /// <summary>At most so many pixels wide and high; larger ones are made smaller.</summary>
        public const int Most = 2048;

        /// <summary>Throws when it is no picture this can read.</summary>
        public void Check() { try { if (File != null) Png.Look(File); else Png.Look(Data); } catch (InvalidDataException e) { throw new InvalidDataException($"\"{Name}\": {e.Message}"); } }

        /// <summary>Width and height as the graphics card wants them.</summary>
        public Png Open(Skins.Kind kind)
        {
            try { Png p = File != null ? Png.Read(File) : Png.Read(Data); p.Fit(kind == Skins.Kind.Color ? Most : Most / 2, kind); return p; } catch (InvalidDataException e) { throw new InvalidDataException($"\"{Name}\": {e.Message}"); }
        }

        internal bool Same(Shot o) => o != null && (File != null ? File == o.File : o.Data != null && Data.AsSpan().SequenceEqual(o.Data));
    }

    /// <summary>What a model's file says of one of its materials. The numbers are those of glTF: the colour as light, metal and rough from 0 to 1.</summary>
    public sealed class Stuff
    {
        public string Name = ""; public Vector4 Color = Vector4.One; public float Metal = 1f, Rough = 1f; public Vector3 Glow; public bool Clear;
        /// <summary>Rough and metal are in the green and the blue of their picture.</summary>
        public Shot Picture, Relief, RoughMetal;
        public bool Uv;
        /// <summary>The name of its model's file, without the ending.</summary>
        public string Model = "";
    }

    /// <summary>
    /// Decides what the materials of a look's models are in the game. One with the name of a material of the program is that. Of the others, one with a
    /// picture becomes one of the look's own pictures, and one without a plain colour, glass or a light, as the file says. So a model that was made for
    /// something else can be used as it is.
    /// </summary>
    public sealed class Painter
    {
        static readonly Mat[] s_Known = StationStudio.Skins.Plain.Concat(StationStudio.Skins.Patterns).Concat(new[] { Mat.Glass, Mat.LedWarm, Mat.LedWhite, Mat.Pane, Mat.PaneLit }).ToArray();
        static readonly Mat[] s_Own = { Mat.Own, Mat.Own2, Mat.Own3, Mat.Own4 };

        public readonly Dictionary<Mat, Skin> Skins = new Dictionary<Mat, Skin>();
        public readonly Dictionary<Mat, Shade> Shades = new Dictionary<Mat, Shade>();
        readonly Dictionary<string, Skin> _said; readonly Func<string, Shot> _find;
        readonly List<(Stuff Of, Mat Is)> _done = new List<(Stuff, Mat)>(); readonly Dictionary<string, Mat> _bySaid = new Dictionary<string, Mat>(); readonly List<string> _names = new List<string>();

        /// <summary>said: pictures by the name of the material ("own" of the look); find: the picture of the plugin with this file name, or null.</summary>
        public Painter(Dictionary<string, Skin> said, Func<string, Shot> find) { _said = said; _find = find; }

        public Mat For(Stuff s)
        {
            string n = s.Name; if (n.Length > 0 && !char.IsDigit(n[0]) && Enum.TryParse(n, out Mat known) && Array.IndexOf(s_Known, known) >= 0) return known;
            if (_said.TryGetValue(n, out Skin said)) { Needs(s); if (!_bySaid.TryGetValue(n, out Mat m)) _bySaid[n] = m = Next(n, said); return m; }
            foreach (var d in _done) if (Same(d.Of, s)) return d.Is;
            Mat r = New(s); _done.Add((s, r)); bool picture = Array.IndexOf(s_Own, r) >= 0;
            Said.Add($"the material \"{(n.Length == 0 ? "(without a name)" : n)}\" is " + (r == Mat.Glass ? "the glass of the station" : r == Mat.LedWarm || r == Mat.LedWhite ? "a light" : picture ? $"the picture \"{Skins[r].Color.Name}\"" : "the plain color #" + string.Concat(new[] { Shades[r].Rgb.X, Shades[r].Rgb.Y, Shades[r].Rgb.Z }.Select(v => ((int)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f)).ToString("x2")))));
            return r;
        }

        /// <summary>What became of materials whose names say nothing, a line each.</summary>
        public readonly List<string> Said = new List<string>();
        /// <summary>What "own" says of materials that are in no model.</summary>
        public IEnumerable<string> Unused => _said.Keys.Where(k => !_bySaid.ContainsKey(k));

        static bool Same(Stuff a, Stuff b) => a.Name == b.Name && (a.Color - b.Color).Length() < 0.004f && a.Clear == b.Clear && MathF.Abs(a.Metal - b.Metal) + MathF.Abs(a.Rough - b.Rough) < 0.01f && (a.Picture == null ? b.Picture == null : a.Picture.Same(b.Picture));

        static void Needs(Stuff s) { if (!s.Uv) throw new InvalidDataException($"faces with the material \"{s.Name}\", which has a picture, need UV coordinates"); }

        Mat Next(string n, Skin skin)
        {
            _names.Add(n); if (_names.Count > s_Own.Length) throw new InvalidDataException($"the models bring more than {s_Own.Length} materials with pictures ({string.Join(", ", _names)}); put them together on fewer pictures, or give some of them a plain color or the name of a material of Station Maker");
            Mat m = s_Own[_names.Count - 1]; skin.Size = Vector2.One; Skins[m] = skin; return m;
        }

        Mat New(Stuff s)
        {
            Shot color = s.Picture; Skin skin = null; Vector4 c = s.Color;
            if (color != null) skin = new Skin { Color = color, Normal = s.Relief, Mask = s.RoughMetal, RoughMetal = s.RoughMetal != null, Smooth = 1f - s.Rough, Metal = s.Metal, Tint = new Vector3(c.X, c.Y, c.Z) };
            // the files the game's own editor takes, with the names it wants
            else foreach (string n in new[] { s.Name, s.Model + "_" + s.Name, s.Uv ? s.Model : "" })
                if (n.Length > 0 && _find(n + "_BaseColor.png") is Shot found) { skin = new Skin { Color = found, Normal = _find(n + "_Normal.png"), Mask = _find(n + "_MaskMap.png"), Smooth = 0.3f }; break; }
            if (skin != null) { Needs(s); skin.Color.Check(); skin.Normal?.Check(); skin.Mask?.Check(); return Next(s.Name, skin); }
            if (s.Clear && c.W < 0.95f) return Mat.Glass;
            if (MathF.Max(s.Glow.X, MathF.Max(s.Glow.Y, s.Glow.Z)) > 0.2f) return s.Glow.X > s.Glow.Z * 1.15f ? Mat.LedWarm : Mat.LedWhite;
            var shade = new Shade { Rgb = new Vector3(StationStudio.Skins.Srgb(c.X), StationStudio.Skins.Srgb(c.Y), StationStudio.Skins.Srgb(c.Z)), Smooth = 1f - s.Rough, Metal = s.Metal };
            if (Shades.Count < StationStudio.Skins.Paints.Length) { Mat m = StationStudio.Skins.Paints[Shades.Count]; Shades[m] = shade; return m; }
            return Shades.OrderBy(o => (o.Value.Rgb - shade.Rgb).LengthSquared()).First().Key;      // no more room: the one most like it
        }
    }
}
