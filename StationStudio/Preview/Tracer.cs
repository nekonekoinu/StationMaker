using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

struct Rng { uint s; public Rng(uint seed) { s = seed * 747796405u + 2891336453u; F(); } public float F() { s = s * 747796405u + 2891336453u; uint w = ((s >> (int)((s >> 28) + 4)) ^ s) * 277803737u; return ((w >> 22) ^ w) * 2.3283064e-10f * .99999994f; } }

sealed class View { public string Name; public Vector3 Eye, At; public float Fov = 45, Exposure = 1; public bool Night; public Vector3 Sun = Vector3.Normalize(new(.62f, .60f, -.28f)); }

sealed class Tracer
{
    readonly Mesh _m; readonly Bvh _b; readonly Material[] _mat; readonly byte[] _signs; readonly View _v; readonly Vector3 _sunE;
    readonly int[] _lights; readonly float[] _cdf; readonly float _power;
    readonly Vector3[] _tan;

    public Tracer(Mesh m, Bvh b, Material[] mat, byte[] signs, View v)
    {
        _m = m; _b = b; _mat = mat; _signs = signs; _v = v; _sunE = v.Night ? Vector3.Zero : new Vector3(1f, .90f, .76f) * 5.6f;
        var l = new List<int>(); var c = new List<float>(); float p = 0;
        for (int i = 0; i < m.Triangles; i++) if (mat[(int)m.M[i]].Emit != default) { float a = Area(i); if (a < 1e-6f) continue; p += a; l.Add(i); c.Add(p); }
        _lights = l.ToArray(); _cdf = c.ToArray(); _power = p;
        _tan = new Vector3[m.Triangles];
        Parallel.For(0, m.Triangles, i =>
        {
            Vtx a = m.V[i * 3], q = m.V[i * 3 + 1], r = m.V[i * 3 + 2]; Vector2 d1 = q.UV - a.UV, d2 = r.UV - a.UV; float det = d1.X * d2.Y - d2.X * d1.Y;
            _tan[i] = MathF.Abs(det) < 1e-12f ? Vector3.UnitX : ((q.P - a.P) * d2.Y - (r.P - a.P) * d1.Y) / det;
        });
    }
    float Area(int i) => .5f * Vector3.Cross(_m.V[i * 3 + 1].P - _m.V[i * 3].P, _m.V[i * 3 + 2].P - _m.V[i * 3].P).Length();

    Vector3 Sky(Vector3 d, bool sun)
    {
        float y = MathF.Max(d.Y, 0), h = MathF.Pow(1 - y, 5);
        if (_v.Night)
        {
            float w = MathF.Max(0, Vector3.Dot(Vector3.Normalize(new(d.X, 0, d.Z)), Vector3.Normalize(new(-.6f, 0, .8f)))); var z = new Vector3(.018f, .034f, .085f); var hz = Vector3.Lerp(new(.07f, .09f, .16f), new(.62f, .27f, .13f), MathF.Pow(w, 1.6f) * .9f);
            return Vector3.Lerp(z, hz, MathF.Pow(1 - y, 4)) * 1.3f;
        }
        Vector3 c = Vector3.Lerp(new Vector3(.16f, .33f, .70f), new Vector3(.62f, .76f, .92f), h) * 1.15f; float cs = MathF.Max(0, Vector3.Dot(d, _v.Sun)); c += new Vector3(1f, .82f, .6f) * (.35f * MathF.Pow(cs, 24) + .12f * MathF.Pow(cs, 4));
        if (d.Y > .02f)
        {   // a light layer of clouds
            float k = 1f / (d.Y + .12f), u = d.X * k * .11f + .3f, v = d.Z * k * .11f + .6f; float n = Noise.Fbm(u, v, 8, 8, 6, 21), a = Noise.S(.02f, .42f, n) * Noise.S(.02f, .22f, d.Y) * .85f; c = Vector3.Lerp(c, new Vector3(1.25f, 1.22f, 1.18f) * (1 - .25f * a), a);
        }
        if (sun && cs > .99996f) c += new Vector3(60, 52, 42);
        return c;
    }

