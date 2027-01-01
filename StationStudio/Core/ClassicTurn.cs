using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;
using Hole = StationStudio.ClassicKit.Hole;
using Moulding = StationStudio.ClassicKit.Moulding;
using Sides = StationStudio.ClassicKit.Sides;

namespace StationStudio
{
    public sealed partial class ClassicForm
    {
        /// <summary>
        /// The building beside the tracks is turned by a quarter, seen from above: 1 clockwise, -1 the other way, 0 it looks away from the tracks. Its front then looks
        /// along them, and the gates are in the end wall that is towards the platform, at the end of a passage through the wing.
        /// </summary>
        public int Turn;
        /// <summary>The same looking away from the tracks, for where a turned one cannot stand.</summary>
        public ClassicForm Straight => Turn == 0 ? this : new ClassicForm { Bays = Bays, Grand = Grand, Wings = Wings, High = High, Along = Along, Broad = Broad, Plain = Plain };

        /// <summary>From the wall with the gates to the far side of the building: across the tracks.</summary>
        public float Across => Turn == 0 ? Deep : 2f * Half;
        /// <summary>The end with the gates of a turned one: 1 = the right one, seen from its front.</summary>
        public int GateEnd => -Turn;
        /// <summary>How far in from the columns of the front the middle of the gates is there.</summary>
        public float GateMid => Grand ? ClassicHall.RoomMid : 16.75f;
        /// <summary>Half of the part of that wall with the gates; as wide is the opening in the back of the platform.</summary>
        public const float GateFace = 7.4f;
        /// <summary>Along the tracks its front looks towards their end (1) or their start (-1), on this side of them.</summary>
        public int Faces(int side) => -side * Turn;

        /// <summary>The low wings on the plan: from where to where, in from the columns.</summary>
        public float WingFront => Grand ? 14f : 3f;
        public float WingBack => Grand ? Back : 29f;

        /// <summary>From the front edge of the porch to the lot, which begins there whatever steps there are, and to its middle.</summary>
        public const float ToLot = 1.2f;
        /// <summary>The middle of the lot, in from the columns.</summary>
        public float LotZ => -Porch - ToLot - Walkways.LotDepth * 4f;

        /// <summary>What it takes along the tracks from the middle of its gates towards a station below: a turned one can turn its back to that. And towards its front, with the lot.</summary>
        public float Stretch => Turn == 0 ? Half : Back - GateMid;
        public float FrontStretch => Turn == 0 ? Half : GateMid - LotZ + Walkways.LotDepth * 4f;
        /// <summary>How much platform it needs beside elevated tracks: to both sides, or a turned one towards its front and behind.</summary>
        public float LeastPlatform => (Turn == 0 ? Ends : GateMid + Porch) + 1f;
        public float LeastBehind => (Turn == 0 ? Ends : Back - GateMid) + 1f;
        /// <summary>So much platform there is towards the start and towards the end: enough for it on this side of the tracks?</summary>
        public bool HasPlatform(float start, float end, int side) { bool on = Turn == 0 || Faces(side) > 0; return (on ? end : start) >= LeastPlatform && (on ? start : end) >= LeastBehind; }

        Ahead TurnedAhead => new Ahead(2f * Half, (Back + Porch) / 2f, Turn * (GateMid - (Back - Porch) / 2f));
    }

    /// <summary>
    /// Where a turned hall stands. Its plan has x along its front and z from the columns inwards, as everywhere; here these are places beside the platform.
    /// </summary>
    public sealed class TurnedPlace
    {
        readonly ClassicForm _form; readonly Vector3 _gate, _out, _front;
        /// <param name="gate">the middle of the wall with the gates; its height is that of all places</param>
        /// <param name="out1">level, away from the platform</param>
        /// <param name="on">level, along the track to its end</param>
        public TurnedPlace(ClassicForm form, int side, Vector3 gate, Vector3 out1, Vector3 on) { _form = form; _gate = gate; _out = out1; Vector3 along = new Vector3(-out1.Z, 0f, out1.X); if (Vector3.Dot(along, on) < 0f) along = -along; _front = along * form.Faces(side); }
        /// <summary>Where the front looks to.</summary>
        public Vector3 Front => _front;
        public Vector3 At(float x, float z) => _gate + _out * (_form.Half + _form.Turn * x) - _front * (z - _form.GateMid);
    }

