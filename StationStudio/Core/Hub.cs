using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Where the tracks of an elevated station cross over another station: one building round the crossing, so that both look like one. The
    /// lower trains run through it, the upper ones stand on it under a vault; the hall of the upper station and the gates of the lower one open
    /// into the same high room at street level, which has columns and no walls there. It belongs to the upper station and is for looks only:
    /// people walk as they would without it. Places: metres along the upper track from the middle of its (first) hall.
    /// </summary>
    public sealed class Hub
    {
        /// <summary>From one end of the building to the other.</summary>
        public readonly float From, To;
        /// <summary>The openings for the lower tracks in the long walls, to the right (+x) and to the left.</summary>
        public readonly float Right0, Right1, Left0, Left1;
        /// <summary>The lower rails, counted as StationSpec.Floor is.</summary>
        public readonly float Rail;
        /// <summary>The number in the name of the lower station.</summary>
        public readonly string Other;

        /// <summary>The long walls are so far outside those of the hall; what stays free over the lower rails; height of the open storey over the floor.</summary>
        public const float Beyond = 0.9f, Clear = 8.75f, Open = 4.6f;
        const float Aside = 9.6f, Apart = 26f;

        public Hub(float from, float to, float right0, float right1, float left0, float left1, float rail, string other)
        {
            float R(float v) => float.IsNaN(v) || float.IsInfinity(v) || MathF.Abs(v) > 1000f ? throw new ArgumentException("hub") : MathF.Round(v, 1);
            From = R(from); To = R(to); Right0 = R(right0); Right1 = R(right1); Left0 = R(left0); Left1 = R(left1); Rail = R(rail); Other = other;
            if (!(To - From >= 20f && To - From <= 260f) || !(MathF.Min(Right0, Left0) > From + 0.5f && MathF.Max(Right1, Left1) < To - 0.5f) || !(Right1 > Right0 + 3f && Left1 > Left0 + 3f) || !(Rail < -Crossing.Least)) throw new ArgumentException("hub");
            if (other == null || other.Length != 16 || !ulong.TryParse(other, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _)) throw new ArgumentException("hub");
        }

        public string ToText() { string N(float v) => v.ToString("0.0", CultureInfo.InvariantCulture); return string.Join(" ", N(From), N(To), N(Right0), N(Right1), N(Left0), N(Left1), N(Rail), Other); }
        public static Hub Parse(string text)
        {
            string[] w = text.Split(' '); if (w.Length != 8) throw new System.IO.InvalidDataException("hub"); float F(int i) => float.Parse(w[i], NumberStyles.Float, CultureInfo.InvariantCulture);
            return new Hub(F(0), F(1), F(2), F(3), F(4), F(5), F(6), w[7]);
        }

        public static float Wall(Layout plan) => Viaduct.HallX(plan) + Beyond;

        /// <summary>Half of what a way inside needs: it has no posts.</summary>
        public const float HalfWay = 0.8f;

        /// <summary>Is the upper hall on a side of the lower tracks where there are gates? Else nobody could change.</summary>
        public static bool Faces(StationShape lower, Vector3 hall) => lower.Back || new Survey(lower.Line).Locate(hall, out float x, out _, out _, 100f) && MathF.Sign(x) == lower.Front;

        /// <summary>The building for these two; null when they are too far apart, cross too flatly or one ends there.</summary>
        public static Hub Between(StationShape upper, StationShape lower, Crossing.Footing foot)
        {
            StationShape.Section o = upper.Sections[0]; if (!o.Elevated || o.Spec.Over != null) return null; Alignment line = o.Bent; var its = new Survey(lower.Line); float wall = Wall(o.Plan), end = Viaduct.End(o.Spec.Extra) + 1.2f;
            float z0 = o.Spec.Z0, z1 = o.Spec.Z1, rail = 0f; int found = 0; var range = new (float A, float B)[2];
            var walk = new Walkways(lower); var walks = new List<Vector3>(); foreach (var u in walk.Ways) for (int k = 0; k <= 16; k++) { float t = k / 16f, r = 1f - t; walks.Add(walk.ToMap(u.A * (r * r * r) + u.B * (3f * r * r * t) + u.C * (3f * r * t * t) + u.D * (t * t * t))); }
            foreach (int g in new[] { 1, -1 })
            {
                float a = float.NaN, b = float.NaN;
                for (float z = z0; z <= z1; z += 0.25f)
                {
                    Vector3 p = StationShape.ToMap(line, line.Map(new Vector3(g * wall, 0f, z))); if (!Crossing.On(lower, its, p, 0.7f, out float up) || up < Crossing.Least) continue;
                    if (float.IsNaN(a)) a = z; else if (z - b > 1f) return null; b = z; rail += p.Y - up - o.Line.Origin.Y; found++;
                }
                if (float.IsNaN(a) || b - a < 3f || b - a > 3.2f * wall + 60f) return null;
                // the gates and the eaves beyond the platforms, also under the roof that stands out from the wall
                bool There(float z) { foreach (float by in new[] { 0f, 1.2f, 2.4f }) if (foot.Stands(StationShape.ToMap(line, line.Map(new Vector3(g * (wall + by), o.Spec.Floor, z))), 1.1f)) return true; return false; }
                foreach (int d in new[] { -1, 1 }) for (float z = d < 0 ? a : b, last = z; MathF.Abs(z - last) < 2.5f && z > z0 && z < z1; z += d * 0.25f) if (There(z)) { last = z; if (d < 0) a = z; else b = z; }
                // no column before the gates
                bool Walked(float z) { Vector3 q = StationShape.ToMap(line, line.Map(new Vector3(g * wall, o.Spec.Floor, z))); return walks.Exists(w => MathF.Abs(w.Y - q.Y) < 2.5f && MathF.Pow(w.X - q.X, 2f) + MathF.Pow(w.Z - q.Z, 2f) < 1.7f); }
                for (int i = 0; i < 16 && Walked(a); i++) a -= 0.5f; for (int i = 0; i < 16 && Walked(b); i++) b += 0.5f;
                range[g > 0 ? 0 : 1] = (a, b);
            }
            // a footbridge there would stand in the glass over the openings
            float most = o.Line.Origin.Y + rail / found + Clear - 0.3f; foreach (int g in new[] { 1, -1 }) for (float z = range[g > 0 ? 0 : 1].A; z <= range[g > 0 ? 0 : 1].B; z += 0.5f) if (foot.Highest(StationShape.ToMap(line, line.Map(new Vector3(g * wall, o.Spec.Floor, z))), 0.4f) > most) return null;
            float low = MathF.Min(range[0].A, range[1].A), high = MathF.Max(range[0].B, range[1].B); if (low - end > Apart || -end - high > Apart) return null;
            float from = MathF.Min(low - Aside, -end), to = MathF.Max(high + Aside, end); from = MathF.Max(from, z0 + 1f); to = MathF.Min(to, z1 - 1f); if (from > low - 1.5f || to < high + 1.5f || from > -end || to < end) return null;
            string name = lower.Name; return new Hub(from, to, range[0].A, range[0].B, range[1].A, range[1].B, rail / found, name.Substring(name.Length - 16));
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The vault of a hub across the tracks: a flat arch on the long walls, over the wires and the canopies.</summary>
        readonly struct Vault
        {
            public readonly float W, Y0, R;
            public Vault(StationSpec s) { W = Hub.Wall(s.Plan); Y0 = s.PlatformTop + 5.0f; R = MathF.Min(0.36f * W + 1.7f, 12f); foreach (float t in s.Plan.Tracks) { float u = (MathF.Abs(t) + 2.6f) / W; if (u < 0.95f) R = MathF.Max(R, (9.3f - Y0) / MathF.Sqrt(1f - u * u)); } }
            public Vector2 Out(float t) => Vector2.Normalize(new Vector2(MathF.Cos(t) * R, MathF.Sin(t) * W));
            public Vector2 At(float t, float by = 0f) { Vector2 o = Out(t); return new Vector2(W * MathF.Cos(t) + o.X * by, Y0 + R * MathF.Sin(t) + o.Y * by); }
            public float Y(float x) { float u = x / W; return Y0 + R * MathF.Sqrt(MathF.Max(0f, 1f - u * u)); }
        }

        static void AddHub(MeshBuilder b, StationSpec s)
        {
            Hub h = s.Hub; b.X = Matrix4x4.Identity; Style style = Style.Of(s); Mat trim = style.Bright ? Mat.SteelWhite : Mat.SteelDark, clad = style.Bright ? Mat.CladLight : Mat.CladDark; var v = new Vault(s); float w = v.W, z0 = h.From, z1 = h.To;
            float L(float level, float z) => level - s.Line.Rise(z);      // a level height, at z
            const float sill = -1.45f, deck = 0.55f;                      // of the band before the edge of the viaduct
            float Low(float z) => L(s.Floor + Hub.Open, z);               // of the glass over the open storey
            float Portal(float z) => MathF.Min(sill - 0.25f, MathF.Max(L(h.Rail + Hub.Clear, z), Low(z)));

            // where the columns stand: clear of the way into the hall, and one at each side of the openings
            float first = s.Inside ? 3.0f : 3.3f; const float bay = 6.6f;
            var ways = new Walkways(s, s.Front, s.Back); Vector3[] way = Array.ConvertAll(s.Links[0], p => ways.ToModel(ways.OnLot(p)));
            var own = new List<Vector3>(); foreach (var u in ways.Ways) for (int k = 0; k <= 16; k++) { float t = k / 16f, r = 1f - t; Vector3 p = ways.ToModel(u.A * (r * r * r) + u.B * (3f * r * r * t) + u.C * (3f * r * t * t) + u.D * (t * t * t)); if (p.Y < s.Floor + 3f) own.Add(p); }
            bool Walked(int g, float z) { for (int i = 1; i < way.Length; i++) for (int k = 0; k <= 24; k++) { Vector3 p = Vector3.Lerp(way[i - 1], way[i], k / 24f); if (MathF.Abs(p.X - g * w) < 1.0f && MathF.Abs(p.Z - z) < 1.5f) return true; } return own.Exists(p => MathF.Abs(p.X - g * w) < 1.0f && MathF.Abs(p.Z - z) < 1.3f); }
            // the columns beside the openings step aside for the way
            (float, float) Opening(int g)
            {
                float a = g > 0 ? h.Right0 : h.Left0, c = g > 0 ? h.Right1 : h.Left1, a1 = a, c1 = c; for (int i = 0; i < 12 && Walked(g, a1); i++) a1 -= 0.4f; for (int i = 0; i < 12 && Walked(g, c1); i++) c1 += 0.4f;
                return (a1 > z0 + 1.2f ? a1 : a, c1 < z1 - 1.2f ? c1 : c);
            }
            // the lower tracks may cross askew: what stands out from the wall ends so much sooner
            float Askew(float o) => o * MathF.Abs(h.Right0 - h.Left0 + h.Right1 - h.Left1) / (4f * w) + 0.5f;
            List<float> Places(float a, float c, int g = 0)
            {
                var r = new List<float> { z0, z1 }; if (!float.IsNaN(a)) { r.Add(a); r.Add(c); }
                for (int k = (int)MathF.Ceiling((z0 - first) / bay); first + k * bay < z1; k++) { float z = first + k * bay; if ((float.IsNaN(a) || z < a || z > c) && r.TrueForAll(q => MathF.Abs(q - z) > 2.6f)) { for (int m = 0; m < 5 && g != 0 && Walked(g, z); m++) z += m % 2 == 0 ? (m + 1) * 0.8f : -(m + 1) * 0.8f; if (g == 0 || !Walked(g, z) && z < z1 - 1f && (float.IsNaN(a) || z < a - 0.8f || z > c + 0.8f)) r.Add(z); } }
                r.Sort(); return r;
            }

            foreach (int g in new[] { 1, -1 })
            {
                var (a, c) = Opening(g); float x = g * w; var at = Places(a, c, g); var side = new Side(false, x, g);
                foreach (float z in at)
                {
                    bool gate = z == a || z == c; float half = gate ? 0.416f : 0.296f, foot = L(s.Floor, z); b.Hold(P(x, 0f, z)); b.Box(x - half, x + half, foot - 1.8f, v.Y0 + 0.1f, z - half, z + half, trim, 0.04f); b.Box(x - half - 0.12f, x + half + 0.12f, foot - 1.8f, foot + 0.22f, z - half - 0.12f, z + half + 0.12f, Mat.Concrete, 0.02f); b.Release();
                }
                for (int i = 0; i + 1 < at.Count; i++)
                {
                    float p = at[i], q = at[i + 1]; bool over = p == a; if (over) Glazed(b, side, p, q, Portal, _ => sill, 0f, trim); else Glazed(b, side, p, q, Low, _ => sill, 0f, trim); Glazed(b, side, p, q, _ => deck, _ => v.Y0 - 0.1f, 0f, trim);
                }
                // the band round the edge of the tracks, with a line of light, and the edge of the vault
                side.Box(b, z0 - 0.3f, z1 + 0.3f, sill, deck, -0.12f, 0.42f, clad); side.Box(b, z0 - 0.36f, z1 + 0.36f, sill - 0.10f, sill, -0.12f, 0.50f, trim, 0.02f); side.Box(b, z0 - 0.36f, z1 + 0.36f, deck, deck + 0.10f, -0.12f, 0.50f, trim, 0.02f);
                side.Box(b, z0 - 0.45f, z1 + 0.45f, v.Y0 - 0.16f, v.Y0 + 0.30f, -0.2f, 0.75f, trim, 0.03f); if (b.Lod < 2) side.Face(b, z0, z1, v.Y0 - 0.30f, v.Y0 - 0.20f, 0.03f, Mat.GlowBand);
                // a roof over the pavement, up to the opening and beyond it
                foreach (var (p, q) in new[] { (z0, a - Askew(2.3f)), (c + Askew(2.3f), z1) }) if (q - p > 2f) Awning(b, side, p, q, Low, trim);
                // the station's name
                float hall = 0f, wide = MathF.Min(13f, z1 - z0 - 4f), ny = (sill + deck) / 2f; if (wide > 5f) NameOn(b, side, Math.Clamp(hall, z0 + wide / 2f + 1f, z1 - wide / 2f - 1f), ny, wide, 0.62f);
                float mid = (a + c) / 2f; if (MathF.Abs(mid - hall) > wide + 1f) NameOn(b, side, mid, ny, MathF.Min(wide, c - a), 0.62f);
            }

            // over the lower trains the openings have a deep frame, so that one sees from the train where the station is
            foreach (int g in new[] { 1, -1 })
            {
                var (a, c) = Opening(g); a -= 0.42f; c += 0.42f; float y = Portal((a + c) / 2f) - 0.16f; var side = new Side(false, g * w, g); const float reach = 4.2f; if (sill - y < 0.2f) continue;
                side.Box(b, a, c, y - 0.02f, y + 0.34f, -0.05f, reach, trim, 0.03f); if (b.Lod < 2) { side.Face(b, a, c, y + 0.05f, y + 0.16f, reach + 0.01f, Mat.GlowBand); float x0 = g * (w + 0.1f), x1 = g * (w + reach - 0.12f); b.Quad(P(x0, y - 0.026f, a + 0.1f), P(x1, y - 0.026f, a + 0.1f), P(x1, y - 0.026f, c - 0.1f), P(x0, y - 0.026f, c - 0.1f), -Vector3.UnitY, Mat.Wood); }
                for (float z = a + 3f; z < c - 1f; z += 6f) b.Lamp(P(g * (w + 2f), y - 0.2f, z), 0.9f);
            }
            Apron(b, s, h, L);

            // the short walls: open below, glass under the tracks and on both sides of the platforms
            foreach (int e in new[] { -1, 1 })
            {
                float z = e < 0 ? z0 : z1; var side = new Side(true, z, e); int n = Math.Max(2, (int)MathF.Round(2f * w / 5.5f)); float d = 2f * w / n, low = Low(z), under = Viaduct.DeckUnder - 0.12f;
                for (int i = 0; i < n; i++)
                {
                    float p = -w + i * d; if (under - low > 0.6f) { side.Face(b, p, p + d, low, under, -0.05f, Mat.Glass); Pane(b, side, p, p + d, low, under, trim); } if (i > 0) { b.Hold(P(p, 0f, z)); b.Box(p - 0.2f, p + 0.2f, L(s.Floor, z) - 1.8f, under, z - 0.2f, z + 0.2f, trim, 0.03f); b.Release(); }
                }
                side.Box(b, -w, w, low - 0.30f, low, -0.15f, 0.15f, trim, 0.02f); side.Box(b, -w, w, under - 0.05f, under + 0.2f, -0.15f, 0.15f, trim, 0.02f);
                // beside the platforms
                float edge = Edge(s); foreach (int g in new[] { 1, -1 }) if (w - edge > 0.5f) side.Face(b, MathF.Min(g * edge, g * w), MathF.Max(g * edge, g * w), deck, v.Y0, -0.05f, Mat.Glass);
                Lunette(b, v, z - e * 0.12f, e, trim);
            }

            // the vault: roofing with wood under it on the flanks, glass along the crown
            int m = b.Lod == 0 ? 24 : b.Lod == 1 ? 14 : 8; float step = MathF.PI / m; const float thick = 0.22f; int glass = (int)MathF.Round(m * 0.34f); float out0 = z0 - 1.1f, out1 = z1 + 1.1f;
            for (int i = 0; i < m; i++)
            {
                float t0 = i * step, t1 = t0 + step; Vector2 p = v.At(t0), q = v.At(t1), op = v.Out(t0), oq = v.Out(t1); Vector3 np = P(op.X, op.Y, 0f), nq = P(oq.X, oq.Y, 0f); bool clear = i >= glass && i < m - glass;
                if (clear) { p = v.At(t0, thick * 0.6f); q = v.At(t1, thick * 0.6f); b.Quad(P(p.X, p.Y, out0), P(q.X, q.Y, out0), P(q.X, q.Y, out1), P(p.X, p.Y, out1), np, nq, nq, np, Mat.Glass); continue; }
                b.UVOrigin = Q(0f, out0); b.Quad(P(p.X, p.Y, out0), P(q.X, q.Y, out0), P(q.X, q.Y, out1), P(p.X, p.Y, out1), -np, -nq, -nq, -np, Mat.Wood); p = v.At(t0, thick); q = v.At(t1, thick); b.SwapUV = true; b.Quad(P(p.X, p.Y, out0), P(q.X, q.Y, out0), P(q.X, q.Y, out1), P(p.X, p.Y, out1), np, nq, nq, np, Mat.RoofMetal); b.SwapUV = false;
            }
            b.UVOrigin = Vector2.Zero;
            void Along(int i, float by, float wide, float high) { Vector2 p = v.At(i * step, by); b.Beam(P(p.X, p.Y, out0), P(p.X, p.Y, out1), wide, high, Mat.SteelWhite, up: P(v.Out(i * step).X, v.Out(i * step).Y, 0f), caps: b.Lod == 0, chamfer: 0f); }
            Along(glass, thick * 0.6f, 0.24f, 0.28f); Along(m - glass, thick * 0.6f, 0.24f, 0.28f); if (b.Lod < 2) for (int i = glass + 1; i < m - glass; i++) Along(i, thick * 0.55f, 0.07f, 0.12f);
            void Rib(float z, float depth, float wide, float by) { for (int i = 0; i < m; i++) { Vector2 p = v.At(i * step, by), q = v.At((i + 1) * step, by), d = Vector2.Normalize(q - p) * (depth * 0.05f); b.Beam(P(p.X - d.X, p.Y - d.Y, z), P(q.X + d.X, q.Y + d.Y, z), depth, wide, Mat.SteelWhite, up: Vector3.UnitZ, caps: false, chamfer: b.Lod == 0 ? 0.015f : 0f); } }
            foreach (float z in Places(float.NaN, float.NaN)) if (z > z0 + 0.1f && z < z1 - 0.1f) Rib(z, 0.40f, 0.22f, -0.2f); Rib(out0, 0.46f, 0.20f, thick * 0.35f); Rib(out1, 0.46f, 0.20f, thick * 0.35f); Rib(z0, 0.40f, 0.26f, -0.2f); Rib(z1, 0.40f, 0.26f, -0.2f);
            for (float z = z0 + 5f; z < z1 - 3f; z += 11f) { b.Lamp(P(0f, v.Y0 + v.R * 0.7f, z), 1.6f, true); foreach (int g in new[] { 1, -1 }) b.Lamp(P(g * (w - 2.2f), MathF.Max(Low(z) + 0.6f, Portal(z) - 0.3f), z), 1.3f, true); }
        }

        /// <summary>One floor from the hall to the lower platforms and out to the squares, and a narrow one beyond the lower tracks.</summary>
        static void Apron(MeshBuilder b, StationSpec s, Hub h, Func<float, float, float> level)
        {
            float w = Hub.Wall(s.Plan), end = Viaduct.End(s.Extra) + 0.05f, wide = s.Plan.SquareX1; var walk = new Walkways(s, s.Front, s.Back); foreach (Vector3 p in s.Links[0]) wide = MathF.Max(wide, MathF.Abs(walk.ToModel(walk.OnLot(p)).X) + Passage.Half + 0.3f);
            bool ahead = h.Right0 > 0f; int g = ahead ? 1 : -1;                                  // the lower tracks are towards the end of this station
            float Line(float at, bool near) { float r = near == ahead ? h.Right0 : h.Right1, l = near == ahead ? h.Left0 : h.Left1; return l + (r - l) * (at + w) / (2f * w); }
            void Floor(float x0, float x1, Func<float, float> z0, Func<float, float> z1)
            {
                const int n = 6; const float drop = 1.6f; float top = s.Floor - 0.03f; float Y(float z) => level(top, z);
                for (int i = 0; i < n; i++)
                {
                    float p = x0 + (x1 - x0) * i / n, q = x0 + (x1 - x0) * (i + 1) / n, a = z0(p), c = z1(p), d = z0(q), e = z1(q); if (g * (c - a) < 0.1f && g * (e - d) < 0.1f) continue; if (g * (c - a) < 0f) c = a; if (g * (e - d) < 0f) e = d;
                    b.Quad(P(p, Y(a), a), P(q, Y(d), d), P(q, Y(e), e), P(p, Y(c), c), Vector3.UnitY, Mat.Paver);
                    b.Quad(P(p, Y(c), c), P(q, Y(e), e), P(q, Y(e) - drop, e), P(p, Y(c) - drop, c), P(0, 0, g), Mat.Concrete); b.Quad(P(p, Y(a), a), P(q, Y(d), d), P(q, Y(d) - drop, d), P(p, Y(a) - drop, a), P(0, 0, -g), Mat.Concrete);
                    if (i == 0) b.Quad(P(p, Y(a), a), P(p, Y(c), c), P(p, Y(c) - drop, c), P(p, Y(a) - drop, a), -Vector3.UnitX, Mat.Concrete); if (i == n - 1) b.Quad(P(q, Y(d), d), P(q, Y(e), e), P(q, Y(e) - drop, e), P(q, Y(d) - drop, d), Vector3.UnitX, Mat.Concrete);
                }
            }
            Floor(-wide, wide, _ => g * end, x => Line(x, true)); float back = ahead ? MathF.Max(h.From, -end) : MathF.Min(h.To, end), hall = Viaduct.HallX(s.Plan) + 0.05f;
            foreach (int side in new[] { 1, -1 }) Floor(MathF.Min(side * hall, side * wide), MathF.Max(side * hall, side * wide), _ => back, _ => g * end);
            Floor(-w - 0.8f, w + 0.8f, x => Line(x, false), _ => ahead ? h.To + 0.8f : h.From - 0.8f);
        }

        /// <summary>The outer edge of the platforms, or of the viaduct where there is none.</summary>
        static float Edge(StationSpec s) { float r = MathF.Max(s.Plan.Tracks[s.Plan.Tracks.Length - 1], -s.Plan.Tracks[0]) + Viaduct.DeckEdge; foreach (Layout.Platform p in s.Plan.Platforms) r = MathF.Max(r, MathF.Max(p.X1, -p.X0)); return r + 0.15f; }

        /// <summary>A bay of glass in a long wall, with thin bars. y0, y1: from the track there.</summary>
        static void Glazed(MeshBuilder b, Side side, float p, float q, Func<float, float> y0, Func<float, float> y1, float o, Mat trim)
        {
            float mid = (p + q) / 2f, low = y0(mid), high = y1(mid); if (high - low < 0.35f || q - p < 0.2f) return; side.Face(b, p, q, low, high, o, Mat.Glass); Pane(b, side, p, q, low, high, trim); side.Box(b, p, q, low - 0.16f, low + 0.10f, -0.10f, 0.14f, trim, 0.015f);
        }

        static void Pane(MeshBuilder b, Side side, float p, float q, float y0, float y1, Mat trim)
        {
            if (b.Lod > 1) return; int n = Math.Max(1, (int)MathF.Round((q - p) / (b.Lod == 0 ? 1.65f : 3.3f))), k = Math.Max(1, (int)MathF.Round((y1 - y0) / 2.4f)); float t = b.Lod == 0 ? 0.035f : 0.05f;
            for (int i = 0; i <= n; i++) { float a = p + (q - p) * i / n; side.Box(b, a - t, a + t, y0, y1, -0.06f, 0.10f, trim); } for (int i = 1; i < k; i++) { float y = y0 + (y1 - y0) * i / k; side.Box(b, p, q, y - t, y + t, -0.05f, 0.08f, trim); }
        }

        static void Awning(MeshBuilder b, Side side, float p, float q, Func<float, float> low, Mat trim)
        {
            const float reach = 2.3f; int n = Math.Max(1, (int)MathF.Round((q - p) / 6.6f)); float d = (q - p) / n;
            for (int i = 0; i < n; i++)
            {
                float a = p + i * d, c = a + d, y = low((a + c) / 2f) - 0.46f; side.Box(b, a, c, y, y + 0.20f, -0.05f, reach, trim, i == 0 || i == n - 1 ? 0.02f : 0f); float x0 = side.Fix, x1 = side.Fix + side.Out * (reach - 0.12f); b.Quad(P(x0, y - 0.004f, a), P(x1, y - 0.004f, a), P(x1, y - 0.004f, c), P(x0, y - 0.004f, c), -Vector3.UnitY, Mat.Wood);
                float lx = side.Fix + side.Out * 1.5f; if (b.Lod < 2) b.Quad(P(lx - 0.04f, y - 0.012f, a), P(lx + 0.04f, y - 0.012f, a), P(lx + 0.04f, y - 0.012f, c), P(lx - 0.04f, y - 0.012f, c), -Vector3.UnitY, Mat.LedWarm); b.Lamp(P(lx, y - 0.15f, (a + c) / 2f), 0.9f);
            }
        }

        /// <summary>Glass in the end of the vault, over the wires.</summary>
        static void Lunette(MeshBuilder b, Vault v, float z, int e, Mat trim)
        {
            const float over = 8.35f; float top = v.Y0 + v.R; int n = 2 * Math.Max(3, (int)MathF.Round(v.W / 1.7f)); float d = 2f * v.W / n; float Bottom(float x) => MathF.Abs(x) > v.W - 2.4f ? v.Y0 : MathF.Max(v.Y0, over);
            for (int i = 0; i < n; i++)
            {
                float x0 = -v.W + i * d, x1 = x0 + d, y0 = v.Y(x0) - 0.05f, y1 = v.Y(x1) - 0.05f, low = Bottom((x0 + x1) / 2f); if (MathF.Max(y0, y1) - low < 0.1f) continue; y0 = MathF.Max(y0, low); y1 = MathF.Max(y1, low);
                Vector3 out_ = P(0, 0, e); if (y0 - low < 0.02f) { if (e > 0) b.Tri(P(x0, low, z), P(x1, low, z), P(x1, y1, z), out_, Mat.Glass); else b.Tri(P(x0, low, z), P(x1, y1, z), P(x1, low, z), out_, Mat.Glass); }
                else if (y1 - low < 0.02f) { if (e > 0) b.Tri(P(x0, low, z), P(x1, low, z), P(x0, y0, z), out_, Mat.Glass); else b.Tri(P(x0, low, z), P(x0, y0, z), P(x1, low, z), out_, Mat.Glass); }
                else b.Quad(P(x0, low, z), P(x1, low, z), P(x1, y1, z), P(x0, y0, z), out_, Mat.Glass);
                if (b.Lod < 2 && i > 0 && y0 - low > 0.1f) b.Box(x0 - 0.04f, x0 + 0.04f, low, y0, z - 0.06f, z + 0.06f, trim);
            }
            float half = v.R > 0f ? v.W * MathF.Sqrt(MathF.Max(0f, 1f - MathF.Pow(MathF.Max(0f, over - v.Y0) / v.R, 2f))) : 0f; half = MathF.Min(half, v.W - 0.3f); if (top > over + 0.3f) b.Box(-half, half, over - 0.12f, over + 0.12f, z - 0.1f, z + 0.1f, trim, 0.02f);
        }
    }
}
