using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Where elevated tracks end: the platforms go on past the buffers to a floor across them, under a roof of its own, so that people get from one platform to
    /// another without going down to the hall. There are no gates and no way down: it is behind the gates of the hall. The tracks end HeadTrack beyond the line, as at a terminus.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>From the end of the platforms to its back wall; and where the last columns stand, from there back.</summary>
        public const float HighEndDeep = 4.5f; internal const float HighEndPost = 1.3f;

        /// <summary>It joins at least two platforms.</summary>
        public static bool HighEndFits(Layout plan) => plan.Platforms.Length > 1;

        /// <summary>Its middle and half its width, across the tracks, where the line has no spread.</summary>
        public static float HighEndHalf(Layout plan, out float middle)
        {
            float a = MathF.Min(plan.Platforms[0].X0, plan.Tracks[0] - 1.95f), c = MathF.Max(plan.Platforms[plan.Platforms.Length - 1].X1, plan.Tracks[plan.Tracks.Length - 1] + 1.95f); middle = (a + c) / 2f; return (c - a) / 2f;
        }

        /// <summary>Where something of the station's plan lies at the end of the platforms, from the middle of this floor.</summary>
        static float HighEndAt(StationSpec s, float middle, float x)
        {
            Alignment line = s.Line; float back = s.PlatformEnd; return x - middle + (line.Strays ? line.Stray(P(x, 0f, back)) - line.Stray(P(middle, 0f, back)) : 0f);
        }

        /// <summary>From its middle to its two sides, with the spread of the tracks at their end.</summary>
        public static Vector2 HighEndSides(StationSpec s) { float half = HighEndHalf(s.Plan, out float middle); return Q(HighEndAt(s, middle, middle - half), HighEndAt(s, middle, middle + half)); }

        /// <summary>A place on it, "beyond" the end of the platforms, "aside" of its middle and "up" from the track there; in the frame of the line.</summary>
        public static Vector3 HighEndPlace(StationSpec s, float beyond, float aside, float up)
        {
            HighEndHalf(s.Plan, out float middle); Alignment line = s.Line; float back = s.PlatformEnd; Vector3 p = line.Plain(P(middle + aside + (line.Strays ? line.Stray(P(middle, 0f, back)) : 0f), 0f, back + beyond)); p.Y = line.Rise(back) + up; return p;
        }

        static void HighEnd(MeshBuilder b, StationSpec s)
        {
            if (!s.HighEnd) return; Layout plan = s.Plan; float half = HighEndHalf(plan, out float cx), back = s.PlatformEnd, h = s.PlatformTop, under = Viaduct.Under, floor = h + 0.004f; const float D = HighEndDeep, reach = Viaduct.DeckEdge - Layout.TrackToEdge - 0.25f;
            b.X = Matrix4x4.Identity; Buffers(b, s); int n = plan.Platforms.Length;
            // what carries the floor behind the buffers, between the slabs of the platforms
            var gaps = new List<(float A, float C)>(); float from = cx - half; for (int i = 0; i <= n; i++) { float to = i == n ? cx + half : plan.Platforms[i].X0 + (plan.Platforms[i].Left >= 0 ? reach : 0f); if (to - from > 0.3f) gaps.Add((from, to)); if (i < n) from = plan.Platforms[i].X1 - (plan.Platforms[i].Right >= 0 ? reach : 0f); }
            foreach (var (p, q) in gaps) b.Box(p, q, under, -0.05f, s.Z1 + HeadTrack - 0.12f, back, Mat.Concrete, 0f, MeshBuilder.Skip.PosZ);
            // all of the rest is straight, whatever the tracks do before it
            b.Level = true; b.X = Matrix4x4.CreateTranslation(cx, b.A.Rise(back), back); b.Hold(P(0f, 0f, 0f)); float At(float x) => HighEndAt(s, cx, x); float a = At(cx - half), c = At(cx + half);
            b.Box(a, c, under, h - 0.02f, 0f, D, Mat.Concrete, 0f, MeshBuilder.Skip.NegZ); foreach (var (p, q) in gaps) b.Quad(P(At(p), -0.06f, 0f), P(At(q), -0.06f, 0f), P(At(q), h, 0f), P(At(p), h, 0f), -Vector3.UnitZ, Mat.Concrete);
            b.UVOrigin = Q(a, 0f); b.Quad(P(a, h, 0f), P(c, h, 0f), P(c, h, D), P(a, h, D), Vector3.UnitY, Mat.Paver); b.UVOrigin = Vector2.Zero;
            // glass round it, and a roof with straight edges on it and on posts behind the tracks
            float top = h + 3.3f; const float wall = 0.12f; bool Shut(float at) => false;
            CurtainWall(b, true, D - wall, a + wall, c - wall, h, top - 0.06f, 1, Shut); CurtainWall(b, false, a + wall, 0.1f, D - wall, h, top - 0.06f, -1, Shut); CurtainWall(b, false, c - wall, 0.1f, D - wall, h, top - 0.06f, 1, Shut);
            foreach (float y in new[] { h + 0.10f, under - 0.02f }) { b.Box(a - 0.01f, c + 0.01f, y, y + 0.12f, D - 0.01f, D + 0.06f, Mat.SteelWhite, 0.012f); foreach (int g in new[] { -1, 1 }) { float e = g < 0 ? a : c; b.Box(MathF.Min(e - g * 0.01f, e + g * 0.06f), MathF.Max(e - g * 0.01f, e + g * 0.06f), y, y + 0.12f, 0f, D + 0.06f, Mat.SteelWhite, 0.012f); } }
            const float front = -1.1f; float e0 = a - 0.5f, e1 = c + 0.5f; Vector2[] roof = { Q(front, top), Q(D + 0.5f, top), Q(D + 0.5f, top + 0.24f), Q(front, top + 0.24f) }; b.UVOrigin = Q(e0, 0f); b.Extrude(roof, e0, e1, true, i => i == 0 ? Mat.Wood : i == 2 ? Mat.RoofMetal : Mat.SteelWhite, Mat.SteelWhite); b.UVOrigin = Vector2.Zero;
            b.Box(a + 0.1f, c - 0.1f, top - 0.22f, top + 0.01f, 0.12f, 0.30f, Mat.SteelWhite, 0.012f);
            // a balustrade behind the tracks
            from = cx - half; for (int i = 0; i <= n; i++)
            {
                float to = i == n ? cx + half : plan.Platforms[i].X0, p = At(from), q = At(to); if (i < n) from = plan.Platforms[i].X1; if (q - p < 0.9f) continue; Guard(b, P(p + 0.05f, floor, 0.21f), P(q - 0.05f, floor, 0.21f));
                foreach (float x in q - p > 5f ? new[] { p + 0.45f, q - 0.45f } : new[] { (p + q) / 2f }) b.Box(x - 0.09f, x + 0.09f, h - 0.02f, top - 0.2f, 0.12f, 0.30f, Mat.SteelWhite, 0.012f);
            }
            // light along its middle, and somewhere to sit at the back wall, across from the platforms
            float zl = D * 0.45f; b.Quad(P(a + 0.7f, top - 0.012f, zl - 0.05f), P(c - 0.7f, top - 0.012f, zl - 0.05f), P(c - 0.7f, top - 0.012f, zl + 0.05f), P(a + 0.7f, top - 0.012f, zl + 0.05f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(a + 1f, top - 0.25f, zl), P(c - 1f, top - 0.25f, zl), 5f, 0.9f);
            foreach (Layout.Platform o in plan.Platforms) { float x = At(o.Middle); b.X = new Matrix4x4(0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, -1f, 0f, 0f, 0f, cx + x, b.A.Rise(back), back, 1f); b.Release(); b.Hold(P(0f, 0f, x)); Bench(b, D - 0.75f, h, 0f, 4); }
            b.Release(); b.Level = false; b.X = Matrix4x4.Identity;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From every platform to that floor, and along it.</summary>
        void HighEndWays(StationSpec s)
        {
            if (!s.HighEnd) return; ModernStation.HighEndHalf(s.Plan, out float middle); float back = s.PlatformEnd; Alignment line = s.Line;
            Vector3 X(float x, float h, float u) => ToBuilding(ModernStation.HighEndPlace(s, u, x - middle + (line.Strays ? line.Stray(new Vector3(x, 0f, back)) - line.Stray(new Vector3(middle, 0f, back)) : 0f), s.PlatformTop + h));
            void Go(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            Gather(s, middle, X, 1.7f, Go);
        }
    }
}
