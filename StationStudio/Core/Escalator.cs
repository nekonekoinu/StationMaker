using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The moving steps of one escalator. The model has everything around them; the steps themselves are drawn every frame by whoever shows the
    /// station (the mod in the game, the preview for pictures), from the points here, which are in the model's frame.
    /// </summary>
    public sealed class Belt
    {
        /// <summary>How long a step is, how fast it goes and how far its front reaches down, in metres and seconds; the points are "Every" metres apart, all measured level.</summary>
        public const float Pitch = 0.40f, Speed = 0.5f, Front = 0.27f, Every = 0.1f;

        /// <summary>The middle of a step's upper side as it runs, and from there to its right-hand end.</summary>
        public Vector3[] Middle, Side;
        /// <summary>The steps go from the last point to the first.</summary>
        public bool Back;

        /// <summary>Where the first step begins and the last one ends nobody sees them.</summary>
        public int Steps => (Middle.Length - 1) / 4;

        /// <summary>One step. "moved": 0 to 1, how much of a step's length the belt has gone since it last looked the same.</summary>
        public void Step(int number, float moved, out Vector3 middle, out Vector3 side, out Vector3 ahead)
        {
            float at = Math.Clamp((number + (Back ? 1f - moved : moved)) * 4f, 0f, Middle.Length - 1.001f); int i = (int)at; float f = at - i;
            middle = Vector3.Lerp(Middle[i], Middle[i + 1], f); side = Vector3.Lerp(Side[i], Side[i + 1], f);
            Vector3 d = Middle[i + 1] - Middle[i]; d.Y = 0f; ahead = Vector3.Normalize(d) * (Pitch / 2f);
        }

        /// <summary>The four corners of each face of a step that can be seen, in order, with the face's normal: its top, and its front towards either end.</summary>
        public static readonly (Vector3 Normal, Vector3 A, Vector3 B, Vector3 C, Vector3 D)[] Faces =       // x: side, y: up, z: ahead; -1 to 1, the top is y = 0, the foot of a front y = -1
        {
            (new Vector3(0, 1, 0), new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(1, 0, 1), new Vector3(-1, 0, 1)),
            (new Vector3(0, 0, 1), new Vector3(1, -1, 1), new Vector3(-1, -1, 1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)),
            (new Vector3(0, 0, -1), new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1)),
        };

        public Belt Moved(Func<Vector3, Vector3> to)
        {
            var r = new Belt { Back = Back, Middle = Array.ConvertAll(Middle, p => to(p)), Side = new Vector3[Side.Length] };
            for (int i = 0; i < r.Side.Length; i++) r.Side[i] = to(Middle[i] + Side[i]) - r.Middle[i]; return r;
        }
    }

    public static partial class ModernStation
    {
        /// <summary>Put the steps into the model, standing still: for pictures and checks, and where nothing can draw them.</summary>
        public static bool StillSteps;

        /// <summary>Which half of a stair is an escalator (-1: the one with the lower x in the frame set, 1: the other, 0: none), and does it go up?</summary>
        struct Moving { public int Side; public bool Up; }

        const float EscalatorWidth = 1.15f, EscalatorRise = 3f;

        /// <summary>Has the station stairs that can have an escalator: not folded ones inside a hall, and not those of small stations; but those down to the platforms of a track below.</summary>
        public static bool CanMove(StationShape s) => s.Cross != null && s.Cross.Stairs.Length > 0 || s.Front != 0 && s.Sections.Exists(o => !o.Gate && !o.Bare && !o.Spec.Head && (!(o.Elevated && s.Inside) || o.Spec.Rising != null));

        /// <summary>For a stair that people go up in the direction "up" along the track. They keep to one side by themselves (the game's people do, as cars do), so it is on that side for those it carries. end: the end of the stair farther from the middle.</summary>
        static Moving Mover(MeshBuilder b, StationSpec s, int up, bool goesUp, float rise, float end)
        {
            if (s.Dress.Moving == 0 || s.Halt || rise < EscalatorRise) return default; if ((b.Place(P(0.5f, 0, end)) - b.Place(P(-0.5f, 0, end))).Length() < 0.75f) return default;     // the platform gets narrower there, and the stair with it
            int heading = goesUp ? up : -up;
            return new Moving { Up = goesUp, Side = -heading * s.Dress.Moving * (b.X.M11 < 0f ? -1 : 1) };
        }

        /// <summary>
        /// Along one side of a stair, level where the stair has its landing (such escalators are made for old stairs in stations). x: the stair's
        /// wall on that side, "line": the corners of the stair's slope, t and height, either way up. forward: the steps go along the line.
        /// </summary>
        /// <param name="slope">Of the floor at its upper end, where that is not level in the frame set.</param>
        static void Escalator(MeshBuilder b, float x, int side, IReadOnlyList<Vector2> line, Func<float, float> Z, bool forward, float slope = 0f)
        {
            float t0 = line[0].X, t1 = line[line.Count - 1].X; int d = -side;       // d: from the wall inwards
            float Flat(float t) { if (t <= t0) return line[0].Y; for (int i = 1; i < line.Count; i++) if (t <= line[i].X) return line[i].X - line[i - 1].X < 1e-4f ? line[i].Y : line[i - 1].Y + (line[i].Y - line[i - 1].Y) * (t - line[i - 1].X) / (line[i].X - line[i - 1].X); return line[line.Count - 1].Y; }
            float Y(float t) { float sum = 0f; for (int i = -2; i <= 2; i++) sum += Flat(t + i * 0.2f); return sum / 5f - 0.025f; }      // round at the corners; under the floor at both ends
            float a = x + d * 0.05f, inner = x + d * EscalatorWidth, s0 = a + d * 0.13f, s1 = inner - d * 0.13f, lo = MathF.Min(s0, s1), hi = MathF.Max(s0, s1);
            // what the steps run over; from far away it is all there is
            var ts = new List<float> { t0 }; foreach (Vector2 q in line) foreach (float o in new[] { -0.4f, 0f, 0.4f }) { float t = q.X + o; if (t > ts[ts.Count - 1] + 0.05f && t < t1 - 0.05f) ts.Add(t); } ts.Add(t1);
            for (int i = 1; i < ts.Count; i++) b.Quad(P(lo, Y(ts[i - 1]) - 0.14f, Z(ts[i - 1])), P(hi, Y(ts[i - 1]) - 0.14f, Z(ts[i - 1])), P(hi, Y(ts[i]) - 0.14f, Z(ts[i])), P(lo, Y(ts[i]) - 0.14f, Z(ts[i])), Vector3.UnitY, Mat.NosingDark);
            const float over = 0.45f; var full = new List<float>(ts); full.Insert(0, t0 - over); full.Add(t1 + over);
            foreach (float e in new[] { a, inner - d * 0.13f })
            {
                float e0 = MathF.Min(e, e + d * 0.13f), e1 = e0 + 0.13f, m = (e0 + e1) / 2f; var deck = new List<Vector2>();
                foreach (float t in full) deck.Add(Q(Z(t), Y(t) + 0.13f)); for (int i = full.Count - 1; i >= 0; i--) deck.Add(Q(Z(full[i]), Y(full[i]) - 0.30f));
                b.Extrude(deck, e0, e1, true, Mat.Stainless); if (b.Lod > 1) continue;
                for (int i = 1; i < full.Count; i++) b.Quad(P(m, Y(full[i - 1]) + 0.13f, Z(full[i - 1])), P(m, Y(full[i]) + 0.13f, Z(full[i])), P(m, Y(full[i]) + 0.86f, Z(full[i])), P(m, Y(full[i - 1]) + 0.86f, Z(full[i - 1])), P(d, 0, 0), Mat.Glass);
                var rail = new List<Vector3>();
                foreach (var (o, h) in new[] { (0.02f, 0.40f), (0.14f, 0.46f), (0.21f, 0.60f), (0.19f, 0.76f), (0.10f, 0.87f) }) rail.Add(P(m, Y(t0) + h, Z(t0 - over - o)));
                foreach (float t in full) rail.Add(P(m, Y(t) + 0.90f, Z(t))); int n = rail.Count;
                foreach (var (o, h) in new[] { (0.10f, 0.87f), (0.19f, 0.76f), (0.21f, 0.60f), (0.14f, 0.46f), (0.02f, 0.40f) }) rail.Add(P(m, Y(t1) + h, Z(t1 + over + o)));
                b.Tube(rail, 0.032f, Mat.Rubber, 8);
            }
            // the plates people step on and off, with the comb
            foreach (var (from, to, comb) in new[] { (t0 - 0.95f, t0 + 0.02f, t0 - 0.02f), (t1 - 0.02f, t1 + 0.95f, t1 + 0.02f) })
            {
                float y = from < t0 ? line[0].Y : line[line.Count - 1].Y; if (slope != 0f && from > t0) { float y1 = y + 0.012f + 0.95f * slope; b.Quad(P(lo, y + 0.012f, Z(from)), P(hi, y + 0.012f, Z(from)), P(hi, y1, Z(to)), P(lo, y1, Z(to)), Vector3.UnitY, Mat.Stainless); } else b.Box(lo, hi, y - 0.02f, y + 0.012f, Z(from), Z(to), Mat.Stainless);
                b.Box(lo + 0.004f, hi - 0.004f, y, y + 0.016f, Z(comb - 0.044f), Z(comb + 0.044f), Mat.WhiteLine);
            }
            if (b.Lod > 0) return;
            float begin = t0 - 0.35f; int steps = (int)MathF.Ceiling((t1 + 0.35f - begin) / Belt.Pitch), count = steps * 4 + 1; var belt = new Belt { Middle = new Vector3[count], Side = new Vector3[count], Back = !forward };
            for (int i = 0; i < count; i++) { float t = begin + i * Belt.Every; Vector3 mid = P((lo + hi) / 2f, Y(t), Z(t)); belt.Middle[i] = b.Place(mid); belt.Side[i] = b.Place(mid + P((hi - lo) / 2f - 0.012f, 0, 0)) - belt.Middle[i]; }
            b.Mesh.Belts.Add(belt); if (StillSteps) Still(b.Mesh, belt, 0.3f);
        }

        /// <summary>The steps as they are at one moment, added to a mesh.</summary>
        public static void Still(Mesh m, Belt belt, float moved)
        {
            for (int k = 0; k < belt.Steps; k++)
            {
                belt.Step(k, moved, out Vector3 mid, out Vector3 side, out Vector3 ahead); Vector3 At(Vector3 c) => mid + side * c.X + new Vector3(0f, Belt.Front * c.Y, 0f) + ahead * c.Z;
                for (int f = 0; f < Belt.Faces.Length; f++)
                {
                    var (n, a, b, c, d) = Belt.Faces[f]; Vector3 normal = f == 0 ? Vector3.UnitY : Vector3.Normalize(ahead) * n.Z; float w = side.Length() * 2f;
                    Vtx V(Vector3 q) => new Vtx { P = At(q), N = normal, UV = new Vector2(q.X * w / 2f, f == 0 ? q.Z * 0.2f : q.Y * Belt.Front) };
                    void Tri(Vector3 p, Vector3 q, Vector3 r) { Vtx vp = V(p), vq = V(q), vr = V(r); if (Vector3.Dot(Vector3.Cross(vq.P - vp.P, vr.P - vp.P), normal) < 0f) (vq, vr) = (vr, vq); m.V.Add(vp); m.V.Add(vq); m.V.Add(vr); m.M.Add(f == 0 ? Mat.StairTread : Mat.NosingDark); }
                    Tri(a, b, c); Tri(a, c, d);
                }
            }
        }
    }
}