    static void Basis(Vector3 n, out Vector3 t, out Vector3 b) { float s = n.Z >= 0 ? 1 : -1, a = -1 / (s + n.Z), k = n.X * n.Y * a; t = new(1 + s * n.X * n.X * a, s * k, -s * n.X); b = new(k, s + n.Y * n.Y * a, -n.Y); }
    static float Lum(Vector3 c) => c.X * .2126f + c.Y * .7152f + c.Z * .0722f;

    // how much light gets through to a point tmax away; glass dims it instead of blocking
    float Vis(Vector3 o, Vector3 d, float tmax)
    {
        float k = 1;
        for (int i = 0; i < 10; i++)
        {
            if (!_b.Hit(o, d, tmax, out float t, out int id, out _, out _)) return k;
            var m = _mat[(int)_m.M[id]]; if (!m.Glass) { if (!m.Thin) return 0; k *= .35f; }
            else k *= .84f;
            o += d * (t + 1e-3f); tmax -= t + 1e-3f; if (tmax <= 0) return k;
        }
        return 0;
    }

    static Vector3 Eval(Vector3 n, Vector3 v, Vector3 l, Vector3 diff, Vector3 f0, float a)
    {
        float nl = Vector3.Dot(n, l), nv = MathF.Max(1e-3f, Vector3.Dot(n, v)); if (nl <= 0) return default;
        Vector3 h = Vector3.Normalize(v + l); float nh = MathF.Max(0, Vector3.Dot(n, h)), vh = MathF.Max(0, Vector3.Dot(v, h)), a2 = a * a, q = nh * nh * (a2 - 1) + 1, D = a2 / (MathF.PI * q * q);
        float G = .5f / (nl * MathF.Sqrt(nv * nv * (1 - a2) + a2) + nv * MathF.Sqrt(nl * nl * (1 - a2) + a2)); Vector3 F = f0 + (Vector3.One - f0) * MathF.Pow(1 - vh, 5);
        return (diff * (1 / MathF.PI) * (1 - MathF.Max(F.X, MathF.Max(F.Y, F.Z))) + F * (D * G)) * nl;
    }

