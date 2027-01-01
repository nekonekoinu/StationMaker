using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Where things are in a station on elevated tracks: a hall on the ground under the tracks, stairs and lifts from it up to
    /// the platforms, platforms that lean on the game's own viaduct and stand on columns along their outer edge.
    /// People walk here, so none of it may change once stations of this kind are in a save.
    /// Heights: "level" ones count from the track at the middle of the station; all others go up and down with the track.
    /// </summary>
    public sealed class Viaduct
    {
        /// <summary>Height of the track over the hall's floor that can be built.</summary>
        public const float Least = 4.9f, Most = 20f;
        /// <summary>Half the hall along the track; the squares lie before its middle.</summary>
        public const float HallZ = 9f, SquareZ = 0f;
        /// <summary>The same for a hall that is longer than usual.</summary>
        public static float End(float extra) => HallZ + extra;
        /// <summary>Half the hall across a double track; farther out with Layout.Shift.</summary>
        public const float PlainHallX = 10f;
        /// <summary>The game's viaduct: edge of its deck from the outermost track, its flat underside.</summary>
        public const float DeckEdge = 3.5f, DeckUnder = -2.5f;
        /// <summary>Underside of the platforms.</summary>
        public const float Under = -0.95f;
        public const float StairHalf = 1.35f, LiftZ = 5f, GateX = 4.9f, ZoneZ = 3.2f, RowZ = 7.5f;
        /// <summary>First row of columns from the middle, just outside the hall, and how far apart the others are at most.</summary>
        public const float FirstRow = 9.5f, RowStep = 10f;
        const float Riser = 0.165f, Tread = 0.30f, Landing = 1.5f, FlightRise = 4.4f, Head = 2.15f;

        /// <summary>One stair, seen from its foot: t = metres along it, away from the middle of the station.</summary>
        public sealed class Climb
        {
            public int Dir;                     // +1 or -1 along the track
            public int Steps; public float R;   // number of risers and their height
            public float Low, High;             // level
            public float Foot;                  // where it begins, from the middle
            public float Length;
            /// <summary>Corners of the line people walk on: ends of flights and landings.</summary>
            public readonly List<Vector2> Line = new List<Vector2>();
            /// <summary>From here on (t) the platform is open above the stair.</summary>
            public float Opening;
            public float Z(float t) => Dir * (Foot + t);
            public float Top => Foot + Length;
            public float Y(float t)
            {
                if (t <= 0f) return Low; for (int i = 1; i < Line.Count; i++) if (t <= Line[i].X) return Line[i].X - Line[i - 1].X < 1e-4f ? Line[i].Y : Line[i - 1].Y + (Line[i].Y - Line[i - 1].Y) * (t - Line[i - 1].X) / (Line[i].X - Line[i - 1].X);
                return High;
            }
        }

        public readonly float Floor;            // level
        readonly Climb _up, _down;
        /// <summary>The stairs when they are inside the building; then there are no others.</summary>
        public readonly Well Inner;
        /// <summary>Those of a longer hall further out.</summary>
        public readonly List<Well> More = new List<Well>();
        /// <summary>The escalators right up to the platforms; null = there are none.</summary>
        public readonly Rising Rising;
        /// <summary>The openings in the platforms over those stairs and escalators, from the lowest z on; Out: which way people leave them, +1 = at B.</summary>
        public readonly List<(float A, float B, int Out)> Hatches = new List<(float, float, int)>();
        /// <summary>Where the lifts are, and the middle of the way in from the street.</summary>
        public readonly float Lift, Gate;
        readonly Alignment _line; readonly float _end;

        public Viaduct(StationSpec s)
        {
            if (!s.Elevated && !s.Raised) throw new ArgumentException("not an elevated station");
            if (s.Cross != null) { _gaps.AddRange(s.Cross.Gaps(1)); _gaps.AddRange(s.Cross.Gaps(-1)); } _line = s.Line; Floor = s.Floor; _end = End(s.Extra); Lift = LiftOf(s); Gate = s.Inside ? Well.GateZ : 0f; if (s.Bare || s.Raised) { _bare = true; Down = s.Under?.Down; if (Down != null) Hatches.Add((Down.Mouth.A, Down.Mouth.B, -Down.Side)); return; } if (s.Inside) { List<Well> all = Well.All(s); Inner = all[0]; all.RemoveAt(0); More = all; Rising = s.Rising; foreach (Well w in More) Hatches.Add((w.Mouth.A, w.Mouth.B, -w.Side)); if (Rising != null) Hatches.Add((Rising.Open, Rising.Top, 1)); Hatches.Sort((p, q) => p.Item1.CompareTo(q.Item1)); return; }
            _up = Make(s, 1); _down = Make(s, -1);
        }

        public static float LiftOf(StationSpec s) => s.Inside ? Well.LiftZ : LiftZ;

        public Climb Stair(int dir) => dir > 0 ? _up : _down;
        public IEnumerable<Climb> Stairs { get { if (Inner != null || _bare) yield break; yield return _up; yield return _down; } }

        /// <summary>Half length a station of this height needs: the stairs and a little platform beyond them.</summary>
        public float Needs => Inner != null ? _end + 3f : MathF.Max(_up.Top, _down.Top) + 3f;

        /// <summary>Is there room for that on both sides of the hall in a station from z0 to z1?</summary>
        public bool Fits(float z0, float z1) => Inner != null ? MathF.Min(-z0, z1) >= Needs : z1 >= _up.Top + 3f && -z0 >= _down.Top + 3f;

        /// <summary>A level height as one that goes with the track, at z.</summary>
        public float Bent(float level, float z) => level - _line.Rise(z);

        Climb Make(StationSpec s, int dir)
        {
            var c = new Climb { Dir = dir, Low = s.Floor, Foot = _end + 0.3f };
            // how high the platform is depends on where the stair arrives
            float z = 25f + s.Extra; int n = 0, k = 0;
            for (int i = 0; i < 12; i++)
            {
                float rise = s.PlatformTop + _line.Rise(dir * z) - s.Floor; int m = Math.Max(n, (int)MathF.Ceiling(rise / Riser - 1e-3f)); k = Math.Max(2, (int)MathF.Ceiling(rise / FlightRise));
                float next = c.Foot + (m - k) * Tread + (k - 1) * Landing; if (m == n && MathF.Abs(next - z) < 1e-4f) break; n = m; z = next;
            }
            c.Steps = n; c.Length = z - c.Foot; c.High = s.PlatformTop + _line.Rise(dir * z); c.R = (c.High - c.Low) / n;
            float t = 0f, y = c.Low; int left = n; c.Line.Add(new Vector2(0f, y));
            for (int j = 0; j < k; j++)
            {
                int f = left / (k - j); left -= f; t += (f - 1) * Tread; y += f * c.R; c.Line.Add(new Vector2(t, y));
                if (j < k - 1) { t += Landing; c.Line.Add(new Vector2(t, y)); }
            }
            c.Line[c.Line.Count - 1] = new Vector2(c.Length, c.High);
            c.Opening = c.Length; while (c.Opening > 0.1f && Under + _line.Rise(c.Z(c.Opening)) - c.Y(c.Opening) < Head) c.Opening -= 0.1f;
            return c;
        }

        /// <summary>Every tread from the foot up: where it begins and ends (t) and its level height.</summary>
        public static IEnumerable<(float A, float B, float Y, bool Landing)> Treads(Climb c)
        {
            for (int i = 1, j = 1; i < c.Line.Count; i += 2)
            {
                float t = c.Line[i - 1].X, y = c.Line[i - 1].Y; int f = (int)MathF.Round((c.Line[i].Y - y) / c.R);
                for (int m = 1; m < f; m++, j++) yield return (t + (m - 1) * Tread, t + m * Tread, y + m * c.R, false);
                if (i + 1 < c.Line.Count) { yield return (c.Line[i].X, c.Line[i + 1].X, c.Line[i].Y, true); j++; }
            }
        }

        /// <summary>Where the rows of columns stand along the track, from the start to the end: one height of the ground is kept for each.</summary>
        public static float[] Rows(float z0, float z1, float extra, Posts posts = null)
        {
            posts ??= Posts.Usual; float step = posts.Rows, first = FirstRow + extra + posts.Away, end0 = -z0 - posts.Last, end1 = z1 - posts.Last; int N(float end) => Math.Max(1, (int)MathF.Ceiling((end - first) / step - 1e-3f)); int n = N(end0), m = N(end1); var r = new float[n + m + 2];
            for (int i = 0; i <= n; i++) r[n - i] = -(first + (end0 - first) * i / n); for (int i = 0; i <= m; i++) r[n + 1 + i] = first + (end1 - first) * i / m;
            return r;
        }

        /// <summary>The same for any section; without a hall they are spread over its whole length.</summary>
        public static float[] Rows(StationSpec s)
        {
            Posts posts = s.Dress.Posts ?? Posts.Usual; if (!s.Bare && !s.Raised) return More(Rows(s.Z0, s.Z1, s.Extra, posts));
            float a = s.Z0 + posts.Last, c = s.Z1 - posts.Last; int n = Math.Max(1, (int)MathF.Ceiling((c - a) / posts.Rows - 1e-3f)); var r = new float[n + 1]; for (int i = 0; i <= n; i++) r[i] = a + (c - a) * i / n; return More(r);
            float[] More(float[] all) { if (s.HighEnd) { Array.Resize(ref all, all.Length + 1); all[all.Length - 1] = s.Last - MathF.Max(ModernStation.HighEndPost, posts.Last); } return all; }
        }
        readonly bool _bare;
        /// <summary>The stairs from there straight to the ground, where two elevated tracks cross; see Cross.Descent.</summary>
        public readonly Well Down;

        /// <summary>Places on a platform's middle line taken by stairs and the lift, as pairs along the track.</summary>
        public List<(float A, float B)> Taken()
        {
            if (_bare) { var d = new List<(float A, float B)>(); foreach (var o in Hatches) d.Add((o.A, o.B)); return d; } if (Inner != null) { var w = new List<(float A, float B)> { (Inner.Top, Lift + 1.35f) }; if (Hatches.Count > 0) { foreach (var o in Hatches) w.Add((o.A, o.B)); w.Sort((u, v) => u.A.CompareTo(v.A)); } return w; }
            var r = new List<(float, float)> { (-_down.Top, -_down.Foot - _down.Opening), (LiftZ - 1.35f, LiftZ + 1.35f), (_up.Foot + _up.Opening, _up.Top) };
            return r;
        }

        /// <summary>Places for the columns of a canopy from z0 to z1: beside stairs and lift, never in them, nor in the way of who comes up a stair.</summary>
        public float[] Columns(float z0, float z1, float bay)
        {
            var r = new List<float>(); float from = z0 + 1f; const float room = 0.5f;
            void Fill(float a, float b) { if (b - a < 0.5f) { r.Add((a + b) / 2f); return; } int n = Math.Max(1, (int)MathF.Ceiling((b - a) / bay - 0.15f)); for (int i = 0; i <= n; i++) r.Add(a + (b - a) * i / n); }
            const float exit = 2.4f; var taken = new List<(float A, float B)>(); foreach (var (p, q) in Taken()) if (Hatches.Exists(o => o.Out > 0 && o.A == p)) taken.Add((p, q + exit)); else if (_bare) taken.Add((p - exit, q)); else taken.Add((Inner != null || p == -_down.Top ? p - exit : p, Inner == null && q == _up.Top ? q + exit : q)); if (_gaps.Count > 0) { taken.AddRange(_gaps); taken.Sort((u, v) => u.A.CompareTo(v.A)); }
            foreach (var (a, b) in taken) { if (a - room > from) Fill(from, a - room); from = MathF.Max(from, b + room); }
            if (z1 - 1f > from) Fill(from, z1 - 1f); return r.ToArray();
        }

        public bool Free(float a, float b) { foreach (var (p, q) in Taken()) if (a < q && b > p) return false; foreach (var (p, q) in _gaps) if (a < q && b > p) return false; return true; }

        /// <summary>Openings in the backs of the platforms, see Cross: no column there either.</summary>
        readonly List<(float A, float B)> _gaps = new List<(float, float)>();

        /// <summary>Where people go on from the gates to both rows, from the middle: as near to the gates as the columns under the tracks and the lifts allow.</summary>
        public static float Aisle(Layout plan, int side)
        {
            float first = GateX + plan.Shift - 1.7f;
            for (float x = first; x > 3.1f; x -= 0.05f)
            {
                bool free = true; foreach (float t in plan.Tracks) free &= MathF.Abs(side * x - t) > 1.1f; foreach (Layout.Platform p in plan.Platforms) free &= MathF.Abs(side * x - p.StairX) > 1.65f; if (free) return x;
            }
            return first;
        }

        public static float HallX(Layout plan) => PlainHallX + plan.Shift;
    }
}
