using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The way in through an end wall of the hall under elevated tracks, for a street that passes under the station (StationSpec.Toward), in place of
    /// the ones to its sides or together with them (Flanks): a door, a row of gates across the hall behind it, and before it a square that lies under the tracks.
    /// People walk here, so none of it may change once stations of this kind are in a save.
    /// </summary>
    public sealed class EndDoor
    {
        /// <summary>The hall has to be at least so much longer than usual.</summary>
        public const float LeastExtra = 7.5f;
        /// <summary>From the end of the hall to the gates, to where people turn aside behind them, and to where they are at the ways to the stairs.</summary>
        public const float ToGates = 6.6f, ToTurn = 7.9f, ToAisle = 10.4f;
        /// <summary>Half the door; from the wall to the square; half the row of gates.</summary>
        public const float Half = 1.95f, Gap = 0.4f, Gates = 2.5f;
        /// <summary>From the end of the hall to the far edge of the square, where the street may begin.</summary>
        public const float Reach = Gap + Walkways.LotDepth * 8f;

        /// <summary>1: at the end of the hall towards the end of the station, -1: at the other. End: how far that is from the middle.</summary>
        public readonly int Side; public readonly float End;
        /// <summary>The middle of the door across the station, and the gates along it.</summary>
        public readonly float X; public float Row => Side * (End - ToGates);
        /// <summary>Free on either side of the door, before the hall, for its roof.</summary>
        public readonly float Left, Right;

        public EndDoor(StationSpec s)
        {
            Side = s.Toward; End = Viaduct.End(s.Extra); Posts posts = s.Dress.Posts ?? Posts.Usual; X = Middle(s.Plan, posts, Side, s.Extra) ?? throw new ArgumentException("no room for a door at the end"); Left = Right = 2.4f;
            foreach (Layout.Platform p in s.Plan.Platforms) { float d = Crossing.ColumnX(p, posts) - X, room = MathF.Abs(d) - posts.Island - 0.1f; if (posts.None) continue; if (d > 0f) Right = MathF.Min(Right, room); else Left = MathF.Min(Left, room); }
        }

        /// <summary>As near to the middle as the columns under the tracks and before the hall allow, also where the tracks run apart or together; null = nowhere.</summary>
        public static float? Middle(Layout plan, Posts posts, int side, float extra)
        {
            posts ??= Posts.Usual; float most = Viaduct.HallX(plan) - 3.2f, end = Viaduct.End(extra); float[] inside = plan.Spread == null ? new[] { 0f } : new[] { side * (end - ToTurn), side * end }; float before = plan.Spread == null ? 0f : side * (end + 0.5f + posts.Away);
            foreach (float room in new[] { 2f, 1.5f, 1.15f }) for (int k = 0; k * 0.05f <= most; k++) foreach (int g in new[] { 1, -1 })
            {
                float x = g * k / 20f; bool free = true; foreach (float z in inside) { float at = plan.At(x, z); foreach (float t in plan.Tracks) free &= MathF.Abs(at - plan.At(t, z)) > room - 0.001f; }
                if (free && !posts.None) { float at = plan.At(x, before); foreach (Layout.Platform p in plan.Platforms) free &= MathF.Abs(at - plan.At(Crossing.ColumnX(p, posts), before)) > MathF.Max(1.6f, posts.Island + 0.75f) - 0.001f; }
                if (free) return x;
            }
            return null;
        }

        /// <summary>From the middle of this hall to the middle of the next one on the side of the door: nothing of that one stands on the square.</summary>
        public static float LeastTo(float extra, bool elevated, bool gate) => Viaduct.End(extra) + Reach + 1f + (elevated ? Viaduct.End(extra) : gate ? ModernStation.HouseSide : 7.5f + extra + 8f);

        /// <summary>Is a place in the hall, or before it, on the way in? Seen from the middle of the hall; more: so much farther from it.</summary>
        public bool Before(float z, float more = 0f) => Side * z > End - more && Side * z < End + Reach + more;
    }

    public sealed partial class Walkways
    {
        readonly EndDoor _end;

        /// <summary>The square before the door, in the middle of the lot, and the way on to the street.</summary>
        void EndSquare()
        {
            const float inset = 0.3f; float x = LotWidth * 4f - inset, z = LotDepth * 4f; Squares.Add(new[] { new Vector3(-x, 0f, inset - z), new Vector3(-x, 0f, z - inset), new Vector3(x, 0f, z - inset), new Vector3(x, 0f, inset - z) });
            Vector3 a = new Vector3(0f, 0f, z - 2.4f), d = new Vector3(0f, 0f, z); Paths.Add(new Ground { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, Level = true });
            foreach (float at in new[] { -2.5f, 2.5f }) Doors.Add(new Place { P = new Vector3(at, 0f, z - 1.2f), Heading = 0f });
        }

        /// <summary>In through the end wall and the gates, there to both ways along the hall, and on these past the feet of all stairs.</summary>
        void ByEnd(StationSpec s, Viaduct v, Func<float, float, Vector3> on)
        {
            EndDoor e = _end; int g = e.Side, outside = Node(), gate = Node(), last = Node(); float x = e.X; EndSquare();
            // the rows across the hall, one at the feet of each lot of stairs, as one comes to them
            var rows = new List<(float Z, Well Of)> { (-Viaduct.RowZ, v.Inner) }; foreach (Well w in v.More) rows.Add((w.Z(-Viaduct.RowZ), w)); if (v.Rising != null) rows.Add((v.Rising.Row, null)); rows.Sort((a, b) => g * b.Z.CompareTo(a.Z));
            Link(outside, gate, on(x, g * (e.End + EndDoor.Gap + 0.9f)), on(x, e.Row)); var aisles = new List<(float X, int Node)>(); float at;
            if (g * rows[0].Z > e.End - EndDoor.ToAisle - 0.1f) { at = rows[0].Z; Link(gate, last, on(x, e.Row), on(x, at)); }        // straight on to the first stairs
            else
            {
                Link(gate, last, on(x, e.Row), on(x, g * (e.End - EndDoor.ToTurn))); at = g * (e.End - EndDoor.ToAisle);
                foreach (int side in new[] { 1, -1 }) { float to = side * Viaduct.Aisle(s.Plan, side); int n = Node(); Vector3 p = on(x, g * (e.End - EndDoor.ToTurn)), q = on(to, at); p = M(p.X, p.Y, p.Z); q = M(q.X, q.Y, q.Z); Ways.Add(new Way { A = p, B = Vector3.Lerp(p, q, 1f / 3f), C = Vector3.Lerp(p, q, 2f / 3f), D = q, From = last, To = n }); aisles.Add((to, n)); }
            }
            for (int i = 0; i < rows.Count; i++)
            {
                float z = rows[i].Z; var row = new List<(float X, int Node)>();
                if (aisles.Count == 0)
                {
                    row.Add((x, last)); foreach (int side in new[] { 1, -1 }) { float to = side * Viaduct.Aisle(s.Plan, side); if (MathF.Abs(to - x) < 0.6f) aisles.Add((x, last)); else if (i + 1 < rows.Count) { int n = Node(); row.Add((to, n)); aisles.Add((to, n)); } }
                }
                else for (int k = 0; k < aisles.Count; k++)
                {
                    var (ax, from) = aisles[k]; int parts = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(z - at) / 9f)); for (int j = 1; j <= parts; j++) { int here = Node(); Link(from, here, on(ax, at + (z - at) * (j - 1) / parts), on(ax, at + (z - at) * j / parts)); from = here; }
                    aisles[k] = (ax, from); row.Add((ax, from));
                }
                // in at the sides as well: through gates of their own, and to this row
                if (rows[i].Of == v.Inner) foreach (int side in new[] { Front, -Front })
                {
                    if (!s.Exit(side)) continue; int street = Node(), through = Node(), n = -1; float to = side * Viaduct.Aisle(s.Plan, side); foreach (var (rx, node) in row) if (MathF.Abs(rx - to) < 0.6f) { n = node; to = rx; }
                    if (n < 0) { n = Node(); row.Add((to, n)); } Link(street, through, on(side * (SquareX0 + 0.9f), Well.GateZ), on(to, Well.GateZ)); Link(through, n, on(to, Well.GateZ), on(to, z)); Square(side);
                }
                at = z; if (rows[i].Of == null) UpRising(s, v.Rising, row, on); else UpWells(s, rows[i].Of, z, row, on);
            }
        }
    }

    public static partial class ModernStation
    {
        /// <summary>What belongs to the door in the end wall: gates and the glass beside them across the whole hall, machines before them, a roof over the door and the name.</summary>
        static void EndGates(MeshBuilder b, StationSpec s, EndDoor e, Ceiling top, float y1, bool tight, float eave)
        {
            float f = s.Floor, wall = f + 0.02f, X = Viaduct.HallX(s.Plan), z = e.Row, x = e.X; int g = e.Side; const int posts = 6;
            for (int i = 0; i < posts; i++)     // people walk through the middle lane
            {
                float at = x + (i - (posts - 1) / 2f) * 0.95f; b.Box(at - 0.11f, at + 0.11f, wall, wall + 0.98f, z - 0.85f, z + 0.85f, Mat.Stainless, 0.03f); b.Box(at - 0.10f, at + 0.10f, wall + 0.98f, wall + 1.02f, z - 0.80f, z + 0.80f, Mat.SteelDark, 0.01f);
                foreach (int o in new[] { -1, 1 }) b.Quad(P(at - 0.05f, wall + 0.55f, z + o * 0.852f), P(at + 0.05f, wall + 0.55f, z + o * 0.852f), P(at + 0.05f, wall + 0.65f, z + o * 0.852f), P(at - 0.05f, wall + 0.65f, z + o * 0.852f), P(0, 0, o), Mat.WhiteLine);
            }
            foreach (int o in new[] { -1, 1 }) Guard(b, P(x + o * EndDoor.Gates, wall, z), P(o * (X - 0.1f), wall, z));
            float over = top.Over(x - 2f, x + 2f); if (over - f > 2.95f)
            {
                b.Box(x - 1.9f, x + 1.9f, wall + 2.35f, wall + 2.85f, z - 0.06f, z + 0.06f, Mat.SteelDark, 0.01f); foreach (int o in new[] { -1, 1 }) { b.Cylinder(P(x + o * 1.7f, wall + 2.85f, z), P(x + o * 1.7f, top.At(x + o * 1.7f), z), 0.016f, Mat.SteelDark, -1, 6); b.SignFace(P(x, wall + 2.6f, z + o * 0.065f), P(0, 0, o), 1.9f, 0.475f, SignGates); }
            }
            // machines along the glass, on the side with more room
            int by = x > 0f ? -1 : 1; for (int i = 0; i < 4; i++)
            {
                float at = x + by * (EndDoor.Gates + 0.9f + i), zm = z + g * 0.42f; if (MathF.Abs(at) > X - 0.8f) break;
                b.Box(at - 0.44f, at + 0.44f, wall, wall + 1.75f, zm - 0.30f, zm + 0.30f, Mat.SteelWhite, 0.02f); b.SignFace(P(at, wall + 1.20f, zm + g * 0.304f), P(0, 0, g), 0.74f, 0.74f, TicketMachine);
            }
            // a flat roof over the door
            float Z = e.End, front = top.Over(x - 2f, x + 2f), cy = MathF.Min(f + 3.05f, front - 0.02f), reach = 1.9f, a = x - e.Left, c = x + e.Right; float z0 = MathF.Min(g * Z, g * (Z + reach)), z1 = MathF.Max(g * Z, g * (Z + reach)), in0 = g > 0 ? z0 : z0 + 0.1f, in1 = g > 0 ? z1 - 0.1f : z1;
            b.Box(a, c, cy, cy + 0.20f, z0, z1, Mat.SteelWhite, 0.02f); b.Quad(P(a + 0.1f, cy - 0.004f, in0), P(c - 0.1f, cy - 0.004f, in0), P(c - 0.1f, cy - 0.004f, in1), P(a + 0.1f, cy - 0.004f, in1), -Vector3.UnitY, Mat.Wood);
            b.LampRow(P(a + 0.5f, cy - 0.1f, g * (Z + 1f)), P(c - 0.5f, cy - 0.1f, g * (Z + 1f)), 2f, 0.8f);
            foreach (float at in new[] { a + 0.2f, c - 0.2f }) b.Beam(P(at, f - 0.3f, g * (Z + reach - 0.25f)), P(at, cy, g * (Z + reach - 0.25f)), 0.12f, 0.12f, Mat.SteelWhite);
            // the name: on the edge of the hall's roof, or where there is none under a low viaduct on that of the door
            if (!tight) { float n = MathF.Min(g * (Z + eave + 0.05f), g * (Z + eave + 0.15f)); b.Box(x - 3.2f, x + 3.2f, y1 - 0.62f, y1 + 0.2f, n, n + 0.1f, Mat.SteelDark, 0.02f); b.NameFace(P(x, y1 - 0.21f, g * (Z + eave + 0.158f)), P(0, 0, g), 6.2f, 0.775f, false); }
        }
    }
}
