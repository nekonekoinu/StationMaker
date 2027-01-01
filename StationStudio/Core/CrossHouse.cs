using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>How the building round two crossing tracks looks, see CrossWrap.cs: one tall room over the lower platforms, its walls like those of the storeys over the hall.</summary>
    public static partial class ModernStation
    {
        /// <summary>Upright pieces between two heights, about as high as those of the storeys over the hall.</summary>
        static float[] Courses(params float[] ys)
        {
            var r = new List<float> { ys[0] }; for (int i = 1; i < ys.Length; i++) { float a = r[r.Count - 1], high = ys[i] - a; if (high < 1.3f && i + 1 < ys.Length) continue; if (high < 1.3f && r.Count > 1) { r[r.Count - 1] = ys[i]; continue; } int n = Math.Max(1, (int)MathF.Round(high / 3.3f)); for (int k = 1; k <= n; k++) r.Add(a + high * k / n); } return r.ToArray();
        }

        /// <summary>A piece of the wall: a closed foot, and glass over it up to the roof.</summary>
        static void Skin(MeshBuilder b, Wall w, Cladding clad, float foot, float sill, float[] ys, float a, float c)
        {
            if (c - a < 0.05f) return; if (foot < sill) { w.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, foot, sill, a, c); w.Box(-0.22f, WallIn, foot, sill, a, c, Mat.Panel); w.Box(-0.24f, FrameOut * 0.6f, sill - 0.05f, sill + 0.03f, a, c, clad.Frame, 0.01f); } Curtain(w, clad, ys, a, c, true);
        }

        /// <summary>A closed upright piece, from the ground to the roof.</summary>
        /// <param name="before">How much of it is outside of the wall it meets at a corner, at its two sides.</param>
        static void Pier(MeshBuilder b, Wall w, Cladding clad, float foot, float top, float a, float c, float before = 0f, float behind = 0f) { if (c - a < 0.05f) return; w.Clad(clad.Wall, clad.Head, TowerOut, WallIn, foot, top, a, c); w.Box(-0.22f, WallIn, foot, top, a + before, c - behind, Mat.Panel); }

        /// <summary>How far the roof round the hall and the walls below it goes out.</summary>
        const float EavesOut = 0.75f;

        /// <summary>
        /// A part of the walls of one building round two tracks, with the same lines as the storeys over the hall beside it: glass as in the hall up to its flat roof, which goes on
        /// along the wall; the storey between; the dark beam and the light edge of the floor over the lower tracks; glass as in that storey, and a frame on top.
        /// </summary>
        /// <param name="foot">Where the closed foot begins; not below "sill": it begins with glass, over something else.</param>
        /// <param name="eaves">Underside of that roof; not a number: none here.</param>
        /// <param name="floor">Of that storey; not a number: it ends below it.</param>
        /// <param name="lines">Where the floors beside it are, when there is no such storey.</param>
        static void Stack(MeshBuilder b, bool across, float line, int g, Cladding clad, float foot, float sill, float high, float eaves, float floor, float a, float c, float[] lines = null)
        {
            if (c - a < 0.05f || high - foot < 0.1f) return; var w = new Wall(b, across, line, g); if (c - a < 1.3f) { Pier(b, w, clad, foot, high, a, c); return; }
            float y = foot; if (foot < sill) { w.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, foot, sill, a, c); w.Box(-0.22f, WallIn, foot, sill, a, c, Mat.Panel); w.Box(-0.24f, TowerOut + 0.04f, sill - 0.05f, sill + 0.03f, a, c, clad.Frame, 0.01f); y = sill; }
            if (eaves > y + 1.2f && eaves + HallRoof < high) { CurtainWall(b, across, line, a, c, y + 0.02f, eaves + 0.02f, g, _ => false); y = eaves + HallRoof + 0.04f; } else if (eaves > y - 0.5f && eaves < high) y = MathF.Max(y, eaves + HallRoof + 0.04f);
            bool over = floor > y && floor < high; float under = over ? floor - Cross.Girder : high; if (under - y > 1.3f) Curtain(w, clad, lines == null ? new[] { y, under } : lines.Where(q => q > y + 1.3f && q < under - 1.3f).Prepend(y).Append(under).ToArray(), a, c, true); else if (under - y > 0.02f) Pier(b, w, clad, y, under, a, c);
            if (over) { w.Box(-0.22f, WallIn, y, under, a, a + 0.02f, Mat.Panel); if (high - floor > 1.6f) { CurtainWall(b, across, line, a, c, floor + 0.42f, high - 0.40f, g, _ => false); w.Box(-0.10f, FrameOut + 0.02f, high - 0.36f, high, a, c, clad.Frame, 0.018f); } }
        }

        /// <summary>What goes along such walls and round their corners without a break: the edge of the hall's roof, and that of the floor over the lower tracks.</summary>
        static void Belts(MeshBuilder b, bool across, float line, int g, float high, float eaves, float floor, float a, float c, float out0 = 0f, float out1 = 0f)
        {
            if (c - a < 0.02f) return; var w = new Wall(b, across, line, g);
            if (eaves + HallRoof < high)
            {
                float p = a - out0, q = c + out1; w.Box(-0.16f, EavesOut, eaves, eaves + HallRoof + 0.04f, p, q, Mat.SteelWhite, 0.012f); float x0 = line - g * 0.10f, x1 = line + g * (EavesOut - 0.07f), top = eaves + HallRoof + 0.045f, low = eaves - 0.003f, m = MathF.Min(x0, x1), n = MathF.Max(x0, x1); if (q - p < 0.2f) return;
                b.UVOrigin = Q(m, p); foreach (bool up in new[] { true, false }) { Vector3 At(float o, float z) => across ? P(z, up ? top : low, o) : P(o, up ? top : low, z); if (up) b.SwapUV = !across; b.Quad(At(m, p + 0.06f), At(n, p + 0.06f), At(n, q - 0.06f), At(m, q - 0.06f), up ? Vector3.UnitY : -Vector3.UnitY, up ? Mat.RoofMetal : Mat.Wood); b.SwapUV = false; } b.UVOrigin = Vector2.Zero;
            }
            if (floor < high) { w.Box(-0.20f, TowerOut + 0.05f, floor - Cross.Girder, floor, a - MathF.Min(out0, TowerOut + 0.05f), c + MathF.Min(out1, TowerOut + 0.05f), Mat.SteelDark, 0.012f); w.Box(-0.10f, TowerOut + 0.09f, floor - 0.02f, floor + 0.42f, a - MathF.Min(out0, TowerOut + 0.09f), c + MathF.Min(out1, TowerOut + 0.09f), Mat.SteelWhite, 0.012f); }
        }

        /// <summary>The parts along the lower track and what lies between them. In the frame of the lower station.</summary>
        static void WrapWings(MeshBuilder b, StationSpec s)
        {
            Cross c = s.Under; Cross.Cover o = c?.Around; if (o == null) return; Cladding clad = CladdingOf(c.Over); Layout plan = s.Plan; b.X = Matrix4x4.Identity; b.Level = true; const float corner = 1.0f;
            // a side from a to z and up to "high", with what is open in it: the hall; the passage from it, which has walls and a roof of its own; the way into the far hall
            Cross.Entry? far = c.Kept.Far; float overWay = c.Door == null ? 0f : c.Door.Ceiling + c.Over.Line.Origin.Y - s.Line.Origin.Y + 0.24f, overFar = far is Cross.Entry fe ? FarCeiling(s, fe.Z) + HallRoof + 0.04f : 0f;
            float[] lines = c.Middle != null ? null : UpperLines(c.Over, c.Over.Line.Origin.Y - s.Line.Origin.Y); const float inner = 1.0f;
            void Over(Wall wall, float from, float high, float a, float z) { if (z - a < 0.05f || high - from < 0.1f) return; if (high - from > 1.9f && z - a > 1.9f) Curtain(wall, clad, Courses(from, high), a, z, true); else Pier(b, wall, clad, from, high, a, z); }
            // wing: it goes on above the floor over the lower tracks; p, q: closed corners at its two ends
            void Side(int g, float a, float z, float high, bool wing, float before, float behind)
            {
                var wall = new Wall(b, false, g < 0 ? o.X0 : o.X1, g); var open = new List<(float A, float C)>(); if (g == o.Near && o.Hall1 > o.Hall0) open.Add((o.Hall0, o.Hall1));
                if (g == o.Near && o.Way1 > o.Way0) { open.Add((o.Way0, o.Way1)); Over(wall, overWay, high, MathF.Max(a, o.Way0), MathF.Min(z, o.Way1)); }
                if (far is Cross.Entry f && f.Side == g) { float fh = c.FarHalf, p0 = MathF.Max(a, f.Z - fh), q0 = MathF.Min(z, f.Z + fh); open.Add((f.Z - fh, f.Z + fh)); if (q0 - p0 > 0.02f) { if (float.IsNaN(o.Eaves)) wall.Box(-0.22f, TowerOut, overFar - 0.7f, overFar + 0.02f, p0, q0, clad.Frame, 0.01f); Stack(b, false, g < 0 ? o.X0 : o.X1, g, clad, overFar, overFar, high, float.NaN, wing ? o.Storey : float.NaN, p0, q0, lines); } }
                float girder = wing && o.Storey < high ? o.Storey - Cross.Girder : high, l = g < 0 ? o.X0 : o.X1;
                foreach (var (p0, q0) in Cross.Without(a, z, open))
                {
                    float p = p0, q = q0; if (p < a + 0.01f && before > 0f) { p = MathF.Min(q, p + before); Pier(b, wall, clad, o.Base, girder, p0, p); } if (q > z - 0.01f && behind > 0f) { q = MathF.Max(p, q - behind); Pier(b, wall, clad, o.Base, girder, q, q0); }
                    Stack(b, false, l, g, clad, o.Base, o.Sill, girder, o.Eaves, float.NaN, p, q, lines); Belts(b, false, l, g, high, o.Eaves, float.NaN, p0, q0);
                }
                if (girder < high) { Stack(b, false, l, g, clad, o.Storey - 0.01f, 0f, high, float.NaN, o.Storey, a, z); Belts(b, false, l, g, high, float.NaN, o.Storey, a, z); }
            }
            foreach (Cross.Wing w in o.Wings)
            {
                int d = w.Dir; float end = w.End, whole = w.Whole(o.X0, o.X1); if (w.Short) EndWall(w, o.Middle); if (d * (end - whole) < 0.1f || w.Short) continue;
                // the sides
                foreach (int g in new[] { -1, 1 })
                {
                    float x = g < 0 ? o.X0 : o.X1, from = w.Edge(x), to = end - d * corner; var wall = new Wall(b, false, x, g); if (d * (to - from) > 0.05f) Side(g, MathF.Min(from, to), MathF.Max(from, to), o.Top, true, d > 0 ? inner : 0f, d < 0 ? inner : 0f); Pier(b, wall, clad, o.Base, o.Top, MathF.Min(to, end), MathF.Max(to, end)); Belts(b, false, x, g, o.Top, o.Eaves, o.Storey, MathF.Min(to, end), MathF.Max(to, end), d < 0 ? 0.26f : 0f, d > 0 ? 0.26f : 0f);
                }
                EndWall(w, o.Top); WingRoof(b, plan, o, w, clad, c.Stairs);
            }
            // across the tracks, open below for them and for the platforms
            void EndWall(Cross.Wing w, float top)
            {
                int d = w.Dir; float end = w.End;
                {
                    var e = new Wall(b, true, end, d); float p = o.X0 + 0.5f, q = o.X1 - 0.5f, lintel = w.Short || !(o.Storey < top) ? MathF.Min(o.Lintel, top - 0.3f) : o.Storey - Cross.Girder - 0.01f, sole = lintel + 0.46f; bool belts = !w.Short && o.Storey < top; if (belts) sole = o.Storey + 0.42f; Pier(b, e, clad, o.Base, top, o.X0 - TowerOut, p, TowerOut + 0.03f); Pier(b, e, clad, o.Base, top, q, o.X1 + TowerOut, 0f, TowerOut + 0.03f); if (top - sole < 0.3f) sole = top;
                    if (d > 0 && c.Kept.Ending != null) { float roof = FarCeiling(s, end) + HallRoof + 0.04f; if (belts) Stack(b, true, end, d, clad, roof, roof, lintel + 0.02f, float.NaN, float.NaN, p, q); else Over(e, roof, lintel + 0.02f, p, q); e.Box(-0.22f, TowerOut, roof - 0.44f, roof + 0.002f, p, q, clad.Frame, 0.01f); } if (belts) { Belts(b, true, end, d, top, float.NaN, o.Storey, p, q, 0.4f, 0.4f); e.Box(-0.30f, -0.16f, lintel, sole, p, q, Mat.SteelDark, 0.02f); CurtainWall(b, true, end, p, q, sole, top - 0.40f, d, _ => false); e.Box(-0.10f, FrameOut + 0.02f, top - 0.36f, top, p, q, clad.Frame, 0.018f); } else e.Box(-0.30f, FrameOut + 0.04f, lintel, sole, p, q, clad.Frame, 0.02f); e.Box(-0.26f, FrameOut, lintel - 0.02f, lintel + 0.002f, p, q, Mat.Soffit); if (belts) { } else if (top - sole > 1.2f) Curtain(e, clad, Courses(sole, top), p, q, true); else if (top > sole) Pier(b, e, clad, sole, top, p, q);
                    if (d < 0 || c.Kept.Ending == null) foreach (float x in LintelPosts(plan)) { b.Hold(P(x, 0f, end)); b.Box(x - 0.17f, x + 0.17f, s.PlatformTop + s.Line.Rise(end) - 0.02f, lintel + 0.02f, end - 0.17f, end + 0.17f, clad.Frame, 0.02f); b.Release(); }
                }
            }
            // under the viaduct, between them
            float Under(int dir, float x) { Cross.Wing w = o.Wings[dir > 0 ? 1 : 0]; return dir * (w.End - w.Edge(x)) > 0f && !w.Short ? w.Edge(x) : o.Wall(dir, x); }
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? o.X0 : o.X1, a = Under(-1, x), z = Under(1, x); if (z - a > 0.05f) Side(g, a, z, o.Middle, false, 0f, 0f);
            }
            WrapLights(b, s, o); b.Level = false; WrapBase(b, s);
        }

        /// <summary>The hall on the other side of the lower tracks: half of it along them, how deep it is, and its ceiling over the platform.</summary>
        public const float FarHalf = 8f; const float FarDeep = 8.5f, FarLanding = 1.3f, FarHigh = 3.5f, FarOpen = 7.3f;
        /// <summary>By how much its steps begin farther out than those of a gate house.</summary>
        internal const float FarMore = FarDeep + FarLanding - GateDepth - GateLanding;
        public const float FarDeepness = FarDeep;

        /// <summary>The underside of its roof, at the height of the hall's; from the track in the middle.</summary>
        internal static float FarCeiling(StationSpec s, float z) => FarCeiling(s, s.Under.Around, z);
        internal static float FarCeiling(StationSpec s, Cross.Cover o, float z) { float least = s.PlatformTop + s.Line.Rise(z) + FarHigh; return o != null && o.Eaves > least - 0.3f && o.Eaves < least + 3f ? o.Eaves : least; }
        /// <summary>Where the floors over the hall are, when none of them goes on over the lower tracks; "up": from one frame to the other.</summary>
        static float[] UpperLines(StationSpec s, float up)
        {
            float from = HallTop(s, out float deck, out bool tight) + OverHall, gap = deck - from; if (tight || gap < LeastStorey) return new[] { up + deck }; int n = Math.Max(1, (int)MathF.Round(gap / Storey)); return Enumerable.Range(1, n).Select(i => up + from + i * gap / n).ToArray();
        }

        /// <summary>That hall: gates right behind the platform, a room to buy tickets and wait in, and steps down to the street. In the frame of the platform's face, like GateHouse.</summary>
        static void FarHall(MeshBuilder b, StationSpec s, Cross.Entry e) => FarRoom(b, s, s.Outer, 0f, s.Outer + Cross.WallOff, e.Z, FarHalf, e.Street, FarCeiling(s, e.Z) - s.Line.Rise(e.Z));

        /// <summary>It begins "more" before o; its side walls at a. c: its middle.</summary>
        static void FarRoom(MeshBuilder b, StationSpec s, float o, float more, float a, float c, float half, float street, float y)
        {
            Cladding clad = CladdingOf(s.Under.Over); float h = s.PlatformTop, w = o + FarDeep, z0 = c - half, z1 = c + half, top = y + HallRoof + 0.04f, floor = h + 0.004f, under = MathF.Min(street, 0f) - 0.6f, sill = more > 0f ? o - more : o - 0.28f, start = more > 0f ? o - more + 0.02f : o - 0.05f; const float corner = 1.1f, door = 2.4f;
            b.Box(more > 0f ? sill + 0.01f : o - 0.02f, w + 0.05f, under, h, z0 - 0.05f, z1 + 0.05f, Mat.Concrete, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); b.UVOrigin = Q(o, z0); b.Quad(P(sill, floor, z0), P(w + 0.05f, floor, z0), P(w + 0.05f, floor, z1), P(sill, floor, z1), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero;
            // walls: closed corners, glass between them, the doors in the middle of the front
            var front = new Wall(b, false, w, 1); foreach (int g in new[] { -1, 1 })
            {
                var side = new Wall(b, true, g > 0 ? z1 : z0, g); Pier(b, side, clad, under, top, w - corner, w + TowerOut, 0f, TowerOut + 0.03f); side.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, under, floor + 0.02f, a, w - corner); CurtainWall(b, true, g > 0 ? z1 : z0, a, w - corner, floor, y, g, _ => false, true); side.Box(WallIn, EavesOut, y, top, a, w + EavesOut, Mat.SteelWhite, 0.012f);
                Pier(b, front, clad, under, top, g > 0 ? z1 - corner : z0, g > 0 ? z1 : z0 + corner);
            }
            CurtainWall(b, false, w, z0 + corner, z1 - corner, floor, y, 1, z => MathF.Abs(z - c) < door - 0.3f, true); front.Clad(clad.Wall, clad.Wall, TowerOut * 0.4f, WallIn, under, floor + 0.02f, z0 + corner, z1 - corner); front.Box(WallIn, EavesOut, y, top, z0 + WallIn, z1 - WallIn, Mat.SteelWhite, 0.012f);
            // ceiling and roof
            const float eave = EavesOut - 0.06f; b.UVOrigin = Q(o, z0); b.Quad(P(start, y - 0.004f, z0), P(w, y - 0.004f, z0), P(w, y - 0.004f, z1), P(start, y - 0.004f, z1), -Vector3.UnitY, Mat.Wood); b.SwapUV = true; b.Quad(P(start, top + 0.005f, z0 - eave), P(w + eave, top + 0.005f, z0 - eave), P(w + eave, top + 0.005f, z1 + eave), P(start, top + 0.005f, z1 + eave), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            foreach (float x in new[] { o + 1.0f, o + 4.4f, o + 7.0f }) { b.Quad(P(x - 0.05f, y - 0.012f, z0 + 0.7f), P(x + 0.05f, y - 0.012f, z0 + 0.7f), P(x + 0.05f, y - 0.012f, z1 - 0.7f), P(x - 0.05f, y - 0.012f, z1 - 0.7f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(x, y - 0.2f, z0 + 1f), P(x, y - 0.2f, z1 - 1f), 5f, 0.9f); }
            GateLine(b, o + 2.4f, c, floor, y, half - 0.12f);
            // machines on one side, seats on the other
            for (int i = 0; i < 3; i++) { float x = o + 4.3f + i, z = z1 - 0.42f; b.Box(x - 0.44f, x + 0.44f, floor, floor + 1.75f, z - 0.30f, z + 0.30f, Mat.SteelWhite, 0.02f); b.SignFace(P(x, floor + 1.20f, z - 0.304f), P(0, 0, -1), 0.74f, 0.74f, TicketMachine); }
            b.Box(o + 3.9f, o + 6.9f, floor + 0.40f, floor + 0.46f, z0 + 0.35f, z0 + 0.85f, Mat.Wood, 0.015f); foreach (float x in new[] { o + 4.3f, o + 6.4f }) b.Box(x, x + 0.10f, floor, floor + 0.40f, z0 + 0.42f, z0 + 0.78f, Mat.SteelDark, 0.01f);
            // a flat roof over the way in, with the name on it
            float cy = floor + 2.95f, reach = 1.9f; b.Box(w, w + reach, cy, cy + 0.20f, c - door - 0.5f, c + door + 0.5f, Mat.SteelWhite, 0.02f); b.Quad(P(w + 0.05f, cy - 0.004f, c - door - 0.4f), P(w + reach - 0.1f, cy - 0.004f, c - door - 0.4f), P(w + reach - 0.1f, cy - 0.004f, c + door + 0.4f), P(w + 0.05f, cy - 0.004f, c + door + 0.4f), -Vector3.UnitY, Mat.Wood); b.LampRow(P(w + 1f, cy - 0.1f, c - 2f), P(w + 1f, cy - 0.1f, c + 2f), 2f, 0.8f);
            b.Box(w + reach - 0.12f, w + reach - 0.02f, cy + 0.20f, cy + 0.86f, c - 2.55f, c + 2.55f, Mat.SteelDark, 0.02f); b.NameFace(P(w + reach - 0.012f, cy + 0.53f, c), Vector3.UnitX, 4.9f, 0.6125f, false);
            GateStair(b, s, c, w, FarLanding, street, under);
        }

        /// <summary>Where the lintel rests on the platforms: in line with the columns of their roofs.</summary>
        static IEnumerable<float> LintelPosts(Layout plan) { foreach (Layout.Platform p in plan.Platforms) yield return p.Island ? p.Middle : p.Left >= 0 ? p.X1 - 1.55f : p.X0 + 1.55f; }

        /// <summary>A flat roof on beams from wall to wall, with a band of glass over the tracks; its inner edge follows that of the upper platforms.</summary>
        static void WingRoof(MeshBuilder b, Layout plan, Cross.Cover o, Cross.Wing w, Cladding clad, Cross.Stair[] stairs)
        {
            int d = w.Dir; float end = w.End, y = o.Ceiling, top = o.Top - 0.10f, whole = w.Whole(o.X0, o.X1); const float inset = 1.2f;
            // over which tracks there is glass
            var glass = new List<(float A, float C)>(); for (int i = 0; i < plan.Tracks.Length; i++) { int k = i; while (k + 1 < plan.Tracks.Length && !Array.Exists(plan.Platforms, p => p.Middle > plan.Tracks[k] && p.Middle < plan.Tracks[k + 1])) k++; float m = (plan.Tracks[i] + plan.Tracks[k]) / 2f; glass.Add((m - 1.5f, m + 1.5f)); i = k; }
            float g0 = whole + d * inset, g1 = end - d * inset; bool lit = d * (g1 - g0) > 3f;
            void Strip(float a, float c, float p, float q, float p1, float q1, bool clear)     // from p (at a) and q (at c) to p1 and q1
            {
                b.UVOrigin = Q(o.X0, end); if (clear) { b.Quad(P(a, y + 0.1f, p), P(c, y + 0.1f, q), P(c, y + 0.1f, q1), P(a, y + 0.1f, p1), -Vector3.UnitY, Mat.Glass); b.Quad(P(a, top, p), P(c, top, q), P(c, top, q1), P(a, top, p1), Vector3.UnitY, Mat.Glass); }
                else { b.Quad(P(a, y, p), P(c, y, q), P(c, y, q1), P(a, y, p1), -Vector3.UnitY, Mat.Wood); b.SwapUV = true; b.Quad(P(a, top, p), P(c, top, q), P(c, top, q1), P(a, top, p1), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false; } b.UVOrigin = Vector2.Zero;
            }
            var xs = new List<float> { o.X0 - TowerOut, o.X1 + TowerOut }; if (lit) foreach (var (a, c) in glass) { xs.Add(a); xs.Add(c); } xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                bool clear = lit && glass.Exists(q => (xs[i] + xs[i + 1]) / 2f > q.A && (xs[i] + xs[i + 1]) / 2f < q.C); int n = Math.Max(1, (int)MathF.Ceiling((xs[i + 1] - xs[i]) / 1.6f));
                for (int k = 0; k < n; k++)
                {
                    float a = xs[i] + (xs[i + 1] - xs[i]) * k / n, c = xs[i] + (xs[i + 1] - xs[i]) * (k + 1) / n, p = w.Edge(a), q = w.Edge(c); if (!clear) Strip(a, c, p, q, end, end, false); else { Strip(a, c, p, q, g0, g0, false); Strip(a, c, g0, g0, g1, g1, true); Strip(a, c, g1, g1, end, end, false); }
                    b.Quad(P(a, y - 0.02f, p), P(c, y - 0.02f, q), P(c, o.Top - 0.04f, q), P(a, o.Top - 0.04f, p), P(0f, 0f, -d), Mat.SteelWhite);
                }
            }
            if (lit) foreach (var (a, c) in glass)
            {
                float lo = MathF.Min(g0, g1), hi = MathF.Max(g0, g1); foreach (float x in new[] { a, c }) b.Box(x - 0.09f, x + 0.09f, y - 0.03f, top + 0.09f, lo - 0.09f, hi + 0.09f, Mat.SteelWhite, 0.01f); foreach (float z in new[] { lo, hi }) b.Box(a, c, y - 0.03f, top + 0.09f, z - 0.09f, z + 0.09f, Mat.SteelWhite);
                int n = Math.Max(1, (int)MathF.Round((hi - lo) / 1.5f)); if (b.Lod < 2) for (int i = 1; i < n; i++) { float z = lo + (hi - lo) * i / n; b.Box(a, c, y + 0.06f, top + 0.04f, z - 0.03f, z + 0.03f, Mat.SteelWhite); }
            }
            // beams
            // the first one far enough from the top of the stairs that nobody knocks against it
            foreach (Cross.Stair t in stairs) if (t.Side == w.Side) whole = d > 0 ? MathF.Max(whole, t.Z(1.4f)) : MathF.Min(whole, t.Z(1.4f)); float run = d * (end - whole); int beams = Math.Max(1, (int)MathF.Round(run / 6f)); for (int i = 0; i < beams; i++) { float z = whole + d * (0.42f + (run - 0.42f) * i / beams); b.Box(o.X0, o.X1, y - 0.62f, y + 0.02f, z - 0.13f, z + 0.13f, clad.Frame, 0.015f); }
        }

        /// <summary>A stair in that room: steps between two strings with glass over them, and no roof of its own. The steps and rails are made already.</summary>
        static void OpenStair(MeshBuilder b, StationSpec s, Cross.Stair t)
        {
            Cross.Cover o = s.Under.Around; float x0 = t.X0, x1 = t.X1, cx = t.Middle, len = t.Length; int dir = t.Dir; float Z(float at) => t.Z(at); float String(float at) => t.Chord(at) + t.Above + 0.14f; float Base(float at) => MathF.Max(t.Under(at), t.Low); float ground = t.Lower(0f), hollow = t.Lower(2.05f); const float w = 0.06f, high = 0.92f;
            var cuts = new List<float>(); int parts = Math.Max(2, (int)MathF.Round(len / 1.5f)); for (int i = 0; i <= parts; i++) cuts.Add(len * i / parts); if (ground < len - 0.1f) cuts.Add(ground); cuts.Sort();
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 : x1, outer = x + g * w; Vector3 n = P(g, 0, 0);
                for (int i = 0; i + 1 < cuts.Count; i++)
                {
                    float p = cuts[i], q = cuts[i + 1]; if (q - p < 0.02f) continue; b.Quad(P(outer, Base(p), Z(p)), P(outer, Base(q), Z(q)), P(outer, String(q), Z(q)), P(outer, String(p), Z(p)), n, Mat.SteelWhite); b.Quad(P(x, Base(p), Z(p)), P(x, Base(q), Z(q)), P(x, String(q), Z(q)), P(x, String(p), Z(p)), -n, Mat.Panel);
                    b.Quad(P(x + g * 0.03f, String(p), Z(p)), P(x + g * 0.03f, String(q), Z(q)), P(x + g * 0.03f, String(q) + high, Z(q)), P(x + g * 0.03f, String(p) + high, Z(p)), n, Mat.Glass); if (b.Lod < 2) b.Beam(P(x + g * 0.03f, String(p) - 0.02f, Z(p)), P(x + g * 0.03f, String(p) + high, Z(p)), 0.05f, 0.05f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0f);
                }
                b.Quad(P(x, String(0f), Z(0f)), P(outer, String(0f), Z(0f)), P(outer, String(len), Z(len)), P(x, String(len), Z(len)), Vector3.UnitY, Mat.SteelWhite); b.Beam(P(x + g * 0.03f, String(0f) + high, Z(0f)), P(x + g * 0.03f, String(len) + high, Z(len)), 0.07f, 0.05f, Mat.Stainless, chamfer: 0f);
                b.Quad(P(x, Base(len), Z(len)), P(outer, Base(len), Z(len)), P(outer, String(len), Z(len)), P(x, String(len), Z(len)), P(0, 0, dir), Mat.SteelWhite);
            }
            // underside, and a store where it comes near the platform
            b.Quad(P(x0 - w, Base(0f), Z(0f)), P(x1 + w, Base(0f), Z(0f)), P(x1 + w, Base(ground), Z(ground)), P(x0 - w, Base(ground), Z(ground)), -Vector3.UnitY, Mat.Panel);
            if (hollow < ground - 0.3f)
            {
                foreach (int g in new[] { -1, 1 }) { float x = g < 0 ? x0 - 0.02f : x1 + 0.02f; b.Quad(P(x, t.Low - 0.2f, Z(hollow)), P(x, t.Low - 0.2f, Z(ground)), P(x, Base(ground) + 0.05f, Z(ground)), P(x, Base(hollow) + 0.05f, Z(hollow)), P(g, 0, 0), Mat.Panel); }
                b.Quad(P(x0 - 0.02f, t.Low - 0.2f, Z(hollow)), P(x1 + 0.02f, t.Low - 0.2f, Z(hollow)), P(x1 + 0.02f, Base(hollow) + 0.05f, Z(hollow)), P(x0 - 0.02f, Base(hollow) + 0.05f, Z(hollow)), P(0, 0, -dir), Mat.Panel);
            }
            // from the edge of the upper floor to the top step; the edge may run askew
            float ya = t.High0, yb = t.High1, za = t.Edge0, zb = t.Edge1, zs = Z(0f); b.Quad(P(x0, ya, za), P(x1, yb, zb), P(x1, t.High, zs), P(x0, t.High, zs), Vector3.UnitY, Mat.Paver); b.Quad(P(x0 - w, ya - 0.32f, za), P(x1 + w, yb - 0.32f, zb), P(x1 + w, t.High - 0.32f, zs), P(x0 - w, t.High - 0.32f, zs), -Vector3.UnitY, Mat.Panel); b.Quad(P(x0 - w, Base(0f), zs), P(x1 + w, Base(0f), zs), P(x1 + w, t.High - 0.3f, zs), P(x0 - w, t.High - 0.3f, zs), P(0, 0, -dir), Mat.SteelWhite);
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 - 0.03f : x1 + 0.03f, z = g < 0 ? za : zb, y = g < 0 ? ya : yb; if (MathF.Abs(zs - z) < 0.05f) continue; foreach (int k in new[] { -1, 1 }) b.Quad(P(x + k * 0.03f, y - 0.32f, z), P(x + k * 0.03f, t.High - 0.32f, zs), P(x + k * 0.03f, t.High + 0.14f, zs), P(x + k * 0.03f, y + 0.14f, z), P(k, 0, 0), Mat.SteelWhite);
                b.Quad(P(x, y + 0.14f, z), P(x, t.High + 0.14f, zs), P(x, String(0f) + high, zs), P(x, y + 1.06f, z), P(g, 0, 0), Mat.Glass); b.Beam(P(x, y + 1.06f, z), P(x, String(0f) + high, zs), 0.07f, 0.05f, Mat.Stainless, chamfer: 0f); b.Beam(P(x, y - 0.1f, z), P(x, y + 1.08f, z), 0.07f, 0.07f, Mat.SteelWhite);
            }
            // what carries it
            foreach (float at in Posts(t, s))
            {
                float z = Z(at), foot = s.PlatformTop + s.Line.Rise(z), top = t.Under(at) + 0.05f; if (top - foot < 2.2f) continue; b.Hold(P(cx, 0f, z)); foreach (float x in new[] { x0 + 0.17f, x1 - 0.17f }) { b.Beam(P(x, foot - 0.02f, z), P(x, top - 0.2f, z), 0.30f, 0.30f, Mat.SteelWhite, up: Vector3.UnitZ, chamfer: 0.02f); if (b.Lod < 2) b.Box(x - 0.19f, x + 0.19f, foot, foot + 0.55f, z - 0.19f, z + 0.19f, Mat.SteelDark, 0.02f); }
                b.Box(x0 - 0.02f, x1 + 0.02f, top - 0.38f, top - 0.02f, z - 0.17f, z + 0.17f, Mat.SteelWhite, 0.02f); b.Release();
            }
            // signs: at the foot the way out and to the other tracks, on a frame of its own; at the top the tracks below
            float zf = Z(len + 0.25f), sf = MathF.Max(s.PlatformTop + s.Line.Rise(zf), t.Low), bar = sf + 2.42f + 0.62f; foreach (float x in new[] { x0 - 0.03f, x1 + 0.03f }) b.Box(x - 0.05f, x + 0.05f, sf - 0.02f, bar + 0.08f, zf - 0.05f, zf + 0.05f, Mat.SteelWhite, 0.008f); b.Box(x0 - 0.08f, x1 + 0.08f, bar, bar + 0.08f, zf - 0.05f, zf + 0.05f, Mat.SteelWhite, 0.008f); HangingSign(b, P(cx, sf + 2.42f, zf), 2.4f, SignExit, 0.28f);
            Layout plan = s.Plan; Layout.Platform of = plan.Platforms[t.Platform]; float zt = Z(-0.35f), yt = t.High + 2.36f; TrackSign(b, P(cx, yt, zt), of.Island ? 2.3f : 1.9f, plan.Number(of), of.Island ? plan.Number(of.Left) : 0, 0.1f, WayDown);
        }

        /// <summary>Two slim lines of light over every platform, below the lintel, so that they light people and not the roof.</summary>
        static void WrapLights(MeshBuilder b, StationSpec s, Cross.Cover o)
        {
            foreach (Layout.Platform p in s.Plan.Platforms) foreach (int g in new[] { -1, 1 })
            {
                if ((g < 0 ? p.Left : p.Right) < 0) continue; float x = g < 0 ? p.X0 + 0.95f : p.X1 - 0.95f, a = o.Z0 + 1f, c = o.Z1 - 1f, y = MathF.Max(s.Line.Rise(a), s.Line.Rise(c)) + s.PlatformTop + 4.3f;
                b.Box(x - 0.07f, x + 0.07f, y, y + 0.10f, a, c, Mat.SteelWhite, 0.008f); b.Quad(P(x - 0.05f, y - 0.004f, a + 0.05f), P(x + 0.05f, y - 0.004f, a + 0.05f), P(x + 0.05f, y - 0.004f, c - 0.05f), P(x - 0.05f, y - 0.004f, c - 0.05f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(x, y - 0.1f, a), P(x, y - 0.1f, c), 5f, 0.9f);
                int n = Math.Max(1, (int)MathF.Round((c - a) / 6f)); if (b.Lod < 2) for (int i = 0; i <= n; i++) { float z = a + 0.2f + (c - a - 0.4f) * i / n; bool under = z > o.Wings[0].Edge(x) && z < o.Wings[1].Edge(x); b.Cylinder(P(x, y + 0.1f, z), P(x, under ? o.Middle : o.Ceiling, z), 0.014f, Mat.SteelDark, -1, 6); }
            }
        }

        /// <summary>From the hall to the lower platforms, as wide as the storeys over the hall. In the frame of the upper station.</summary>
        static void WrapHall(MeshBuilder b, StationSpec s)
        {
            Cross c = s.Cross; Cross.Cover o = c?.Around; int e = c?.Towards ?? 0; if (o == null || e == 0 || !o.Joined) return; Cladding clad = CladdingOf(s); b.X = Matrix4x4.Identity; b.Level = true;
            float x0 = -UpperWall(s.Plan, -1), x1 = UpperWall(s.Plan, 1), a = e * Viaduct.End(s.Extra), f = s.Floor, wall = f + 0.02f, sill = f + 0.55f; const float off = Cross.WallOff;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 : x1, to = c.Reaches(x, off); if (e * (to - a) < 0.05f) continue; float rise = MathF.Max(s.Line.Rise(a), s.Line.Rise(to)); for (float z = MathF.Min(a, to) + 1f; z < MathF.Max(a, to); z += 1f) rise = MathF.Max(rise, s.Line.Rise(z)); float top = c.Middle != null ? c.Middle.Level - Cross.Girder : Viaduct.Under + rise + 0.05f; var w = new Wall(b, false, x, g); float p = MathF.Min(a, to), q = MathF.Max(a, to);
                float up = s.Line.Origin.Y - c.Lower.Spec.Line.Origin.Y, eaves = (float.IsNaN(o.Ground) ? o.Eaves : o.Low) - up, stone = q - p < 2.6f ? q - p : 1.0f, m = e > 0 ? q - stone : p + stone; Pier(b, w, clad, f - 1.5f, top, MathF.Min(m, to), MathF.Max(m, to)); if (stone < q - p) Stack(b, false, x, g, clad, f - 1.5f, sill, top, eaves, float.NaN, e > 0 ? p : m, e > 0 ? m : q, c.Middle != null ? null : UpperLines(s, 0f)); Belts(b, false, x, g, top, eaves, float.NaN, p, q);
            }
            // the floor, up to the platform; that of the way to it is there already
            Cross.Way way = c.Door; float w0 = way == null ? 0f : MathF.Min(way.In, way.Out), w1 = way == null ? 0f : MathF.Max(way.In, way.Out); var xs = new List<float> { x0, x1 }; if (way != null) { xs.Add(w0); xs.Add(w1); } xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                if (xs[i + 1] - xs[i] < 0.02f || way != null && xs[i] >= w0 - 0.01f && xs[i + 1] <= w1 + 0.01f) continue; int n = Math.Max(1, (int)MathF.Ceiling((xs[i + 1] - xs[i]) / 1.6f));
                for (int k = 0; k < n; k++) { float p = xs[i] + (xs[i + 1] - xs[i]) * k / n, q = xs[i] + (xs[i + 1] - xs[i]) * (k + 1) / n; b.UVOrigin = Q(x0, a); b.Quad(P(p, wall, a), P(q, wall, a), P(q, wall, c.Reaches(q, -0.02f)), P(p, wall, c.Reaches(p, -0.02f)), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero; }
            }
            if (way != null && MathF.Abs(way.High - wall) > 0.12f) foreach (float x in new[] { w0, w1 }) { float last = c.Reaches(x, 0.1f); Guard(b, P(x, wall, way.Foot - e * 0.2f), P(x, way.High, way.Head)); if (e * (last - way.Head) > 0.3f) Guard(b, P(x, way.High, way.Head), P(x, way.High, last)); }
            // light
            int rows = Math.Max(2, (int)MathF.Round((x1 - x0) / 5f)); for (int i = 0; i < rows; i++)
            {
                float x = x0 + (x1 - x0) * (i + 0.5f) / rows, from = a + e * 0.9f, to = c.Reaches(x, 0.5f), y = f + 4.3f; if (e * (to - from) < 1f) continue; float p = MathF.Min(from, to), q = MathF.Max(from, to), roof = c.Middle != null ? c.Middle.Level - Cross.Girder : Viaduct.DeckUnder; y = MathF.Min(y, roof - 0.15f);
                b.Box(x - 0.07f, x + 0.07f, y, y + 0.10f, p, q, Mat.SteelWhite, 0.008f); b.Quad(P(x - 0.05f, y - 0.004f, p + 0.05f), P(x + 0.05f, y - 0.004f, p + 0.05f), P(x + 0.05f, y - 0.004f, q - 0.05f), P(x - 0.05f, y - 0.004f, q - 0.05f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(x, y - 0.1f, p), P(x, y - 0.1f, q), 5f, 0.9f); foreach (float z in new[] { p + 0.2f, q - 0.2f }) b.Cylinder(P(x, y + 0.1f, z), P(x, roof + 0.05f, z), 0.014f, Mat.SteelDark, -1, 6);
            }
            b.Level = false;
        }
    }
}
