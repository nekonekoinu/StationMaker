using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A rectangle of ground that has to be level under a building. By itself the game levels it on a building's lot and up to 8 m beyond, and the lot of a station is only
    /// the small square before it: under a hall farther away the ground stayed as it was, which showed where the floor lies lower than that.
    /// </summary>
    public readonly struct LevelGround
    {
        /// <summary>Its middle in map coordinates, as high as the ground has to be; which way its z looks there (radians, 0 = +z, positive to the right).</summary>
        public readonly Vector3 At; public readonly float Heading;
        /// <summary>Half of what it measures along its x and z, in 0.1 m.</summary>
        public readonly int HalfX, HalfZ;
        public LevelGround(Vector3 at, float heading, float halfX, float halfZ) { At = at; Heading = heading; HalfX = (int)MathF.Ceiling(halfX * 10f - 0.01f); HalfZ = (int)MathF.Ceiling(halfZ * 10f - 0.01f); }

        /// <summary>Is this place on it?</summary>
        public bool Has(Vector3 p, float more = 0f)
        {
            float x = p.X - At.X, z = p.Z - At.Z, s = MathF.Sin(Heading), c = MathF.Cos(Heading); return MathF.Abs(x * c - z * s) <= HalfX / 10f + more && MathF.Abs(x * s + z * c) <= HalfZ / 10f + more;
        }

        /// <summary>The smallest one with these places on it, all in map coordinates; along: which way its z looks.</summary>
        internal static LevelGround Around(IEnumerable<Vector3> places, Vector3 along, float height, float more)
        {
            float h = MathF.Atan2(along.X, along.Z), s = MathF.Sin(h), c = MathF.Cos(h), x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (Vector3 p in places) { float x = p.X * c - p.Z * s, z = p.X * s + p.Z * c; x0 = MathF.Min(x0, x); x1 = MathF.Max(x1, x); z0 = MathF.Min(z0, z); z1 = MathF.Max(z1, z); }
            float mx = (x0 + x1) / 2f, mz = (z0 + z1) / 2f; return new LevelGround(new Vector3(mx * c + mz * s, height, -mx * s + mz * c), h, (x1 - x0) / 2f + more, (z1 - z0) / 2f + more);
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The ground is stored for every 3.5 m: that much farther out it is level too, so that it does not rise yet inside of the walls.</summary>
        const float Beyond = 1.5f;

        /// <summary>
        /// All that a station needs: under a hall beneath the tracks whose floor was lowered for the headroom, and under the classic halls, which may stand where the ground is up to
        /// 2 m higher or lower. (Beside a platform the ground has to be even as it is, and at the end of the tracks the lot is as large as the hall.)
        /// </summary>
        public static List<LevelGround> GroundsOf(StationShape shape)
        {
            var r = new List<LevelGround>(); if (shape.Over != null || shape.Guest != null || !shape.Works) return r;
            for (int i = 0; i < shape.Sections.Count; i++)
            {
                StationShape.Section o = shape.Sections[i]; StationSpec s = o.Spec; if (o.Bare || o.Gate) continue;
                if (s.Grand != null) GroundsOver(s, r);
                else if (o.Elevated && (s.Flank != null || i == 0 && s.Inside && Headroom(s) <= GoodRoom + 0.02f)) GroundsUnder(s, r);
            }
            return r;
        }

        /// <summary>Under a hall over the tracks the ground is level by the tracks; the rooms at the street are beside them.</summary>
        static void GroundsOver(StationSpec s, List<LevelGround> r)
        {
            GrandHall g = s.Grand; Matrix4x4 frame = GrandHall.Frame(s.Line);
            foreach (int side in new[] { -1, 1 })
            {
                float inner = g.Dug ? Cut.Wall(s.Plan, side) + Cut.Thick + 0.15f : g.Outer + 0.4f, outer = !g.Dug ? g.FaceX : side == s.Front ? g.FaceX + GrandHall.Run(g.Rise(side)) + 0.6f : g.Face(side) + 0.3f; if (outer < inner + 1f) continue;
                Vector3 On(float x, float z) => StationShape.ToMap(s.Line, Vector3.Transform(new Vector3(side * x, g.Ground(side), z), frame));
                r.Add(LevelGround.Around(new[] { On(inner, -g.FaceZ - Beyond), On(inner, g.FaceZ + Beyond), On(outer + Beyond, 0f) }, On(0f, 1f) - On(0f, 0f), On(0f, 0f).Y, 0f));
            }
        }

        static void GroundsUnder(StationSpec s, List<LevelGround> r)
        {
            float x = Viaduct.HallX(s.Plan), z = Viaduct.End(s.Extra); Vector3 On(float u, float v) => StationShape.ToMap(s.Line, s.Line.Map(new Vector3(u, s.Floor, v)));
            var hall = new List<Vector3>(); for (int i = 0; i <= 12; i++) foreach (int side in new[] { -1, 1 }) hall.Add(On(side * x, z * (i / 6f - 1f)));       // it bends with the track
            float y = On(0f, 0f).Y; Vector3 along = On(0f, 0.5f) - On(0f, -0.5f); Flank q = s.Flank;
            if (q != null)
            {
                Vector3 o = On(q.Side * q.Wall, 0f), d = On(q.Side * (q.Wall + 1f), 0f) - o; d.Y = 0f; d = Vector3.Normalize(d); along = new Vector3(-d.Z, 0f, d.X); foreach (int g in new[] { -1, 1 }) hall.Add(o + along * (g * Flank.Half));      // with the lobby
                ClassicForm c = q.Form; Vector3[] house;
                if (c.Turn != 0) { TurnedPlace t = Turned(s, q.Side, s.Line); Vector3 At(float u, float v) => StationShape.ToMap(s.Line, t.At(u, v)); house = new[] { At(-c.Half, -c.Porch), At(-c.Half, c.Back), At(c.Half, -c.Porch), At(c.Half, c.Back) }; }
                else { d = q.Out(d); Vector3 w = new Vector3(-d.Z, 0f, d.X) * c.Half; house = new[] { o - w, o + w, o - w + d * c.Deep, o + w + d * c.Deep }; }
                r.Add(LevelGround.Around(house, house[1] - house[0], y, Beyond));
            }
            r.Add(LevelGround.Around(hall, along, y, Beyond));
        }
    }
}