    static partial class ClassicHall
    {
        /// <summary>Half of the passage to the gates, and from one gate to the next.</summary>
        const float PassHalf = 7.2f, GateEvery = 4.8f, GateWide = 2.1f /* with their frames they just meet */, FaceThick = 1.4f;
        static readonly float[] s_ThreeGates = { -GateEvery, 0f, GateEvery };
        /// <summary>The opening from the hall into it: half as wide, and up to there.</summary>
        static (float Half, float Top) Neck(ClassicForm c) => c.Grand ? (3.3f, 5.2f) : (4.0f, 5.6f);

        static float PassCeiling(ClassicForm c) => c.Grand ? 10.6f : 7.0f;
        /// <summary>The vault of glass over the passage, where only the roof of a wing is over that: from where to where, half as wide, and the height of the roof. False = there is none.</summary>
        static bool PassLight(ClassicForm c, out float a, out float d, out float y)
        {
            a = c.Ends + 1.2f; d = (c.Grand ? CourtX : c.Half) - (c.Grand ? 1.2f : 4.4f); y = c.Grand ? CourtRoof : 8.24f; return c.Wings;
        }
        const float LightHalf = 1.9f;

        /// <summary>The flat roof of a wing round that vault, and the vault. x0, x1, z0, z1: all of the roof.</summary>
        static void RoofWithLight(ClassicKit k, ClassicForm c, float x0, float x1, float z0, float z1, int g)
        {
            MeshBuilder b = k.B; if (!PassLight(c, out float a, out float d, out float y)) return; float p = MathF.Min(g * a, g * d), q = MathF.Max(g * a, g * d), n = c.GateMid - LightHalf, m = c.GateMid + LightHalf; k.Plan();
            void Roof(float l, float r, float e, float f) { if (r - l > 0.01f && f - e > 0.01f) b.Quad(V(l, y, e), V(r, y, e), V(r, y, f), V(l, y, f), V(0, 1, 0), Mat.Concrete); } Roof(x0, x1, z0, n); Roof(x0, x1, m, z1); Roof(x0, p, n, m); Roof(q, x1, n, m); k.Skylight(true, c.GateMid, p, q, y, LightHalf, 1.3f, false);
        }

        /// <summary>The holes for the gates in the end wall, and windows over them.</summary>
        static IEnumerable<Hole> FaceHoles(float at, float lo = 0f, float hi = 0f) => s_ThreeGates.SelectMany(o => hi > lo ? new[] { new Hole(at + o - GateWide, at + o + GateWide, F, 4.7f), new Hole(at + o - GateWide, at + o + GateWide, lo, hi) } : new[] { new Hole(at + o - GateWide, at + o + GateWide, F, 4.7f) });

        /// <summary>Half of the part of the end wall with the gates: a lobby under elevated tracks is wider than the glass before a platform.</summary>
        static float FaceHalf(ClassicKit k) => k.Open ? 9.3f : ClassicForm.GateFace;

        /// <summary>The outside of the part of a low wing's end with the gates. In metres.</summary>
        static void Face(ClassicKit k, int g, float off, float zc, float down)
        {
            MeshBuilder b = k.B; bool near = k.Near; float h = FaceHalf(k); int to = g > 0 ? 2 : 3; k.On(to, off, zc); k.Wall(-h, h, down, 7.45f, FaceHoles(0f), FaceThick, A.Block, A.Stone);
            if (k.Far) { FarGates(k, to, off, zc); return; }
            k.On(to, off, zc); foreach (int s in new[] { -1, 1 }) foreach (float x in new[] { GateEvery / 2f, h - 0.24f }) b.Box(s * x - 0.2f, s * x + 0.2f, F, 6.85f, -0.09f, 0f, A.Stone, near ? 0.012f : 0f, MeshBuilder.Skip.PosZ);
        }

