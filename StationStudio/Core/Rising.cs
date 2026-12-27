using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Two escalators beside each other, one up and one down, that go in one piece from the floor of the hall under the tracks up to a platform, however high
    /// that is: they are as steep everywhere, a higher platform only makes them longer. They begin beside the gates and run along the track towards the end of the hall.
    /// People walk here, so none of it may change once stations of this kind are in a save. Heights are level.
    /// </summary>
    public sealed class Rising
    {
        /// <summary>Where they begin, from the middle of the hall; where people cross under the tracks before that; half the width of both, as that of a stair in a shaft.</summary>
        public const float UsualFoot = 11.3f, Before = 1.4f, Half = Well.Half;
        /// <summary>30 degrees; room over the head.</summary>
        public const float Slope = 0.57735f, Head = 2.15f;

        public readonly float Foot, Low, High, Top;
        /// <summary>From here on the platform is open over them.</summary>
        public readonly float Open;
        public float Row => Foot - Before;
        public float Y(float z) => z <= Foot ? Low : z >= Top ? High : Low + (z - Foot) * (High - Low) / (Top - Foot);

        public Rising(StationSpec s, float foot)
        {
            Foot = foot; Low = s.Floor; float z = foot + 15f; for (int i = 0; i < 12; i++) z = foot + (s.PlatformTop + s.Line.Rise(z) - Low) / Slope;     // how high the platform is depends on where they arrive
            Top = z; High = s.PlatformTop + s.Line.Rise(z); Open = Top; while (Open > Foot + 0.1f && Viaduct.Under + s.Line.Rise(Open) - Y(Open) < Head) Open -= 0.1f;
        }

        /// <summary>Those of a station, or null: they would not end inside the hall.</summary>
        public static Rising Make(StationSpec s, float foot) { if (!s.Elevated || !s.Inside || s.Bare || s.Over != null || s.Cross != null) return null; var r = new Rising(s, foot); return r.High - r.Low >= 3f && r.Top <= Viaduct.End(s.Extra) - (s.Toward > 0 ? EndDoor.ToAisle + 1f : 1.8f) ? r : null; }

        /// <summary>0: they do not fit into every hall of this station; 1: a stair further out is in their way; 2: all is well.</summary>
        static int Suits(StationShape shape)
        {
            int best = 0; bool clear = true;
            foreach (StationShape.Section o in shape.Sections)
            {
                StationSpec s = o.Spec; if (!s.Elevated || s.Bare || s.Gate) continue; if (!(s.Rising is Rising r)) return 0; best = 1; foreach (Well w in Well.All(s)) if (w.At > 0f && w.Z(w.Far) - 0.6f < r.Top + 2.2f) clear = false;
            }
            return best == 1 && clear ? 2 : best;
        }

        /// <summary>The station with such escalators and as many stairs further out as there is room for; else, or without moving, with those stairs alone. possible: is there room for the escalators?</summary>
        public static StationShape Best(Func<float[], float?, StationShape> make, float extra, bool moving, out bool possible)
        {
            float[] usual = Well.Further(extra); possible = false; if (extra < 7.5f) return make(usual, null);
            var ways = new List<float[]> { usual }; if (usual != null) { for (int k = 1; k <= 8; k++) { float at = usual[0] + 7.3f * k; if (Well.Room(extra, at)) ways.Add(new[] { at, usual[1] }); } ways.Add(new[] { usual[1] }); }
            foreach (float[] w in ways) { StationShape s = make(w, UsualFoot); int suits = s == null ? 0 : Suits(s); if (suits == 0) break; if (suits == 2) { possible = true; if (moving) return s; break; } }
            return make(usual, null);
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The escalators of one platform; cx: their middle in the frame set.</summary>
        static void Rise(MeshBuilder b, StationSpec s, Rising r, float cx)
        {
            float x0 = cx - Rising.Half, x1 = cx + Rising.Half, run = r.Top - r.Foot; var line = new List<Vector2> { Q(0f, r.Low), Q(run, r.High) }; float Z(float t) => r.Foot + t; bool was = b.Level; b.Level = true;
            // people keep to one side, so that one carries those who go up
            int side = -(s.Dress.Moving == 0 ? 1 : s.Dress.Moving) * (b.X.M11 < 0f ? -1 : 1); float slope = s.Line.Rise(r.Top + 1f) - s.Line.Rise(r.Top); Escalator(b, x1, 1, line, Z, side > 0, slope); Escalator(b, x0, -1, line, Z, side < 0, slope);
            // what carries them: a closed girder from the floor to the platform
            const float deep = 0.95f; float a = 0.55f, foot = r.Low - 0.02f, meet = deep / Rising.Slope + a; var body = new List<Vector2> { Q(Z(-0.45f), foot), Q(Z(-0.45f), r.Low + 0.03f), Q(Z(0f), r.Low + 0.03f), Q(Z(run), r.High - 0.02f), Q(Z(run + 0.45f), r.High - 0.02f), Q(Z(run + 0.45f), r.High - 0.40f), Q(Z(run), r.High - deep), Q(Z(meet), r.Low + (meet - a) * Rising.Slope - deep + a * Rising.Slope), Q(Z(meet), foot) };
            body[7] = Q(Z(meet), r.Y(Z(meet)) - deep); foreach (float x in new[] { x0, x1 }) b.Extrude(body, x - 0.035f, x + 0.035f, true, Mat.SteelWhite);
            b.Quad(P(x0, r.Y(Z(meet)) - deep, Z(meet)), P(x1, r.Y(Z(meet)) - deep, Z(meet)), P(x1, r.High - deep, Z(run)), P(x0, r.High - deep, Z(run)), P(0f, -1f, Rising.Slope), Mat.Panel); b.Quad(P(x0, r.High - deep, Z(run)), P(x1, r.High - deep, Z(run)), P(x1, r.High - 0.40f, Z(run + 0.45f)), P(x0, r.High - 0.40f, Z(run + 0.45f)), P(0f, -0.6f, 0.8f), Mat.Panel);
            // between the two, and under the steps of both
            b.Box(cx - 0.10f, cx + 0.10f, r.Low - 0.02f, r.Low + 0.09f, Z(-0.45f), Z(0.02f), Mat.Stainless); b.Extrude(new List<Vector2> { Q(Z(0f), r.Low - 0.02f), Q(Z(0f), r.Low + 0.09f), Q(Z(run), r.High + 0.09f), Q(Z(run), r.High - 0.3f), Q(Z(0.4f), r.Low - 0.02f) }, cx - 0.10f, cx + 0.10f, true, Mat.Stainless);
            // nobody can stand under the lower end: a store there
            float store = meet; while (r.Y(Z(store)) - deep < r.Low + 2.1f && store < run) store += 0.1f;
            foreach (float x in new[] { x0 + 0.02f, x1 - 0.02f }) b.Quad(P(x, r.Low - 0.3f, Z(meet - 0.05f)), P(x, r.Low - 0.3f, Z(store)), P(x, r.Y(Z(store)) - deep + 0.05f, Z(store)), P(x, r.Y(Z(meet)) - deep + 0.02f, Z(meet - 0.05f)), P(x < cx ? -1f : 1f, 0f, 0f), Mat.Panel);
            b.Quad(P(x0 + 0.02f, r.Low - 0.3f, Z(store)), P(x1 - 0.02f, r.Low - 0.3f, Z(store)), P(x1 - 0.02f, r.Y(Z(store)) - deep + 0.05f, Z(store)), P(x0 + 0.02f, r.Y(Z(store)) - deep + 0.05f, Z(store)), P(0f, 0f, 1f), Mat.Wood);
            b.Level = was; HangingSign(b, P(cx, s.PlatformTop + 2.42f, r.Top + 0.45f), 2.5f, SignExit, 0.5f);
        }

        /// <summary>The rails round the opening over them, in the frame of a platform; s0, s1: its sides.</summary>
        static void RiseGuard(MeshBuilder b, StationSpec s, Rising r, float s0, float s1)
        {
            float y = s.PlatformTop, a = r.Open - 0.04f, c = r.Top - 0.1f; foreach (float x in new[] { s0 - 0.05f, s1 + 0.05f }) Guard(b, P(x, y, a), P(x, y, c)); Guard(b, P(s0 - 0.05f, y, a), P(s1 + 0.05f, y, a)); b.Quad(P(s0, y - 0.5f, r.Top - 0.006f), P(s1, y - 0.5f, r.Top - 0.006f), P(s1, y, r.Top - 0.006f), P(s0, y, r.Top - 0.006f), P(0, 0, -1), Mat.StairTread);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the gates to the feet of the escalators and up on them.</summary>
        void UpRising(StationSpec s, Rising r, Func<float, float, Vector3> on)
        {
            var row = new List<(float X, int Node)>(); for (int i = 0; i < (Back ? 2 : 1); i++) { var (x, gate, _) = _aisles[i == 0 ? Front : -Front]; int n = Node(); Link(gate, n, on(x, Well.GateZ), on(x, r.Row)); row.Add((x, n)); }
            UpRising(s, r, row, on);
        }

        /// <summary>The same from a row across the hall before their feet. row: where one comes to it already.</summary>
        void UpRising(StationSpec s, Rising r, List<(float X, int Node)> row, Func<float, float, Vector3> on)
        {
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float x = Well.Middle(p); int at = -1, foot = Node(); foreach (var (rx, n) in row) if (MathF.Abs(rx - x) < 0.6f) { at = n; Link(n, foot, on(rx, r.Row), on(x, r.Foot)); break; } if (at < 0) { at = Node(); row.Add((x, at)); Link(at, foot, on(x, r.Row), on(x, r.Foot)); }
                Vector3 On(float z) => new Vector3(x, r.Y(z) - _line.Rise(z), z); int parts = Math.Max(1, (int)MathF.Ceiling((r.Top - r.Foot) / 7f)); for (int k = 1; k <= parts; k++) { int next = Node(); Link(foot, next, On(r.Foot + (r.Top - r.Foot) * (k - 1) / parts), On(r.Foot + (r.Top - r.Foot) * k / parts)); foot = next; }
                Link(foot, Node(), On(r.Top), new Vector3(x, s.PlatformTop, r.Top + 1f));
            }
            row.Sort((a, b) => a.X.CompareTo(b.X)); for (int i = 1; i < row.Count; i++) Link(row[i - 1].Node, row[i].Node, on(row[i - 1].X, r.Row), on(row[i].X, r.Row));
        }
    }
}
