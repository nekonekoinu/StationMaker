using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Triangle tree for ray queries: binned surface-area build, parallel at the top.</summary>
sealed unsafe class Bvh
{
    struct Node { public Vector3 Min; public int First; public Vector3 Max; public int Count; }   // Count 0: children at First, First+1
    struct Tr { public Vector3 A; public int Id; public Vector3 E1; public float p0; public Vector3 E2; public float p1; }
    readonly Node[] _n; readonly Tr[] _t; int _used = 1;
    readonly Vector3[] _lo, _hi, _c; readonly int[] _ix;

    public Bvh(Mesh m)
    {
        int n = m.Triangles; _lo = new Vector3[n]; _hi = new Vector3[n]; _c = new Vector3[n]; _ix = new int[n]; _n = new Node[2 * n + 2];
        Parallel.For(0, n, i => { Vector3 a = m.V[i * 3].P, b = m.V[i * 3 + 1].P, c = m.V[i * 3 + 2].P; _lo[i] = Vector3.Min(a, Vector3.Min(b, c)); _hi[i] = Vector3.Max(a, Vector3.Max(b, c)); _c[i] = (_lo[i] + _hi[i]) * .5f; _ix[i] = i; });
        Build(0, 0, n, 0);
        _t = new Tr[n];
        for (int i = 0; i < n; i++) { int k = _ix[i]; Vector3 a = m.V[k * 3].P; _t[i] = new Tr { A = a, Id = k, E1 = m.V[k * 3 + 1].P - a, E2 = m.V[k * 3 + 2].P - a }; }
    }

    static float Area(Vector3 d) => d.X * d.Y + d.Y * d.Z + d.Z * d.X;
    static float G(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;

    void Build(int node, int first, int count, int depth)
    {
        Vector3 lo = new(1e30f), hi = new(-1e30f), cl = lo, ch = hi;
        for (int i = first; i < first + count; i++) { int k = _ix[i]; lo = Vector3.Min(lo, _lo[k]); hi = Vector3.Max(hi, _hi[k]); cl = Vector3.Min(cl, _c[k]); ch = Vector3.Max(ch, _c[k]); }
        _n[node] = new Node { Min = lo, Max = hi, First = first, Count = count };
        if (count <= 2) return;
        const int B = 16; float best = Area(hi - lo) * count; int ba = -1, bs = 0;
        Span<int> cnt = stackalloc int[B]; Span<Vector3> mn = stackalloc Vector3[B], mx = stackalloc Vector3[B]; Span<float> right = stackalloc float[B];
        for (int a = 0; a < 3; a++)
        {
            float o = G(cl, a), e = G(ch, a) - o; if (e < 1e-6f) continue; float sc = B * .9999f / e;
            cnt.Clear(); mn.Fill(new(1e30f)); mx.Fill(new(-1e30f));
            for (int i = first; i < first + count; i++) { int k = _ix[i], q = (int)((G(_c[k], a) - o) * sc); cnt[q]++; mn[q] = Vector3.Min(mn[q], _lo[k]); mx[q] = Vector3.Max(mx[q], _hi[k]); }
            Vector3 l = new(1e30f), h = new(-1e30f); int c = 0;
            for (int i = B - 1; i > 0; i--) { l = Vector3.Min(l, mn[i]); h = Vector3.Max(h, mx[i]); c += cnt[i]; right[i] = c > 0 ? Area(h - l) * c : 0; }
            l = new(1e30f); h = new(-1e30f); c = 0;
            for (int i = 0; i < B - 1; i++) { l = Vector3.Min(l, mn[i]); h = Vector3.Max(h, mx[i]); c += cnt[i]; if (c == 0 || c == count) continue; float cost = Area(h - l) * c + right[i + 1] + Area(hi - lo) * .6f; if (cost < best) { best = cost; ba = a; bs = i; } }
        }
        int mid;
        if (ba < 0) { if (count <= 6) return; mid = first + count / 2; }
        else
        {
            float o = G(cl, ba), sc = B * .9999f / (G(ch, ba) - o); int i = first, j = first + count - 1;
            while (i <= j) { if ((int)((G(_c[_ix[i]], ba) - o) * sc) <= bs) i++; else { (_ix[i], _ix[j]) = (_ix[j], _ix[i]); j--; } }
            mid = i; if (mid == first || mid == first + count) mid = first + count / 2;
        }
        int ch0 = System.Threading.Interlocked.Add(ref _used, 2) - 2; _n[node].First = ch0; _n[node].Count = 0;
        if (depth < 6 && count > 4000) Parallel.Invoke(() => Build(ch0, first, mid - first, depth + 1), () => Build(ch0 + 1, mid, first + count - mid, depth + 1));
        else { Build(ch0, first, mid - first, depth + 1); Build(ch0 + 1, mid, first + count - mid, depth + 1); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float Slab(in Node n, Vector3 o, Vector3 inv, float tmax)
    {
        Vector3 a = (n.Min - o) * inv, b = (n.Max - o) * inv, l = Vector3.Min(a, b), h = Vector3.Max(a, b);
        float t0 = MathF.Max(MathF.Max(l.X, l.Y), MathF.Max(l.Z, 0)), t1 = MathF.Min(MathF.Min(h.X, h.Y), MathF.Min(h.Z, tmax));
        return t0 <= t1 ? t0 : float.MaxValue;
    }

    public bool Hit(Vector3 o, Vector3 d, float tmax, out float t, out int id, out float u, out float v, bool any = false)
    {
        t = tmax; id = -1; u = v = 0; Vector3 inv = new(1f / d.X, 1f / d.Y, 1f / d.Z); int* st = stackalloc int[96]; int sp = 0, cur = 0;
        fixed (Node* N = _n) fixed (Tr* T = _t)
        {
            while (true)
            {
                Node* n = N + cur;
                if (n->Count > 0)
                {
                    for (int i = n->First, e = i + n->Count; i < e; i++)
                    {
                        Tr* q = T + i; Vector3 p = Vector3.Cross(d, q->E2); float det = Vector3.Dot(q->E1, p); if (det > -1e-12f && det < 1e-12f) continue;
                        float f = 1 / det; Vector3 s = o - q->A; float uu = f * Vector3.Dot(s, p); if (uu < 0 || uu > 1) continue;
                        Vector3 r = Vector3.Cross(s, q->E1); float vv = f * Vector3.Dot(d, r); if (vv < 0 || uu + vv > 1) continue;
                        float tt = f * Vector3.Dot(q->E2, r); if (tt > 1e-4f && tt < t) { t = tt; id = q->Id; u = uu; v = vv; if (any) return true; }
                    }
                }
                else
                {
                    int l = n->First; float a = Slab(N[l], o, inv, t), b = Slab(N[l + 1], o, inv, t); int near = l, far = l + 1; if (b < a) { (a, b) = (b, a); (near, far) = (far, near); }
                    if (a != float.MaxValue) { cur = near; if (b != float.MaxValue) st[sp++] = far; continue; }
                }
                if (sp == 0) break; cur = st[--sp];
            }
        }
        return id >= 0;
    }
}
