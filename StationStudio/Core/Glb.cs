using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace StationStudio
{
    /// <summary>
    /// A model out of a file .glb (glTF 2.0, as Blender and others write it): only what stands still, triangles with their materials.
    /// In Blender's words: X = across the platform, Y = along the track, Z = up; the same as x, z and y here.
    /// What its materials are in the game, a Painter says, see With.
    /// </summary>
    public sealed class Glb
    {
        public readonly List<Vtx> V = new List<Vtx>();      // three per triangle
        /// <summary>For each triangle its material: in the file, by its number in Stuffs, and in the game.</summary>
        public readonly List<int> S = new List<int>(); public readonly List<Mat> M = new List<Mat>();
        public readonly List<Stuff> Stuffs = new List<Stuff>();
        /// <summary>Under faces of LedWarm and LedWhite that look down.</summary>
        public readonly List<Lamp> Lamps = new List<Lamp>();
        public Vector3 Min = new Vector3(float.MaxValue), Max = new Vector3(float.MinValue);
        public int Triangles => S.Count;

        const int Most = 100000;

        byte[] _bin; List<object> _accessors, _views, _materials, _meshes, _nodes, _images, _textures; readonly Dictionary<int, int> _stuffOf = new Dictionary<int, int>(); readonly Dictionary<int, Shot> _shots = new Dictionary<int, Shot>();

        Glb() { }

        /// <summary>The same with its materials as this painter wants them.</summary>
        public Glb With(Painter p)
        {
            var g = new Glb { Min = Min, Max = Max }; g.V.AddRange(V); g.S.AddRange(S); g.Stuffs.AddRange(Stuffs); var of = new Mat[Stuffs.Count]; var used = new bool[Stuffs.Count]; foreach (int s in S) used[s] = true;
            for (int i = 0; i < of.Length; i++) if (used[i]) { of[i] = p.For(Stuffs[i]); if (of[i] == Mat.RoofDark) of[i] = Mat.RoofMetal; }      // a station has one kind of roof; which one, the look says
            foreach (int s in S) g.M.Add(of[s]); g.FindLamps(); return g;
        }

        /// <summary>Turned by so many quarters, against the clock when seen from above.</summary>
        public Glb Turned(int quarters)
        {
            quarters = (quarters % 4 + 4) % 4; if (quarters == 0) return this; var g = new Glb(); g.S.AddRange(S); g.Stuffs.AddRange(Stuffs);
            Vector3 T(Vector3 v) => quarters == 1 ? new Vector3(-v.Z, v.Y, v.X) : quarters == 2 ? new Vector3(-v.X, v.Y, -v.Z) : new Vector3(v.Z, v.Y, -v.X);
            foreach (Vtx v in V) g.V.Add(new Vtx { P = T(v.P), N = T(v.N), UV = v.UV }); g.Measure(); return g;
        }

        /// <summary>The same shape with fewer triangles, about so many; see Fewer.</summary>
        public Glb Simpler(int triangles)
        {
            if (Triangles <= triangles) return this; var g = new Glb(); g.Stuffs.AddRange(Stuffs); Fewer.Make(V, S, triangles, g.V, g.S); g.Measure(); return g;
        }

        void Measure() { Min = new Vector3(float.MaxValue); Max = new Vector3(float.MinValue); foreach (Vtx v in V) { Min = Vector3.Min(Min, v.P); Max = Vector3.Max(Max, v.P); } }

        public static Glb Read(string file)
        {
            try { return new Glb(File.ReadAllBytes(file), Path.GetFileNameWithoutExtension(file)); }
            catch (InvalidDataException) { throw; }
            catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is InvalidCastException || e is KeyNotFoundException || e is OverflowException || e is NullReferenceException) { throw new InvalidDataException("the model is damaged"); }
        }

        readonly string _name;
        Glb(byte[] b, string name)
        {
            _name = name;
            if (b.Length < 20 || BitConverter.ToUInt32(b, 0) != 0x46546C67) throw new InvalidDataException("not a .glb model"); if (BitConverter.ToUInt32(b, 4) != 2) throw new InvalidDataException("not glTF 2.0");
            Dictionary<string, object> root = null;
            for (long at = 12; at + 8 <= b.Length;)
            {
                uint n = BitConverter.ToUInt32(b, (int)at), kind = BitConverter.ToUInt32(b, (int)at + 4); if (n > b.Length - at - 8) throw new InvalidDataException("the model is cut off");
                if (kind == 0x4E4F534A && root == null && n > 16 * 1048576) throw new InvalidDataException("the model is described at too great a length"); if (kind == 0x4E4F534A && root == null) root = Json.Read(Encoding.UTF8.GetString(b, (int)at + 8, (int)n).TrimEnd('\0', ' ')) as Dictionary<string, object>;
                else if (kind == 0x004E4942 && _bin == null) { _bin = new byte[n]; Buffer.BlockCopy(b, (int)at + 8, _bin, 0, (int)n); }
                at += 8 + n;
            }
            if (root == null || _bin == null) throw new InvalidDataException("the model is cut off");
            if (root.TryGetValue("extensionsRequired", out object need) && need is List<object> list && list.Count > 0) throw new InvalidDataException($"the model needs \"{list[0]}\"; export it without compression and extensions");
            _accessors = List(root, "accessors"); _views = List(root, "bufferViews"); _materials = List(root, "materials"); _meshes = List(root, "meshes"); _nodes = List(root, "nodes"); _images = List(root, "images"); _textures = List(root, "textures");
            var scenes = List(root, "scenes"); if (scenes.Count == 0) throw new InvalidDataException("the model has no scene");
            foreach (object n in List(Dict(scenes[Whole(root, "scene", 0)]), "nodes")) Node(Convert.ToInt32(n), Matrix4x4.Identity, 0);
            if (S.Count == 0) throw new InvalidDataException("there is nothing in the model");
            foreach (Vtx v in V) { if (!(MathF.Abs(v.P.X) < 1000f) || !(MathF.Abs(v.P.Y) < 1000f) || !(MathF.Abs(v.P.Z) < 1000f)) throw new InvalidDataException("the model is damaged"); }
            Measure(); _bin = null; _accessors = _views = _materials = _meshes = _nodes = _images = _textures = null;
        }

        static Dictionary<string, object> Dict(object o) => o as Dictionary<string, object> ?? throw new InvalidDataException("the model is damaged");
        static List<object> List(Dictionary<string, object> d, string k) => d.TryGetValue(k, out object v) ? v as List<object> ?? throw new InvalidDataException("the model is damaged") : new List<object>();
        static int Whole(Dictionary<string, object> d, string k, int otherwise) => d.TryGetValue(k, out object v) ? checked((int)(double)v) : otherwise;
        static float[] Floats(Dictionary<string, object> d, string k) => d.TryGetValue(k, out object v) ? ((List<object>)v).Select(x => (float)(double)x).ToArray() : null;

        readonly HashSet<int> _seen = new HashSet<int>(); int _read;
        void Node(int i, Matrix4x4 up, int depth)
        {
            if (depth > 50 || !_seen.Add(i)) throw new InvalidDataException("the model is damaged"); /* they are a tree */ var n = Dict(_nodes[i]); Matrix4x4 own = Matrix4x4.Identity; float[] m = Floats(n, "matrix");
            if (m != null) own = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
            else
            {
                float[] t = Floats(n, "translation"), r = Floats(n, "rotation"), s = Floats(n, "scale");
                if (s != null) own *= Matrix4x4.CreateScale(s[0], s[1], s[2]); if (r != null) own *= Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3])); if (t != null) own *= Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
            }
            own *= up; int mesh = Whole(n, "mesh", -1); if (mesh >= 0) foreach (object p in List(Dict(_meshes[mesh]), "primitives")) Faces(Dict(p), own);
            foreach (object c in List(n, "children")) Node(Convert.ToInt32(c), own, depth + 1);
        }

        void Faces(Dictionary<string, object> p, Matrix4x4 at)
        {
            if (Whole(p, "mode", 4) != 4) return;     // loose edges and points
            int k = Whole(p, "material", -1); if (!_stuffOf.TryGetValue(k, out int stuff)) { _stuffOf[k] = stuff = Stuffs.Count; Stuffs.Add(k < 0 ? new Stuff { Color = new Vector4(0.6f, 0.6f, 0.6f, 1f), Metal = 0f, Rough = 0.7f } : ReadStuff(Dict(_materials[k]))); }
            var a = Dict(p["attributes"]); float[] pos = Numbers(Whole(a, "POSITION", -1), 3), nor = a.ContainsKey("NORMAL") ? Numbers(Whole(a, "NORMAL", -1), 3) : null, uv = a.ContainsKey("TEXCOORD_0") ? Numbers(Whole(a, "TEXCOORD_0", -1), 2) : null;
            if (uv != null) Stuffs[stuff].Uv = true;
            int count = pos.Length / 3; int[] ix = p.ContainsKey("indices") ? Array.ConvertAll(Numbers(Whole(p, "indices", -1), 1), v => (int)v) : Enumerable.Range(0, count).ToArray();
            _read = checked(_read + ix.Length / 3 + 1); if (_read > Most) throw new InvalidDataException("the model has far too many triangles"); Matrix4x4 turn = Matrix4x4.Invert(at, out Matrix4x4 back) ? Matrix4x4.Transpose(back) : at;
            Vector3 P(int i) { var v = Vector3.Transform(new Vector3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]), at); return new Vector3(v.X, v.Y, -v.Z); }
            Vector3 N(int i) { var v = Vector3.TransformNormal(new Vector3(nor[i * 3], nor[i * 3 + 1], nor[i * 3 + 2]), turn); v = new Vector3(v.X, v.Y, -v.Z); return v.LengthSquared() > 1e-12f ? Vector3.Normalize(v) : Vector3.UnitY; }
            bool flip = at.GetDeterminant() < 0f;
            for (int i = 0; i + 2 < ix.Length; i += 3)
            {
                Vector3 p0 = P(ix[i]), p1 = P(ix[i + 1]), p2 = P(ix[i + 2]), g = Vector3.Cross(p2 - p0, p1 - p0); if (g.LengthSquared() < 1e-14f) continue; g = Vector3.Normalize(flip ? -g : g);
                for (int j = 0; j < 3; j++) { int q = ix[i + j]; V.Add(new Vtx { P = j == 0 ? p0 : j == 1 ? p1 : p2, N = nor != null ? N(q) : g, UV = uv != null ? new Vector2(uv[q * 2], 1f - uv[q * 2 + 1]) : Vector2.Zero }); }
                S.Add(stuff);
            }
        }

        Stuff ReadStuff(Dictionary<string, object> m)
        {
            string name = m.TryGetValue("name", out object w) ? w as string ?? "" : ""; int dot = name.LastIndexOf('.'); if (dot > 0 && name.Length > dot + 1 && name.Skip(dot + 1).All(char.IsDigit)) name = name.Substring(0, dot);      // Blender's "Wood.001"
            var s = new Stuff { Name = name, Model = _name }; float[] glow = Floats(m, "emissiveFactor"); float strong = 1f; s.Clear = m.TryGetValue("alphaMode", out object mode) && mode as string == "BLEND";
            if (m.TryGetValue("extensions", out object x) && x is Dictionary<string, object> more && more.TryGetValue("KHR_materials_emissive_strength", out object e) && e is Dictionary<string, object> es && es.TryGetValue("emissiveStrength", out object n) && n is double d) strong = (float)d;
            if (glow != null && glow.Length == 3) s.Glow = new Vector3(glow[0], glow[1], glow[2]) * strong; if (m.ContainsKey("normalTexture")) s.Relief = ShotOf(Dict(m["normalTexture"]), name + ", relief");
            bool through = m.TryGetValue("extensions", out object x1) && x1 is Dictionary<string, object> also && also.TryGetValue("KHR_materials_transmission", out object tr) && tr is Dictionary<string, object> td && td.TryGetValue("transmissionFactor", out object tf) && tf is double tv && tv > 0.3;
            if (through) { s.Clear = true; s.Color = new Vector4(1f, 1f, 1f, 0.3f); }
            if (!m.TryGetValue("pbrMetallicRoughness", out object pbr)) return s; var b = Dict(pbr); float[] c = Floats(b, "baseColorFactor"); if (c != null && c.Length == 4) s.Color = new Vector4(c[0], c[1], c[2], through ? MathF.Min(c[3], 0.3f) : c[3]);
            if (b.TryGetValue("metallicFactor", out object me)) s.Metal = (float)(double)me; if (b.TryGetValue("roughnessFactor", out object ro)) s.Rough = (float)(double)ro;
            if (b.ContainsKey("baseColorTexture")) s.Picture = ShotOf(Dict(b["baseColorTexture"]), name + ", colour"); if (b.ContainsKey("metallicRoughnessTexture")) s.RoughMetal = ShotOf(Dict(b["metallicRoughnessTexture"]), name + ", rough and metal"); return s;
        }

        Shot ShotOf(Dictionary<string, object> of, string what)
        {
            int i = Whole(Dict(_textures[Whole(of, "index", 0)]), "source", -1); if (i < 0) return null; if (_shots.TryGetValue(i, out Shot had)) return had; var image = Dict(_images[i]); int v = Whole(image, "bufferView", -1);
            if (v < 0) throw new InvalidDataException($"the picture of the material \"{what}\" is not in the model's file"); var view = Dict(_views[v]); int at = Whole(view, "byteOffset", 0), n = Whole(view, "byteLength", 0); if (at < 0 || n < 0 || (long)at + n > _bin.Length) throw new InvalidDataException("the model is damaged");
            var data = new byte[n]; Buffer.BlockCopy(_bin, at, data, 0, n); return _shots[i] = new Shot { Name = what, Data = data };
        }

        float[] Numbers(int i, int wide)
        {
            var a = Dict(_accessors[i]); string type = (string)a["type"]; int has = type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : 0; if (has != wide) throw new InvalidDataException("the model is damaged");
            if (a.ContainsKey("sparse") || !a.ContainsKey("bufferView")) throw new InvalidDataException("the model stores numbers in a way that is not known here");
            int kind = Whole(a, "componentType", 0), size = kind == 5126 || kind == 5125 ? 4 : kind == 5123 || kind == 5122 ? 2 : kind == 5121 || kind == 5120 ? 1 : throw new InvalidDataException("the model is damaged"), n = Whole(a, "count", 0); bool norm = a.TryGetValue("normalized", out object v) && v is bool t && t;
            var view = Dict(_views[Whole(a, "bufferView", 0)]); if (Whole(view, "buffer", 0) != 0) throw new InvalidDataException("the model must be one file");
            int step = Whole(view, "byteStride", size * wide), at = Whole(view, "byteOffset", 0) + Whole(a, "byteOffset", 0); if (n < 0 || n > Most * 3 || at < 0 || step < 0 || n > 0 && (long)at + (long)step * (n - 1) + size * wide > _bin.Length) throw new InvalidDataException("the model is damaged");
            var r = new float[n * wide];
            for (int k = 0; k < n; k++) for (int j = 0; j < wide; j++)
            {
                int o = at + k * step + j * size; float x = kind == 5126 ? BitConverter.ToSingle(_bin, o) : kind == 5125 ? BitConverter.ToUInt32(_bin, o) : kind == 5123 ? BitConverter.ToUInt16(_bin, o) : kind == 5122 ? BitConverter.ToInt16(_bin, o) : kind == 5121 ? _bin[o] : (sbyte)_bin[o];
                r[k * wide + j] = !norm ? x : kind == 5123 ? x / 65535f : kind == 5122 ? MathF.Max(-1f, x / 32767f) : kind == 5121 ? x / 255f : kind == 5120 ? MathF.Max(-1f, x / 127f) : x;
            }
            return r;
        }

        /// <summary>
        /// The same for a place where everything is moved across by this rule, with its lines of light as far below what is over them as they are here. A board is
        /// straight between its corners, but a line somewhere on it is moved on its own: where a roof was made narrower than its model the lines came to lie
        /// above the boards and were not seen (up to 0.99.19), and where it was made wider they hung below them. lower: and by this much more.
        /// </summary>
        public Glb WithLightsUnderneath(Func<float, float> across, float lower = 0f)
        {
            Glb r = null; var moved = new List<(Vector3 At, float By)>();
            for (int t = 0; t < Triangles; t++)
            {
                if (M[t] != Mat.LedWarm && M[t] != Mat.LedWhite || V[t * 3].N.Y > -0.3f) continue;
                Vector3 m = (V[t * 3].P + V[t * 3 + 1].P + V[t * 3 + 2].P) / 3f; int over = -1; float least = 0.3f;
                for (int i = 0; i < Triangles; i++)
                {
                    if (M[i] == Mat.LedWarm || M[i] == Mat.LedWhite || V[i * 3].N.Y > -0.3f || !Height(V[i * 3].P, V[i * 3 + 1].P, V[i * 3 + 2].P, m, true, out float y)) continue;
                    if (y - m.Y > -0.005f && y - m.Y < least) { least = y - m.Y; over = i; }
                }
                if (over < 0) continue;
                Vector3 a = V[over * 3].P, b = V[over * 3 + 1].P, c = V[over * 3 + 2].P, a1 = Moved(a), b1 = Moved(b), c1 = Moved(c); float sum = 0f; var by = new float[3]; bool fine = true;
                for (int j = 0; j < 3 && fine; j++) { Vector3 p = V[t * 3 + j].P; float now = 0f; fine = Height(a, b, c, p, false, out float was) && Height(a1, b1, c1, Moved(p), false, out now); by[j] = now - was - lower; sum += by[j]; }
                if (!fine) continue; moved.Add((m, sum / 3f)); if (MathF.Abs(by[0]) + MathF.Abs(by[1]) + MathF.Abs(by[2]) < 0.0005f) continue;
                if (r == null) { r = new Glb { Min = Min, Max = Max }; r.V.AddRange(V); r.S.AddRange(S); r.M.AddRange(M); r.Stuffs.AddRange(Stuffs); r.Lamps.AddRange(Lamps); }
                for (int j = 0; j < 3; j++) { Vtx v = V[t * 3 + j]; v.P.Y += by[j]; r.V[t * 3 + j] = v; }
            }
            if (r == null) return this;
            // the real lights with the nearest of them, but never up: they are low enough not to burn a white spot into the ceiling, see UnderCeiling
            for (int i = 0; i < r.Lamps.Count; i++) { Lamp l = r.Lamps[i]; var near = moved.OrderBy(n => (n.At.X - l.P.X) * (n.At.X - l.P.X) + (n.At.Z - l.P.Z) * (n.At.Z - l.P.Z)).First(); l.P.Y += MathF.Min(0f, near.By); r.Lamps[i] = l; }
            return r;

            Vector3 Moved(Vector3 p) => new Vector3(across(p.X), p.Y, p.Z);
        }

        /// <summary>How high the plane of these three is at the place of p; within: only if p is above or below the triangle itself.</summary>
        static bool Height(Vector3 a, Vector3 b, Vector3 c, Vector3 p, bool within, out float y)
        {
            y = 0f; float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(d) < 1e-6f) return false;
            float u = ((b.Z - c.Z) * (p.X - c.X) + (c.X - b.X) * (p.Z - c.Z)) / d, v = ((c.Z - a.Z) * (p.X - c.X) + (a.X - c.X) * (p.Z - c.Z)) / d; if (within && (u < -1e-4f || v < -1e-4f || u + v > 1.0001f)) return false;
            y = u * a.Y + v * b.Y + (1f - u - v) * c.Y; return true;
        }

        /// <summary>One lamp for all glowing faces that look down and are near each other: every lamp costs the game something.</summary>
        void FindLamps()
        {
            Lamps.Clear(); var near = new List<(Vector3 Sum, float Area)>(); const float reach = 2.2f;
            for (int i = 0; i < M.Count; i++)
            {
                if (M[i] != Mat.LedWarm && M[i] != Mat.LedWhite) continue; Vector3 a = V[i * 3].P, b = V[i * 3 + 1].P, c = V[i * 3 + 2].P; if (V[i * 3].N.Y > -0.3f) continue; float area = Vector3.Cross(b - a, c - a).Length() / 2f; Vector3 m = (a + b + c) / 3f;
                int k = near.FindIndex(n => (n.Sum / n.Area - m).Length() < reach); if (k < 0) near.Add((m * area, area)); else near[k] = (near[k].Sum + m * area, near[k].Area + area);
            }
            foreach (var c in near.OrderByDescending(c => c.Area).Take(4)) if (c.Area > 0.005f) Lamps.Add(new Lamp { P = UnderCeiling(c.Sum / c.Area - new Vector3(0f, 0.05f, 0f)), Power = MathF.Max(0.35f, MathF.Min(1.5f, c.Area / 0.6f)) });
        }

        /// <summary>
        /// A lamp shines down in a cone of 160 degrees. Below a ceiling that is folded or slopes some of it would be in that light, a few
        /// centimetres away, and glare white; so the lamp hangs as low as it takes to have the ceiling around it outside of the cone.
        /// </summary>
        Vector3 UnderCeiling(Vector3 lamp)
        {
            const float around = 2.2f, cone = 0.176f, most = 1.2f; float y = lamp.Y; const int n = 8;
            for (int i = 0; i < M.Count; i++)
            {
                if (M[i] == Mat.LedWarm || M[i] == Mat.LedWhite || V[i * 3].N.Y > -0.3f) continue; Vector3 a = V[i * 3].P, b = V[i * 3 + 1].P, c = V[i * 3 + 2].P;
                if (Vector3.Cross(b - a, c - a).Length() < 0.8f) continue;       // a beam or a bracket is no ceiling
                for (int k = 0; k <= n; k++) for (int l = 0; l <= n - k; l++)
                    {
                        Vector3 p = a + (b - a) * (k / (float)n) + (c - a) * (l / (float)n); float x = p.X - lamp.X, z = p.Z - lamp.Z, d = MathF.Sqrt(x * x + z * z);
                        if (d < around && p.Y > lamp.Y - most) y = MathF.Min(y, p.Y - 0.08f + d * cone);
                    }
            }
            return new Vector3(lamp.X, y, lamp.Z);
        }
    }

    /// <summary>One thing in up to three levels of detail; an entry is null where it is too small to be seen.</summary>
    public sealed class Model3
    {
        public readonly Glb[] Lods = new Glb[3];
    }

    /// <summary>
    /// A platform roof out of a plugin. Roof = one bay with the column in the middle (z = 0), repeated along the platform and bent with it; Column stands
    /// under it and is not bent; End closes the first and the last bay. x: on a side platform from its edge to its back, on an island from its middle.
    /// </summary>
    public sealed class CanopyKit
    {
        public Model3 Roof, Column, End; public bool Island; public float Width, Length, Grow0, Grow1;
        /// <summary>Of a building: how far the roof goes out beyond the walls at the ends of the row.</summary>
        public float Over;
        const int Across0 = 48, Along0 = 25; float[,] _under; float[] _over; float _x0, _x1;

        /// <summary>From the model's x to that on a platform of this width: the part from Grow0 to Grow1 gets wider or narrower, the rest keeps its shape.</summary>
        public float Across(float x, float width, out float stretch)
        {
            float more = Island ? (width - Width) / 2f : width - Width, a = Island ? MathF.Abs(x) : x; stretch = (Grow1 - Grow0 + more) / (Grow1 - Grow0);
            if (stretch < 0.2f) { stretch = width / Width; return x * stretch; }      // much narrower than it was made for
            float y = a <= Grow0 ? a : a >= Grow1 ? a + more : Grow0 + (a - Grow0) * stretch; if (a <= Grow0 || a >= Grow1) stretch = 1f; return Island && x < 0f ? -y : y;
        }

        /// <summary>The roof for a platform of this width, before its places across are changed by Across. parting: the width changes along the platform, which bends the boards by up to 2 cm more.</summary>
        public Glb RoofFor(int lod, float width, bool parting = false)
        {
            if (!parting && MathF.Abs(width - Width) < 0.005f) return Roof.Lods[lod]; var key = (lod, (int)MathF.Round(width * 1000f) * (parting ? -1 : 1));
            lock (_widths) { if (_widths.TryGetValue(key, out Glb g)) return g; if (_widths.Count > 60) _widths.Clear(); return _widths[key] = Roof.Lods[lod].WithLightsUnderneath(x => Across(x, width, out _), parting ? 0.02f : 0f); }
        }
        /// <summary>The roof of a building where the tracks below run apart: its boards are bent by up to 3.5 cm, and its lines of light hang so much lower.</summary>
        public Glb RoofParting(int lod) { var key = (lod, 0); lock (_widths) return _widths.TryGetValue(key, out Glb g) ? g : _widths[key] = Roof.Lods[lod].WithLightsUnderneath(x => x, 0.04f); }
        readonly Dictionary<(int, int), Glb> _widths = new Dictionary<(int, int), Glb>();

        float Back(float x, float width)
        {
            float more = Island ? (width - Width) / 2f : width - Width, a = Island ? MathF.Abs(x) : x, k = (Grow1 - Grow0 + more) / (Grow1 - Grow0); if (k < 0.2f) return x * Width / width;
            float y = a <= Grow0 ? a : a >= Grow1 + more ? a - more : Grow0 + (a - Grow0) / k; return Island && x < 0f ? -y : y;
        }

        /// <summary>Height of the ceiling over the platform, for what hangs from it; z as in the model. NaN = there is no roof here.</summary>
        public float Under(float x, float width, float z)
        {
            float u = MathF.Max(0f, MathF.Min(Across0 - 1f, (Back(x, width) - _x0) / (_x1 - _x0) * (Across0 - 1))), v = MathF.Max(0f, MathF.Min(Along0 - 1f, (z / Length + 0.485f) / 0.97f * (Along0 - 1))); int i = Math.Min(Across0 - 2, (int)u), j = Math.Min(Along0 - 2, (int)v); float sum = 0f, all = 0f;
            for (int k = 0; k < 4; k++) { float y = _under[i + k % 2, j + k / 2], w = (k % 2 == 0 ? i + 1 - u : u - i) * (k / 2 == 0 ? j + 1 - v : v - j) + 1e-5f; if (!float.IsNaN(y)) { sum += y * w; all += w; } }
            return all > 0.01f ? sum / all : float.NaN;
        }

        /// <summary>Height of the top of the roof at the columns.</summary>
        public float Top(float x, float width) => _over[(int)MathF.Round(MathF.Max(0f, MathF.Min(1f, (Back(x, width) - _x0) / (_x1 - _x0))) * (Across0 - 1))];

        /// <summary>Rays straight up through the roof.</summary>
        public void Measure()
        {
            Glb g = Roof.Lods[0]; _x0 = g.Min.X + 0.01f; _x1 = g.Max.X - 0.01f; _under = new float[Across0, Along0]; _over = new float[Across0]; const float low = 2f; int mid = Along0 / 2;
            for (int i = 0; i < Across0; i++)
                for (int k = 0; k < Along0; k++)
                {
                    float x = _x0 + (_x1 - _x0) * i / (Across0 - 1), z = Length * (0.97f * k / (Along0 - 1) - 0.485f) + 0.003f, lo = float.MaxValue, hi = float.MinValue;
                    for (int t = 0; t < g.Triangles; t++)
                    {
                        Vector3 a = g.V[t * 3].P, b = g.V[t * 3 + 1].P, c = g.V[t * 3 + 2].P; float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z); if (MathF.Abs(d) < 1e-9f) continue;
                        float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d, v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d; if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
                        float y = u * a.Y + v * b.Y + (1f - u - v) * c.Y; if (y < low) continue; lo = MathF.Min(lo, y); hi = MathF.Max(hi, y);
                    }
                    _under[i, k] = lo == float.MaxValue ? float.NaN : lo; if (k == mid) _over[i] = hi == float.MinValue ? float.NaN : hi;
                }
        }
    }
}
