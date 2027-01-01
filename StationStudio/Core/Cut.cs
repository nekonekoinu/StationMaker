using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The ground beside a station whose tracks lie in a cutting: its height over the track, on both sides, every four metres from
    /// the start of the station to its end. The station keeps the earth back with walls of its own; the game takes the ground
    /// between them away (Walkways.Pits). The hall stands over the tracks as ever and its stairs go up or down to the street.
    /// In a record: a line "cut" with the ground at the exits (as seen from the track at the hall, front side first) and, where there is no earth between two tracks behind an end, "open" with Near and Far, then "bank right" and "bank left".
    /// </summary>
    public sealed class Cut
    {
        public const float Step = 4f, Deepest = 12.5f;
        /// <summary>The ground at the exits on the front side of the first hall and on the other.</summary>
        public readonly float Street, StreetBack;
        /// <summary>The ground beside the walls, from the track at the same place.</summary>
        public readonly float[] Right, Left;
        readonly float _length, _at;
        /// <summary>Which ways in are in the front of their hall, see FrontDoor; that of a hall alone when seen from it.</summary>
        public readonly int Doors;
        /// <summary>Between which tracks the ground is gone behind the start and behind the end, as they go on there in one cutting: bit 0 is between the first two from the left. No wall stands there. The stations of before 0.99.14 do not know.</summary>
        public readonly ulong Near, Far;

        /// <summary>length: of the station.</summary>
        public Cut(float street, float streetBack, float[] right, float[] left, float length, int doors = 0, ulong near = 0, ulong far = 0) : this(street, streetBack, right, left, length, 0f, doors, near, far)
        {
            int n = Count(length); if (right.Length != n || left.Length != n) throw new ArgumentException("bank"); Right = Rounded(right); Left = Rounded(left);
            foreach (float s in new[] { street, streetBack }) if (!(s >= -3f && s <= Deepest)) throw new ArgumentException("the ground at the exits of a cutting");
        }

        Cut(float street, float streetBack, float[] right, float[] left, float length, float at, int doors, ulong near, ulong far) { Doors = doors; Near = near; Far = far; Street = street; StreetBack = streetBack; Right = right; Left = left; _length = length; _at = at; }

        static float[] Rounded(float[] v) => Array.ConvertAll(v, y => y >= -30f && y <= 60f ? MathF.Round(y * 10f) / 10f : throw new ArgumentException("bank"));

        public static int Count(float length) => (int)MathF.Ceiling(length / Step - 1e-3f) + 1;
        /// <summary>Where the heights are taken, from halfway along the station.</summary>
        public static float Place(int i, float length) => -length / 2f + length * i / (Count(length) - 1);

        /// <summary>The same seen from a hall that is so many metres from halfway along the station.</summary>
        public Cut From(float at, int hall = 0) => new Cut(Street, StreetBack, Right, Left, _length, at, Doors >> 2 * hall & 3, Near, Far);

        /// <summary>The ground as it was before the station came.</summary>
        public float Ground(int side, float z)
        {
            float[] v = side > 0 ? Right : Left; float t = ((z + _at) / _length + 0.5f) * (v.Length - 1); if (t <= 0f) return v[0]; if (t >= v.Length - 1) return v[v.Length - 1]; int i = (int)t; return v[i] + (v[i + 1] - v[i]) * (t - i);
        }

        /// <summary>The ground beside the wall: before the hall and its square on the front side the game levels it.</summary>
        public float Beside(StationSpec s, int side, float z)
        {
            float was = Ground(side, z); if (side != s.Front && s.Grand == null) return was; /* under all of a classic hall it is levelled */ float off = s.Grand != null ? MathF.Abs(z) - s.HallEnd - 2f : MathF.Max(-(s.HallEnd + 2f) - z, z - (Layout.SquareZ + s.Extra + Walkways.LotWidth * 4f)); const float smooth = 8f; if (off >= smooth) return was;
            float t = MathF.Max(0f, off / smooth); t = t * t * (3f - 2f * t); float level = s.Street - s.Line.Rise(z); return level + (was - level) * t;
        }

        /// <summary>Where these heights are taken in a station seen from its hall, to follow every bend of the ground.</summary>
        public IEnumerable<float> Places() { for (int i = 0; i < Right.Length; i++) yield return Place(i, _length) - _at; }

        /// <summary>From the middle to the face of the wall: behind the platform there and the eaves of its canopy, or clear of the track.</summary>
        public static float Wall(Layout plan, int side)
        {
            Layout.Platform p = plan.Platforms[side > 0 ? plan.Platforms.Length - 1 : 0]; if (side > 0 ? plan.RightSide : plan.LeftSide) return (side > 0 ? p.X1 : -p.X0) + 0.72f; return side * plan.Tracks[side > 0 ? plan.Tracks.Length - 1 : 0] + 3.05f;
        }

        public const float Thick = 0.36f, Kerb = 0.25f;

        /// <summary>The concourse has to clear the wires, and the ground on both sides ("highest", from the track at the same place) must stay under its floor.</summary>
        public static float FloorOver(float highest) => MathF.Max(StationSpec.UsualFloor, MathF.Ceiling((highest + 0.2f) * 100f) / 100f);

        /// <summary>The track half of an opening in the wall across the end: as wide as the game's own cutting beyond it.</summary>
        const float Opening = 2.95f;

        /// <summary>Behind an end: as far as the node of the tracks, where the game's own walls begin (TrackCuts.Beyond).</summary>
        public const float Behind = 0.5f;

        /// <summary>The parts of the wall across the end (1, or -1 the start), between the tracks and beside them.</summary>
        public List<(float A, float B)> Across(Layout plan, int end_)
        {
            ulong open = end_ > 0 ? Far : Near; var r = new List<(float, float)>(); float from = -Wall(plan, -1);
            for (int i = 0; i < plan.Tracks.Length; i++) { float t = plan.Tracks[i]; if (t - Opening - from > 0.25f && !(i > 0 && (open >> i - 1 & 1) != 0)) r.Add((from, t - Opening)); from = MathF.Max(from, t + Opening); }
            float end = Wall(plan, 1); if (end - from > 0.25f) r.Add((from, end)); return r;
        }
    }

    public static partial class ModernStation
    {
        static readonly Matrix4x4 s_Flip = Matrix4x4.CreateScale(-1f, 1f, 1f);

        /// <summary>From where the wall is to where the hall is, that is under its deck.</summary>
        const float DeckMargin = 0.35f;

        /// <summary>The walls that keep the earth back, the floor between them, and railings on top.</summary>
        static void CutWalls(MeshBuilder b, StationSpec s)
        {
            Cut cut = s.Cut; Layout plan = s.Plan; float z0 = s.Z0, z1 = s.Z1, h = s.PlatformTop, hall = s.HallEnd + DeckMargin, left = Cut.Wall(plan, -1), right = Cut.Wall(plan, 1);
            b.X = Matrix4x4.Identity; b.Quad(P(-left, -0.32f, z0), P(right, -0.32f, z0), P(right, -0.32f, z1), P(-left, -0.32f, z1), Vector3.UnitY, Mat.Concrete);
            foreach (int side in new[] { 1, -1 })
            {
                b.X = side > 0 ? Matrix4x4.Identity : s_Flip; float w = side > 0 ? right : left, foot = s.Grand == null && (side == s.Front || s.Back) && !s.FrontDoor(side) ? s.HallEnd + Walkways.ExitLength(s.Floor - s.Foot(side)) + 1.4f : hall; bool platform = side > 0 ? plan.RightSide : plan.LeftSide;
                var at = new List<float> { z0, z1 }; void Break(float z) { if (z > z0 + 0.5f && z < z1 - 0.5f && !at.Exists(o => MathF.Abs(o - z) < 0.5f)) at.Add(z); }
                Break(-hall); Break(hall); Break(foot); foreach (float z in cut.Places()) Break(z); at.Sort();
                float Earth(float z) => cut.Beside(s, side, z);
                float Top(float z, float middle)
                {
                    float top = MathF.Max(Earth(z) + (middle > hall && middle < foot ? 0.02f : Cut.Kerb), h + 0.18f); return MathF.Abs(middle) < hall ? MathF.Min(top, s.Floor - 0.44f) : top;
                }
                if (platform)
                {
                    // over the gutter behind the platform
                    float o = w - 0.72f; b.Quad(P(o - 0.02f, h + 0.08f, z0), P(w + 0.02f, h + 0.08f, z0), P(w + 0.02f, h + 0.08f, z1), P(o - 0.02f, h + 0.08f, z1), Vector3.UnitY, Mat.Concrete);
                }
                float before = float.NaN;
                for (int i = 0; i + 1 < at.Count; i++)
                {
                    float a = at[i], c = at[i + 1], m = (a + c) / 2f, ta = Top(a, m), tc = Top(c, m), low = MathF.Min(ta, tc); bool under = MathF.Abs(m) < hall, closed = under && low > s.Floor - 0.5f;     // the deck lies on it
                    float cap = closed || b.Lod == 2 ? 0f : 0.10f, deep = MathF.Min(-0.35f, MathF.Min(Earth(a), Earth(c)) - 0.8f);
                    Band(b, w, w + Cut.Thick, a, c, -0.35f, ta - cap, -0.35f, tc - cap, Mat.Concrete, b.Lod == 2, true, deep);
                    if (cap > 0f) Band(b, w - 0.05f, w + Cut.Thick + 0.04f, a, c, ta - cap, ta, tc - cap, tc, Mat.Coping, true, true, null, true);
                    // where the top steps up or down
                    if (!float.IsNaN(before) && MathF.Abs(before - ta) > 0.03f) { float lo = MathF.Min(before, ta), hi = MathF.Max(before, ta); foreach (int g in new[] { -1, 1 }) b.Quad(P(w, lo - 0.1f, a), P(w + Cut.Thick, lo - 0.1f, a), P(w + Cut.Thick, hi - (g < 0 == before > ta ? 0f : 0.1f), a), P(w, hi - (g < 0 == before > ta ? 0f : 0.1f), a), P(0, 0, g), Mat.Concrete); }
                    before = tc; if (b.Lod == 2) continue;
                    if (low > h + 1.2f)
                    {
                        b.Box(w - 0.12f, w + 0.02f, -0.3f, Top(a, m) - cap - 0.02f, a - (i == 0 ? 0f : 0.22f), a + 0.22f, Mat.Concrete, 0.02f, MeshBuilder.Skip.PosX | MeshBuilder.Skip.NegY);
                        // panels as high as a door, bare concrete with joints above
                        float p0 = h + 0.32f, p1 = MathF.Min(h + 2.62f, low - 0.28f);
                        if (c - a > 1.2f)
                        {
                            b.Box(w - 0.05f, w + 0.02f, p0, p1, a + 0.30f, c - 0.30f, Mat.Panel, 0.01f, MeshBuilder.Skip.PosX); b.Box(w - 0.085f, w + 0.02f, p1, p1 + 0.06f, a + 0.28f, c - 0.28f, Mat.SteelWhite, 0.008f, MeshBuilder.Skip.PosX); b.Box(w - 0.07f, w + 0.02f, p0 - 0.05f, p0, a + 0.28f, c - 0.28f, Mat.SteelDark, 0f, MeshBuilder.Skip.PosX);
                            if (p1 > h + 2.0f) { b.Quad(P(w - 0.075f, p1 - 0.004f, a + 0.34f), P(w - 0.052f, p1 - 0.004f, a + 0.34f), P(w - 0.052f, p1 - 0.004f, c - 0.34f), P(w - 0.075f, p1 - 0.004f, c - 0.34f), -Vector3.UnitY, Mat.LedWhite); if (i % 3 == 1 && !(m > -s.Roof(-1, 0f) && m < s.Roof(1, 0f))) b.Lamp(P(w - 0.35f, p1 - 0.05f, m), 0.9f); }
                        }
                        if (b.Lod == 0) for (float y = p1 + 0.75f; y < low - 0.35f; y += 1.5f) b.Quad(P(w - 0.004f, y, a + 0.22f), P(w - 0.004f, y + 0.03f, a + 0.22f), P(w - 0.004f, y + 0.03f, c - 0.22f), P(w - 0.004f, y, c - 0.22f), -Vector3.UnitX, Mat.SteelDark);
                    }
                    else if (platform && low < h + 0.6f && !under && a > -s.Roof(-1, 0f) + 0.9f && c < s.Roof(1, 0f) - 0.9f)
                    {
                        // behind the canopy alone; the wall's own place is that of the platform at the middle track
                        b.X = Matrix4x4.CreateTranslation(w - 0.72f - s.Outer, 0f, 0f) * b.X; WindWall(b, s, a + 0.02f, c - 0.02f, 0f); b.X = side > 0 ? Matrix4x4.Identity : s_Flip;
                    }
                    // a railing where somebody up there could fall; under the hall only where there is room to walk
                    if (low > h + 0.7f && (!under || s.Grand == null && low + 1.25f < s.Floor - 1.12f)) Railing(b, P(w + 0.10f, ta, a), P(w + 0.10f, tc, c), i == 0 || MathF.Abs(Top(a, m) - Top(a, (at[Math.Max(0, i - 1)] + a) / 2f)) > 0.03f);
                }
            }
            b.X = Matrix4x4.Identity;
            for (int g = -1; g <= 1; g += 2)
            {
                if (g > 0 ? s.To != null : s.From != null) continue; float z = g > 0 ? z1 : z0, far = z + g * Cut.Thick, gl = cut.Beside(s, -1, z), gr = cut.Beside(s, 1, z);
                float Top(float x) => MathF.Max(gl + (gr - gl) * (x + left) / (left + right) + Cut.Kerb, h + 0.18f); List<(float A, float B)> walls = cut.Across(plan, g);
                // no wall across beside the outermost track: the one along it goes on to the game's own
                if (walls.Count == 0 || walls[0].A > -left + 0.01f) Onward(b, left, -1, z, g, Top(-left), h); if (walls.Count == 0 || walls[walls.Count - 1].B < right - 0.01f) Onward(b, right, 1, z, g, Top(right), h);
                foreach (var (a0, c0) in walls)
                {
                    float a = a0, c = c0; if (a == -left) a -= Cut.Thick; if (c == right) c += Cut.Thick; float ta = Top(a), tc = Top(c); if (MathF.Max(ta, tc) < h + 0.5f) continue;
                    foreach (int f in new[] { -1, 1 }) { float at = f == -g ? z : far; b.Quad(P(a, -0.35f, at), P(c, -0.35f, at), P(c, tc - 0.1f, at), P(a, ta - 0.1f, at), P(0, 0, f), Mat.Concrete); b.Quad(P(a - 0.04f, ta - 0.1f, at + f * 0.05f), P(c + 0.04f, tc - 0.1f, at + f * 0.05f), P(c + 0.04f, tc, at + f * 0.05f), P(a - 0.04f, ta, at + f * 0.05f), P(0, 0, f), Mat.Coping); }
                    b.Quad(P(a - 0.04f, ta, z - g * 0.05f), P(c + 0.04f, tc, z - g * 0.05f), P(c + 0.04f, tc, far + g * 0.05f), P(a - 0.04f, ta, far + g * 0.05f), Vector3.UnitY, Mat.Coping); b.Quad(P(a - 0.04f, ta - 0.1f, z - g * 0.05f), P(c + 0.04f, tc - 0.1f, z - g * 0.05f), P(c + 0.04f, tc - 0.1f, far + g * 0.05f), P(a - 0.04f, ta - 0.1f, far + g * 0.05f), -Vector3.UnitY, Mat.Coping);
                    foreach (var (x, t, n) in new[] { (a, ta, -1f), (c, tc, 1f) }) { b.Quad(P(x, -0.35f, z), P(x, -0.35f, far), P(x, t - 0.1f, far), P(x, t - 0.1f, z), P(n, 0, 0), Mat.Concrete); b.Quad(P(x + n * 0.04f, t - 0.1f, z - g * 0.05f), P(x + n * 0.04f, t - 0.1f, far + g * 0.05f), P(x + n * 0.04f, t, far + g * 0.05f), P(x + n * 0.04f, t, z - g * 0.05f), P(n, 0, 0), Mat.Coping); }
                    if (b.Lod < 2 && MathF.Min(ta, tc) > h + 0.7f) Railing(b, P(a + 0.06f, ta, z + g * 0.10f), P(c - 0.06f, tc, z + g * 0.10f), true);
                    // behind it the ground ends with the opening of the track, too, up to where the game's wall begins
                    if (b.Lod < 2) { float end = z + g * Cut.Behind; if (a0 > -left + 0.01f) b.Quad(P(a, -0.35f, far), P(a, -0.35f, end), P(a, ta - 0.1f, end), P(a, ta - 0.1f, far), P(-1, 0, 0), Mat.Concrete); if (c0 < right - 0.01f) b.Quad(P(c, -0.35f, far), P(c, -0.35f, end), P(c, tc - 0.1f, end), P(c, tc - 0.1f, far), P(1, 0, 0), Mat.Concrete); }
                }
            }
        }

        /// <summary>The wall on this side from the end of the station, at z, on to where the game's begins, and the step between the two.</summary>
        static void Onward(MeshBuilder b, float w, int side, float z, int g, float top, float h)
        {
            const float step = 0.14f; float end = z + g * Cut.Behind, a = MathF.Min(z, end), c = MathF.Max(z, end), cap = b.Lod == 2 ? 0f : 0.10f; b.X = side > 0 ? Matrix4x4.Identity : s_Flip;
            Band(b, w, w + Cut.Thick, a, c, -0.35f, top - cap, -0.35f, top - cap, Mat.Concrete, b.Lod == 2, true); if (cap > 0f) Band(b, w - 0.05f, w + Cut.Thick + 0.04f, a, c, top - cap, top, top - cap, top, Mat.Coping, true, true, null, true);
            b.Quad(P(w - 1.2f, -0.32f, a), P(w, -0.32f, a), P(w, -0.32f, c), P(w - 1.2f, -0.32f, c), Vector3.UnitY, Mat.Concrete);
            // what is higher than the game's wall, or the ground, would be open at its end
            b.Quad(P(w, -0.35f, end), P(w + Cut.Thick, -0.35f, end), P(w + Cut.Thick, top - cap, end), P(w, top - cap, end), P(0, 0, g), Mat.Concrete); if (cap > 0f) b.Quad(P(w - 0.05f, top - cap, end), P(w + Cut.Thick + 0.04f, top - cap, end), P(w + Cut.Thick + 0.04f, top, end), P(w - 0.05f, top, end), P(0, 0, g), Mat.Coping);
            if (b.Lod < 2) { float at = end - g * 0.01f; b.Quad(P(w - step, -0.35f, at), P(w, -0.35f, at), P(w, top - cap, at), P(w - step, top - cap, at), P(0, 0, -g), Mat.Concrete); if (top > h + 0.7f) Railing(b, P(w + 0.10f, top, z), P(w + 0.10f, top, end), false); }
            b.X = Matrix4x4.Identity;
        }

        /// <summary>A wall along the track from x0 (its face) to x1, its foot and top at either end given.</summary>
        static void Band(MeshBuilder b, float x0, float x1, float a, float c, float la, float ta, float lc, float tc, Mat m, bool top, bool back, float? deep = null, bool bottom = false)
        {
            b.Quad(P(x0, la, a), P(x0, ta, a), P(x0, tc, c), P(x0, lc, c), -Vector3.UnitX, m); if (back) b.Quad(P(x1, deep ?? la, a), P(x1, ta, a), P(x1, tc, c), P(x1, deep ?? lc, c), Vector3.UnitX, m);
            if (top) b.Quad(P(x0, ta, a), P(x1, ta, a), P(x1, tc, c), P(x0, tc, c), Vector3.UnitY, m); if (bottom) b.Quad(P(x0, la, a), P(x1, la, a), P(x1, lc, c), P(x0, lc, c), -Vector3.UnitY, m);
        }

        /// <summary>Posts, a rail for the hand and bars under it, also along a slope. first: with a post at its beginning, else the piece before has it.</summary>
        static void Railing(MeshBuilder b, Vector3 p, Vector3 q, bool first)
        {
            const float high = 1.1f; if (b.Lod == 2) return; Vector3 d = q - p; float len = d.Length(); if (len < 0.3f) return; int n = Math.Max(1, (int)MathF.Round(len / 2f)); Vector3 up = P(0, high, 0);
            for (int i = first ? 0 : 1; i <= n; i++) b.Beam(p + d * i / n, p + d * i / n + up, 0.06f, 0.06f, Mat.SteelWhite);
            b.Beam(p + up, q + up, 0.07f, 0.06f, Mat.SteelWhite); if (b.Lod == 0) for (float y = 0.16f; y < high - 0.1f; y += 0.155f) b.Beam(p + P(0, y, 0), q + P(0, y, 0), 0.025f, 0.025f, Mat.SteelWhite, caps: false, chamfer: 0f);
        }

        /// <summary>The way out of the hall to the street beside a cutting, in the frame of its side: stairs down as elsewhere but shorter, or a few steps where the street is about level with the hall.</summary>
        static void CutExit(MeshBuilder b, StationSpec s, int side)
        {
            float x0 = s.Outer + 0.95f, x1 = PlainHallX - 0.35f, cx = (x0 + x1) / 2f, from = s.HallEnd, f = s.Floor, bottom = s.Foot(side), rise = f - bottom, end = from + Walkways.ExitLength(rise); float Street(float z) => s.Level(side) - s.Line.Rise(z);
            if (rise >= Walkways.ShortExit)
            {
                float z = Stair(b, x0, x1, from, 1, f, bottom, false); HangingSign(b, P(cx, bottom + 2.42f, z + 0.1f), 2.4f, default, 0.25f, 0.30f);
                int n = (int)MathF.Ceiling(rise / 0.165f), n1 = n / 2; float r = rise / n, landing = n1 * 0.30f;
                foreach (var (t, top) in new[] { (landing * 0.55f, f - r - (n1 - 1) * r * 0.55f), (landing + 0.6f, f - n1 * r) }) if (top - 0.33f > bottom + 0.3f) foreach (float x in new[] { x0 + 0.3f, x1 - 0.3f }) b.Beam(P(x, bottom - 0.2f, from + t), P(x, top - 0.33f, from + t), 0.18f, 0.18f, Mat.SteelWhite);
                if (rise > 2.95f) LiftTower(b, s.Outer + 2.5f, -3.6f, Street(-3.6f), f);
            }
            else
            {
                // a porch: floor and steps, a roof on two posts, glass at the sides
                int n = Walkways.ShortSteps(rise); float r = rise / n, roof = f + 2.75f, to = end + 1.0f;
                b.Box(x0, x1, MathF.Min(f - 0.42f, bottom - 0.4f), f, from + 0.004f, from + 1.2f, Mat.Concrete, 0f, MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegY); b.Quad(P(x0, f, from), P(x1, f, from), P(x1, f, from + 1.2f), P(x0, f, from + 1.2f), Vector3.UnitY, Mat.FloorTile);
                for (int i = 1; i <= n; i++) { float y = f - i * r, a = from + 1.2f + (i - 1) * 0.3f; if (i < n) b.Box(x0, x1, bottom - 0.4f, y, a, a + 0.3f, Mat.StairTread, 0f, MeshBuilder.Skip.NegY); b.Box(x0 + 0.02f, x1 - 0.02f, y + r - 0.035f, y + r + 0.004f, a - 0.045f, a + 0.004f, Mat.WhiteLine, 0f); }
                b.Box(x0 - 0.2f, x1 + 0.2f, roof, roof + 0.2f, from - 0.05f, to, Mat.SteelWhite, 0.02f); b.Quad(P(x0 - 0.15f, roof - 0.006f, from), P(x1 + 0.15f, roof - 0.006f, from), P(x1 + 0.15f, roof - 0.006f, to - 0.05f), P(x0 - 0.15f, roof - 0.006f, to - 0.05f), -Vector3.UnitY, Mat.Wood);
                b.Quad(P(cx - 0.05f, roof - 0.014f, from + 0.2f), P(cx + 0.05f, roof - 0.014f, from + 0.2f), P(cx + 0.05f, roof - 0.014f, to - 0.2f), P(cx - 0.05f, roof - 0.014f, to - 0.2f), -Vector3.UnitY, Mat.LedWhite); b.Lamp(P(cx, roof - 0.1f, (from + to) / 2f), 1f);
                foreach (float x in new[] { x0 + 0.05f, x1 - 0.05f })
                {
                    float nx = x < cx ? -1f : 1f; b.Beam(P(x, bottom - 0.1f, to - 0.15f), P(x, roof + 0.05f, to - 0.15f), 0.12f, 0.12f, Mat.SteelWhite); b.Box(x - 0.03f, x + 0.03f, f + 0.03f, f + 0.09f, from + 0.05f, from + 1.15f, Mat.SteelWhite); b.Beam(P(x, f - 0.02f, from + 1.17f), P(x, roof + 0.02f, from + 1.17f), 0.06f, 0.06f, Mat.SteelWhite);
                    b.Quad(P(x, f + 0.09f, from + 0.05f), P(x, f + 0.09f, from + 1.14f), P(x, roof, from + 1.14f), P(x, roof, from + 0.05f), P(nx, 0, 0), Mat.Glass);
                }
                HangingSign(b, P(cx, roof - 0.32f, to - 0.2f), 2.4f, default, 0.2f, 0.30f);
            }
            // the way on to the square
            float zs = end - 0.05f, ze = Layout.SquareZ + s.Extra - Walkways.LotWidth * 4f + 0.35f; if (ze - zs < 0.3f) return;
            b.UVOrigin = Q(x0, zs); b.Quad(P(x0, Street(zs) + 0.04f, zs), P(x1, Street(zs) + 0.04f, zs), P(x1, Street(ze) + 0.04f, ze), P(x0, Street(ze) + 0.04f, ze), Vector3.UnitY, Mat.Paver); b.UVOrigin = Vector2.Zero;
            foreach (float x in new[] { x0, x1 }) { float n = x < cx ? -1f : 1f; b.Quad(P(x, Street(zs) - 0.5f, zs), P(x, Street(zs) + 0.04f, zs), P(x, Street(ze) + 0.04f, ze), P(x, Street(ze) - 0.5f, ze), P(n, 0, 0), Mat.Coping); }
        }

        /// <summary>Between the deck and ground that is not far below it: a plinth, so that nobody looks under the hall.</summary>
        static void Plinth(MeshBuilder b, StationSpec s, int side)
        {
            float x = s.HallX + 0.02f, w = Cut.Wall(s.Plan, side) + Cut.Thick, y = s.Floor - 0.42f; float Earth(float z) => s.Cut.Beside(s, side, z); float gap = 0f; for (int i = 0; i <= 8; i++) gap = MathF.Max(gap, y - Earth(s.HallEnd * (i / 4f - 1f)));
            if (gap < 0.02f || gap > 2.1f) return; float z1 = s.HallEnd + 0.02f;
            for (int i = 0; i < 4; i++) { float a = z1 * (i / 2f - 1f), c = z1 * ((i + 1) / 2f - 1f), ea = MathF.Min(y, Earth(a) - 0.8f), ec = MathF.Min(y, Earth(c) - 0.8f); b.Quad(P(x, ea, a), P(x, y, a), P(x, y, c), P(x, ec, c), Vector3.UnitX, Mat.Concrete); }
            foreach (int g in new[] { -1, 1 }) { float e = MathF.Min(y, Earth(g * z1) - 0.8f); b.Quad(P(w, e, g * z1), P(x, e, g * z1), P(x, y, g * z1), P(w, y, g * z1), P(0, 0, g), Mat.Concrete); }
        }
    }
}
