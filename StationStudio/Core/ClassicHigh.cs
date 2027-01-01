using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    public sealed partial class StationSpec
    {
        Flank _flank;
        /// <summary>The classic hall beside elevated tracks; null = there is none.</summary>
        public Flank Flank => Dress.Classic == null || !Elevated || !Inside || Gate || Bare || Raised || Toward != 0 || Over != null || Guest != null ? null : _flank ??= new Flank(this);
        /// <summary>By how much the square of this side is farther out than the plan says, behind that hall.</summary>
        public float Aside(int side) => Flank is Flank f && f.Side == side ? f.Aside : 0f;
    }

    /// <summary>
    /// A classic hall in front of the hall under elevated tracks, on the side of the way in, as high as the street. It is straight; a lobby joins it to
    /// the hall under the tracks, from where the stairs go up. Where the track bends towards it, it stands farther off.
    /// </summary>
    public sealed class Flank
    {
        public readonly ClassicForm Form; public readonly int Side;
        /// <summary>From the middle of the tracks to its back wall, where the lobby is; how much farther out that puts the square.</summary>
        public readonly float Wall, Aside;
        /// <summary>By how much it is turned about the middle of its gates, see StationSpec.Skew; and a level direction of the track turned like that.</summary>
        public readonly float Skew;
        public Vector3 Out(Vector3 d) => Skew == 0f ? d : Vector3.Transform(d, Matrix4x4.CreateRotationY(Skew));
        /// <summary>How deep the lobby is at least, and half of its width along the track.</summary>
        public const float Lobby = 3.2f, Half = 9.1f;

        public Flank(StationSpec s)
        {
            Form = s.Dress.Classic; Side = s.Front; float off = Off(Form, s.Line, s.Plan, Side); if (float.IsNaN(off)) off = Ahead.MostOff;      // the player does not get there
            if (Form.Turn != 0 && s.Skew != 0f) { Skew = s.Skew; off += MathF.Max(0f, (Form.GateMid + Form.Porch) * MathF.Sin(MathF.Abs(Skew)) - 1.8f) /* one end of it comes nearer to the tracks */; }
            Wall = Viaduct.HallX(s.Plan) + Lobby + MathF.Ceiling(off * 10f - 0.05f) / 10f; Aside = MathF.Round((Wall + Form.Across + 1.2f - s.Plan.SquareX0) * 10f) / 10f;
        }

        /// <summary>Places all over it, 1.5 m apart, as the track's own; their height means nothing.</summary>
        /// <param name="rear">its back is right at another platform: without that edge of it</param>
        public IEnumerable<Vector3> Places(Alignment line, bool rear = false)
        {
            Vector3 o = line.Map(new Vector3(Side * Wall, 0f, 0f)), d = line.Map(new Vector3(Side * (Wall + 1f), 0f, 0f)) - o; d.Y = 0f; d = Out(Vector3.Normalize(d)); var along = new Vector3(-d.Z, 0f, d.X); float half = Form.Half + 0.5f;
            if (Form.Turn != 0)
            {
                TurnedPlace t = ModernStation.Turned(Form, Side, o, d, line.Map(new Vector3(Side * Wall, 0f, 1f)) - o); for (float x = -half; x <= half; x += 1.5f) for (float z = -Form.Porch; z <= Form.Back + (rear ? -2.2f : 0.5f); z += 1.5f) yield return t.At(x, z);
                for (float x = -Half; x <= Half; x += 1.5f) for (float y = -Lobby; y < 0f; y += 1.5f) yield return o + d * y + along * x;
                for (float x = -8f; x <= 8f; x += 1.6f) for (float z = -4f; z <= 4f; z += 1.6f) yield return t.At(x, Form.LotZ + z); yield break;
            }
            for (float x = -half; x <= half; x += 1.5f) for (float y = MathF.Abs(x) < Half ? -Lobby : 0f; y <= Form.Deep; y += 1.5f) yield return o + d * y + along * x;
        }

        /// <summary>How much farther off it has to be on this side for a bend of the track; NaN = that is too sharp for one this long.</summary>
        public static float Off(ClassicForm form, Alignment line, Layout plan, int side) => form.Needs(line, plan, side, 0f);
    }

    static partial class ClassicHall
    {
        /// <summary>One opening of a wall of stone: its middle and half its width; whether one can go through it, or it is only a niche.</summary>
        public readonly struct Bay { public readonly float At, Half; public readonly bool Open, Blind; public Bay(float at, float half, bool open, bool blind = false) { At = at; Half = half; Open = open; Blind = blind; } }

        /// <summary>
        /// A wall of stone with round-headed openings, windows or ways through, seen from outside and from within. to, off: its outer face, as in ClassicKit.On;
        /// a, d: along it, in that frame; y0, y1: from the floor to the ceiling, down: its foot.
        /// </summary>
        public static void Arcade(ClassicKit k, int to, float off, float a, float d, float down, float y0, float y1, List<Bay> bays)
        {
            MeshBuilder b = k.B; const float thick = 0.5f; bays.Sort((p, q) => p.At.CompareTo(q.At)); float crown = MathF.Min(y1 - 0.36f, y0 + 4.35f); int back = to ^ 1; float inner = to == 0 || to == 3 ? off + thick : off - thick;
            for (int i = 0; i < bays.Count; i++)
            {
                Bay w = bays[i]; float x0 = i == 0 ? a : (bays[i - 1].At + bays[i - 1].Half + w.At - w.Half) / 2f, x1 = i + 1 == bays.Count ? d : (w.At + w.Half + bays[i + 1].At - bays[i + 1].Half) / 2f, rise = MathF.Min(w.Half, (crown - y0) * 0.42f), spring = crown - rise, sill = y0 + 0.75f;
                k.On(to, off); ArchWall(k, x0, x1, down, y1 + 0.02f, w.At, w.Half, spring, rise, thick, A.Block, false);
                if (!k.Far) { k.On(back, inner); ArchWall(k, -x1, -x0, y0, y1 + 0.02f, -w.At, w.Half, spring, rise, thick, A.Travertine, true); }
                if (w.Blind) { k.On(to, off); b.Quad(V(w.At - w.Half - 0.02f, down, 0.12f), V(w.At + w.Half + 0.02f, down, 0.12f), V(w.At + w.Half + 0.02f, crown + 0.02f, 0.12f), V(w.At - w.Half - 0.02f, crown + 0.02f, 0.12f), V(0, 0, -1), A.Block); if (!k.Far) { k.On(back, inner); b.Quad(V(-w.At - w.Half - 0.02f, y0, 0.16f), V(-w.At + w.Half + 0.02f, y0, 0.16f), V(-w.At + w.Half + 0.02f, crown + 0.02f, 0.16f), V(-w.At - w.Half - 0.02f, crown + 0.02f, 0.16f), V(0, 0, -1), A.Travertine); } continue; }
                if (w.Open) continue; k.On(to, off); b.Box(w.At - w.Half, w.At + w.Half, down, sill, 0.10f, thick - 0.02f, A.Stone, 0f, MeshBuilder.Skip.NegY); k.On(to, to == 0 || to == 3 ? off + 0.27f : off - 0.27f); k.Window(w.At - w.Half, w.At + w.Half, sill, spring, 2, k.Near ? 2 : 1, 4, true, true); Fan(k, w.At, w.Half, spring, rise, 0f);
                if (k.Far) b.Quad(V(w.At - w.Half, spring, 0f), V(w.At + w.Half, spring, 0f), V(w.At + w.Half, crown, 0f), V(w.At - w.Half, crown, 0f), V(0, 0, -1), Mat.PaneLit);
            }
        }

        /// <summary>The same, with one near enough to the gates that it can be the way in; NaN = there are none on this side.</summary>
        public static List<Bay> Round(float a, float d, bool odd, float gate)
        {
            List<Bay> r = Evenly(a, d, odd); const float wide = 2.35f; if (float.IsNaN(gate) || r.Exists(o => MathF.Abs(o.At - gate) < 1.2f)) return r;
            r.Clear(); if (gate - wide - a > 2.4f) r.AddRange(Evenly(a, gate - wide)); r.Add(new Bay(gate, 1.75f, false)); if (d - gate - wide > 2.4f) r.AddRange(Evenly(gate + wide, d)); return r;
        }

        /// <summary>Openings as evenly as they go from a to d, about 4.6 m apart; odd: one is in the middle.</summary>
        public static List<Bay> Evenly(float a, float d, bool odd = false)
        {
            int n = Math.Max(1, (int)MathF.Round((d - a) / 4.6f)); if (odd && n % 2 == 0) n--; float w = (d - a) / n; var r = new List<Bay>(); for (int i = 0; i < n; i++) { float at = a + (i + 0.5f) * w; r.Add(new Bay(at, MathF.Min(1.75f, w / 2f - 0.45f), false)); } return r;
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The walls of the hall under elevated tracks, of stone. y: up to where, on each side.</summary>
        static void StoneWalls(MeshBuilder b, StationSpec s, float X, float Z, float y1, Func<int, float> side, float gate, Func<int, bool> keep)
        {
            float f = s.Floor + 0.02f; var k = new ClassicKit(b, Matrix4x4.Identity); Flank q = s.Flank; float down = f - 0.9f;
            foreach (int g in new[] { -1, 1 })
            {
                bool hall = q != null && q.Side == g, exit = s.Exit(g); var bays = new List<ClassicHall.Bay>(); float sign = g > 0 ? 1f : -1f;       // to the left the wall's own x runs against the track
                foreach (ClassicHall.Bay o in ClassicHall.Round(-Z, Z, !s.Inside, hall || exit ? gate : float.NaN)) { bool into = hall && MathF.Abs(o.At) < Flank.Half - 1.6f, door = !hall && exit && MathF.Abs(o.At - gate) < 1.2f; bays.Add(new ClassicHall.Bay(sign * (door ? gate : o.At), door ? 1.9f : o.Half, into || door)); }
                ClassicHall.Arcade(k, g > 0 ? 2 : 3, g * X, -Z, Z, down, f, side(g), bays);
                if (keep(g)) continue; var ends = ClassicHall.Evenly(-X + 0.5f, X - 0.5f); if (PierBehind(s, g) is (float L, float R) pier) for (int i = 0; i < ends.Count; i++) { ClassicHall.Bay o = ends[i]; float x = o.At * (g > 0 ? -1f : 1f); if (x + o.Half > pier.L - 0.4f && x - o.Half < pier.R + 0.4f) ends[i] = new ClassicHall.Bay(o.At, o.Half, false, true); }
                ClassicHall.Arcade(k, g > 0 ? 1 : 0, g * Z, -X + 0.5f, X - 0.5f, down, f, y1, ends);
            }
            b.X = Matrix4x4.Identity;
        }

        /// <summary>A pillar of stone under a viaduct.</summary>
        static void StonePillar(MeshBuilder b, float x, float z, float f, float top)
        {
            bool near = b.Lod == 0; b.Box(x - 0.36f, x + 0.36f, f, top, z - 0.36f, z + 0.36f, A.Travertine, near ? 0.04f : 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); if (b.Lod == 2) return; b.Box(x - 0.45f, x + 0.45f, f, f + 0.55f, z - 0.45f, z + 0.45f, A.Stone, near ? 0.03f : 0f, MeshBuilder.Skip.NegY);
            b.Box(x - 0.42f, x + 0.42f, f + 0.62f, f + 0.70f, z - 0.42f, z + 0.42f, A.Bronze);
        }

        /// <summary>The great hall itself with the lobby. eave: the underside of the roof of the hall under the tracks, on this side.</summary>
        static void FlankHall(MeshBuilder b, StationSpec s, float eave)
        {
            Flank q = s.Flank; ClassicForm c = q.Form; const float F = ClassicKit.Floor, K = Flank.Half; float wall = c.Back; bool near = b.Lod == 0, far = b.Lod == 2; float f = s.Floor + 0.02f, X = Viaduct.HallX(s.Plan); int g = q.Side; bool level = b.Level; b.X = Matrix4x4.Identity; b.Level = true;
            // its own right, up, and away from the street
            Vector3 back = b.Place(P(g * q.Wall, f, 0f)), d = b.Place(P(g * (q.Wall + 1f), f, 0f)) - back; d.Y = 0f; d = q.Out(Vector3.Normalize(d)); Vector3 right = Vector3.Cross(Vector3.UnitY, -d), zero = back + d * wall - new Vector3(0f, F, 0f);
            var place = new Matrix4x4(right.X, 0f, right.Z, 0f, 0f, 1f, 0f, 0f, -d.X, 0f, -d.Z, 0f, zero.X, zero.Y, zero.Z, 1f); Matrix4x4.Invert(place, out Matrix4x4 plan);
            // the wall of the hall under the tracks, seen from there
            var edge = new List<Vector3>(); for (float z = -K - 2f; z <= K + 2f; z += 1f) edge.Add(Vector3.Transform(b.Place(P(g * X, f, z)), plan)); edge.Sort((p, r) => p.X.CompareTo(r.X));
            float Edge(float x) { int i = 1; while (i < edge.Count - 1 && edge[i].X < x) i++; Vector3 p = edge[i - 1], r = edge[i]; return p.Z + (r.Z - p.Z) * Math.Clamp((x - p.X) / (r.X - p.X), 0f, 1f); }
            b.Free(place); var k = c.Turn != 0 ? new ClassicKit(b, TurnedAt(c, wall) * place) { Gated = _ => false, Open = true, Rear = s.Cross?.AtBack } : new ClassicKit(b, place) { Gated = x => MathF.Abs(x) < 7f }; ClassicHall.Shell(k, c, F - 0.02f); ClassicHall.Room(k, c, _ => 0); ClassicFront(k, s, c, 0f); if (c.Turn != 0) k = new ClassicKit(b, place);

            // ---- the lobby
            const float yc = F + 4.75f, yr = yc + 0.42f, T = 0.4f; float soffit = eave - f + F; bool under = soffit < yr + 0.15f /* the eaves reach over it */; float cut = under ? 0.98f : 0f; k.Plan(); int n = far ? 2 : 6;
            for (int i = 0; i < n; i++)
            {
                float x0 = -K + 2f * K * i / n, x1 = -K + 2f * K * (i + 1) / n, e0 = Edge(x0), e1 = Edge(x1); b.UVOrigin = new Vector2(-3.1f, wall); b.Quad(P(x0, F, wall), P(x1, F, wall), P(x1, F, e1 + 0.02f), P(x0, F, e0 + 0.02f), Vector3.UnitY, A.Marble); b.UVOrigin = Vector2.Zero;
                b.Quad(P(x0, yc, wall), P(x1, yc, wall), P(x1, yc, e1 - cut), P(x0, yc, e0 - cut), -Vector3.UnitY, A.Cream); b.Quad(P(x0, yr, wall), P(x1, yr, wall), P(x1, yr, e1 - cut), P(x0, yr, e0 - cut), Vector3.UnitY, Mat.Concrete);
                if (!under) continue; float lo = MathF.Min(soffit, yc), hi = MathF.Max(yr, soffit) + 0.12f; foreach (var (z, to) in new[] { (-0.02f, 1f), (-0.12f, -1f) }) b.Quad(P(x0, lo, e0 - cut + z), P(x1, lo, e1 - cut + z), P(x1, hi, e1 - cut + z), P(x0, hi, e0 - cut + z), new Vector3(0f, 0f, to), A.Stone); b.Quad(P(x0, hi, e0 - cut - 0.12f), P(x1, hi, e1 - cut - 0.12f), P(x1, hi, e1 - cut - 0.02f), P(x0, hi, e0 - cut - 0.02f), Vector3.UnitY, A.Stone); if (lo < yc) b.Quad(P(x0, lo, e0 - cut - 0.12f), P(x1, lo, e1 - cut - 0.12f), P(x1, lo, e1 - cut - 0.02f), P(x0, lo, e0 - cut - 0.02f), -Vector3.UnitY, A.Stone);
            }
            foreach (int o in new[] { -1, 1 })
            {
                // at both ends a wall, with a window where it is long enough
                float end = Edge(o * K) - 0.01f, x0 = MathF.Min(o * K, o * (K - T)), x1 = x0 + T, lo = F + 1.1f, hi = F + 4.0f, w0 = wall + 0.7f, w1 = end - 0.7f; k.Plan();
                if (w1 - w0 < 0.9f || far) b.Box(x0, x1, F - 0.9f, yr + 0.35f, wall, end, A.Block, 0f, MeshBuilder.Skip.NegY);
                else
                {
                    b.Box(x0, x1, F - 0.9f, lo, wall, end, A.Block, 0f, MeshBuilder.Skip.NegY); b.Box(x0, x1, hi, yr + 0.35f, wall, end, A.Block); b.Box(x0, x1, lo, hi, wall, w0, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); b.Box(x0, x1, lo, hi, w1, end, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
                    k.On(2, o * (K - T / 2f)); k.Window(w0, w1, lo, hi, 1, 2, 4, true, true); k.Plan();
                }
                b.Box(MathF.Min(o * (K - T - 0.03f), o * (K + 0.07f)), MathF.Max(o * (K - T - 0.03f), o * (K + 0.07f)), yr + 0.35f, yr + 0.45f, wall, end, A.Stone, 0f);
            }
            if (!far) foreach (float x in new[] { -6.2f, 0f, 6.2f }) { float z = (wall + Edge(x)) / 2f; b.Box(x - 0.45f, x + 0.45f, yc - 0.10f, yc, z - 0.45f, z + 0.45f, A.Bronze, near ? 0.02f : 0f); b.Box(x - 0.37f, x + 0.37f, yc - 0.16f, yc - 0.10f, z - 0.37f, z + 0.37f, Mat.LedSoft); b.Lamp(P(x, yc - 0.4f, z), 1.6f, true); }
            b.Bound(Matrix4x4.Identity); b.Level = level;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the street through the great hall and its lobby to the gates' place in the hall under the tracks: node "gate" at "to".</summary>
        void ThroughFlank(StationSpec s, int gate, Vector3 to)
        {
            if (s.Dress.Classic.Turn != 0) { TurnedFlank(s, gate, to); return; }
            Flank q = s.Flank; int side = q.Side; float y = s.Floor, X0 = Viaduct.HallX(s.Plan) + 0.9f; Vector3 On(float x, float z) => M(side * x, y - _line.Rise(z), z);
            Vector3 o = On(q.Wall, 0f), d = On(q.Wall + 1f, 0f) - o; d.Y = 0f; d = Vector3.Normalize(d); Vector3 aside = Vector3.Cross(Vector3.UnitY, d); if (Vector3.Dot(aside, On(q.Wall, 1f) - o) < 0f) aside = -aside;
            Vector3 X(float z, float x = 0f) => o + d * (q.Form.Back - z) + aside * x;       // z as in the drawings of the hall
            Vector3 right = Vector3.Cross(Vector3.UnitY, -d); _hall = (x, z) => o + d * (q.Form.Back - z) + right * x;
            void Go(int from, int to2, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to2 });
            int street = Node(), top = Node(), two = Node(), one = Node(), lobby = Node(); Vector3 p = X(q.Form.WayOut), r = X(q.Form.WayIn), sill = X(-q.Form.Porch), at = On(X0, Well.GateZ), out1 = On(s.Plan.SquareX0 + q.Aside + 0.9f, 0f); Go(street, top, out1, sill); Go(top, two, sill, r);
            foreach (int g in new[] { -1, 1 }) { int beside = Node(); Vector3 m = X(q.Form.WayMid, g * 4.2f); Go(two, beside, r, m); Go(beside, one, m, p); }
            int door = Node(); Go(one, door, p, X(q.Form.Back + 2.1f)); Go(door, lobby, X(q.Form.Back + 2.1f), at); Go(lobby, gate, at, M(to.X, to.Y, to.Z));
        }
    }
}
