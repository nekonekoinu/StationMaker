using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class Cross
    {
        /// <summary>The line of the wall behind the lower platform from one place along it to another, piece by piece: along the lower track, and as far across as its plan counts there.</summary>
        internal IEnumerable<(float Z0, float X0, float Z1, float X1)> RearWall(float a, float c)
        {
            Rear r = AtBack; if (r == null) yield break; Layout plan = Lower.Plan; for (int i = 1; i < r.Wall.Length; i++)
            {
                Vector2 p = r.Wall[i - 1], q = r.Wall[i]; if (p.X > q.X) (p, q) = (q, p); if (q.X - p.X < 0.02f) continue; float u = MathF.Max(a, p.X), v = MathF.Min(c, q.X); if (v - u < 0.005f) continue; float X(float z) => InPlan(plan, p.Y + (q.Y - p.Y) * (z - p.X) / (q.X - p.X), z); yield return (u, X(u), v, X(v));
            }
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The platform goes on to the wall of the hall behind it, and its roof does. In the frame of the lower station.</summary>
        static void RearStrip(MeshBuilder b, StationSpec s)
        {
            if (!(s.Under?.AtBack is Cross.Rear r) || r.To - r.From < 0.1f) return; b.X = Matrix4x4.Identity; Layout.Platform p = s.Plan.Platforms[r.Platform]; int g = r.Side; float edge = g > 0 ? p.X1 : p.X0, h = s.PlatformTop, from = edge + g * 0.01f;
            void Top(float x0, float x1, float z0, float x2, float x3, float z1) { if (g > 0) b.Quad(P(x0, h, z0), P(x1, h, z0), P(x3, h, z1), P(x2, h, z1), Vector3.UnitY, Mat.Paver); else b.Quad(P(x1, h, z0), P(x0, h, z0), P(x2, h, z1), P(x3, h, z1), Vector3.UnitY, Mat.Paver); }
            foreach (var (z0, x0, z1, x1) in s.Under.RearWall(r.From, r.To)) Top(from, x0 + g * 0.02f, z0, from, x1 + g * 0.02f, z1);
            // its ends, where the wall does not go on
            foreach (int e in new[] { -1, 1 }) { float z = e < 0 ? r.From : r.To, x = edge; foreach (var (z0, x0, z1, x1) in s.Under.RearWall(r.From, r.To)) if (e < 0 ? z0 < z + 0.01f : z1 > z - 0.01f) x = e < 0 ? x0 : x1; float a = MathF.Min(edge - g * 0.28f, x + g * 0.02f), c = MathF.Max(edge - g * 0.28f, x + g * 0.02f); b.Quad(P(a, -s.Wall, z), P(c, -s.Wall, z), P(c, h - 0.001f, z), P(a, h - 0.001f, z), P(0, 0, e), Mat.Concrete); }
        }

        /// <summary>From the gutter of the roof over the platform up to that wall, for the piece of the roof from a to c.</summary>
        static void RearEaves(MeshBuilder b, StationSpec s, Layout.Platform p, float a, float c)
        {
            if (!(s.Under?.AtBack is Cross.Rear r) || s.Plan.Platforms[r.Platform].X0 != p.X0 || s.Look.SideRoof != null) return; Matrix4x4 was = b.X; b.X = Matrix4x4.Identity; int g = r.Side; bool leaf = Leaves(s); float x = (g > 0 ? p.X1 : p.X0) + g * (leaf ? 0.61f : 0.55f), y0 = s.PlatformTop + (leaf ? LeafDeck + LeafThick + 0.08f : 3.44f), y1 = y0 + 0.16f; const float thick = 0.07f; Mat under = leaf ? ClassicArt.Cream : Mat.Wood; float z = float.NaN, last = 0f;
            foreach (var (z0, x0, z1, x1) in s.Under.RearWall(MathF.Max(a, r.From), MathF.Min(c, r.To)))
            {
                float w0 = x0 + g * 0.02f, w1 = x1 + g * 0.02f; foreach (int up in new[] { 1, -1 }) { float d = up > 0 ? thick : 0f; b.SwapUV = up > 0; b.Quad(P(x, y0 + d, z0), P(w0, y1 + d, z0), P(w1, y1 + d, z1), P(x, y0 + d, z1), Vector3.Normalize(P(-g * 0.16f * up, 0.7f * up, 0f)), up > 0 ? Mat.RoofMetal : under); b.SwapUV = false; }
                b.Quad(P(x, y0, z0), P(x, y0, z1), P(x, y0 + thick, z1), P(x, y0 + thick, z0), P(-g, 0, 0), leaf ? ClassicArt.Cream : Mat.SteelWhite); void End(float at, float w, int e) => b.Quad(P(x, y0, at), P(w, y1, at), P(w, y1 + thick, at), P(x, y0 + thick, at), P(0, 0, e), leaf ? ClassicArt.Cream : Mat.SteelWhite);
                if (float.IsNaN(z)) End(z0, w0, -1); z = z1; last = w1; if (z1 >= MathF.Min(c, r.To) - 0.01f) End(z1, w1, 1);
            }
            b.X = was;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>Out of the great hall, and through the galleries behind its wings, to the platform right behind it.</summary>
        void RearWays(StationShape shape)
        {
            Cross c = shape.Cross; if (!(c.AtBack is Cross.Rear r) || _turned == null) return; StationSpec low = c.Lower.Spec; Alignment under = c.Lower.Bent; ClassicForm f = shape.Spec.Dress.Classic; float back = f.Back, mid = f.GateMid, steps = back - ClassicHall.RoomEnd, line = ClassicHall.RoomEnd - 3f;
            Vector3 At(float x, float z, float y = 0f) => ToBuilding(_turned.At(x, z)) + new Vector3(0f, y, 0f);
            void Go(int from, int to, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to });
            // where the ways through the great hall meet already, see ThroughTurned
            int g = f.GateEnd; var row = new List<(float X, int Node)>(); foreach (Cross.RearDoor d in r.Doors) if (d.Wing == 0 && d.Open) row.Add((d.X + ClassicHall.RearAside, Node())); if (row.Count == 0) row.Add((0f, Node())); row.Sort((p, q) => p.X.CompareTo(q.X));
            (float X, int Node) Near(float x) { var best = row[0]; foreach (var o in row) if (MathF.Abs(o.X - x) < MathF.Abs(best.X - x)) best = o; return best; }
            foreach (var (x, z, to) in new[] { (g * 4.2f, mid - 9f, g * 6.2f), (-g * 4.2f, mid + 5f, -g * 6.2f), (0f, mid + 7f, 0f) }) { Vector3 from = At(x, z), turn = At(x, MathF.Max(z + 4f, line - 9f)); int n = Known(from), one = Node(); var end = Near(to); Go(n, one, from, turn); Go(one, end.Node, turn, At(end.X, line)); }
            for (int i = 1; i < row.Count; i++) Go(row[i - 1].Node, row[i].Node, At(row[i - 1].X, line), At(row[i].X, line));
            void ToPlatform(int from, Vector3 a, Cross.RearDoor d) { float x = r.Side > 0 ? low.Plan.Platforms[r.Platform].X1 - 1.7f : low.Plan.Platforms[r.Platform].X0 + 1.7f; Go(from, Node(), a, FromMap(StationShape.ToMap(under, under.Map(new Vector3(x, low.PlatformTop, d.Z))))); }
            // the steps in a wall so deep: half a step before the first one and behind the last, never upright
            (float Start, float End) Steps(float high, float deep) { float start = ClassicHall.RearSteps(high, deep, out int n); return n == 0 ? (0f, deep) : (start - 0.15f, start + n * 0.3f - 0.15f); }
            int Climb(int from, Vector3 before, Func<float, float, Vector3> on, float deep, float high)
            {
                var (start, end) = Steps(high, deep); int foot = Node(), head = Node(); Go(from, foot, before, on(start, 0f)); Go(foot, head, on(start, 0f), on(end, high)); return head;
            }
            foreach (Cross.RearDoor d in r.Doors)
            {
                if (d.Wing != 0 || !d.Open) continue; float x = d.X + ClassicHall.RearAside; Vector3 On(float z, float y) => At(x, ClassicHall.RoomEnd + z, y); int head = Climb(Near(x).Node, At(x, line), On, steps, d.High); ToPlatform(head, On(Steps(d.High, steps).End, d.High), d);
            }
            foreach (int w in new[] { -1, 1 })
            {
                float high = r.Gallery(w); if (float.IsNaN(high)) continue; const float deep = ClassicHall.BlockHalf - ClassicHall.RoomHalf; float at = ClassicHall.GalleryAt + 0.52f /* between two of the gates */, middle = (ClassicHall.GalleryIn + back - ClassicHall.GalleryOut) / 2f; var from = Near(w * 20f); int near = Node(); Vector3 inside = At(w * (ClassicHall.RoomHalf - 2.4f), at); Go(from.Node, near, At(from.X, line), inside);
                Vector3 On(float x, float y) => At(w * (ClassicHall.RoomHalf + x), at, y); int last = Climb(near, inside, On, deep, high); Vector3 p = On(Steps(high, deep).End, high);
                var doors = new List<Cross.RearDoor>(); foreach (Cross.RearDoor d in r.Doors) if (d.Wing == w && d.Open) doors.Add(d); doors.Sort((a, b) => MathF.Abs(a.X).CompareTo(MathF.Abs(b.X)));
                foreach (Cross.RearDoor d in doors) { int here = Node(); Vector3 q = At(d.X, middle, high); Go(last, here, p, q); ToPlatform(here, q, d); last = here; p = q; }
            }
        }
    }
}
