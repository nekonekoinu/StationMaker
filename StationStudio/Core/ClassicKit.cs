using System;
using System.Collections.Generic;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>
    /// What the classic building is put together from: mouldings, walls of stone with openings, windows of bronze, columns. Every piece has
    /// a simpler shape for the middle distance and hardly any for far away. Heights count from half a metre below the floor (Floor), as in the drawings.
    /// </summary>
    sealed class ClassicKit
    {
        public const float Floor = 0.45f;
        public readonly MeshBuilder B; readonly Matrix4x4 _at;
        /// <summary>The wall towards the tracks: in which bays (their middles) one can go through; the others have a window there. null = all.</summary>
        public Func<float, bool> Gated;
        /// <summary>The gates of a turned hall are elsewhere: its openings to them are only ways through.</summary>
        public bool Open;
        /// <summary>The back wall is right at the platform of a track that crosses: its doors, see Cross.Rear.</summary>
        public Cross.Rear Rear;
        /// <summary>The same place so much higher, to draw what stands on another floor.</summary>
        public ClassicKit Lifted(float by) => new ClassicKit(B, Matrix4x4.CreateTranslation(0f, by, 0f) * _at) { Gated = Gated, Open = Open, Stones = Stones };
        public int Lod => B.Lod; public bool Near => B.Lod == 0; public bool Far => B.Lod == 2;

        public ClassicKit(MeshBuilder b, Matrix4x4 at) { B = b; _at = _as = at; Plan(); }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>x along the front, y up, z from the columns of the front inwards.</summary>
        public void Plan() { B.X = _as; B.UVOrigin = new Vector2(0f, Floor); }

        /// <summary>How many times larger than usual the stones of the walls are.</summary>
        public float Stones = 1f;
        float _scale = 1f; Matrix4x4 _as;
        /// <summary>How many times larger than drawn all is that is made from now on, from the floor and the columns of the front on. The stones, and the panes of the windows, keep their size.</summary>
        public float Scale { get => _scale; set { _scale = B.Grown = value; _as = value == 1f ? _at : new Matrix4x4(value, 0, 0, 0, 0, value, 0, 0, 0, 0, value, 0, 0, Floor * (1f - value), 0, 1) * _at; Plan(); } }
        /// <summary>Something people use, amid that: in metres.</summary>
        public void Life(Action draw) { float was = _scale; Scale = 1f; draw(); Scale = was; }

        /// <summary>The frame of an upright face: x along it to the right as seen from before it, y up, z into it. to: 0 = the front, 1 = the back, 2 = the right end, 3 = the left one; off: where it is.</summary>
        public void On(int to, float off, float aside = 0f)
        {
            Matrix4x4 m = to == 0 ? new Matrix4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, aside, 0, off, 1) : to == 1 ? new Matrix4x4(-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, -1, 0, aside, 0, off, 1)
                : to == 2 ? new Matrix4x4(0, 0, 1, 0, 0, 1, 0, 0, -1, 0, 0, 0, off, 0, aside, 1) : new Matrix4x4(0, 0, -1, 0, 0, 1, 0, 0, 1, 0, 0, 0, off, 0, aside, 1);
            B.X = m * _as; B.UVOrigin = new Vector2(0f, Floor);
        }

        // ---------------------------------------------------------------- mouldings

        /// <summary>The outline of a moulding from below: how far it stands out, and how high that is.</summary>
        public sealed class Moulding
        {
            public readonly List<Vector2> P = new List<Vector2>(); Vector2 Last => P[P.Count - 1];
            public Moulding(float o, float y) { P.Add(new Vector2(o, y)); }
            public Moulding To(float o, float y) { P.Add(new Vector2(o, y)); return this; }
            public Moulding Up(float y) => To(Last.X, y);
            public Moulding Out(float o) => To(o, Last.Y);
            /// <summary>A quarter of a round, bulging out.</summary>
            public Moulding Ovolo(float o, float y) { Vector2 a = Last; for (int i = 1; i <= 3; i++) { float t = i * MathF.PI / 6f; To(a.X + (o - a.X) * MathF.Sin(t), a.Y + (y - a.Y) * (1f - MathF.Cos(t))); } return this; }
            /// <summary>The same, hollow.</summary>
            public Moulding Cavetto(float o, float y) { Vector2 a = Last; for (int i = 1; i <= 3; i++) { float t = i * MathF.PI / 6f; To(a.X + (o - a.X) * (1f - MathF.Cos(t)), a.Y + (y - a.Y) * MathF.Sin(t)); } return this; }
            /// <summary>An S: hollow below, round above.</summary>
            public Moulding Cyma(float o, float y) { Vector2 a = Last, m = new Vector2((a.X + o) / 2f, (a.Y + y) / 2f); To(a.X + (m.X - a.X) * 0.35f, a.Y + (m.Y - a.Y) * 0.6f); To(m.X, m.Y); return To(m.X + (o - m.X) * 0.65f, m.Y + (y - m.Y) * 0.4f).To(o, y); }
            public Moulding At(float y, float scale) { var r = new Moulding(P[0].X * scale, y + P[0].Y * scale); for (int i = 1; i < P.Count; i++) r.To(P[i].X * scale, y + P[i].Y * scale); return r; }

            /// <summary>Without the points nobody misses from so far away.</summary>
            public List<Vector2> Seen(int lod)
            {
                if (lod == 0) return P; float most = lod == 1 ? 0.07f : 0.22f; var keep = new bool[P.Count]; keep[0] = keep[P.Count - 1] = true; Part(0, P.Count - 1); var r = new List<Vector2>(); for (int i = 0; i < P.Count; i++) if (keep[i]) r.Add(P[i]); return r;
                void Part(int a, int c)
                {
                    float far = 0f; int at = -1; Vector2 d = P[c] - P[a]; float l = d.Length(); for (int i = a + 1; i < c; i++) { Vector2 q = P[i] - P[a]; float e = l < 1e-4f ? q.Length() : MathF.Abs(q.X * d.Y - q.Y * d.X) / l; if (e > far) { far = e; at = i; } }
                    if (far > most) { keep[at] = true; Part(a, at); Part(at, c); }
                }
            }
        }

        public static Moulding Cornice(float y, float s) => new Moulding(0f, y).Out(0.03f * s).Up(y + 0.10f * s).Ovolo(0.12f * s, y + 0.22f * s).Up(y + 0.25f * s).Out(0.40f * s).Up(y + 0.47f * s).Out(0.43f * s).Cyma(0.60f * s, y + 0.68f * s).Up(y + 0.73f * s).To(-0.05f, y + 0.82f * s);
        public static readonly Moulding Coping = new Moulding(0f, 0f).Out(0.10f).Up(0.05f).Ovolo(0.17f, 0.13f).Up(0.20f).To(-0.1f, 0.26f);

        [Flags] public enum Sides { Front = 1, Back = 2, Left = 4, Right = 8, All = 15 }

        /// <summary>A moulding round a block.</summary>
        public void Sweep(float x0, float x1, float z0, float z1, Mat m, Sides sides, Moulding of)
        {
            List<Vector2> p = of.Seen(Lod); bool f = (sides & Sides.Front) != 0, k = (sides & Sides.Back) != 0, l = (sides & Sides.Left) != 0, r = (sides & Sides.Right) != 0;
            for (int i = 0; i + 1 < p.Count; i++)
            {
                float a = p[i].X, c = p[i + 1].X, y0 = p[i].Y, y1 = p[i + 1].Y, dy = y1 - y0, dw = c - a; if (dy * dy + dw * dw < 1e-8f) continue; float n = MathF.Sqrt(dy * dy + dw * dw), side = dy / n, up = -dw / n;
                float L(float o) => l ? x0 - o : x0; float R(float o) => r ? x1 + o : x1; float F(float o) => f ? z0 - o : z0; float K(float o) => k ? z1 + o : z1;
                if (f) B.Quad(V(L(a), y0, z0 - a), V(R(a), y0, z0 - a), V(R(c), y1, z0 - c), V(L(c), y1, z0 - c), V(0, up, -side), m);
                if (k) B.Quad(V(L(a), y0, z1 + a), V(R(a), y0, z1 + a), V(R(c), y1, z1 + c), V(L(c), y1, z1 + c), V(0, up, side), m);
                if (l) B.Quad(V(x0 - a, y0, F(a)), V(x0 - a, y0, K(a)), V(x0 - c, y1, K(c)), V(x0 - c, y1, F(c)), V(-side, up, 0), m);
                if (r) B.Quad(V(x1 + a, y0, F(a)), V(x1 + a, y0, K(a)), V(x1 + c, y1, K(c)), V(x1 + c, y1, F(c)), V(side, up, 0), m);
            }
        }

        // ---------------------------------------------------------------- walls

        public readonly struct Hole { public readonly float A, C, Low, High; public Hole(float a, float c, float low, float high) { A = a; C = c; Low = low; High = high; } }

        /// <summary>A wall in the plane z = 0 of its frame with openings, which go "deep" into it. Openings over each other have the same width.</summary>
        public void Wall(float x0, float x1, float y0, float y1, IEnumerable<Hole> holes, float deep, Mat m, Mat inside, float? under = null)
        {
            var h = new List<Hole>(holes ?? Array.Empty<Hole>()); h.Sort((p, q) => MathF.Abs(p.A - q.A) > 0.01f ? p.A.CompareTo(q.A) : p.Low.CompareTo(q.Low));
            void Piece(float a, float c, float lo, float hi)
            {
                if (c - a <= 0.005f || hi - lo <= 0.005f) return; int n = B.Bending ? Math.Max(1, (int)MathF.Ceiling((c - a) / 4f)) : 1;
                for (int i = 0; i < n; i++) { float p = a + (c - a) * i / n, q = a + (c - a) * (i + 1) / n; if (m == A.Block) Old(p, q, lo, hi); else B.Quad(V(p, lo, 0), V(q, lo, 0), V(q, hi, 0), V(p, hi, 0), V(0, 0, -1), m); }
            }
            // stone gets old: black under what is over it, wet at its foot. Both keep to the courses, which are counted from the floor
            float size = _scale / Stones, course = A.Course / size, five = course * 5f, eaves = Floor + MathF.Ceiling(((under ?? y1) - Floor) / course - 0.02f) * course - five, foot = y0 > Floor - 1f ? Floor : Floor + MathF.Floor((y0 - Floor) / course + 0.02f) * course; if (foot + five > eaves + 0.01f) foot = float.MinValue;
            // the lowest course of the eaves has its joints over the middle of the stones below it
            float aside = (((int)MathF.Round((eaves - Floor) / course) - 1) % 5 + 5) % 5 % 2 == 0 ? 0.125f : 0f;
            void Old(float a, float c, float lo, float hi)
            {
                void Cut(float from, float to, A.Band? band, float start)
                {
                    from = MathF.Max(from, lo); to = MathF.Min(to, hi); if (to - from <= 0.002f) return; Vector3 n = V(0, 0, -1), p = V(a, from, 0), q = V(c, from, 0), r = V(c, to, 0), s = V(a, to, 0); if (!(band is A.Band w)) { float was = B.Grown; B.Grown = size; B.Quad(p, q, r, s, n, m); B.Grown = was; return; }
                    Vector2 T(Vector3 v) => A.In(w, v.X * size / w.Wide + (start == eaves ? aside : 0f), (v.Y - start) * size / w.High); B.Quad(p, q, r, s, n, n, n, n, T(p), T(q), T(r), T(s), A.Art);
                }
                if (foot > float.MinValue) { Cut(float.MinValue, foot, null, 0f); Cut(foot, foot + five, A.Foot, foot); Cut(foot + five, eaves, null, 0f); } else Cut(float.MinValue, eaves, null, 0f);
                Cut(eaves, float.MaxValue, A.Eaves, eaves);
            }
            float at = x0;
            for (int i = 0; i < h.Count;)
            {
                float a = h[i].A, c = h[i].C, y = y0; Piece(at, a, y0, y1);
                for (; i < h.Count && MathF.Abs(h[i].A - a) < 0.01f; i++)
                {
                    Piece(a, c, y, h[i].Low); y = h[i].High; if (deep <= 0f) continue; float lo = h[i].Low, hi = h[i].High;
                    B.Quad(V(a, lo, 0), V(a, lo, deep), V(a, hi, deep), V(a, hi, 0), V(1, 0, 0), inside); B.Quad(V(c, lo, 0), V(c, lo, deep), V(c, hi, deep), V(c, hi, 0), V(-1, 0, 0), inside); B.Quad(V(a, hi, 0), V(c, hi, 0), V(c, hi, deep), V(a, hi, deep), V(0, -1, 0), inside);
                    if (lo > y0 + 0.01f) B.Quad(V(a, lo, 0), V(c, lo, 0), V(c, lo, deep), V(a, lo, deep), V(0, 1, 0), inside);
                }
                Piece(a, c, y, y1); at = c;
            }
            Piece(at, x1, y0, y1);
        }

        /// <summary>The frame round an opening, on the face of the wall: two steps, a ledge over it, a sill if it does not go down to the floor.</summary>
        public void Surround(float a, float c, float lo, float hi, bool sill, float w = 0.30f, Mat m = A.Stone)
        {
            if (Far) return; float bev = Near ? 0.02f : 0f;
            foreach (var (o0, o1, d) in Near ? new[] { (0f, w * 0.55f, 0.07f), (w * 0.55f, w, 0.12f) } : new[] { (0f, w, 0.11f) })
            {
                B.Box(a - o1, a - o0, lo, hi + o0, -d, 0.02f, m, bev, MeshBuilder.Skip.PosZ); B.Box(c + o0, c + o1, lo, hi + o0, -d, 0.02f, m, bev, MeshBuilder.Skip.PosZ); B.Box(a - o1, c + o1, hi + o0, hi + o1, -d, 0.02f, m, bev, MeshBuilder.Skip.PosZ);
            }
            float y = hi + w; Sweep(a - w - 0.06f, c + w + 0.06f, 0f, 0.02f, m, Sides.Front | Sides.Left | Sides.Right, new Moulding(0.02f, y).Up(y + 0.18f).Out(0.05f).Ovolo(0.16f, y + 0.27f).Out(0.24f).Up(y + 0.36f).To(0f, y + 0.42f));
            if (!sill) return; B.Box(a - w - 0.08f, c + w + 0.08f, lo - 0.18f, lo, -0.22f, 0.12f, m, bev, MeshBuilder.Skip.PosZ); if (!Near) return;
            foreach (float x in new[] { a - w / 2f, c + w / 2f }) B.Box(x - 0.11f, x + 0.11f, lo - 0.48f, lo - 0.18f, -0.15f, 0.02f, m, 0.03f, MeshBuilder.Skip.PosZ);
        }

        /// <summary>A window of bronze bars in the plane z = 0: "fields" wide ones across, each "per" panes wide, "rows" panes high; seen: one can look through it.</summary>
        public void Window(float a, float c, float lo, float hi, int fields, int per, int rows, bool seen, bool lit = false, int band = 0)
        {
            float bar = 1f; if (_scale > 1f) { per = Near ? (per * 5 + 2) / 3 : per; rows = (int)MathF.Round(rows * 1.6f); band = (int)MathF.Round(band * 1.6f); bar = 0.7f; }
            if (Far || !seen) { float back = Far ? 0f : 0.09f; B.Quad(V(a, lo, back), V(c, lo, back), V(c, hi, back), V(a, hi, back), V(0, 0, -1), lit ? Mat.PaneLit : Mat.Pane); if (Far) { if (c - a > 3f) for (int i = 1; i < fields; i++) { float x = a + (c - a) * i / fields; B.Box(x - 0.09f, x + 0.09f, lo, hi, -0.06f, 0f, A.Bronze, 0f, MeshBuilder.Skip.PosZ); } return; } }
            else B.Quad(V(a, lo, 0), V(c, lo, 0), V(c, hi, 0), V(a, hi, 0), V(0, 0, -1), Mat.Glass);
            var skip = seen ? MeshBuilder.Skip.None : MeshBuilder.Skip.PosZ; float frame = 0.13f * bar;
            foreach (float x in new[] { a, c - frame }) B.Box(x, x + frame, lo, hi, -0.12f, 0.12f, A.Bronze, 0f, skip); foreach (float y in new[] { lo, hi - frame }) B.Box(a, c, y, y + frame, -0.12f, 0.12f, A.Bronze, 0f, skip);
            int nx = fields * per; for (int i = 1; i < nx; i++) { bool wide = i % per == 0; if (Lod == 1 && !wide) continue; float x = a + (c - a) * i / nx, q = (wide ? 0.065f : 0.024f) * bar, d = wide ? 0.11f : 0.05f; B.Box(x - q, x + q, lo, hi, -d, d, A.Bronze, 0f, skip); }
            for (int i = 1; i < rows; i++) { bool wide = band > 0 && (i == band || i == band + 1); if (Lod == 1 && !wide && i % 3 != 0) continue; float y = lo + (hi - lo) * i / rows, q = (wide ? 0.06f : 0.022f) * bar, d = wide ? 0.10f : 0.045f; B.Box(a, c, y - q, y + q, -d, d, A.Bronze, 0f, skip); }
            if (band > 0 && Lod < 2) { float y0 = lo + (hi - lo) * band / rows, y1 = lo + (hi - lo) * (band + 1) / rows; B.Box(a + frame, c - frame, y0, y1, -0.035f, 0.035f, A.Bronze); if (Near) for (int i = 0; i < nx; i++) { float x = a + (c - a) * (i + 0.5f) / nx, y = (y0 + y1) / 2f, r = MathF.Min((c - a) / nx, y1 - y0) * 0.30f; foreach (int g in seen ? new[] { -1, 1 } : new[] { -1 }) B.Box(x - r, x + r, y - r, y + r, g * 0.035f, g * 0.075f, A.Gold, 0.03f); } }
        }

        // ---------------------------------------------------------------- pictures

        /// <summary>A long face with a band of the picture: a-b along its lower edge, up to d-c; "from" shifts it along.</summary>
        public void Strip(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, A.Band band, float from = 0f, float v0 = 0f, float v1 = 1f)
        {
            float u0 = from / band.Wide, u1 = u0 + (b - a).Length() / band.Wide; B.Quad(a, b, c, d, n, n, n, n, A.In(band, u0, v0), A.In(band, u1, v0), A.In(band, u1, v1), A.In(band, u0, v1), A.Art);
        }

        /// <summary>A box of dark marble or the like, whose long sides run along x or z.</summary>
        public void Solid(float x0, float x1, float y0, float y1, float z0, float z1, A.Band band, MeshBuilder.Skip skip = MeshBuilder.Skip.NegY)
        {
            float H(float w) => MathF.Min(1f, w / band.High); bool No(MeshBuilder.Skip s) => (skip & s) != 0; float v = H(y1 - y0);
            if (!No(MeshBuilder.Skip.NegZ)) Strip(V(x0, y0, z0), V(x1, y0, z0), V(x1, y1, z0), V(x0, y1, z0), V(0, 0, -1), band, x0, 0f, v); if (!No(MeshBuilder.Skip.PosZ)) Strip(V(x0, y0, z1), V(x1, y0, z1), V(x1, y1, z1), V(x0, y1, z1), V(0, 0, 1), band, x0 + 1.3f, 0f, v);
            if (!No(MeshBuilder.Skip.NegX)) Strip(V(x0, y0, z0), V(x0, y0, z1), V(x0, y1, z1), V(x0, y1, z0), V(-1, 0, 0), band, z0, 0f, v); if (!No(MeshBuilder.Skip.PosX)) Strip(V(x1, y0, z0), V(x1, y0, z1), V(x1, y1, z1), V(x1, y1, z0), V(1, 0, 0), band, z0 + 2.1f, 0f, v);
            if (!No(MeshBuilder.Skip.PosY)) Flat(x0, x1, z0, z1, y1, band); if (!No(MeshBuilder.Skip.NegY)) Flat(x0, x1, z0, z1, y0, band, -1f);
        }

        /// <summary>The same as a level face.</summary>
        public void Flat(float x0, float x1, float z0, float z1, float y, A.Band band, float up = 1f)
        {
            float w = x1 - x0, d = z1 - z0; Vector3 n = V(0, up, 0); if (w >= d) Strip(V(x0, y, z0), V(x1, y, z0), V(x1, y, z1), V(x0, y, z1), n, band, x0 + z0, 0f, MathF.Min(1f, d / band.High)); else Strip(V(x0, y, z0), V(x0, y, z1), V(x1, y, z1), V(x1, y, z0), n, band, z0 + x0, 0f, MathF.Min(1f, w / band.High));
        }

        /// <summary>A cell of the picture, its lower edge's middle at p, seen from where n points.</summary>
        public void Cell(Vector3 p, float w, float h, Vector3 n, Vector4 cell, float u0 = 0f, float u1 = 1f, float v0 = 0f, float v1 = 1f)
        {
            if (Far && w < 1.5f) return; Vector3 r = Vector3.Cross(n, V(0, 1, 0)) * (w / 2f), up = V(0, h, 0), a = p - r, c = p + r;      // x to the right, y up, z away: as the game counts
            B.Quad(a, c, c + up, a + up, n, n, n, n, A.In(cell, u0, v0), A.In(cell, u1, v0), A.In(cell, u1, v1), A.In(cell, u0, v1), A.Art);
        }

        // ---------------------------------------------------------------- round things

        /// <summary>Turned on a lathe: radius and height from below.</summary>
        public void Lathe(Vector3 c, (float R, float Y)[] p, Mat m, int seg)
        {
            seg = Near ? seg : Math.Max(Lod == 1 ? 10 : 6, seg / (Lod == 1 ? 3 : 5));
            for (int k = 0; k + 1 < p.Length; k++)
            {
                float dr = p[k + 1].R - p[k].R, dy = p[k + 1].Y - p[k].Y; if (!Near && MathF.Abs(dr) + MathF.Abs(dy) < (Far ? 0.3f : 0.12f) && k > 0 && k + 2 < p.Length) { p[k + 1] = p[k]; continue; }
                for (int i = 0; i < seg; i++) { Vector3 D(int j) { float a = j * 2f * MathF.PI / seg; return V(MathF.Cos(a), 0, MathF.Sin(a)); } Vector3 d = D(i), e = D(i + 1); Vector3 N(Vector3 o) => Vector3.Normalize(o * dy + V(0, -dr, 0)); B.Quad(c + d * p[k].R + V(0, p[k].Y, 0), c + e * p[k].R + V(0, p[k].Y, 0), c + e * p[k + 1].R + V(0, p[k + 1].Y, 0), c + d * p[k + 1].R + V(0, p[k + 1].Y, 0), N(d), N(e), N(e), N(d), m); }
            }
        }

        /// <summary>A giant column: a fluted shaft, a little fuller below, and a head of upright fins that step outwards.</summary>
        public void Column(float x, float z, float y0, float y1, float r)
        {
            const int flutes = 20; float bev = Near ? 0.03f : 0f; B.Box(x - r * 1.35f, x + r * 1.35f, y0, y0 + 0.35f, z - r * 1.35f, z + r * 1.35f, A.Stone, bev, MeshBuilder.Skip.NegY); Vector3 c = V(x, 0, z); float top = y1 - 1.75f, foot = y0 + 0.95f;
            Lathe(c, new[] { (r * 1.28f, y0 + 0.35f), (r * 1.32f, y0 + 0.45f), (r * 1.28f, y0 + 0.58f), (r * 1.1f, y0 + 0.62f), (r * 1.1f, y0 + 0.70f), (r * 1.17f, y0 + 0.78f), (r * 1.1f, y0 + 0.86f), (r, foot) }, A.Stone, 40);
            int seg = Near ? 40 : Lod == 1 ? 16 : 8; (float R, float Y)[] p = Far ? new[] { (r, foot), (r * 0.87f, top) } : new[] { (r, foot), (r * 0.985f, y0 + (top - y0) * 0.4f), (r * 0.87f, top) };
            for (int k = 0; k + 1 < p.Length; k++) for (int i = 0; i < seg; i++)
            {
                Vector3 D(int j) { float a = j * 2f * MathF.PI / seg; return V(MathF.Cos(a), 0, MathF.Sin(a)); } Vector3 d = D(i), e = D(i + 1); float u0 = i * flutes / (float)seg / 32f, u1 = (i + 1) * flutes / (float)seg / 32f;
                B.Quad(c + d * p[k].R + V(0, p[k].Y, 0), c + e * p[k].R + V(0, p[k].Y, 0), c + e * p[k + 1].R + V(0, p[k + 1].Y, 0), c + d * p[k + 1].R + V(0, p[k + 1].Y, 0), d, e, e, d, A.In(A.Flutes, u0, 0.1f), A.In(A.Flutes, u1, 0.1f), A.In(A.Flutes, u1, 0.9f), A.In(A.Flutes, u0, 0.9f), A.Art);
            }
            Lathe(c, new[] { (r * 0.9f, top), (r * 0.95f, top + 0.06f), (r * 0.9f, top + 0.13f), (r * 0.84f, top + 0.16f), (r * 0.86f, top + 0.9f), (r * 1.12f, y1 - 0.42f) }, A.Stone, 40);
            if (Lod < 2)
            {
                Matrix4x4 was = B.X; int fins = Near ? 20 : 10;
                for (int i = 0; i < fins; i++)
                {
                    B.X = Matrix4x4.CreateRotationY(i * 2f * MathF.PI / fins) * Matrix4x4.CreateTranslation(c) * was; float w = Near ? 0.055f : 0.1f;
                    B.Extrude(new[] { new Vector2(r * 0.82f, top + 0.18f), new Vector2(r * 0.94f, top + 0.18f), new Vector2(r * 0.98f, top + 0.72f), new Vector2(r * 1.24f, y1 - 0.5f), new Vector2(r * 1.2f, y1 - 0.42f), new Vector2(r * 0.82f, y1 - 0.42f) }, -w, w, true, A.Stone);
                }
                B.X = was;
            }
            float q = r * 1.3f; B.Box(x - q, x + q, y1 - 0.42f, y1 - 0.2f, z - q, z + q, A.Stone, bev); q = r * 1.4f; B.Box(x - q, x + q, y1 - 0.2f, y1, z - q, z + q, A.Stone, bev, MeshBuilder.Skip.PosY);
        }

        /// <summary>Something turned on a lathe whose axis comes straight out of the wall. p: how far from the axis, and z, from the wall outwards and round to the middle. Soft edges are rounded.</summary>
        void Turn(Vector3 c, (float R, float Z)[] p, Mat m, int seg, Func<Vector3, Vector2>? art = null)
        {
            int n = p.Length - 1; var f = new Vector2[n]; for (int k = 0; k < n; k++) f[k] = Vector2.Normalize(new Vector2(p[k].Z - p[k + 1].Z, p[k + 1].R - p[k].R));
            Vector2 Edge(int k, int other) => other >= 0 && other < n && Vector2.Dot(f[k], f[other]) > 0.7f ? Vector2.Normalize(f[k] + f[other]) : f[k];
            for (int k = 0; k < n; k++)
            {
                Vector2 a = Edge(k, k - 1), b = Edge(k, k + 1);
                for (int i = 0; i < seg; i++)
                {
                    Vector3 D(int j) { float t = j % seg * 2f * MathF.PI / seg; return V(MathF.Cos(t), MathF.Sin(t), 0f); } Vector3 d = D(i), e = D(i + 1); Vector3 P(Vector3 o, int at) => c + o * p[at].R + V(0, 0, p[at].Z); Vector3 N(Vector3 o, Vector2 w) => o * w.X + V(0, 0, w.Y);
                    if (art == null) B.Quad(P(d, k), P(e, k), P(e, k + 1), P(d, k + 1), N(d, a), N(e, a), N(e, b), N(d, b), m);
                    else B.Quad(P(d, k), P(e, k), P(e, k + 1), P(d, k + 1), N(d, a), N(e, a), N(e, b), N(d, b), art(d * p[k].R), art(e * p[k].R), art(e * p[k + 1].R), art(d * p[k + 1].R), m);
                }
            }
        }

        /// <summary>A large clock on a wall, all of it solid: a moulded rim, a dial that lies deep in it, raised marks, and two hands which stand before it. It shows the same time as the picture.</summary>
        void GreatClock(float x, float y, float r)
        {
            float s = r / 1.55f; Vector3 c = V(x, y, 0f), front = V(0, 0, -1); const int round = 64;
            Turn(c, new[] { (1.17f * r, 0.02f), (1.17f * r, -0.09f * s), (1.145f * r, -0.12f * s), (1.13f * r, -0.12f * s), (1.13f * r, -0.20f * s), (1.12f * r, -0.25f * s), (1.095f * r, -0.29f * s), (1.06f * r, -0.305f * s), (1.03f * r, -0.29f * s), (1.01f * r, -0.25f * s), (r, -0.20f * s), (r, -0.05f * s) }, A.Bronze, round);
            Turn(c, new[] { (1.001f * r, -0.13f * s), (0.985f * r, -0.13f * s), (0.965f * r, -0.10f * s), (0.965f * r, -0.05f * s) }, A.Gold, round);
            // the dial bulges a little; its colour is a spot of the picture that has nothing on it, so it does not change with the distance
            Turn(c, new[] { (0.99f * r, -0.060f * s), (0.75f * r, -0.075f * s), (0.45f * r, -0.087f * s), (0.20f * r, -0.093f * s), (0.004f, -0.095f * s) }, A.Art, round, o => A.In(A.Clock, 0.39f + 0.035f * o.X / r, 0.65f + 0.035f * o.Y / r));
            Turn(c, new[] { (0.755f * r, -0.06f * s), (0.755f * r, -0.090f * s), (0.735f * r, -0.090f * s), (0.735f * r, -0.06f * s) }, A.Gold, round);
            Vector3 To(float turn) => V(MathF.Sin(turn), MathF.Cos(turn), 0f); void Bar(float turn, float from, float to, float w0, float w1, float z, float deep, Mat m) { Vector3 d = To(turn), o = c + V(0, 0, z * s); B.Beam(o + d * (from * r), o + d * (to * r), w0 * s, deep * s, m, w1 * s, deep * s, front, chamfer: 0.010f); }
            for (int i = 0; i < 60; i++) { float t = i * MathF.PI / 30f; if (i % 15 == 0) Bar(t, 0.785f, 0.945f, 0.13f, 0.16f, -0.090f, 0.07f, A.Bronze); else if (i % 5 == 0) Bar(t, 0.81f, 0.945f, 0.080f, 0.10f, -0.088f, 0.06f, A.Bronze); else Bar(t, 0.90f, 0.945f, 0.024f, 0.024f, -0.074f, 0.03f, A.Bronze); }
            // ten past eight: slim blades that are widest beyond the middle, the short one below the long one
            const float hour = 245f * MathF.PI / 180f, minute = 60f * MathF.PI / 180f;
            Bar(hour, -0.14f, 0f, 0.10f, 0.08f, -0.150f, 0.034f, A.Bronze); Bar(hour, 0f, 0.34f, 0.08f, 0.17f, -0.150f, 0.034f, A.Bronze); Bar(hour, 0.34f, 0.55f, 0.17f, 0.02f, -0.150f, 0.034f, A.Bronze);
            Bar(minute, -0.22f, 0f, 0.11f, 0.06f, -0.200f, 0.030f, A.Bronze); Bar(minute, 0f, 0.58f, 0.06f, 0.115f, -0.200f, 0.030f, A.Bronze); Bar(minute, 0.58f, 0.87f, 0.115f, 0.015f, -0.200f, 0.030f, A.Bronze);
            Turn(c, new[] { (0.085f * r, -0.08f * s), (0.085f * r, -0.225f * s), (0.070f * r, -0.24f * s), (0.055f * r, -0.24f * s) }, A.Bronze, 28); Turn(c, new[] { (0.055f * r, -0.23f * s), (0.055f * r, -0.25f * s), (0.045f * r, -0.272f * s), (0.025f * r, -0.286f * s), (0.002f, -0.29f * s) }, A.Gold, 28);
        }

        /// <summary>The face of a clock in the plane z = 0, seen from -z.</summary>
        public void Clock(float x, float y, float r)
        {
            if (Near) { GreatClock(x, y, r); return; }
            if (r > 1f && Lod == 1) { float s = r / 1.55f; Turn(V(x, y, 0f), new[] { (1.17f * r, 0.02f), (1.17f * r, -0.09f * s), (1.13f * r, -0.13f * s), (1.10f * r, -0.29f * s), (1.02f * r, -0.29f * s), (0.99f * r, -0.09f * s) }, A.Bronze, 28); }
            B.Cylinder(V(x, y, 0.02f), V(x, y, -0.10f), r * 1.12f, A.Bronze, -1, 48); Vector3 n = V(0, 0, -1), f = V(x, y, -0.105f); int k = Near ? 40 : Lod == 1 ? 16 : 8;
            for (int i = 0; i < k; i++)
            {
                // the frame's x is to the right of who looks at it
                float a = i * 2f * MathF.PI / k, e = (i + 1) * 2f * MathF.PI / k; Vector3 At(float t) => f + V(MathF.Cos(t) * r, MathF.Sin(t) * r, 0f); Vector2 T(float t) => A.In(A.Clock, 0.5f + 0.49f * MathF.Cos(t), 0.5f + 0.49f * MathF.Sin(t));
                Vector2 m = A.In(A.Clock, 0.5f, 0.5f); B.Quad(f, At(a), At(e), At(e), n, n, n, n, m, T(a), T(e), T(e), A.Art);
            }
        }

        /// <summary>A long light with a rounded roof of glass, along x or z: c is its middle across, y where it stands.</summary>
        public void Skylight(bool alongX, float c, float w0, float w1, float y, float half, float rise, bool blind)
        {
            if (Far) { Vector3 lo = alongX ? V(w0, y, c - half) : V(c - half, y, w0), hi = alongX ? V(w1, y + rise * 0.9f, c + half) : V(c + half, y + rise * 0.9f, w1); B.Box(lo.X, hi.X, lo.Y, hi.Y, lo.Z, hi.Z, Mat.Pane, 0f, MeshBuilder.Skip.NegY); return; }
            Vector3 P(float a, float up, float w) => alongX ? V(w, up, c + a) : V(c + a, up, w); int n = Near ? 10 : 6; Mat glass = blind ? Mat.Pane : Mat.Glass; Vector3 along = alongX ? V(1, 0, 0) : V(0, 0, 1);
            (float A, float Y) Q(int i) { float e = i * MathF.PI / n; return (half * MathF.Cos(e), y + 0.25f + rise * MathF.Pow(MathF.Max(0f, MathF.Sin(e)), 0.9f)); }
            foreach (int g in new[] { -1, 1 }) { Vector3 p = P(g * half - 0.1f, y - 0.1f, w0 - 0.01f), q = P(g * half + 0.1f, y + 0.3f, w1 + 0.01f); B.Box(p.X, q.X, p.Y, q.Y, p.Z, q.Z, A.Steel); }
            for (int i = 0; i < n; i++)
            {
                var p = Q(i); var q = Q(i + 1); Vector3 nn = alongX ? V(0, p.A - q.A, q.Y - p.Y) : V(q.Y - p.Y, p.A - q.A, 0); nn = Vector3.Normalize(nn); if (nn.Y < 0f) nn = -nn; B.Quad(P(p.A, p.Y, w0), P(q.A, q.Y, w0), P(q.A, q.Y, w1), P(p.A, p.Y, w1), nn, glass);
                if (i == 0 || !Near && i % 3 != 0) continue; B.Beam(P(p.A, p.Y, w0), P(p.A, p.Y, w1), 0.05f, 0.07f, A.Steel, caps: false, chamfer: 0f);
            }
            int bars = Math.Max(1, (int)MathF.Round((w1 - w0) / (Near ? 1.24f : 3.7f))); for (int k = 0; k <= bars; k++) { float w = w0 + (w1 - w0) * k / bars; bool end = k == 0 || k == bars; if (!Near && !end) continue; for (int i = 0; i < n; i++) { var p = Q(i); var q = Q(i + 1); B.Beam(P(p.A, p.Y, w), P(q.A, q.Y, w), end ? 0.14f : 0.05f, end ? 0.14f : 0.09f, A.Steel, up: along, caps: false, chamfer: 0f); } }
            foreach (float w in new[] { w0, w1 }) for (int i = 0; i < n; i++) { var p = Q(i); var q = Q(i + 1); B.Quad(P(p.A, y + 0.25f, w), P(q.A, y + 0.25f, w), P(q.A, q.Y, w), P(p.A, p.Y, w), w == w0 ? -along : along, glass); }
        }

        /// <summary>A railing of bronze from a to b, 1 m high, with a rail of wood.</summary>
        public void Railing(Vector3 a, Vector3 b)
        {
            float l = (b - a).Length(); if (l < 0.2f || Far) return; Vector3 up = V(0, 1, 0); B.Beam(a + up * 1.0f, b + up * 1.0f, 0.09f, 0.06f, A.Walnut, chamfer: 0.015f); B.Beam(a + up * 0.93f, b + up * 0.93f, 0.04f, 0.04f, A.Bronze, caps: false, chamfer: 0f); B.Beam(a + up * 0.12f, b + up * 0.12f, 0.05f, 0.04f, A.Bronze, caps: false, chamfer: 0f);
            int posts = Math.Max(1, (int)MathF.Round(l / 1.6f)); for (int i = 0; i <= posts; i++) { Vector3 p = Vector3.Lerp(a, b, i / (float)posts); B.Box(p.X - 0.04f, p.X + 0.04f, p.Y, p.Y + 1.0f, p.Z - 0.04f, p.Z + 0.04f, A.Bronze); }
            if (!Near) return; int bars = (int)(l / 0.14f); for (int i = 1; i < bars; i++) { Vector3 p = Vector3.Lerp(a, b, i / (float)bars); B.Cylinder(p + up * 0.12f, p + up * 0.93f, 0.010f, A.Bronze, -1, 5, false); }
        }
    }
}
