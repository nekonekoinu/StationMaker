using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>
    /// How the columns under elevated platforms are when they are things of their own: how far apart (at most) and how thick. A word in the
    /// line "dress" of a record: "posts:" and the metres or "none", then the size ("full": as the pillars of the game's own tracks), then "round" for round ones.
    /// </summary>
    public sealed class Posts
    {
        public static readonly int[] Steps = { 10, 15, 20, 0 };
        static readonly string[] s_Sizes = { "thin", "usual", "thick", "full" };
        // half of what they measure across the tracks, beside them and on islands, and along the tracks
        static readonly float[] s_Side = { 0.20f, 0.29f, 0.45f, 1.16f, 0.32f }, s_Island = { 0.28f, 0.42f, 0.62f, 1.16f, 0.62f }, s_Along = { 0.24f, 0.34f, 0.50f, 1.16f, 1.16f };
        /// <summary>As in stations of the older versions.</summary>
        public static readonly Posts Usual = new Posts(10, 1);

        /// <summary>Metres from row to row at most; 0 = there are none, and the tracks' own pillars carry it all.</summary>
        public readonly int Step;
        /// <summary>0 thin, 1 usual, 2 thick, 3 as thick as the pillars the game puts under its tracks (2.32 m); 4 is no choice but what those are beside a stair: as wide, but less deep.</summary>
        public readonly int Size;
        /// <summary>Round ones, else square.</summary>
        public readonly bool Round;
        public Posts(int step, int size, bool round = false) { if (Array.IndexOf(Steps, step) < 0 || size < 0 || size >= s_Along.Length) throw new ArgumentException("posts"); Step = step; Size = step == 0 ? 1 : size; Round = step != 0 && round; }

        public bool None => Step == 0;
        public float Side => s_Side[Size];
        public float Island => s_Island[Size];
        public float Along => s_Along[Size];
        /// <summary>By how much they are larger than those that all stations were made for; what stands near them keeps so much more away.</summary>
        public float More => Size >= 3 ? Along - s_Along[1] : 0f;
        Posts Shallow => new Posts(Step, 4, Round);
        /// <summary>The columns of this kind at one place.</summary>
        internal Posts At(bool stair) => Size == 3 && stair ? Shallow : this;
        /// <summary>The rows; also without columns, as the ground is known in places like those.</summary>
        public float Rows => None ? Viaduct.RowStep : Step;
        /// <summary>By how much the first row is farther from the hall than usual, so that a thick one does not stand in its wall.</summary>
        public float Away => MathF.Max(0f, Along - s_Along[1]);
        /// <summary>From the end of the platforms to the last row.</summary>
        public float Last => MathF.Max(0.6f, Along + 0.15f);

        public string ToText() => None ? "posts:none" : string.Format(CultureInfo.InvariantCulture, "posts:{0}:{1}", Step, s_Sizes[Math.Min(Size, 3)]) + (Round ? ":round" : "");

        /// <summary>Null if that is no such word.</summary>
        public static Posts Parse(string word)
        {
            string[] p = word.Split(':'); if (p.Length == 2 && p[1] == "none") return new Posts(0, 1); bool round = p.Length == 4 && p[3] == "round"; int size = p.Length == 3 || round ? Array.IndexOf(s_Sizes, p[2]) : -1;
            return size >= 0 && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int step) && step > 0 && Array.IndexOf(Steps, step) >= 0 ? new Posts(step, size, round) : null;
        }
    }

    /// <summary>One column that is a thing of its own.</summary>
    public readonly struct Post
    {
        /// <summary>Tells its shape: the same words for columns that look the same. A save knows them by that and the look, so these words stay as they are.</summary>
        public string Kind => string.Format(CultureInfo.InvariantCulture, Spread > 0 ? "{0} {1} {2} {3}" : "{0} {1} {2}", Island ? "island" : "side", Size, High, Spread) + (Round ? " round" : "");
        public readonly bool Island, Round; public readonly int Size;
        /// <summary>From the ground to the platform's underside, and how wide the head of one on an island is; both in 0.1 m.</summary>
        public readonly int High, Spread;
        /// <summary>Its foot in map coordinates, and which way its side away from the tracks looks (radians, 0 = +z, positive to the right).</summary>
        public readonly Vector3 At; public readonly float Heading;
        public Post(bool island, bool round, int size, int high, int spread, Vector3 at, float heading) { Island = island; Round = round; Size = size; High = high; Spread = spread; At = at; Heading = heading; }
    }

    public static partial class ModernStation
    {
        /// <summary>All columns of a station that are things of their own; none when they are a part of it.</summary>
        public static List<Post> PostsOf(StationShape shape)
        {
            var r = new List<Post>(); PostsOf(shape, r); if (shape.Cross?.Lower.Raised != null) PostsOf(shape.Cross.Lower, r); return r;      // platforms high up under the tracks stand on columns too
        }

        static void PostsOf(StationShape shape, List<Post> r)
        {
            Posts kind = shape.Dress?.Posts; if (kind == null || kind.None || shape.Over != null || shape.Guest != null) return;
            foreach (StationShape.Section o in shape.Sections)
            {
                if (!o.High && !o.Spec.Raised) continue; var b = new MeshBuilder(o.Spec.Line, 0);
                EachPost(b, o.Spec, (one, island, x, z, foot, top, spread) =>
                {
                    int high = (int)MathF.Round((top - foot) * 10f); Vector3 at = StationShape.ToMap(o.Spec.Line, b.Place(P(x, top - high / 10f, z))), out1 = StationShape.ToMap(o.Spec.Line, b.Place(P(x + 1f, top - high / 10f, z))) - at;
                    r.Add(new Post(island, one.Round, one.Size, high, island ? (int)MathF.Round(spread * 10f) : 0, at, MathF.Atan2(out1.X, out1.Z)));
                });
            }
        }

        /// <summary>The model of one: its foot at zero, the side away from the tracks towards +z.</summary>
        public static Mesh BuildPost(Post p, Recipe look, int lod)
        {
            var b = new MeshBuilder(new Alignment(), lod) { Swap = look.Materials }; Posts kind = new Posts(10, p.Size, p.Round);
            b.X = Matrix4x4.CreateRotationY(-MathF.PI / 2f); DrawPost(b, kind, p.Island, 0f, 0f, 0f, p.High / 10f, p.Spread / 10f, look.Building == Building.Classic); return b.Mesh;
        }

        /// <summary>Calls put for every column under the platforms: its kind, on an island or not, where across and along, the ground and the platform's underside there, the width of its head. The builder stands ready for it.</summary>
        static void EachPost(MeshBuilder b, StationSpec s, Action<Posts, bool, float, float, float, float, float> put)
        {
            Posts kind = s.Dress.Posts ?? StationStudio.Posts.Usual; if (kind.None) return; var v = new Viaduct(s); float[] rows = Viaduct.Rows(s); float Foot(int i) => s.Ground != null && i < s.Ground.Length ? s.Ground[i] : s.Floor; float end = MathF.Max(0.4f, kind.Along + 0.06f);
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                if (p.Island) b.X = Centre(p); else foreach (Face f in Faces(s)) if (f.Of.X0 == p.X0) b.X = f.X;
                                for (int i = 0; i < rows.Length; i++)
                {
                    float z = rows[i], top = Viaduct.Under + s.Line.Rise(s.HighEnd && i == rows.Length - 1 ? s.PlatformEnd : z), foot = Foot(i); if (s.Cross != null && s.Cross.Carries(Crossing.ColumnX(p, kind), z, kind.Along + 0.3f) || s.Under != null && s.Under.CarriesLower(z, kind.Along + 0.3f)) continue; if (float.IsNaN(foot) || top - foot < 0.3f || s.Cross != null && (s.Cross.InFar(Crossing.ColumnX(p, kind), z, s.Cross.Kept.Lobby != null && kind.More > 0f ? 1.3f /* a thick one goes through the walls at its end */ : 0.5f) || s.Cross.InEnd(Crossing.ColumnX(p, kind), z, 0.5f))) continue; if (p.Island && s.Cross?.Middle is Cross.Room room && z > room.Z0 - 0.5f - kind.More && z < room.Z1 + 0.5f + kind.More) continue;
                    bool stair = !s.Inside && !s.Bare && !s.Raised && MathF.Abs(z) < v.Stair(z > 0 ? 1 : -1).Top + 0.7f + kind.More; if (p.Island && stair) continue;     // the stairs are there; the viaducts on both sides carry it
                    Posts one = kind.At(stair); float wide = p.Island ? one.Island : one.Side, x = p.Island ? 0f : s.Outer + 0.25f - wide;
                    b.Level = true; b.Hold(P(x, 0f, z)); put(one, p.Island, x, Math.Clamp(z, s.Z0 + end, s.Last - end), foot, top, 2f * MathF.Max(wide, MathF.Min(1.6f, p.Width / 2f - 2f))); b.Release(); b.Level = false;
                }
            }
        }

        static void DrawPost(MeshBuilder b, Posts kind, bool island, float x, float z, float foot, float top, float spread, bool classic = false)
        {
            Mat stone = classic ? A.Stone : Mat.Concrete;
            float wide = island ? kind.Island : kind.Side, d = kind.Along;
            if (kind.Round) DrawShaft(b, island, x, z, foot, top, wide, d, kind.Size >= 3, classic);
            else b.Box(x - wide, x + wide, foot - 1f, top + 0.02f, z - d, z + d, classic ? A.Block : Mat.Concrete, kind.Size >= 3 ? 0.14f : 0.05f, MeshBuilder.Skip.NegY);
            if (!island) b.Box(x + wide - 0.24f, x + wide, top, top + 0.98f, z - d, z + d, stone, 0.04f);     // goes on up the slab's face
            else { float over = classic ? 0.05f : 0f /* another stone than the shaft, so not in its faces */; b.Beam(P(x, top - 0.7f, z), P(x, top + 0.02f + over, z), wide * 2f + over, (d + over) * 2f, stone, spread, (d + over) * 2f, up: Vector3.UnitZ); }
            if (kind.Size == 3) { if (!kind.Round) b.Box(x - wide - 0.19f, x + wide + 0.19f, foot - 1f, foot + MathF.Min(1.2f, (top - foot) * 0.2f), z - d - 0.19f, z + d + 0.19f, stone, 0.12f, MeshBuilder.Skip.NegY); return; }       // on a plinth, like the game's; not beside a stair, where an escalator runs along it
            if (!kind.Round) b.Box(x - wide - 0.12f, x + wide + 0.12f, foot - 1f, foot + 0.12f, z - d - 0.12f, z + d + 0.12f, stone, 0.03f, MeshBuilder.Skip.NegY);
        }

        /// <summary>A round shaft with a square head, nowhere wider than the square column of its size, so that all that keeps clear of that one keeps clear of it.</summary>
        static void DrawShaft(MeshBuilder b, bool island, float x, float z, float foot, float top, float wide, float d, bool full, bool classic)
        {
            Mat stone = classic ? A.Stone : Mat.Concrete;
            if (d > wide + 0.1f) { Oval(b, x, z, foot, top, wide, d, classic); return; }
            float r = MathF.Min(wide, d) - 0.02f, head = MathF.Min(island || full ? 0.95f : 0.5f, (top - foot) * 0.4f);
            b.Cylinder(P(x, foot - 1f, z), P(x, top - head + 0.02f, z), r, stone, seg: full ? 32 : 24, caps: false);
            b.Box(x - wide, x + wide, top - head, top + 0.02f, z - d, z + d, stone, 0.05f);
            b.Cylinder(P(x, foot - 1f, z), P(x, foot + (full ? MathF.Min(1.2f, (top - foot) * 0.2f) : 0.12f), z), r + (full ? 0.19f : 0.12f), stone, seg: full ? 32 : 24);
        }

        /// <summary>The same where there is less room across: two half round ends and flat sides, on a plinth of the same shape.</summary>
        static void Oval(MeshBuilder b, float x, float z, float foot, float top, float wide, float d, bool classic)
        {
            Mat stone = classic ? A.Stone : Mat.Concrete;
            float head = MathF.Min(0.95f, (top - foot) * 0.4f); void Part(float y0, float y1, float r, bool cap)
            {
                float flat = d - wide; int n = b.Lod == 0 ? 16 : b.Lod == 1 ? 8 : 4; var line = new List<Vector2>(); for (int e = 0; e < 2; e++) for (int i = 0; i <= n; i++) { float t = MathF.PI * (i / (float)n + e); line.Add(new Vector2(MathF.Cos(t) * r, MathF.Sin(t) * r + (e == 0 ? flat : -flat))); }
                for (int i = 0; i < line.Count; i++)
                {
                    Vector2 p = line[i], q = line[(i + 1) % line.Count]; bool side = i % (n + 1) == n; float s = i / (n + 1) == 0 ? flat : -flat; Vector3 N(Vector2 v) => side ? P(MathF.Sign(p.X), 0f, 0f) : Vector3.Normalize(P(v.X, 0f, v.Y - s));
                    b.Quad(P(x + p.X, y0, z + p.Y), P(x + p.X, y1, z + p.Y), P(x + q.X, y1, z + q.Y), P(x + q.X, y0, z + q.Y), N(p), N(p), N(q), N(q), stone); if (cap) b.Tri(P(x, y1, z), P(x + q.X, y1, z + q.Y), P(x + p.X, y1, z + p.Y), Vector3.UnitY, stone);
                }
            }
            Part(foot - 1f, top - head + 0.02f, wide - 0.02f, false); Part(foot - 1f, foot + 0.12f, wide + 0.10f, true);
            b.Box(x - wide, x + wide, top - head, top + 0.02f, z - d, z + d, stone, 0.05f);
        }
    }
}
