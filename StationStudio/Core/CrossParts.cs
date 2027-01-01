using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class StationSpec
    {
        /// <summary>The upper station of two tracks that cross, see Cross; and the platforms below it.</summary>
        public Cross Cross, Under;
        /// <summary>Gates that nobody can open: platforms that belong to a station on another track.</summary>
        public bool Shut;
        /// <summary>How far down the outer walls of the platforms go; the game makes a base under stations on the ground, but not under this one.</summary>
        public float Wall => Under != null ? 1.8f : Down;
        /// <summary>Openings in the back of a side platform of the upper station, for the stairs down to the lower one.</summary>
        public List<(float A, float C)> Gaps(Layout.Platform p) => Cross == null || p.Island ? null : Cross.Gaps(p.Left >= 0 ? 1 : -1);
    }

    public static partial class ModernStation
    {
        // ---------------------------------------------------------------- the upper station

        /// <summary>The paving goes on through the openings in the back of a platform. In the frame of its face.</summary>
        static void Sills(MeshBuilder b, StationSpec s, List<(float A, float C)> gaps)
        {
            if (gaps != null) foreach (var (a, c) in gaps) b.Quad(P(s.Outer - 0.29f, s.PlatformTop, a), P(s.Outer + 0.01f, s.PlatformTop, a), P(s.Outer + 0.01f, s.PlatformTop, c), P(s.Outer - 0.29f, s.PlatformTop, c), Vector3.UnitY, Mat.Paver);
        }

        /// <summary>From the hall under the viaduct to the platform beside it: a passage with glass on both sides, a ceiling under the tracks and a few steps at its end.</summary>
        static void CrossWay(MeshBuilder b, StationSpec s)
        {
            Cross.Way w = s.Cross?.Door; if (w == null) return; b.X = Matrix4x4.Identity; b.Level = true; int e = w.End; float f = w.Floor, x0 = MathF.Min(w.In, w.Out), x1 = MathF.Max(w.In, w.Out), a = w.Hall; const float drop = 1.5f;
            float End(float x) => w.ZIn + (w.ZOut - w.ZIn) * (x - w.In) / (w.Out - w.In); float y = w.Ceiling, wall = f + 0.02f; bool inside = s.Cross.Around?.Joined == true;      // then the building has walls and a roof, see WrapHall
            void Floor(float p, float q, float top)      // from p to q along the track; q not a number: to the edge of the platform
            {
                float q0 = float.IsNaN(q) ? End(x0) : q, q1 = float.IsNaN(q) ? End(x1) : q; b.UVOrigin = Q(x0, a); b.Quad(P(x0, top, p), P(x1, top, p), P(x1, top, q1), P(x0, top, q0), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero;
                b.Quad(P(x0, f - drop, p), P(x0, f - drop, q0), P(x0, top, q0), P(x0, top, p), -Vector3.UnitX, Mat.Concrete); b.Quad(P(x1, f - drop, p), P(x1, f - drop, q1), P(x1, top, q1), P(x1, top, p), Vector3.UnitX, Mat.Concrete);
            }
            Floor(a, w.Steps == 0 ? float.NaN : w.Foot, wall);
            if (w.Steps > 0)
            {
                float r = (w.High - wall) / w.Steps; Floor(w.Head, float.NaN, w.High); bool up = r > 0f;
                for (int i = 1; i <= w.Steps; i++)
                {
                    float z = w.Foot + e * (i - 1) * 0.30f, top = wall + i * r, high = up ? top : top - r;       // the riser stands at z; the tread behind it
                    b.Quad(P(x0, MathF.Min(top, top - r), z), P(x1, MathF.Min(top, top - r), z), P(x1, MathF.Max(top, top - r), z), P(x0, MathF.Max(top, top - r), z), P(0, 0, up ? -e : e), Mat.StairTread); if (b.Lod < 2) b.Box(x0 + 0.05f, x1 - 0.05f, high - 0.035f, high + 0.004f, z - 0.02f, z + 0.025f, i == 1 || i == w.Steps ? Mat.WhiteLine : Mat.NosingDark, 0f);
                    if (i < w.Steps) Floor(z, z + e * 0.30f, top);
                }
                if (b.Lod < 2) { float z = up ? w.Head + e * 0.08f : w.Foot - e * 0.42f; b.Box(x0 + 0.15f, x1 - 0.15f, MathF.Max(wall, w.High), MathF.Max(wall, w.High) + 0.004f, MathF.Min(z, z + e * 0.3f), MathF.Max(z, z + e * 0.3f), Mat.Tactile, 0f); }
                foreach (float x in new[] { x0 + 0.14f, x1 - 0.14f }) foreach (float h in new[] { 0.65f, 0.85f }) b.Tube(new[] { P(x, wall + h, w.Foot - e * 0.3f), P(x, wall + h, w.Foot), P(x, w.High + h, w.Head), P(x, w.High + h, w.Head + e * 0.3f) }, 0.019f, Mat.Stainless, 8);
            }
            // walls: glass between posts, on a low base that follows the steps
            if (!inside) foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 : x1, to = End(x), len = MathF.Abs(to - a); int n = Math.Max(1, (int)MathF.Round(len / 1.6f)); float d = (to - a) / n; float Base(float z) => MathF.Max(wall, w.High) > wall + 0.03f && e * (z - w.Foot) > -0.01f ? w.High : wall;
                for (int i = 0; i <= n; i++) b.Beam(P(x, wall - 0.05f, a + i * d), P(x, y, a + i * d), i == 0 || i == n ? 0.14f : 0.06f, 0.12f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0.006f);
                for (int i = 0; i < n; i++)
                {
                    float p = a + i * d, q = p + d, low = MathF.Max(Base(p), Base(q)) + 0.14f; b.Box(x - 0.05f, x + 0.05f, wall - 0.05f, low, MathF.Min(p, q), MathF.Max(p, q), Mat.SteelWhite); b.Quad(P(x, low, p), P(x, low, q), P(x, y - 0.12f, q), P(x, y - 0.12f, p), P(g, 0, 0), Mat.Glass);
                    if (b.Lod == 0) b.Quad(P(x - g * 0.006f, low + 0.75f, p), P(x - g * 0.006f, low + 0.75f, q), P(x - g * 0.006f, low + 0.91f, q), P(x - g * 0.006f, low + 0.91f, p), P(-g, 0, 0), Mat.GlassFrit);
                }
                b.Box(x - 0.07f, x + 0.07f, y - 0.14f, y + 0.02f, MathF.Min(a, to), MathF.Max(a, to), Mat.SteelWhite, 0.01f);
            }
            // ceiling and roof
            if (!inside) {
            const float o = 0.35f, thick = 0.22f; float r0 = x0 - o, r1 = x1 + o, e0 = End(r0), e1 = End(r1), s0 = a + e * 0.55f;
            b.UVOrigin = Q(r0, a); b.Quad(P(r0, y, a), P(r1, y, a), P(r1, y, e1), P(r0, y, e0), -Vector3.UnitY, Mat.Wood); b.SwapUV = true; b.Quad(P(r0, y + thick, s0), P(r1, y + thick, s0), P(r1, y + thick, e1), P(r0, y + thick, e0), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            b.Quad(P(r0, y - 0.02f, a), P(r0, y - 0.02f, e0), P(r0, y + thick + 0.02f, e0), P(r0, y + thick + 0.02f, a), -Vector3.UnitX, Mat.SteelWhite); b.Quad(P(r1, y - 0.02f, a), P(r1, y - 0.02f, e1), P(r1, y + thick + 0.02f, e1), P(r1, y + thick + 0.02f, a), Vector3.UnitX, Mat.SteelWhite);
            b.Quad(P(r0, y - 0.02f, e0), P(r1, y - 0.02f, e1), P(r1, y + thick + 0.02f, e1), P(r0, y + thick + 0.02f, e0), P(0, 0, e), Mat.SteelWhite);
            int rows = Math.Max(1, (int)MathF.Round((x1 - x0) / 2.6f)); for (int i = 0; i < rows; i++)
            {
                float x = x0 + (i + 0.5f) * (x1 - x0) / rows, to = End(x) - e * 0.4f, from = a + e * 0.4f; if (e * (to - from) < 0.5f) continue; b.Quad(P(x - 0.05f, y - 0.012f, from), P(x + 0.05f, y - 0.012f, from), P(x + 0.05f, y - 0.012f, to), P(x - 0.05f, y - 0.012f, to), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(x, y - 0.25f, from + e * 0.6f), P(x, y - 0.25f, to), 5f, 0.9f);
            }
            }
            // the tracks above rest on columns of the station's own here, as in the hall
            bool stone = HasMasonry(s) && s.Cross.Middle == null;      // there the masonry carries them, arches and all
            for (float z = 3.8f; !stone && z < e * (w.ZX - a) - 1.5f; z += 7.3f) foreach (float t in s.Plan.Tracks)
            {
                float at = a + e * z, deck = Viaduct.DeckUnder + s.Line.Rise(at) + 0.05f; if (t > x0 - 0.35f && t < x1 + 0.35f) continue; if (e * (w.ZIn + (t - w.In) * (w.ZOut - w.ZIn) / (w.Out - w.In) - at) < 0.8f) continue; /* that would be on the platform */ b.Cylinder(P(t, f - 1.2f, at), P(t, s.Cross.Middle != null ? s.Cross.Middle.Level - Cross.Girder + 0.05f : deck, at), 0.27f, Mat.Concrete, 0.27f, 24); b.Cylinder(P(t, f - 0.4f, at), P(t, f + 0.28f, at), 0.34f, Mat.SteelDark, 0.34f, 24);
            }
            // the numbers of the near platform's tracks over the way to it
            Layout under = s.Cross.Lower.Plan; Layout.Platform o1 = under.Platforms[w.Platform]; if (y - wall > 2.9f && e * (w.Foot - a) > 1.2f) { int one = under.Number(o1); TrackSign(b, P(w.X + w.Side * 0.6f, wall + 2.5f, a + e * (inside ? 0.3f : 0.7f)), 2.0f, one, 0, y - wall - 2.75f, e < 0 ? WayAhead : WayAheadBack); }
            b.Level = false;
        }

        // ---------------------------------------------------------------- the platforms below

        /// <summary>Where the canopy of a platform leaves room for the stairs that come down on it, and where no wires can hang.</summary>
        static List<(float A, float C)> Covered(StationSpec s, int platform, bool wires)
        {
            var r = StairsCover(s, platform, wires); foreach (Cross.Span o in s.Under.Kept.Bridges) r.Add(BridgeStrip(s, o)); return r;
        }

        internal static List<(float A, float C)> StairsCover(StationSpec s, int platform, bool wires)
        {
            if (s.Under.Around is Cross.Cover all)
            {
                // where the building ends at the edge of the viaduct a stair may begin farther under it
                Layout.Platform on = s.Plan.Platforms[platform]; float a0 = MathF.Min(all.Wall(-1, on.X0), all.Wall(-1, on.X1)), a1 = MathF.Max(all.Wall(1, on.X0), all.Wall(1, on.X1)); foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == platform) { a0 = MathF.Min(a0, MathF.Min(t.Z(-1f), t.Z(t.Length + 1.5f))); a1 = MathF.Max(a1, MathF.Max(t.Z(-1f), t.Z(t.Length + 1.5f))); }
                return new List<(float, float)> { (a0, a1) };
            }
            if (s.Under.Middle != null)
            {
                // from the building to the feet of the stairs on both sides
                Layout.Platform o = s.Plan.Platforms[platform]; float from = float.MaxValue, to = float.MinValue; var edges = new List<float> { o.X0, o.X1 }; if (wires) edges.AddRange(s.Plan.Tracks); foreach (float x in edges) { var (a, c) = s.Under.Roofed(x); from = MathF.Min(from, a - 0.5f); to = MathF.Max(to, c + 0.5f); }
                foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == platform) { float c = t.Z(t.Length + 1.5f); from = MathF.Min(from, c); to = MathF.Max(to, c); } return from > to ? new List<(float, float)>() : new List<(float, float)> { (from, to) };
            }
            var r = new List<(float, float)>(); foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == platform) { float a = t.Z(t.Lower(wires ? 8.5f : 4.15f) - 0.3f), c = t.Z(t.Length + 1.5f); r.Add((MathF.Min(a, c), MathF.Max(a, c))); } return r;
        }

        /// <summary>As Covered, for the canopies themselves: where the edge of the building runs askew over the platform they go on below it until all of the platform is under the building.</summary>
        static List<(float A, float C)> Roofless(StationSpec s, int platform)
        {
            if (s.Under.Middle == null || s.Under.Around != null) return Covered(s, platform, false); Layout.Platform o = s.Plan.Platforms[platform]; var (a0, c0) = s.Under.Roofed(o.X0); var (a1, c1) = s.Under.Roofed(o.X1); float from = MathF.Max(a0, a1) + 0.5f, to = MathF.Min(c0, c1) - 0.5f; if (from >= to) { from = float.MaxValue; to = float.MinValue; }
            foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == platform) foreach (float at in new[] { -1f, t.Length + 1.5f }) { from = MathF.Min(from, t.Z(at)); to = MathF.Max(to, t.Z(at)); }
            var r = new List<(float, float)>(); if (from < to) r.Add((from, to)); foreach (Cross.Span q in s.Under.Kept.Bridges) r.Add(BridgeStrip(s, q)); return r;
        }

        static void UnderCanopies(MeshBuilder b, StationSpec s)
        {
            UnderCanopies(b, s, Lower(s), Upper(s)); if (Past(s, out float z0, out float z1)) UnderCanopies(b, s, z0, z1);
        }

        static void UnderCanopies(MeshBuilder b, StationSpec s, float z0, float z1)
        {
            float bay = Bays(s, z0, z1, out int bays); Layout plan = s.Plan; Cross.Way door = s.Under.Door; var steady = new List<float>(); for (int i = 0; i <= bays; i++) steady.Add(z0 + 1f + i * bay);
            var wired = new HashSet<float>(steady); var roofs = new List<(float X0, float Z0, float Z1)>();
            for (int k = 0; k < plan.Platforms.Length; k++)
            {
                Layout.Platform p = plan.Platforms[k]; bool gate = door != null && door.Platform == k; bool Foot(float z) { foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == k && MathF.Abs(t.Z(t.Length + 1.5f) - z) < 0.01f) return true; foreach (Cross.Span o in s.Under.Kept.Bridges) if (MathF.Abs(BridgeFoot(s, o) + o.Down * 1.5f - z) < 0.01f) return true; return false; } foreach (var (a, c) in Covered(s, k, true)) wired.RemoveWhere(z => z > a && z < c); var off = Roofless(s, k); List<(float A, float C)> open = UnderOpenings(s, p, 0.1f, 0.15f);
                void Roof(float from, float to, float[] on)
                {
                    if (p.Island) { IslandRoofs(b, s, p, from, to, on); foreach (var r in Roofs(s, p, from, to, on)) roofs.Add((p.X0, r.Z0, r.Z1)); }
                    else foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) { b.X = f.X; CanopyRun(b, s, from, to, on, 0f, open); RearEaves(b, s, p, from, to); }
                }
                foreach (var (a, c) in Cross.Without(z0, z1, off))
                {
                    if (c - a < 3f)
                    {
                        // a short one, beside a footbridge: on one column, and that not before the last step
                        foreach (float z in steady) if (z >= a && z <= c) wired.Remove(z); bool fa = Foot(a), fc = Foot(c); if (fa && fc || c - a < (fa || fc ? 2f : 0.8f)) continue; Roof(a, c, new[] { fa ? c - 0.4f : fc ? a + 0.4f : (a + c) / 2f }); continue;
                    }
                    var at = new List<float>(); float ea = Foot(a) ? 3.2f : 0.7f, ec = Foot(c) ? 3.2f : 0.7f; foreach (float z in steady) if (z > a + ea && z < c - ec) at.Add(z); else if (z >= a && z <= c) wired.Remove(z);
                    // no column right before the last step
                    if (at.Count == 0 || at[0] > a + ea + 2.5f) at.Insert(0, MathF.Min(a + ea + 0.3f, (a + c) / 2f)); if (at[at.Count - 1] < c - ec - 2.5f) at.Add(MathF.Max(c - ec - 0.3f, (a + c) / 2f + 0.1f));
                    // nobody walks into a column where the way from the hall arrives
                    if (gate) for (int i = 0; i < at.Count; i++) { float from = MathF.Min(door.At, door.Last) - 1.45f, to = MathF.Max(door.At, door.Last) + 1.45f; if (at[i] <= from || at[i] >= to) continue; wired.Remove(at[i]); bool low = from > a + 0.3f, high = to < c - 0.3f; if (!low && !high && at.Count > 1) { at.RemoveAt(i--); continue; } at[i] = !high || low && at[i] - from < to - at[i] ? from : to; /* never beyond the end of the roof, where a stair may be */ if (i > 0 && at[i] - at[i - 1] < 0.6f) at.RemoveAt(i--); }
                    Roof(a, c, at.ToArray());
                }
                foreach (Cross.Stair t in s.Under.Stairs)
                {
                    if (t.Platform != k || s.Under.Around != null) continue; float a = t.Z(s.Under.Middle != null ? -0.9f : t.Lower(4.15f) - 0.7f), c = t.Z(t.Length + 1.5f), low = MathF.Max(z0, MathF.Min(a, c)), high = MathF.Min(z1, MathF.Max(a, c)); if (high - low < 2f) continue;
                    foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) { b.X = f.X; SlimRun(b, s, p.Island ? s.Edge + f.Half - StairHalf : s.Outer - 0.40f - 2.7f, low, high); }
                }
            }
            wired.RemoveWhere(s.Under.OverWires); b.X = Matrix4x4.Identity; if (!s.Wired || wired.Count == 0) return;
            // the wires: as far apart as the recipe wants, always one before a long gap
            var all = wired.OrderBy(z => z).ToList(); var on = new List<float> { all[0] }; for (int i = 1; i < all.Count; i++) if (i == all.Count - 1 || all[i + 1] - on[on.Count - 1] > s.Look.Wires + 1f) on.Add(all[i]); Portals(b, s, 1, z0, z1, on.ToArray(), open: (p, z) => Uncovered(s, p) != null && !roofs.Exists(r => r.X0 == p.X0 && z > r.Z0 - 0.1f && z < r.Z1 + 0.1f));
        }

        /// <summary>What stands on the platforms, but not where the stairs or the way from the hall are.</summary>
        static bool UnderFree(StationSpec s, Layout.Platform p, float a, float c)
        {
            if (s.Under == null) return true; int k = Array.IndexOf(s.Plan.Platforms, p); foreach (var (u, v) in Covered(s, k, false)) if (a < v + 0.6f && c > u - 0.6f) return false;
            foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == k) foreach (float at in Posts(t, s)) if (a < t.Z(at) + 0.5f && c > t.Z(at) - 0.5f) return false;
            foreach (var (u, v) in UnderOpenings(s, p, 0.6f, 0f)) if (a < v && c > u && !p.Island && s.Under.Kept.Gates.Exists(e => e.Z > u && e.Z < v && (s.Under.AtBack == null || e.Side > 0 == p.Left >= 0))) return false; if (s.Under.AtBack is Cross.Rear r && r.Platform == k && r.Before(a, c, 0.2f)) return false;
            if (s.Under.Down is Well down && a < down.Mouth.B + 0.6f && c > down.Mouth.A - 0.6f) return false; Cross.Way w = s.Under.Door; return w == null || w.Platform != k || c < w.Gap0 - 0.6f || a > w.Gap1 + 0.6f;
        }

        // ---------------------------------------------------------------- the stairs between them

        /// <summary>Where pairs of columns stand under a stair, from its top: at landings, not too far apart, and only where one walks under it anyway.</summary>
        internal static List<float> Posts(Cross.Stair s, StationSpec low)
        {
            if (low.Under?.Middle != null) return new List<float>();        // the building carries it
            var r = new List<float> { 0.35f }; float end = s.Lower(2.6f); var on = new List<float>(); for (int i = 1; i + 1 < s.Line.Count; i += 2) on.Add((s.Line[i].X + s.Line[i + 1].X) / 2f);
            foreach (float t in on) if (t < end - 0.3f) { while (t - r[r.Count - 1] > 11f) r.Add(r[r.Count - 1] + (t - r[r.Count - 1]) / 2f); r.Add(t); } return r;
        }

        static void CrossStairs(MeshBuilder b, StationSpec s)
        {
            if (s.Under == null) return; foreach (Cross.Stair t in s.Under.Stairs) CrossStair(b, s, t); UnderRoom(b, s);
        }

        /// <summary>Its escalator, see Mover: people keep to one side of the stair, and it is on that side for those it carries.</summary>
        static Moving MoverDown(MeshBuilder b, StationSpec s, Cross.Stair t)
        {
            int keep = s.Under.Moving; if (keep == 0 || t.High - t.Low < EscalatorRise || (b.Place(P(t.Middle + 0.5f, 0, t.Z(t.Length))) - b.Place(P(t.Middle - 0.5f, 0, t.Z(t.Length)))).Length() < 0.75f) return default;
            bool up = s.Under.GoesUp(t); return new Moving { Up = up, Side = (up ? t.Dir : -t.Dir) * keep };
        }

        /// <summary>One of them: a light closed box with a band of windows and a gable roof, that leaves the upper platform and comes down along the lower one.</summary>
        static void CrossStair(MeshBuilder b, StationSpec s, Cross.Stair t)
        {
            b.X = Matrix4x4.Identity; b.Level = true; float x0 = t.X0, x1 = t.X1, cx = t.Middle, len = t.Length; int dir = t.Dir; float Z(float at) => t.Z(at); const float past = 1.4f;
            // one half can be an escalator, its rail in the middle as on other stairs; what is left beside it is covered
            Moving moving = MoverDown(b, s, t); float w0 = moving.Side < 0 ? cx : x0 + 0.06f, w1 = moving.Side > 0 ? cx : x1 - 0.06f;
            if (moving.Side != 0)
            {
                float wall = moving.Side < 0 ? x0 : x1, by = cx + moving.Side * EscalatorWidth; Escalator(b, by, moving.Side, t.Line, Z, !moving.Up);
                float Smooth(float at) { float sum = 0f; for (int i = -2; i <= 2; i++) sum += t.Y(at + i * 0.2f); return sum / 5f - 0.025f; }
                var ats = new List<float> { -0.45f }; foreach (Vector2 q in t.Line) foreach (float o in new[] { -0.4f, 0f, 0.4f }) if (q.X + o > ats[ats.Count - 1] + 0.04f) ats.Add(q.X + o); ats.Add(len + 0.45f);
                var ledge = new List<Vector2>(); foreach (float at in ats) ledge.Add(Q(Z(at), Smooth(at) + 0.125f)); for (int i = ats.Count - 1; i >= 0; i--) ledge.Add(Q(Z(ats[i]), Smooth(ats[i]) - 0.25f));
                b.Extrude(ledge, MathF.Min(wall, by - moving.Side * 0.06f), MathF.Max(wall, by - moving.Side * 0.06f), true, Mat.Stainless);
            }
            // steps
            if (b.Lod == 2) for (int i = 1; i < t.Line.Count; i++) b.Quad(P(x0, t.Line[i - 1].Y, Z(t.Line[i - 1].X)), P(x1, t.Line[i - 1].Y, Z(t.Line[i - 1].X)), P(x1, t.Line[i].Y, Z(t.Line[i].X)), P(x0, t.Line[i].Y, Z(t.Line[i].X)), Vector3.UnitY, Mat.StairTread);
            else for (int i = 1; i < t.Line.Count; i += 2)
            {
                Vector2 p = t.Line[i - 1], q = t.Line[i]; int n = (int)MathF.Round((p.Y - q.Y) / t.R);
                for (int m = 1; m <= n; m++)
                {
                    bool last = m == n; float a = p.X + (m - 1) * 0.30f, y = p.Y - m * t.R, c = last ? i + 1 < t.Line.Count ? t.Line[i + 1].X : a : a + 0.30f; if (last && i + 1 == t.Line.Count) { b.Quad(P(w0, y, Z(a)), P(w1, y, Z(a)), P(w1, y + t.R, Z(a)), P(w0, y + t.R, Z(a)), P(0, 0, dir), Mat.StairTread); break; }
                    b.Box(w0, w1, y - 0.06f, y, Z(a), Z(c), Mat.StairTread, 0f); b.Quad(P(w0, y, Z(a)), P(w1, y, Z(a)), P(w1, y + t.R, Z(a)), P(w0, y + t.R, Z(a)), P(0, 0, dir), Mat.StairTread);
                    b.Box(w0 + 0.02f, w1 - 0.02f, y + t.R - 0.035f, y + t.R + 0.004f, Z(a - 0.045f), Z(a + 0.004f), m == 1 || last ? Mat.WhiteLine : Mat.NosingDark, 0f);
                    if (last) { b.UVOrigin = Q(x0, Z(c)); b.Quad(P(w0 + 0.04f, y + 0.004f, Z(c - 0.45f)), P(w1 - 0.04f, y + 0.004f, Z(c - 0.45f)), P(w1 - 0.04f, y + 0.004f, Z(c - 0.15f)), P(w0 + 0.04f, y + 0.004f, Z(c - 0.15f)), Vector3.UnitY, Mat.Tactile); b.UVOrigin = Vector2.Zero; }
                }
            }
            foreach (float hx in new[] { x0 + 0.20f, x1 - 0.20f }) foreach (float hr in new[] { 0.65f, 0.85f }) if (moving.Side == 0 || moving.Side * (hx - cx) < 0f) { var path = new List<Vector3> { P(hx, t.High + hr, Z(-0.3f)) }; foreach (Vector2 q in t.Line) path.Add(P(hx, q.Y + hr + 0.04f, Z(q.X))); path.Add(P(hx, t.Low + hr, Z(len + 0.35f))); b.Tube(path, 0.019f, Mat.Stainless, 8); }
            if (s.Under.Around != null) { OpenStair(b, s, t); b.Level = false; return; }
            // the box: everything runs in straight lines from the top to the foot
            float Sill(float at) => t.Chord(at) + t.Above + 0.95f; float Head(float at) => Sill(at) + 1.25f; float Eave(float at) => Head(at) + 0.28f; float Base(float at) => MathF.Max(t.Under(at), t.Low); const float rise = 0.62f, over = 0.32f;
            var cuts = new List<float>(); int parts = Math.Max(2, (int)MathF.Round(len / 2.2f)); for (int i = 0; i <= parts; i++) cuts.Add(len * i / parts); float ground = t.Lower(0f); if (ground < len - 0.1f) cuts.Add(ground); cuts.Sort(); const float w = 0.06f;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 : x1, outer = x + g * w, inner = x; Vector3 n = P(g, 0, 0);
                for (int i = 0; i + 1 < cuts.Count; i++)
                {
                    float p = cuts[i], q = cuts[i + 1]; if (q - p < 0.02f) continue;
                    void Skin(Func<float, float> lo, Func<float, float> hi, Mat m, Mat inside) { b.Quad(P(outer, lo(p), Z(p)), P(outer, lo(q), Z(q)), P(outer, hi(q), Z(q)), P(outer, hi(p), Z(p)), n, m); b.Quad(P(inner, lo(p), Z(p)), P(inner, lo(q), Z(q)), P(inner, hi(q), Z(q)), P(inner, hi(p), Z(p)), -n, inside); }
                    Skin(Base, Sill, Mat.CladLight, Mat.Panel); Skin(Head, Eave, Mat.CladLight, Mat.Panel); b.Quad(P(x + g * 0.03f, Sill(p), Z(p)), P(x + g * 0.03f, Sill(q), Z(q)), P(x + g * 0.03f, Head(q), Z(q)), P(x + g * 0.03f, Head(p), Z(p)), n, Mat.Glass);
                    if (b.Lod < 2 && i > 0) b.Beam(P(x + g * 0.03f, Sill(p), Z(p)), P(x + g * 0.03f, Head(p), Z(p)), 0.09f, 0.07f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0f);
                }
                foreach (Func<float, float> y in new Func<float, float>[] { Sill, Head }) b.Beam(P(x + g * 0.03f, y(0f), Z(0f)), P(x + g * 0.03f, y(len), Z(len)), 0.12f, 0.07f, Mat.SteelWhite, chamfer: 0f);
                b.Beam(P(outer, Base(0f) + 0.05f, Z(0f)), P(outer, Base(ground) + 0.05f, Z(ground)), 0.07f, 0.12f, Mat.SteelDark, chamfer: 0f);
                // beyond the foot the roof stands on a post
                b.Beam(P(x + g * 0.03f, t.Low - 0.05f, Z(len + past - 0.15f)), P(x + g * 0.03f, Eave(len) + 0.02f, Z(len + past - 0.15f)), 0.14f, 0.14f, Mat.SteelWhite); foreach (float at in new[] { 0f, len }) b.Beam(P(x + g * 0.03f, Base(at), Z(at)), P(x + g * 0.03f, Eave(at), Z(at)), 0.14f, 0.12f, Mat.SteelWhite, up: Vector3.UnitX);
            }
            // underside, and a store where it comes near the platform
            float hollow = t.Lower(2.05f); b.Quad(P(x0 - w, Base(0f), Z(0f)), P(x1 + w, Base(0f), Z(0f)), P(x1 + w, Base(ground), Z(ground)), P(x0 - w, Base(ground), Z(ground)), -Vector3.UnitY, Mat.Panel);
            if (hollow < ground - 0.3f)
            {
                foreach (int g in new[] { -1, 1 }) { float x = g < 0 ? x0 - 0.02f : x1 + 0.02f; b.Quad(P(x, t.Low - 0.2f, Z(hollow)), P(x, t.Low - 0.2f, Z(ground)), P(x, Base(ground) + 0.05f, Z(ground)), P(x, Base(hollow) + 0.05f, Z(hollow)), P(g, 0, 0), Mat.Panel); }
                b.Quad(P(x0 - 0.02f, t.Low - 0.2f, Z(hollow)), P(x1 + 0.02f, t.Low - 0.2f, Z(hollow)), P(x1 + 0.02f, Base(hollow) + 0.05f, Z(hollow)), P(x0 - 0.02f, Base(hollow) + 0.05f, Z(hollow)), P(0, 0, -dir), Mat.Panel);
            }
            // the gable roof; level beyond the foot
            var line = new List<(float T, float Y)> { (-0.12f, Eave(0f)), (0f, Eave(0f)), (len, Eave(len)), (len + past, Eave(len)) };
            foreach (int g in new[] { -1, 1 })
            {
                float xe = g < 0 ? x0 - w - over : x1 + w + over, drop = rise * over / (Half + w), nx = rise / MathF.Sqrt(rise * rise + (Half + w) * (Half + w)); Vector3 up = Vector3.Normalize(P(g * rise, Half + w, 0));
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    var (p, yp) = line[i]; var (q, yq) = line[i + 1]; b.UVOrigin = Q(cx, Z(0f)); b.SwapUV = true; b.Quad(P(cx, yp + rise + 0.16f, Z(p)), P(xe, yp - drop + 0.16f, Z(p)), P(xe, yq - drop + 0.16f, Z(q)), P(cx, yq + rise + 0.16f, Z(q)), up, Mat.RoofMetal); b.SwapUV = false;
                    b.Quad(P(cx, yp + rise, Z(p)), P(xe, yp - drop, Z(p)), P(xe, yq - drop, Z(q)), P(cx, yq + rise, Z(q)), -up, Mat.Wood); b.UVOrigin = Vector2.Zero; b.Quad(P(xe, yp - drop - 0.03f, Z(p)), P(xe, yq - drop - 0.03f, Z(q)), P(xe, yq - drop + 0.18f, Z(q)), P(xe, yp - drop + 0.18f, Z(p)), P(g, 0, 0), Mat.SteelWhite);
                }
                foreach (int end in new[] { 0, line.Count - 1 }) { var (at, y) = line[end]; int face = end == 0 ? -dir : dir; b.Quad(P(cx, y + rise - 0.03f, Z(at)), P(xe, y - drop - 0.03f, Z(at)), P(xe, y - drop + 0.18f, Z(at)), P(cx, y + rise + 0.18f, Z(at)), P(0, 0, face), Mat.SteelWhite); }
            }
            foreach (float at in new[] { 0f, len + past - 0.1f }) { float y = Eave(at < 1f ? 0f : len); foreach (int face in new[] { -1, 1 }) { Vector3 p = P(x0, y, Z(at)), q = P(x1, y, Z(at)), r = P(cx, y + rise, Z(at)); b.Tri(p, q, r, P(0, 0, face), Mat.CladLight); } b.Box(x0, x1, y - 0.12f, y + 0.04f, Z(at) - 0.05f, Z(at) + 0.05f, Mat.SteelWhite); }
            float led = Eave(0f) + rise - 0.03f; b.Quad(P(cx - 0.05f, led, Z(0.3f)), P(cx + 0.05f, led, Z(0.3f)), P(cx + 0.05f, Eave(len) + rise - 0.03f, Z(len)), P(cx - 0.05f, Eave(len) + rise - 0.03f, Z(len)), -Vector3.UnitY, Mat.LedWhite); b.LampRow(P(cx, Eave(0.4f) + 0.2f, Z(0.4f)), P(cx, Eave(len) + 0.2f, Z(len + 0.4f)), 5f, 0.7f);
            // from the edge of the upper platform to the top step; the edge may run askew
            float ya = t.High0, yb = t.High1, za = t.Edge0, zb = t.Edge1, zs = Z(0f), y1 = MathF.Min(Eave(0f) - 0.02f, t.High + 2.72f);
            b.Quad(P(x0, ya, za), P(x1, yb, zb), P(x1, t.High, zs), P(x0, t.High, zs), Vector3.UnitY, Mat.Paver); b.Quad(P(x0 - w, ya - 0.32f, za), P(x1 + w, yb - 0.32f, zb), P(x1 + w, t.High - 0.32f, zs), P(x0 - w, t.High - 0.32f, zs), -Vector3.UnitY, Mat.Panel);
            b.Quad(P(x0 - w, Base(0f), zs), P(x1 + w, Base(0f), zs), P(x1 + w, t.High - 0.3f, zs), P(x0 - w, t.High - 0.3f, zs), P(0, 0, -dir), Mat.CladLight);
            b.Quad(P(x0 - 0.15f, y1, za), P(x1 + 0.15f, y1, zb), P(x1 + 0.15f, y1, zs), P(x0 - 0.15f, y1, zs), -Vector3.UnitY, Mat.Wood); b.Quad(P(x0 - 0.15f, y1 + 0.14f, za), P(x1 + 0.15f, y1 + 0.14f, zb), P(x1 + 0.15f, y1 + 0.14f, zs), P(x0 - 0.15f, y1 + 0.14f, zs), Vector3.UnitY, Mat.RoofMetal);
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 - 0.03f : x1 + 0.03f, z = g < 0 ? za : zb, y = g < 0 ? ya : yb; float e = x + g * 0.12f; b.Quad(P(e, y1 - 0.02f, z), P(e, y1 - 0.02f, zs), P(e, y1 + 0.16f, zs), P(e, y1 + 0.16f, z), P(g, 0, 0), Mat.SteelWhite);
                foreach (int k in new[] { -1, 1 }) b.Quad(P(x, y - 0.32f, z), P(x, t.High - 0.32f, zs), P(x, t.High + 0.95f, zs), P(x, y + 0.95f, z), P(k, 0, 0), k == g ? Mat.CladLight : Mat.Panel); b.Quad(P(x, y + 0.95f, z), P(x, t.High + 0.95f, zs), P(x, y1, zs), P(x, y1, z), P(g, 0, 0), Mat.Glass);
                b.Beam(P(x, y + 0.95f, z), P(x, t.High + 0.95f, zs), 0.10f, 0.07f, Mat.SteelWhite, chamfer: 0f); b.Beam(P(x, y - 0.1f, z), P(x, y1 + 0.02f, z), 0.12f, 0.12f, Mat.SteelWhite);
            }
            b.Lamp(P(cx, y1 - 0.2f, (za + zb) / 4f + zs / 2f), 0.8f);
            // what carries it
            foreach (float at in Posts(t, s))
            {
                float z = Z(at), foot = s.PlatformTop + s.Line.Rise(z), top = t.Under(at) + 0.05f; if (top - foot < 2.2f) continue; b.Hold(P(cx, 0f, z)); foreach (float x in new[] { x0 + 0.17f, x1 - 0.17f }) { b.Beam(P(x, foot - 0.02f, z), P(x, top - 0.2f, z), 0.30f, 0.30f, Mat.SteelWhite, up: Vector3.UnitZ, chamfer: 0.02f); if (b.Lod < 2) b.Box(x - 0.19f, x + 0.19f, foot, foot + 0.55f, z - 0.19f, z + 0.19f, Mat.SteelDark, 0.02f); }
                b.Box(x0 - 0.02f, x1 + 0.02f, top - 0.38f, top - 0.02f, z - 0.17f, z + 0.17f, Mat.SteelWhite, 0.02f); b.Release();
            }
            // signs: at the foot the way out and to the other tracks, at the top the tracks below
            float zf = Z(len + past + 0.05f), sf = s.PlatformTop + s.Line.Rise(zf) + 2.42f; HangingSign(b, P(cx, MathF.Max(sf, t.Low + 2.42f), Z(len + past - 0.35f)), 2.4f, SignExit, MathF.Max(0.05f, Eave(len) - t.Low - 2.42f - 0.3f));
            Layout plan = s.Plan; Layout.Platform of = plan.Platforms[t.Platform]; int first = plan.Number(of); TrackSign(b, P(cx, t.High + 2.36f, Z(-0.35f)), of.Island ? 2.3f : 1.9f, first, of.Island ? plan.Number(of.Left) : 0, 0.1f, WayDown); b.Level = false;
        }
        const float Half = Cross.Half;
    }

    public sealed partial class Walkways
    {
        /// <summary>The platforms under a station on other tracks: stops and places to wait, without the feet of the stairs. The ways are made by the upper one.</summary>
        void Under(StationSpec s)
        {
            if (s.Under.Kept.Gates.Count > 0 || s.Under.Kept.Far != null) UnderEntries(s); EndWays(s); if (s.Bridge != 0f) { OverBridge(s); return; }       // then there are no stairs from above
            Layout plan = s.Plan; float y = s.PlatformTop;
            for (int i = plan.Platforms.Length - 1; i >= 0; i--)
            {
                Layout.Platform p = plan.Platforms[i];
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), y, s.StopZ.Value, 1)); if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), y, s.StopZ.Value, -1));
                var taken = new List<(float A, float C)>(); foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == i) { float a = t.Z(t.Lower(2.2f) - 0.2f), c = t.Z(t.Length + 0.3f); taken.Add((MathF.Min(a, c), MathF.Max(a, c))); }
                foreach (Cross.Span o in s.Under.Kept.Bridges) { float a = o.Z - o.Down * (ModernStation.BridgeHalf + 0.2f), c = ModernStation.BridgeFoot(s, o) + o.Down * 0.25f; taken.Add((MathF.Min(a, c), MathF.Max(a, c))); }
                if (s.Under.Down is Well down) taken.Add((down.Mouth.A - 0.25f, down.Mouth.B + 0.25f)); taken.Sort((a, b) => b.A.CompareTo(a.A)); var area = new List<Vector3>(); void Along(float x, float a, float b) => Line(area, x, y, a, b); const float half = StairHalf + 0.2f, gap = 0.6f; float at = s.Wait1;
                if (p.Island)
                {
                    // round every stair, with a narrow gap from it to one edge: an area cannot have a hole
                    float r = p.X1 - 0.5f, l = p.X0 + 0.5f, x = p.StairX; Along(r, s.Wait0, s.Wait1);
                    foreach (var (a, c) in taken) { float cut = (a + c) / 2f; Along(l, at, cut + gap / 2f); Along(x - half, cut + gap / 2f, c); Along(x + half, c, a); Along(x - half, a, cut - gap / 2f); at = cut - gap / 2f; } Along(l, at, s.Wait0);
                }
                else
                {
                    bool right = p.Left >= 0; float edge = right ? p.X0 + 0.5f : p.X1 - 0.5f, back = right ? p.X1 - 0.35f : p.X0 + 0.35f, notch = p.StairX + (right ? -half : half);
                    Along(edge, s.Wait0, s.Wait1); foreach (var (a, c) in taken) { Along(back, at, c); Along(notch, c, a); at = a; } Along(back, at, s.Wait0);
                }
                Waiting.Add(area.ToArray());
            }
            foreach (Cross.Span o in s.Under.Kept.Bridges) BridgeWays(s, -o.Down, -o.Down * o.Z, Steps(s.Floor, y));
        }

        readonly Dictionary<int, (float X, int Gate, int Row)> _aisles = new Dictionary<int, (float, int, int)>();

        /// <summary>In how many straight pieces a way along the track has to be, not to leave a line beside it where that bends.</summary>
        int Parts(float x, float from, float to) => Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(Vector3.Distance(M(x, 0f, (from + to) / 2f), (M(x, 0f, from) + M(x, 0f, to)) / 2f) / 0.12f) - 0.05f));

        /// <summary>The ways between the two stations: stairs from platform to platform, and from the hall to the near one.</summary>
        void CrossWays(StationShape shape)
        {
            Cross c = shape.Cross; StationSpec up = shape.Spec, low = c.Lower.Spec; Alignment under = c.Lower.Bent; Layout plan = up.Plan;
            Vector3 Below(float x, float level, float z) => FromMap(StationShape.ToMap(under, under.Map(new Vector3(x, level - under.Rise(z), z))));
            void Straight(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            if (c.Middle != null) ThroughRoom(shape);
            else foreach (Cross.Stair s in c.Stairs)
            {
                float edge = s.Side > 0 ? plan.Platforms[plan.Platforms.Length - 1].X1 : plan.Platforms[0].X0, z = (s.Gap0 + s.Gap1) / 2f; float x = s.Middle, e = (s.Edge0 + s.Edge1) / 2f; int from = Node(), to = Node();
                Vector3 sill = Below(x, s.High, e), head = Below(x, s.High, s.Z(0f)); Straight(from, to, M(edge - s.Side * 2.7f, up.PlatformTop, z), sill); from = to; to = Node(); Straight(from, to, sill, head); from = to;
                for (int i = 1; i < s.Line.Count; i++) { to = Node(); Vector2 p = s.Line[i - 1], q = s.Line[i]; Straight(from, to, Below(x, p.Y, s.Z(p.X)), Below(x, q.Y, s.Z(q.X))); from = to; }
                Straight(from, Node(), Below(x, s.Low, s.Z(s.Length)), Below(x, low.PlatformTop + under.Rise(s.Z(s.Length + 1.3f)), s.Z(s.Length + 1.3f)));
            }
            LobbyWays(shape); RearWays(shape); Cross.Way w = c.Door; if (w == null) return; var aisle = _aisles[w.Side]; float floor = w.Floor; Vector3 On(float y, float z) => new Vector3(w.X, y - _line.Rise(z), z);
            int at = w.End > 0 ? aisle.Gate : aisle.Row; float begin = w.End > 0 ? Well.GateZ : -Viaduct.RowZ; int hall = Node(), foot = Node(), top = Node(); Link(at, hall, On(floor, begin), On(floor, w.Hall)); int last = hall, parts = Parts(w.X, w.Hall, w.Foot);
            for (int i = 1; i <= parts; i++) { int to = i == parts ? foot : Node(); Link(last, to, On(floor, w.Hall + (w.Foot - w.Hall) * (i - 1) / parts), On(floor, w.Hall + (w.Foot - w.Hall) * i / parts)); last = to; }
            if (w.Steps > 0) { Link(foot, top, On(floor, w.Foot), On(w.High, w.Head)); last = top; } Link(last, Node(), On(w.High, w.Head), On(w.High, w.ZLast));
        }
    }
}
