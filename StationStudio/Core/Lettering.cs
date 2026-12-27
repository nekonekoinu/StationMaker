using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace StationStudio
{
    /// <summary>Reads letter shapes from a TrueType font file (.ttf, .ttc). Only what signs need: outlines and widths.</summary>
    public sealed class FontFile
    {
        readonly byte[] _d; readonly Dictionary<string, int> _t = new Dictionary<string, int>();
        readonly int _cmap, _format, _loca, _glyf, _hmtx, _hCount, _glyphs; readonly bool _longLoca;
        public readonly float Em;

        public FontFile(byte[] data)
        {
            _d = data; int at = 0;
            if (Tag(0) == "ttcf") at = I32(12);     // a collection: its first font
            int n = U16(at + 4);
            for (int i = 0; i < n; i++) _t[Tag(at + 12 + i * 16)] = I32(at + 12 + i * 16 + 8);
            foreach (string need in new[] { "head", "maxp", "hhea", "hmtx", "loca", "glyf", "cmap" }) if (!_t.ContainsKey(need)) throw new InvalidDataException("the font has no " + need);
            Em = U16(_t["head"] + 18); _longLoca = U16(_t["head"] + 50) != 0; _glyphs = U16(_t["maxp"] + 4);
            _hCount = U16(_t["hhea"] + 34); _hmtx = _t["hmtx"]; _loca = _t["loca"]; _glyf = _t["glyf"];
            int c = _t["cmap"], tables = U16(c + 2);
            for (int i = 0; i < tables; i++)
            {
                int platform = U16(c + 4 + i * 8), sub = c + I32(c + 4 + i * 8 + 4), format = U16(sub);
                if (platform != 3 && platform != 0) continue;
                if (format == 12 || (format == 4 && _format != 12)) { _cmap = sub; _format = format; }
            }
            if (_format == 0) throw new InvalidDataException("the font has no usable character map");
        }

        string Tag(int i) => new string(new[] { (char)_d[i], (char)_d[i + 1], (char)_d[i + 2], (char)_d[i + 3] });
        int U16(int i) => _d[i] << 8 | _d[i + 1];
        int S16(int i) => (short)(_d[i] << 8 | _d[i + 1]);
        int I32(int i) => _d[i] << 24 | _d[i + 1] << 16 | _d[i + 2] << 8 | _d[i + 3];

        /// <summary>0 = the font does not have this character.</summary>
        public int Glyph(int code)
        {
            if (_format == 12)
            {
                int lo = 0, hi = I32(_cmap + 12) - 1;
                while (lo <= hi)
                {
                    int m = (lo + hi) / 2, g = _cmap + 16 + m * 12;
                    if (code < I32(g)) hi = m - 1; else if (code > I32(g + 4)) lo = m + 1; else return I32(g + 8) + code - I32(g);
                }
                return 0;
            }
            if (code > 0xFFFF) return 0;
            int n = U16(_cmap + 6) / 2, end = _cmap + 14, start = end + n * 2 + 2, delta = start + n * 2, range = delta + n * 2;
            for (int i = 0; i < n; i++)
            {
                if (code > U16(end + i * 2)) continue;
                int s = U16(start + i * 2); if (code < s) return 0;
                int r = U16(range + i * 2); if (r == 0) return (code + U16(delta + i * 2)) & 0xFFFF;
                int g = U16(range + i * 2 + r + (code - s) * 2); return g == 0 ? 0 : (g + U16(delta + i * 2)) & 0xFFFF;
            }
            return 0;
        }

        public float Advance(int glyph) => U16(_hmtx + Math.Min(glyph, _hCount - 1) * 4);

        /// <summary>Adds the letter's outline, in font units, y up, moved and turned as given.</summary>
        public void Outline(int glyph, Figure to, Func<Vector2, Vector2> place, int depth = 0)
        {
            if (glyph < 0 || glyph >= _glyphs || depth > 5) return;
            int a = _longLoca ? I32(_loca + glyph * 4) : U16(_loca + glyph * 2) * 2, z = _longLoca ? I32(_loca + glyph * 4 + 4) : U16(_loca + glyph * 2 + 2) * 2;
            if (a == z) return;
            int p = _glyf + a, contours = S16(p); p += 10;
            if (contours < 0)
            {
                int flags;
                do
                {
                    flags = U16(p); int part = U16(p + 2); p += 4; float dx, dy;
                    if ((flags & 1) != 0) { dx = S16(p); dy = S16(p + 2); p += 4; } else { dx = (sbyte)_d[p]; dy = (sbyte)_d[p + 1]; p += 2; }
                    if ((flags & 2) == 0) { dx = 0; dy = 0; }   // matched by points instead of offsets: rare, not needed for signs
                    float xx = 1, xy = 0, yx = 0, yy = 1;
                    if ((flags & 8) != 0) { xx = yy = S16(p) / 16384f; p += 2; }
                    else if ((flags & 0x40) != 0) { xx = S16(p) / 16384f; yy = S16(p + 2) / 16384f; p += 4; }
                    else if ((flags & 0x80) != 0) { xx = S16(p) / 16384f; xy = S16(p + 2) / 16384f; yx = S16(p + 4) / 16384f; yy = S16(p + 6) / 16384f; p += 8; }
                    Outline(part, to, v => place(new Vector2(v.X * xx + v.Y * yx + dx, v.X * xy + v.Y * yy + dy)), depth + 1);
                } while ((flags & 0x20) != 0);
                return;
            }
            var ends = new int[contours]; for (int i = 0; i < contours; i++) { ends[i] = U16(p); p += 2; }
            int count = contours == 0 ? 0 : ends[contours - 1] + 1; p += 2 + U16(p);
            var f = new byte[count]; for (int i = 0; i < count;) { byte b = _d[p++]; f[i++] = b; if ((b & 8) != 0) for (int r = _d[p++]; r > 0 && i < count; r--) f[i++] = b; }
            var x = new int[count]; var y = new int[count]; int v0 = 0;
            for (int i = 0; i < count; i++) { if ((f[i] & 2) != 0) v0 += (f[i] & 16) != 0 ? _d[p++] : -_d[p++]; else if ((f[i] & 16) == 0) { v0 += S16(p); p += 2; } x[i] = v0; }
            v0 = 0;
            for (int i = 0; i < count; i++) { if ((f[i] & 4) != 0) v0 += (f[i] & 32) != 0 ? _d[p++] : -_d[p++]; else if ((f[i] & 32) == 0) { v0 += S16(p); p += 2; } y[i] = v0; }
            int first = 0;
            foreach (int last in ends)
            {
                int n = last - first + 1; if (n < 3) { first = last + 1; continue; }
                Vector2 At(int i) => place(new Vector2(x[first + i % n], y[first + i % n])); bool On(int i) => (f[first + i % n] & 1) != 0;
                int s = 0; while (s < n && !On(s)) s++;
                Vector2 begin = s < n ? At(s) : (At(0) + At(n - 1)) / 2; if (s == n) s = n - 1;
                to.Move(begin); Vector2 control = default; bool pending = false;
                for (int k = 1; k <= n; k++)
                {
                    int i = s + k; Vector2 q = At(i);
                    if (On(i)) { if (pending) to.Curve(control, q); else to.Line(q); pending = false; }
                    else { if (pending) to.Curve(control, (control + q) / 2); control = q; pending = true; }
                }
                if (pending) to.Curve(control, begin);
                to.Close(); first = last + 1;
            }
        }
    }

    /// <summary>Closed shapes made of straight pieces.</summary>
    public sealed class Figure
    {
        public readonly List<(Vector2 A, Vector2 B)> Lines = new List<(Vector2, Vector2)>();
        Vector2 _start, _at;
        public void Move(Vector2 p) { _start = _at = p; }
        public void Line(Vector2 p) { Lines.Add((_at, p)); _at = p; }
        public void Curve(Vector2 c, Vector2 p) { Vector2 a = _at; const int n = 6; for (int i = 1; i <= n; i++) { float t = i / (float)n, u = 1 - t; Line(a * (u * u) + c * (2 * u * t) + p * (t * t)); } }
        public void Close() { if (_at != _start) Line(_start); }
        public Figure Poly(params Vector2[] p) { Move(p[0]); for (int i = 1; i < p.Length; i++) Line(p[i]); Close(); return this; }
        public Figure Ellipse(float x0, float y0, float x1, float y1)
        {
            var c = new Vector2((x0 + x1) / 2, (y0 + y1) / 2); var r = new Vector2((x1 - x0) / 2, (y1 - y0) / 2); const int n = 48;
            for (int i = 0; i <= n; i++) { float a = i * 2 * MathF.PI / n; Vector2 q = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r; if (i == 0) Move(q); else Line(q); }
            Close(); return this;
        }
        public Figure Round(float x0, float y0, float x1, float y1, float r)
        {
            bool first = true;
            for (int k = 0; k < 4; k++)
            {
                var c = new Vector2(k == 0 || k == 3 ? x1 - r : x0 + r, k < 2 ? y1 - r : y0 + r);
                for (int i = 0; i <= 8; i++) { float a = (k + i / 8f) * MathF.PI / 2; Vector2 q = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r; if (first) Move(q); else Line(q); first = false; }
            }
            Close(); return this;
        }
    }

    /// <summary>A picture (three bytes per pixel, origin top left) with smooth-edged shapes and text.</summary>
    public sealed class Canvas
    {
        public readonly int W, H; public readonly byte[] Px;
        public Canvas(int w, int h, byte[] px = null) { W = w; H = h; Px = px ?? new byte[w * h * 3]; if (Px.Length != w * h * 3) throw new ArgumentException("px"); }

        public void Rect(int x0, int y0, int x1, int y1, int rgb)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(H, y1); y++) for (int x = Math.Max(0, x0); x < Math.Min(W, x1); x++) { int i = (y * W + x) * 3; Px[i] = (byte)(rgb >> 16); Px[i + 1] = (byte)(rgb >> 8); Px[i + 2] = (byte)rgb; }
        }

        /// <summary>Exact pixel coverage: every edge adds the area to its right, a running sum along the row gives the fill.</summary>
        public void Fill(Figure path, int rgb)
        {
            if (path.Lines.Count == 0) return;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var (a, b) in path.Lines) { x0 = MathF.Min(x0, MathF.Min(a.X, b.X)); x1 = MathF.Max(x1, MathF.Max(a.X, b.X)); y0 = MathF.Min(y0, MathF.Min(a.Y, b.Y)); y1 = MathF.Max(y1, MathF.Max(a.Y, b.Y)); }
            int ox = (int)MathF.Floor(x0), oy = (int)MathF.Floor(y0), w = (int)MathF.Ceiling(x1) - ox + 3, h = (int)MathF.Ceiling(y1) - oy + 1; var acc = new float[w * h];
            foreach (var (a, b) in path.Lines) Edge(acc, w, h, a.X - ox, a.Y - oy, b.X - ox, b.Y - oy);
            int r = rgb >> 16 & 255, g = rgb >> 8 & 255, bl = rgb & 255;
            for (int y = 0; y < h; y++)
            {
                float sum = 0; if (oy + y < 0 || oy + y >= H) continue;
                for (int x = 0; x < w; x++)
                {
                    sum += acc[y * w + x]; float c = MathF.Min(1f, MathF.Abs(sum)); if (c < 0.004f || ox + x < 0 || ox + x >= W) continue;
                    int i = ((oy + y) * W + ox + x) * 3; Px[i] = Mix(Px[i], r, c); Px[i + 1] = Mix(Px[i + 1], g, c); Px[i + 2] = Mix(Px[i + 2], bl, c);
                }
            }
        }

        static byte Mix(byte a, int b, float c) => (byte)(a + (b - a) * c + 0.5f);

        static void Edge(float[] acc, int w, int h, float ax, float ay, float bx, float by)
        {
            if (ay == by) return;
            float dir = 1; if (ay > by) { dir = -1; (ax, bx) = (bx, ax); (ay, by) = (by, ay); }
            float slope = (bx - ax) / (by - ay), x = ax;
            for (int y = (int)ay; y < Math.Min(h, (int)MathF.Ceiling(by)); y++)
            {
                int row = y * w; float dy = MathF.Min(y + 1, by) - MathF.Max(y, ay), next = x + slope * dy, d = dy * dir, l = MathF.Min(x, next), r = MathF.Max(x, next);
                int li = (int)l, ri = (int)MathF.Ceiling(r);
                if (ri <= li + 1) { float m = 0.5f * (x + next) - li; acc[row + li] += d - d * m; acc[row + li + 1] += d * m; }
                else
                {
                    float s = 1f / (r - l), lf = l - li, a0 = 0.5f * s * (1 - lf) * (1 - lf), rf = r - ri + 1, am = 0.5f * s * rf * rf;
                    acc[row + li] += d * a0;
                    if (ri == li + 2) acc[row + li + 1] += d * (1 - a0 - am);
                    else
                    {
                        float a1 = s * (1.5f - lf); acc[row + li + 1] += d * (a1 - a0);
                        for (int i = li + 2; i < ri - 1; i++) acc[row + i] += d * s;
                        float a2 = a1 + (ri - li - 3) * s; acc[row + ri - 1] += d * (1 - a2 - am);
                    }
                    acc[row + ri] += d * am;
                }
                x = next;
            }
        }
    }

    /// <summary>Fonts in the order they are asked for a character.</summary>
    public sealed class Fonts
    {
        readonly List<FontFile> _fonts = new List<FontFile>();
        public int Count => _fonts.Count;
        /// <summary>The file of the first one, or null.</summary>
        public string First { get; private set; }

        /// <summary>One more before the others.</summary>
        public Fonts(Fonts others, string file, string folder) : this(new[] { Path.Combine(folder, file) }) { First ??= others.First; foreach (FontFile f in others._fonts) if (!_fonts.Contains(f)) _fonts.Add(f); }

        static readonly Dictionary<string, FontFile> s_Open = new Dictionary<string, FontFile>();

        /// <summary>Files that are missing or cannot be read are left out.</summary>
        public Fonts(IEnumerable<string> files)
        {
            foreach (string f in files)
            {
                lock (s_Open)
                {
                    if (!s_Open.TryGetValue(f, out FontFile font))
                    {
                        try { font = File.Exists(f) ? new FontFile(File.ReadAllBytes(f)) : null; } catch (Exception) { font = null; }
                        s_Open[f] = font;
                    }
                    if (font != null) { _fonts.Add(font); First ??= f; }
                }
            }
        }

        static IEnumerable<int> Codes(string s) { for (int i = 0; i < s.Length; i++) { int c = s[i]; if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) c = char.ConvertToUtf32(s[i], s[++i]); if (c >= 32) yield return c; } }

        bool Find(int code, out FontFile font, out int glyph)
        {
            foreach (FontFile f in _fonts) { glyph = f.Glyph(code); if (glyph != 0) { font = f; return true; } }
            font = null; glyph = 0; return false;
        }

        public float Width(string s, float size) { float w = 0; foreach (int c in Codes(s)) w += Find(c, out FontFile f, out int g) ? f.Advance(g) * size / f.Em : size * 0.5f; return w; }

        /// <summary>One line of text. y is the middle of its capital letters or ideographs; anchor 0 = x is the left end, 0.5 the middle, 1 the right end. Narrower letters when it is wider than allowed, smaller ones when much wider.</summary>
        public float Text(Canvas to, string s, float x, float y, float size, int rgb, float anchor = 0f, float widest = float.MaxValue)
        {
            float w = Width(s, size), squeeze = 1f;
            if (w > widest) { float k = widest / w; squeeze = MathF.Max(k, 0.72f); size *= k / squeeze; w = widest; }
            // the middle of the line: half the height of a typical letter
            float mid = 0.36f; bool wide = false; foreach (int c in Codes(s)) wide |= c >= 0x2E80;
            if (Find(wide ? 0x56FD : 'H', out FontFile rf, out int rg))
            {
                var box = new Figure(); rf.Outline(rg, box, v => v); float lo = float.MaxValue, hi = float.MinValue;
                foreach (var (a, b) in box.Lines) { lo = MathF.Min(lo, a.Y); hi = MathF.Max(hi, a.Y); } if (hi > lo) mid = (lo + hi) / 2 / rf.Em;
            }
            float at = x - w * anchor, baseLine = y + mid * size; var path = new Figure();
            foreach (int c in Codes(s))
            {
                if (!Find(c, out FontFile f, out int g)) { at += size * 0.5f * squeeze; continue; }
                float k = size / f.Em, left = at; f.Outline(g, path, v => new Vector2(left + v.X * k * squeeze, baseLine - v.Y * k)); at += f.Advance(g) * k * squeeze;
            }
            to.Fill(path, rgb); return w;
        }
    }

    /// <summary>Pictures as the graphics card takes them: DXT1, with ready-made smaller sizes.</summary>
    public static class Dxt1
    {
        static ushort Pack(Vector3 c) => (ushort)(Clamp(c.X * 31 / 255, 31) << 11 | Clamp(c.Y * 63 / 255, 63) << 5 | Clamp(c.Z * 31 / 255, 31));
        static int Clamp(float v, int max) => Math.Max(0, Math.Min(max, (int)MathF.Round(v)));
        static Vector3 Unpack(ushort v) { int r = v >> 11, g = v >> 5 & 63, b = v & 31; return new Vector3(r << 3 | r >> 2, g << 2 | g >> 4, b << 3 | b >> 2); }

        /// <summary>The four colours of a block.</summary>
        internal static void Colors(byte[] from, int at, Vector3[] c)
        {
            ushort a = (ushort)(from[at] | from[at + 1] << 8), b = (ushort)(from[at + 2] | from[at + 3] << 8); c[0] = Unpack(a); c[1] = Unpack(b);
            if (a > b) { c[2] = (c[0] * 2 + c[1]) / 3; c[3] = (c[0] + c[1] * 2) / 3; } else { c[2] = (c[0] + c[1]) / 2; c[3] = default; }
        }

        /// <summary>Sixteen pixels into eight bytes.</summary>
        public static void Block(Vector3[] px, byte[] to, int at)
        {
            Vector3 mean = default, lo = new Vector3(255), hi = default; foreach (Vector3 p in px) { mean += p; lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); } mean /= 16;
            ushort best0 = 0, best1 = 0; uint bestIx = 0;
            if (lo == hi && Unpack(Pack(lo)) == lo) best0 = best1 = Pack(lo);
            else
            {
                Vector3 ax = hi - lo; if (ax.LengthSquared() < .5f) ax = Vector3.One;
                float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0; foreach (Vector3 p in px) { Vector3 d = p - mean; xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z; }
                for (int i = 0; i < 6; i++) { var q = new Vector3(xx * ax.X + xy * ax.Y + xz * ax.Z, xy * ax.X + yy * ax.Y + yz * ax.Z, xz * ax.X + yz * ax.Y + zz * ax.Z); if (q.LengthSquared() < 1e-6f) break; ax = Vector3.Normalize(q); }
                ax = Vector3.Normalize(ax); float a = 1e9f, b = -1e9f; foreach (Vector3 p in px) { float t = Vector3.Dot(p - mean, ax); a = MathF.Min(a, t); b = MathF.Max(b, t); }
                Vector3 e0 = mean + ax * (b - (b - a) / 32), e1 = mean + ax * (a + (b - a) / 32); float best = float.MaxValue;
                for (int pass = 0; pass < 3; pass++)
                {
                    ushort c0 = Pack(e0), c1 = Pack(e1); if (c0 < c1) { ushort s = c0; c0 = c1; c1 = s; }
                    Vector3 v0 = Unpack(c0), v1 = Unpack(c1), v2 = (v0 * 2 + v1) / 3, v3 = (v0 + v1 * 2) / 3; uint ix = 0; float err = 0, aa = 0, bb = 0, ab = 0; Vector3 ap = default, bp = default;
                    for (int i = 0; i < 16; i++)
                    {
                        float d0 = Vector3.DistanceSquared(px[i], v0), d1 = Vector3.DistanceSquared(px[i], v1), d2 = Vector3.DistanceSquared(px[i], v2), d3 = Vector3.DistanceSquared(px[i], v3), d = d0; int k = 0;
                        if (d1 < d) { d = d1; k = 1; } if (d2 < d) { d = d2; k = 2; } if (d3 < d) { d = d3; k = 3; }
                        if (c0 == c1) k = 0; ix |= (uint)k << (i * 2); err += d; float w = k == 0 ? 1 : k == 1 ? 0 : k == 2 ? 2 / 3f : 1 / 3f; aa += w * w; bb += (1 - w) * (1 - w); ab += w * (1 - w); ap += px[i] * w; bp += px[i] * (1 - w);
                    }
                    if (err < best) { best = err; best0 = c0; best1 = c1; bestIx = ix; }
                    float det = aa * bb - ab * ab; if (MathF.Abs(det) < 1e-4f) break; e0 = (ap * bb - bp * ab) / det; e1 = (bp * aa - ap * ab) / det;
                }
            }
            to[at] = (byte)best0; to[at + 1] = (byte)(best0 >> 8); to[at + 2] = (byte)best1; to[at + 3] = (byte)(best1 >> 8);
            to[at + 4] = (byte)bestIx; to[at + 5] = (byte)(bestIx >> 8); to[at + 6] = (byte)(bestIx >> 16); to[at + 7] = (byte)(bestIx >> 24);
        }

        static float Lin(float c) => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
        static float Srgb(float c) => c <= .0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;

        /// <summary>All sizes down to one pixel, one after the other.</summary>
        public static byte[] WithMips(Canvas c, out int mips)
        {
            var lin = new float[256]; for (int i = 0; i < 256; i++) lin[i] = Lin(i / 255f);
            var back = new byte[4097]; for (int i = 0; i <= 4096; i++) back[i] = (byte)(Srgb(i / 4096f) * 255f + .5f);
            var parts = new List<byte[]>(); int w = c.W, h = c.H; byte[] px = c.Px; int total = 0;
            while (true)
            {
                int bw = (w + 3) / 4, bh = (h + 3) / 4, sw = w, sh = h; byte[] src = px; var r = new byte[bw * bh * 8];
                System.Threading.Tasks.Parallel.For(0, bh, () => new Vector3[16], (by, _, p) =>
                {
                    for (int bx = 0; bx < bw; bx++)
                    {
                        for (int i = 0; i < 16; i++) { int k = (Math.Min(sh - 1, by * 4 + i / 4) * sw + Math.Min(sw - 1, bx * 4 + i % 4)) * 3; p[i] = new Vector3(src[k], src[k + 1], src[k + 2]); }
                        Block(p, r, (by * bw + bx) * 8);
                    }
                    return p;
                }, _ => { });
                parts.Add(r); total += r.Length; if (w == 1 && h == 1) break;
                int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2); var half = new byte[nw * nh * 3];
                for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) for (int k = 0; k < 3; k++)
                {
                    float s = 0; for (int j = 0; j < 4; j++) s += lin[src[(Math.Min(sh - 1, y * 2 + j / 2) * sw + Math.Min(sw - 1, x * 2 + j % 2)) * 3 + k]];
                    half[(y * nw + x) * 3 + k] = back[(int)(s * 1024f + .5f)];
                }
                px = half; w = nw; h = nh;
            }
            var all = new byte[total]; int at = 0; foreach (byte[] p in parts) { Buffer.BlockCopy(p, 0, all, at, p.Length); at += p.Length; }
            mips = parts.Count; return all;
        }
    }
}
