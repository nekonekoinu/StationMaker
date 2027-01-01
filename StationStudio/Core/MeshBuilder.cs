using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public enum Mat : byte
    {
        Concrete, Coping, Paver, Tactile, WhiteLine, SteelWhite, SteelDark, Alu, Glass, GlassFrit, Wood, RoofMetal,
        StairTread, NosingDark, FloorTile, Panel, LedWarm, LedWhite, Sign, SeatShell, Rubber, Stainless,
        Name,   // the station's own sign
        // surroundings, preview only
        Ballast, Sleeper, Rail, Grass, Asphalt, Plaza, TrainBody, TrainStripe, TrainGlass, TrainDark, Leaf, Bark, Skin, ClothA, ClothB, ClothC,
        RoofDark,   // the station's roof in dark steel; takes the place of RoofMetal
        Own,        // the picture a plugin brings for its models
        Pane, PaneLit,  // a window nobody can look through, dark and with light behind it
        LedSoft,    // a light that faces who looks at it, see MeshBuilder.Emit; no part asks for it
        WindowA, WindowB, WindowC, Display, CladLight, CladStone, CladDark, Louvre, GlowBand, CladGlass,    // the outside of buildings, see Strips
        Paint1, Paint2, Paint3, Paint4, Paint5, Paint6, Paint7, Paint8,     // plain colours of a plugin's models
        Own2, Own3, Own4,       // further pictures of a plugin
        TrimTile, TrimTileHead, TrimClay, TrimClayHead, TrimStone, TrimStoneHead, TrimZinc, TrimZincHead, FrameLight, FrameDark, Spandrel, Soffit,      // the walls over a hall, see Trims
        Print,      // brands, posters, and what stands on shelves, see Prints
        TrackWall,  // concrete beside a track, brown with iron dust; a band of Trims
        Count
    }

    public struct Vtx { public Vector3 P, N; public Vector2 UV; /* another one for every part, see Scatter */ public int Seed; }

    /// <summary>A real light: where it hangs, how strong beside the others (it shines straight down; less than 0: up), and whether it is a room lamp.</summary>
    public struct Lamp { public Vector3 P; public float Power; public bool Room; }

    /// <summary>A part of the game's own that stands somewhere in a model (its names are in Walkways): where its foot is, and which way its front looks. The model itself does not show it.</summary>
    public struct Stand { public string Name; public Vector3 P, D; }

    public sealed class Mesh
    {
        /// <summary>Only with the finest model.</summary>
        public readonly List<Stand> Things = new List<Stand>();
        public readonly List<Vtx> V;      // three per triangle
        public readonly List<Mat> M;      // one per triangle
        public Mesh() { Workroom r = Workroom.Take(); V = r?.V ?? new List<Vtx>(); M = r?.M ?? new List<Mat>(); }
        public readonly List<Lamp> Lamps = new List<Lamp>();
        /// <summary>Where the backs of the platforms are closed already: in which frame, and from where to where along the track.</summary>
        public readonly List<(Matrix4x4 X, float A, float C)> Closed = new List<(Matrix4x4, float, float)>();
        public readonly List<Belt> Belts = new List<Belt>();
        public int Triangles => M.Count;
    }

    public sealed partial class MeshBuilder
    {
        public readonly Mesh Mesh = new Mesh();
        public readonly Alignment A;
        public Matrix4x4 X = Matrix4x4.Identity;    // part placement inside track space
        public Vector2 UVOrigin;                    // metres; where the texture starts
        public bool SwapUV;
        /// <summary>How many times larger than drawn X makes things: their pictures keep the size they have elsewhere.</summary>
        public float Grown = 1f;
        /// <summary>Boards stand upright on all upright sides of what is built next.</summary>
        public bool Upright;
        /// <summary>Where the storeys over a station go when they are a building of their own; null = nowhere.</summary>
        public MeshBuilder Over;
        public Mat[] Swap;                          // materials of a recipe; null = as the parts ask

        /// <summary>0 = full model, 1 = middle distance, 2 = far away. Parts too small to see at that distance are left out.</summary>
        public readonly int Lod;
        float _step;
        float? _held; bool _free;

        /// <summary>Set for what is built where the track is straight, and all of it in one frame: long faces are not cut along the track.</summary>
        public bool Solid { set => _step = value ? 1000f : _usual; }
        readonly float _usual;

        /// <summary>For a classic station: footbridges and stairs are of boards and windows, not of glass.</summary>
        public bool Classic;

        /// <summary>Set for the roof of an island: see Layout.Stray.</summary>
        public bool Even;

        /// <summary>Set for what stands on the ground: heights count from the track at the middle of the station and do not go up and down with it.</summary>
        public bool Level;

        /// <summary>From here on things keep their shape where the platform changes its width: all move as far as the place given (in the frame of X).</summary>
        public void Hold(Vector3 at) => _held = A.Strays ? A.Stray(Vector3.Transform(at, X), Even) : (float?)null;
        public void Release() => _held = null;

        /// <summary>What is built next lies where it would with the other one.</summary>
        public void PlaceAs(MeshBuilder o) { X = o.X; Level = o.Level; Even = o.Even; SwapUV = o.SwapUV; Upright = o.Upright; UVOrigin = o.UVOrigin; _held = o._held; }

        /// <summary>Is what is made now bent along the track? Then nothing may be long in one piece.</summary>
        internal bool Bending => !_free;
        Vector3 Placed(Vector3 p) => _free ? p : Bend(Level ? p - new Vector3(0f, A.Rise(p.Z), 0f) : p);
        Vector3 Bend(Vector3 p) => _held == null ? A.Map(p, Even) : A.Plain(p + new Vector3(_held.Value, 0f, 0f));

        /// <summary>Paving is not stretched with the platform: more or fewer slabs instead.</summary>
        Vector3 Laid(Vector3 p, Vector3 n, Mat m) => A.Strays && _held == null && (m == Mat.Paver || m == Mat.FloorTile) && MathF.Abs(n.Y) > 0.7f && MathF.Abs(X.M11) == 1f ? p + new Vector3(A.Stray(Vector3.Transform(p, X)) * X.M11, 0f, 0f) : p;

        public MeshBuilder(Alignment a, int lod = 0) { A = a; Lod = lod; _usual = _step = a.Straight ? 1000f : a.Step * (lod == 0 ? 1f : lod == 1 ? 2f : 4f); }

        // section = the thicker side of a bar, size = its longest side
        bool TooSmall(float section, float size) => Lod == 1 ? section < 0.056f || size < 0.36f : Lod == 2 && (section < 0.14f || size < 1.3f);

        public bool Mirrored => X.GetDeterminant() < 0f;

        static Vector3 V3(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>From where the part and its pictures begin: two platforms side by side do not get the same stains at the same places.</summary>
        int Seed()
        {
            var at = new Vector3(X.M41, X.M42, X.M43); if (_seeded == at && _origin == UVOrigin && _side == X.M11) return _seed; _seeded = at; _origin = UVOrigin; _side = X.M11; int R(float v) => (int)MathF.Round(v * 20f);
            unchecked { return _seed = ((((R(at.X) * 397 ^ R(at.Y)) * 397 ^ R(at.Z)) * 397 ^ R(UVOrigin.X)) * 397 ^ R(UVOrigin.Y)) * 2 + (X.M11 < 0f ? 1 : 0); }
        }
        Vector3 _seeded = new Vector3(float.NaN); Vector2 _origin; float _side; int _seed;

        void Emit(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ua, Vector2 ub, Vector2 uc, Mat m)
        {
            int seed = Seed(); Vtx F(Vector3 p, Vector3 n, Vector2 u)
            {
                p = Vector3.Transform(p, X); n = Vector3.Normalize(Vector3.TransformNormal(n, X));
                return new Vtx { P = Placed(p), N = _free ? n : _held == null ? A.MapNormal(n, p, Even) : A.MapNormal(n, p.Z), UV = u, Seed = seed };
            }
            Vtx va = F(a, na, ua), vb = F(b, nb, ub), vc = F(c, nc, uc);
            Vector3 g = Vector3.Cross(vb.P - va.P, vc.P - va.P);
            if (g.LengthSquared() < 1e-14f) return;
            if (Vector3.Dot(g, va.N + vb.N + vc.N) < 0f) (vb, vc) = (vc, vb);
            Mesh.V.Add(va); Mesh.V.Add(vb); Mesh.V.Add(vc); if (Swap != null) m = Swap[(int)m];
            // Lines of light under a ceiling are seen from the side. One that faces the street has to be much weaker: it was a white glare at night (0.30).
            if ((m == Mat.LedWarm || m == Mat.LedWhite) && va.N.Y + vb.N.Y + vc.N.Y > -1f) m = Mat.LedSoft;
            Mesh.M.Add(m);
        }

        /// <summary>A lamp; one with a power of FarLamp or more, up or down, is for a room so high that its light has to go farther than that of others.</summary>
        public const float FarLamp = 5f;
        public void Lamp(Vector3 p, float power = 1f, bool room = false) => Mesh.Lamps.Add(new Lamp { P = Placed(Vector3.Transform(p, X)), Power = power, Room = room });

        /// <summary>Something of the game's own: a tree, a bench. It is put there with the building, see the mod's Working.Put.</summary>
        public void Thing(string name, Vector3 foot, Vector3 front) { if (Lod == 0) Mesh.Things.Add(new Stand { Name = name, P = Placed(Vector3.Transform(foot, X)), D = Vector3.Normalize(Vector3.TransformNormal(front, X)) }); }

        /// <summary>What is built next keeps its shape and stands upright: it is not bent with the track. at: from its own frame to that of the finished model.</summary>
        public void Free(Matrix4x4 at) { X = at; _free = true; }
        public void Bound(Matrix4x4 x) { X = x; _free = false; }

        /// <summary>A model as it is, after Free.</summary>
        public void Rigid(Glb g)
        {
            for (int t = 0; t < g.Triangles; t++)
            {
                Vtx a = g.V[t * 3], b = g.V[t * 3 + 1], c = g.V[t * 3 + 2]; Mat m = g.M[t]; bool own = GameMaterials.IsOwn(m); Vector3 n = own ? default : Vector3.Cross(b.P - a.P, c.P - a.P); if (!own) n = n.LengthSquared() > 1e-14f ? Vector3.Normalize(n) : Vector3.UnitY;
                Emit(a.P, b.P, c.P, a.N, b.N, c.N, own ? a.UV : AutoUV(a.P, n, m), own ? b.UV : AutoUV(b.P, n, m), own ? c.UV : AutoUV(c.P, n, m), m);
            }
        }

        /// <summary>Where a point of a part is in the model.</summary>
        public Vector3 Place(Vector3 p) => Placed(Vector3.Transform(p, X));

        /// <summary>Lamps along a light line, evenly spread, about `every` metres apart.</summary>
        public void LampRow(Vector3 a, Vector3 b, float every, float power = 1f)
        {
            int n = Math.Max(1, (int)MathF.Round((b - a).Length() / every));
            for (int i = 0; i < n; i++) Lamp(Vector3.Lerp(a, b, (i + 0.5f) / n), power);
        }

        /// <summary>The box that is being made, for the pictures of Trims: these lie along its longest side and begin at its lower edge.</summary>
        Vector3 _low, _size; int _along;

        /// <summary>The same for what is no box: where its pictures of Trims begin, how large it is, and which way the boards run (0 = x, 1 = y, 2 = z).</summary>
        /// <summary>How wide the boards of a Trims picture are beside those of a wall, for furniture: 3 = three times.</summary>
        public float Boards = 1f;

        public void Grain(Vector3 low, Vector3 size, int along) { _low = low; _size = size; _along = along; }

        Vector2 TrimUV(Vector3 p, Vector3 n, Mat m)
        {
            float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z); int f = ay >= ax && ay >= az ? 1 : ax >= az ? 0 : 2, a = _along == f ? (f == 1 ? 2 : 1) : _along, c = 3 - f - a; float G(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;
            // upright pieces do not all have their joints at the same height
            float shift = a == 1 ? (_low.X * 0.37f + _low.Z * 0.61f) % 1f : 0f; return new Vector2(G(p, a) / Trims.Long + shift, (G(p, c) - G(_low, c)) / MathF.Max(Trims.Of(m).High * Boards, G(_size, c)));
        }

        Vector2 AutoUV(Vector3 p, Vector3 n, Mat m)
        {
            if (Trims.Is(m)) return TrimUV(p, n, m);
            float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z);
            Vector2 uv = ay >= ax && ay >= az ? new Vector2(p.X, p.Z) : ax >= az ? new Vector2(p.Z, p.Y) : new Vector2(p.X, p.Y);
            uv = (uv - UVOrigin) * Grown;
            // boards run lengthwise on the sides of beams too
            if (Upright && m == Mat.Wood && (ay < ax || ay < az)) return uv; bool swap = SwapUV ^ (m == Mat.Wood && ax > ay && ax >= az);
            return swap ? new Vector2(uv.Y, uv.X) : uv;
        }

        /// <summary>A four-sided face a-b-c-d, cut along the track so that it follows the curve.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Mat m) => Quad(a, b, c, d, n, n, n, n, m);

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Mat m)
        {
            float step = _step;
            int nu = Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(a.Z - b.Z), MathF.Abs(d.Z - c.Z)) / step - 1e-3f));
            int nv = Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(a.Z - d.Z), MathF.Abs(b.Z - c.Z)) / step - 1e-3f));
            Vector3 face = Vector3.Normalize(na + nb + nc + nd);
            Vector3 P(float u, float v) => Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v);
            Vector3 N(float u, float v) => Vector3.Lerp(Vector3.Lerp(na, nb, u), Vector3.Lerp(nd, nc, u), v);
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    float u0 = i / (float)nu, u1 = (i + 1) / (float)nu, v0 = j / (float)nv, v1 = (j + 1) / (float)nv;
                    Vector3 p0 = P(u0, v0), p1 = P(u1, v0), p2 = P(u1, v1), p3 = P(u0, v1);
                    Vector3 n0 = N(u0, v0), n1 = N(u1, v0), n2 = N(u1, v1), n3 = N(u0, v1);
                    Vector2 t0 = AutoUV(Laid(p0, face, m), face, m), t1 = AutoUV(Laid(p1, face, m), face, m), t2 = AutoUV(Laid(p2, face, m), face, m), t3 = AutoUV(Laid(p3, face, m), face, m);
                    Emit(p0, p1, p2, n0, n1, n2, t0, t1, t2, m);
                    Emit(p0, p2, p3, n0, n2, n3, t0, t2, t3, m);
                }
        }

        /// <summary>A face with its own texture coordinates (those of a are ta, and so on), for the bands of Strips. Cut along the track like the others.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td, Mat m)
        {
            float along(Vector3 p, Vector3 q) => MathF.Abs(Vector3.TransformNormal(p - q, X).Z);
            int nu = Math.Max(1, (int)MathF.Ceiling(MathF.Max(along(a, b), along(d, c)) / _step - 1e-3f)), nv = Math.Max(1, (int)MathF.Ceiling(MathF.Max(along(a, d), along(b, c)) / _step - 1e-3f));
            Vector3 L(Vector3 p, Vector3 q, Vector3 r, Vector3 s, float u, float v) => Vector3.Lerp(Vector3.Lerp(p, q, u), Vector3.Lerp(s, r, u), v);
            Vector2 T(float u, float v) => Vector2.Lerp(Vector2.Lerp(ta, tb, u), Vector2.Lerp(td, tc, u), v);
            for (int i = 0; i < nu; i++) for (int j = 0; j < nv; j++)
            {
                float u0 = i / (float)nu, u1 = (i + 1) / (float)nu, v0 = j / (float)nv, v1 = (j + 1) / (float)nv;
                Vector3 p0 = L(a, b, c, d, u0, v0), p1 = L(a, b, c, d, u1, v0), p2 = L(a, b, c, d, u1, v1), p3 = L(a, b, c, d, u0, v1), n0 = L(na, nb, nc, nd, u0, v0), n1 = L(na, nb, nc, nd, u1, v0), n2 = L(na, nb, nc, nd, u1, v1), n3 = L(na, nb, nc, nd, u0, v1);
                Emit(p0, p1, p2, n0, n1, n2, T(u0, v0), T(u1, v0), T(u1, v1), m); Emit(p0, p2, p3, n0, n2, n3, T(u0, v0), T(u1, v1), T(u0, v1), m);
            }
        }

        /// <summary>A three-sided face with its own texture coordinates.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ta, Vector2 tb, Vector2 tc, Mat m) => Emit(a, b, c, na, nb, nc, ta, tb, tc, m);

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Mat m) =>
            Emit(a, b, c, n, n, n, AutoUV(a, n, m), AutoUV(b, n, m), AutoUV(c, n, m), m);

        /// <summary>Puts a point of a model, and which way it faces, where it belongs in the part.</summary>
        public delegate void Fit(ref Vector3 p, ref Vector3 n);

        /// <summary>A model made elsewhere, cut along the track so that it follows the curve; what is before `from` or beyond `to` is cut off.</summary>
        public void Model(Glb g, Fit fit, float from = float.MinValue, float to = float.MaxValue)
        {
            var poly = new List<Vtx>(12); var next = new List<Vtx>(12); var rest = new List<Vtx>(12);
            for (int t = 0; t < g.Triangles; t++)
            {
                poly.Clear(); for (int j = 0; j < 3; j++) { Vtx v = g.V[t * 3 + j]; fit(ref v.P, ref v.N); poly.Add(v); }
                Mat m = g.M[t]; Vector3 face = Vector3.Cross(poly[1].P - poly[0].P, poly[2].P - poly[0].P); if (face.LengthSquared() < 1e-14f) continue; face = Vector3.Normalize(face); if (Vector3.Dot(face, poly[0].N + poly[1].N + poly[2].N) < 0f) face = -face;
                if (!GameMaterials.IsOwn(m)) for (int j = 0; j < 3; j++) { Vtx v = poly[j]; v.UV = AutoUV(v.P, face, m); poly[j] = v; }
                float a = float.MaxValue, b = float.MinValue; foreach (Vtx v in poly) { a = MathF.Min(a, v.P.Z); b = MathF.Max(b, v.P.Z); }
                if (a < from) { Part(poly, from, null, next); (poly, next) = (next, poly); a = from; } if (b > to) { Part(poly, to, next, null); (poly, next) = (next, poly); b = to; } if (poly.Count < 3) continue;
                for (float z = (MathF.Floor(a / _step) + 1f) * _step; z < b - 0.01f; z += _step) { if (z < a + 0.01f) continue; Part(poly, z, next, rest); Fan(next, m); (poly, rest) = (rest, poly); if (poly.Count < 3) break; }
                Fan(poly, m);
            }
        }

        void Fan(List<Vtx> p, Mat m) { for (int i = 1; i + 1 < p.Count; i++) Emit(p[0].P, p[i].P, p[i + 1].P, p[0].N, p[i].N, p[i + 1].N, p[0].UV, p[i].UV, p[i + 1].UV, m); }

        /// <summary>Cuts a flat piece where z has this value.</summary>
        static void Part(List<Vtx> p, float z, List<Vtx> below, List<Vtx> above)
        {
            below?.Clear(); above?.Clear();
            for (int i = 0; i < p.Count; i++)
            {
                Vtx u = p[i], v = p[(i + 1) % p.Count]; if (u.P.Z <= z) below?.Add(u); if (u.P.Z >= z) above?.Add(u); if ((u.P.Z - z) * (v.P.Z - z) >= 0f) continue;
                float f = (z - u.P.Z) / (v.P.Z - u.P.Z); var c = new Vtx { P = Vector3.Lerp(u.P, v.P, f), N = Vector3.Lerp(u.N, v.N, f), UV = Vector2.Lerp(u.UV, v.UV, f) }; c.P.Z = z; below?.Add(c); above?.Add(c);
            }
        }

        [Flags] public enum Skip { None = 0, NegX = 1, PosX = 2, NegY = 4, PosY = 8, NegZ = 16, PosZ = 32 }

        /// <summary>A box; bevel gives it chamfered edges that catch the light.</summary>
        public void Box(float x0, float x1, float y0, float y1, float z0, float z1, Mat m, float bevel = 0f, Skip skip = Skip.None)
        {
            Vector3 lo = V3(MathF.Min(x0, x1), MathF.Min(y0, y1), MathF.Min(z0, z1)), hi = V3(MathF.Max(x0, x1), MathF.Max(y0, y1), MathF.Max(z0, z1));
            Vector3 size = hi - lo;
            float big = MathF.Max(size.X, MathF.Max(size.Y, size.Z)), small = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
            if (TooSmall(size.X + size.Y + size.Z - big - small, big)) return;
            _low = lo; _size = size; _along = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y > size.Z ? 1 : 2;
            if (Lod > 0) bevel = 0f;
            float b = MathF.Min(bevel, 0.45f * MathF.Min(size.X, MathF.Min(size.Y, size.Z)));
            float G(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;
            Vector3 Axis(int i, float s) => i == 0 ? V3(s, 0, 0) : i == 1 ? V3(0, s, 0) : V3(0, 0, s);
            Vector3 P(int face, int sx, int sy, int sz)
            {
                float C(int i, int s) { float e = i == face ? 0f : b; return s < 0 ? G(lo, i) + e : G(hi, i) - e; }
                return V3(C(0, sx), C(1, sy), C(2, sz));
            }
            Vector3 PS(int face, int a1, int s1, int a2, int s2, int a3, int s3)
            {
                // no array: with the walls of a station that was half a million of them, see Elbow.Inside
                int Of(int i) => i == a1 ? s1 : i == a2 ? s2 : s3; return P(face, Of(0), Of(1), Of(2));
            }
            for (int f = 0; f < 3; f++)
                for (int s = -1; s <= 1; s += 2)
                {
                    if (((int)skip & (1 << (f * 2 + (s > 0 ? 1 : 0)))) != 0) continue;
                    int p = (f + 1) % 3, q = (f + 2) % 3;
                    Quad(PS(f, f, s, p, -1, q, -1), PS(f, f, s, p, 1, q, -1), PS(f, f, s, p, 1, q, 1), PS(f, f, s, p, -1, q, 1), Axis(f, s), m);
                }
            if (b <= 0f) return;
            for (int e = 0; e < 3; e++)
            {
                int p = (e + 1) % 3, q = (e + 2) % 3;
                for (int sp = -1; sp <= 1; sp += 2)
                    for (int sq = -1; sq <= 1; sq += 2)
                        Quad(PS(p, p, sp, q, sq, e, -1), PS(p, p, sp, q, sq, e, 1), PS(q, p, sp, q, sq, e, 1), PS(q, p, sp, q, sq, e, -1),
                            Axis(p, sp), Axis(p, sp), Axis(q, sq), Axis(q, sq), m);
            }
            for (int sx = -1; sx <= 1; sx += 2) for (int sy = -1; sy <= 1; sy += 2) for (int sz = -1; sz <= 1; sz += 2)
                Tri(P(0, sx, sy, sz), P(1, sx, sy, sz), P(2, sx, sy, sz), Vector3.Normalize(V3(sx, sy, sz)), m);
        }

        /// <summary>Extrudes an outline (counter-clockwise) along the track (alongX false: outline is x,y) or across it (outline is z,y).</summary>
        public void Extrude(IReadOnlyList<Vector2> poly, float w0, float w1, bool alongX, Func<int, Mat> side, Mat? cap, bool smooth = false)
        {
            Vector3 At(Vector2 p, float w) => alongX ? V3(w, p.Y, p.X) : V3(p.X, p.Y, w);
            Vector3 Nm(Vector2 n) => alongX ? V3(0, n.Y, n.X) : V3(n.X, n.Y, 0);
            int k = poly.Count; float area = 0;
            for (int i = 0; i < k; i++) { Vector2 p = poly[i], q = poly[(i + 1) % k]; area += p.X * q.Y - q.X * p.Y; }
            float o = area >= 0 ? 1f : -1f;
            Vector2 EN(int i) { Vector2 d = poly[(i + 1) % k] - poly[((i % k) + k) % k]; return Vector2.Normalize(new Vector2(d.Y, -d.X)) * o; }
            for (int i = 0; i < k; i++)
            {
                Vector2 p = poly[i], q = poly[(i + 1) % k], n = EN(i), n0 = n, n1 = n;
                if ((q - p).LengthSquared() < 1e-10f) continue;
                if (smooth)
                {
                    Vector2 a = EN((i + k - 1) % k), b = EN((i + 1) % k);
                    if (Vector2.Dot(a, n) > 0.8f) n0 = Vector2.Normalize(a + n);
                    if (Vector2.Dot(b, n) > 0.8f) n1 = Vector2.Normalize(b + n);
                }
                Quad(At(p, w0), At(q, w0), At(q, w1), At(p, w1), Nm(n0), Nm(n1), Nm(n1), Nm(n0), side(i));
            }
            if (cap == null) return;
            foreach (var t in Triangulate(poly))
            {
                Vector3 dn = alongX ? V3(1, 0, 0) : V3(0, 0, 1);
                CapTri(At(poly[t.Item1], w0), At(poly[t.Item2], w0), At(poly[t.Item3], w0), -dn, cap.Value);
                CapTri(At(poly[t.Item1], w1), At(poly[t.Item2], w1), At(poly[t.Item3], w1), dn, cap.Value);
            }
        }

        public void Extrude(IReadOnlyList<Vector2> poly, float w0, float w1, bool alongX, Mat m, bool smooth = false) => Extrude(poly, w0, w1, alongX, _ => m, m, smooth);

        // a cap that runs along the track has to follow the curve too
        void CapTri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Mat m)
        {
            float lo = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)), hi = MathF.Max(a.Z, MathF.Max(b.Z, c.Z));
            if (hi - lo <= _step) { Tri(a, b, c, n, m); return; }
            Vector3[] p = { a, b, c }; int l = 0; float best = -1;
            for (int i = 0; i < 3; i++) { float d = MathF.Abs(p[i].Z - p[(i + 1) % 3].Z); if (d > best) { best = d; l = i; } }
            Vector3 mid = (p[l] + p[(l + 1) % 3]) * 0.5f;
            CapTri(p[l], mid, p[(l + 2) % 3], n, m); CapTri(mid, p[(l + 1) % 3], p[(l + 2) % 3], n, m);
        }

        /// <summary>A level plate of any outline (seen from above, in either direction); the two heights may be the same: then it is only a face.</summary>
        public void Plate(IReadOnlyList<Vector3> outline, float y0, float y1, Mat top, Mat side)
        {
            int k = outline.Count; var flat = new Vector2[k]; float area = 0f; for (int i = 0; i < k; i++) flat[i] = new Vector2(outline[i].X, outline[i].Z); for (int i = 0; i < k; i++) { Vector2 p = flat[i], q = flat[(i + 1) % k]; area += p.X * q.Y - q.X * p.Y; }
            foreach (var t in Triangulate(flat)) CapTri(V3(flat[t.Item1].X, y1, flat[t.Item1].Y), V3(flat[t.Item2].X, y1, flat[t.Item2].Y), V3(flat[t.Item3].X, y1, flat[t.Item3].Y), V3(0f, 1f, 0f), top);
            if (y1 - y0 > 1e-4f) for (int i = 0; i < k; i++) { Vector2 p = flat[i], q = flat[(i + 1) % k], d = q - p; if (d.LengthSquared() < 1e-8f) continue; d = Vector2.Normalize(d) * (area >= 0f ? 1f : -1f); Quad(V3(p.X, y0, p.Y), V3(q.X, y0, q.Y), V3(q.X, y1, q.Y), V3(p.X, y1, p.Y), V3(d.Y, 0f, -d.X), side); }
        }

        static List<(int, int, int)> Triangulate(IReadOnlyList<Vector2> poly)
        {
            var res = new List<(int, int, int)>(); var idx = new List<int>();
            float area = 0; int k = poly.Count;
            for (int i = 0; i < k; i++) { Vector2 p = poly[i], q = poly[(i + 1) % k]; area += p.X * q.Y - q.X * p.Y; }
            for (int i = 0; i < k; i++) idx.Add(area >= 0 ? i : k - 1 - i);
            float Cr(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool cut = false;
                for (int i = 0; i < idx.Count && !cut; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = poly[ia], b = poly[ib], c = poly[ic];
                    if (Cr(a, b, c) <= 1e-9f) { if (MathF.Abs(Cr(a, b, c)) <= 1e-9f) { idx.RemoveAt(i); cut = true; } continue; }
                    bool ear = true;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        Vector2 p = poly[j];
                        if (Cr(a, b, p) >= -1e-7f && Cr(b, c, p) >= -1e-7f && Cr(c, a, p) >= -1e-7f) { ear = false; break; }
                    }
                    if (ear) { res.Add((ia, ib, ic)); idx.RemoveAt(i); cut = true; }
                }
                if (!cut) break;
            }
            if (idx.Count == 3) res.Add((idx[0], idx[1], idx[2]));
            return res;
        }

        /// <summary>A bar between two points with a rectangular section, optionally tapering. w is across, h is along "up".</summary>
        public void Beam(Vector3 a, Vector3 b, float w, float h, Mat m, float w2 = -1, float h2 = -1, Vector3? up = null, bool caps = true, float chamfer = 0.012f)
        {
            if (TooSmall(MathF.Max(w, h), (b - a).Length())) return;
            if (w2 < 0) w2 = w; if (h2 < 0) h2 = h;
            Frame(a, b, up, out Vector3 r, out Vector3 u, out Vector3 d);
            Vector2[] S(float ww, float hh)
            {
                float x = ww / 2, y = hh / 2; if (Lod > 0) return new[] { new Vector2(x, -y), new Vector2(x, y), new Vector2(-x, y), new Vector2(-x, -y) };
                float c = MathF.Min(chamfer, 0.3f * MathF.Min(x, y));
                return new[] { new Vector2(x, -y + c), new Vector2(x, y - c), new Vector2(x - c, y), new Vector2(-x + c, y), new Vector2(-x, y - c), new Vector2(-x, -y + c), new Vector2(-x + c, -y), new Vector2(x - c, -y) };
            }
            Loft(S(w, h), S(w2, h2), a, b, r, u, d, m, caps, false);
        }

        public void Cylinder(Vector3 a, Vector3 b, float r0, Mat m, float r1 = -1, int seg = 14, bool caps = true)
        {
            if (TooSmall(2 * MathF.Max(r0, r1), MathF.Max((b - a).Length(), 2 * r0))) return;
            if (Lod > 0) seg = Math.Max(Lod == 1 ? 8 : 5, seg / (Lod == 1 ? 3 : 5));
            if (r1 < 0) r1 = r0;
            Frame(a, b, null, out Vector3 r, out Vector3 u, out Vector3 d);
            Vector2[] S(float q) { var p = new Vector2[seg]; for (int i = 0; i < seg; i++) { float t = i * 2 * MathF.PI / seg; p[i] = new Vector2(MathF.Cos(t), MathF.Sin(t)) * q; } return p; }
            Loft(S(r0), S(r1), a, b, r, u, d, m, caps, true);
        }

        public void Tube(IReadOnlyList<Vector3> path, float r, Mat m, int seg = 10)
        {
            if (TooSmall(2 * r, 10f)) return;
            for (int i = 0; i + 1 < path.Count; i++) Cylinder(path[i], path[i + 1], r, m, -1, seg, i == 0 || i + 2 == path.Count);
            for (int i = 1; i + 1 < path.Count; i++) Sphere(path[i], r, m, seg, seg / 2);
        }

        public void Sphere(Vector3 c, float r, Mat m, int seg = 12, int rings = 6, Vector3? scale = null)
        {
            Vector3 sc = scale ?? Vector3.One;
            Vector3 D(int i, int j) { float t = i * 2 * MathF.PI / seg, p = j * MathF.PI / rings; return V3(MathF.Sin(p) * MathF.Cos(t), MathF.Cos(p), MathF.Sin(p) * MathF.Sin(t)); }
            for (int i = 0; i < seg; i++) for (int j = 0; j < rings; j++)
            {
                Vector3 a = D(i, j), b = D(i + 1, j), e = D(i + 1, j + 1), f = D(i, j + 1);
                Quad(c + a * sc * r, c + b * sc * r, c + e * sc * r, c + f * sc * r, a, b, e, f, m);
            }
        }

        static void Frame(Vector3 a, Vector3 b, Vector3? up, out Vector3 r, out Vector3 u, out Vector3 d)
        {
            d = Vector3.Normalize(b - a);
            Vector3 h = up ?? (MathF.Abs(d.Y) > 0.95f ? V3(0, 0, 1) : V3(0, 1, 0));
            r = Vector3.Normalize(Vector3.Cross(h, d)); u = Vector3.Cross(d, r);
        }

        void Loft(Vector2[] s0, Vector2[] s1, Vector3 a, Vector3 b, Vector3 r, Vector3 u, Vector3 d, Mat m, bool caps, bool round)
        {
            int k = s0.Length;
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k;
                Vector3 p0 = a + r * s0[i].X + u * s0[i].Y, p1 = a + r * s0[j].X + u * s0[j].Y, q1 = b + r * s1[j].X + u * s1[j].Y, q0 = b + r * s1[i].X + u * s1[i].Y;
                Vector2 e = s0[j] - s0[i]; Vector2 en = Vector2.Normalize(new Vector2(e.Y, -e.X));
                Vector3 n0 = r * en.X + u * en.Y, n1 = n0;
                if (round) { Vector2 v0 = Vector2.Normalize(s0[i]), v1 = Vector2.Normalize(s0[j]); n0 = r * v0.X + u * v0.Y; n1 = r * v1.X + u * v1.Y; }
                Quad(p0, p1, q1, q0, n0, n1, n1, n0, m);
            }
            if (!caps) return;
            for (int i = 1; i + 1 < k; i++)
            {
                Tri(a + r * s0[0].X + u * s0[0].Y, a + r * s0[i].X + u * s0[i].Y, a + r * s0[i + 1].X + u * s0[i + 1].Y, -d, m);
                Tri(b + r * s1[0].X + u * s1[0].Y, b + r * s1[i].X + u * s1[i].Y, b + r * s1[i + 1].X + u * s1[i + 1].Y, d, m);
            }
        }

        /// <summary>A flat picture from the sign atlas. region = x, y, width, height in atlas pixels (SignArt.AtlasW wide, origin top left).</summary>
        public void SignFace(Vector3 c, Vector3 n, float w, float h, Vector4 region)
        {
            if (Classic && SignArt.ToTablet(ref region.X, ref region.Y)) { TabletFace(c, n, w, h, region); return; }
            Face(c, n, w, h, region.X / 2048f, (region.X + region.Z) / 2048f, region.Y / SignArt.AtlasH, (region.Y + region.W) / SignArt.AtlasH, Mat.Sign);
        }

        /// <summary>A square of the sign atlas at x, y, turned clockwise by so many quarters.</summary>
        public void TurnedFace(Vector3 c, Vector3 n, float w, float h, int x, int y, int side, int quarters)
        {
            float px = x, py = y; if (Classic && SignArt.ToTablet(ref px, ref py)) Turned(c, n, w, h, px / SignArt.PlateW, py / SignArt.TabletH, side / (float)SignArt.PlateW, side / (float)SignArt.TabletH, quarters, Mat.Name); else Turned(c, n, w, h, x / 2048f, y / (float)SignArt.AtlasH, side / 2048f, side / (float)SignArt.AtlasH, quarters, Mat.Sign);
        }

        public void TurnedTablet(Vector3 c, Vector3 n, float w, Vector4 r, int quarters) => Turned(c, n, w, w, r.X / SignArt.PlateW, r.Y / SignArt.TabletH, r.Z / SignArt.PlateW, r.W / SignArt.TabletH, quarters, Mat.Name);

        void Turned(Vector3 c, Vector3 n, float w, float h, float x, float y, float wide, float high, int quarters, Mat mat)
        {
            if (w < (Lod == 0 ? 0f : Lod == 1 ? 0.35f : 1.5f)) return;
            Vector3 up = V3(0, 1, 0), r = Vector3.Normalize(Vector3.Cross(up, -n)) * (w / 2f), u = up * (h / 2f); bool m = Mirrored;
            Vector2 At(int corner)      // of the face, clockwise from the top left as it is read
            {
                int k = (corner - quarters) & 3; return new Vector2(x + (k == 1 || k == 2 ? wide : 0f), y + (k >= 2 ? high : 0f));
            }
            Vector2 ta = At(m ? 2 : 3), tb = At(m ? 3 : 2), te = At(m ? 0 : 1), tf = At(m ? 1 : 0); Vector3 a = c - r - u, b = c + r - u, e = c + r + u, f = c - r + u;
            Emit(a, b, e, n, n, n, ta, tb, te, mat); Emit(a, e, f, n, n, n, ta, te, tf, mat);
        }

        /// <summary>A flat picture out of Prints, seen from outside of n.</summary>
        public void PrintFace(Vector3 c, Vector3 n, float w, float h, Vector4 region) =>
            Face(c, n, w, h, region.X / Prints.Wide, (region.X + region.Z) / Prints.Wide, region.Y / Prints.High, (region.Y + region.W) / Prints.High, Mat.Print);

        /// <summary>The station's name, from its own picture (SignArt.Plate): the long sign, 8 : 1, or the platform board, 8 : 3.</summary>
        public void NameFace(Vector3 c, Vector3 n, float w, float h, bool board)
        {
            float high = SignArt.High(Classic), split = SignArt.LongH / high;
            Face(c, n, w, h, 0f, 1f, board ? split : 0f, board ? SignArt.PlateH / high : split, Mat.Name);
        }

        void Face(Vector3 c, Vector3 n, float w, float h, float u0, float u1, float v0, float v1, Mat mat)
        {
            if (w < (Lod == 0 ? 0f : Lod == 1 ? 0.35f : 1.5f)) return;
            if (Lod == 2) c += n * 0.03f;   // keeps the picture off its panel at a distance
            Vector3 up = V3(0, 1, 0), r = Vector3.Normalize(Vector3.Cross(up, -n));
            Vector3 a = c - r * w / 2 - up * h / 2, b = c + r * w / 2 - up * h / 2, e = c + r * w / 2 + up * h / 2, f = c - r * w / 2 + up * h / 2;
            if (Mirrored) (u0, u1) = (u1, u0);
            // cut like its panel, or the panel's curve swallows the middle of a long sign
            int k = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(a.Z - b.Z) / _step - 1e-3f));
            for (int i = 0; i < k; i++)
            {
                float s = i / (float)k, t = (i + 1) / (float)k, us = u0 + (u1 - u0) * s, ut = u0 + (u1 - u0) * t;
                Vector3 as_ = a + (b - a) * s, bt = a + (b - a) * t, et = f + (e - f) * t, fs = f + (e - f) * s;
                Emit(as_, bt, et, n, n, n, new Vector2(us, v1), new Vector2(ut, v1), new Vector2(ut, v0), mat);
                Emit(as_, et, fs, n, n, n, new Vector2(us, v1), new Vector2(ut, v0), new Vector2(us, v0), mat);
            }
        }
    }
}
