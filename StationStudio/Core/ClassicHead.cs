using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>The classic hall at the end of the tracks, the room between it and the platforms, and the iron shed over all of them.</summary>
    public static partial class ModernStation
    {
        /// <summary>From the back of the hall at the end of the tracks to the first step down to the street, and how deep its lot is in cells of 8 m.</summary>
        public static float HeadEdge(ClassicForm classic) => classic == null ? HeadDeep + HeadLanding : ClassicHall.ToPlatforms(classic) + classic.Porch;
        public static int HeadCells(ClassicForm classic) => classic == null ? HeadLot : classic.Grand ? 15 : 6;

        static void ClassicHead(MeshBuilder b, StationSpec s, ClassicForm c)
        {
            c = c.Straight; const float F = ClassicKit.Floor; float D = ClassicHall.ToPlatforms(c), from = c.Back; Layout plan = s.Plan; HeadHalf(plan, out float middle, c); float back = s.PlatformEnd, street = s.Street - s.PlatformTop, down = MathF.Min(street, -s.PlatformTop) - 0.6f + F;
            Matrix4x4 place = Matrix4x4.CreateTranslation(middle, s.PlatformTop + b.A.Rise(back), back); b.Level = true; b.X = place; b.Hold(P(0f, 0f, 0f)); b.Solid = true;
            // the plan of the hall counts from the street; both ends of it are alike, so it may be turned round
            var k = new ClassicKit(b, Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0f, -F, D) * place);
            ClassicHall.Shell(k, c, street + F); int gates = c.Grand ? 5 : c.Bays; ClassicHall.Room(k, c, i => i > 0 || c.Grand ? gates - i : 0);

            // ---- the room before the trains
            float wide = 0f; foreach (Layout.Platform p in plan.Platforms) wide = MathF.Max(wide, MathF.Max(MathF.Abs(p.X0 - middle), MathF.Abs(p.X1 - middle))); foreach (float t in plan.Tracks) wide = MathF.Max(wide, MathF.Abs(t - middle) + 2.3f); float K = MathF.Max(wide + 0.3f, 21f + (c.Bays - 7) * 3.1f), end = c.Grand ? c.Half : c.Ends; bool near = b.Lod == 0, far = b.Lod == 2;
            k.Plan(); b.Box(-K + 0.05f, K - 0.05f, down, F - 0.004f, from - 0.1f, D, Mat.Concrete, 0f, MeshBuilder.Skip.NegY); b.UVOrigin = new Vector2(-3.1f, from); b.Quad(P(-K, F, from), P(K, F, from), P(K, F, D), P(-K, F, D), Vector3.UnitY, A.Marble); if (!far) k.Flat(-K + 0.4f, K - 0.4f, from + 4.8f, from + 5.2f, F + 0.006f, A.DarkMarble);
            k.Plan(); if (K > end) foreach (int g in new[] { -1, 1 }) b.Box(MathF.Min(g * end, g * K), MathF.Max(g * end, g * K), down, 6.6f, from, from + 0.8f, A.Block);
            // sides of stone with a broad window; in front rails between the platforms
            foreach (int g in new[] { -1, 1 })
            {
                int to = g > 0 ? 2 : 3; float a = g > 0 ? from : -D, d = g > 0 ? D : -from; k.On(to, g * K); k.Wall(a, d, down, 5.9f, new[] { new ClassicKit.Hole(a + 1.1f, d - 1.1f, 1.5f, 5.0f) }, 0.4f, A.Block, A.Stone); k.On(to, g * (K - 0.2f)); k.Window(a + 1.1f, d - 1.1f, 1.5f, 5.0f, 4, near ? 2 : 1, 4, true, true); k.On(to == 2 ? 3 : 2, g * (K - 0.4f)); k.Wall(-d, -a, F, 5.9f, new[] { new ClassicKit.Hole(-d + 1.1f, -a - 1.1f, 1.5f, 5.0f) }, 0f, A.Travertine, A.Travertine);
            }
            // the tracks' x runs the other way in the plan
            k.Plan(); float X(float x) => middle - x; var posts = new List<float> { -K + 0.3f, K - 0.3f }; float right = K - 0.4f;
            for (int i = 0; i <= plan.Platforms.Length; i++)
            {
                float left = i < plan.Platforms.Length ? X(plan.Platforms[i].X0) : -K + 0.4f; if (right - left > 0.3f) { k.Railing(P(left + 0.05f, F, D - 0.3f), P(right - 0.05f, F, D - 0.3f)); if (right - left > 2f) posts.Add((left + right) / 2f); } if (i < plan.Platforms.Length) right = X(plan.Platforms[i].X1);
            }
            posts.Sort(); for (int i = 1; i < posts.Count - 1; i++) if (posts[i] - posts[i - 1] < 2.5f || i == posts.Count - 2 && posts[i + 1] - posts[i] < 2.5f) posts.RemoveAt(i--);
            // a long light on girders: one along the wall, one on iron columns
            const float y0 = 5.75f; float z1 = D - 0.35f, zl = from + 4.2f; k.Skylight(true, (from + 0.1f + z1) / 2f, -K, K, y0 + 0.1f, (z1 - from - 0.1f) / 2f, 2.1f, false);
            foreach (float z in new[] { from + 0.15f, z1 }) { b.Box(-K, K, y0 - 0.5f, y0, z - 0.14f, z + 0.14f, A.Steel); if (near) foreach (int g in new[] { -1, 1 }) k.Strip(P(-K, y0 - 0.45f, z + g * 0.145f), P(K, y0 - 0.45f, z + g * 0.145f), P(K, y0 - 0.05f, z + g * 0.145f), P(-K, y0 - 0.05f, z + g * 0.145f), P(0, 0, g), A.Plate); }
            foreach (float x in posts) Iron(k, x, z1, F, y0 - 0.5f, F + 0.6f, true); if (!far) for (float x = -K + 3.1f; x < K - 1f; x += 6.2f) { b.Beam(P(x, y0 - 0.1f, from + 0.2f), P(x, y0 - 0.1f, z1 - 0.1f), 0.10f, 0.14f, A.Steel, caps: false, chamfer: 0f); b.Cylinder(P(x, y0 - 0.1f, zl), P(x, y0 - 0.75f, zl), 0.02f, A.Bronze, -1, 6, false); if (near) b.Sphere(P(x, y0 - 0.95f, zl), 0.24f, Mat.LedSoft, 12, 8); else b.Box(x - 0.2f, x + 0.2f, y0 - 1.15f, y0 - 0.75f, zl - 0.2f, zl + 0.2f, Mat.LedSoft); b.Lamp(P(x, y0 - 1.25f, zl), 1.1f); }

            ClassicFront(k, s, c, street);
            // the numbers of the tracks, where one goes on to the platforms
            b.X = place; foreach (Layout.Platform p in plan.Platforms) { int one = plan.Number(p); TrackSign(b, P(p.Middle - middle, y0 - F - 0.5f - 0.75f, D - z1), p.Island ? 2.75f : 2.2f, one, p.Island ? plan.Number(p.Left) : 0, 0.2f, WayAhead); }
            b.Solid = false; b.Release(); b.Level = false; b.X = Matrix4x4.Identity;
        }

        /// <summary>A column of green iron on a foot of stone, riveted, with a cap that spreads.</summary>
        static void Iron(ClassicKit k, float x, float z, float y0, float y1, float foot, bool stone)
        {
            MeshBuilder b = k.B; bool near = k.Near; const float h = 0.15f; if (stone && !k.Far) b.Box(x - 0.30f, x + 0.30f, y0, foot, z - 0.30f, z + 0.30f, Mat.Concrete, near ? 0.03f : 0f, MeshBuilder.Skip.NegY); b.Box(x - h, x + h, y0, y1, z - h, z + h, A.Steel, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); if (!near) return;
            const float o = h + 0.004f; foreach (int g in new[] { -1, 1 }) { k.Strip(P(x - h, foot, z + g * o), P(x - h, y1, z + g * o), P(x + h, y1, z + g * o), P(x + h, foot, z + g * o), P(0, 0, g), A.Plate); k.Strip(P(x + g * o, foot, z - h), P(x + g * o, y1, z - h), P(x + g * o, y1, z + h), P(x + g * o, foot, z + h), P(g, 0, 0), A.Plate); }
            b.Box(x - 0.20f, x + 0.20f, y1 - 0.35f, y1 - 0.25f, z - 0.20f, z + 0.20f, A.Steel); b.Box(x - 0.24f, x + 0.24f, y1 - 0.10f, y1, z - 0.24f, z + 0.24f, A.Steel);
        }

        const float ShedLow = 6.80f, ShedDeck = 7.35f;

        /// <summary>One low roof over all tracks and platforms: a deck on iron girders, with a long rounded light over every platform and between the tracks.</summary>
        /// <param name="on">The lengths of it with what hangs over the platforms. wells: the stairs that come down through it.</param>
        static void ClassicShed(MeshBuilder b, StationSpec s, float z0, float z1, float[] at, List<Piece> on, Func<Layout.Platform, float> gate, Wells wells)
        {
            var k = new ClassicKit(b, Matrix4x4.Identity); Layout p = s.Plan; bool near = k.Near, far = k.Far; int last = p.Tracks.Length - 1, end = p.Platforms.Length - 1; float x0 = p.LeftSide ? p.Platforms[0].X0 - 0.2f : p.Tracks[0] - RoofBeside - 0.4f, x1 = p.RightSide ? p.Platforms[end].X1 + 0.2f : p.Tracks[last] + RoofBeside + 0.4f;
            // where it is open to the sky, under glass
            var lights = new List<(float X, float Half)>(); foreach (Layout.Platform f in p.Platforms) lights.Add(((f.X0 + f.X1) / 2f, MathF.Min(2.2f, (f.X1 - f.X0) * 0.32f))); for (int i = 0; i < last; i++) { float a = p.Tracks[i], c = p.Tracks[i + 1]; if (p.Platforms.Any(f => f.X0 > a - 0.1f && f.X1 < c + 0.1f)) continue; lights.Add(((a + c) / 2f, MathF.Min(1.1f, (c - a) * 0.26f))); }
            lights.Sort((a, c) => a.X.CompareTo(c.X)); float from = x0; b.X = Matrix4x4.Identity;
            void Deck(float a, float c, float z2, float z3) { if (c - a < 0.05f || z3 - z2 < 0.05f) return; b.UVOrigin = Q(a, z0); b.Quad(P(a, ShedDeck, z2), P(c, ShedDeck, z2), P(c, ShedDeck, z3), P(a, ShedDeck, z3), -Vector3.UnitY, Mat.Wood); b.SwapUV = true; b.Quad(P(a, ShedDeck + 0.28f, z2), P(c, ShedDeck + 0.28f, z2), P(c, ShedDeck + 0.28f, z3), P(a, ShedDeck + 0.28f, z3), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false; b.UVOrigin = Vector2.Zero; foreach (float z in new[] { z0, z1 }) if (z == z0 ? z2 == z0 : z3 == z1) b.Quad(P(a, ShedDeck - 0.12f, z), P(c, ShedDeck - 0.12f, z), P(c, ShedDeck + 0.34f, z), P(a, ShedDeck + 0.34f, z), P(0, 0, z == z0 ? -1 : 1), A.Cream); }
            // a strip of the deck, but for the openings of stairs
            void Strip(float a, float c, float z2, float z3)
            {
                if (wells == null) { Deck(a, c, z2, z3); return; } var (h0, h1) = wells.Span(0f, wells.End); float at0 = a;
                foreach (float x in wells.X) { float l = MathF.Max(x - Wells.Half, at0), r = MathF.Min(x + Wells.Half, c); if (r - l < 0.01f) continue; Deck(at0, l, z2, z3); Deck(l, r, z2, MathF.Min(z3, h0)); Deck(l, r, MathF.Max(z2, h1), z3); at0 = r; } Deck(at0, c, z2, z3);
            }
            foreach (var (x, half) in lights)
            {
                Strip(from, x - half, z0, z1); from = x + half; if (wells == null) { k.Skylight(false, x, z0, z1, ShedDeck + 0.12f, half, half * 0.72f, false); continue; }
                // no glass under the bridge, nor where a stair comes through
                bool stair = wells.X.Any(w => MathF.Abs(w - x) < half + Wells.Half + 0.2f); var (q0, q1) = wells.Span(-2f * BridgeHalf - 0.6f, stair ? wells.End + 0.6f : -0.6f + 1.2f); if (q0 - z0 < 2f) q0 = z0; if (z1 - q1 < 2f) q1 = z1; Strip(x - half, x + half, q0, q1);
                foreach (var (w0, w1, inner) in new[] { (z0, q0, q0), (q1, z1, q1) }) if (w1 - w0 > 0.1f) { k.Skylight(false, x, w0, w1, ShedDeck + 0.12f, half, half * 0.72f, false); b.Box(x - half, x + half, ShedDeck - 0.02f, ShedDeck + 0.42f, inner - 0.07f, inner + 0.07f, A.Steel); }
            }
            Strip(from, x1, z0, z1); if (wells != null) RoundWells(k, s, wells, at);
            foreach (int g in new[] { -1, 1 }) { float x = g < 0 ? x0 : x1; b.Box(x - 0.08f, x + 0.08f, ShedDeck - 0.22f, ShedDeck + 0.36f, z0, z1, A.Cream); }

            // columns: in the middle of islands, at the backs of the platforms beside, or past the outermost track
            var posts = new List<(float X, float Foot, bool Island)>(); if (!p.LeftSide) posts.Add((p.Tracks[0] - RoofBeside, -0.2f, false)); foreach (Layout.Platform f in p.Platforms) posts.Add(f.Island ? ((f.X0 + f.X1) / 2f, s.PlatformTop, true) : (f.Left >= 0 ? f.X1 - 0.16f : f.X0 + 0.16f, s.PlatformTop, false)); if (!p.RightSide) posts.Add((p.Tracks[last] + RoofBeside, -0.2f, false));
            // those in the middle of an island only where the canopies were; the bridge has columns of its own
            bool Has((float X, float Foot, bool Island) o, float z) => o.Island ? on.Exists(q => z >= q.Post0 && z <= q.Post1) : wells == null || o.Foot < 0f || MathF.Abs(wells.G * z - wells.M) > BridgeHalf + 0.3f;
            foreach (float z in at)
            {
                foreach (var o in posts) { b.Hold(P(o.X, 0f, z)); if (Has(o, z)) Iron(k, o.X, z, o.Foot, ShedLow, o.Foot + 0.65f, true); b.Release(); }
                // one girder across, or pieces of it between the stairs
                float a0 = posts[0].X, a1 = posts[posts.Count - 1].X; if (wells == null || !wells.Blocks(z, ShedLow)) Across(a0, a1); else { float at0 = a0; foreach (float x in wells.X) { Across(at0, MathF.Min(a1, x - Wells.Beside)); at0 = x + Wells.Beside; } Across(at0, a1); }
                void Across(float from0, float to0)
                {
                    if (to0 - from0 < 0.5f) return; if (far) { b.Beam(P(from0, (ShedLow + ShedDeck) / 2f, z), P(to0, (ShedLow + ShedDeck) / 2f, z), 0.2f, 0.5f, A.Steel, caps: false, chamfer: 0f); return; }
                    foreach (float y in new[] { ShedLow + 0.06f, ShedDeck - 0.07f }) b.Beam(P(from0, y, z), P(to0, y, z), 0.16f, 0.12f, A.Steel, caps: false, chamfer: 0f); int n = Math.Max(2, 2 * (int)MathF.Round((to0 - from0) / (near ? 1.3f : 2.6f))); float d = (to0 - from0) / n; for (int i = 0; i < n; i++) b.Beam(P(from0 + i * d, i % 2 == 0 ? ShedLow + 0.08f : ShedDeck - 0.1f, z), P(from0 + (i + 1) * d, i % 2 == 0 ? ShedDeck - 0.1f : ShedLow + 0.08f, z), 0.06f, 0.07f, A.Steel, caps: false, chamfer: 0f);
                }
                // round braces from the columns up to the girder
                if (near) foreach (var o in posts)
                {
                    if (!Has(o, z)) continue; float x = o.X; foreach (int g in new[] { -1, 1 })
                    {
                        if (x + g * 1f < a0 || x + g * 1f > a1 || wells != null && wells.Blocks(z, ShedLow - 1.1f) && wells.X.Any(w => MathF.Abs(w - x - g * 0.6f) < 0.6f + Wells.Half)) continue;
                        const float r = 1.05f; Vector3 A1(int i) { float t = i * MathF.PI / 2f / 5f; return P(x + g * (0.14f + r * (1f - MathF.Cos(t))), ShedLow - r + r * MathF.Sin(t), z); } for (int i = 0; i < 5; i++) b.Beam(A1(i), A1(i + 1), 0.09f, 0.08f, A.Steel, up: Vector3.UnitZ, caps: false, chamfer: 0f);
                    }
                }
            }
            foreach (Piece o in on) Booms(b, s, _ => ShedDeck, o, gate);
            // the wires hang from some of the girders
            if (s.Wired)
            {
                const float wire = 6.0f; float hung = float.NegativeInfinity;
                for (int i = 0; i < at.Length; i++)
                {
                    if (i > 0 && i < at.Length - 1 && at[i + 1] - hung <= s.Look.Wires + 1f) continue; float z = at[i]; hung = z;
                    for (int t = 0; t <= last; t++) { if (s.NoWire(t)) continue; float x = p.Tracks[t]; b.Hold(P(x, 0f, z)); b.Cylinder(P(x, ShedLow + 0.02f, z), P(x, ShedLow - 0.32f, z), 0.065f, Mat.SteelDark, 0.065f, 10); b.Cylinder(P(x, ShedLow - 0.32f, z), P(x, wire, z), 0.028f, Mat.Alu, 0.028f, 8); b.Box(x - 0.03f, x + 0.03f, wire - 0.02f, wire + 0.05f, z - 0.12f, z + 0.12f, Mat.SteelDark); b.Release(); }
                }
            }
            b.X = Matrix4x4.Identity;
        }
    }
}
