using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// How the generator's materials become game materials: tiling textures keep their own material, every plain
    /// colour shares one small palette picture, so the whole station needs twelve draw calls at most.
    /// </summary>
    public static class GameMaterials
    {
        // Led, Soft and Print must stay first in their models: their light is bound to material index 0 in every LOD.
        public static readonly string[] Groups = { "Led", "Palette", "Concrete", "Coping", "Paver", "Tactile", "Wood", "RoofMetal", "StairTread", "FloorTile", "Sign", "Glass", "Name", "Soft", "Facade", "Print", "Own", "Own2", "Own3", "Own4" };
        public const int Led = 0, Palette = 1, Sign = 10, Glass = 11, Name = 12, Soft = 13, Facade = 14, Print = 15, Own = 16;
        /// <summary>So many every station has; Own only those with models out of a plugin.</summary>
        public const int Usual = 16;
        public const int PaletteCells = 8;

        /// <summary>
        /// The game draws at most 16 pieces per model, counted as materials times detail levels, and silently drops
        /// the rest (RequiredBatchesSystem, "Too many batches in group"). In a building it adds one piece of its own per
        /// detail level (the base), so a model may have four materials; with a fifth the station names were missing near by (up to 0.4.1).
        /// </summary>
        public const int MaxPieces = 16;
        public static readonly int[][] Models = { new[] { Led, Palette, Sign, Glass }, new[] { 2, 3, 4, 5 }, new[] { 6, 7, 8, 9 }, new[] { Soft, Name }, new[] { Print, Facade } };
        /// <summary>As many pictures of its own can a look bring for its models.</summary>
        public const int MostOwn = 4;
        public static bool IsOwn(Mat m) => m == Mat.Own || m >= Mat.Own2 && m <= Mat.Own4;
        /// <summary>The same for a look with so many pictures of its own: there is room for two in each of the last models.</summary>
        public static int[][] ModelsFor(int own)
        {
            if (own == 0) return Models; var r = (int[][])Models.Clone(); r[3] = own == 1 ? new[] { Soft, Name, Own } : new[] { Soft, Name, Own, Own + 1 };
            if (own > 2) r[4] = own == 3 ? new[] { Print, Facade, Own + 2 } : new[] { Print, Facade, Own + 2, Own + 3 }; return r;
        }

        public static int GroupOf(Mat m)
        {
            if (Strips.Is(m)) return Soft; if (Trims.Is(m)) return Facade;
            switch (m)
            {
                case Mat.LedWarm: case Mat.LedWhite: return Led;
                case Mat.LedSoft: case Mat.PaneLit: return Soft;
                case Mat.Concrete: return 2;
                case Mat.Coping: return 3;
                case Mat.Paver: return 4;
                case Mat.Tactile: return 5;
                case Mat.Wood: return 6;
                case Mat.RoofMetal: case Mat.RoofDark: return 7;      // a station has one or the other
                case Mat.StairTread: return 8;
                case Mat.FloorTile: return 9;
                case Mat.Sign: return Sign;
                case Mat.Glass: return Glass;
                case Mat.Name: return Name;
                case Mat.Print: return Print;
                case Mat.Own: return Own;
                case Mat.Own2: case Mat.Own3: case Mat.Own4: return Own + 1 + (m - Mat.Own2);
                default: return Palette;
            }
        }

        /// <summary>Metres one repeat of the texture covers.</summary>
        public static Vector2 Tile(int group)
        {
            switch (group)
            {
                case 2: return new Vector2(8f, 8f);
                case 3: return new Vector2(2f, 8f);
                case 4: return new Vector2(4.8f, 4.8f);
                case 5: return new Vector2(1.2f, 4.8f);
                case 6: return new Vector2(1.2f, 4.8f);
                case 7: return new Vector2(7.2f, 7.2f);
                case 8: return new Vector2(2.4f, 2.4f);
                case 9: return new Vector2(2.4f, 2.4f);
                default: return Vector2.One;
            }
        }

        /// <summary>The same for a picture out of a plugin that does not say how large it is. That is what the program's own were up to 0.99.0; a plugin must not change with them.</summary>
        public static Vector2 PluginTile(int group)
        {
            switch (group)
            {
                case 2: return new Vector2(4f, 4f);
                case 3: return new Vector2(2f, 2f);
                case 4: return new Vector2(2.4f, 2.4f);
                case 5: return new Vector2(1.2f, 1.2f);
                case 7: return new Vector2(1.8f, 3.6f);
                case 8: return new Vector2(1.2f, 1.2f);
                default: return Tile(group);
            }
        }

        /// <summary>How strong what faces the street is beside a line of light under a ceiling: about like the boards of other makers' buildings. A lit window is weaker still.</summary>
        public const float SoftLight = 0.09f, Window = 0.12f;
        /// <summary>Where a point is in its picture: the two plain cells (boards, windows) in the lowest lines, above them the bands of Strips.</summary>
        public static Vector2 SoftUV(Mat m, Vector2 uv) => Strips.Is(m) ? Strips.UV(m, uv) : new Vector2(m == Mat.PaneLit ? 0.75f : 0.25f, Strips.Cells * 0.5f / Strips.Lines);

        public static Vector2 PaletteUV(Mat m) => new Vector2(((int)m % PaletteCells + 0.5f) / PaletteCells, ((int)m / PaletteCells + 0.5f) / PaletteCells);
    }

    /// <summary>One material's part of a model: shared vertices with tangents, ready to upload.</summary>
    public sealed class GamePart
    {
        public int Group;
        /// <summary>The name of its pictures, when it is not that of the group.</summary>
        public string Look;
        public Vector3[] P, N; public Vector4[] T; public Vector2[] UV; public int[] Index;
        /// <summary>How many of them there are; known even when they lie in a file and are not here.</summary>
        public int Points { get => P?.Length ?? _points; set => _points = value; }
        public int Corners { get => Index?.Length ?? _corners; set => _corners = value; }
        int _points, _corners;
        /// <summary>The game has the model now; only how large it is stays. With many stations the models themselves were gigabytes.</summary>
        public void Forget() { _points = Points; _corners = Corners; P = N = null; T = null; UV = null; Index = null; }
    }

    public sealed class GameModel
    {
        public readonly List<GamePart> Parts = new List<GamePart>();
        public Vector3 Min, Max; public float Area; public int Vertices, Indices;

        struct Key : IEquatable<Key>
        {
            public int X, Y, Z, NX, NY, NZ, U, V;
            public bool Equals(Key o) => X == o.X && Y == o.Y && Z == o.Z && NX == o.NX && NY == o.NY && NZ == o.NZ && U == o.U && V == o.V;
            public override bool Equals(object o) => o is Key k && Equals(k);
            public override int GetHashCode() { unchecked { int h = X; h = h * 397 ^ Y; h = h * 397 ^ Z; h = h * 397 ^ NX; h = h * 397 ^ NY; h = h * 397 ^ NZ; h = h * 397 ^ U; return h * 397 ^ V; } }
        }

        /// <summary>The lists From works in, see Workroom.</summary>
        internal sealed class Scratch
        {
            internal readonly List<int>[] Tris = new List<int>[GameMaterials.Groups.Length];
            internal readonly object Map = new Dictionary<Key, int>();
            internal readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>(), Tu = new List<Vector3>(), Tv = new List<Vector3>(); internal readonly List<Vector2> UV = new List<Vector2>(); internal readonly List<int> Index = new List<int>();
        }

        static int R(float v, float s) => (int)MathF.Round(v * s);

        /// <summary>Sums per material, to compare what the game's runtime made with what .NET makes (they differed once, see HangingSign).</summary>
        public string Fingerprint()
        {
            var s = new System.Text.StringBuilder();
            foreach (GamePart p in Parts)
            {
                double a = 0, u = 0;
                for (int i = 0; i < p.P.Length; i++) { a += Math.Abs(p.P[i].X) + Math.Abs(p.P[i].Y) + Math.Abs(p.P[i].Z); u += Math.Abs(p.UV[i].X) + Math.Abs(p.UV[i].Y); }
                s.Append(GameMaterials.Groups[p.Group]).Append(' ').Append(p.P.Length).Append('/').Append(a.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append('/').Append(u.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append("  ");
            }
            return s.ToString();
        }

        /// <summary>A millimetre in the ballast for a material this station does not use (a recipe may replace it): the game wants the same materials in every model and level.</summary>
        static GamePart Speck(int group)
        {
            const float y = -0.2f, d = 0.001f; var t = new Vector4(1f, 0f, 0f, 1f);
            return new GamePart { Group = group, P = new[] { new Vector3(0f, y, 0f), new Vector3(0f, y, d), new Vector3(d, y, 0f) }, N = new[] { Vector3.UnitY, Vector3.UnitY, Vector3.UnitY }, T = new[] { t, t, t }, UV = new[] { Vector2.Zero, Vector2.UnitY, Vector2.UnitX }, Index = new[] { 0, 1, 2 } };
        }

        /// <summary>Changes the mesh too, see Scatter.</summary>
        public static GameModel From(Mesh m, Recipe look = null, int lod = 0, Workroom room = null)
        {
            Scatter.Apply(m, look, lod); Vector2?[] tiles = look?.Tiles; int own = look?.Own ?? 0;
            var g = new GameModel { Min = new Vector3(float.MaxValue), Max = new Vector3(float.MinValue) };
            int n = GameMaterials.Usual + own;
            Scratch s = room?.Parts ?? new Scratch(); List<int>[] tris = s.Tris; foreach (List<int> t in tris) t?.Clear();
            for (int i = 0; i < m.Triangles; i++) if (GameMaterials.GroupOf(m.M[i]) >= n) m.M[i] = Mat.Panel;      // the plugin's picture could not be used
            for (int i = 0; i < m.Triangles; i++) { int k = GameMaterials.GroupOf(m.M[i]); (tris[k] ??= new List<int>()).Add(i); }
            for (int k = 0; k < n; k++)
            {
                if (tris[k] == null || tris[k].Count == 0) { g.Parts.Add(Speck(k)); continue; }
                Vector2 tile = tiles?[k] ?? GameMaterials.Tile(k);
                var map = (Dictionary<Key, int>)s.Map; List<Vector3> p = s.P, nr = s.N, tu = s.Tu, tv = s.Tv; List<Vector2> uv = s.UV; List<int> ix = s.Index;
                map.Clear(); p.Clear(); nr.Clear(); tu.Clear(); tv.Clear(); uv.Clear(); ix.Clear();
                var c = new int[3]; var q = new Vtx[3];
                foreach (int t in tris[k])
                {
                    for (int j = 0; j < 3; j++) { q[j] = m.V[t * 3 + j]; q[j].UV = k == GameMaterials.Palette ? GameMaterials.PaletteUV(m.M[t]) : k == GameMaterials.Soft ? GameMaterials.SoftUV(m.M[t], q[j].UV) : k == GameMaterials.Facade ? Trims.UV(m.M[t], q[j].UV) : q[j].UV / tile; }
                    Vector3 e1 = q[1].P - q[0].P, e2 = q[2].P - q[0].P; g.Area += Vector3.Cross(e1, e2).Length() * 0.5f;
                    Vector2 d1 = q[1].UV - q[0].UV, d2 = q[2].UV - q[0].UV; float det = d1.X * d2.Y - d2.X * d1.Y; Vector3 du = default, dv = default;
                    if (MathF.Abs(det) > 1e-12f) { du = (e1 * d2.Y - e2 * d1.Y) / det; dv = (e2 * d1.X - e1 * d2.X) / det; }
                    // mirrored and unmirrored sides must not share tangents
                    int side = Vector3.Dot(Vector3.Cross(q[0].N, du), dv) < 0f ? 1 : 0;
                    for (int j = 0; j < 3; j++)
                    {
                        Vtx v = q[j];
                        var key = new Key { X = R(v.P.X, 5000f), Y = R(v.P.Y, 5000f), Z = R(v.P.Z, 5000f), NX = R(v.N.X, 500f), NY = R(v.N.Y, 500f), NZ = R(v.N.Z, 500f), U = R(v.UV.X, 4096f) * 2 + side, V = R(v.UV.Y, 4096f) };
                        if (!map.TryGetValue(key, out int id)) { id = p.Count; map.Add(key, id); p.Add(v.P); nr.Add(v.N); uv.Add(v.UV); tu.Add(default); tv.Add(default); g.Min = Vector3.Min(g.Min, v.P); g.Max = Vector3.Max(g.Max, v.P); }
                        c[j] = id;
                    }
                    if (c[0] == c[1] || c[1] == c[2] || c[0] == c[2]) continue;
                    for (int j = 0; j < 3; j++) { ix.Add(c[j]); tu[c[j]] += du; tv[c[j]] += dv; }
                }
                if (ix.Count == 0) { g.Parts.Add(Speck(k)); continue; }
                var tan = new Vector4[p.Count];
                for (int i = 0; i < tan.Length; i++)
                {
                    Vector3 a = nr[i], t = tu[i] - a * Vector3.Dot(a, tu[i]);
                    if (t.LengthSquared() < 1e-12f) { t = MathF.Abs(a.Y) < 0.9f ? Vector3.Cross(Vector3.UnitY, a) : Vector3.Cross(a, Vector3.UnitZ); }
                    t = Vector3.Normalize(t);
                    tan[i] = new Vector4(t, Vector3.Dot(Vector3.Cross(a, t), tv[i]) < 0f ? -1f : 1f);
                }
                g.Parts.Add(new GamePart { Group = k, Look = m.M[tris[k][0]].ToString(), P = p.ToArray(), N = nr.ToArray(), T = tan, UV = uv.ToArray(), Index = ix.ToArray() });
                g.Vertices += p.Count; g.Indices += ix.Count;
            }
            return g;
        }
    }
}
