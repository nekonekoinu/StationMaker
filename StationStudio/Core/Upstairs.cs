using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What stands on the roof of the hall when the tracks run high above it. In the middle, where the stairs and the lifts are, the hall is open up to the
    /// platforms; on both sides of that are floors that go through without walls, behind the glass and behind the closed parts. Nobody walks on those floors. All of it stays inside the
    /// hall's own walls, so the stairs and the columns beside it are never touched; the lifts and the columns under the tracks go through it.
    /// </summary>
    public static partial class ModernStation
    {
        const float UsualUpZ = 8.75f;       // half its length along the track; the first columns and the stairs begin at 9.2 m
        const float Storey = 3.6f, LeastStorey = 2.2f;
        /// <summary>The hall's own roof: how thick, and where the storeys begin, over its ceiling.</summary>
        const float HallRoof = 0.36f, OverHall = HallRoof - 0.06f;
        /// <summary>How thick the closed parts of the walls are inside of the glass line.</summary>
        const float InnerWall = 0.09f;

        /// <summary>Void: open from the hall up to the platforms; Open: floors that go through; Closed: no windows.</summary>
        enum Space { Void, Open, Closed }

        /// <summary>One part of the building along the track, the same on both sides and in all storeys.</summary>
        readonly struct Zone { public readonly float A, B; public readonly Space Kind; public Zone(float a, float b, Space kind) { A = a; B = b; Kind = kind; } public float Long => B - A; }

        /// <summary>The same number for the same station; two stations hardly ever have the same.</summary>
        static int SeedOf(StationSpec s) => Dice((int)MathF.Round(s.Length * 2f), s.Plan.Tracks.Length * 31 + s.Plan.Platforms.Length, (int)MathF.Round(s.Floor * -10f) + (int)MathF.Round(s.Extra));

        /// <summary>From -half to half: the open space, if there is one, and beside it floors with a closed part at the outer end. stairs: what may not be behind a closed part, along the track.</summary>
        static List<Zone> Zones(float half, (float A, float C)? space, List<(float A, float C)> stairs)
        {
            var r = new List<Zone>(); void Add(float a, float c, Space kind) { if (c - a > 0.02f) r.Add(new Zone(a, c, kind)); }
            // how wide a closed part from the outer end inwards can be
            float Free(int g, float want) { foreach (var (a, c) in stairs) want = MathF.Min(want, g > 0 ? half - c - 0.7f : half + a - 0.7f); return MathF.Max(want, Bookend); }
            if (space == null) { float e0 = Free(-1, Math.Clamp(half * 0.35f, 4f, 9f)), e1 = Free(1, Math.Clamp(half * 0.35f, 4f, 9f)); Add(-half, -half + e0, Space.Closed); Add(-half + e0, half - e1, Space.Open); Add(half - e1, half, Space.Closed); return r; }
            var (v0, v1) = space.Value;
            // a part beside the open space: all closed when it is short, else floors, and in a long one a second closed part next to the space
            void Wing(int g, float from)
            {
                float wide = half - from; bool Before(float a, float c) { foreach (var (p, q) in stairs) if (MathF.Max(g * p, g * q) > a - 0.7f && MathF.Min(g * p, g * q) < c + 0.7f) return true; return false; }
                var parts = new List<(float A, float C, Space Kind)>(); if (wide < 9.6f && !Before(from, half)) parts.Add((from, half, Space.Closed));
                else
                {
                    float end = Free(g, Math.Clamp(wide * 0.30f, 6.2f, 9.5f)), mid = wide > 34f && !Before(from, from + 7f) ? 7f : 0f; if (mid > 0f) parts.Add((from, from + mid, Space.Closed)); parts.Add((from + mid, half - end, Space.Open)); parts.Add((half - end, half, Space.Closed));
                }
                if (g < 0) parts.Reverse(); foreach (var (a, c, kind) in parts) Add(g > 0 ? a : -c, g > 0 ? c : -a, kind);
            }
            Wing(-1, -v0); Add(v0, v1, Space.Void); Wing(1, v1); return r;
        }

        /// <summary>The open space over the hall of this station, from its walls to its ends; null = there are no storeys over it, or they are of another kind.</summary>
        static Hole? VoidOf(StationSpec s)
        {
            if (s.Bare || !s.Elevated || s.Tower > 0 || s.Cross?.Middle != null) return null; float y1 = HallTop(s, out float deck, out bool tight); if (tight || deck - (y1 + OverHall) < LeastStorey) return null;
            float half = UsualUpZ + s.Extra; const float usual = 9.2f; float z0 = -usual, z1 = usual; if (s.Rising is Rising r) z1 = MathF.Max(z1, r.Top + 2.2f); if (half + z0 < 3.2f) z0 = -half + Bookend; if (half - z1 < 3.2f) z1 = half - Bookend;
            return new Hole(-UpperWall(s.Plan, -1) + 0.02f, UpperWall(s.Plan, 1) - 0.02f, z0, z1);
        }

        static bool Within(Hole h, Hole v) => h.Z0 > v.Z0 - 0.01f && h.Z1 < v.Z1 + 0.01f && h.X0 > v.X0 - 0.5f && h.X1 < v.X1 + 0.5f;

        /// <summary>from: the hall's roof, deck: the lowest underside of the viaduct over it (both level).</summary>
        static void Upstairs(MeshBuilder b, StationSpec s, float from, float deck)
        {
            Layout plan = s.Plan; float gap = deck - from, UpZ = UsualUpZ + s.Extra; if (s.Cross?.Middle != null) { UpstairsOver(b, s, s.Cross.Middle, from); return; } if (gap < 0.3f) return;
            float x0 = -UpperWall(plan, -1), x1 = UpperWall(plan, 1); int n = gap < LeastStorey ? 0 : Math.Max(1, (int)MathF.Round(gap / Storey)); float h = n == 0 ? gap : gap / n; Hole? space = VoidOf(s);
            b.Level = true; var ys = new float[n + 1]; for (int i = 0; i <= n; i++) ys[i] = from + i * h; if (n > 0) { Storeys(b, s, UpZ, Shafts(s), Viaduct.LiftOf(s), x0, x1, ys, 0, n, PlatformsOver(s), space, 0f); if (space is Hole v) OpenSpace(b, s, v, ys); } b.Level = false;
            Attic(b, s, x0, x1, -UpZ, UpZ, n == 0 ? from : deck, n == 0, space);
        }

        /// <summary>Storeys over each other with their walls. ys: where each begins, and where the last ends; upper: see Elevation; first: the number of the lowest one of all, for what is in them; off: from here to the station's own middle.</summary>
        static void Storeys(MeshBuilder b, StationSpec s, float half, List<Hole> shafts, float lift, float x0, float x1, float[] ys, int first, int storeys, Func<float, float, float> upper, Hole? space, float off)
        {
            Layout plan = s.Plan; int seed = SeedOf(s); Cladding clad = CladdingOf(s); var stairs = new List<(float A, float C)>(); foreach (Hole h in shafts) stairs.Add((h.Z0, h.Z1)); stairs.Add((lift - 1.3f, lift + 1.3f));
            List<Zone> zones = Zones(half, space is Hole v ? (v.Z0, v.Z1) : ((float, float)?)null, stairs); var holes = new List<Hole>(shafts); foreach (Layout.Platform p in plan.Platforms) holes.Add(new Hole(p.StairX - 1.15f, p.StairX + 1.15f, lift - 1.25f, lift + 1.25f));
            // the floors go on behind the closed parts, up to the open space or the end of the building; up to 0.63.x they ended there at a wall, with nothing behind it
            for (int k = 0; k < zones.Count; k++)
            {
                if (zones[k].Kind == Space.Void) continue; int e = k; while (e + 1 < zones.Count && zones[e + 1].Kind != Space.Void) e++;
                var blank = new List<Zone>(); for (int i = k; i <= e; i++) if (zones[i].Kind == Space.Closed) blank.Add(zones[i]); var whole = new Zone(zones[k].A, zones[e].B, Space.Open);
                var ends = (k > 0 ? End.Space : Shut(zones[k], x1 - x0) ? End.Wall : End.Glass, e + 1 < zones.Count ? End.Space : Shut(zones[e], x1 - x0) ? End.Wall : End.Glass);
                // beside the open space of a short hall there is no room for a floor: a ledge like that would be in the way of who comes up the stairs. The space goes on to the wall there
                if (whole.Long < 2.6f && zones.Count > 1) Backs(b, whole, blank, ends, x0 + 0.03f, x1 - 0.03f, ys[0], ys[ys.Length - 1], holes);
                else for (int i = 0; i + 1 < ys.Length; i++) OpenFloor(b, s, whole, blank, ends, x0, x1, ys[i], ys[i + 1], holes, seed, first + i, storeys, off); k = e;
            }
            if (b.Classic) StoneElevation(b, ys, zones, x0, x1, half, upper); else Elevation(b, clad, ys, zones, x0, x1, half, seed, upper);
        }

        /// <summary>What a floor ends at: the open space over the hall, a wall, or glass between two corners.</summary>
        enum End { Space, Wall, Glass }
        /// <summary>From where to where a floor goes in this part of the building.</summary>
        static (float, float) Inner(Zone zone, (End A, End B) ends) { float In(End e) => e == End.Wall ? WallBack : e == End.Glass ? 0.03f : 0f; return (zone.A + In(ends.A), zone.B - In(ends.B)); }

        /// <summary>The walls from inside between two heights: the closed parts of the long ones, but not where a stair is right behind them, and the end of the building.</summary>
        static void Backs(MeshBuilder b, Zone zone, List<Zone> blank, (End A, End B) ends, float left, float right, float y0, float y1, List<Hole> holes)
        {
            var (z0, z1) = Inner(zone, ends);
            foreach (Zone z in blank) foreach (int g in new[] { -1, 1 })
            {
                float a = MathF.Max(z.A, z0), c = MathF.Min(z.B, z1), at = g < 0 ? left : right; if (c - a < 0.1f || holes.Exists(h => h.Z1 > a && h.Z0 < c && (g < 0 ? h.X0 < left + 0.12f : h.X1 > right - 0.12f))) continue;
                b.Box(at, at - g * InnerWall, y0, y1, a, c, Mat.Panel, 0f, (g < 0 ? MeshBuilder.Skip.NegX : MeshBuilder.Skip.PosX) | MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
            }
            foreach (int g in new[] { -1, 1 })
            {
                End end = g < 0 ? ends.A : ends.B; float at = g < 0 ? z0 : z1; void Face(float p, float q) => b.Quad(P(p, y0, at), P(q, y0, at), P(q, y1, at), P(p, y1, at), P(0, 0, -g), Mat.Panel);
                if (end == End.Wall) Face(left, right); else if (end == End.Glass) { Face(left, left + Bookend - 0.03f); Face(right - Bookend + 0.03f, right); }
            }
        }

        /// <summary>One floor from wall to wall. ends: what is at both ends of it; blank: where its long walls are closed.</summary>
        static void OpenFloor(MeshBuilder b, StationSpec s, Zone zone, List<Zone> blank, (End A, End B) ends, float x0, float x1, float y, float top, List<Hole> holes, int seed, int storey, int storeys, float off)
        {
            float f = y + 0.05f, ceiling = top - 0.30f, left = x0 + 0.03f, right = x1 - 0.03f; var (z0, z1) = Inner(zone, ends); bool before = ends.A == End.Space, after = ends.B == End.Space;
            Sheet(b, left, right, z0, z1, f, Vector3.UnitY, Mat.FloorTile, holes); Sheet(b, left, right, z0, z1, ceiling, -Vector3.UnitY, Mat.Panel, holes);
            foreach (Hole h in holes) if (h.Z1 > z0 && h.Z0 < z1 && h.X1 - h.X0 > 2.35f) Ring(b, h, y - 0.27f, f + 0.03f);
            Backs(b, zone, blank, ends, left, right, f, ceiling, holes);
            // the edge where one looks down into the open space
            foreach (int g in new[] { -1, 1 })
            {
                if (!(g < 0 ? before : after)) continue; float at = g < 0 ? z0 : z1;
                b.Box(left, right, y - 0.325f, f + 0.12f, at - 0.05f, at + 0.05f, DarkSteel(s.Look) ? Mat.FrameDark : Mat.FrameLight, 0.012f); Guard(b, P(left + 0.1f, f + 0.06f, at - g * 0.10f), P(right - 0.1f, f + 0.06f, at - g * 0.10f));
            }
            Furnish(b, s, left, right, z0 + (before ? 1.0f : 0.25f), z1 - (after ? 1.0f : 0.25f), f, ceiling, blank, holes, seed, storey, storeys, off, ends.A == End.Wall, ends.B == End.Wall);
        }

        // ---------------------------------------------------------------- the open space

        /// <summary>What is in the space over the hall: lamps that hang down on long rods, and lines of light under the platforms. ys: as in Elevation.</summary>
        static void OpenSpace(MeshBuilder b, StationSpec s, Hole v, float[] ys)
        {
            Layout plan = s.Plan; List<Hole> shafts = Shafts(s); float y0 = ys[0], y1 = ys[ys.Length - 1]; bool Blocked(float x, float z, float r) { foreach (Hole h in shafts) if (x > h.X0 - r && x < h.X1 + r && z > h.Z0 - r && z < h.Z1 + r) return true; foreach (Layout.Platform p in plan.Platforms) if (MathF.Abs(x - p.StairX) < 1.2f + r && MathF.Abs(z - Viaduct.LiftOf(s)) < 1.3f + r) return true; return false; }
            foreach (Layout.Platform p in plan.Platforms)
            {
                // under a platform: two lines, beside its stairs
                bool was = b.Level; b.Level = false; float half = MathF.Min(1.9f, (p.X1 - p.X0) / 2f - 0.5f); foreach (int g in new[] { -1, 1 }) LightLine(b, p.Middle + g * half, 0.035f, Viaduct.Under - 0.012f, v.Z0 + 0.6f, v.Z1 - 0.6f, shafts); b.Level = was;
            }
            // lamps under the viaducts, in a loose row at different heights; what they give is that of the lamps under the ceiling of a usual hall
            int k = 0; float high = y1 - y0; for (float z = v.Z0 + 2.4f; z < v.Z1 - 1.2f; z += 3.1f, k++) foreach (float t in plan.Tracks)
            {
                float x = t + (k % 2 == 0 ? 0.9f : -0.9f), drop = high * (0.18f + 0.62f * (Dice(k, (int)MathF.Round(t * 10f), 17) % 100) / 100f), y = y0 + drop; if (Blocked(x, z, 0.6f)) continue;
                b.Cylinder(P(x, y + 0.9f, z), P(x, Viaduct.DeckUnder + s.Line.Rise(z), z), 0.012f, Mat.SteelDark, 0.012f, 4); b.Cylinder(P(x, y, z), P(x, y + 0.9f, z), 0.085f, Mat.SteelDark, 0.085f, 12);
                b.Quad(P(x - 0.05f, y - 0.004f, z - 0.05f), P(x + 0.05f, y - 0.004f, z - 0.05f), P(x + 0.05f, y - 0.004f, z + 0.05f), P(x - 0.05f, y - 0.004f, z + 0.05f), -Vector3.UnitY, Mat.LedWarm); if (k % 2 == 0) b.Lamp(P(x, y - 0.1f, z), 1f, true);
            }
        }
    }
}