    Vector3 Trace(Vector3 o, Vector3 d, ref Rng r, out Vector3 fAlb, out Vector3 fN, out float fZ, bool split = true)
    {
        Vector3 T = Vector3.One, L = default; fAlb = Vector3.One; fN = default; fZ = 1e4f; bool see = true, first = true; float dist = 0; int bounce = 0;
        for (int step = 0; step < 24 && bounce < 6; step++)
        {
            if (!_b.Hit(o, d, 1e6f, out float t, out int id, out float u, out float v)) { L += T * Sky(d, bounce == 0); break; }
            dist += t; Vtx A = _m.V[id * 3], B = _m.V[id * 3 + 1], C = _m.V[id * 3 + 2]; float w = 1 - u - v; Vector3 p = o + d * t, gn = Vector3.Normalize(Vector3.Cross(B.P - A.P, C.P - A.P));
            Vector3 n = Vector3.Normalize(A.N * w + B.N * u + C.N * v); if (Vector3.Dot(gn, n) < 0) gn = -gn; if (Vector3.Dot(gn, d) > 0) { gn = -gn; n = -n; }
            Material m = _mat[(int)_m.M[id]]; Vector2 uv = A.UV * w + B.UV * u + C.UV * v;
            if (m.Glass)
            {
                float c = MathF.Abs(Vector3.Dot(n, d)), F = .04f + .96f * MathF.Pow(1 - c, 5); F = 2 * F / (1 + F);
                if (split && bounce == 0 && F * Lum(T) > .015f && step < 6) { L += T * F * Trace(p + gn * 1e-3f, Vector3.Normalize(d - 2 * Vector3.Dot(d, n) * n), ref r, out _, out _, out _, false); T *= (1 - F) * new Vector3(.93f, .965f, .95f); o = p - gn * 1e-3f; }
                else if (r.F() < F) { d = Vector3.Normalize(d - 2 * Vector3.Dot(d, n) * n); o = p + gn * 1e-3f; bounce++; see = true; }
                else { T *= new Vector3(.93f, .965f, .95f); o = p - gn * 1e-3f; }
                continue;
            }
            Vector3 bas = m.Base; float rough = m.Rough, metal = m.Metal; Vector3 em = m.Emit;
            if (m.T != null)
            {
                m.T.Sample(uv, out Vector4 cr, out Vector4 nm); bas = new(cr.X, cr.Y, cr.Z); rough = cr.W; metal = nm.Z;
                Vector3 tx = _tan[id]; tx = tx - n * Vector3.Dot(tx, n); if (tx.LengthSquared() > 1e-10f) { tx = Vector3.Normalize(tx); Vector3 ty = Vector3.Cross(n, tx); Vector3 e2 = C.P - A.P; Vector2 q = C.UV - A.UV; if ((Vector3.Dot(e2, ty)) * q.Y + 0 < 0 && MathF.Abs(q.Y) > 1e-6f) ty = -ty; n = Vector3.Normalize(n + tx * Math.Clamp(nm.X, -1.5f, 1.5f) + ty * Math.Clamp(nm.Y, -1.5f, 1.5f)); if (Vector3.Dot(n, d) > -.02f) n = Vector3.Normalize(n - d * (Vector3.Dot(n, d) + .05f)); }
            }
            if (_m.M[id] == Mat.Grass) bas *= 1 + .55f * Noise.Fbm(p.X / 900f, p.Z / 900f, 40, 40, 5, 77);
            if (m.Sign) { bas = _m.M[id] == Mat.Name ? At(Plate, SignArt.PlateW, Plate.Length / 3 / SignArt.PlateW, uv) : SignAt(uv); em = bas * (_v.Night ? 1.6f : .55f); L += T * em; em = default; }
            if (m.Glow != default) { if (m.Shine == null) L += T * m.Glow; else { m.Shine.Sample(uv, out Vector4 sh, out _); L += T * m.Glow * new Vector3(sh.X, sh.Y, sh.Z); } }
            if (first) { first = false; fAlb = em != default ? Vector3.One : Vector3.Max(bas, new(.03f)); fN = n; fZ = dist; }
            if (em != default) { if (see) L += T * em; break; }
            if (m.Thin && r.F() < .4f) { n = -n; gn = -gn; }
            if (_v.Sun.Y > 0 && bounce == 0 && !_v.Night) { }
            Vector3 view = -d, f0 = Vector3.Lerp(new(.04f), bas, metal), diff = bas * (1 - metal); float al = MathF.Max(.02f, rough * rough); if (bounce > 0) al = MathF.Max(al, .08f); Vector3 org = p + gn * 1.5e-3f;
            if (_sunE != default)
            {
                Basis(_v.Sun, out Vector3 sx, out Vector3 sy); float a = r.F() * 6.2831853f, q = MathF.Sqrt(r.F()) * .009f; Vector3 l = Vector3.Normalize(_v.Sun + sx * (q * MathF.Cos(a)) + sy * (q * MathF.Sin(a)));
                if (Vector3.Dot(l, gn) > 0) { Vector3 f = Eval(n, view, l, diff, f0, al); if (Lum(f) > 1e-5f) { float k = Vis(org, l, 1e6f); if (k > 0) L += Cap(T * f * _sunE * k, bounce); } }
            }
            if (_power > 0)
            {
                // pick one of eight candidate lights by how much it would give here
                float sum = 0, best = 0; int li = -1; Vector3 bl = default; float bd = 0;
                for (int k = 0; k < 8; k++)
                {
                    int c = Array.BinarySearch(_cdf, r.F() * _power); if (c < 0) c = ~c; c = _lights[Math.Min(c, _lights.Length - 1)]; float a = MathF.Sqrt(r.F()), b = r.F();
                    Vector3 q = _m.V[c * 3].P * (1 - a) + _m.V[c * 3 + 1].P * (a * (1 - b)) + _m.V[c * 3 + 2].P * (a * b), l = q - org; float d2 = MathF.Max(l.LengthSquared(), 1e-4f), dl = MathF.Sqrt(d2); l /= dl; float cl = -Vector3.Dot(_m.V[c * 3].N, l), cs = Vector3.Dot(n, l);
                    float w8 = cl <= 0 || cs <= 0 || Vector3.Dot(l, gn) <= 0 ? 0 : cl * (cs + .02f) / MathF.Max(d2, .02f); sum += w8; if (w8 > 0 && r.F() * sum < w8) { best = w8; li = c; bl = l; bd = dl; }
                }
                if (li >= 0)
                {
                    float cl = -Vector3.Dot(_m.V[li * 3].N, bl); Vector3 f = Eval(n, view, bl, diff, f0, al);
                    if (Lum(f) > 1e-7f) { float k = Vis(org, bl, bd - 2e-3f); if (k > 0) L += Cap(T * f * _mat[(int)_m.M[li]].Emit * (k * cl / MathF.Max(bd * bd, .02f) * (sum / 8 * _power / best)), bounce); }
                }
            }
            // next direction
            float nv = MathF.Max(1e-3f, Vector3.Dot(n, view)); Vector3 Fv = f0 + (Vector3.One - f0) * MathF.Pow(1 - nv, 5) * (1 - rough * .7f); float ps = Math.Clamp(Lum(Fv) / (Lum(Fv) + Lum(diff) + 1e-4f), .08f, metal > .5f ? .98f : .9f);
            Basis(n, out Vector3 bx, out Vector3 by);
            if (r.F() < ps)
            {
                float e1 = r.F(), e2 = r.F(), ct = MathF.Sqrt((1 - e1) / (1 + (al * al - 1) * e1)), stt = MathF.Sqrt(MathF.Max(0, 1 - ct * ct)); Vector3 h = bx * (stt * MathF.Cos(6.2831853f * e2)) + by * (stt * MathF.Sin(6.2831853f * e2)) + n * ct; float vh = Vector3.Dot(view, h); if (vh <= 0) break;
                Vector3 l = 2 * vh * h - view; float nl = Vector3.Dot(n, l); if (nl <= 0 || Vector3.Dot(gn, l) <= 0) break; Vector3 F = f0 + (Vector3.One - f0) * MathF.Pow(1 - vh, 5); float a2 = al * al, G2 = 2 * nl * nv / (nl * MathF.Sqrt(nv * nv * (1 - a2) + a2) + nv * MathF.Sqrt(nl * nl * (1 - a2) + a2));
                T *= F * MathF.Min(4f, G2 * vh / (nv * ct)) / ps; d = l; see = al < .03f && bounce == 0;
            }
            else { float e1 = r.F(), e2 = 6.2831853f * r.F(), q = MathF.Sqrt(e1); d = Vector3.Normalize(bx * (q * MathF.Cos(e2)) + by * (q * MathF.Sin(e2)) + n * MathF.Sqrt(1 - e1)); if (Vector3.Dot(d, gn) <= 0) break; T *= diff / (1 - ps); see = false; }
            o = org; bounce++;
            if (bounce > 2) { float q = MathF.Min(.95f, MathF.Max(T.X, MathF.Max(T.Y, T.Z))); if (r.F() > q) break; T /= q; }
        }
        return L;
    }
    static Vector3 Cap(Vector3 c, int bounce) { float m = bounce == 0 ? 25 : 4, l = MathF.Max(c.X, MathF.Max(c.Y, c.Z)); return l > m ? c * (m / l) : c; }
    public static byte[] Plate;
    static Vector3 At(byte[] p, int w, int h, Vector2 uv) { int x = Math.Clamp((int)(uv.X * w), 0, w - 1), y = Math.Clamp((int)(uv.Y * h), 0, h - 1), i = (y * w + x) * 3; return new(Tex.Lin(p[i] / 255f), Tex.Lin(p[i + 1] / 255f), Tex.Lin(p[i + 2] / 255f)); }
    Vector3 SignAt(Vector2 uv) { int x = Math.Clamp((int)(uv.X * SignArt.AtlasW), 0, SignArt.AtlasW - 1), y = Math.Clamp((int)(uv.Y * SignArt.AtlasH), 0, SignArt.AtlasH - 1), i = (y * SignArt.AtlasW + x) * 3; return new(Tex.Lin(_signs[i] / 255f), Tex.Lin(_signs[i + 1] / 255f), Tex.Lin(_signs[i + 2] / 255f)); }

