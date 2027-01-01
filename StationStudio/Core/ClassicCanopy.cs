using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    using A = ClassicArt;

    /// <summary>
    /// The roofs of a classic station where it has not the one roof over everything (ClassicShed): the same ironwork, boards and rounded lights, but over every platform for itself.
    /// They keep to the outline of the usual canopies from above, and their columns stand in the same places.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>Over the platform: underside of the boards, and of the girders which carry them.</summary>
        const float LeafDeck = 3.85f, LeafLow = 3.46f, LeafThick = 0.22f;

        /// <summary>Has the station roofs of its own like that?</summary>
        static bool Leaves(StationSpec s) => s.Dress.Classic != null && !s.Dress.Roof;

        /// <summary>A roof between x0 and x1 of the frame of the builder, on columns at "post". The rounded lights end before every column: the posts of the wires stand over them.</summary>
        static void Leaf(MeshBuilder b, StationSpec s, float x0, float x1, float post, float z0, float z1, float[] at)
        {
            Matrix4x4 was = b.X; var k = new ClassicKit(b, was); b.UVOrigin = Vector2.Zero; bool near = k.Near, far = k.Far; float h = s.PlatformTop, deck = h + LeafDeck, top = deck + LeafThick, low = h + LeafLow, mid = (x0 + x1) / 2f, half = MathF.Min(2.2f, (x1 - x0) * 0.27f);
            bool free0 = !(s.From is float f0 && MathF.Abs(z0 - f0) < 0.2f), free1 = !(s.To is float f1 && MathF.Abs(z1 - f1) < 0.2f);      // the roof may go on over the next part of the station
            void Deck(float a, float c, float from, float to)
            {
                if (c - a < 0.02f || to - from < 0.02f) return; b.UVOrigin = Q(x0, z0); b.Quad(P(a, deck, from), P(c, deck, from), P(c, deck, to), P(a, deck, to), -Vector3.UnitY, Mat.Wood);
                b.SwapUV = true; b.Quad(P(a, top, from), P(c, top, from), P(c, top, to), P(a, top, to), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            }
            const float before = 0.55f; var lights = new List<(float A, float C)>(); if (half > 0.55f) for (int i = 0; i + 1 < at.Length; i++) if (at[i + 1] - at[i] > 2f * before + 1.2f) lights.Add((at[i] + before, at[i + 1] - before));
            if (lights.Count == 0) Deck(x0, x1, z0, z1);
            else
            {
                Deck(x0, mid - half, z0, z1); Deck(mid + half, x1, z0, z1); float from = z0;
                foreach (var (a, c) in lights)
                {
                    Deck(mid - half, mid + half, from, a); from = c; k.Skylight(false, mid, a, c, deck + 0.09f, half, half * 0.5f, false); if (far) continue;
                    foreach (float z in new[] { a, c }) b.Quad(P(mid - half, top, z), P(mid + half, top, z), P(mid + half, top + 0.12f, z), P(mid - half, top + 0.12f, z), P(0, 0, z == a ? -1 : 1), A.Steel);      // below the glass of its ends
                    // the sides of the hole
                    foreach (float z in new[] { a, c }) b.Quad(P(mid - half, deck, z), P(mid + half, deck, z), P(mid + half, top + 0.12f, z), P(mid - half, top + 0.12f, z), P(0, 0, z == a ? 1 : -1), A.Cream); foreach (int g in new[] { -1, 1 }) b.Quad(P(mid + g * (half - 0.11f), deck - 0.01f, a), P(mid + g * (half - 0.11f), deck - 0.01f, c), P(mid + g * (half - 0.11f), top + 0.12f, c), P(mid + g * (half - 0.11f), top + 0.12f, a), P(-g, 0, 0), A.Cream);
                }
                Deck(mid - half, mid + half, from, z1);
            }
            // boards round it, straight and plain
            foreach (int g in new[] { -1, 1 }) { float x = g < 0 ? x0 : x1; b.Box(x - 0.06f, x + 0.06f, deck - 0.16f, top + 0.07f, z0, z1, A.Cream, near ? 0.012f : 0f); }
            foreach (int g in new[] { -1, 1 }) if (g < 0 ? free0 : free1) { float z = g < 0 ? z0 : z1; b.Box(x0, x1, deck - 0.16f, top + 0.07f, z - 0.05f, z + 0.05f, A.Cream, near ? 0.012f : 0f); }

            // columns and girders
            float a0 = x0 + 0.10f, a1 = x1 - 0.10f;
            foreach (float z in at)
            {
                b.Hold(P(post, 0f, z)); LeafPost(k, post, z, h, deck - 0.02f); b.Release();
                if (far) { b.Beam(P(a0, (low + deck) / 2f, z), P(a1, (low + deck) / 2f, z), 0.16f, 0.36f, A.Steel, caps: false, chamfer: 0f); continue; }
                foreach (float y in new[] { low + 0.05f, deck - 0.05f }) b.Beam(P(a0, y, z), P(a1, y, z), 0.14f, 0.09f, A.Steel, caps: true, chamfer: 0f);
                int n = Math.Max(2, 2 * (int)MathF.Round((a1 - a0) / (near ? 0.95f : 1.9f))); float d = (a1 - a0) / n; for (int i = 0; i < n; i++) b.Beam(P(a0 + i * d, i % 2 == 0 ? low + 0.06f : deck - 0.07f, z), P(a0 + (i + 1) * d, i % 2 == 0 ? deck - 0.07f : low + 0.06f, z), 0.05f, 0.06f, A.Steel, caps: false, chamfer: 0f);
                if (!near) continue; const float r = 0.75f;
                foreach (int g in new[] { -1, 1 }) { if (post + g * (r + 0.2f) < a0 || post + g * (r + 0.2f) > a1) continue; Vector3 Arc(int i) { float t = i * MathF.PI / 2f / 5f; return P(post + g * (0.11f + r * (1f - MathF.Cos(t))), low - r + r * MathF.Sin(t), z); } for (int i = 0; i < 5; i++) b.Beam(Arc(i), Arc(i + 1), 0.08f, 0.07f, A.Steel, up: Vector3.UnitZ, caps: false, chamfer: 0f); }
            }
            b.X = was; b.UVOrigin = Vector2.Zero;
        }

        /// <summary>A column of riveted iron on a low foot; slimmer than those of the great roof.</summary>
        static void LeafPost(ClassicKit k, float x, float z, float y0, float y1)
        {
            MeshBuilder b = k.B; const float q = 0.11f, foot = 0.45f, o = q + 0.004f; if (!k.Far) b.Box(x - 0.22f, x + 0.22f, y0, y0 + foot, z - 0.20f, z + 0.20f, Mat.Concrete, k.Near ? 0.025f : 0f, MeshBuilder.Skip.NegY);
            b.Box(x - q, x + q, y0, y1, z - q, z + q, A.Steel, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); if (!k.Near) return;
            foreach (int g in new[] { -1, 1 }) { k.Strip(P(x - q, y0 + foot, z + g * o), P(x - q, y1, z + g * o), P(x + q, y1, z + g * o), P(x + q, y0 + foot, z + g * o), P(0, 0, g), A.Plate); k.Strip(P(x + g * o, y0 + foot, z - q), P(x + g * o, y1, z - q), P(x + g * o, y1, z + q), P(x + g * o, y0 + foot, z + q), P(g, 0, 0), A.Plate); }
            b.Box(x - 0.16f, x + 0.16f, y0 + foot, y0 + foot + 0.05f, z - 0.16f, z + 0.16f, A.Steel);
        }

        /// <summary>What holds a boom at the girders.</summary>
        static void Hangers(MeshBuilder b, StationSpec s, float x, float half, float z0, float z1, float[] at)
        {
            if (b.Lod > 0) return; float y = s.PlatformTop + BoomY + 0.11f; foreach (float z in at) if (z > z0 + 0.4f && z < z1 - 0.4f) foreach (int g in new[] { -1, 1 }) b.Box(x + g * half - 0.03f, x + g * half + 0.03f, y, s.PlatformTop + LeafLow + 0.02f, z - 0.05f, z + 0.05f, A.Steel);
        }

        /// <summary>The roof over an island, in the frame of its middle, and what its signs and lights hang from.</summary>
        static void IslandLeaf(MeshBuilder b, StationSpec s, float half, float z0, float z1, float[] at)
        {
            at ??= Evenly(s, z0, z1); Leaf(b, s, -half - 0.08f, half + 0.08f, 0f, z0, z1, at); if (z1 - z0 < 1.2f) return; float y = s.PlatformTop + BoomY, a = z0 + 0.3f, c = z1 - 0.3f, u = half - 2.3f;
            if (u < 1.05f) { Boom(b, 0f, 0.87f, y, a, c); Hangers(b, s, 0f, 0.87f, z0, z1, at); } else foreach (int g in new[] { -1, 1 }) { Boom(b, g * u, 0.72f, y, a, c); Hangers(b, s, g * u, 0.72f, z0, z1, at); }
            foreach (int g in new[] { -1, 1 }) b.LampRow(P(g * MathF.Max(u, 0.9f), y - 0.1f, a), P(g * MathF.Max(u, 0.9f), y - 0.1f, c), 7f);
        }

        /// <summary>The roof over a platform beside the tracks, in the frame of its face.</summary>
        static void SideLeaf(MeshBuilder b, StationSpec s, float z0, float z1, float[] at)
        {
            at ??= Evenly(s, z0, z1); float x1 = s.Outer + 0.55f; Leaf(b, s, s.Edge - 0.08f, x1, s.Outer - 1.55f, z0, z1, at); float x = s.Edge + 2.3f, y = s.PlatformTop + BoomY, a = z0 + 0.3f, c = z1 - 0.3f; if (z1 - z0 >= 1.2f) { Boom(b, x, 0.72f, y, a, c); Hangers(b, s, x, 0.72f, z0, z1, at); b.LampRow(P(x, y - 0.1f, a), P(x, y - 0.1f, c), 5f); }
            float g = s.PlatformTop + LeafDeck - 0.05f; b.Extrude(new[] { Q(x1 + 0.05f, g), Q(x1 + 0.14f, g), Q(x1 + 0.16f, g + 0.04f), Q(x1 + 0.16f, g + 0.17f), Q(x1 + 0.13f, g + 0.17f), Q(x1 + 0.13f, g + 0.05f), Q(x1 + 0.05f, g + 0.05f) }, z0, z1, false, A.Steel);
        }
    }
}
