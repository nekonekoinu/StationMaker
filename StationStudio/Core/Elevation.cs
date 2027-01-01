using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The outside of the storeys over a hall. A building is a few large pieces and not a row of rooms: a tall glass front before the open space with the stairs,
    /// glass before floors that go through from end to end, and between them walls without any window. (In 0.61.0 every shop had a front of its own, in 0.62.0
    /// a frame of its own: from the street that was a wall of small rooms.) What the closed parts are made of is in Trims.
    /// Everything stays under the edge of the platforms, 0.45 m before the line of the wall; behind the glass stairs come as near as 0.04 m to that line.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>From the line of a wall: how far out closed parts, glass and frames stand; how far inside floors end at the end walls.</summary>
        const float TowerOut = 0.17f, GlassOut = 0.10f, FrameOut = 0.40f, WallIn = -0.02f, WallBack = 0.45f, Bookend = 1.30f, Cornice = 0.36f;

        /// <summary>How the glass before the floors is divided. Grid: large white frames, each over several panes; Ledges: the floors stand out; Fins: upright blades from the hall to the cornice.</summary>
        enum Order { Grid, Ledges, Fins }

        /// <summary>What the closed parts of a building are made of, and its frames; one of these for the whole building.</summary>
        sealed class Cladding { public Mat Wall, Head, Frame; public Order Order; }

        /// <summary>For the program's own pictures: 0..3 = the closed parts, plus 4 for each order. -1 = as the seed says.</summary>
        public static int Shown = -1;

        static Cladding CladdingOf(StationSpec s)
        {
            if (s.Dress?.Classic != null) return new Cladding { Wall = ClassicArt.Cream, Head = ClassicArt.Cream, Frame = Mat.FrameDark, Order = Order.Ledges };      // boards and iron, as its footbridge
            int seed = SeedOf(s), k = Shown < 0 ? seed % 4 : Shown % 4; Mat wall = (Mat)((int)Mat.TrimTile + 2 * k); bool dark = DarkSteel(s.Look);
            return new Cladding { Wall = wall, Head = wall + 1, Frame = dark ? Mat.FrameDark : Mat.FrameLight, Order = (Order)(Shown < 0 ? Dice(seed, 2, 5) % 3 : Shown / 4 % 3) };
        }

        /// <summary>Is the steel of this look a dark one?</summary>
        static bool DarkSteel(Recipe look)
        {
            Mat m = look.Materials == null ? Mat.SteelWhite : look.Materials[(int)Mat.SteelWhite]; if (look.Colors.TryGetValue(m, out Shade c)) return c.Rgb.X * 0.3f + c.Rgb.Y * 0.6f + c.Rgb.Z * 0.1f < 0.5f; return m == Mat.SteelDark;
        }

        /// <summary>One upright wall. o: metres outwards from its line, a: along it. Heights are level.</summary>
        readonly struct Wall
        {
            readonly MeshBuilder _b; readonly bool _across; readonly float _line; readonly int _g;
            /// <summary>across: it runs across the tracks, at the end of the building. g: which way is outwards.</summary>
            public Wall(MeshBuilder b, bool across, float line, int g) { _b = b; _across = across; _line = line; _g = g; }
            public int Lod => _b.Lod;
            Vector3 At(float o, float y, float a) => _across ? P(a, y, _line + _g * o) : P(_line + _g * o, y, a);
            Vector3 Out => _across ? P(0f, 0f, _g) : P(_g, 0f, 0f);
            public void Box(float o0, float o1, float y0, float y1, float a0, float a1, Mat m, float bevel = 0f)
            {
                if (y1 - y0 < 0.004f || a1 - a0 < 0.004f) return; float p = _line + _g * o0, q = _line + _g * o1; if (_across) _b.Box(a0, a1, y0, y1, p, q, m, bevel); else _b.Box(p, q, y0, y1, a0, a1, m, bevel);
            }
            /// <summary>What is seen of it from outside.</summary>
            public void Face(float o, float y0, float y1, float a0, float a1, Mat m) => Slant(o, y0, y1, y1, a0, a1, m);
            /// <summary>The same with an upper edge that rises.</summary>
            public void Slant(float o, float y0, float t0, float t1, float a0, float a1, Mat m) => _b.Quad(At(o, y0, a0), At(o, y0, a1), At(o, t1, a1), At(o, t0, a0), Out, m);
            /// <summary>A picture that lies on it.</summary>
            public void Print(float o, float y, float a, float w, float h, Vector4 region) => _b.PrintFace(At(o, y, a), Out, w, h, region);

            /// <summary>A closed part of the wall in one of the patterns of Trims, with its two sides back to the line of the wall. The courses begin at the top, so that they are the same all round.</summary>
            public void Clad(Mat wall, Mat head, float o, float back, float y0, float y1, float a0, float a1)
            {
                if (y1 - y0 < 0.02f || a1 - a0 < 0.02f) return; float top = y1; Mat m = head; float high = Trims.Head;
                while (top > y0 + 1e-3f)
                {
                    float low = MathF.Max(y0, top - high), v0 = 1f - (top - low) / high; Vector3 n = Out; const float l = Trims.Long;
                    _b.Quad(At(o, low, a0), At(o, low, a1), At(o, top, a1), At(o, top, a0), n, n, n, n, Q(a0 / l, v0), Q(a1 / l, v0), Q(a1 / l, 1f), Q(a0 / l, 1f), m);
                    foreach (int e in new[] { -1, 1 })
                    {
                        float a = e < 0 ? a0 : a1; Vector3 side = _across ? P(e, 0f, 0f) : P(0f, 0f, e); float u0 = (a + e * (back - o)) / l; _b.Quad(At(o, low, a), At(back, low, a), At(back, top, a), At(o, top, a), side, side, side, side, Q(a / l, v0), Q(u0, v0), Q(u0, 1f), Q(a / l, 1f), m);
                    }
                    top = low; m = wall; high = Trims.Wall;
                }
            }
        }

        /// <summary>
        /// The walls of storeys that lie over each other. ys: the lower edge of each and the upper one of the last; zones: how they are divided along the track; half: from the middle to both ends.
        /// upper: how high the platforms are over a place: so far the closed parts and the tall glass go. Between them is Attic.
        /// </summary>
        static void Elevation(MeshBuilder b, Cladding clad, float[] ys, List<Zone> zones, float x0, float x1, float half, int seed, Func<float, float, float> upper)
        {
            float low = ys[0] - 0.02f; const float corner = TowerOut;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? x1 : x0; var w = new Wall(b, false, x, g); int closed = 0;
                for (int i = 0; i < zones.Count; i++)
                {
                    Zone z = zones[i]; float a = i == 0 ? z.A - corner : z.A, c = i == zones.Count - 1 ? z.B + corner : z.B, up = MathF.Max(upper(x, z.A), upper(x, z.B));
                    if (z.Kind == Space.Void) Tall(w, clad, low, t => upper(x, t), a, c);
                    else if (z.Kind == Space.Open) Curtain(w, clad, ys, a, c);
                    else { w.Clad(clad.Wall, clad.Head, TowerOut, WallIn, low, up, a, c); if (z.Long > 5f) Boards(w, clad, low, up, z, i == 0 || i == zones.Count - 1, seed + g * 3 + closed++); }
                }
                // the end of the building: between its corners as beside them
                Zone last = g > 0 ? zones[zones.Count - 1] : zones[0], next = zones.Count == 1 ? last : g > 0 ? zones[zones.Count - 2] : zones[1]; float line = g * half; var e = new Wall(b, true, line, g); float top = MathF.Max(upper(x0, line), upper(x1, line));
                if (Shut(last, x1 - x0)) { EndWall(e, clad, low, ys, upper, line, x0, x1); continue; }
                float p = x0 + Bookend, q = x1 - Bookend; const float face = TowerOut + 0.004f; /* as EndWall */ e.Clad(clad.Wall, clad.Head, face, WallIn, low, top, x0 - face, p); e.Clad(clad.Wall, clad.Head, face, WallIn, low, top, q, x1 + face);
                if (next.Kind == Space.Void) { float deck = ys[ys.Length - 1]; Tall(e, clad, low, _ => deck, p, q, false); } else Curtain(e, clad, ys, p, q);
            }
        }

        /// <summary>Is the end of the building a wall? Else it is glass between its corners. last: the part next to it.</summary>
        static bool Shut(Zone last, float wide) => last.Kind == Space.Closed && last.Long > 2f || wide < 8f;

        /// <summary>The closed end of a building: a wall with a few upright slits of glass.</summary>
        static void EndWall(Wall e, Cladding clad, float y0, float[] ys, Func<float, float, float> upper, float line, float x0, float x1)
        {
            // under the viaduct it ends lower than under the platforms; the strip between is Attic's
            float y1 = ys[ys.Length - 1], wide = x1 - x0; int n = wide < 12f ? 1 : wide < 24f ? 2 : 3; const float half = 0.30f; const float face = TowerOut + 0.004f; /* before the sides of the long walls, not in one plane with them */ float at = x0 - face, lo = y0 + 0.9f, hi = y1 - 0.9f; if (hi - lo < 1.6f) n = 0;
            for (int i = 0; i < n; i++)
            {
                float m = x0 + wide * (i + 0.5f) / n; foreach (float s in new[] { m - 0.75f, m + 0.75f })
                {
                    e.Clad(clad.Wall, clad.Head, face, WallIn, y0, y1, at, s - half); e.Clad(clad.Wall, clad.Head, face, WallIn, hi, y1, s - half, s + half); e.Clad(clad.Wall, clad.Wall, face, WallIn, y0, lo, s - half, s + half); at = s + half;
                    e.Box(-0.06f, 0f, lo, hi, s - half, s + half, Mat.Spandrel); foreach (float f in new[] { s - half, s + half - 0.05f }) e.Box(0f, TowerOut + 0.02f, lo, hi, f, f + 0.05f, clad.Frame); e.Box(0f, TowerOut + 0.05f, lo - 0.05f, lo + 0.01f, s - half - 0.03f, s + half + 0.03f, clad.Frame);
                    for (int k = 1; k + 1 < ys.Length; k++) if (ys[k] > lo + 0.3f && ys[k] < hi - 0.3f) e.Box(-0.01f, 0.05f, ys[k] - 0.05f, ys[k] + 0.05f, s - half, s + half, clad.Frame);
                }
            }
            e.Clad(clad.Wall, clad.Head, face, WallIn, y0, y1, at, x1 + face);
        }

        /// <summary>
        /// What is on a closed part, one thing on each: a large poster, the boards of a few shops one above the other, or the board of one. All of it is out of
        /// Prints and the same in all languages. last: the part at the end of the building.
        /// </summary>
        static void Boards(Wall w, Cladding clad, float y0, float y1, Zone z, bool last, int seed)
        {
            float high = y1 - y0, wide = z.Long; int dice = Dice(seed, 3, 8); if (high < 3.2f) return; const float o = TowerOut; float mid = (z.A + z.B) / 2f;
            // over a wall as high as one storey, or now and then: one board
            if (high < 6.4f || dice % 5 == 0)
            {
                float h = MathF.Min(MathF.Min(high * 0.46f, 2.3f), (wide - 2.4f) / 2f); if (h < 0.8f) return; float y = high < 6.4f ? y0 + high * 0.52f : y1 - 1.5f - h / 2f;
                Board(w, clad, o, y, mid, h * 2f, h, Prints.Board(Prints.Of(dice / 5, seed & 3))); return;
            }
            if (last && dice % 5 < 4)
            {
                float h = MathF.Min(MathF.Min(high - 2.8f, 5.4f), (wide - 2.6f) * 1.5f), across = h / 1.5f, y = y0 + (high - 0.5f) / 2f; if (h < 2.4f) return;
                Board(w, clad, o, y, mid, across, h, Prints.Poster(dice / 5)); if (w.Lod > 1) return;
                // a lamp on two arms over it
                w.Box(o + 0.20f, o + 0.26f, y + h / 2f + 0.20f, y + h / 2f + 0.25f, mid - across * 0.42f, mid + across * 0.42f, clad.Frame); foreach (int g in new[] { -1, 1 }) w.Box(o - 0.02f, o + 0.24f, y + h / 2f + 0.21f, y + h / 2f + 0.24f, mid + g * across * 0.3f - 0.015f, mid + g * across * 0.3f + 0.015f, clad.Frame); return;
            }
            {
                float across = MathF.Min(2.5f, wide - 2.6f), h = across / 2f; const float gap = 0.09f; int n = Math.Min(4, (int)((high - 2.4f) / (h + gap))); if (n < 1) return; float top = y1 - 1.45f, a = wide > 8f ? (dice % 2 == 0 ? z.A + 1.3f + across / 2f : z.B - 1.3f - across / 2f) : mid, foot = top - n * (h + gap);
                // two posts that carry them
                if (w.Lod < 2) foreach (int g in new[] { -1, 1 }) w.Box(o - 0.02f, o + 0.05f, foot - 0.10f, top + 0.12f, a + g * across * 0.34f - 0.03f, a + g * across * 0.34f + 0.03f, clad.Frame);
                for (int i = 0; i < n; i++) Board(w, clad, o + 0.04f, foot + gap + h / 2f + i * (h + gap), a, across, h, Prints.Board(Prints.Of(dice / 7, n - 1 - i)));
            }
        }

        /// <summary>One picture in a slim frame; its middle, its size.</summary>
        static void Board(Wall w, Cladding clad, float o, float y, float a, float wide, float high, Vector4 region)
        {
            const float rim = 0.045f, deep = 0.09f; if (w.Lod < 2) w.Box(o - 0.02f, o + deep, y - high / 2f - rim, y + high / 2f + rim, a - wide / 2f - rim, a + wide / 2f + rim, clad.Frame, 0.012f); w.Print(o + (w.Lod < 2 ? deep + 0.006f : 0.02f), y, a, wide, high, region);
        }

        /// <summary>Glass in one piece from the roof of the hall up to the platforms, before the space where the stairs are.</summary>
        static void Tall(Wall w, Cladding clad, float y0, Func<float, float> upper, float a, float c, bool deep = true)
        {
            Mat m = clad.Frame; float top = MathF.Min(upper(a), upper(c)); const float jamb = 0.34f, foot = 0.34f; float o1 = deep ? FrameOut : 0.30f;
            foreach (float at in new[] { a, c - jamb }) w.Box(WallIn, o1, y0, upper(at + jamb / 2f), at, at + jamb, m, 0.015f); w.Box(WallIn, o1 - 0.02f, y0, y0 + foot, a + jamb, c - jamb, m, 0.015f);
            float p = a + jamb, q = c - jamb; int n = Math.Max(1, (int)MathF.Round((q - p) / 1.8f)), rows = Math.Max(1, (int)MathF.Round((top - y0 - foot) / 2.6f)); float d = (q - p) / n, h = (top - y0 - foot) / rows;
            for (int i = 1; i < n; i++) { if (w.Lod == 2 && i % 2 == 1) continue; float at = p + i * d, up = upper(at); w.Box(GlassOut - 0.06f, o1 - 0.05f, y0 + foot - 0.02f, up, at - 0.035f, at + 0.035f, m, 0.006f); }
            for (int k = 1; k < rows; k++) { float y = y0 + foot + k * h; w.Box(GlassOut - 0.05f, GlassOut + 0.05f, y - 0.03f, y + 0.03f, p, q, Mat.SteelDark); }
            for (int i = 0; i < n; i++) { float s = p + i * d + (i == 0 ? 0f : 0.035f), t = p + (i + 1) * d - (i == n - 1 ? 0f : 0.035f); w.Slant(GlassOut, y0 + foot - 0.02f, upper(s) + 0.02f, upper(t) + 0.02f, s, t, Mat.Glass); }
        }

        /// <param name="seen">Nothing stands behind it: seen from inside, the pillars are before the dark strips.</param>
        /// <summary>The glass before floors that go through: a frame round all of it, dark strips before the edges of the floors, and the lines of the order.</summary>
        static void Curtain(Wall w, Cladding clad, float[] ys, float a, float c, bool seen = false)
        {
            int n = ys.Length - 1; Mat m = clad.Frame; const float jamb = 0.42f, foot = 0.30f; float y0 = ys[0] - 0.02f, y1 = ys[n], under = y1 - Cornice, p = a + jamb, q = c - jamb; if (q - p < 1f) { w.Clad(clad.Wall, clad.Head, TowerOut, WallIn, y0, y1, a, c); return; }
            w.Box(WallIn, FrameOut + 0.02f, under, y1, a, c, m, 0.018f); foreach (float at in new[] { a, c - jamb }) w.Box(WallIn, FrameOut, y0, under, at, at + jamb, m, 0.018f); w.Box(WallIn, FrameOut - 0.02f, y0, y0 + foot, p, q, m, 0.018f);
            int panes = Math.Max(1, (int)MathF.Round((q - p) / 1.5f)); float d = (q - p) / panes; int bay = Math.Max(1, (int)MathF.Round((q - p) / 7.2f)); bool Pier(int i) => clad.Order == Order.Grid && Array.Exists(Bays(bay, panes), k => k == i);
            for (int i = 0; i < n; i++)
            {
                float lo = i == 0 ? y0 + foot : ys[i] + 0.36f, hi = i == n - 1 ? under : ys[i + 1] - 0.46f;
                // before the edge of the floor over it
                if (i < n - 1)
                {
                    w.Box(WallIn, GlassOut + 0.015f, hi, ys[i + 1] + 0.36f, p, q, Mat.Spandrel);
                    if (clad.Order == Order.Ledges) { w.Box(GlassOut, FrameOut + 0.02f, ys[i + 1] - 0.17f, ys[i + 1] + 0.13f, p, q, m, 0.018f); if (w.Lod < 2) w.Box(GlassOut, FrameOut - 0.03f, ys[i + 1] - 0.20f, ys[i + 1] - 0.165f, p, q, Mat.Soffit); }
                    if (clad.Order == Order.Grid) w.Box(GlassOut, GlassOut + 0.10f, ys[i + 1] - 0.10f, ys[i + 1] + 0.10f, p, q, m, 0.01f);
                }
                foreach (float y in new[] { lo + 0.025f, hi - 0.025f }) w.Box(GlassOut - 0.05f, GlassOut + 0.035f, y - 0.025f, y + 0.025f, p, q, Mat.SteelDark);
                if (clad.Order == Order.Grid && hi - lo > 1.9f && w.Lod < 2) w.Box(GlassOut - 0.04f, GlassOut + 0.035f, hi - 0.72f, hi - 0.67f, p, q, Mat.SteelDark);
                for (int k = 0; k < panes; k++) w.Face(GlassOut, lo + 0.03f, hi - 0.03f, p + k * d + 0.02f, p + (k + 1) * d - 0.02f, Mat.Glass);
                if (clad.Order != Order.Fins) for (int k = 0; k <= panes; k++) { if (Pier(k)) continue; float at = MathF.Max(p + 0.025f, MathF.Min(q - 0.025f, p + k * d)); w.Box(GlassOut - 0.05f, GlassOut + (clad.Order == Order.Ledges ? 0.09f : 0.035f), lo, hi, at - 0.025f, at + 0.025f, Mat.SteelDark); }
            }
            if (clad.Order == Order.Fins) for (int k = 1; k < panes; k++) { if (w.Lod == 2 && k % 2 == 1) continue; float at = p + k * d; bool broad = k % 4 == 0; w.Box(seen ? GlassOut - 0.07f : GlassOut - 0.05f, FrameOut - (broad ? 0.02f : 0.08f), y0 + foot - 0.01f, under + 0.01f, at - (broad ? 0.055f : 0.03f), at + (broad ? 0.055f : 0.03f), m, 0.006f); }
            if (clad.Order == Order.Grid) for (int k = 1; k < panes; k++) if (Pier(k)) { float at = p + k * d; w.Box(seen ? WallIn - 0.02f : WallIn, FrameOut - 0.01f, y0 + foot - 0.01f, under + 0.01f, at - 0.19f, at + 0.19f, m, 0.018f); }
        }

        /// <summary>Which of the lines between the panes are the edges of large frames.</summary>
        static int[] Bays(int bays, int panes) { var r = new int[bays - 1]; for (int i = 1; i < bays; i++) r[i - 1] = (int)MathF.Round(panes * i / (float)bays); return r; }

        /// <summary>Where stairs and lifts come nearer than this to the wall of one side, along the track.</summary>
        static List<(float A, float C)> OpenAt(Layout plan, List<Hole> shafts, float lift, int g, float line, float near)
        {
            var open = new List<(float A, float C)>(); foreach (Hole h in shafts) if ((g > 0 ? h.X1 : -h.X0) > line - near) open.Add((h.Z0 - 0.08f, h.Z1 + 0.08f));
            foreach (Layout.Platform o in plan.Platforms) if (g * o.StairX + 1.15f > line - near) { open.Add((lift - 1.25f, lift + 1.25f)); break; } open.Sort((p, q) => p.A.CompareTo(q.A)); return open;
        }

        /// <summary>The underside of the viaduct or of the platform over a place, level.</summary>
        static Func<float, float, float> PlatformsOver(StationSpec s) => (x, z) => { bool deck = false; foreach (float t in s.Plan.Tracks) deck |= MathF.Abs(x - t) < Viaduct.DeckEdge - 0.02f; return (deck ? Viaduct.DeckUnder : Viaduct.Under) + 0.05f + s.Line.Rise(z); };
        /// <summary>The highest of that between two places: the track may rise and fall again between them.</summary>
        static float HighestOver(StationSpec s, float x, float a, float c) { var over = PlatformsOver(s); float r = MathF.Max(over(x, a), over(x, c)); for (float z = MathF.Min(a, c) + 1f; z < MathF.Max(a, c); z += 1f) r = MathF.Max(r, over(x, z)); return r; }

        /// <summary>
        /// Between the cornice and the platforms: a dark strip that lies back, with upright ribs. Its lower edge is level like the building, its upper one follows
        /// the track. It stops where stairs and lifts come up at the wall, and before the tall glass; alone: no storey is under it, so it has glass there itself. Up to 0.61.0 it began below the cornice where the track lies higher, in the same plane as the top storey, and the two flickered.
        /// </summary>
        static void Attic(MeshBuilder b, StationSpec s, float x0, float x1, float z0, float z1, float from, bool alone = false, Hole? space = null)
        {
            Layout plan = s.Plan; const float back = -0.20f; Func<float, float, float> Upper = PlatformsOver(s); bool was = b.Level; b.Level = true;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? x1 : x0; var w = new Wall(b, false, x, g); int ribs = Math.Max(2, (int)MathF.Round((z1 - z0) / (b.Lod == 0 ? 0.75f : 1.5f))); List<(float A, float C)> open = OpenAt(plan, Shafts(s), Viaduct.LiftOf(s), g, g * x, -back + 0.06f); if (space is Hole v) { open.Add((v.Z0, v.Z1)); open.Sort((p, q) => p.A.CompareTo(q.A)); }
                void Strip(float o, float p, float q, Mat m) { int n = Math.Max(1, (int)MathF.Ceiling((q - p) / 3f)); for (int i = 0; i < n; i++) { float a = p + (q - p) * i / n, c = p + (q - p) * (i + 1) / n; w.Slant(o, from - 0.03f, Upper(x, a), Upper(x, c), a, c, m); } }
                foreach (var (p, q) in Cross.Without(z0, z1, open)) Strip(back, p, q, Mat.SteelDark); if (alone) foreach (var (p, q) in open) Strip(GlassOut, p, q, Mat.Glass);
                if (b.Lod < 2) for (int i = 0; i <= ribs; i++) { float z = z0 + 0.05f + (z1 - z0 - 0.1f) * i / ribs, up = MathF.Min(Upper(x, z - 0.03f), Upper(x, z + 0.03f)); if (up - from > 0.12f && !open.Exists(o => z > o.A - 0.04f && z < o.C + 0.04f)) w.Box(back - 0.02f, back + 0.12f, from - 0.02f, up - 0.02f, z - 0.03f, z + 0.03f, Mat.SteelDark); }
                AtticAcross(b, s, new Wall(b, true, g > 0 ? z1 : z0, g), g > 0 ? z1 : z0, x0 - back, x1 + back, from, back);
            }
            // the floors end at the open space: the same strip there, over their last ceiling
            if (space is Hole o2) foreach (int g in new[] { -1, 1 }) { float z = g < 0 ? o2.Z0 : o2.Z1; if (g * z < g * (g < 0 ? z0 : z1) - 2f) AtticAcross(b, s, new Wall(b, true, z, -g), z, x0 + 0.05f, x1 - 0.05f, from, -0.05f); }
            b.Level = was;
        }

        /// <summary>That strip across the tracks at z, from x0 to x1: under each viaduct as high as it hangs.</summary>
        static void AtticAcross(MeshBuilder b, StationSpec s, Wall e, float z, float x0, float x1, float from, float o)
        {
            Func<float, float, float> Upper = PlatformsOver(s); var cuts = new List<float> { x0, x1 }; foreach (float t in s.Plan.Tracks) foreach (int d in new[] { -1, 1 }) { float c = t + d * Viaduct.DeckEdge; if (c > x0 + 0.05f && c < x1 - 0.05f) cuts.Add(c); }
            cuts.Sort(); for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], c = cuts[i + 1], up = Upper((a + c) / 2f, z); if (c - a < 0.05f || up - from < 0.02f) continue; e.Face(o, from - 0.03f, up, a, c, Mat.SteelDark);
                if (b.Lod < 2) { int k = Math.Max(1, (int)MathF.Round((c - a) / 0.75f)); if (up - from > 0.12f) for (int j = 0; j <= k; j++) { float at = a + 0.04f + (c - a - 0.08f) * j / k; e.Box(o - 0.02f, o + 0.12f, from - 0.02f, up - 0.02f, at - 0.03f, at + 0.03f, Mat.SteelDark); } }
            }
        }
    }
}