    public void Render(int W, int H, int spp, string file)
    {
        var col = new Vector3[W * H]; var alb = new Vector3[W * H]; var nor = new Vector3[W * H]; var z = new float[W * H];
        Vector3 f = Vector3.Normalize(_v.At - _v.Eye), rt = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, f)), up = Vector3.Cross(f, rt); float th = MathF.Tan(_v.Fov * MathF.PI / 360), asp = W / (float)H; Vector3 haze = _v.Night ? new(.05f, .06f, .10f) : new(.66f, .78f, .92f);
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                var r = new Rng((uint)(y * W + x) * 9781u + 7u); Vector3 c = default, a = default, n = default; float d = 0;
                for (int s = 0; s < spp; s++)
                {
                    float px = (2 * (x + r.F()) / W - 1) * th * asp, py = (1 - 2 * (y + r.F()) / H) * th; Vector3 q = Trace(_v.Eye, Vector3.Normalize(f + rt * px + up * py), ref r, out var fa, out var fn, out float fz); if (!float.IsFinite(q.X + q.Y + q.Z)) q = default;
                    // clamping single samples below keeps stray sparks out
                    if (fz < 9e3f) q = Vector3.Lerp(haze, q, MathF.Exp(-fz / 3200)); c += Vector3.Min(q, new(10f / _v.Exposure)); a += fa; n += fn; d += MathF.Min(fz, 1e4f);
                }
                int i = y * W + x; col[i] = c / spp; alb[i] = a / spp; nor[i] = n / spp; z[i] = d / spp;
            }
        });
        Denoise(col, alb, nor, z, W, H, spp);
        // a touch of glow, then filmic tone mapping
        var glow = Blur(col, W, H, Math.Max(2, H / 90)); var px8 = new byte[H * (W * 3 + 1)];
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { Vector3 c = (col[y * W + x] * .96f + glow[y * W + x] * .05f) * _v.Exposure; float vx = (x + .5f) / W - .5f, vy = (y + .5f) / H - .5f; c *= 1 - .35f * (vx * vx + vy * vy); c = Aces(c); int o = y * (W * 3 + 1) + 1 + x * 3; px8[o] = B(c.X); px8[o + 1] = B(c.Y); px8[o + 2] = B(c.Z); } });
        Png(file, W, H, px8);
    }
    static byte B(float c) { c = c <= .0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f; return (byte)Math.Clamp((int)(c * 255 + .5f), 0, 255); }
    static Vector3 Aces(Vector3 c)
    {
        Vector3 v = new(Vector3.Dot(c, new(.59719f, .35458f, .04823f)), Vector3.Dot(c, new(.07600f, .90834f, .01566f)), Vector3.Dot(c, new(.02840f, .13383f, .83777f)));
        Vector3 a = v * (v + new Vector3(.0245786f)) - new Vector3(.000090537f), b = v * (.983729f * v + new Vector3(.4329510f)) + new Vector3(.238081f); v = a / b;
        return Vector3.Clamp(new(Vector3.Dot(v, new(1.60475f, -.53108f, -.07367f)), Vector3.Dot(v, new(-.10208f, 1.10813f, -.00605f)), Vector3.Dot(v, new(-.00327f, -.07276f, 1.07602f))), Vector3.Zero, Vector3.One);
    }
    static Vector3[] Blur(Vector3[] s, int W, int H, int r)
    {
        var a = new Vector3[W * H]; var b = new Vector3[W * H]; var k = new float[2 * r + 1]; float sum = 0; for (int i = -r; i <= r; i++) sum += k[i + r] = MathF.Exp(-i * i * 4f / (r * r)); for (int i = 0; i <= 2 * r; i++) k[i] /= sum;
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { Vector3 c = default; for (int i = -r; i <= r; i++) c += s[y * W + Math.Clamp(x + i, 0, W - 1)] * k[i + r]; a[y * W + x] = c; } });
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { Vector3 c = default; for (int i = -r; i <= r; i++) c += a[Math.Clamp(y + i, 0, H - 1) * W + x] * k[i + r]; b[y * W + x] = c; } });
        return b;
    }
    static void Denoise(Vector3[] c, Vector3[] a, Vector3[] n, float[] z, int W, int H, int spp)
    {
        var s = new Vector3[W * H]; for (int i = 0; i < s.Length; i++) s[i] = c[i] / (a[i] + new Vector3(.02f)); float sig = 6f / MathF.Sqrt(spp); float[] k = { .375f, .25f, .0625f };
        for (int it = 0; it < 4; it++)
        {
            int st = 1 << it; var src = s; var dst = new Vector3[W * H]; float sl = sig / (1 << it);
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; Vector3 sum = default; float ws = 0; float l0 = Lum(src[i]);
                    for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
                    {
                        int xx = x + dx * st, yy = y + dy * st; if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue; int j = yy * W + xx;
                        float dn = MathF.Max(0, 1 - (n[i] - n[j]).LengthSquared() * 4), dz = MathF.Abs(z[i] - z[j]) / (z[i] * .02f * st + .02f), da = (a[i] - a[j]).LengthSquared() * 60, dl = MathF.Abs(l0 - Lum(src[j])) / (sl * (l0 + .08f) + 1e-4f);
                        float w = k[Math.Abs(dx)] * k[Math.Abs(dy)] * dn * dn * MathF.Exp(-dz - da - dl); sum += src[j] * w; ws += w;
                    }
                    dst[i] = ws > 1e-6f ? sum / ws : src[i];
                }
            });
            s = dst;
        }
        for (int i = 0; i < s.Length; i++) c[i] = s[i] * (a[i] + new Vector3(.02f));
    }
    public static void Png(string file, int W, int H, byte[] raw)
    {
        using var fs = File.Create(file); fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }); var tab = new uint[256]; for (uint i = 0; i < 256; i++) { uint c = i; for (int j = 0; j < 8; j++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; tab[i] = c; }
        byte[] BE(int v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        void Chunk(string t, byte[] d) { var q = new byte[4 + d.Length]; for (int i = 0; i < 4; i++) q[i] = (byte)t[i]; d.CopyTo(q, 4); uint c = ~0u; foreach (byte b in q) c = tab[(c ^ b) & 255] ^ (c >> 8); fs.Write(BE(d.Length)); fs.Write(q); fs.Write(BE((int)~c)); }
        var h = new byte[13]; BE(W).CopyTo(h, 0); BE(H).CopyTo(h, 4); h[8] = 8; h[9] = 2; Chunk("IHDR", h); var ms = new MemoryStream(); using (var zl = new ZLibStream(ms, CompressionLevel.Optimal, true)) zl.Write(raw); Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }
}