        /// <summary>From the middle of the passage to beyond the shops beside it.</summary>
        const float PassRoom = PassHalf + 3.4f;
        static Moulding Foot(float down) => new Moulding(0.22f, down).Up(0.6f).Out(0.19f).Up(0.78f).Cavetto(0.02f, 1.1f).Out(0f);

        /// <summary>The whole end wall from z0 to z1: windows as beside it, and the gates.</summary>
        static void EndWithGates(ClassicKit k, int g, float off, float zc, float z0, float z1, float down, ref int no)
        {
            float h = FaceHalf(k); Face(k, g, off, zc, down); foreach (var (a, d) in new[] { (z0, zc - h), (zc + h, z1) }) { int n = d - a < 4f ? 0 : Math.Max(1, (int)MathF.Round((d - a - 0.6f) / 5f)); Storeys(k, g > 0 ? 2 : 3, off, g > 0 ? a : -d, g > 0 ? d : -a, n, (d - a - 0.6f) / Math.Max(1, n), down, ref no); }
        }

        /// <summary>The short end of the hall from which the passage leads to the gates: a wide opening under the clock.</summary>
        static void ShortWithPassage(ClassicKit k, ClassicForm c, int g, float X, bool near)
        {
            MeshBuilder b = k.B; float h = (Z1 - Z0) / 2f; var (half, top) = Neck(c); k.On(g > 0 ? 3 : 2, g * X, Mid); k.Wall(-h, h, F, 16f, new[] { new Hole(-half, half, F, top) }, 0f, A.Travertine, A.Travertine); Crown(k, h, near); foreach (int s in new[] { -1, 1 }) { float p = s > 0 ? half + 0.32f : -h, q = s > 0 ? h : -half - 0.32f; Dado(k, p, q, near); Pilaster(k, s * 5.4f); }
            Matrix4x4 was = b.X; b.X = Matrix4x4.CreateTranslation(0f, 0f, -0.05f) * was; k.Clock(0f, 9.4f, 1.25f); b.X = was; if (near) for (int i = 0; i < 24; i++) { float a = i * MathF.PI / 12f; Vector3 d = V(MathF.Sin(a), MathF.Cos(a), 0f), o = V(0f, 9.4f, -0.08f); b.Beam(o + d * 1.40f, o + d * (i % 2 == 0 ? 1.88f : 1.69f), 0.10f, 0.11f, A.Gold, 0.03f, 0.04f, V(0, 0, -1), chamfer: 0.012f); }
            foreach (int s in new[] { -1, 1 }) { k.Cell(V(s * 8.4f, 5.4f, -0.03f), 2.6f, 2.6f, V(0, 0, -1), A.Sun); Panel(k, s * 8.4f, 6.7f, 1.42f, 1.42f, 0.14f, 0.10f, A.Bronze); }
        }

        static void FarGates(ClassicKit k, int to, float off, float zc) { k.On(to, off + (to == 2 ? -0.4f : 0.4f), zc); foreach (float o in s_ThreeGates) k.B.Quad(V(o - GateWide, F, 0), V(o + GateWide, F, 0), V(o + GateWide, 4.7f, 0), V(o - GateWide, 4.7f, 0), V(0, 0, -1), Mat.PaneLit); }

        /// <summary>A moulding round a rectangle that leaves out the gates in its end.</summary>
        static void AroundGates(ClassicKit k, float x0, float x1, float z0, float z1, float zc, Sides s, Moulding of)
        {
            float h = k.Open ? Flank.Half : ClassicForm.GateFace - 0.45f; k.Sweep(x0, x1, z0, zc - h, A.Stone, s & ~Sides.Back, of); k.Sweep(x0, x1, zc + h, z1, A.Stone, s & ~Sides.Front, of);
        }

