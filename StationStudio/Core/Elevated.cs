using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>The parts of a station on elevated tracks; places come from Viaduct. The hall is on the ground, so it and the stairs are made with level heights.</summary>
    public static partial class ModernStation
    {
        /// <summary>What the parts a recipe names are when the tracks are elevated.</summary>
        static readonly Dictionary<string, Part> s_High = new Dictionary<string, Part>
        {
            ["platform"] = (b, s) => { s_Parts["platform"](b, s); Slabs(b, s); HighEnd(b, s); },
            ["stairs"] = Climbs,
            ["canopy"] = HighCanopies,
            ["furniture"] = HighFurniture,
            ["street"] = Columns,
            ["concourse"] = GroundHall,
        };

        // ---------------------------------------------------------------- platforms

        /// <summary>The paving of a platform from x = a to b, with the openings over the stairs left out. In the frame of a face.</summary>
        static void PavingAroundStairs(MeshBuilder b, StationSpec s, float a, float back, bool island)
        {
            var v = new Viaduct(s); float h = s.PlatformTop;
            float x0 = (island ? back : s.Outer - 0.40f - StairHalf) - StairHalf - 0.03f, x1 = island ? back : s.Outer - 0.40f + 0.03f;
            if (s.Inside || v.Down != null) { x0 = (island ? back : s.Outer - Well.FromEdge) - Well.Half - 0.03f; x1 = island ? back : s.Outer - Well.FromEdge + Well.Half + 0.03f; }
            void Pave(float p, float q, float z0, float z1) { if (q - p > 0.01f) b.Quad(P(p, h, z0), P(q, h, z0), P(q, h, z1), P(p, h, z1), Vector3.UnitY, Mat.Paver); }
            float lo = s.Z0;
            foreach (var (z0, z1) in Openings(v)) { Pave(a, back, lo, z0); Pave(a, x0, z0, z1); Pave(x1, back, z0, z1); lo = z1; }
            Pave(a, back, lo, s.PlatformEnd);
        }

        static IEnumerable<(float, float)> Openings(Viaduct v)
        {
            if (v.Inner != null) { var all = new List<(float A, float B)> { (v.Inner.Top, Well.End) }; foreach (var o in v.Hatches) all.Add((o.A, o.B)); all.Sort((p, q) => p.A.CompareTo(q.A)); foreach (var m in all) yield return m; yield break; }
            if (v.Down != null) yield return v.Down.Mouth; if (v.Stair(1) == null) yield break;
            Viaduct.Climb d = v.Stair(-1), u = v.Stair(1); yield return (-d.Top, -d.Foot - d.Opening); yield return (u.Foot + u.Opening, u.Top);
        }

        /// <summary>What carries the platforms: a slab beside the viaduct, or between two of them, open where the stairs come up.</summary>
        static void Slabs(MeshBuilder b, StationSpec s)
        {
            var v = new Viaduct(s); float h = s.PlatformTop - 0.02f, u = Viaduct.Under;
            const float reach = Viaduct.DeckEdge - Layout.TrackToEdge - 0.25f;  // it begins inside the parapet of the viaduct
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float x0, x1, s0, s1;
                if (p.Island) { b.X = Centre(p); x1 = p.Width / 2f - reach; x0 = -x1; s0 = -StairHalf - 0.03f; s1 = StairHalf + 0.03f; }
                else { foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X; x0 = s.Edge + reach; x1 = s.Outer; s1 = s.Outer - 0.40f + 0.03f; s0 = s1 - 2f * StairHalf - 0.06f; }
                if (s.Inside || v.Down != null) { float c = p.Island ? 0f : s.Outer - Well.FromEdge; s0 = c - Well.Half - 0.03f; s1 = c + Well.Half + 0.03f; }
                void Run(float a, float c, float z0, float z1)
                {
                    if (c - a < 0.06f || z1 - z0 < 0.05f) return; bool l = p.Island ? a == x0 : a == x0, r = p.Island && c == x1; float k = MathF.Min(0.35f, (c - a) * 0.4f);
                    var q = new List<Vector2>(); if (l) { q.Add(Q(a, u + k)); q.Add(Q(a + k, u)); } else q.Add(Q(a, u)); if (r) { q.Add(Q(c - k, u)); q.Add(Q(c, u + k)); } else q.Add(Q(c, u)); q.Add(Q(c, h)); q.Add(Q(a, h));
                    b.Extrude(q, z0, z1, false, Mat.Concrete);
                }
                float lo = s.Z0; foreach (var (z0, z1) in Openings(v)) { Run(x0, x1, lo, z0); Run(x0, s0, z0, z1); Run(s1, x1, z0, z1); lo = z1; } Run(x0, x1, lo, s.PlatformEnd);
                // rails round the openings, on the side people come up open
                if (s.Inside || v.Down != null)
                {
                    float y = s.PlatformTop, za = v.Inner?.Top ?? 0f, zb = Well.End + 0.04f, c = (s0 + s1) / 2f;
                    if (v.Inner != null) { foreach (float x in new[] { s0 - 0.05f, s1 + 0.05f }) Guard(b, P(x, y, za), P(x, y, zb)); Guard(b, P(s0 - 0.05f, y, zb), P(s1 + 0.05f, y, zb)); Guard(b, P(s0 - 0.05f, y, za - 0.02f), P(c, y, za - 0.02f)); }
                    if (v.Rising != null) RiseGuard(b, s, v.Rising, s0, s1);
                    foreach (Well w in v.Down != null ? new List<Well> { v.Down } : v.More)
                    {
                        float a = w.Z(w.Top), e = w.Z(Well.End + 0.04f), o = w.Z(w.Top - 0.02f); foreach (float x in new[] { s0 - 0.05f, s1 + 0.05f }) Guard(b, P(x, y, MathF.Min(a, e)), P(x, y, MathF.Max(a, e)));
                        Guard(b, P(s0 - 0.05f, y, e), P(s1 + 0.05f, y, e)); Guard(b, P(w.Side > 0 ? s0 - 0.05f : c, y, o), P(w.Side > 0 ? c : s1 + 0.05f, y, o));
                    }
                }
                else if (!s.Bare && !s.Raised) foreach (int dir in new[] { 1, -1 })
                {
                    Viaduct.Climb c = v.Stair(dir); float za = c.Z(c.Opening) - dir * 0.04f, zb = c.Z(c.Length - 0.1f), y = s.PlatformTop;
                    Guard(b, P(s0 - 0.05f, y, za), P(s0 - 0.05f, y, zb)); Guard(b, P(s0 - 0.05f, y, za), P(s1 + 0.05f, y, za)); if (p.Island) Guard(b, P(s1 + 0.05f, y, za), P(s1 + 0.05f, y, zb));
                    float zr = zb + dir * 0.094f; b.Quad(P(s0, y - 0.25f, zr), P(s1, y - 0.25f, zr), P(s1, y, zr), P(s0, y, zr), P(0, 0, -dir), Mat.StairTread);
                }
                if (p.Island) continue;
                // the edge to the street: a cap on the slab's face, and a fence where the glass wall under the canopy ends
                List<(float A, float C)> gaps = s.Gaps(p); foreach (var (a, c) in Cross.Without(s.Z0, s.PlatformEnd, gaps)) b.Box(s.Outer - 0.01f, s.Outer + 0.07f, s.PlatformTop + 0.10f, s.PlatformTop + 0.22f, a, c, Mat.SteelWhite, 0.012f);
                b.Box(s.Outer - 0.01f, s.Outer + 0.05f, u - 0.02f, u + 0.10f, s.Z0, s.PlatformEnd, Mat.SteelWhite, 0.012f);
                foreach (int g in new[] { -1, 1 }) { float end = g > 0 ? s.PlatformEnd : -s.Z0, roof = g > 0 ? s.Roof1 : -s.Roof0; if (end - roof <= 0.6f) continue; if (gaps == null) Fence(b, P(s.Outer - 0.14f, s.PlatformTop + 0.17f, g * (roof - 1f)), P(s.Outer - 0.14f, s.PlatformTop + 0.17f, g * (end - 0.35f)), 1.10f); else foreach (var (a, c) in Cross.Without(MathF.Min(g * (roof - 1f), g * (end - 0.35f)), MathF.Max(g * (roof - 1f), g * (end - 0.35f)), gaps)) if (c - a > 0.3f) Fence(b, P(s.Outer - 0.14f, s.PlatformTop + 0.17f, a), P(s.Outer - 0.14f, s.PlatformTop + 0.17f, c), 1.10f); }
            }
        }

        /// <summary>A glass balustrade between two places at floor height.</summary>
        /// <summary>Between the posts of a rail in a classic station: iron rods instead of glass.</summary>
        static void Rods(MeshBuilder b, Vector3 p, Vector3 q, Vector3 d, float len, Vector3 across)
        {
            if (b.Lod == 2) return; Vector3 one = d / len, w = one * 0.011f, y0 = P(0f, 0.08f, 0f), y1 = P(0f, 1.08f, 0f); int n = Math.Max(1, (int)MathF.Round(len / (b.Lod == 0 ? 0.13f : 0.26f)));
            for (int i = 1; i < n; i++) { Vector3 m = p + d * (i / (float)n); foreach (int g in new[] { -1, 1 }) { Vector3 o = across * (g * 0.011f); b.Quad(m - w + o + y0, m + w + o + y0, m + w + o + y1, m - w + o + y1, across * g, Mat.SteelDark); if (b.Lod == 0) { Vector3 e = one * (g * 0.011f), t = across * 0.011f; b.Quad(m + e - t + y0, m + e + t + y0, m + e + t + y1, m + e - t + y1, one * g, Mat.SteelDark); } } }
        }

        static void Guard(MeshBuilder b, Vector3 p, Vector3 q)
        {
            Vector3 d = q - p; float len = d.Length(); if (len < 0.3f) return; int n = Math.Max(1, (int)MathF.Round(len / 1.4f)); Vector3 out1 = Vector3.Normalize(P(d.Z, 0, -d.X));
            for (int i = 0; i <= n; i++) b.Beam(p + d * (i / (float)n), p + d * (i / (float)n) + P(0, 1.08f, 0), 0.05f, 0.05f, Mat.SteelWhite);
            b.Beam(p + P(0, 1.10f, 0), q + P(0, 1.10f, 0), 0.055f, 0.045f, Mat.Stainless);
            b.Beam(p + P(0, 0.05f, 0), q + P(0, 0.05f, 0), 0.05f, 0.08f, Mat.SteelWhite);
            if (b.Classic) { Rods(b, p, q, d, len, out1); return; }
            for (int i = 0; i < n; i++) { Vector3 a = p + d * ((i + 0.05f) / n), c = p + d * ((i + 0.95f) / n); b.Quad(a + P(0, 0.12f, 0), c + P(0, 0.12f, 0), c + P(0, 1.02f, 0), a + P(0, 1.02f, 0), out1, Mat.Glass); }
        }

        // ---------------------------------------------------------------- roofs and what stands under them

        static void HighCanopies(MeshBuilder b, StationSpec s)
        {
            var v = new Viaduct(s); float z0 = s.Roof0, z1 = s.Roof1; float[] at = v.Columns(z0, z1, s.Bay);
            if (s.Dress.Roof) { GreatRoof(b, s, z0, z1, at); return; }
            foreach (Layout.Platform p in s.Plan.Platforms) if (p.Island) IslandRoofs(b, s, p, z0, z1, at);
            foreach (Face f in Faces(s)) if (!f.Of.Island) { b.X = f.X; CanopyRun(b, s, z0, z1, at, 0f, s.Gaps(f.Of)); }
            // the wires hang from beams on some of the columns, as far apart as the recipe wants
            if (at.Length == 0) return; var on = new List<float> { at[0] }; for (int i = 1; i < at.Length; i++) if (i == at.Length - 1 || at[i + 1] - on[on.Count - 1] > s.Look.Wires + 1f) on.Add(at[i]);
            if (s.From != null && on.Count > 1) on.RemoveAt(0);      // the section before has one there
            b.X = Matrix4x4.Identity; Portals(b, s, 1, z0, z1, on.ToArray(), open: NoRoof(s, z0, z1, at));
        }

        static void HighFurniture(MeshBuilder b, StationSpec s)
        {
            var v = new Viaduct(s); Recipe look = s.Look; float[] at = v.Columns(s.Roof0, s.Roof1, s.Bay); Vector2[] wing = CanopySection(s, b.Lod);
            foreach (Face f in Faces(s))
            {
                b.X = f.X; float inner = s.Edge + f.Half; bool island = f.Of.Island;
                var spot = new Spot { S = s, H = s.PlatformTop, Back = island ? inner - 0.02f : s.Outer - 0.30f, Number = (f.Of.Island ? s.Plan.Number(f.Track) : s.Plan.Number(f.Of)) };
                if (island) spot.Soffit = x => GullY(s, f.Half, inner - x); else spot.Soffit = x => SideCeiling(s, wing, x);
                if (island)
                {
                    int k = 0; if (look.Island.Length == 0) continue;
                    for (int i = 0; i + 1 < at.Length; i++)
                    {
                        float z = (at[i] + at[i + 1]) / 2f; if (at[i + 1] - at[i] < 3.6f || !v.Free(z - 1.2f, z + 1.2f)) continue;
                        string n = look.Island[k++ % look.Island.Length]; if (n != "none") PutThing(b, s, f, spot, inner, n, z);
                    }
                    continue;
                }
                foreach (int g in new[] { -1, 1 })
                    for (float set = -21f, half = g > 0 ? s.Roof1 : -s.Roof0; set < half; set += look.Every)
                        foreach (Recipe.Item item in look.Side)
                            foreach (float a in item.At)
                            {
                                float z = g * (set + a); if (item.Name == "none" || g * z < 1.5f || g * z + 1.75f > half) continue;
                                if (item.Name == "name") foreach (float c in at) if (MathF.Abs(z - c) < 1.45f) { z = c + (z < c ? -1.45f : 1.45f); break; }
                                if (v.Free(z - 1.3f, z + 1.3f)) PutThing(b, s, f, spot, inner, item.Name, z);
                            }
            }
        }

        // ---------------------------------------------------------------- columns

        static void Columns(MeshBuilder b, StationSpec s)
        {
            if (s.Dress.Classic != null && (s.Over != null || HasMasonry(s))) { Arcade(b, s); return; }
            if (s.Dress.Posts == null || ShowApart) EachPost(b, s, (one, island, x, z, foot, top, spread) => DrawPost(b, one, island, x, z, foot, top, spread, s.Dress.Classic != null));
            Arcade(b, s);
            // where the ground comes near, a wall instead of the gap between two columns
            float[] rows = Viaduct.Rows(s); float u = Viaduct.Under; const float low = 2.4f; float Foot(int i) => s.Ground != null && i < s.Ground.Length ? s.Ground[i] : s.Floor;
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                if (p.Island) continue; foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X;
                for (int i = 0; i + 1 < rows.Length; i++)
                {
                    float z = rows[i], z1 = rows[i + 1], foot = Foot(i), foot1 = Foot(i + 1), top = u + s.Line.Rise(z), top1 = u + s.Line.Rise(z1); if (float.IsNaN(foot) || float.IsNaN(foot1) || top - foot < 0.3f || top - foot > low || top1 - foot1 > low) continue;
                    b.Level = true; b.Quad(P(s.Outer - 0.02f, foot - 1f, z), P(s.Outer - 0.02f, foot1 - 1f, z1), P(s.Outer - 0.02f, top1 + 0.05f, z1), P(s.Outer - 0.02f, top + 0.05f, z), Vector3.UnitX, Mat.Concrete); b.Level = false;
                }
            }
        }

        // ---------------------------------------------------------------- stairs from the hall up to the platforms

        static void Climbs(MeshBuilder b, StationSpec s)
        {
            if (s.Bare) return;
            var v = new Viaduct(s);
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float x1 = p.Island ? StairHalf : s.Outer - 0.40f, x0 = p.Island ? -StairHalf : x1 - 2f * StairHalf;
                foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X;
                if (p.Island) b.X = Centre(p);
                if (s.Inside) { float cx = p.Island ? 0f : s.Outer - Well.FromEdge, high = new Ceiling(s, Viaduct.HallX(s.Plan)).At(Well.Middle(p)); Hole? space = VoidOf(s); bool Bare(Well w) => space is Hole o && w.Z(0f) > o.Z0 && w.Z(0f) < o.Z1; Fold(b, s, v.Inner, cx, high, Bare(v.Inner)); foreach (Well w in v.More) FoldAt(b, s, w, cx, high, Bare(w)); if (v.Rising != null) Rise(b, s, v.Rising, cx); continue; }
                foreach (Viaduct.Climb c in v.Stairs) { b.Level = true; Climb(b, s, x0, x1, c, Mover(b, s, c.Dir, c.Dir > 0, c.High - c.Low, c.Dir * c.Top)); b.Level = false; ExitDown(b, P((x0 + x1) / 2f, s.PlatformTop + 2.42f, c.Z(c.Length + 0.35f)), 2.5f, 0.5f); }
            }
        }

        static void Climb(MeshBuilder b, StationSpec s, float x0, float x1, Viaduct.Climb c, Moving moving)
        {
            float cx = (x0 + x1) / 2f, end = c.Length; int dir = c.Dir; float Under(float t) => Viaduct.Under + s.Line.Rise(c.Z(t)); float Z(float t) => c.Z(t);
            var line = c.Line; float w0 = moving.Side < 0 ? x0 + EscalatorWidth : x0, w1 = moving.Side > 0 ? x1 - EscalatorWidth : x1;
            if (b.Lod == 2) for (int i = 1; i < line.Count; i++) b.Quad(P(x0, line[i - 1].Y, Z(line[i - 1].X)), P(x1, line[i - 1].Y, Z(line[i - 1].X)), P(x1, line[i].Y, Z(line[i].X)), P(x0, line[i].Y, Z(line[i].X)), Vector3.UnitY, Mat.StairTread);
            else foreach (var (a, e, y, land) in Viaduct.Treads(c))
            {
                b.Box(w0 + 0.06f, w1 - 0.06f, y - c.R - 0.02f, y, Z(a), Z(e), Mat.StairTread, 0f);
                b.Box(w0 + 0.08f, w1 - 0.08f, y - 0.035f, y + 0.004f, Z(a - 0.004f), Z(a + 0.045f), land || a == 0f ? Mat.WhiteLine : Mat.NosingDark, 0f);
                if (land) { b.UVOrigin = Q(x0, Z(e)); b.Quad(P(w0 + 0.1f, y + 0.004f, Z(e - 0.45f)), P(w1 - 0.1f, y + 0.004f, Z(e - 0.45f)), P(w1 - 0.1f, y + 0.004f, Z(e - 0.15f)), P(w0 + 0.1f, y + 0.004f, Z(e - 0.15f)), Vector3.UnitY, Mat.Tactile); b.UVOrigin = Vector2.Zero; }
            }
            // strings
            foreach (float x in new[] { x0, x1 })
            {
                var poly = new List<Vector2>(); foreach (Vector2 q in line) poly.Add(Q(Z(q.X), MathF.Min(q.Y + 0.16f, c.High - 0.01f))); poly.Add(Q(Z(end), c.High - 0.45f));
                for (int i = line.Count - 2; i >= 1; i--) poly.Add(Q(Z(line[i].X), line[i].Y - 0.42f)); poly.Add(Q(Z(0.72f), c.Low - 0.05f)); poly.Add(Q(Z(0f), c.Low - 0.05f));
                b.Extrude(poly, x - 0.04f, x + 0.04f, true, Mat.SteelWhite);
            }
            // handrails at both sides and in the middle
            foreach (float hr in new[] { 0.65f, 0.85f })
                foreach (float hx in new[] { x0 + 0.13f, cx, x1 - 0.13f })
                {
                    if (moving.Side != 0 && hx == cx || moving.Side < 0 && hx < cx || moving.Side > 0 && hx > cx) continue;
                    var path = new List<Vector3> { P(hx, c.Low + hr, Z(-0.25f)) }; foreach (Vector2 q in line) path.Add(P(hx, q.Y + hr + 0.04f, Z(q.X))); path.Add(P(hx, c.High + hr, Z(end + 0.3f))); b.Tube(path, 0.019f, Mat.Stainless, 8);
                    if (hx != cx) for (float t = 0.6f; t < end; t += 1.5f) b.Beam(P(hx, c.Y(t) + hr + 0.02f, Z(t)), P(hx < cx ? x0 : x1, c.Y(t) + hr - 0.03f, Z(t)), 0.012f, 0.012f, Mat.Stainless, caps: false, chamfer: 0f);
                }
            if (moving.Side != 0) Escalator(b, moving.Side < 0 ? x0 : x1, moving.Side, line, Z, moving.Up);
            else for (float t = 0.3f; t < end + 0.3f; t += 1.5f) b.Cylinder(P(cx, c.Y(t) - 0.05f, Z(t)), P(cx, c.Y(t) + 0.88f, Z(t)), 0.019f, Mat.Stainless, -1, 8);
            for (int i = 1; i < line.Count; i++)
                b.Quad(P(x0, line[i - 1].Y - 0.36f, Z(line[i - 1].X)), P(x1, line[i - 1].Y - 0.36f, Z(line[i - 1].X)), P(x1, line[i].Y - 0.36f, Z(line[i].X)), P(x0, line[i].Y - 0.36f, Z(line[i].X)), -Vector3.UnitY, Mat.Panel);
            // a store under the lower end, where nobody could stand
            for (float a = 0.7f; c.Y(a) - 0.4f < c.Low + 2.0f && a < end; a += 1.2f)
                foreach (float x in new[] { x0 + 0.02f, x1 - 0.02f })
                    b.Quad(P(x, c.Low - 0.3f, Z(a)), P(x, c.Low - 0.3f, Z(a + 1.185f)), P(x, c.Y(a + 1.185f) - 0.2f, Z(a + 1.185f)), P(x, c.Y(a) - 0.2f, Z(a)), x < cx ? -Vector3.UnitX : Vector3.UnitX, Mat.Panel);
            float store = 0.7f; while (c.Y(store) - 0.4f < c.Low + 2.0f && store < end) store += 1.2f;
            b.Quad(P(x0, c.Low - 0.3f, Z(store)), P(x1, c.Low - 0.3f, Z(store)), P(x1, c.Y(store) - 0.3f, Z(store)), P(x0, c.Y(store) - 0.3f, Z(store)), P(0, 0, dir), Mat.Panel);
            // glass at both sides up to a roof along the flight, until that meets the platform
            float slope = (c.High - c.Low) / end, meet = 0f; float Roof(float t) => c.Low + 2.95f + slope * t; while (meet < end && Roof(meet) < Under(meet) - 0.05f) meet += 0.05f;
            float Top(float t) => t < meet ? Roof(t) : Under(t) + 0.02f;
            if (meet > 0.5f)
            {
                var roof = new[] { Q(Z(-0.25f), Roof(-0.25f)), Q(Z(meet), Roof(meet)), Q(Z(meet), Roof(meet) + 0.2f), Q(Z(-0.25f), Roof(-0.25f) + 0.2f) };
                b.UVOrigin = Q(x0, Z(0f)); b.Extrude(roof, x0 - 0.12f, x1 + 0.05f, true, i => i == 0 ? Mat.Wood : i == 2 ? Mat.RoofMetal : Mat.SteelWhite, Mat.SteelWhite); b.UVOrigin = Vector2.Zero;
                b.Quad(P(cx - 0.05f, Roof(0.4f) - 0.012f, Z(0.4f)), P(cx + 0.05f, Roof(0.4f) - 0.012f, Z(0.4f)), P(cx + 0.05f, Roof(meet - 0.2f) - 0.012f, Z(meet - 0.2f)), P(cx - 0.05f, Roof(meet - 0.2f) - 0.012f, Z(meet - 0.2f)), -Vector3.UnitY, Mat.LedWhite);
            }
            float shut = end; while (shut > 0f && Under(shut) - c.Y(shut) < 0.3f) shut -= 0.05f;
            b.LampRow(P(cx, Top(0.4f) - 0.15f, Z(0.4f)), P(cx, Top(shut) - 0.15f, Z(c.Opening)), 4.5f, 0.6f);
            int k = Math.Max(1, (int)MathF.Round(shut / 1.25f)); float dt = shut / k;
            foreach (float x in new[] { x0, x1 })
            {
                Vector3 nn = x < cx ? -Vector3.UnitX : Vector3.UnitX;
                for (int i = 0; i <= k; i++) { float t = i * dt; b.Beam(P(x, c.Y(t) + 0.10f, Z(t)), P(x, Top(t) + 0.02f, Z(t)), 0.055f, 0.10f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0.006f); }
                for (int i = 0; i < k; i++) { float a = i * dt + 0.03f, e = (i + 1) * dt - 0.03f; b.Quad(P(x, c.Y(a) + 0.18f, Z(a)), P(x, c.Y(e) + 0.18f, Z(e)), P(x, Top(e), Z(e)), P(x, Top(a), Z(a)), nn, Mat.Glass); }
            }
        }

        // ---------------------------------------------------------------- the hall on the ground

        /// <summary>The lowest the track is over a longer hall, from its height in the middle.</summary>
        static float Lowest(Alignment line, float extra, float half)
        {
            float low = float.MaxValue; if (extra > 0f) for (float z = -half; z <= half; z += 1f) low = MathF.Min(low, line.Rise(z)); return low;
        }

        /// <summary>The lowest part of the viaduct over the hall, from the track in the middle.</summary>
        public static float Deck(Alignment line, float extra)
        {
            float Z = Viaduct.End(extra); return Viaduct.DeckUnder - 0.04f + MathF.Min(Lowest(line, extra, Z), MathF.Min(line.Rise(-Z), line.Rise(Z)));
        }

        /// <summary>From the floor to a ceiling right under the viaduct: enough for a shop and the signs over the gates.</summary>
        public const float GoodRoom = 3.08f;

        /// <summary>Between the floor of the hall and the lowest part of the viaduct over it.</summary>
        public static float Headroom(StationSpec s) { float top = HallTop(s, out float deck, out _); return deck - s.Floor; }

        /// <summary>The height of the hall's ceiling: right under the viaduct when that is low, else it has a roof of its own.</summary>
        internal static float HallTop(StationSpec s, out float deck, out bool tight)
        {
            deck = Deck(s.Line, s.Extra); float y1 = s.Floor + 4.6f; tight = deck - y1 < LeastStorey + 0.3f; return tight ? deck : y1;
        }

        /// <summary>
        /// The hall's ceiling across the station, in strips. One where there are floors above. Else it is right under the viaducts, and
        /// beside and between them, where only platforms are above or nothing, it goes on up to those.
        /// </summary>
        sealed class Ceiling
        {
            public readonly List<(float X0, float X1, float Y, bool High)> Strips = new List<(float, float, float, bool)>();
            public readonly float Low, High; public const float Up = 1.17f, Narrow = 1.6f;
            public Ceiling(StationSpec s, float end)
            {
                Low = HallTop(s, out _, out bool tight); High = Low + Up; Layout plan = s.Plan; float Z = Viaduct.End(s.Extra); if (!tight) { Strips.Add((-end, end, Low, false)); return; }
                float x = -end; void Part(float to, bool high) { to = MathF.Min(to, end); if (to - x < 0.01f) return; if (high && to - x < Narrow) high = false; int n = Strips.Count; if (n > 0 && Strips[n - 1].High == high) Strips[n - 1] = (Strips[n - 1].X0, to, Strips[n - 1].Y, high); else Strips.Add((x, to, high ? High : Low, high)); x = to; }
                foreach (float t in plan.Tracks)
                {
                    float a = float.MaxValue, c = float.MinValue; for (float z = -Z; z <= Z; z += 1f) { float at = plan.At(t, z); a = MathF.Min(a, at); c = MathF.Max(c, at); }
                    Part(a - Viaduct.DeckEdge - 0.06f, true); Part(c + Viaduct.DeckEdge + 0.06f, false);
                }
                Part(end, true);
            }
            /// <summary>The lowest it is from a to c.</summary>
            public float Over(float a, float c) { float y = High; foreach (var q in Strips) if (q.X1 > a && q.X0 < c) y = MathF.Min(y, q.Y); return y; }
            public float At(float x) => Over(x - 0.01f, x + 0.01f);
        }

        /// <summary>Glass from the top of a wall up to a higher part of the ceiling.</summary>
        static void Clerestory(MeshBuilder b, float z, float x0, float x1, float y0, float y1, int outward)
        {
            int n = Math.Max(1, (int)MathF.Round((x1 - x0) / 1.5f)); float d = (x1 - x0) / n; Vector3 o = P(0, 0, outward);
            for (int i = 0; i <= n; i++) b.Beam(P(x0 + i * d, y0, z), P(x0 + i * d, y1 + 0.05f, z), 0.055f, 0.17f, Mat.SteelWhite, up: o);
            b.Beam(P(x0, y1, z), P(x1, y1, z), 0.12f, 0.10f, Mat.SteelWhite, caps: false); b.Quad(P(x0, y0 + 0.05f, z), P(x1, y0 + 0.05f, z), P(x1, y1 - 0.05f, z), P(x0, y1 - 0.05f, z), o, Mat.Glass);
        }

        /// <summary>The middle of a shop of 5.2 m in the hall with the stairs in it: clear of shafts, columns and the way from the gates. Not a number: there is no room.</summary>
        static float Shop(StationSpec s)
        {
            Layout plan = s.Plan; List<Hole> shafts = Shafts(s); float edge = Viaduct.HallX(plan) - 3.2f;
            for (float d = 0f; d < edge; d += 0.2f) foreach (float x in new[] { d, -d })
            {
                bool free = true; foreach (Hole h in shafts) free &= h.X0 > x + 3f || h.X1 < x - 3f;
                foreach (int g in new[] { -1, 1 }) if (g == s.Front || s.Back || s.Toward != 0) free &= MathF.Abs(g * Viaduct.Aisle(plan, g) - x) > 3.1f; if (free) return x;
            }
            return float.NaN;
        }

        static void GroundHall(MeshBuilder b, StationSpec s)
        {
            if (s.Bare) return;
            var v = new Viaduct(s); Layout plan = s.Plan; float shift = plan.Shift, X = Viaduct.HallX(plan), Z = Viaduct.End(s.Extra), f = s.Floor; b.X = Matrix4x4.Identity;
            foreach (Layout.Platform p in plan.Platforms) { b.Level = true; LiftTower(b, p.StairX, v.Lift, f, s.PlatformTop + s.Line.Rise(v.Lift)); b.Level = false; }
            float y1 = HallTop(s, out float deck, out bool tight); List<Hole> shafts = Shafts(s); Hole? space = VoidOf(s); if (space is Hole v0) { shafts.RemoveAll(h => Within(h, v0)); shafts.Add(v0); }      // one large opening instead of those of the stairs in it
            bool InSpace(float z) => space is Hole o && z > o.Z0 && z < o.Z1;
            b.Level = true;
            if (s.Over != null) { OverStreet(b, s); b.Level = true; }
            else b.Box(-X - 0.05f, X + 0.05f, f - 1.6f, f + 0.018f, -Z - 0.05f, Z + 0.05f, Mat.Concrete, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
            b.Quad(P(-X, f + 0.02f, -Z), P(X, f + 0.02f, -Z), P(X, f + 0.02f, Z), P(-X, f + 0.02f, Z), Vector3.UnitY, Mat.FloorTile);
            const float ex = 0.9f, th = HallRoof; float ez = s.Tower > 0 ? -0.24f : 0.5f;     // in a building it ends at that one's walls
            var top = new Ceiling(s, X + ex); float roof = tight ? y1 + 0.02f : y1 + OverHall;
            foreach (var (a, c, y, high) in top.Strips)
            {
                b.UVOrigin = Q(-X, -Z); Sheet(b, a, c, -Z - ez, Z + ez, y, -Vector3.UnitY, Mat.Wood, shafts); b.UVOrigin = Vector2.Zero;
                if (s.Tower == 0) foreach (int g in new[] { -1, 1 }) b.Box(a, c, y - 0.04f, y + th, g * (Z + ez), g * (Z + ez + 0.06f), Mat.SteelWhite, 0.012f);
                b.SwapUV = true; Sheet(b, a, c, -Z - ez, Z + ez, high ? y + th - 0.06f : roof, Vector3.UnitY, Mat.RoofMetal, shafts); b.SwapUV = false;
                if (!high) continue;
                // where it steps up beside a viaduct; and the walls at the ends of the hall go up with it
                if (a > -X) Step(a - 0.02f, a + 0.04f, y); if (c < X) Step(c - 0.04f, c + 0.02f, y);
                if (s.Tower == 0) foreach (int g in new[] { -1, 1 }) Clerestory(b, g * Z, MathF.Max(a, -X), MathF.Min(c, X), y1, y, g);
            }
            void Step(float p, float q, float y)        // not through the stairs
            {
                float z = -Z - ez; foreach (Hole h in shafts.Where(h => h.X0 < q && h.X1 > p).OrderBy(h => h.Z0)) { b.Box(p, q, y1 - 0.04f, y + 0.05f, z, h.Z0, Mat.Panel); z = h.Z1; }
                b.Box(p, q, y1 - 0.04f, y + 0.05f, z, Z + ez, Mat.Panel);
            }
            foreach (int g in new[] { -1, 1 }) { float y = top.At(g * X); b.Box(g * (X + ex), g * (X + ex + 0.06f), y - 0.04f, y + th, -Z - ez - 0.06f, Z + ez + 0.06f, Mat.SteelWhite, 0.012f); }
            foreach (Hole h in shafts) { float y = top.Over(h.X0, h.X1); Ring(b, h, y - 0.05f, y + th); }
            if (!tight && s.Tower == 0) { Upstairs(b, s, roof, deck); b.Level = true; }
            else if (!tight) foreach (Hole h in shafts) Shaft(b, h, roof, deck + 0.6f);      // nobody sees the rooms beside the stairs
            // columns under the viaducts: the game's own are taken away in here
            var columns = new List<float>(s.Inside ? new[] { Well.Column0, Well.Column1 } : new[] { -6f, 6f }); for (float z = 12.5f; z < Z - 1f; z += 7.3f) { columns.Add(-z); columns.Add(z); }
            foreach (float t in plan.Tracks) foreach (float z in columns)
            {
                float deckAt = Viaduct.DeckUnder + s.Line.Rise(z) + 0.05f; if (b.Classic) { StonePillar(b, t, z, f, deckAt); continue; } b.Cylinder(P(t, f, z), P(t, deckAt, z), 0.27f, Mat.Concrete, 0.27f, 24); b.Cylinder(P(t, f, z), P(t, f + 0.28f, z), 0.33f, Mat.SteelDark, 0.33f, 24);
            }
            // light lines and lamps
            int across = Math.Max(3, (int)MathF.Round(2f * X / 4.2f)); float apart = 2f * X / across;
            for (int i = 0; i < across; i++) { float x = -X + (i + 0.5f) * apart, y = top.Over(x - 0.1f, x + 0.1f); if (!b.Classic) LightLine(b, x, 0.06f, y - 0.012f, -Z + 0.8f, Z - 0.8f, shafts); foreach (int g in new[] { -1, 1 }) for (float z = 4.4f; z < Z - 1f; z += 7.7f) if (!InSpace(g * z) || x < space.Value.X0 || x > space.Value.X1) { if (b.Classic && b.Lod < 2 && !shafts.Any(h => x > h.X0 - 0.5f && x < h.X1 + 0.5f && g * z > h.Z0 - 0.5f && g * z < h.Z1 + 0.5f)) { b.Box(x - 0.42f, x + 0.42f, y - 0.09f, y + 0.005f, g * z - 0.42f, g * z + 0.42f, Mat.Stainless, 0f); b.Box(x - 0.34f, x + 0.34f, y - 0.15f, y - 0.09f, g * z - 0.34f, g * z + 0.34f, Mat.LedSoft); } b.Lamp(P(x, y - 0.3f, g * z), 1f, true); } }
            // walls: open to the stairs, and to the square where there is a way out
            float wall = f + 0.02f; EndDoor door = s.Toward == 0 ? null : new EndDoor(s); bool Out(int side) => s.Exit(side); /* the ends with stairs or doors in them */ bool Glazed(int g) => !s.Inside || door != null && door.Side == g || s.Cross?.Door is Cross.Way way && way.End == g; float gz = v.Gate, wayHalf = s.Inside ? Well.GateHalf : 2.6f;
            if (b.Classic) StoneWalls(b, s, X, Z, y1, g => top.At(g * X), gz, Glazed);
            foreach (int g in new[] { -1, 1 })
            {
                if (b.Classic && !Glazed(g)) continue;
                if (s.Cross != null && s.Cross.Waits && g == s.Cross.Towards)
                {
                    // open to the place under the lower platforms, as wide as that is
                    foreach (int k in new[] { -1, 1 }) { float p = k * X, q = k > 0 ? s.Cross.Right1 : s.Cross.Left0; if (MathF.Abs(p - q) > 0.6f) CurtainWall(b, true, g * Z, MathF.Min(p, q), MathF.Max(p, q), wall, y1, g, x => false, true); else b.Box(MathF.Min(p, q) - 0.05f, MathF.Max(p, q) + 0.05f, wall, y1, g * Z - 0.08f, g * Z + 0.08f, Mat.SteelDark, 0.01f); }
                }
                else if (s.Tower == 0) CurtainWall(b, true, g * Z, -X, X, wall, y1, g, x => { if (door != null && door.Side == g && MathF.Abs(x - door.X) < EndDoor.Half) return true; if (s.Cross?.Door is Cross.Way w && w.End == g && MathF.Abs(x - w.X) < 1.35f) return true; if (!s.Inside) foreach (Layout.Platform p in plan.Platforms) if (MathF.Abs(x - p.StairX) < StairHalf + 0.4f) return true; return false; }, true);
                if (!b.Classic) CurtainWall(b, false, g * X, -Z, Z, wall, top.At(g * X), g, z => Out(g) && MathF.Abs(z - gz) < wayHalf, true);
            }
            foreach (int g in new[] { -1, 1 })
            {
                if (!Out(g) || s.Flank?.Side == g) continue; float gx = g * (Viaduct.GateX + shift), zone = s.Inside ? Well.GateHalf : Viaduct.ZoneZ; int posts = s.Inside ? 4 : 6;
                // gates and the glass screen round the part before them
                for (int i = 0; i < posts; i++)     // people walk through the middle lane
                {
                    float z = gz + (i - (posts - 1) / 2f) * 0.95f; b.Box(gx - 0.85f, gx + 0.85f, wall, wall + 0.98f, z - 0.11f, z + 0.11f, Mat.Stainless, 0.03f); b.Box(gx - 0.80f, gx + 0.80f, wall + 0.98f, wall + 1.02f, z - 0.10f, z + 0.10f, Mat.SteelDark, 0.01f);
                    foreach (int e in new[] { -1, 1 }) b.Quad(P(gx + e * 0.855f, wall + 0.55f, z - 0.05f), P(gx + e * 0.855f, wall + 0.55f, z + 0.05f), P(gx + e * 0.855f, wall + 0.65f, z + 0.05f), P(gx + e * 0.855f, wall + 0.65f, z - 0.05f), P(e, 0, 0), Mat.WhiteLine);
                }
                foreach (int j in new[] { -1, 1 }) { Guard(b, P(gx, wall, gz + j * (s.Inside ? 1.6f : 2.55f)), P(gx, wall, gz + j * zone)); Guard(b, P(gx, wall, gz + j * zone), P(g * (X - 0.1f), wall, gz + j * zone)); }
                float over = top.At(gx), front = top.At(g * X); if (over - f > 2.95f)
                {
                    b.Box(gx - 0.06f, gx + 0.06f, wall + 2.35f, wall + 2.85f, gz - (s.Inside ? 1.9f : 2.2f), gz + (s.Inside ? 1.9f : 2.2f), Mat.SteelDark, 0.01f); if (InSpace(gz)) foreach (float z in new[] { gz - 1.86f, gz + 1.86f }) b.Box(gx - 0.05f, gx + 0.05f, wall, wall + 2.86f, z - 0.05f, z + 0.05f, Mat.SteelDark, 0.008f);       // no ceiling there to hang it from
                    else foreach (float z in new[] { gz - 1.7f, gz + 1.7f }) b.Cylinder(P(gx, wall + 2.85f, z), P(gx, over, z), 0.016f, Mat.SteelDark, -1, 6);
                    foreach (int e in new[] { -1, 1 }) b.SignFace(P(gx + e * 0.065f, wall + 2.6f, gz), P(e, 0, 0), 1.9f, 0.475f, SignGates);
                }
                for (int i = 0; i < 3; i++)
                {
                    float x = g * (Viaduct.GateX + shift + 1.9f + i), z = gz + zone - 0.45f;
                    b.Box(x - 0.44f, x + 0.44f, wall, wall + 1.75f, z - 0.30f, z + 0.30f, Mat.SteelWhite, 0.02f); b.SignFace(P(x, wall + 1.20f, z - 0.304f), P(0, 0, -1), 0.74f, 0.74f, TicketMachine);
                }
                if (s.Tower > 0) continue;       // the building has a roof there, and the name
                // a flat roof over the way in, with the name on it
                float cy = MathF.Min(f + 3.05f, front - 0.02f), reach = 1.9f, rz = s.Inside ? 2.4f : 4.2f; b.Box(g * X, g * (X + reach), cy, cy + 0.20f, gz - rz, gz + rz, Mat.SteelWhite, 0.02f); b.Quad(P(g * X, cy - 0.004f, gz - rz + 0.1f), P(g * (X + reach - 0.1f), cy - 0.004f, gz - rz + 0.1f), P(g * (X + reach - 0.1f), cy - 0.004f, gz + rz - 0.1f), P(g * X, cy - 0.004f, gz + rz - 0.1f), -Vector3.UnitY, Mat.Wood);
                b.LampRow(P(g * (X + 1f), cy - 0.1f, gz - (s.Inside ? 2f : 3f)), P(g * (X + 1f), cy - 0.1f, gz + (s.Inside ? 2f : 3f)), s.Inside ? 2f : 3f, 0.8f);
                if (s.Over == null) foreach (float z in new[] { gz - rz + 0.2f, gz + rz - 0.2f }) b.Beam(P(g * (X + reach - 0.25f), f - 0.3f, z), P(g * (X + reach - 0.25f), cy, z), 0.12f, 0.12f, Mat.SteelWhite);
                if (!tight) { b.Box(g * (X + ex + 0.05f), g * (X + ex + 0.15f), y1 - 0.62f, y1 + 0.2f, -3.2f, 3.2f, Mat.SteelDark, 0.02f); b.NameFace(P(g * (X + ex + 0.158f), y1 - 0.21f, 0f), P(g, 0, 0), 6.2f, 0.775f, false); }
            }
            if (s.Flank != null) FlankHall(b, s, top.At(s.Front * X)); b.Level = true;
            if (door != null) EndGates(b, s, door, top, y1, tight, ez);
            // which tracks a stair leads to; in the open space the sign hangs from a bar between the posts of the stair (towards: +1 = these are at higher z), or stands on posts of its own (0)
            void Track(Layout.Platform p, float x, float z, float over, int towards)
            {
                float w = p.Island ? 2.75f : 2.2f, y = wall + 2.62f, rod = over - wall - 2.62f - 0.27f; bool open = InSpace(z); if (open) { rod = 0.2f; float bar = y + w / (p.Island ? 5f : 4f) / 2f + 0.2f, half = Well.Half + 0.02f; b.Box(x - half - 0.05f, x + half + 0.05f, bar, bar + 0.09f, z - 0.045f, z + 0.045f, Mat.SteelWhite, 0.008f); foreach (int g in new[] { -1, 1 }) if (towards == 0) b.Box(x + g * half - 0.045f, x + g * half + 0.045f, f, bar + 0.09f, z - 0.045f, z + 0.045f, Mat.SteelWhite, 0.008f); else b.Box(x + g * half - 0.045f, x + g * half + 0.045f, bar, bar + 0.09f, MathF.Min(z, z + towards * 0.34f), MathF.Max(z, z + towards * 0.34f), Mat.SteelWhite); }
                TrackSign(b, P(x, y, z), w, plan.Number(p), p.Island ? plan.Number(p.Left) : 0, rod, WayUp);
            }
            foreach (Layout.Platform p in plan.Platforms) foreach (int g in new[] { -1, 1 })
            {
                float at = s.Inside ? Well.Middle(p) : p.StairX, over = top.At(at); if ((s.Inside && g > 0) || over - f <= 2.95f) continue;
                Track(p, at, s.Inside ? v.Inner.Far - 0.35f : g * (Z - 0.5f), over, 1);
            }
            foreach (Well w in v.More) foreach (Layout.Platform p in plan.Platforms) { float at = Well.Middle(p), over = top.At(at); if (over - f > 2.95f) Track(p, at, w.Z(w.Far - 0.35f), over, w.Side); }
            if (v.Rising != null) foreach (Layout.Platform p in plan.Platforms) { float at = Well.Middle(p); if (top.At(at) - f > 2.95f) Track(p, at, v.Rising.Foot - 0.2f, top.At(at), 0); }
            float shop = s.Inside ? Shop(s) : 0f; if (!float.IsNaN(shop)) Kiosk(b, shop - 2.6f, shop + 2.6f, wall, s.Inside ? -3.6f : -5.5f, top.Over(shop - 2.6f, shop + 2.6f) - wall);
            bool seats = true; foreach (Hole h in shafts) seats &= h.X0 > 2.5f || h.X1 < -2.5f;
            if (seats) for (int i = 0; i < 2; i++) { b.Box(-2.2f + i * 2.5f, -0.3f + i * 2.5f, wall + 0.38f, wall + 0.46f, 2.6f, 3.2f, Mat.Wood, 0.015f); foreach (float o in new[] { 0.25f, 1.55f }) b.Box(-2.2f + i * 2.5f + o, -2.1f + i * 2.5f + o, wall, wall + 0.38f, 2.7f, 3.1f, Mat.SteelDark, 0.01f); }
            if (s.Extra > 0f) LongGround(b, s, Z, wall, (p, q) => top.Over(p, q) - wall);
            b.Level = false; CrossWay(b, s); WrapHall(b, s); WaitingBefore(b, s); LobbyRoom(b, s);
            if (s.Tower > 0) { TowerOnViaduct(b, s); return; }
            // the name along the platforms' outer faces, to be read from the street
            foreach (Layout.Platform p in plan.Platforms)
            {
                if (p.Island) continue; int g = p.Left >= 0 ? 1 : -1; if (s.Flank?.Side == g) continue; float x = (g > 0 ? p.X1 : p.X0) + (b.Classic ? g * 0.14f : 0f), y = (Viaduct.Under + s.PlatformTop) / 2f + (b.Classic ? -0.16f : 0.02f);
                b.Box(x + g * 0.02f, x + g * 0.12f, y - 0.46f, y + 0.46f, -3.5f, 3.5f, Mat.SteelDark, 0.02f); b.NameFace(P(x + g * 0.128f, y, 0f), P(g, 0, 0), 6.7f, 0.8375f, false);
            }
        }
    }
}
