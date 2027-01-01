using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What fills a hall that is longer than usual (StationSpec.Extra). The usual hall stays as it is in the middle, with its gates
    /// and lifts; only the stairs move out with the ends. Nothing here may stand where people walk: that is straight along the
    /// stairs' middles to the gates, and on the ground across the tracks at Viaduct.RowZ.
    /// </summary>
    public static partial class ModernStation
    {
        static readonly Matrix4x4 s_Round = Matrix4x4.CreateScale(-1f, 1f, -1f);     // half a turn

        static void Seats(MeshBuilder b, float x, float y, float z)
        {
            for (int i = 0; i < 2; i++)
            {
                float a = x - 2.2f + i * 2.5f; b.Box(a, a + 1.9f, y + 0.38f, y + 0.46f, z - 0.3f, z + 0.3f, Mat.Wood, 0.015f);
                foreach (float o in new[] { 0.25f, 1.55f }) b.Box(a + o, a + o + 0.1f, y, y + 0.38f, z - 0.2f, z + 0.2f, Mat.SteelDark, 0.01f);
            }
        }

        /// <summary>The hall over the tracks. shop, seats: their middle across the station, not a number where there is no room.</summary>
        static void LongHall(MeshBuilder b, StationSpec s, float shop, float seats)
        {
            float f = s.Floor, X = s.HallX, Z = s.HallEnd, shift = s.Plan.Shift; Func<float, float, float, float, bool> free = FreeOfWays(s);
            foreach (int g in new[] { -1, 1 })
            {
                // glass from the gates to both ends: inside it one has a ticket, outside is the way to the street
                b.X = Matrix4x4.CreateScale(g, 1f, 1f); float x = 9.45f + shift;
                Guard(b, P(x, f, 0.55f), P(x, f, Z - 0.12f)); Guard(b, P(x, f, -5.05f), P(x, f, -Z + 0.12f));
                int k = 0; for (float z = -Z + 2.0f; z < -7.0f; z += 3.4f) AlongGlass(b, X, f, z, k++, SeedOf(s) % 97 + g + 1);
            }
            if (!float.IsNaN(shop))
            {
                // facing the one at the other end; in the longest hall two more, back to back, in the middle of each half
                b.X = s_Round; Kiosk(b, -shop - 2.6f, -shop + 2.6f, f, -Z + 0.35f);
                if (s.Extra > 12f) for (float z = 11.4f; z < Z - 7f; z += 15f) foreach (int g in new[] { -1, 1 }) { if (!free(shop - 2.6f, shop + 2.6f, g * z, 2.2f)) continue; b.X = Matrix4x4.CreateTranslation(0f, 0f, g * z); Kiosk(b, shop - 2.6f, shop + 2.6f, f, 0f); b.X = s_Round * b.X; Kiosk(b, -shop - 2.6f, -shop + 2.6f, f, 0f); }
            }
            b.X = Matrix4x4.Identity;
            if (!float.IsNaN(seats)) foreach (int g in new[] { -1, 1 }) foreach (float z in Rests(s.Extra, Z)) if (free(seats - 2.2f, seats + 2.2f, g * z, 0.4f)) Seats(b, seats, f, g * z);
        }

        /// <summary>
        /// Is there nobody walking between x0 and x1, so far before and behind z? In a very long hall that bends, the ways from the gates to the
        /// stairs come nearer to its middle than in the shorter ones, in which everything has its place and nothing is asked.
        /// </summary>
        static Func<float, float, float, float, bool> FreeOfWays(StationSpec s)
        {
            if (s.Extra <= 15f) return (x0, x1, z, deep) => true;
            var at = new List<Vector2>(); var w = new Walkways(s, s.Front, s.Back);
            foreach (Walkways.Way u in w.Ways)
            {
                int n = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(u.A, u.D) / 0.5f));
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n, r = 1f - t; Vector3 p = w.ToModel(u.A * (r * r * r) + u.B * (3f * r * r * t) + u.C * (3f * r * t * t) + u.D * (t * t * t));
                    if (MathF.Abs(p.Y - s.Floor) < 2f) at.Add(new Vector2(p.X, p.Z));
                }
            }
            return (x0, x1, z, deep) =>
            {
                for (float x = x0; x <= x1 + 0.01f; x += (x1 - x0) / 8f) for (int i = -2; i <= 2; i++)
                {
                    Vector3 p = s.Line.Map(P(x, 0f, z + deep * i / 2f)); foreach (Vector2 q in at) if (Vector2.DistanceSquared(q, new Vector2(p.X, p.Z)) < 0.81f) return false;
                }
                return true;
            };
        }

        /// <summary>Before and behind each pair of shops.</summary>
        static IEnumerable<float> Rests(float extra, float Z)
        {
            if (extra <= 12f) { yield return 7.9f; yield break; }
            for (float z = 7f; z < Z - 5f; z += 15f) { yield return z; if (z + 9.4f < Z - 5f) yield return z + 9.4f; }
        }

        /// <summary>The platforms under it, which have no canopy there: a glass wall along the back, benches, and what the wires hang from.</summary>
        static void LongDeck(MeshBuilder b, StationSpec s, List<float> girders)
        {
            float Z = s.HallEnd, f = s.Floor; string[] things = { "bench", "vending", "bench" };
            foreach (Face face in Faces(s))
            {
                b.X = face.X; bool island = face.Of.Island; float inner = s.Edge + face.Half;
                if (!island && s.Cut == null) WindWall(b, s, -Z + 0.3f, Z - 0.3f, 0f);
                var at = new Spot { S = s, H = s.PlatformTop, Back = island ? inner - 0.02f : s.Outer - 0.30f, Number = (face.Of.Island ? s.Plan.Number(face.Track) : s.Plan.Number(face.Of)) };
                for (int k = 0; 4.1f + k * 6.05f < Z - 1.5f; k++) foreach (int g in new[] { -1, 1 }) PutThing(b, s, face, at, inner, things[k % 3], g * (4.1f + k * 6.05f));
            }
            b.X = Matrix4x4.Identity; if (b.Lod == 2) return;
            foreach (float t in s.Plan.Tracks) foreach (float z in girders)
            {
                if (z == 0f) continue; b.Hold(P(t, 0f, z));
                b.Cylinder(P(t, f - 1.08f, z), P(t, f - 1.38f, z), 0.065f, Mat.SteelDark, 0.065f, 10); b.Cylinder(P(t, f - 1.38f, z), P(t, 6.0f, z), 0.028f, Mat.Alu, 0.028f, 8); b.Release();
            }
        }

        /// <summary>The hall on the ground: shops along both ends, seats before them, benches and machines along the walls to the street. Heights are level; wall = its floor.</summary>
        static void LongGround(MeshBuilder b, StationSpec s, float Z, float wall, Func<float, float, float> room)
        {
            Layout plan = s.Plan; float X = Viaduct.HallX(plan); var shops = new List<float>(); const float half = 2.6f; EndDoor door = s.Toward == 0 ? null : new EndDoor(s);
            bool Free(float x) { if (!s.Inside) foreach (Layout.Platform p in plan.Platforms) if (MathF.Abs(x - p.StairX) < half + StairHalf + 0.4f) return false; return true; }      // the stairs outside begin there
            for (float x = -X + half + 0.5f; x <= X - half - 0.4f; x += 0.1f) if ((shops.Count == 0 || x - shops[shops.Count - 1] > 2f * half + 0.3f) && Free(x)) shops.Add(x);
            float over = shops.Count == 0 ? 0f : (X - half - 0.5f - shops[shops.Count - 1]) / 2f; if (s.Inside) for (int i = 0; i < shops.Count; i++) shops[i] += over;       // the row in the middle
            foreach (int g in new[] { -1, 1 })
            {
                foreach (float x in shops)
                {
                    if (door != null && door.Side == g) { if (MathF.Abs(x - door.X) > 2.2f + EndDoor.Half + 0.6f) Seats(b, x, wall, g * (Z - 1.3f)); continue; }       // the way in, with glass on both sides that one sees through
                    if (s.Cross != null && s.Cross.Waits && g == s.Cross.Towards) continue;       // there it is open to the place under the lower platforms
                    if (s.Cross?.Door is Cross.Way w && w.End == g && MathF.Abs(x - w.X) < half + 1.3f) continue;       // people go on through the wall there
                    b.X = g < 0 ? Matrix4x4.Identity : s_Round; Kiosk(b, -g * x - half, -g * x + half, wall, -Z + 0.35f, room(x - half, x + half)); b.X = Matrix4x4.Identity;
                    Seats(b, x, wall, g * (Z - 5.3f)); if (s.Extra > 12f) Seats(b, x, wall, g * (Z - 8f));
                }
                b.X = Matrix4x4.CreateScale(g, 1f, 1f); int seed = SeedOf(s) % 97 + g + 1;
                for (float z = 11.3f; z < Z - 4f; z += 3.4f) foreach (int e in new[] { -1, 1 }) if (door == null || MathF.Abs(e * z - door.Row) > 1.9f) AlongGlass(b, X, wall, e * z, (int)(z / 3.4f) * 2 + (e > 0 ? 7 : 0), seed);
            }
            b.X = Matrix4x4.Identity;
        }
    }
}
