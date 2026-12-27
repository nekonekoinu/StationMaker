using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The things on the floors over a hall: rails with clothes, tables, shelves, chairs, sofas, desks, plants. Each is made in a frame of its own: its foot in
    /// the middle, its front towards +x, its length along z. Their shapes are plain where a picture out of Prints shows more than edges could; what one sees as
    /// an outline is round. (Up to 0.63.x nearly all of it was made of boxes in one colour.) near: made in full, else a simpler one that looks alike from further away.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>Puts something at a place. turn: 0 = its front towards +x, a quarter turn (pi / 2) = towards -z.</summary>
        static void Put(MeshBuilder b, float x, float y, float z, float turn, Action make)
        {
            Matrix4x4 was = b.X; b.X = Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, y, z) * was; make(); b.X = was;
        }

        const float Right = MathF.PI / 2f;
        /// <summary>What these things are made of keeps its colour in every look: Oak and White are grey and black in some, and then a whole floor was.</summary>
        const Mat Oak = Mat.Soffit, White = Mat.ClothC;

        // ---------------------------------------------------------------- shapes

        /// <summary>A plate with round corners; nobody sees it from below.</summary>
        static void Slab(MeshBuilder b, float hx, float hz, float y0, float y1, float r, Mat top, Mat side)
        {
            if (b.Lod > 0) { b.Box(-hx, hx, y0, y1, -hz, hz, top, 0f, MeshBuilder.Skip.NegY); return; }
            const int n = 3; var o = new List<Vector3>(16); r = MathF.Min(r, MathF.Min(hx, hz)); for (int c = 0; c < 4; c++) for (int i = 0; i <= n; i++) { float t = (c + i / (float)n) * Right; o.Add(P((c == 0 || c == 3 ? hx - r : r - hx) + r * MathF.Cos(t), 0f, (c < 2 ? hz - r : r - hz) + r * MathF.Sin(t))); } b.Grain(P(-hx, y0, -hz), P(2f * hx, y1 - y0, 2f * hz), hx > hz ? 0 : 2); b.Plate(o, y0, y1, top, side);
        }

        /// <summary>A round one.</summary>
        static void Disc(MeshBuilder b, float r, float y0, float y1, Mat top, Mat side, int seg = 14)
        {
            if (b.Lod > 0) seg = 6; var o = new List<Vector3>(seg); for (int i = 0; i < seg; i++) { float t = i * 2f * MathF.PI / seg; o.Add(P(r * MathF.Cos(t), 0f, r * MathF.Sin(t))); } b.Grain(P(-r, y0, -r), P(2f * r, y1 - y0, 2f * r), 0); b.Plate(o, y0, y1, top, side);
        }

        static void Leg(MeshBuilder b, Vector3 top, Vector3 foot, float r, Mat m, int seg = 5) => b.Cylinder(foot, top, r * 0.7f, m, r, seg, false);

        /// <summary>A bent sheet, as wide as 2 half: line = its middle from the front to the upper edge.</summary>
        static void Bent(MeshBuilder b, Vector2[] line, float thick, float half, Mat m)
        {
            int n = line.Length; var o = new Vector2[2 * n]; for (int i = 0; i < n; i++) { Vector2 d = Vector2.Normalize(line[Math.Min(n - 1, i + 1)] - line[Math.Max(0, i - 1)]), side = new Vector2(-d.Y, d.X) * thick / 2f; o[i] = line[i] + side; o[2 * n - 1 - i] = line[i] - side; } b.Grain(P(-0.3f, 0f, -half), P(0.6f, 0.9f, 2f * half), 2); b.Extrude(o, -half, half, false, m, true);
        }

        /// <summary>A part of a row out of Prints on an upright face from a to c, between two heights. along: metres into the row at a.</summary>
        static void Stocked(MeshBuilder b, Vector3 a, Vector3 c, float y0, float y1, Vector3 n, Prints.Row row, float along)
        {
            // words have to run from left to right for who looks at them
            float u0 = along, u1 = along + (c - a).Length(); if (Vector3.Dot(c - a, Vector3.Cross(Vector3.UnitY, -n)) < 0f ^ b.Mirrored) (u0, u1) = (u1, u0);
            b.Quad(P(a.X, y0, a.Z), P(c.X, y0, c.Z), P(c.X, y1, c.Z), P(a.X, y1, a.Z), n, n, n, n, Prints.UV(row, u0, 1f), Prints.UV(row, u1, 1f), Prints.UV(row, u1, 0f), Prints.UV(row, u0, 0f), Mat.Print);
        }

        /// <summary>A flat piece of one of the pictures, lying: x and z of its corners, its height.</summary>
        static void Lying(MeshBuilder b, float x0, float x1, float z0, float z1, float y, Vector4 r) => b.Quad(P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), P(x0, y, z0), Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Prints.UV(r, 0f, 1f), Prints.UV(r, 1f, 1f), Prints.UV(r, 1f, 0f), Prints.UV(r, 0f, 0f), Mat.Print);

        // ---------------------------------------------------------------- shops

        /// <summary>Clothes side by side on a rail along z: from the shoulders down, both sides, and the first and the last one from the front.</summary>
        static void Garments(MeshBuilder b, Prints.Row row, float z0, float z1, float rail, float length, float along, int front, bool ends)
        {
            float neck = rail - 0.05f, shoulder = neck - 0.075f, low = neck - length; const float top = 0.045f, wide = 0.215f, hem = 0.235f, cut = 0.10f;
            foreach (int g in new[] { -1, 1 })
            {
                Vector3 up = Vector3.Normalize(P(g * 0.4f, 1f, 0f)), round = Vector3.Normalize(P(g, 0.35f, 0f)), side = P(g, 0f, 0f); Vector2 U(float z, float v) => Prints.UV(row, along + z - z0, v);
                b.Quad(P(g * wide, shoulder, z0), P(g * wide, shoulder, z1), P(g * top, neck, z1), P(g * top, neck, z0), round, round, up, up, U(z0, cut), U(z1, cut), U(z1, 0f), U(z0, 0f), Mat.Print);
                b.Quad(P(g * hem, low, z0), P(g * hem, low, z1), P(g * wide, shoulder, z1), P(g * wide, shoulder, z0), side, side, round, round, U(z0, 1f), U(z1, 1f), U(z1, cut), U(z0, cut), Mat.Print);
            }
            if (!ends) return; Vector4 r = Prints.Front(front); foreach (int e in new[] { -1, 1 })
            {
                float z = e < 0 ? z0 : z1; Vector3 n = P(0f, 0f, e); Vector2 U(float x, float y) => Prints.UV(r, 0.5f + x, (neck - y) * MathF.Min(1f, 0.98f / length));
                b.Quad(P(-wide, shoulder, z), P(wide, shoulder, z), P(top, neck, z), P(-top, neck, z), n, n, n, n, U(-wide, shoulder), U(wide, shoulder), U(top, neck), U(-top, neck), Mat.Print);
                b.Quad(P(-hem, low, z), P(hem, low, z), P(wide, shoulder, z), P(-wide, shoulder, z), n, n, n, n, U(-hem, low), U(hem, low), U(wide, shoulder), U(-wide, shoulder), Mat.Print);
            }
        }

        /// <summary>A rail on two feet, full of clothes.</summary>
        static void Rack(MeshBuilder b, int dice, bool near)
        {
            const float half = 0.78f, rail = 1.48f; int runs = near ? 3 : 1; float w = (2f * half - 0.10f) / runs;
            for (int k = 0; k < runs; k++) { int d = Dice(dice, k, 13); var row = Dice(dice, 0, 7) % 5 < 2 ? Prints.Row.Coats : Prints.Row.Tops; float z = -half + 0.05f + k * w; Garments(b, row, z, z + w - (near ? 0.03f : 0f), rail, (row == Prints.Row.Tops ? 0.66f : 0.94f) + 0.035f * (d % 4), d % 79 * 0.1f, d / 7, near || k == 0); }
            if (b.Lod > 0) return;
            foreach (int g in new[] { -1, 1 }) { b.Box(-0.014f, 0.014f, 0.03f, rail, g * half - 0.014f, g * half + 0.014f, Mat.SteelDark, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); if (near) b.Box(-0.26f, 0.26f, 0f, 0.03f, g * half - 0.02f, g * half + 0.02f, Mat.SteelDark, 0f, MeshBuilder.Skip.NegY); } b.Cylinder(P(0f, rail, -half), P(0f, rail, half), 0.013f, Mat.SteelDark, 0.013f, 5, false);
        }

        /// <summary>Folded clothes, a hand high.</summary>
        static void Folded(MeshBuilder b, float x, float y, float z, float turn, int kind, float high) => Put(b, x, y, z, turn, () =>
        {
            const float hx = 0.13f, hz = 0.165f; Vector4 e = Prints.Edge(kind); Lying(b, -hx, hx, -hz, hz, high, Prints.Pile(kind)); float v = 1f - MathF.Min(1f, high / 0.16f);
            void Side(Vector3 a, Vector3 c, Vector3 n) => b.Quad(P(a.X, 0f, a.Z), P(c.X, 0f, c.Z), P(c.X, high, c.Z), P(a.X, high, a.Z), n, n, n, n, Prints.UV(e, 0f, 1f), Prints.UV(e, 1f, 1f), Prints.UV(e, 1f, v), Prints.UV(e, 0f, v), Mat.Print);
            Side(P(hx, 0f, -hz), P(hx, 0f, hz), Vector3.UnitX); Side(P(-hx, 0f, hz), P(-hx, 0f, -hz), -Vector3.UnitX); Side(P(hx, 0f, hz), P(-hx, 0f, hz), Vector3.UnitZ); Side(P(-hx, 0f, -hz), P(hx, 0f, -hz), -Vector3.UnitZ);
        });

        /// <summary>A table with folded clothes in piles.</summary>
        static void Piles(MeshBuilder b, int dice, bool near)
        {
            const float hx = 0.52f, hz = 0.78f, h = 0.74f; if (near) Slab(b, hx, hz, h - 0.05f, h, 0.10f, Oak, Oak); else b.Box(-hx, hx, h - 0.05f, h, -hz, hz, Oak, 0f, MeshBuilder.Skip.NegY);
            if (b.Lod == 0) foreach (int g in new[] { -1, 1 }) foreach (int e in new[] { -1, 1 }) Leg(b, P(g * (hx - 0.12f), h - 0.05f, e * (hz - 0.14f)), P(g * (hx - 0.05f), 0f, e * (hz - 0.06f)), 0.028f, Mat.SteelDark, near ? 6 : 4);
            if (b.Lod > 0) return; int k0 = Dice(dice, 1, 17); for (int j = 0; j < 6; j++) { int d = Dice(dice, j, 3); if (d % 7 == 0 || !near && j % 2 == 1) continue; Folded(b, -0.24f + 0.48f * (j / 3), h, -0.48f + 0.48f * (j % 3), (d % 9 - 4) * 0.03f, k0 + (d % 3 == 0 ? j : j / 2), 0.07f + 0.035f * (d % 4)); }
        }

        /// <summary>Shelves, 2 half long: seen from +x, and with twoSided from the other side too. ends: what hangs on both ends, -1 = nothing.</summary>
        static void Shelving(MeshBuilder b, float half, float deep, float high, int levels, bool twoSided, Func<int, Prints.Row> row, int dice, bool near, Mat frame, int ends = -1)
        {
            near &= b.Lod == 0; float d = deep / 2f, foot = near ? 0.09f : 0.02f, each = (high - foot - 0.025f) / levels, back = near ? MathF.Min(0.07f, d * 0.4f) : -0.004f; const float side = 0.025f;
            if (!near) b.Box(-d, d, 0f, high, -half, half, frame, 0f, MeshBuilder.Skip.NegY | (twoSided ? 0 : MeshBuilder.Skip.NegX));
            else
            {
                foreach (int e in new[] { -1, 1 }) b.Box(-d, d, 0f, high, e * half - (e > 0 ? side : 0f), e * half + (e < 0 ? side : 0f), frame, 0f, MeshBuilder.Skip.NegY); b.Box(-d + (twoSided ? 0.05f : 0f), d - 0.05f, 0f, foot, -half + side, half - side, Mat.SteelDark, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegZ | MeshBuilder.Skip.PosZ);
                for (int i = 0; i <= levels; i++) b.Box(-d + 0.004f, d - 0.004f, foot + i * each, foot + i * each + 0.024f, -half + side, half - side, frame, 0f, MeshBuilder.Skip.NegZ | MeshBuilder.Skip.PosZ | (twoSided ? 0 : MeshBuilder.Skip.NegX));
            }
            float z = half - (near ? side : 0.02f); for (int i = 0; i < levels; i++) foreach (int g in twoSided ? new[] { 1, -1 } : new[] { 1 })
            {
                Prints.Row r = row(i); float y0 = foot + i * each + (near ? 0.024f : 0.03f), y1 = MathF.Min(foot + (i + 1) * each, near ? 99f : foot + (i + 1) * each - 0.012f), x = g * (d - back), along = Dice(dice, i, g + 5) % 50 * 0.1f;
                Stocked(b, P(x, 0f, g * z), P(x, 0f, -g * z), y0, y1, P(g, 0f, 0f), r, along);
            }
            if (ends >= 0 && b.Lod == 0) foreach (int e in new[] { -1, 1 }) { float w = MathF.Min(deep - 0.08f, 0.46f), h = w * 1.5f; if (w > 0.2f && h < high - 0.4f) b.PrintFace(P(0f, high - 0.12f - h / 2f, e * (half + 0.010f)), P(0f, 0f, e), w, h, Prints.Poster(ends + e + 1)); }
        }

        /// <summary>A counter one walks round, small things on it.</summary>
        static void Counter(MeshBuilder b, int dice, bool near)
        {
            const float hx = 0.50f, hz = 0.80f; if (near) { Slab(b, hx - 0.04f, hz - 0.04f, 0f, 0.88f, 0.22f, White, Oak); Slab(b, hx, hz, 0.88f, 0.92f, 0.25f, White, White); } else { b.Box(-hx, hx, 0f, 0.92f, -hz, hz, Oak, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); b.Quad(P(-hx, 0.92f, -hz), P(hx, 0.92f, -hz), P(hx, 0.92f, hz), P(-hx, 0.92f, hz), Vector3.UnitY, White); } if (b.Lod > 0) return;
            foreach (int e in new[] { -1, 1 }) Put(b, 0f, 0.92f, e * 0.36f, 0f, () => Shelving(b, 0.30f, 0.34f, 0.36f, 1, true, _ => Prints.Row.Goods, dice + e, near, White));
        }

        /// <summary>A board that hangs from the ceiling and is seen from both ends of the building.</summary>
        static void Hanging(MeshBuilder b, float ceiling, Prints.Brand brand)
        {
            if (b.Lod > 0) return; const float w = 1.30f, h = 0.65f; float y = ceiling - 0.30f - h / 2f; b.Box(-w / 2f - 0.02f, w / 2f + 0.02f, y - h / 2f - 0.02f, y + h / 2f + 0.02f, -0.025f, 0.025f, Mat.SteelDark);
            foreach (int e in new[] { -1, 1 }) { b.PrintFace(P(0f, y, e * 0.034f), P(0f, 0f, e), w, h, Prints.Board(brand)); b.Cylinder(P(e * 0.5f, y + h / 2f, 0f), P(e * 0.5f, ceiling, 0f), 0.007f, Mat.SteelDark, 0.007f, 4, false); }
        }

        /// <summary>A picture in a frame on a wall behind it.</summary>
        static void Framed(MeshBuilder b, float y, float w, float h, Vector4 region)
        {
            if (b.Lod == 0) b.Box(0f, 0.03f, y - h / 2f - 0.03f, y + h / 2f + 0.03f, -w / 2f - 0.03f, w / 2f + 0.03f, Mat.SteelDark, 0f, MeshBuilder.Skip.NegX); b.PrintFace(P(b.Lod == 0 ? 0.040f : 0.02f, y, 0f), Vector3.UnitX, w, h, region);
        }

        // ---------------------------------------------------------------- to sit on, and tables

        static readonly Vector2[] s_Shell = { Q(0.215f, 0.425f), Q(0.175f, 0.452f), Q(0.02f, 0.440f), Q(-0.13f, 0.442f), Q(-0.190f, 0.500f), Q(-0.215f, 0.62f), Q(-0.245f, 0.84f) }, s_ShellFar = { Q(0.21f, 0.44f), Q(-0.18f, 0.44f), Q(-0.24f, 0.84f) };

        /// <summary>A chair out of a bent shell on four thin legs; who sits there looks towards +x.</summary>
        static void Seat(MeshBuilder b, Mat m, bool near)
        {
            Bent(b, near ? s_Shell : s_ShellFar, 0.022f, 0.215f, m); if (b.Lod > 0) return; foreach (int g in new[] { -1, 1 }) foreach (int e in new[] { -1, 1 }) Leg(b, P(g * 0.13f, 0.44f, e * 0.15f), P(g * 0.20f, 0f, e * 0.20f), 0.015f, Mat.SteelDark, near ? 5 : 3);
        }

        /// <summary>A chair before a desk.</summary>
        static void Swivel(MeshBuilder b, Mat m, bool near)
        {
            Put(b, 0f, 0.03f, 0f, 0f, () => Bent(b, near ? s_Shell : s_ShellFar, 0.045f, 0.235f, m)); if (b.Lod > 0) return; b.Cylinder(P(0f, 0.08f, 0f), P(0f, 0.46f, 0f), 0.025f, Mat.SteelDark, 0.025f, 5, false);
            for (int i = 0; i < 5; i++) { float t = i * 2f * MathF.PI / 5f + 0.3f; Vector3 d = P(MathF.Cos(t), 0f, MathF.Sin(t)), n = P(-d.Z, 0f, d.X); b.Quad(P(0f, 0.11f, 0f) - n * 0.03f, P(0f, 0.11f, 0f) + n * 0.03f, d * 0.29f + n * 0.02f + P(0f, 0.05f, 0f), d * 0.29f - n * 0.02f + P(0f, 0.05f, 0f), Vector3.UnitY, Mat.SteelDark); }
        }

        /// <summary>A round table on one foot with chairs round it.</summary>
        static void Round(MeshBuilder b, float r, int chairs, Mat m, bool near, float turn)
        {
            Disc(b, r, 0.71f, 0.74f, Oak, Oak, near ? 16 : 10); if (b.Lod == 0) { b.Cylinder(P(0f, 0.02f, 0f), P(0f, 0.71f, 0f), 0.03f, Mat.SteelDark, 0.03f, 6, false); Disc(b, r * 0.55f, 0f, 0.022f, Mat.SteelDark, Mat.SteelDark, near ? 12 : 8); }
            if (near) for (int i = 0; i < 2; i++) b.Cylinder(P(0.12f - 0.24f * i, 0.74f, 0.08f - 0.16f * i), P(0.12f - 0.24f * i, 0.825f, 0.08f - 0.16f * i), 0.030f, White, 0.038f, 7);
            if (b.Lod < 2) for (int i = 0; i < chairs; i++) { float a = turn + i * 2f * MathF.PI / chairs, d = r + 0.28f; Put(b, d * MathF.Cos(a), 0f, d * MathF.Sin(a), MathF.PI - a, () => Seat(b, m, near)); }
        }

        static readonly Vector2[] s_Sofa = { Q(0.36f, 0.13f), Q(0.38f, 0.38f), Q(0.33f, 0.44f), Q(-0.13f, 0.41f), Q(-0.20f, 0.78f), Q(-0.27f, 0.83f), Q(-0.35f, 0.78f), Q(-0.36f, 0.13f) };

        /// <summary>A sofa; arms: at both ends.</summary>
        static void Sofa(MeshBuilder b, float half, Mat m, bool near, bool arms)
        {
            if (b.Lod > 0) { b.Box(-0.36f, 0.36f, 0f, 0.42f, -half, half, m, 0f, MeshBuilder.Skip.NegY); b.Box(-0.36f, -0.16f, 0.42f, 0.82f, -half, half, m, 0f, MeshBuilder.Skip.NegY); return; }
            float end = half - (arms ? 0.13f : 0f); b.Extrude(s_Sofa, -end, end, false, m, true); b.Box(-0.30f, 0.30f, 0f, 0.13f, -half + 0.08f, half - 0.08f, Mat.SteelDark, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); if (!near) return;
            // where one seat ends and the next begins
            int n = Math.Max(1, (int)MathF.Round(2f * end / 0.72f)); for (int i = 1; i < n; i++) { float z = -end + 2f * end * i / n; b.Quad(P(0.345f, 0.442f, z - 0.008f), P(0.345f, 0.442f, z + 0.008f), P(-0.125f, 0.416f, z + 0.008f), P(-0.125f, 0.416f, z - 0.008f), Vector3.UnitY, Mat.SteelDark); }
            if (arms) foreach (int e in new[] { -1, 1 }) b.Box(-0.34f, 0.35f, 0.12f, 0.60f, e * half - (e > 0 ? 0.14f : 0f), e * half + (e < 0 ? 0.14f : 0f), m, 0.035f);
        }

        /// <summary>Two benches that face each other and a table between them, along z.</summary>
        static void Booth(MeshBuilder b, Mat m, bool near)
        {
            foreach (int e in new[] { -1, 1 }) Put(b, 0f, 0f, e * 0.64f, e * Right, () => Sofa(b, 0.56f, m, near, false));
            if (near) Slab(b, 0.52f, 0.30f, 0.71f, 0.745f, 0.07f, Oak, Oak); else b.Box(-0.52f, 0.52f, 0.71f, 0.745f, -0.30f, 0.30f, Oak, 0f, MeshBuilder.Skip.NegY); if (b.Lod > 0) return;
            b.Cylinder(P(0f, 0f, 0f), P(0f, 0.71f, 0f), 0.04f, Mat.SteelDark, 0.04f, 6, false); if (near) foreach (int g in new[] { -1, 1 }) Put(b, g * 0.26f, 0.745f, 0f, 0f, () => { Disc(b, 0.10f, 0f, 0.014f, White, White, 10); b.Cylinder(P(0f, 0.014f, 0.17f), P(0f, 0.11f, 0.17f), 0.026f, Mat.Alu, 0.032f, 6); });
        }

        /// <summary>A low table, magazines on it.</summary>
        static void Low(MeshBuilder b, bool near, int dice)
        {
            Disc(b, 0.42f, 0.34f, 0.37f, Oak, Oak, near ? 16 : 10); if (b.Lod > 0) return; for (int i = 0; i < 3; i++) { float t = i * 2f * MathF.PI / 3f; Leg(b, P(0.22f * MathF.Cos(t), 0.34f, 0.22f * MathF.Sin(t)), P(0.33f * MathF.Cos(t), 0f, 0.33f * MathF.Sin(t)), 0.018f, Mat.SteelDark); }
            if (near) Put(b, 0.05f, 0.380f, 0.04f, 0.5f + dice % 5 * 0.4f, () => Lying(b, -0.14f, 0.14f, -0.095f, 0.095f, 0f, new Vector4(2048f / 22f * (dice % 20) + 6f, 2832f, 2048f / 22f - 12f, 108f)));
        }

        static void Stool(MeshBuilder b, Mat m)
        {
            if (b.Lod > 0) return; Disc(b, 0.17f, 0.70f, 0.745f, m, m, 12); b.Cylinder(P(0f, 0.02f, 0f), P(0f, 0.70f, 0f), 0.022f, Mat.SteelDark, 0.022f, 5, false); Disc(b, 0.17f, 0f, 0.02f, Mat.SteelDark, Mat.SteelDark, 10);
        }

        // ---------------------------------------------------------------- work

        /// <summary>A desk for four, along z, screens between them.</summary>
        static void Desk(MeshBuilder b, Mat seat, int dice, bool near)
        {
            const float hx = 0.70f, hz = 1.34f; if (near) Slab(b, hx, hz, 0.71f, 0.74f, 0.05f, Oak, White); else b.Box(-hx, hx, 0.71f, 0.74f, -hz, hz, Oak, 0f, MeshBuilder.Skip.NegY); if (b.Lod == 2) return;
            b.Box(-0.014f, 0.014f, 0.74f, 1.08f, -hz + 0.04f, hz - 0.04f, Mat.ClothA, 0f, MeshBuilder.Skip.NegY); if (b.Lod == 0) foreach (int e in new[] { -1, 1 }) foreach (int g in new[] { -1, 1 }) Leg(b, P(g * 0.56f, 0.71f, e * (hz - 0.10f)), P(g * 0.62f, 0f, e * (hz - 0.06f)), 0.026f, Mat.SteelDark, 4);
            foreach (int g in new[] { -1, 1 }) for (int i = 0; i < 2; i++)
            {
                float z = -0.67f + 1.34f * i; int d = Dice(dice, i, g + 3); float turn = g > 0 ? 0f : MathF.PI;
                Put(b, g * 0.27f, 0.74f, z, turn, () => { b.Box(-0.012f, 0.012f, 0.10f, 0.44f, -0.29f, 0.29f, Mat.SteelDark, 0f, b.Lod > 0 ? MeshBuilder.Skip.NegY : 0); b.PrintFace(P(0.021f, 0.27f, 0f), Vector3.UnitX, 0.56f, 0.32f, Prints.Screen(d)); if (!near) return; b.Box(-0.03f, -0.014f, 0f, 0.20f, -0.03f, 0.03f, Mat.Alu); Disc(b, 0.09f, 0f, 0.012f, Mat.Alu, Mat.Alu, 8); b.Quad(P(0.36f, 0.012f, -0.20f), P(0.36f, 0.012f, 0.20f), P(0.23f, 0.018f, 0.20f), P(0.23f, 0.018f, -0.20f), Vector3.UnitY, Mat.SteelDark); });
                if (d % 6 != 0) Put(b, g * (1.02f + d % 4 * 0.03f), 0f, z + (d % 5 - 2) * 0.03f, turn + MathF.PI + (d % 7 - 3) * 0.12f, () => Swivel(b, seat, near)); if (near && d % 3 == 0) Lying(b, g > 0 ? 0.42f : -0.62f, g > 0 ? 0.62f : -0.42f, z + 0.28f, z + 0.42f, 0.750f, Prints.Screen(3));
            }
        }

        // ---------------------------------------------------------------- green

        /// <summary>A plant with long bent leaves in a round pot.</summary>
        static void Plant(MeshBuilder b, float high, int dice)
        {
            b.Cylinder(Vector3.Zero, P(0f, 0.40f, 0f), 0.15f, White, 0.20f, 10); if (b.Lod == 2) return; int n = b.Lod == 0 ? 13 : 6; float fat = b.Lod == 0 ? 0.055f : 0.11f;
            for (int i = 0; i < n; i++)
            {
                float t = i * 2.4f + dice % 6, r = high * (0.30f + 0.045f * (Dice(dice, i, 3) % 6)), up = high * (0.95f - 0.055f * i * (13f / n)); Vector3 d = P(MathF.Cos(t), 0f, MathF.Sin(t)), s = P(-d.Z, 0f, d.X) * fat, a = P(0f, 0.38f, 0f) + d * 0.03f, m = P(0f, 0.40f + up * 0.80f, 0f) + d * r * 0.48f, e = P(0f, 0.40f + up * 0.86f, 0f) + d * r;
                Vector3 n0 = Vector3.Normalize(P(d.X * -0.8f, 0.6f, d.Z * -0.8f)), n1 = Vector3.Normalize(P(d.X * -0.2f, 1f, d.Z * -0.2f)); foreach (int g in new[] { -1, 1 }) { b.Quad(a - s * 0.35f, a + s * 0.35f, m + s, m - s, g * n0, g * n0, g * n1, g * n1, Mat.Leaf); b.Tri(m - s, m + s, e, g * n1, Mat.Leaf); }
            }
        }
    }
}