        /// <summary>The end wall of a hall without wings, where the gates are: tall windows on either side of them.</summary>
        static void FaceOfEnd(ClassicKit k, int g, float X1, float zb, float zc, float down, float top)
        {
            bool near = k.Near; int to = g > 0 ? 2 : 3; float sz = g > 0 ? 1f : -1f; const float ww = 2.6f, lo = 2.75f, hi = 11.3f; float p = g > 0 ? -1.6f : -zb, q = g > 0 ? zb : 1.6f; var at = new[] { 1.4f, 6.2f, 27.2f }.Select(z => sz * z).ToArray();
            k.On(to, g * X1); k.Wall(p, q, down, top, FaceHoles(sz * zc, 6.9f, hi).Concat(at.Select(u => new Hole(u - ww / 2f, u + ww / 2f, lo, hi))), FaceThick, A.Block, A.Stone);
            for (int i = 0; i < at.Length; i++) { k.On(to, g * (X1 - 0.42f)); k.Window(at[i] - ww / 2f, at[i] + ww / 2f, lo, hi, 3, 1, 9, false, i == 1, 2); k.On(to, g * X1); k.Surround(at[i] - ww / 2f, at[i] + ww / 2f, lo, hi, true, 0.24f); }
            foreach (float o in s_ThreeGates) { float u = sz * zc + o; k.On(to, g * (X1 - 0.42f)); k.Window(u - GateWide, u + GateWide, 6.9f, hi, 3, near ? 2 : 1, 5, false, true); k.On(to, g * X1); k.Surround(u - GateWide, u + GateWide, 6.9f, hi, true, 0.22f); }
            if (k.Far) FarGates(k, to, g * X1, zc);
        }

