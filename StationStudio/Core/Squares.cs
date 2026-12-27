using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// More kinds of squares beside the one in front of the station (Mall.Stone and on), after what is common to well known ones: a clear way at
    /// least 4.5 m wide through the middle, seats along the edges and round the trees, light from slim masts, and one thing to remember it by.
    /// All of them are in the frame of the lot: the street is at z1.
    /// </summary>
    public static partial class ModernStation
    {
        const float ClearWay = 4.5f;

        /// <summary>A flat piece with an edge, so high over the paving.</summary>
        static void Slab(MeshBuilder b, float x0, float x1, float z0, float z1, float y0, float y1, Mat m, float bevel = 0f) => b.Box(x0, x1, y0, y1, z0, z1, m, bevel, MeshBuilder.Skip.NegY);

        /// <summary>Lines of another stone in the paving, along and across.</summary>
        static void Bands(MeshBuilder b, float x0, float x1, float z0, float z1, float y, float every)
        {
            if (b.Lod == 2) return; const float half = 0.16f, up = 0.006f; int nx = Math.Max(1, (int)MathF.Round((x1 - x0) / every)), nz = Math.Max(1, (int)MathF.Round((z1 - z0) / every));
            for (int i = 1; i < nx; i++) { float x = x0 + (x1 - x0) * i / nx; b.Quad(P(x - half, y + up, z0), P(x + half, y + up, z0), P(x + half, y + up, z1), P(x - half, y + up, z1), Vector3.UnitY, Mat.Coping); }
            for (int i = 1; i < nz; i++) { float z = z0 + (z1 - z0) * i / nz; b.Quad(P(x0, y + up + 0.003f, z - half), P(x1, y + up + 0.003f, z - half), P(x1, y + up + 0.003f, z + half), P(x0, y + up + 0.003f, z + half), Vector3.UnitY, Mat.Coping); }
        }

        /// <summary>A block of stone with a tree in it; its rim is a wooden seat.</summary>
        static void TreeSeat(MeshBuilder b, float x, float z, float half, float y, int seed)
        {
            const float seat = 0.62f, high = 0.40f; float i = half - seat; Slab(b, x - half + 0.10f, x + half - 0.10f, z - half + 0.10f, z + half - 0.10f, y, y + 0.10f, Mat.SteelDark); Slab(b, x - half, x + half, z - half, z + half, y + 0.08f, y + high, Mat.Coping, 0.03f);
            float t = y + high + 0.05f; foreach (int g in new[] { -1, 1 }) { Slab(b, x - half + 0.04f, x + half - 0.04f, z + (g < 0 ? -half + 0.04f : i), z + (g < 0 ? -i : half - 0.04f), y + high, t, Mat.Wood, 0.01f); b.SwapUV = true; Slab(b, x + (g < 0 ? -half + 0.04f : i), x + (g < 0 ? -i : half - 0.04f), z - i, z + i, y + high, t, Mat.Wood, 0.01f); b.SwapUV = false; }
            Slab(b, x - i + 0.02f, x + i - 0.02f, z - i + 0.02f, z + i - 0.02f, y + high - 0.02f, t, Mat.Bark, 0.02f); SmallTree(b, P(x, t, z), seed);
        }

        /// <summary>A tree standing in the paving, with a ring of steel about its foot.</summary>
        static void TreePit(MeshBuilder b, float x, float z, float y, int seed)
        {
            b.Cylinder(P(x, y, z), P(x, y + 0.012f, z), 0.85f, Mat.SteelDark, 0.85f, 24); b.Cylinder(P(x, y, z), P(x, y + 0.018f, z), 0.62f, Mat.Bark, 0.62f, 20); SmallTree(b, P(x, y, z), seed);
        }

        static void LongBench(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            if (b.Lod == 2) return; bool along = x1 - x0 > z1 - z0; b.SwapUV = !along; Slab(b, x0, x1, z0, z1, y + 0.38f, y + 0.46f, Mat.Wood, 0.012f); b.SwapUV = false; float l = along ? x1 - x0 : z1 - z0; int n = Math.Max(2, (int)MathF.Round(l / 1.6f) + 1);
            for (int i = 0; i < n; i++) { float t = 0.35f + (l - 0.7f) * i / (n - 1); if (along) b.Box(x0 + t - 0.05f, x0 + t + 0.05f, y, y + 0.38f, z0 + 0.06f, z1 - 0.06f, Mat.SteelDark); else b.Box(x0 + 0.06f, x1 - 0.06f, y, y + 0.38f, z0 + t - 0.05f, z0 + t + 0.05f, Mat.SteelDark); }
        }

        /// <summary>A slim mast with a line of light down two of its sides.</summary>
        static void Mast(MeshBuilder b, Vector3 foot, float high = 6.4f)
        {
            const float h = 0.075f; b.Box(foot.X - h, foot.X + h, foot.Y, foot.Y + high, foot.Z - h, foot.Z + h, Mat.SteelDark, 0.01f);
            foreach (int g in new[] { -1, 1 }) b.Quad(P(foot.X - 0.035f, foot.Y + high * 0.45f, foot.Z + g * (h + 0.004f)), P(foot.X + 0.035f, foot.Y + high * 0.45f, foot.Z + g * (h + 0.004f)), P(foot.X + 0.035f, foot.Y + high - 0.12f, foot.Z + g * (h + 0.004f)), P(foot.X - 0.035f, foot.Y + high - 0.12f, foot.Z + g * (h + 0.004f)), P(0f, 0f, g), Mat.LedWarm);
            b.Lamp(foot + P(0f, high - 0.5f, 0f), 1.5f);
        }

        /// <summary>Pale stone with darker lines, and trees in blocks one can sit on; grass in the middle where there is room.</summary>
        static void StoneSquare(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            float deep = z1 - z0; const float half = 1.45f; Bands(b, x0, x1, z0, z1, y, 4f); int rows = deep > 13f ? 2 : 1, n = 5; float every = (x1 - x0) / n;
            for (int r = 0; r < rows; r++) { float z = rows == 1 ? z0 + deep * 0.42f : r == 0 ? z0 + 2.9f : z1 - 3.1f; for (int i = 0; i < n; i++) { if (rows == 2 && r == 1 && i == n / 2) continue; TreeSeat(b, x0 + (i + 0.5f) * every, z, half, y, i + r * 7 + 3); } }
            // benches of the game's own beside the masts, looking into the middle
            float gap = every / 2f - half; for (int i = 1; i < n; i++) { bool back = rows == 1 || i % 2 == 0; float z = rows == 1 ? z0 + deep * 0.42f : back ? z0 + 2.9f : z1 - 3.1f, side = i < n / 2f ? -1f : 1f; if (gap < BenchLong + 0.25f) break; float x = x0 + i * every + side * (0.2f + BenchLong / 2f); b.Thing(Walkways.Bench, P(x, y, z), P(0f, 0f, back ? 1f : -1f)); }
            for (int i = 1; i < n; i += 1) Mast(b, P(x0 + i * every, y, rows == 1 ? z0 + deep * 0.42f : i % 2 == 0 ? z0 + 2.9f : z1 - 3.1f));
            float a = z0 + 2.9f + half + ClearWay * 0.62f, c = z1 - 3.1f - half - ClearWay * 0.62f; if (rows < 2 || c - a < 2.4f) return;
            foreach (int g in new[] { -1, 1 }) { float m = (x0 + x1) / 2f, p = m + g * ClearWay * 0.6f, q = g < 0 ? x0 + 2.2f : x1 - 2.2f, l = MathF.Min(p, q), h = MathF.Max(p, q); Slab(b, l, h, a, c, y, y + 0.16f, Mat.Coping, 0.02f); Slab(b, l + 0.28f, h - 0.28f, a + 0.28f, c - 0.28f, y + 0.12f, y + 0.18f, Mat.Bark, 0.02f); int k = Math.Max(2, (int)((h - l - 1.2f) / 1.9f) + 1); Shrubs(b, P(l + 0.9f, y + 0.17f, (a + c) / 2f), P(h - 0.9f, y + 0.17f, (a + c) / 2f), k, g + 5); }
        }

        /// <summary>Water a few centimetres deep: glass over blue tiles.</summary>
        static void Pool(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            b.Quad(P(x0, y - 0.03f, z0), P(x1, y - 0.03f, z0), P(x1, y - 0.03f, z1), P(x0, y - 0.03f, z1), Vector3.UnitY, Mat.SeatShell); if (b.Lod == 0) b.Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), Vector3.UnitY, Mat.Glass);
        }

        /// <summary>A jet of water: a column that thins out, and drops that fall back round it.</summary>
        static void Jet(MeshBuilder b, Vector3 foot, float high, int seed)
        {
            b.Cylinder(foot, foot + P(0f, high * 0.7f, 0f), 0.05f, Mat.ClothC, 0.035f, 8, false); b.Cylinder(foot + P(0f, high * 0.7f, 0f), foot + P(0f, high, 0f), 0.035f, Mat.ClothC, 0.075f, 8); if (b.Lod > 0) return;
            for (int i = 0; i < 26; i++) { float t = (i + 0.5f) / 26f, w = i * 2.4f + seed, r = 0.05f + 0.30f * t; b.Sphere(foot + P(MathF.Cos(w) * r, high * (1.04f - t * t), MathF.Sin(w) * r), 0.018f + 0.007f * (Dice(seed, i, 5) % 3), Mat.ClothC, 5, 3); }
        }

        /// <summary>Two sheets of still water with a way between them, jets in their middle, trees and long seats at both ends.</summary>
        static void WaterSquare(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            float cx = (x0 + x1) / 2f, deep = z1 - z0, a = z0 + MathF.Max(1.5f, deep * 0.12f), c = z1 - MathF.Max(2.4f, deep * 0.16f); const float ends = 4.3f, rim = 0.42f; Bands(b, x0, x1, z0, z1, y, 4f);
            foreach (int g in new[] { -1, 1 })
            {
                float p = cx + g * ClearWay / 2f, q = g < 0 ? x0 + ends : x1 - ends, l = MathF.Min(p, q), r = MathF.Max(p, q); const float edge = 0.09f, water = 0.055f;
                Slab(b, l, r, a, a + rim, y, y + edge, Mat.Coping, 0.015f); Slab(b, l, r, c - rim, c, y, y + edge, Mat.Coping, 0.015f); Slab(b, l, l + rim, a + rim, c - rim, y, y + edge, Mat.Coping, 0.015f); Slab(b, r - rim, r, a + rim, c - rim, y, y + edge, Mat.Coping, 0.015f);
                Pool(b, l + rim - 0.01f, r - rim + 0.01f, a + rim - 0.01f, c - rim + 0.01f, y + water);
                // jets, higher towards the middle of the row, each lit from its foot
                int n = 5; float m = (a + c) / 2f; for (int i = 0; i < n; i++)
                {
                    float x = l + (r - l) * (i + 1) / (n + 1f), high = 1.5f + 0.9f * (1f - MathF.Abs(i - (n - 1) / 2f) / (n / 2f)); if (b.Lod == 2) continue; b.Cylinder(P(x, y + water, m), P(x, y + water + 0.012f, m), 0.13f, Mat.Stainless, 0.13f, 14); b.Cylinder(P(x, y + water + 0.012f, m), P(x, y + water + 0.018f, m), 0.09f, Mat.LedWhite, 0.09f, 12);
                    Jet(b, P(x, y + water + 0.02f, m), high, i + g);
                }
                // the end of the square: trees with a long seat before them, turned to the water
                float t = g < 0 ? x0 + 2.1f : x1 - 2.1f, s = g < 0 ? x0 + 3.4f : x1 - 3.4f; int k = Math.Max(2, (int)MathF.Round(deep / 4.6f)); for (int i = 0; i < k; i++) TreePit(b, t, z0 + deep * (i + 0.5f) / k, y, i * 5 + g + 11);
                Benches(b, P(s, y, a + 0.4f), P(s, y, c - 0.4f), P(-g, 0f, 0f)); foreach (float z in new[] { a - 0.5f, c + 0.6f }) Mast(b, P(s - g * 0.7f, y, z));     // clear of the crowns
            }
        }

        /// <summary>A white roof with round openings of glass, on columns that widen into it like trumpets.</summary>
        static void RoundRoof(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            Bands(b, x0, x1, z0, z1, y, 4f); x0 += 0.5f; x1 -= 0.5f; z0 += 0.5f; z1 -= 0.9f; float under = y + 6.6f, top = under + 0.75f; int nx = Math.Max(2, (int)MathF.Round((x1 - x0) / 5f)), nz = Math.Max(2, (int)MathF.Round((z1 - z0) / 4.6f)); float dx = (x1 - x0) / nx, dz = (z1 - z0) / nz, low = MathF.Min(dx, dz) * 0.44f, up = low * 0.80f; int seg = b.Lod == 0 ? 40 : b.Lod == 1 ? 20 : 12;
            Vector3 On(Vector3 at, float t, float r) => at + P(MathF.Cos(t) * r, 0f, MathF.Sin(t) * r);
            // from the middle of a cell to its edge in that direction
            Vector3 Out(Vector3 at, float t) { float u = MathF.Cos(t), v = MathF.Sin(t), k = MathF.Min(MathF.Abs(u) > 1e-4f ? dx / 2f / MathF.Abs(u) : 1e9f, MathF.Abs(v) > 1e-4f ? dz / 2f / MathF.Abs(v) : 1e9f); return at + P(u * k, 0f, v * k); }
            var turns = new List<float>(); for (int i = 0; i < seg; i++) turns.Add(i * 2f * MathF.PI / seg); float corner = MathF.Atan2(dz, dx); foreach (float t in new[] { corner, MathF.PI - corner, MathF.PI + corner, 2f * MathF.PI - corner }) if (!turns.Exists(o => MathF.Abs(o - t) < 1e-3f)) turns.Add(t); turns.Sort(); turns.Add(turns[0] + 2f * MathF.PI);
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                Vector3 lo = P(x0 + (i + 0.5f) * dx, under, z0 + (j + 0.5f) * dz), hi = P(lo.X, top, lo.Z);
                for (int k = 0; k + 1 < turns.Count; k++)
                {
                    float t = turns[k], u = turns[k + 1]; b.Quad(On(lo, t, low), On(lo, u, low), Out(lo, u), Out(lo, t), -Vector3.UnitY, Mat.SteelWhite); b.Quad(On(hi, t, up), On(hi, u, up), Out(hi, u), Out(hi, t), Vector3.UnitY, Mat.SteelWhite);
                    Vector3 In(float q) => Vector3.Normalize(P(-MathF.Cos(q), -(low - up) / (top - under), -MathF.Sin(q))); b.Quad(On(lo, t, low), On(lo, u, low), On(hi, u, up), On(hi, t, up), In(t), In(u), In(u), In(t), Mat.SteelWhite);
                    // a ring of light inside the opening, and the glass: a flat dome
                    if (b.Lod < 2) { float r = low - (low - up) * 0.18f; Vector3 e = P(lo.X, under + (top - under) * 0.18f, lo.Z), f = P(lo.X, e.Y + 0.045f, lo.Z); float w = r - 0.012f; b.Quad(On(e, t, w), On(e, u, w), On(f, u, w - 0.008f), On(f, t, w - 0.008f), In(t), In(u), In(u), In(t), Mat.LedWarm); }
                    Vector3 mid = P(hi.X, top + 0.30f, hi.Z), g0 = On(hi, t, up) + P(0f, 0.01f, 0f), g1 = On(hi, u, up) + P(0f, 0.01f, 0f), h0 = On(mid, t, up * 0.55f), h1 = On(mid, u, up * 0.55f), peak = mid + P(0f, 0.10f, 0f); Vector3 n = Vector3.Normalize(P(MathF.Cos((t + u) / 2f) * 0.6f, 1f, MathF.Sin((t + u) / 2f) * 0.6f));
                    b.Quad(g0, g1, h1, h0, n, Mat.Glass); b.Tri(h0, h1, peak, Vector3.UnitY, Mat.Glass);
                }
                if ((i + j) % 2 == 0) b.Lamp(P(lo.X, under - 0.4f, lo.Z), 1.3f);
            }
            // its edge
            foreach (int g in new[] { -1, 1 }) { float x = g < 0 ? x0 : x1, z = g < 0 ? z0 : z1; b.Quad(P(x, under, z0), P(x, under, z1), P(x, top, z1), P(x, top, z0), P(g, 0f, 0f), Mat.SteelWhite); b.Quad(P(x0, under, z), P(x1, under, z), P(x1, top, z), P(x0, top, z), P(0f, 0f, g), Mat.SteelWhite); }
            // the columns at the corners of cells
            float[] radius = { 0.30f, 0.27f, 0.26f, 0.29f, 0.38f, 0.58f, 0.95f }, height = { 0f, 0.25f, 0.50f, 0.68f, 0.82f, 0.93f, 1f }; float mostly = MathF.Min(1f, (MathF.Sqrt(dx * dx + dz * dz) / 2f - low) * 0.95f / 0.95f); int first = nx % 2 == 0 ? 1 : 1;
            for (int i = first; i < nx; i += 2) for (int j = 1; j < nz; j += nz > 3 ? 2 : 1)
            {
                Vector3 foot = P(x0 + i * dx, y, z0 + j * dz); for (int k = 0; k + 1 < radius.Length; k++) b.Cylinder(foot + P(0f, (under - y) * height[k], 0f), foot + P(0f, (under - y) * height[k + 1], 0f), MathF.Min(mostly, radius[k]), Mat.SteelWhite, MathF.Min(mostly, radius[k + 1]), 24, false);
                if (j == 1) foreach (int q in new[] { -1, 1 }) b.Thing(Walkways.Bench, foot + P(q * 2.6f, 0f, 0f), Vector3.UnitZ);
                // a round seat about it
                if (b.Lod == 2) continue; b.Cylinder(foot, foot + P(0f, 0.36f, 0f), 0.95f, Mat.Coping, 0.95f, 32); b.Cylinder(foot + P(0f, 0.36f, 0f), foot + P(0f, 0.44f, 0f), 1.12f, Mat.Wood, 1.12f, 36);
            }
        }

        /// <summary>An upright of wood; the grain runs up on all four sides.</summary>
        static void WoodPost(MeshBuilder b, float x, float z, float y0, float y1, float w, float d)
        {
            float a = x - w / 2f, c = x + w / 2f, e = z - d / 2f, f = z + d / 2f; b.Quad(P(a, y0, e), P(c, y0, e), P(c, y1, e), P(a, y1, e), -Vector3.UnitZ, Mat.Wood); b.Quad(P(a, y0, f), P(c, y0, f), P(c, y1, f), P(a, y1, f), Vector3.UnitZ, Mat.Wood);
            b.SwapUV = true; b.Quad(P(a, y0, e), P(a, y0, f), P(a, y1, f), P(a, y1, e), -Vector3.UnitX, Mat.Wood); b.Quad(P(c, y0, e), P(c, y0, f), P(c, y1, f), P(c, y1, e), Vector3.UnitX, Mat.Wood); b.SwapUV = false;
        }

        /// <summary>A deck of wood under a roof on wooden frames, before it a narrow stream and grass with trees.</summary>
        static void WoodSquare(MeshBuilder b, float x0, float x1, float z0, float z1, float y)
        {
            float cx = (x0 + x1) / 2f, deep = z1 - z0, back = z0 + 0.5f, front = back + MathF.Min(6.2f, deep * 0.46f), l = x0 + 1.2f, r = x1 - 1.2f; const float deck = 0.30f;
            Slab(b, l, r, back, front, y, y + deck - 0.03f, Mat.SteelDark); b.SwapUV = false; b.Quad(P(l, y + deck, back), P(r, y + deck, back), P(r, y + deck, front), P(l, y + deck, front), Vector3.UnitY, Mat.Wood); foreach (var (a, c) in new[] { (back - 0.02f, back + 0.02f), (front - 0.02f, front + 0.02f) }) b.Box(l, r, y + deck - 0.09f, y + deck + 0.002f, a, c, Mat.Wood); Slab(b, l, r, front, front + 0.42f, y, y + deck / 2f, Mat.Wood, 0.01f);
            // frames: a post, a rafter that rises to the street, a strut between
            int n = (int)MathF.Round((r - l - 1f) / 3.4f); float eave = front + 1.1f, lowEnd = y + 3.5f, highEnd = y + 4.7f, post = back + 0.7f; float Roof(float z) => lowEnd + (highEnd - lowEnd) * (z - back) / (eave - back);
            for (int i = 0; i <= n; i++)
            {
                float x = l + 0.5f + (r - l - 1f) * i / n; WoodPost(b, x, post, y + deck, Roof(post), 0.24f, 0.34f); b.Beam(P(x, Roof(back - 0.2f) + 0.10f, back - 0.2f), P(x, Roof(eave) + 0.10f, eave), 0.20f, 0.36f, Mat.Wood); float f = front - 0.6f; WoodPost(b, x, f, y + deck, Roof(f), 0.20f, 0.26f);
                foreach (int g in new[] { -1, 1 }) { if (i == 0 && g < 0 || i == n && g > 0) continue; b.Beam(P(x, Roof(f) - 1.15f, f), P(x + g * 1.0f, Roof(f) - 0.05f, f), 0.12f, 0.16f, Mat.Wood); }
                b.Beam(P(x, Roof(post) - 1.2f, post), P(x, Roof(post + 1.1f), post + 1.1f), 0.14f, 0.18f, Mat.Wood);
            }
            Vector3 rise = Vector3.Normalize(P(0f, eave - back, -(highEnd - lowEnd))); float u0 = Roof(back - 0.4f) + 0.30f, u1 = Roof(eave + 0.3f) + 0.30f, za = back - 0.4f, zb = eave + 0.3f, xa = l - 0.3f, xb = r + 0.3f; b.SwapUV = true; b.Quad(P(xa, u0, za), P(xb, u0, za), P(xb, u1, zb), P(xa, u1, zb), -rise, Mat.Wood); b.SwapUV = false; b.Quad(P(xa, u0 + 0.14f, za), P(xb, u0 + 0.14f, za), P(xb, u1 + 0.14f, zb), P(xa, u1 + 0.14f, zb), rise, Mat.RoofMetal);
            b.Box(xa, xb, u1 - 0.04f, u1 + 0.16f, zb - 0.02f, zb + 0.05f, Mat.SteelDark); b.Box(xa, xb, u0 - 0.04f, u0 + 0.16f, za - 0.05f, za + 0.02f, Mat.SteelDark); foreach (float x in new[] { xa, xb }) b.Quad(P(x, u0, za), P(x, u1, zb), P(x, u1 + 0.14f, zb), P(x, u0 + 0.14f, za), P(x < cx ? -1f : 1f, 0f, 0f), Mat.SteelDark);
            float lz = (back + front) / 2f, ly = Roof(lz) - 0.12f; b.Box(l + 0.6f, r - 0.6f, ly, ly + 0.06f, lz - 0.05f, lz + 0.05f, Mat.SteelDark); b.Quad(P(l + 0.6f, ly - 0.004f, lz - 0.035f), P(r - 0.6f, ly - 0.004f, lz - 0.035f), P(r - 0.6f, ly - 0.004f, lz + 0.035f), P(l + 0.6f, ly - 0.004f, lz + 0.035f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(l + 0.8f, ly - 0.2f, lz), P(r - 0.8f, ly - 0.2f, lz), 5f, 1.1f);
            for (int i = 0; i < n; i += 2) { float x = l + 0.5f + (r - l - 1f) * (i + 0.5f) / n; Benches(b, P(x - 1.1f, y + deck, post + 0.75f), P(x + 1.1f, y + deck, post + 0.75f), Vector3.UnitZ); }
            // the stream, with a bridge of the paving where the way crosses it, and the grass
            float s0 = front + 1.0f, s1 = s0 + 0.62f, g0 = s1 + 0.55f, g1 = z1 - 1.4f;
            foreach (int g in new[] { -1, 1 })
            {
                float p = cx + g * ClearWay / 2f, q = g < 0 ? x0 + 0.9f : x1 - 0.9f, a = MathF.Min(p, q), c = MathF.Max(p, q); Slab(b, a, c, s0 - 0.16f, s0, y, y + 0.09f, Mat.Coping, 0.01f); Slab(b, a, c, s1, s1 + 0.16f, y, y + 0.09f, Mat.Coping, 0.01f); foreach (float x in new[] { a, c - 0.12f }) Slab(b, x, x + 0.12f, s0, s1, y, y + 0.09f, Mat.Coping);
                Pool(b, a + 0.12f, c - 0.12f, s0, s1, y + 0.055f); if (g1 - g0 < 1.2f) continue;
                Slab(b, a, c, g0, g1, y, y + 0.14f, Mat.Coping, 0.02f); Slab(b, a + 0.2f, c - 0.2f, g0 + 0.2f, g1 - 0.2f, y + 0.10f, y + 0.17f, Mat.Leaf, 0.02f); int k = g1 - g0 > 5f ? 3 : 2; for (int i = 0; i < k; i++) { Vector3 foot = P(a + (c - a) * (i + 0.5f) / k, y + 0.16f, k == 3 && i == 1 ? g0 + (g1 - g0) * 0.68f : (g0 + g1) / 2f); SmallTree(b, foot, i * 3 + g + 31); foreach (int q2 in new[] { -1, 1 }) SmallBush(b, foot + P(q2 * MathF.Min(1.9f, (c - a) / k / 2f - 0.9f), 0f, 0f), i + (q2 + 1) / 2); }
                ParkLamp(b, P(p + g * 0.5f, y, z1 - 0.9f));
            }
        }
    }
}
