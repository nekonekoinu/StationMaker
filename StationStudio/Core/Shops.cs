using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Shops under elevated tracks, between the columns beyond the hall and its stairs, with fronts to both sides. For looks: nobody goes in.
    /// They belong to the viaduct: from column to column a wall of the same concrete goes up to its underside with one large arch in it, and
    /// the shops stand behind, one to five storeys as the height allows. Each bay is level on its own ground.
    /// Up to 0.30 each was a low box with a roof of its own; the user found them cheap and not part of the viaduct.
    /// </summary>
    public static partial class ModernStation
    {
        public struct ShopBay { /* counted along the whole station, see Dress.Closed */ public int Number; public float Z0, Z1, Floor, Top, Base; /* heights from the track at the middle of the hall */ public float Pier; /* half of what is between two of them */ }
        const float ShopIn = 1.5f, ShopLeast = 2.8f, WidestBay = 11f;
        /// <summary>From the fronts of the shops: the face of the wall with the arch, and how thick it is.</summary>
        const float ArchOut = 1.35f, ArchThick = 0.5f;

        /// <summary>The fronts of the shops on this side (1 right): behind the columns of the platforms.</summary>
        public static float ShopFront(Layout p, int side) => side > 0 ? (p.RightSide ? p.Platforms[p.Platforms.Length - 1].X1 : p.Tracks[p.Tracks.Length - 1] + 2.6f) - ShopIn : (p.LeftSide ? p.Platforms[0].X0 : p.Tracks[0] - 2.6f) + ShopIn;

        /// <summary>Where the ground is even and low enough for shops, whether one is to be there or not. Top = underside of the viaduct.</summary>
        public static List<ShopBay> ShopBays(StationSpec s)
        {
            var r = new List<ShopBay>(); if (!s.Elevated || s.Over != null) return r;
            float[] rows = Viaduct.Rows(s); float clear = s.Inside || s.Bare ? 0f : MathF.Max(new Viaduct(s).Stair(1).Top, new Viaduct(s).Stair(-1).Top) + 0.8f; float Foot(int i) => s.Ground != null && i < s.Ground.Length ? s.Ground[i] : s.Floor;
            int number = s.FirstBay; Posts posts = s.Dress.Posts; float pier = posts != null && posts.More > 0f && !posts.None ? posts.Along + 0.08f : 0.42f;
            for (int i = 0; i + 1 < rows.Length; i++)
            {
                // where the columns stand farther apart there is more than one shop between them
                float a = rows[i], c = rows[i + 1], p = Foot(i), q = Foot(i + 1); int parts = Math.Max(1, (int)MathF.Ceiling((c - a) / WidestBay)), first = number; number += parts; if (!s.Bare && (a < 0f && c > 0f || MathF.Min(MathF.Abs(a), MathF.Abs(c)) < clear) || float.IsNaN(p) || float.IsNaN(q) || MathF.Abs(p - q) > 0.9f || s.Toward != 0 && a * s.Toward < Viaduct.End(s.Extra) + EndDoor.Reach + 1f && c * s.Toward > Viaduct.End(s.Extra)) continue;      // none on the square before a door at the end
                float top = MathF.Min(s.Line.Rise(a), s.Line.Rise(c)) + Viaduct.DeckUnder - 0.35f, floor = MathF.Max(p, q) + 0.12f; if (top - floor < ShopLeast) continue;
                for (int k = 0; k < parts; k++) r.Add(new ShopBay { Number = first + k, Z0 = a + (c - a) * k / parts + pier, Z1 = a + (c - a) * (k + 1) / parts - pier, Pier = pier, Floor = floor, Top = top, Base = MathF.Min(p, q) - 1f });
            }
            return r;
        }

        /// <summary>How many bays one company has at most.</summary>
        const int ShopRun = 5;

        /// <summary>The shops of a station in as many parts as there are companies: the numbers of the bays of each, which stand side by side.</summary>
        public static List<int[]> ShopRuns(StationShape shape)
        {
            var r = new List<int[]>(); if (shape.Dress == null || !shape.Dress.Shops) return r;
            foreach (StationShape.Section o in shape.Sections)
            {
                var run = new List<int>(); foreach (ShopBay y in ShopBays(o.Spec)) { if (shape.Dress.Closed.Contains(y.Number)) continue; if (run.Count > 0 && y.Number != run[run.Count - 1] + 1) End(); run.Add(y.Number); } End();
                void End() { int parts = (run.Count + ShopRun - 1) / ShopRun; for (int i = 0; i < parts; i++) { int a = run.Count * i / parts, c = run.Count * (i + 1) / parts; r.Add(run.GetRange(a, c - a).ToArray()); } run.Clear(); }
            }
            return r;
        }

        /// <summary>The storeys of the shops in these bays, to tell how much room there is.</summary>
        public static int ShopFloors(StationShape shape, int[] run)
        {
            int n = 0; foreach (StationShape.Section o in shape.Sections) foreach (ShopBay y in ShopBays(o.Spec)) if (Array.IndexOf(run, y.Number) >= 0) n += ShopStoreys(y.Top + 0.35f - y.Floor); return n;
        }

        /// <summary>The shops in these bays alone, in the frame of the station.</summary>
        public static Mesh BuildShops(StationShape shape, int[] run, int lod)
        {
            var all = new MeshBuilder(shape.Spec.Line, lod).Mesh;
            foreach (StationShape.Section o in shape.Sections)
            {
                StationSpec s = o.Spec; if (!ShopBays(s).Exists(y => Array.IndexOf(run, y.Number) >= 0)) continue;
                var b = new MeshBuilder(s.Line, lod) { Swap = s.Look.Materials }; ShopRow(b, s, run); if (o == shape.Sections[0]) return b.Mesh; Join(shape, all, b.Mesh, s.Line);
            }
            return all;
        }

        static void ShopRow(MeshBuilder b, StationSpec s, int[] only = null)
        {
            float right = ShopFront(s.Plan, 1), left = ShopFront(s.Plan, -1), middle = (right + left) / 2f; List<ShopBay> bays = ShopBays(s).FindAll(y => !s.Dress.Closed.Contains(y.Number)); var there = new HashSet<int>(bays.Select(y => y.Number));
            foreach (ShopBay y in bays)
            {
                if (only != null && Array.IndexOf(only, y.Number) < 0) continue;
                b.Level = true; float rise = MathF.Max(s.Line.Rise(y.Z0), MathF.Max(s.Line.Rise(y.Z1), s.Line.Rise((y.Z0 + y.Z1) / 2f))) + 0.05f;
                // the underside of what is above: the viaducts of the tracks hang lower than the platforms. The shops go by their flat part, what is built up to them by Beneath
                bool Deck(float x) { foreach (float t in s.Plan.Tracks) if (MathF.Abs(x - t) < Viaduct.DeckEdge) return true; return false; }
                float Under(float x) => (Deck(x) ? Viaduct.DeckUnder : Viaduct.Under) + rise;
                // where the underside bends up to the thin edge of the viaduct the wall goes up and down with the track
                float Rim(float p, float q, float z) => MathF.Max(Under((p + q) / 2f), Viaduct.Highest(s.Plan, MathF.Min(p, q), MathF.Max(p, q), z) + s.Line.Rise(z) + 0.05f);
                List<float> Bends(int g, float p, float q, float z) { var r = new List<float> { g * p, g * q }; r.Sort(); Viaduct.CutAt(s.Plan, r[0], r[1], r, z); for (int i = 0; i < r.Count; i++) r[i] *= g; r.Sort(); return r; }
                b.X = Matrix4x4.Identity; b.Box(left - 0.9f, right + 0.9f, y.Base, y.Floor, y.Z0 - y.Pier - 0.02f, y.Z1 + y.Pier + 0.02f, Mat.Concrete, 0f, MeshBuilder.Skip.NegY);
                foreach (int g in new[] { 1, -1 })
                {
                    float front = g > 0 ? right : -left; b.X = Matrix4x4.CreateScale(g, 1f, 1f);
                    Arcade(b, y, front, MathF.Min(Under(g * front), Under(g * (front + ArchOut))), Under(g * (front + ArchOut - 0.1f)), (p, q, z) => Rim(g * p, g * q, z), z => Bends(g, front + ArchOut - ArchThick, front + ArchOut, z), y.Number * 2 + (g > 0 ? 0 : 1));
                }
                b.X = Matrix4x4.Identity;
                foreach (int e in new[] { -1, 1 })
                {
                    if (there.Contains(y.Number + e)) continue; float z = e > 0 ? y.Z1 + 0.30f : y.Z0 - 0.30f, x0 = left - ArchOut + ArchThick, x1 = right + ArchOut - ArchThick;
                    var cuts = new List<float> { x0, x1 }; Viaduct.CutAt(s.Plan, x0, x1, cuts, z);
                    cuts.Sort(); for (int i = 0; i + 1 < cuts.Count; i++) b.Box(cuts[i], cuts[i + 1], y.Floor - 0.2f, Rim(cuts[i], cuts[i + 1], z), z - 0.116f, z + 0.116f, Mat.Concrete);
                    var w = new Side(true, z + e * 0.12f, e); int n = ShopStoreys(y.Top + 0.35f - y.Floor); float h = (y.Top + 0.35f - y.Floor) / n; if (b.Lod < 2) for (int i = 0; i < n; i++) Holes(b, w, x0 + 0.8f, x1 - 0.8f, y.Floor + i * h + 1.1f, y.Floor + (i + 1) * h - 0.6f, y.Number * 7 + i + (e > 0 ? 50 : 0), (p, q) => true);
                }
                // between two viaducts without a platform there is only the sky
                foreach (var (p, q) in Bare(s.Plan, left, right, y.Z0, y.Z1)) b.Box(p, q, Viaduct.DeckUnder + rise - 0.3f, Viaduct.DeckUnder + rise, y.Z0 - y.Pier, y.Z1 + y.Pier, Mat.SteelDark);
                b.Level = false;
            }
        }

        /// <summary>What neither a viaduct nor a platform covers.</summary>
        static IEnumerable<(float, float)> Bare(Layout plan, float left, float right, float z0, float z1)
        {
            float Edge(float t, int g) { float r = t + g * Viaduct.DeckEdge; if (plan.Spread != null) foreach (float z in new[] { z0, (z0 + z1) / 2f, z1 }) { float x = Viaduct.Place(plan, t, g, Viaduct.DeckEdge, z); r = g > 0 ? MathF.Min(r, x) : MathF.Max(r, x); } return r; }
            var over = plan.Tracks.Select(t => (A: Edge(t, -1), B: Edge(t, 1))).Concat(plan.Platforms.Select(p => (A: p.X0, B: p.X1))).OrderBy(o => o.A); float at = left;
            foreach (var o in over) { if (o.A > at + 0.1f) yield return (at, MathF.Min(o.A, right)); at = MathF.Max(at, o.B); if (at >= right) yield break; }
        }

        static int ShopStoreys(float high) => high < 6.3f ? 1 : Math.Min(5, 1 + (int)MathF.Round((high - 3.9f) / 3.5f));

        /// <summary>One bay seen from the street, its front towards larger x: the arch, and the shops behind it. top: over the shops; high: over the wall, as far as the arch goes by it; wall: how far up it really goes between two places at z, where the underside bends up; bends: where it changes through the thickness of the wall.</summary>
        static void Arcade(MeshBuilder b, ShopBay y, float front, float top, float high, Func<float, float, float, float> wall, Func<float, List<float>> bends, int seed)
        {
            float f = y.Floor, mid = (y.Z0 + y.Z1) / 2f, face = front + ArchOut, inner = face - ArchThick, a = y.Z0 - y.Pier, c = y.Z1 + y.Pier, half = (y.Z1 - y.Z0) / 2f - 0.42f, crown = high - 0.95f, room = crown - f; bool flat = room < 4.0f; float Rim(float z) => MathF.Max(wall(face, face, z), high);
            void End(float z, int e)
            {
                List<float> cut = bends(z); if (cut.Count == 2 && Rim(z) < high + 0.001f) { b.Quad(P(inner, f, z), P(face, f, z), P(face, Rim(z), z), P(inner, high, z), P(0, 0, e), Mat.Concrete); return; }
                for (int i = 0; i + 1 < cut.Count; i++) { float x0 = cut[i], x1 = cut[i + 1], up = MathF.Max(high, wall(x0, x1, z)); b.Quad(P(x0, f, z), P(x1, f, z), P(x1, up, z), P(x0, up, z), P(0, 0, e), Mat.Concrete); }
            }
            // low shops: the opening as high as the wall allows, and the boards below its edge. Up to 0.99.19 it hid the upper half of them
            if (flat) crown = MathF.Min(MathF.Min(Rim(a), Rim(c)) - 0.45f, top - 0.06f);
            float bow = flat ? 0f : MathF.Min(half, room - 3.3f), spring = crown - bow;     // where the arch begins; it is lower than half a circle when there is not enough height
            int n = flat ? 1 : b.Lod == 0 ? 24 : b.Lod == 1 ? 14 : 8; var arch = new Vector2[n + 1];       // z and height
            for (int i = 0; i <= n; i++) { float t = MathF.PI * i / n; arch[i] = flat ? Q(i == 0 ? mid - half : mid + half, crown) : Q(mid - half * MathF.Cos(t), spring + bow * MathF.Sin(t)); }

            if (half < 1.4f) { End(a, -1); End(c, 1); b.Quad(P(face, f, a), P(face, f, c), P(face, Rim(c), c), P(face, Rim(a), a), Vector3.UnitX, Mat.Concrete); return; }     // two columns close to each other

            // the wall, in the concrete of the viaduct
            void Wall(float z0, float y0, float z1, float y1) => b.Quad(P(face, y0, z0), P(face, y1, z1), P(face, Rim(z1), z1), P(face, Rim(z0), z0), Vector3.UnitX, Mat.Concrete);
            Wall(a, f, mid - half, f); Wall(mid + half, f, c, f); for (int i = 0; i < n; i++) Wall(arch[i].X, arch[i].Y, arch[i + 1].X, arch[i + 1].Y);
            End(a + 0.004f, -1); End(c - 0.004f, 1);
            // its inside: wood, with a dark edge towards the street
            var line = new List<Vector2> { Q(mid - half, f) }; line.AddRange(arch); line.Add(Q(mid + half, f)); Vector2 Turn(Vector2 d) => Vector2.Normalize(Q(d.Y, -d.X)); float run = 0f;
            Vector2 Normal(int i) { Vector2 p = line[Math.Max(0, i - 1)], q = line[Math.Min(line.Count - 1, i + 1)]; if (i == 0) q = line[1]; if (i == line.Count - 1) p = line[i - 1]; return Turn(q - p); }
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector2 p = line[i], q = line[i + 1]; float l = Vector2.Distance(p, q); if (l < 0.01f) continue; bool post = i == 0 || i == line.Count - 2; Vector2 np = post || flat ? Turn(q - p) : Normal(i), nq = post || flat ? np : Normal(i + 1); Vector3 N(Vector2 v) => P(0, v.Y, v.X);
                b.Quad(P(front, p.Y, p.X), P(face - 0.10f, p.Y, p.X), P(face - 0.10f, q.Y, q.X), P(front, q.Y, q.X), N(np), N(np), N(nq), N(nq), Mat.Wood); run += l;
                // a frame of steel, a little before the wall and a little inside the opening
                Vector2 pi = p + np * 0.09f, qi = q + nq * 0.09f, po = p - np * 0.07f, qo = q - nq * 0.07f; const float s0 = 0.06f; if (b.Lod == 2) { b.Quad(P(face - 0.10f, p.Y, p.X), P(face, p.Y, p.X), P(face, q.Y, q.X), P(face - 0.10f, q.Y, q.X), N(np), N(np), N(nq), N(nq), Mat.SteelDark); continue; }
                b.Quad(P(face + s0, pi.Y, pi.X), P(face + s0, po.Y, po.X), P(face + s0, qo.Y, qo.X), P(face + s0, qi.Y, qi.X), Vector3.UnitX, Mat.SteelDark); b.Quad(P(face - 0.12f, pi.Y, pi.X), P(face + s0, pi.Y, pi.X), P(face + s0, qi.Y, qi.X), P(face - 0.12f, qi.Y, qi.X), N(np), N(np), N(nq), N(nq), Mat.SteelDark);
                b.Quad(P(face, po.Y, po.X), P(face + s0, po.Y, po.X), P(face + s0, qo.Y, qo.X), P(face, qo.Y, qo.X), -N(np), -N(np), -N(nq), -N(nq), Mat.SteelDark); b.Quad(P(face - 0.12f, pi.Y, pi.X), P(face - 0.12f, p.Y, p.X), P(face - 0.12f, q.Y, q.X), P(face - 0.12f, qi.Y, qi.X), -Vector3.UnitX, Mat.SteelDark);
            }

            // the shops: half as wide as the arch is at that height, and a little more
            float Reach(float at) => (flat || at <= spring ? half : half * MathF.Sqrt(MathF.Max(0.01f, 1f - (at - spring) * (at - spring) / (bow * bow)))) + 0.25f;
            int storeys = ShopStoreys(top - f); float first = storeys > 1 ? 3.9f : MathF.Min(top - f, flat ? crown - f + 0.02f : crown - f + 0.3f), each = storeys == 1 ? 0f : (top - f - first) / (storeys - 1); var w = new Side(false, front, 1);
            int kind = Dice(seed, 5, 3) % 3;                    // of the upper storeys: windows, wooden bars before them, balconies
            for (int i = 0; i + 1 < storeys; i++)
            {
                float y0 = f + first + i * each, y1 = y0 + each; if (y0 > crown) break; float r = Reach(y0), e = MathF.Min(y1, crown + 0.2f); bool door = kind == 2 && b.Lod < 2;
                Windows(b, w, mid - r, mid + r, y0, e, door ? 0.10f : 0.55f, 0.28f, Mat.SteelDark, seed * 3 + i, 3, 1, 0.10f);
                if (kind == 1 && b.Lod < 2) { float d = b.Lod == 0 ? 0.24f : 0.48f; int m = Math.Max(2, (int)(2f * r / d)); for (int k = 0; k <= m; k++) { float z = mid - r + 2f * r * k / m; if (Dice(k / 6, i, seed + 9) % 3 == 0) continue; b.Box(front + 0.22f, front + 0.30f, y0 + 0.02f, e, z - 0.035f, z + 0.035f, Mat.Wood); } b.Box(front + 0.10f, front + 0.32f, y0 - 0.04f, y0 + 0.02f, mid - r, mid + r, Mat.SteelDark); }
                if (!door) continue;
                float g = MathF.Min(r, half) - 0.02f; b.Box(front, inner - 0.05f, y0 - 0.10f, y0 + 0.06f, mid - g, mid + g, Mat.SteelDark); b.Quad(P(front, y0 - 0.104f, mid - g), P(inner - 0.05f, y0 - 0.104f, mid - g), P(inner - 0.05f, y0 - 0.104f, mid + g), P(front, y0 - 0.104f, mid + g), -Vector3.UnitY, Mat.Wood);
                float x = inner - 0.12f; b.Beam(P(x, y0 + 1.08f, mid - g), P(x, y0 + 1.08f, mid + g), 0.05f, 0.05f, Mat.SteelDark); b.Quad(P(x, y0 + 0.10f, mid - g), P(x, y0 + 0.10f, mid + g), P(x, y0 + 1.02f, mid + g), P(x, y0 + 1.02f, mid - g), Vector3.UnitX, Mat.Glass);
                if (b.Lod == 0) for (float z = mid - g + 0.9f; z < mid + g - 0.5f; z += 1.7f) { if (Dice(seed, (int)(z * 5f), i) % 3 == 0) continue; b.Box(x - 0.42f, x - 0.08f, y0 + 0.06f, y0 + 0.44f, z - 0.45f, z + 0.45f, Mat.SteelWhite, 0.02f); foreach (float t in new[] { -0.26f, 0.02f, 0.28f }) b.Sphere(P(x - 0.25f, y0 + 0.56f, z + t), 0.21f + 0.03f * (Dice(i, (int)(z * 9f), 2) % 3), Mat.Leaf, 8, 5); }
            }

            // the ground floor: one shop or two
            float e0 = mid - half - 0.05f, e1 = mid + half + 0.05f, sill = f + MathF.Min(3.0f, first - 0.62f); bool two = half > 3f && Dice(seed, 3, 1) % 4 != 0;
            int trade = y.Number * 3 + (seed & 1) * 5;          // never the same one next to another
            // below a balcony the boards hang from its edge: at the wall it hid the upper half of them (up to 0.74.0)
            float hung = kind == 2 && b.Lod < 2 && storeys > 1 && f + first <= crown ? inner - 0.055f - front : 0f;
            Func<float, float> low = storeys == 1 && !flat ? at => Reach(at) - 0.25f : null;       // a low arch goes by the boards at both ends
            if (two) { b.Box(front - 0.10f, front + 0.22f, f, f + first, mid - 0.14f, mid + 0.14f, Mat.SteelDark); Shop(b, front, f, sill, f + first, e0, mid - 0.14f, seed * 5, trade, hung, low, mid); Shop(b, front, f, sill, f + first, mid + 0.14f, e1, seed * 5 + 2, trade + 1, hung, low, mid); } else Shop(b, front, f, sill, f + first, e0, e1, seed * 5, trade, hung, low, mid);
            if (flat && top - f - first > 0.03f) b.Box(front - 0.10f, front + 0.16f, f + first + 0.02f, top, e0, e1, Mat.SteelDark);      // behind the edge of the opening, up to what is above
            b.Quad(P(front, f + 0.008f, e0), P(face, f + 0.008f, e0), P(face, f + 0.008f, e1), P(front, f + 0.008f, e1), Vector3.UnitY, Mat.Paver);
            if (b.Lod == 2) return;
            // the first shop's second board, across the way people walk, high enough to pass under
            {
                float bh = MathF.Min(1.10f, high - f - 0.35f - 2.45f), bw = bh / 2f, z = mid - half - 0.21f, y0 = f + 2.45f, x = face + 0.10f; Trade first1 = s_Trades[trade & 7];
                if (bh > 0.6f)
                {
                    b.Box(x, x + bw, y0, y0 + bh, z - 0.05f, z + 0.05f, Mat.SteelDark); foreach (float u in new[] { 0.18f, 0.82f }) b.Box(face, x, y0 + bh * u - 0.02f, y0 + bh * u + 0.02f, z - 0.02f, z + 0.02f, Mat.SteelDark, 0f);
                    foreach (int e in new[] { -1, 1 }) b.SignFace(P(x + bw / 2f, y0 + bh / 2f, z + e * 0.056f), P(0, 0, e), bw - 0.04f, bh - 0.04f, SignArt.SideBoard(ShopNo(first1, seed * 5)));
                }
            }
            // a lantern on the wall beside the arch, its light going down; a box with green at its foot
            foreach (int g in new[] { -1, 1 })
            {
                float z = mid + g * (half + 0.26f); if (g > 0) { b.Box(face, face + 0.11f, f + 2.35f, f + 2.75f, z - 0.06f, z + 0.06f, Mat.SteelDark, 0.01f); b.Quad(P(face + 0.02f, f + 2.346f, z - 0.04f), P(face + 0.09f, f + 2.346f, z - 0.04f), P(face + 0.09f, f + 2.346f, z + 0.04f), P(face + 0.02f, f + 2.346f, z + 0.04f), -Vector3.UnitY, Mat.LedWarm); }
                if (b.Lod > 0) continue; float t = mid + g * (half - 0.55f); b.Box(face - 0.52f, face - 0.12f, f, f + 0.46f, t - 0.42f, t + 0.42f, Mat.SteelDark, 0.015f); foreach (float o in new[] { -0.22f, 0.02f, 0.24f }) b.Sphere(P(face - 0.32f, f + 0.62f + 0.04f * (Dice(seed, (int)(o * 50f), 4) % 3), t + o), 0.25f, Mat.Leaf, 9, 6);
            }
        }

        // ---------------------------------------------------------------- the shops on the ground floor

        /// <summary>What there is; the names and boards are SignArt's, see ShopArt.</summary>
        enum Trade { Cafe, Bakery, Flowers, Books, Bar, Market, Bicycles, Gallery }
        static readonly Trade[] s_Trades = { Trade.Cafe, Trade.Books, Trade.Flowers, Trade.Bar, Trade.Bicycles, Trade.Bakery, Trade.Gallery, Trade.Market };
        /// <summary>Which of SignArt's shops it is: there are two of each trade.</summary>
        static int ShopNo(Trade t, int seed) => (int)t + 8 * (Dice(seed, 9, 4) % 2);

        /// <summary>One shop: windows on a low wall and a door, a roof over them, its name on a board above; hung: how far before the wall that is, under a balcony; arch: how far the opening goes to both sides of mid at a height, where it cuts into the board. Behind the glass is a shallow window display.</summary>
        static void Shop(MeshBuilder b, float front, float f, float sill, float top, float z0, float z1, int seed, int which, float hung = 0f, Func<float, float> arch = null, float mid = 0f)
        {
            Trade trade = s_Trades[which & 7]; float wide = z1 - z0, door = Dice(seed, 2, 6) % 3 == 0 ? (z0 + z1) / 2f : Dice(seed, 4, 6) % 2 == 0 ? z0 + 1.0f : z1 - 1.0f; const float dh = 0.62f, deep = 1.5f; float low = f + 0.42f, head = sill - 0.12f;
            Mat wall = trade == Trade.Cafe || trade == Trade.Bakery || trade == Trade.Bar ? Mat.Wood : trade == Trade.Books || trade == Trade.Bicycles ? Mat.SteelDark : Mat.FloorTile;
            // the board with the name, over the whole width
            b.Box(front - 0.10f, front + 0.16f, sill, top + 0.02f, z0, z1, Mat.SteelDark);
            float space = top - sill - (hung > 0f ? 0.10f : 0f), sh = space - 0.10f, whole = z1 - z0 - 0.06f, sy = sill + space / 2f + 0.01f, sz = (z0 + z1) / 2f; int shop = ShopNo(trade, seed);
            if (sh > 0.3f)
            {
                // the board over the whole width: the name in the middle and its ground to both sides; smaller where that would not fit
                Vector4 r = SignArt.LongBoard(shop); const float word = 660f; float scale = MathF.Min(sh, whole * r.W / word) / r.W, part = MathF.Min(whole / scale, r.Z), h = r.W * scale, face = hung > 0f ? front + hung : front + 0.216f, x = face;
                b.Box(face - 0.056f, face - 0.006f, sy - sh / 2f, sy + sh / 2f, z0 + 0.03f, z1 - 0.03f, Mat.SteelDark);
                // under a low arch the name goes as far to the middle, and is made as much smaller, as it takes to be seen. Up to 0.99.19 its end was behind the arch
                const float rows = 168f / 192f;       // of the board; the rest is a stripe or nothing
                float fit = 1f, cz = sz, name = MathF.Min(part, word), y0 = sy - h / 2f, y1 = sy + h / 2f, from = y0 + h * (1f - rows); if (arch != null) for (; fit > 0.58f; fit -= 0.04f)
                {
                    float half = name * scale * fit / 2f, side = arch(from + h * rows * fit * 0.88f) - 0.14f, lo = MathF.Max(z0 + 0.06f, mid - side) + half, hi = MathF.Min(z1 - 0.06f, mid + side) - half;
                    if (lo <= hi) { cz = Math.Clamp(sz, lo, hi); break; }
                }
                bool moved = fit < 0.99f || MathF.Abs(cz - sz) > 0.01f; float rest = (whole - part * scale) / 2f;
                if (moved)
                {
                    float half = name * scale * fit / 2f, to = from + h * rows * fit; b.SignFace(P(x, (from + to) / 2f, cz), Vector3.UnitX, half * 2f, to - from, new Vector4(r.X + (r.Z - name) / 2f, r.Y, name, r.W * rows));
                    void Ground(float a, float c, float u, float v) { if (c - a > 0.01f && v - u > 0.005f) b.SignFace(P(x, (u + v) / 2f, (a + c) / 2f), Vector3.UnitX, c - a, v - u, new Vector4(r.X + 4f, r.Y + (y1 - v) / h * r.W, 8f, (v - u) / h * r.W)); }
                    Ground(z0 + 0.03f, cz - half, y0, y1); Ground(cz + half, z1 - 0.03f, y0, y1); Ground(cz - half, cz + half, y0, from); Ground(cz - half, cz + half, to, y1);
                }
                else b.SignFace(P(x, sy, sz), Vector3.UnitX, part * scale, h, new Vector4(r.X + (r.Z - part) / 2f, r.Y, part, r.W));
                if (!moved && rest > 0.02f) foreach (int e in new[] { -1, 1 }) b.SignFace(P(x, sy, sz + e * (part * scale + rest) / 2f), Vector3.UnitX, rest, h, new Vector4(r.X + 4f, r.Y, 8f, r.W));
            }
            if (b.Lod == 2) { b.Quad(P(front, f, z0), P(front, f, z1), P(front, sill, z1), P(front, sill, z0), Vector3.UnitX, Mat.PaneLit); return; }

            // windows left and right of the door
            foreach (var (p, q) in new[] { (z0, door - dh - 0.08f), (door + dh + 0.08f, z1) })
            {
                if (q - p < 0.35f) { if (q - p > 0.003f) b.Box(front - 0.10f, front + 0.06f, f, sill, p, q, wall); continue; }
                b.Box(front - 0.12f, front + 0.08f, f, low, p, q, wall); b.Box(front - 0.14f, front + 0.12f, low, low + 0.05f, p, q, Mat.SteelDark); b.Box(front - 0.08f, front + 0.05f, head, sill, p, q, Mat.SteelDark);
                b.Quad(P(front, low + 0.05f, p), P(front, low + 0.05f, q), P(front, head, q), P(front, head, p), Vector3.UnitX, Mat.Glass); int n = Math.Max(1, (int)MathF.Round((q - p) / 1.35f)); for (int i = 0; i <= n; i++) { float z = p + (q - p) * i / n; b.Box(front - 0.05f, front + 0.05f, low, sill, MathF.Max(p, z - 0.03f), MathF.Min(q, z + 0.03f), Mat.SteelDark); }
                // the display: a floor, walls round it, light from above
                float back = front - deep; b.Quad(P(back, low + 0.05f, p), P(front - 0.14f, low + 0.05f, p), P(front - 0.14f, low + 0.05f, q), P(back, low + 0.05f, q), Vector3.UnitY, Mat.Wood); b.Quad(P(back, low, p), P(back, low, q), P(back, sill, q), P(back, sill, p), Vector3.UnitX, trade == Trade.Gallery || trade == Trade.Flowers ? Mat.Panel : trade == Trade.Books ? Mat.SteelWhite : Mat.ClothC);
                b.Quad(P(back, head, p), P(front - 0.08f, head, p), P(front - 0.08f, head, q), P(back, head, q), -Vector3.UnitY, Mat.Panel); foreach (int e in new[] { -1, 1 }) { float z = e < 0 ? p + 0.008f : q - 0.008f; b.Quad(P(back, low, z), P(front, low, z), P(front, head, z), P(back, head, z), P(0, 0, -e), Mat.Panel); }
                b.Quad(P(front - 0.62f, head - 0.006f, p + 0.2f), P(front - 0.54f, head - 0.006f, p + 0.2f), P(front - 0.54f, head - 0.006f, q - 0.2f), P(front - 0.62f, head - 0.006f, q - 0.2f), -Vector3.UnitY, Mat.LedWarm);
                if (b.Lod == 0) for (float z = p + 0.62f; z < q - 0.45f; z += 1.12f) Show(b, trade, back, front, low + 0.05f, z, Dice(seed, (int)(z * 7f), 8));
            }
            // the door: frosted glass in a dark frame
            b.Box(front - 0.10f, front + 0.10f, f, sill, door - dh - 0.08f, door - dh, Mat.SteelDark); b.Box(front - 0.10f, front + 0.10f, f, sill, door + dh, door + dh + 0.08f, Mat.SteelDark); b.Box(front - 0.10f, front + 0.10f, f + 2.25f, f + 2.33f, door - dh, door + dh, Mat.SteelDark); b.Box(front - 0.10f, front + 0.04f, f, f + 0.10f, door - dh, door + dh, Mat.SteelDark);
            b.Quad(P(front - 0.02f, f + 0.10f, door - dh), P(front - 0.02f, f + 0.10f, door + dh), P(front - 0.02f, sill, door + dh), P(front - 0.02f, sill, door - dh), Vector3.UnitX, Mat.PaneLit); b.Box(front + 0.02f, front + 0.07f, f + 0.75f, f + 1.65f, door + dh - 0.16f, door + dh - 0.12f, Mat.Stainless);
            // a thin roof of steel, wood below; or cloth
            if (trade == Trade.Bakery || trade == Trade.Flowers || trade == Trade.Market)
            {
                Mat cloth = trade == Trade.Bakery ? Mat.ClothC : trade == Trade.Flowers ? Mat.TrainStripe : Mat.ClothB; float ya = sill - 0.02f, yb = sill - 0.46f, x = front + 0.10f, e = front + 1.15f; b.Extrude(new[] { Q(x, ya - 0.03f), Q(e, yb - 0.03f), Q(e, yb + 0.01f), Q(x, ya + 0.01f) }, z0 + 0.12f, z1 - 0.12f, false, cloth); b.Box(e - 0.012f, e + 0.012f, yb - 0.18f, yb + 0.005f, z0 + 0.12f, z1 - 0.12f, cloth);
            }
            else { const float l = 0.95f; b.Box(front, front + l, sill - 0.05f, sill + 0.03f, z0 + 0.05f, z1 - 0.05f, Mat.SteelDark); b.Quad(P(front, sill - 0.054f, z0 + 0.09f), P(front + l - 0.04f, sill - 0.054f, z0 + 0.09f), P(front + l - 0.04f, sill - 0.054f, z1 - 0.09f), P(front, sill - 0.054f, z1 - 0.09f), -Vector3.UnitY, Mat.Wood); b.Quad(P(front + 0.55f, sill - 0.062f, z0 + 0.4f), P(front + 0.61f, sill - 0.062f, z0 + 0.4f), P(front + 0.61f, sill - 0.062f, z1 - 0.4f), P(front + 0.55f, sill - 0.062f, z1 - 0.4f), -Vector3.UnitY, Mat.LedWarm); }
            b.Lamp(P(front + 0.6f, sill - 0.4f, (z0 + z1) / 2f), 0.8f, true); if (b.Lod == 0) Before(b, trade, front, f, z0, z1, door, seed);
        }

        /// <summary>One group of things in a shop window, about a metre wide.</summary>
        static void Show(MeshBuilder b, Trade t, float back, float front, float y, float z, int seed)
        {
            float x = front - 0.62f; Mat Any(int i, params Mat[] m) => m[(seed + i & 1023) % m.Length];
            void Table(float high, Mat m) { b.Box(x - 0.28f, x + 0.28f, y + high - 0.05f, y + high, z - 0.45f, z + 0.45f, m, 0.008f); foreach (int g in new[] { -1, 1 }) b.Box(x - 0.22f, x + 0.22f, y, y + high - 0.05f, z + g * 0.38f - 0.02f, z + g * 0.38f + 0.02f, Mat.SteelDark); }
            void Shelves(int n, Action<float, float> put) { float wall = back + 0.02f; b.Box(wall, wall + 0.30f, y, y + 0.06f, z - 0.50f, z + 0.50f, Mat.Wood); for (int r = 0; r < n; r++) { float h = y + 0.10f + r * 0.46f; b.Box(wall, wall + 0.30f, h, h + 0.03f, z - 0.50f, z + 0.50f, Mat.Wood); put(wall + 0.16f, h + 0.03f); } foreach (int g in new[] { -1, 1 }) b.Box(wall, wall + 0.304f, y, y + 0.10f + n * 0.46f, z + g * 0.50f - 0.015f, z + g * 0.50f + 0.015f, Mat.SteelDark); }
            switch (t)
            {
                case Trade.Cafe: case Trade.Bar:
                    Shelves(4, (px, h) => { for (int i = 0; i < 6; i++) if ((seed + i * 5 + (int)(h * 9f)) % 5 != 0) b.Cylinder(P(px, h, z - 0.40f + i * 0.16f), P(px, h + (t == Trade.Bar ? 0.30f : 0.16f), z - 0.40f + i * 0.16f), 0.045f, Any(i, t == Trade.Bar ? new[] { Mat.TrainStripe, Mat.Wood, Mat.ClothB } : new[] { Mat.SteelWhite, Mat.ClothC, Mat.SteelDark }), t == Trade.Bar ? 0.02f : 0.05f, 7); });
                    b.Beam(P(x, y + 2.28f, z), P(x, y + 1.75f, z), 0.015f, 0.015f, Mat.SteelDark); b.Cylinder(P(x, y + 1.55f, z), P(x, y + 1.78f, z), 0.15f, Mat.SteelDark, 0.05f, 12); break;
                case Trade.Bakery:
                    Table(0.62f, Mat.Wood); for (int i = 0; i < 6; i++) b.Sphere(P(x - 0.13f + 0.26f * (i % 2), y + 0.68f, z - 0.3f + 0.3f * (i / 2)), 0.10f, Mat.Wood, 8, 5, P(1f, 0.7f, 1.25f)); Shelves(3, (px, h) => { for (int i = 0; i < 4; i++) b.Sphere(P(px, h + 0.07f, z - 0.36f + i * 0.24f), 0.10f, Mat.Wood, 7, 4, P(1f, 0.75f, 1f)); }); break;
                case Trade.Flowers: Vase(b, P(x, y, z - 0.28f), 0.36f, seed); Vase(b, P(x - 0.25f, y, z + 0.05f), 0.52f, seed + 3); Vase(b, P(x + 0.05f, y, z + 0.32f), 0.28f, seed + 5); break;
                case Trade.Books:
                    Shelves(4, (px, h) => { float at = z - 0.46f; for (int i = 0; i < 14 && at < z + 0.42f; i++) { float w = 0.035f + 0.012f * (Dice(seed, i, (int)(h * 7f)) % 3), high = 0.24f + 0.03f * (Dice(i, seed, 3) % 4); b.Box(px - 0.10f, px + 0.10f, h, h + high, at, at + w, Any(Dice(i, (int)(h * 11f), seed), Mat.ClothB, Mat.SeatShell, Mat.ClothC, Mat.TrainStripe, Mat.ClothA, Mat.Wood)); at += w + 0.006f; } });
                    Table(0.50f, Mat.Wood); for (int i = 0; i < 3; i++) b.Box(x - 0.13f, x + 0.13f, y + 0.50f, y + 0.55f + 0.05f * ((seed + i) % 3), z - 0.38f + i * 0.28f, z - 0.20f + i * 0.28f, Any(i, Mat.SeatShell, Mat.ClothB, Mat.ClothC)); break;
                case Trade.Market:
                    for (int r = 0; r < 2; r++) for (int k = 0; k < 2; k++) { float px = x - 0.30f + r * 0.42f, h = y + 0.62f - r * 0.24f, pz = z - 0.25f + k * 0.5f; b.Box(px - 0.20f, px + 0.20f, y, h, pz - 0.23f, pz + 0.23f, Mat.Wood); Mat m = Any(r * 2 + k, Mat.Tactile, Mat.ClothB, Mat.Leaf, Mat.TrainStripe); for (int i = 0; i < 4; i++) b.Sphere(P(px - 0.09f + 0.18f * (i % 2), h + 0.05f, pz - 0.10f + 0.20f * (i / 2)), 0.10f, m, 7, 4); } break;
                case Trade.Bicycles: Bicycle(b, P(x - 0.1f, y, z), (seed & 1) == 0 ? Mat.ClothB : Mat.SeatShell); break;
                default:
                    b.Box(back + 0.01f, back + 0.05f, y + 0.55f, y + 1.65f, z - 0.42f, z + 0.42f, Mat.SteelDark); b.Quad(P(back + 0.055f, y + 0.60f, z - 0.37f), P(back + 0.055f, y + 0.60f, z + 0.37f), P(back + 0.055f, y + 1.60f, z + 0.37f), P(back + 0.055f, y + 1.60f, z - 0.37f), Vector3.UnitX, Any(0, Mat.SeatShell, Mat.ClothB, Mat.Tactile, Mat.ClothA)); b.Box(x - 0.17f, x + 0.17f, y, y + 0.75f, z - 0.17f, z + 0.17f, Mat.SteelWhite, 0.01f); b.Sphere(P(x, y + 0.93f, z), 0.17f, Any(1, Mat.Stainless, Mat.SteelDark, Mat.Coping), 12, 8); break;
            }
        }

        /// <summary>A bucket of flowers.</summary>
        static void Vase(MeshBuilder b, Vector3 p, float high, int seed)
        {
            Mat[] m = { Mat.ClothB, Mat.Tactile, Mat.WhiteLine, Mat.SeatShell }; b.Cylinder(p, p + P(0, high, 0), 0.10f, Mat.Stainless, 0.13f, 10); b.Sphere(p + P(0, high + 0.12f, 0), 0.17f, Mat.Leaf, 8, 5); for (int i = 0; i < 5; i++) { float t = i * 1.2566f + seed; b.Sphere(p + P(0.11f * MathF.Cos(t), high + 0.24f + 0.04f * (i % 2), 0.11f * MathF.Sin(t)), 0.055f, m[(seed + i / 2 & 1023) % 4], 6, 4); }
        }

        /// <summary>Seen from its side, about a metre long.</summary>
        static void Bicycle(MeshBuilder b, Vector3 p, Mat paint)
        {
            const float r = 0.30f; Vector3 A(float z, float y) => p + P(0, y, z); foreach (float z in new[] { -0.48f, 0.48f }) { var rim = new Vector3[17]; for (int i = 0; i <= 16; i++) rim[i] = A(z + r * MathF.Cos(i * MathF.PI / 8f), r + 0.02f + r * MathF.Sin(i * MathF.PI / 8f)); b.Tube(rim, 0.018f, Mat.Rubber, 5); }
            foreach (var (s, e) in new[] { (A(-0.48f, 0.32f), A(-0.05f, 0.30f)), (A(-0.05f, 0.30f), A(-0.20f, 0.74f)), (A(-0.18f, 0.68f), A(0.33f, 0.70f)), (A(-0.05f, 0.30f), A(0.33f, 0.66f)), (A(-0.48f, 0.32f), A(-0.18f, 0.68f)), (A(0.48f, 0.32f), A(0.31f, 0.86f)) }) b.Cylinder(s, e, 0.017f, paint, 0.017f, 6);
            b.Box(p.X - 0.05f, p.X + 0.05f, p.Y + 0.74f, p.Y + 0.79f, p.Z - 0.32f, p.Z - 0.10f, Mat.SteelDark, 0.01f); b.Cylinder(p + P(-0.20f, 0.87f, 0.31f), p + P(0.20f, 0.87f, 0.31f), 0.013f, Mat.SteelDark, 0.013f, 6);
        }

        /// <summary>What stands before the shop, under the arch.</summary>
        static void Before(MeshBuilder b, Trade t, float front, float f, float z0, float z1, float door, int seed)
        {
            bool Free(float z, float half) => MathF.Abs(z - door) > 0.75f + half && z - half > z0 + 0.95f && z + half < z1 - 0.10f; bool Room(float z, float half) => MathF.Abs(z - door) > 0.75f + half && z - half > z0 + 0.1f && z + half < z1 - 0.1f;
            switch (t)
            {
                case Trade.Cafe: case Trade.Bar:
                    int put = 0; for (float z = z0 + 0.9f; z < z1 - 0.8f && put < 2; z += 0.3f)
                    {
                        if (!Room(z, 0.75f)) continue; float x = front + 0.62f; b.Cylinder(P(x, f, z), P(x, f + 0.03f, z), 0.20f, Mat.SteelDark, 0.20f, 12); b.Cylinder(P(x, f, z), P(x, f + 0.72f, z), 0.025f, Mat.SteelDark, 0.025f, 8); b.Cylinder(P(x, f + 0.72f, z), P(x, f + 0.745f, z), 0.30f, Mat.Wood, 0.30f, 16);
                        foreach (int g in new[] { -1, 1 }) { float c = z + g * 0.52f; b.Box(x - 0.19f, x + 0.19f, f + 0.43f, f + 0.46f, c - 0.18f, c + 0.18f, Mat.Wood, 0.008f); b.Box(x - 0.19f, x + 0.19f, f + 0.62f, f + 0.84f, c + g * 0.16f, c + g * 0.18f, Mat.Wood); foreach (int i in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 }) b.Box(x + i * 0.16f - 0.012f, x + i * 0.16f + 0.012f, f, f + (j == g ? 0.84f : 0.43f), c + j * 0.16f - 0.012f, c + j * 0.16f + 0.012f, Mat.SteelDark); }
                        put++; z += 1.6f;
                    }
                    break;
                case Trade.Flowers: for (float z = z0 + 0.35f; z < z1 - 0.3f; z += 0.42f) if (Room(z, 0.12f)) { int k = Dice(seed, (int)(z * 9f), 6); Vase(b, P(front + 0.34f, f + 0.02f, z), 0.44f, k); if (k % 2 == 0) Vase(b, P(front + 0.66f, f + 0.02f, z + 0.12f), 0.26f, k + 2); } break;
                case Trade.Market:
                    for (float z = z0 + 0.5f; z < z1 - 0.4f; z += 0.62f) { if (!Room(z, 0.28f)) continue; Mat m = new[] { Mat.Tactile, Mat.ClothB, Mat.Leaf, Mat.TrainStripe }[Dice(seed, (int)(z * 9f), 6) % 4]; b.Box(front + 0.14f, front + 0.66f, f, f + 0.52f, z - 0.27f, z + 0.27f, Mat.Wood, 0.01f); for (int i = 0; i < 9; i++) b.Sphere(P(front + 0.25f + 0.15f * (i % 3), f + 0.55f, z - 0.16f + 0.16f * (i / 3)), 0.085f, m, 7, 4); }
                    break;
                case Trade.Books: case Trade.Gallery: for (float z = z0 + 1.0f; z < z1 - 0.9f; z += 0.3f) if (Room(z, 0.85f)) { LongBench(b, front + 0.22f, front + 0.62f, z - 0.8f, z + 0.8f, f); break; } break;
                case Trade.Bicycles: for (float z = z0 + 1.0f; z < z1 - 0.9f; z += 0.3f) if (Room(z, 0.85f)) { Bicycle(b, P(front + 0.42f, f, z), Mat.TrainStripe); break; } break;
            }
            if (t == Trade.Cafe || t == Trade.Bakery || t == Trade.Bar) foreach (float z in new[] { door + 0.95f, door - 0.95f })     // a board with the menu
                {
                    if (z < z0 + 0.3f || z > z1 - 0.3f) continue; float x = front + 1.02f; foreach (int g in new[] { -1, 1 }) b.Beam(P(x + g * 0.20f, f, z), P(x + g * 0.02f, f + 0.88f, z), 0.46f, 0.025f, g > 0 ? Mat.SteelDark : Mat.Wood, up: Vector3.UnitX); break;
                }
        }
    }
}
