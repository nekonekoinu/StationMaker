using System;
using System.Numerics;

namespace StationStudio
{
    /// <summary>Screens of a man's chest height along the edges of the platforms, with sliding doors where those of a train are.</summary>
    public static partial class ModernStation
    {
        static void PlatformDoors(MeshBuilder b, StationSpec s)
        {
            float h = s.PlatformTop, x0 = s.Edge + 0.07f, x1 = x0 + 0.20f, xm = (x0 + x1) / 2f, a = s.Wait0, c = s.Wait1; int n = Math.Max(1, (int)MathF.Round((c - a) / 6.4f)); float d = (c - a) / n; const float half = 1.15f, high = 1.28f;
            foreach (Face f in Faces(s))
            {
                b.X = f.X; var off = Uncovered(s, f.Of); bool Without(int i) => off != null && off.Exists(o => o.A < a + (i + 1) * d && o.C > a + i * d);      // nothing where an island is thin
                if (b.Lod == 2) { for (int i = 0; i < n; i++) { int e = i; while (e < n && !Without(e)) e++; if (e > i) b.Box(x0, x1, h, h + high, a + i * d, e == n ? c : a + e * d, Mat.SteelWhite); i = e; } continue; }
                for (int i = 0; i < n; i++)
                {
                    if (Without(i)) continue; float z = a + (i + 0.5f) * d, p = a + i * d + 0.01f, q = p + d - 0.02f;
                    foreach (int g in new[] { -1, 1 })
                    {
                        // the case the door slides into, a window in it; the rest of the way a plain screen
                        float u = z + g * half, v = g < 0 ? p : q, e = u + g * 1.25f; if (g * (v - e) < 0.05f) e = v; float l = MathF.Min(u, e), r = MathF.Max(u, e);
                        b.Box(x0, x1, h, h + high, l, r, Mat.SteelWhite, b.Lod == 0 ? 0.02f : 0f, MeshBuilder.Skip.NegY); b.Box(x0 - 0.004f, x1 + 0.004f, h + high - 0.20f, h + high - 0.11f, l + 0.02f, r - 0.02f, Mat.TrainStripe);
                        if (b.Lod == 0) { b.Box(x1, x1 + 0.012f, h + 0.45f, h + 0.95f, l + 0.18f, r - 0.18f, Mat.SteelDark, 0.004f); b.Box(x0 - 0.012f, x0, h + 0.45f, h + 0.95f, l + 0.18f, r - 0.18f, Mat.SteelDark, 0.004f); b.Box(xm - 0.03f, xm + 0.03f, h + high, h + high + 0.06f, u + g * 0.10f - 0.03f, u + g * 0.10f + 0.03f, Mat.LedWarm); }
                        if (MathF.Abs(v - e) > 0.05f)
                        {
                            float j = MathF.Min(e, v), k = MathF.Max(e, v); b.Box(xm - 0.05f, xm + 0.05f, h, h + 0.14f, j, k, Mat.SteelWhite); b.Box(xm - 0.04f, xm + 0.04f, h + high - 0.10f, h + high - 0.03f, j, k, Mat.SteelWhite);
                            b.Quad(P(xm, h + 0.14f, j), P(xm, h + 0.14f, k), P(xm, h + high - 0.10f, k), P(xm, h + high - 0.10f, j), Vector3.UnitX, Mat.Glass);
                        }
                        // the door, shut
                        float o = MathF.Min(z, u), w = MathF.Max(z, u); b.Box(xm - 0.025f, xm + 0.025f, h + 0.03f, h + 0.13f, o + 0.005f, w, Mat.Stainless); b.Box(xm - 0.025f, xm + 0.025f, h + high - 0.12f, h + high - 0.05f, o + 0.005f, w, Mat.Stainless); b.Box(xm - 0.025f, xm + 0.025f, h + 0.13f, h + high - 0.12f, z + (g > 0 ? 0.005f : -0.055f), z + (g > 0 ? 0.055f : -0.005f), Mat.SteelDark);
                        b.Quad(P(xm, h + 0.13f, o + 0.05f), P(xm, h + 0.13f, w), P(xm, h + high - 0.12f, w), P(xm, h + high - 0.12f, o + 0.05f), Vector3.UnitX, Mat.Glass);
                    }
                }
            }
            b.X = Matrix4x4.Identity;
        }
    }
}