        /// <summary>
        /// The passage from the hall to the gates in the end wall g, with shops on both sides where it is long. In metres. from: the face of the hall's wall, to: the outer face of the
        /// end wall. machines: ticket gates stand in the openings.
        /// </summary>
        static void Passage(ClassicKit k, ClassicForm c, float from, bool machines, int g)
        {
            MeshBuilder b = k.B; bool near = k.Near; float zc = c.GateMid, H = PassCeiling(c), to = c.Half, e = to - FaceThick, a = from + (c.Grand ? 3.6f : 1.2f), v = near ? 0.03f : 0f; var (nh, nt) = Neck(c); const float h = PassHalf, up = F + 0.006f; const MeshBuilder.Skip wall = MeshBuilder.Skip.PosZ;
            float X0(float p, float q) => MathF.Min(g * p, g * q); float X1(float p, float q) => MathF.Max(g * p, g * q); int inner = g > 0 ? 3 : 2, outer = g > 0 ? 2 : 3;
            // floors: of the opening, the passage, the gates
            k.Plan(); b.UVOrigin = new Vector2(-3.1f, zc - 3.1f); void Floor(float p, float q, float z0, float z1) => b.Quad(V(X0(p, q), F, z0), V(X1(p, q), F, z0), V(X1(p, q), F, z1), V(X0(p, q), F, z1), V(0, 1, 0), A.Marble); Floor(from, a, zc - nh, zc + nh); Floor(a, e, zc - h, zc + h);       // (in the gates it is the sill of the wall)
            if (e - a > 3f) Ring(k, X0(a + 0.5f, e - 0.5f), X1(a + 0.5f, e - 0.5f), zc - h + 0.7f, zc + h - 0.7f, 0.4f, up);
            // the opening through the wall of the hall
            k.On(inner, g * from, zc); float thick = a - from; foreach (int s in new[] { -1, 1 }) b.Quad(V(s * nh, F, 0), V(s * nh, F, thick), V(s * nh, nt, thick), V(s * nh, nt, 0), V(-s, 0, 0), A.Travertine); b.Quad(V(-nh, nt, 0), V(nh, nt, 0), V(nh, nt, thick), V(-nh, nt, thick), V(0, -1, 0), A.Travertine); k.Surround(-nh, nh, F, nt, false, 0.30f, A.Travertine);
            // its walls: towards the hall, towards the gates, and the two long ones
            void Top(float p, float q) { b.Box(p, q, H - 1.0f, H - 0.88f, -0.24f, 0f, A.Gold, 0f, wall); k.Strip(V(p, H - 0.88f, -0.18f), V(q, H - 0.88f, -0.18f), V(q, H - 0.24f, -0.18f), V(p, H - 0.24f, -0.18f), V(0, 0, -1), A.Frieze, p); b.Box(p, q, H - 0.24f, H, -0.36f, 0f, A.Cream, 0f, wall | MeshBuilder.Skip.PosY); }
            k.On(outer, g * a, zc); k.Wall(-h, h, F, H, new[] { new Hole(-nh, nh, F, nt) }, 0f, A.Travertine, A.Travertine); if (near) k.Surround(-nh, nh, F, nt, false, 0.24f, A.Travertine); foreach (int s in new[] { -1, 1 }) { float p = s > 0 ? nh + 0.32f : -h, q = s > 0 ? h : -nh - 0.32f; if (q - p > 0.2f) Dado(k, p, q, near); } if (c.Grand) Top(-h, h);
            k.On(inner, g * e, zc); k.Wall(-h, h, F, H, FaceHoles(0f), 0f, A.Travertine, A.Travertine); foreach (float o in s_ThreeGates) GateOf(k, o, 0, g * e, GateWide, machines ? 4 : 0, 1.05f, FaceThick + 0.125f, inner, zc); if (c.Grand) { k.On(inner, g * e, zc); Top(-h, h); }
            float l = e - a; int shops = c.Grand ? (int)((l - 4f) / 7.4f) : l > 12f ? (int)((l - 3f) / 7.2f) : 0; const float w = 2.6f, high = 4.4f; float each = shops == 0 ? 0f : l / shops; int no = 1;
            foreach (int s in new[] { -1, 1 })
            {
                k.On(s > 0 ? 0 : 1, zc + s * h); float sx = s > 0 ? 1f : -1f, p = MathF.Min(sx * g * a, sx * g * e), q = MathF.Max(sx * g * a, sx * g * e); var at = Enumerable.Range(0, shops).Select(i => p + (i + 0.5f) * each).ToArray();
                k.Wall(p, q, F, H, at.Select(x => new Hole(x - w, x + w, F, high)), 0f, A.Travertine, A.Travertine); float x0 = p + 0.16f; foreach (float x in at) { Dado(k, x0, x - w - 0.2f, near); x0 = x + w + 0.2f; } Dado(k, x0, q - 0.3f, near); Top(p + 0.36f, q - 0.36f);
                for (int i = 1; i < shops; i++) { float x = p + i * each; b.Box(x - 0.42f, x + 0.42f, 1.45f, H - 1.0f, -0.16f, 0f, A.Travertine, v, wall); if (!near) continue; b.Box(x - 0.34f, x + 0.34f, 2.1f, 3.9f, -0.22f, -0.16f, A.Bronze, 0f, wall); k.Cell(V(x, 2.18f, -0.225f), 0.6f, 1.27f, V(0, 0, -1), A.Screens, (i % 4) / 4f + 0.002f, (i % 4 + 1) / 4f - 0.002f); }
                foreach (float x in at) Shop(k, x, w, high, no++ % 9 + 1);
            }
            // the ceiling with flat lamps, and a board with the next trains
            k.Plan(); void Flat(float x0, float x1, float z0, float z1) { if (x1 - x0 > 0.01f) b.Quad(V(x0, H, z0), V(x1, H, z0), V(x1, H, z1), V(x0, H, z1), V(0, -1, 0), A.Cream); }
            if (!PassLight(c, out float l0, out float l1, out float roof)) Flat(X0(a, e), X1(a, e), zc - h, zc + h);
            else
            {
                float p = X0(l0, l1), q = X1(l0, l1), m = LightHalf - 0.1f, rim = roof - 0.1f /* there the frame of the glass begins */; Flat(X0(a, e), X1(a, e), zc - h, zc - m); Flat(X0(a, e), X1(a, e), zc + m, zc + h); Flat(X0(a, e), p, zc - m, zc + m); Flat(q, X1(a, e), zc - m, zc + m);
                foreach (int s in new[] { -1, 1 }) { b.Quad(V(p, H, zc + s * m), V(q, H, zc + s * m), V(q, rim, zc + s * m), V(p, rim, zc + s * m), V(0, 0, -s), A.Cream); float x = s > 0 ? q : p; b.Quad(V(x, H, zc - m), V(x, H, zc + m), V(x, rim, zc + m), V(x, rim, zc - m), V(-s, 0, 0), A.Cream); }
                if (near) { Frame(b, p - 0.16f, q + 0.16f, zc - m - 0.16f, zc + m + 0.16f, 0.16f, H - 0.10f, H, A.Gold); }
            }
            int rows = Math.Max(1, (int)MathF.Round(l / 5.2f)); for (int i = 0; i < rows; i++) foreach (int s in new[] { -1, 1 })
            {
                float x = g * (a + (i + 0.5f) * l / rows), z = zc + s * 3.2f; b.Box(x - 0.75f, x + 0.75f, H - 0.12f, H, z - 0.75f, z + 0.75f, A.Bronze, near ? 0.02f : 0f, MeshBuilder.Skip.PosY); b.Box(x - 0.64f, x + 0.64f, H - 0.18f, H - 0.12f, z - 0.64f, z + 0.64f, Mat.LedSoft, 0f, MeshBuilder.Skip.PosY); b.Lamp(V(x, H - 0.5f, z), c.Grand ? 2.4f : 1.9f, true);
            }
            if (l < 9f) return; { float x = e - 1.9f, y = H - 2.2f; k.On(inner, g * x, zc); b.Box(-1.75f, 1.75f, y, y + 1.75f, -0.11f, 0.11f, A.Bronze, v); k.Cell(V(0f, y + 0.08f, -0.115f), 3.3f, 1.6f, V(0, 0, -1), A.Led); k.Cell(V(0f, y + 0.08f, 0.115f), 3.3f, 1.6f, V(0, 0, 1), A.Board); foreach (int s in new[] { -1, 1 }) b.Cylinder(V(s * 1.5f, y + 1.75f, 0f), V(s * 1.5f, H, 0f), 0.02f, A.Bronze, -1, 5, false); }
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The classic hall beside the platform (or beside the hall under elevated tracks) on this side is a turned one.</summary>
        public static bool IsTurned(StationSpec s, int side) => s.Dress.Classic != null && s.Dress.Classic.Turn != 0 && (s.Gate && s.Ahead != null && HouseOn(s, side) || s.Flank?.Side == side);

        /// <summary>Where that one stands, seen from the middle of the hall; all of it as high as its floor.</summary>
        public static TurnedPlace Turned(StationSpec s, int side, Alignment line)
        {
            float u, z = 0f, y; if (s.Flank is Flank q) { u = q.Wall; y = s.Floor + 0.02f; } else { Layout.Platform p = side > 0 ? s.Plan.Platforms[s.Plan.Platforms.Length - 1] : s.Plan.Platforms[0]; z = GateAt(s); u = side * (side > 0 ? p.X1 : p.X0) + ClassicAt(s); y = s.PlatformTop; }
            Vector3 At(float x, float along) => line.Map(new Vector3(side * x, y, along)); Vector3 o, d; if (s.Flank != null) { o = At(u, z); d = At(u + 1f, z) - o; } else { Vector3 back = At(u - ClassicAt(s), z); d = At(u - ClassicAt(s) + 1f, z) - back; d.Y = 0f; o = back + Vector3.Normalize(d) * ClassicAt(s); }
            d.Y = 0f; if (s.Flank != null) { o.Y = y; d = s.Flank.Out(d); } return Turned(s.Dress.Classic, side, o, d, At(u, z + 1f) - At(u, z));
        }
        public static TurnedPlace Turned(ClassicForm c, int side, Vector3 gate, Vector3 out1, Vector3 on) { out1.Y = on.Y = 0f; return new TurnedPlace(c, side, gate, Vector3.Normalize(out1), on); }
    }

