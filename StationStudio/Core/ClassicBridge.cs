using System;
using System.Collections.Generic;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>
    /// Footbridges and stairs of a classic station: girders of riveted iron, walls of painted boards with a row of windows, and boards inside
    /// up to the sills. Where people walk is the same as in all others.
    /// </summary>
    public static partial class ModernStation
    {
        const float BoardSill = 1.02f, BoardHead = 2.18f;

        /// <summary>One side of a piece of the bridge from a to c, at z; dir: which way is out. open: the way to a stair.</summary>
        static void ClassicBridgeSide(MeshBuilder b, float a, float c, float y, float top, float z, int dir, bool open)
        {
            bool near = b.Lod == 0, far = b.Lod == 2; float l = MathF.Min(z, z + dir * 0.10f), r = MathF.Max(z, z + dir * 0.10f); Vector3 n = P(0, 0, dir);
            // the girder: a web with flanges and ribs
            b.Box(a, c, y - 0.78f, y + 0.12f, MathF.Min(z - dir * 0.006f, z + dir * 0.05f), MathF.Max(z - dir * 0.006f, z + dir * 0.05f), A.Steel);
            if (!far) foreach (float at in new[] { y - 0.80f, y + 0.06f }) b.Box(a, c, at, at + 0.07f, MathF.Min(z - dir * 0.02f, z + dir * 0.17f), MathF.Max(z - dir * 0.02f, z + dir * 0.17f), A.Steel);
            int parts = Math.Max(1, (int)MathF.Round((c - a) / 1.55f)); float d = (c - a) / parts; if (!far) for (int i = 0; i <= parts; i++) { float x = a + i * d; b.Box(MathF.Max(a, x - 0.03f), MathF.Min(c, x + 0.03f), y - 0.74f, y + 0.07f, MathF.Min(z + dir * 0.05f, z + dir * 0.14f), MathF.Max(z + dir * 0.05f, z + dir * 0.14f), A.Steel); }
            if (near) { float f = z + dir * 0.054f; var k = new ClassicKit(b, b.X); foreach (float at in new[] { y - 0.73f, y - 0.19f }) k.Strip(P(a, at, f), P(c, at, f), P(c, at + 0.25f, f), P(a, at + 0.25f, f), n, A.Plate, a); b.UVOrigin = Vector2.Zero; }
            b.Box(a, c, y + BoardHead, top + 0.1f, l, r, A.Cream); if (open) return;
            Boarded(b, a, c, y + 0.12f, y + BoardSill, z, dir); if (c - a < 0.5f) { b.Box(a, c, y + BoardSill, y + BoardHead, l, r, A.Cream); return; }
            Sashes(b, a, c, y + BoardSill, y + BoardHead, z, dir);
        }

        /// <summary>Upright boards under the windows: painted outside, dark wood inside with a rail on top.</summary>
        static void Boarded(MeshBuilder b, float a, float c, float y0, float y1, float z, int dir)
        {
            float l = MathF.Min(z, z + dir * 0.08f), r = MathF.Max(z, z + dir * 0.08f); b.Box(a, c, y0, y1, l, r, A.Cream); if (b.Lod == 2) return;
            float o = z + dir * 0.08f; b.Box(a, c, y1 - 0.02f, y1 + 0.05f, MathF.Min(z - dir * 0.06f, z + dir * 0.15f), MathF.Max(z - dir * 0.06f, z + dir * 0.15f), A.Cream);
            b.Box(a, c, y0 - 0.12f, y1 - 0.02f, MathF.Min(z, z - dir * 0.025f), MathF.Max(z, z - dir * 0.025f), A.Walnut); if (b.Lod > 0) return;
            int n = Math.Max(1, (int)MathF.Round((c - a) / 0.26f)); for (int i = 1; i < n; i++) { float x = a + (c - a) * i / n; b.Box(x - 0.012f, x + 0.012f, y0, y1 - 0.02f, MathF.Min(o, o + dir * 0.016f), MathF.Max(o, o + dir * 0.016f), A.Cream, 0f); }
        }

        /// <summary>A row of windows, each of two sashes with small panes in the upper one.</summary>
        static void Sashes(MeshBuilder b, float a, float c, float y0, float y1, float z, int dir)
        {
            float l = MathF.Min(z, z + dir * 0.10f), r = MathF.Max(z, z + dir * 0.10f), m = z + dir * 0.05f; int n = Math.Max(1, (int)MathF.Round((c - a) / 1.35f)); float d = (c - a) / n, half = (y0 + y1) / 2f;
            for (int i = 0; i <= n; i++) { float x = a + i * d; b.Box(MathF.Max(a, x - 0.13f), MathF.Min(c, x + 0.13f), y0, y1, l, r, A.Cream, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); }
            for (int i = 0; i < n; i++)
            {
                float p = a + i * d + 0.13f, q = a + (i + 1) * d - 0.13f; b.Quad(P(p, y0, m), P(q, y0, m), P(q, y1, m), P(p, y1, m), P(0, 0, dir), Mat.Glass); if (b.Lod == 2) continue;
                b.Box(p, q, half - 0.025f, half + 0.025f, m - 0.025f, m + 0.025f, A.Cream); if (b.Lod > 0) continue;
                foreach (float x in new[] { p, q - 0.045f }) b.Box(x, x + 0.045f, y0, y1, m - 0.02f, m + 0.02f, A.Cream, 0f); for (int k = 1; k < 3; k++) { float x = p + (q - p) * k / 3f; b.Box(x - 0.011f, x + 0.011f, half, y1, m - 0.013f, m + 0.013f, A.Cream, 0f); }
            }
        }

        /// <summary>The end of the bridge at x, looking out to "way".</summary>
        static void ClassicBridgeEnd(MeshBuilder b, float x, float way, float y, float top, float z0, float z1)
        {
            b.Box(x - 0.05f, x + 0.05f, y - 0.78f, y + 0.12f, z0, z1, A.Steel); b.Box(x - 0.05f, x + 0.05f, y + 0.12f, y + BoardSill, z0, z1, A.Cream); b.Box(x - 0.05f, x + 0.05f, y + BoardHead, top + 0.1f, z0, z1, A.Cream); float a = z0 + 0.35f, c = z1 - 0.35f, half = (y + BoardSill + y + BoardHead) / 2f;
            foreach (var (p, q) in new[] { (z0, a), (c, z1) }) b.Box(x - 0.05f, x + 0.05f, y + BoardSill, y + BoardHead, p, q, A.Cream, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
            b.Quad(P(x, y + BoardSill, a), P(x, y + BoardSill, c), P(x, y + BoardHead, c), P(x, y + BoardHead, a), P(way, 0, 0), Mat.Glass); if (b.Lod == 2) return;
            b.Box(x - 0.025f, x + 0.025f, half - 0.025f, half + 0.025f, a, c, A.Cream); foreach (float t in new[] { 1f / 3f, 2f / 3f }) { float z = a + (c - a) * t; b.Box(x - 0.04f, x + 0.04f, y + BoardSill, y + BoardHead, z - 0.04f, z + 0.04f, A.Cream, 0f); }
        }

        /// <summary>One side of a stair, at x: boards along the steps, windows that go down with them.</summary>
        static void ClassicFlight(MeshBuilder b, float x, Vector3 n, int parts, float dt, Func<float, float> z, Func<float, float> line, Func<float, float> roof)
        {
            const float sill = 1.12f, head = 0.28f, t0 = 0.045f;
            void Band(float a, float c, float ya, float yc, float ha, float hc, float off, Vector3 to, Mat m) { Vector3 o = n * off; b.Quad(P(x, ya, z(a)) + o, P(x, yc, z(c)) + o, P(x, hc, z(c)) + o, P(x, ha, z(a)) + o, to, m); }
            for (int i = 0; i < parts; i++)
            {
                float a = i * dt, c = a + dt, la = line(a), lc = line(c), ra = roof(a), rc = roof(c);
                Band(a, c, la + 0.14f, lc + 0.14f, la + sill, lc + sill, t0, n, A.Cream); Band(a, c, la + 0.14f, lc + 0.14f, la + sill, lc + sill, -t0, -n, b.Lod < 2 ? A.Walnut : A.Cream);
                Band(a, c, ra - head, rc - head, ra, rc, t0, n, A.Cream); Band(a, c, ra - head, rc - head, ra, rc, -t0, -n, A.Cream); Band(a, c, la + sill, lc + sill, ra - head, rc - head, 0f, n, Mat.Glass); if (b.Lod == 2) continue;
                Vector3 up = Vector3.UnitX; b.Beam(P(x, la + sill, z(a)), P(x, lc + sill, z(c)), 0.14f, 0.05f, A.Cream, up: up, caps: false, chamfer: 0f); float ma = (la + sill + ra - head) / 2f, mc = (lc + sill + rc - head) / 2f; b.Beam(P(x, ma, z(a)), P(x, mc, z(c)), 0.05f, 0.05f, A.Cream, up: up, caps: false, chamfer: 0f); if (b.Lod > 0) continue;
                for (int k = 1; k < 3; k++) { float t = a + dt * k / 3f, w = k / 3f; b.Beam(P(x, ma + (mc - ma) * w, z(t)), P(x, ra - head + (rc - ra) * w, z(t)), 0.022f, 0.024f, A.Cream, up: up, caps: false, chamfer: 0f); }
            }
            for (int i = 0; i <= parts; i++) { float t = i * dt; b.Beam(P(x, line(t) + 0.10f, z(t)), P(x, roof(t) + 0.02f, z(t)), 0.10f, 0.20f, A.Cream, up: Vector3.UnitX, chamfer: 0f); }
        }
    }
}
