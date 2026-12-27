using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The ground a station takes up, seen from above, as one closed line: where two tracks cross it has the shape of a cross. In map coordinates,
    /// X and Z of the map. It never crosses or touches itself, so that others can cut it into triangles.
    /// </summary>
    public static class Outline
    {
        /// <summary>Gaps up to about twice this are closed, metres; and how far the line may be from the true edge.</summary>
        const int Close = 3; const float Near = 1.2f;

        public static Vector2[] Of(StationShape shape)
        {
            var cells = new HashSet<(int, int)>(); Add(shape, cells); if (shape.Cross != null) Add(shape.Cross.Lower, cells); if (cells.Count == 0) return null;
            int x0 = cells.Min(c => c.Item1) - Close - 2, z0 = cells.Min(c => c.Item2) - Close - 2, w = cells.Max(c => c.Item1) + Close + 3 - x0, h = cells.Max(c => c.Item2) + Close + 3 - z0; if ((long)w * h > 9000000L) return null;
            var on = new bool[w, h]; foreach (var (x, z) in cells) on[x - x0, z - z0] = true;
            on = Grow(Grow(on, w, h, Close, true), w, h, Close, false); foreach (var (x, z) in cells) on[x - x0, z - z0] = true; Join(on, w, h); Tidy(on, w, h);
            List<Vector2> line = Trace(on, w, h); for (int i = 0; i < line.Count; i++) line[i] += new Vector2(x0, z0); line = line.Select((q, i) => (q + line[(i + 1) % line.Count]) / 2f).ToList();      // the middles of the sides make half as much of a stair as the corners
            foreach (float near in new[] { Near, Near / 2f }) { Vector2[] r = Simplify(line, near); if (r.Length >= 3 && Simple(r)) return r; } return Simplify(line, 0.01f);
        }

        /// <summary>What a station has built, what is paved for it, and all from the first platform or track to the last one.</summary>
        static void Add(StationShape s, HashSet<(int, int)> cells)
        {
            var foot = new Crossing.Footing(s); cells.UnionWith(foot.High.Keys); foreach (Vector3[] a in foot.Squares) Cover(a, cells);
            foreach (StationShape.Section o in s.Sections) { Alignment line = o.Bent; for (float z = line.Z0; z <= line.Z1; z += 0.7f) { float half = Survey.Half(o.Plan, z); for (float x = -half; x <= half; x += 0.7f) { Vector3 p = StationShape.ToMap(line, line.Map(new Vector3(x, 0f, z))); cells.Add(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z))); } } }
        }

        /// <summary>The square metres under a flat piece.</summary>
        static void Cover(Vector3[] a, HashSet<(int, int)> cells)
        {
            for (int i = 1; i + 1 < a.Length; i++)
            {
                Vector3 p = a[0], q = a[i], r = a[i + 1]; float size = MathF.Max((p - q).Length(), MathF.Max((q - r).Length(), (r - p).Length())); int k = Math.Max(1, Math.Min(400, (int)MathF.Ceiling(size / 0.7f)));
                for (int u = 0; u <= k; u++) for (int v = 0; v <= k - u; v++) { Vector3 o = p + (q - p) * (u / (float)k) + (r - p) * (v / (float)k); cells.Add(((int)MathF.Floor(o.X), (int)MathF.Floor(o.Z))); }
            }
        }

        /// <summary>Every place with one that is "what" at most "by" cells away becomes that.</summary>
        static bool[,] Grow(bool[,] on, int w, int h, int by, bool what)
        {
            var half = new bool[w, h]; var r = new bool[w, h];
            for (int x = 0; x < w; x++) for (int z = 0; z < h; z++) { bool any = on[x, z] == what; for (int d = 1; d <= by && !any; d++) any = x >= d && on[x - d, z] == what || x + d < w && on[x + d, z] == what; half[x, z] = any == what; }
            for (int x = 0; x < w; x++) for (int z = 0; z < h; z++) { bool any = half[x, z] == what; for (int d = 1; d <= by && !any; d++) any = z >= d && half[x, z - d] == what || z + d < h && half[x, z + d] == what; r[x, z] = any == what; }
            return r;
        }

        static readonly (int X, int Z)[] Four = { (1, 0), (0, 1), (-1, 0), (0, -1) };

        /// <summary>Pieces that stand apart, as gates of their own do, are joined to the largest one by the shortest way.</summary>
        static void Join(bool[,] on, int w, int h)
        {
            for (int round = 0; round < 200; round++)
            {
                var part = new int[w, h]; var sizes = new List<int> { 0 }; var queue = new Queue<(int X, int Z)>();
                for (int x = 0; x < w; x++) for (int z = 0; z < h; z++)
                    {
                        if (!on[x, z] || part[x, z] != 0) continue; int n = sizes.Count, size = 0; part[x, z] = n; queue.Enqueue((x, z));
                        while (queue.Count > 0) { var c = queue.Dequeue(); size++; foreach (var d in Four) { int i = c.X + d.X, j = c.Z + d.Z; if (i >= 0 && j >= 0 && i < w && j < h && on[i, j] && part[i, j] == 0) { part[i, j] = n; queue.Enqueue((i, j)); } } } sizes.Add(size);
                    }
                if (sizes.Count <= 2) return; int main = sizes.IndexOf(sizes.Max()); var from = new int[w, h];
                for (int x = 0; x < w; x++) for (int z = 0; z < h; z++) if (part[x, z] == main) { from[x, z] = -1; queue.Enqueue((x, z)); }
                (int X, int Z) end = (-1, -1);
                while (queue.Count > 0 && end.X < 0) { var c = queue.Dequeue(); for (int k = 0; k < 4; k++) { int i = c.X + Four[k].X, j = c.Z + Four[k].Z; if (i < 0 || j < 0 || i >= w || j >= h || from[i, j] != 0) continue; from[i, j] = k + 1; if (part[i, j] != 0) { end = (i, j); break; } queue.Enqueue((i, j)); } }
                if (end.X < 0) return; while (from[end.X, end.Z] > 0) { on[end.X, end.Z] = true; var d = Four[from[end.X, end.Z] - 1]; end = (end.X - d.X, end.Z - d.Z); }
            }
        }

        /// <summary>No holes, and no two that touch at a corner only.</summary>
        static void Tidy(bool[,] on, int w, int h)
        {
            for (bool again = true; again;)
            {
                again = false; var outside = new bool[w, h]; var queue = new Queue<(int X, int Z)>(); outside[0, 0] = true; queue.Enqueue((0, 0));
                while (queue.Count > 0) { var c = queue.Dequeue(); foreach (var d in Four) { int i = c.X + d.X, j = c.Z + d.Z; if (i >= 0 && j >= 0 && i < w && j < h && !on[i, j] && !outside[i, j]) { outside[i, j] = true; queue.Enqueue((i, j)); } } }
                for (int x = 0; x < w; x++) for (int z = 0; z < h; z++) on[x, z] = !outside[x, z];
                for (int x = 0; x + 1 < w; x++) for (int z = 0; z + 1 < h; z++) { bool a = on[x, z], b = on[x + 1, z], c = on[x, z + 1], d = on[x + 1, z + 1]; if (a && d && !b && !c) { on[x + 1, z] = true; again = true; } else if (b && c && !a && !d) { on[x, z] = true; again = true; } }
            }
        }

        /// <summary>Around it, with what is on it to the left.</summary>
        static List<Vector2> Trace(bool[,] on, int w, int h)
        {
            var r = new List<Vector2>(); int sx = -1, sz = -1; for (int z = 0; z < h && sx < 0; z++) for (int x = 0; x < w; x++) if (on[x, z]) { sx = x; sz = z; break; }
            if (sx < 0) return r; bool On(int x, int z) => x >= 0 && z >= 0 && x < w && z < h && on[x, z];
            // from corner to corner; ahead of a corner, going (dx, dz), lie one cell to the left and one to the right
            int px = sx, pz = sz, k = 0; do
            {
                r.Add(new Vector2(px, pz)); px += Four[k].X; pz += Four[k].Z;
                bool Cell(int turn, bool left) { var d = Four[(k + turn + 4) % 4]; var s = Four[(k + turn + 5) % 4]; int cx = px + (d.X + (left ? s.X : -s.X) - 1) / 2, cz = pz + (d.Z + (left ? s.Z : -s.Z) - 1) / 2; return On(cx, cz); }
                if (Cell(0, false)) k = (k + 3) % 4; else if (!Cell(0, true)) k = (k + 1) % 4;
            } while ((px != sx || pz != sz || k != 0) && r.Count < 4 * w * h); return r;
        }

        static Vector2[] Simplify(List<Vector2> line, float near)
        {
            int n = line.Count; if (n < 4) return line.ToArray(); int far = 0; for (int i = 1; i < n; i++) if (Vector2.DistanceSquared(line[i], line[0]) > Vector2.DistanceSquared(line[far], line[0])) far = i;
            var keep = new bool[n]; keep[0] = keep[far] = true; var todo = new Stack<(int A, int B)>(); todo.Push((0, far)); todo.Push((far, n));
            while (todo.Count > 0)
            {
                var (a, b) = todo.Pop(); Vector2 p = line[a], q = line[b % n]; float worst = near; int at = -1; for (int i = a + 1; i < b; i++) { float d = Away(line[i], p, q); if (d > worst) { worst = d; at = i; } }
                if (at >= 0) { keep[at] = true; todo.Push((a, at)); todo.Push((at, b)); }
            }
            return line.Where((p, i) => keep[i]).ToArray();
        }

        static float Away(Vector2 p, Vector2 a, Vector2 b) { Vector2 d = b - a; float l = d.LengthSquared(), t = l > 0f ? Math.Clamp(Vector2.Dot(p - a, d) / l, 0f, 1f) : 0f; return Vector2.Distance(p, a + d * t); }

        /// <summary>Does no side of it cross or touch another one but its neighbours?</summary>
        public static bool Simple(Vector2[] r)
        {
            int n = r.Length; float Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            for (int i = 0; i < n; i++) for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue; Vector2 a = r[i], b = r[i + 1], c = r[j], d = r[(j + 1) % n]; if (Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f) return false;
                    if (MathF.Min(MathF.Min(Away(a, c, d), Away(b, c, d)), MathF.Min(Away(c, a, b), Away(d, a, b))) < 1e-3f) return false;
                }
            return true;
        }

        public static float Area(Vector2[] r) { float s = 0f; for (int i = 0; i < r.Length; i++) { Vector2 a = r[i] - r[0], b = r[(i + 1) % r.Length] - r[0]; s += a.X * b.Y - a.Y * b.X; } return s / 2f; }

        public static bool Inside(Vector2[] r, Vector2 p) { bool on = false; for (int i = 0, j = r.Length - 1; i < r.Length; j = i++) if (r[i].Y > p.Y != r[j].Y > p.Y && p.X < (r[j].X - r[i].X) * (p.Y - r[i].Y) / (r[j].Y - r[i].Y) + r[i].X) on = !on; return on; }
    }
}