    public sealed partial class Walkways
    {
        readonly TurnedPlace _turned;

        /// <summary>The lot before the columns, as EndSquare; near: where the square begins there.</summary>
        void TurnedSquare(float near, bool lot)
        {
            const float inset = 0.3f; float x = LotWidth * 4f - inset, z = LotDepth * 4f; near = MathF.Max(near, -z) + inset; Squares.Add(new[] { new Vector3(-x, 0f, near), new Vector3(-x, 0f, z - inset), new Vector3(x, 0f, z - inset), new Vector3(x, 0f, near) });
            Vector3 a = new Vector3(0f, 0f, z - 1.5f), d = new Vector3(0f, 0f, z); Paths.Add(new Ground { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, Level = lot }); if (lot) foreach (float at in new[] { -2.5f, 2.5f }) Doors.Add(new Place { P = new Vector3(at, 0f, z - 1f), Heading = 0f });
        }

        /// <summary>The same beside the hall under elevated tracks: from the gates' place there (node "gate" at "to") through the lobby.</summary>
        void TurnedFlank(StationSpec s, int gate, Vector3 to)
        {
            ClassicForm c = s.Dress.Classic; Flank q = s.Flank; int lobby = Node(), wall = Node(); Vector3 at = M(q.Side * (Viaduct.HallX(s.Plan) + 0.9f), s.Floor - _line.Rise(Well.GateZ), Well.GateZ), door = ToBuilding(_turned.At(c.GateEnd * (c.Half + 0.6f), c.GateMid)); door.Y = at.Y;
            void Go(int from, int to2, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to2 }); Go(gate, lobby, M(to.X, to.Y, to.Z), at); Go(lobby, wall, at, door); ByTurned(s, q.Side, wall, door, 0f, true);
        }

