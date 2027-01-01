using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    public sealed partial class ClassicForm
    {
        /// <summary>It lies along the tracks where there are more of them than GrandHall.WidestAlong, too. Stations of before 0.99.14 do not have it: there such a building stands across the tracks, and has to stay as it is.</summary>
        public bool Broad;
        ClassicForm Marked(bool broad) { var r = (ClassicForm)MemberwiseClone(); r.Broad = broad; return r; }

        /// <summary>The same building, marked if it takes that to lie along these tracks.</summary>
        public ClassicForm Over(Layout plan) { bool broad = Along && GrandHall.IsBroad(plan); return broad == Broad ? this : Marked(broad); }
    }

    // Over many tracks the hall is deep: rows of columns part it into naves, each with a ceiling like that of a smaller hall. Far from the windows light comes down through the ceiling.
    public sealed partial class GrandHall
    {
        /// <summary>Between the outermost tracks: the most a building along them goes over.</summary>
        public const float WidestBroad = 60f;
        static float Span(Layout plan) => plan.Tracks[plan.Tracks.Length - 1] - plan.Tracks[0];

        /// <summary>More than it was made for at first, and still not too many.</summary>
        public static bool IsBroad(Layout plan) => OuterOf(plan) > WidestAlong && Span(plan) <= WidestBroad + 0.05f;

        /// <summary>Inside: where the rows of columns are across the tracks, and the columns in each of them along those, from the middle. Empty in a hall that needs none.</summary>
        public float[] Rows { get; private set; } = Array.Empty<float>();
        public float[] Posts { get; private set; } = Array.Empty<float>();

        /// <summary>Half of a column with its foot, and what is free beside one.</summary>
        const float Pier = 0.9f, Beside = 1.1f;

        void PlanNaves(Alignment line, Layout plan)
        {
            if (!Along || Outer <= WidestAlong) return;
            // the stairs with their balustrades and the lifts, as they are in the building: between them there is room for a row
            var taken = new List<(float A, float C)>();
            foreach (Layout.Platform p in plan.Platforms)
            {
                float a = float.MaxValue, c = float.MinValue; void At(float x) { a = MathF.Min(a, x); c = MathF.Max(c, x); }
                foreach (Set o in Sets) { Flight f = Down(line, p, o); foreach (float t in new[] { -2.3f, Open + 0.4f }) foreach (int g in new[] { -1, 1 }) At(Seen(line, f.Place(g * (Half + 0.3f), 0f, t)).X); float x = Seen(line, line.Map(new Vector3(p.StairX, 0f, Along2(line, p.StairX, o.Lift)))).X; At(x - 1.5f); At(x + 1.5f); } taken.Add((a, c));
            }
            foreach (int g in new[] { -1, 1 }) { float a = Dug ? Lobby - 1.3f : Stair0 - 0.5f; taken.Add((MathF.Min(g * a, g * RoomX), MathF.Max(g * a, g * RoomX))); } taken.Sort((p, q) => p.A.CompareTo(q.A));
            var places = new List<float>(); float from = taken[0].C; foreach (var (a, c) in taken.Skip(1)) { if (a - from >= 2f * (Pier + Beside)) { int n = Math.Max(1, (int)MathF.Round((a - from) / 15f)); for (int i = 1; i <= n && places.Count < 12; i++) places.Add(MathF.Round((n == 1 ? (from + a) / 2f : from + (a - from) * i / (n + 1)) * 100f) / 100f); } from = MathF.Max(from, c); }
            // those of them that part it most evenly into naves of about 15 m
            float least = float.MaxValue; int best = 0;
            for (int set = 0; set < 1 << places.Count; set++)
            {
                float at = -RoomX, cost = 0f; var r = new List<float>(); for (int i = 0; i <= places.Count; i++) { if (i < places.Count && (set >> i & 1) == 0) continue; float to = i < places.Count ? places[i] : RoomX; cost += (to - at - 15f) * (to - at - 15f); if (i < places.Count) r.Add(to); at = to; }
                for (int i = 0; i < r.Count; i++) cost += MathF.Abs(r[i] + r[r.Count - 1 - i]) * 0.5f; if (cost < least - 0.01f) { least = cost; best = set; }
            }
            Rows = places.Where((_, i) => (best >> i & 1) != 0).ToArray();
            // in every second pier of the front, wider apart before the doors; no column in a way across the hall
            var posts = new List<float>(); for (float z = Sets.Length > 1 ? 9.3f : 6.2f; z <= RoomZ - 5f; z += 12.4f) if (new[] { -z, z }.All(q => Sets.All(o => MathF.Abs(q - o.Passage) > 1.3f + Pier))) { posts.Add(z); posts.Insert(0, -z); } Posts = posts.ToArray();
        }

        /// <summary>From wall to wall.</summary>
        public IEnumerable<(float A, float C)> Naves { get { float at = -RoomX; foreach (float x in Rows) { yield return (at, x); at = x; } yield return (at, RoomX); } }
        /// <summary>Those in the middle, where it would be dark.</summary>
        public bool Lit(float middle) => MathF.Abs(middle) < Naves.Min(n => MathF.Abs(n.A + n.C) / 2f) + 1f;
        /// <summary>Where the boards with the trains hang: on either side of the middle, but not under that light.</summary>
        public float Boards(int side)
        {
            float best = side * 12f, least = float.MaxValue; foreach (var (a, c) in Naves) { float m = (a + c) / 2f; if (Lit(m) || m * side <= 0f || MathF.Abs(m * side - 12f) >= least) continue; least = MathF.Abs(m * side - 12f); best = m; }
            return best;
        }
        /// <summary>Along the naves, between the columns: where lanterns hang.</summary>
        public IEnumerable<float> Between { get { float at = -RoomZ; foreach (float z in Posts.Append(RoomZ)) { yield return (at + z) / 2f; at = z; } } }
    }

    static partial class ClassicHall
    {
        /// <summary>A square column inside: the flat columns of the walls on all four sides.</summary>
        static void Column(ClassicKit k, float x, float z) { const float o = 0.45f; k.On(0, z - o, x); Pilaster(k, 0f); k.On(1, z + o, x); Pilaster(k, 0f); k.On(2, x + o, z); Pilaster(k, 0f); k.On(3, x - o, z); Pilaster(k, 0f); k.Plan(); }

        /// <summary>The columns, what lies on them, the ceilings between them and the short ends. k: the frame of the first front, which looks to "side"; X: half of the hall along that.</summary>
        static void Naves(ClassicKit k, GrandHall g, int side, float X)
        {
            MeshBuilder b = k.B; bool near = k.Near; const float half = 0.3f; float Z(float x) => g.Deep - side * x; float[] posts = g.Posts.Select(z => side * z).OrderBy(z => z).ToArray(), rows = g.Rows.Select(Z).OrderBy(z => z).ToArray(); float end = 2f * g.Deep - Z0;
            foreach (float z in rows)
            {
                foreach (float p in posts) Column(k, p, z); k.On(0, z - half); Crown(k, X, near); k.On(1, z + half); Crown(k, X, near); k.Plan(); b.Quad(V(-X, 13.3f, z - half), V(X, 13.3f, z - half), V(X, 13.3f, z + half), V(-X, 13.3f, z + half), V(0, -1, 0), A.Travertine); if (!near) continue;
                // a gilded frame under it, from column to column
                float at = -X; foreach (float p in posts.Append(X)) { float l = at + (at > -X ? 1.4f : 1f), r = p - (p < X ? 1.4f : 1f); if (r - l > 2f) Frame(b, l, r, z - 0.45f, z + 0.45f, 0.07f, 13.27f, 13.302f, A.Gold); at = p; }
            }
            for (int i = 0; i <= rows.Length; i++)
            {
                float a = i == 0 ? Z0 : rows[i - 1] + half, c = i == rows.Length ? end : rows[i] - half, m = (a + c) / 2f, x = side * (g.Deep - m); bool lit = g.Lit(x); Ceil(k, X, a, c, lit);
                foreach (float q in g.Between) if (lit) { k.Plan(); b.Lamp(V(side * q, 13.6f, m), 2.6f, true); } else if (!(MathF.Abs(x - g.Boards(x > 0f ? 1 : -1)) < 2.7f && g.Sets.Any(o => MathF.Abs(o.Passage - q) < 0.9f))) Lantern(k, side * q, m);
            }
            foreach (int e in new[] { -1, 1 }) Short(k, e, X, g.Deep, g.Deep - Z0, near, rows);
        }
    }
}