        /// <summary>The way from the gates to the lot, and that.</summary>
        void ByTurned(StationSpec s, int side, int gate, Vector3 before, float steps, bool lot)
        {
            ClassicForm c = s.Dress.Classic; TurnedPlace t = _turned ?? throw new ArgumentException("no turned hall"); float foot = -c.Porch - 0.2f - steps; ThroughTurned(c, (x, z) => ToBuilding(t.At(x, z)), gate, before, 0f, foot); TurnedSquare(c.LotZ - foot, lot);
        }

        /// <summary>
        /// From the wall with the gates of a turned hall to the street: through the passage behind them, on both sides round what stands in the hall there, past the desk in the great
        /// hall, out between the columns and onto the lot. gate: a node before the gates.
        /// </summary>
        void ThroughTurned(ClassicForm c, Func<float, float, Vector3> at, int gate, Vector3 before, float ground, float foot)
        {
            void Go(int from, int to, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to }); _hall = at;
            int g = c.GateEnd, hall = Node(), front = Node(), top = Node(), bottom = Node(); float S = (c.Bays - 7) * 3.1f, z = c.GateMid, x = c.Grand ? ClassicHall.RoomHalf : 25f + S; Vector3 mouth = at(g * (x + 0.6f), z), door = at(0f, c.WayIn), sill = at(0f, -c.Porch); Go(gate, hall, before, mouth);
            void By(int from, int to, params Vector3[] p) { for (int i = 1; i < p.Length; i++) { int n = i + 1 == p.Length ? to : Node(); Go(from, n, p[i - 1], p[i]); from = n; } }
            if (c.Grand)
            {
                // between the benches, on both sides of the desk
                By(front, hall, door, at(g * 4.2f, z - 9f), mouth); By(front, hall, door, at(-g * 4.2f, z - 6f), at(-g * 4.2f, z + 5f), at(0f, z + 7f), mouth);
            }
            else { By(front, hall, door, at(g * (x - 5.6f), 11f), mouth); By(front, hall, door, at(g * 4.2f, 16.75f), at(g * 7.2f, 22.5f), at(g * (x - 5.6f), 22.5f), mouth); }
            Go(front, top, door, sill); Vector3 low = at(0f, foot), end = at(0f, MathF.Min(foot - 1.2f, -c.Porch - ClassicForm.ToLot - 2f)); low.Y = end.Y = ground; if (foot > -c.Porch - 0.5f) { Go(top, bottom, sill, end); return; } Go(top, bottom, sill, low); Go(bottom, Node(), low, end);
        }
    }
}
