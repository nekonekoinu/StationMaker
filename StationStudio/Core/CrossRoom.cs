using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class StationSpec
    {
        /// <summary>The floor between two tracks that cross, see Cross.Room: how high it is wanted, from the track in the middle; the stairs in the hall have a landing there.</summary>
        public float? MidFloor;
    }

    /// <summary>
    /// The floor between the two tracks: a storey of the station's building, right under the viaduct, that goes on from the hall over the lower platforms.
    /// The stairs in the hall stop at it, and short ones lead from its sides down to every lower platform. Its columns stand beside these, never on them.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>In the frame of the upper station; "Level" ones from its track in the middle.</summary>
        public sealed class Room
        {
            public float Wanted, Asked, Level;                 // the floor: as asked for, and where the stairs have a landing
            public int End;                             // the hall ends towards the lower tracks at +1 or -1 of the track
            public float X0, X1;                        // the walls to both sides
            public float Hall, Last;                    // from the end wall of the storeys over the hall to the other end
            /// <summary>So far go this storey and those over it: farther than the other end where the building goes on up to the shops, see Lobby.</summary>
            public float To;
            public float Z0 => MathF.Min(-Hall, To); public float Z1 => MathF.Max(-Hall, To);
            /// <summary>Where the building stands on the ground beyond the hall: X, along the track. "Off": the numbers of those that cannot be there.</summary>
            public readonly List<Vector2> Legs = new List<Vector2>();
            /// <summary>The lower platforms and tracks lie between these at both walls, along the upper track.</summary>
            public float Near0, Near1, Far0, Far1;
        }

        /// <summary>From the lower tracks to the floor over them: the wires, and what carries the floor; from the floor to the viaduct at least; half the storeys over the hall without extra length.</summary>
        public const float RoomClear = 7.85f, RoomHigh = 2.85f, Girder = 0.65f; const float FarEdge = 1.6f, Longest = 80f;
        public Room Middle { get; private set; }

        /// <summary>How much higher than the lower one the upper track has to be for it.</summary>
        public static float RoomNeeds => RoomClear + RoomHigh - Viaduct.DeckUnder + 0.1f;

        Room RoomOf(float? wanted)
        {
            if (Lower.Bridge != 0f) return null; Layout plan = _upper.Plan, under = Lower.Plan; StationSpec up = _upper.Spec; if (!_under.Locate(Up(0f, 0f, 0f), out float near, out _, out _, 500f)) return null; int to = MathF.Sign(near); if (to == 0) return null;
            var r = new Room { X0 = -ModernStation.UpperWall(plan, -1), X1 = ModernStation.UpperWall(plan, 1) }; float first = to > 0 ? under.RightSide ? under.Platforms[under.Platforms.Length - 1].X1 : under.Tracks[under.Tracks.Length - 1] + 2.6f : under.LeftSide ? under.Platforms[0].X0 : under.Tracks[0] - 2.6f, last = to < 0 ? under.RightSide ? under.Platforms[under.Platforms.Length - 1].X1 : under.Tracks[under.Tracks.Length - 1] + 2.6f : under.LeftSide ? under.Platforms[0].X0 : under.Tracks[0] - 2.6f;
            float high = 0f; bool any = false;
            float Before(float edge, float x, float z) { if (!_under.Locate(Up(x, 0f, z), out float across, out _, out float at, 500f)) return float.NaN; float c = Math.Clamp(at, _low.Z0, _low.Z1); high = any ? MathF.Max(high, _low.Rise(c)) : _low.Rise(c); any = true; return to * (across - under.At(edge, c)); }
            float end = Viaduct.End(up.Extra); r.End = Before(first, 0f, end) < Before(first, 0f, -end) ? 1 : -1; r.Hall = r.End * ModernStation.UpperEnd(up.Extra); any = false;
            // beyond an edge of the lower platforms, along a line x of the upper station
            float Where(float edge, float x)
            {
                float z = r.End * end; int i = 0; for (; i < 400; i++) { float d = Before(edge, x, z); if (float.IsNaN(d)) return float.NaN; if (d <= 0f) break; z += r.End * 0.25f; } if (i == 0 || i == 400) return float.NaN;
                float a = z - r.End * 0.25f; for (int k = 0; k < 12; k++) { float m = (a + z) / 2f; if (Before(edge, x, m) > 0f) a = m; else z = m; } return MathF.Round(z, 2);
            }
            r.Near0 = Where(first, r.X0); r.Near1 = Where(first, r.X1); r.Far0 = Where(last, r.X0); r.Far1 = Where(last, r.X1); if (float.IsNaN(r.Near0 + r.Near1 + r.Far0 + r.Far1)) return null;
            r.Last = MathF.Round(r.End * (MathF.Max(r.End * r.Far0, r.End * r.Far1) + FarEdge), 2); r.To = r.Last; if (r.End * r.Last > (r.End > 0 ? up.PlatformEnd : -up.Z0) - 0.5f || r.End * (r.Last - r.Hall) > Longest) return null;
            // its height: over the wires, at a landing of the stairs, and with room under the viaduct
            r.Wanted = wanted ?? MathF.Ceiling((high + RoomClear) * 100f) / 100f; float down = _low.Origin.Y - _up.Origin.Y; Well w; try { w = new Well(up, r.Wanted + down); } catch (ArgumentException) { return null; } r.Level = w.Stop; r.Asked = r.Wanted + down;
            if (r.Level - down - high < RoomClear - 0.02f || ModernStation.LowestDeck(_up, r.Z0, r.Z1) - r.Level < RoomHigh) return null;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? r.X1 + 0.41f : r.X0 - 0.41f, n = r.End * (g > 0 ? r.Near1 : r.Near0) - 0.95f, f = r.End * (g > 0 ? r.Far1 : r.Far0) + 0.85f; if (n > end + 1.2f) r.Legs.Add(new Vector2(x, r.End * n)); r.Legs.Add(new Vector2(x, r.End * f));
            }
            return r;
        }

        /// <summary>Openings in its side walls, along the upper track.</summary>
        public List<(float A, float C)> Doors(int side) => Middle == null ? new List<(float, float)>() : Stairs.Where(s => s.Side == side).Select(s => (s.Gap0, s.Gap1)).OrderBy(g => g.Item1).ToList();

        /// <summary>Is this leg there? Not where the way from the hall to the near platform is; the hall is right beside it then.</summary>
        public bool Stands(int leg)
        {
            if (Kept.Without.Contains(leg) || Kept.Clear && Aloft /* the building carries it */) return false; Vector2 q = Middle.Legs[leg]; return Door == null || !(q.X > MathF.Min(Door.In, Door.Out) - 1f && q.X < MathF.Max(Door.In, Door.Out) + 1f && Door.End * q.Y < Door.End * Door.ZX + 1f);
        }

        /// <summary>The places of its legs in the map, at the height of the ground at the hall; the numbers go to Record.Without.</summary>
        public static List<Vector3> LegsOf(StationShape upper, Record kept)
        {
            var c = new Cross(upper, kept); var r = new List<Vector3>(); if (c.Middle != null) foreach (Vector2 q in c.Middle.Legs) { Vector3 p = c.Up(q.X, 0f, q.Y); p.Y = c._up.Origin.Y + upper.Floor; r.Add(p); } return r;
        }
    }

    public static partial class ModernStation
    {
        /// <summary>Half the storeys over the hall, along the track, and how far their walls are from the middle on one side: just inside the edge of what is above, and never outside the hall.</summary>
        public static float UpperEnd(float extra) => UsualUpZ + extra;
        public static float UpperWall(Layout plan, int g)
        {
            float e = g * plan.Tracks[g > 0 ? plan.Tracks.Length - 1 : 0] + Viaduct.DeckEdge; foreach (Layout.Platform p in plan.Platforms) e = MathF.Max(e, g > 0 ? p.X1 : -p.X0); return MathF.Min(Viaduct.HallX(plan) - 0.1f, e - 0.45f);
        }

        /// <summary>The lowest underside of the viaduct from z0 to z1, from the track in the middle.</summary>
        public static float LowestDeck(Alignment line, float z0, float z1) { float low = line.Rise(z1); for (float z = z0; z < z1; z += 1f) low = MathF.Min(low, line.Rise(z)); return Viaduct.DeckUnder - 0.04f + low; }

        /// <summary>Where the storey over that floor begins, from the track in the middle; null when there is only the viaduct.</summary>
        internal static float? NextStorey(Alignment line, Cross.Room r) { float y = r.Level - 0.05f, deck = LowestDeck(line, r.Z0, r.Z1); int n = Math.Max(1, (int)MathF.Round((deck - y) / Storey)); return n < 2 ? (float?)null : y + (deck - y) / n; }

        /// <summary>The storeys over the hall when one of them goes on over the lower tracks; from = the hall's roof.</summary>
        static void UpstairsOver(MeshBuilder b, StationSpec s, Cross.Room r, float from)
        {
            Layout plan = s.Plan; float x0 = r.X0, x1 = r.X1, z0 = r.Z0, z1 = r.Z1, y = r.Level - 0.05f, deck = LowestDeck(s.Line, z0, z1), end = UpperEnd(s.Extra), lift = Viaduct.LiftOf(s); List<Hole> shafts = Shafts(s); int e = r.End;
            b.X = Matrix4x4.Identity; b.Level = true; if (y - from >= LeastStorey) Storeys(b, s, end, shafts, lift, x0, x1, new[] { from, y }, 0, 3, (p, q) => y, null, 0f); else b.Box(x0, x1, from - 0.05f, y, -end, end, Mat.Panel);
            int n = Math.Max(1, (int)MathF.Round((deck - y) / Storey)); float h = (deck - y) / n; Between(b, s, r, y, y + h, shafts);
            float middle = (z0 + z1) / 2f, half = (z1 - z0) / 2f; var moved = shafts.ConvertAll(o => new Hole(o.X0, o.X1, o.Z0 - middle, o.Z1 - middle)); b.X = Matrix4x4.CreateTranslation(0f, 0f, middle);
            Func<float, float, float> over = PlatformsOver(s); if (n > 1) { var ys = new float[n]; for (int i = 1; i <= n; i++) ys[i - 1] = y + i * h; Storeys(b, s, half, moved, lift - middle, x0, x1, ys, 1, n, (p, q) => over(p, q + middle), null, middle); } b.X = Matrix4x4.Identity;
            // what carries the part beyond the hall: a closed girder all round, and its legs
            float a = e * (end - 0.1f), c = s.Cross.Kept.Lobby != null ? s.Cross.LobbyStart : r.Last, under = y - Cross.Girder + 0.05f, za = MathF.Min(a, c), zb = MathF.Max(a, c); const float deep = 0.14f;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? x1 : x0; b.Box(MathF.Min(x - g * 0.2f, x + g * deep), MathF.Max(x - g * 0.2f, x + g * deep), under - 0.06f, y, za, zb + 0f, Mat.SteelDark, 0.012f);
                b.Box(MathF.Min(x + g * deep, x + g * (deep + 0.05f)), MathF.Max(x + g * deep, x + g * (deep + 0.05f)), under + 0.16f, under + 0.24f, za, zb, Mat.SteelWhite);
            }
            b.Box(x0 - deep, x1 + deep, under - 0.06f, y, MathF.Min(c, c + e * deep), MathF.Max(c, c + e * deep), Mat.SteelDark, 0.012f);
            b.UVOrigin = Q(x0, za); b.Quad(P(x0, under, za), P(x1, under, za), P(x1, under, zb), P(x0, under, zb), -Vector3.UnitY, Mat.Wood); b.UVOrigin = Vector2.Zero;
            if (s.Cross.Around == null) for (int i = 0; i < r.Legs.Count; i++)      // else the walls below carry it
            {
                if (!s.Cross.Stands(i)) continue; Vector2 q = r.Legs[i]; float foot = s.Floor - 1.5f; const float w = 0.36f; b.Hold(P(q.X, 0f, q.Y));
                b.Box(q.X - w, q.X + w, foot, under - 0.3f, q.Y - w, q.Y + w, Mat.Concrete, 0.05f, MeshBuilder.Skip.NegY); b.Box(q.X - w - 0.1f, q.X + w + 0.1f, foot, s.Floor + 0.35f, q.Y - w - 0.1f, q.Y + w + 0.1f, Mat.SteelDark, 0.03f, MeshBuilder.Skip.NegY);
                float to = q.X > 0f ? x1 - 1.2f : x0 + 1.2f; b.Box(MathF.Min(q.X - w - 0.08f, to), MathF.Max(q.X + w + 0.08f, to), under - 0.34f, under + 0.02f, q.Y - w - 0.08f, q.Y + w + 0.08f, Mat.SteelDark, 0.03f); b.Release();
            }
            b.Level = false;
            Attic(b, s, x0, x1, z0, z1, deck);
        }

        /// <summary>The floor where people change: one open room of glass, from the shafts of the stairs to those that lead down to the lower platforms.</summary>
        static void Between(MeshBuilder b, StationSpec s, Cross.Room r, float y, float top, List<Hole> shafts)
        {
            Layout plan = s.Plan; Cladding clad = CladdingOf(s); const float band = 0.42f, corner = Bookend; float x0 = r.X0, x1 = r.X1, z0 = r.Z0, z1 = r.Z1, f = y + 0.05f, ceiling = top - 0.30f, lift = Viaduct.LiftOf(s), head = f + 2.74f; int e = r.End; Cross c = s.Cross;
            var holes = new List<Hole>(shafts); foreach (Layout.Platform p in plan.Platforms) holes.Add(new Hole(p.StairX - 1.15f, p.StairX + 1.15f, lift - 1.25f, lift + 1.25f)); b.UVOrigin = Q(x0, z0); Sheet(b, x0, x1, z0, z1, f, Vector3.UnitY, Mat.FloorTile, holes); Sheet(b, x0, x1, z0, z1, ceiling, -Vector3.UnitY, Mat.Wood, holes); b.UVOrigin = Vector2.Zero;
            foreach (Hole h in shafts) Ring(b, h, y - 0.27f, f + 0.01f);
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? x1 : x0; List<(float A, float C)> doors = c.Doors(g); void Edge(float p, float q, float up) => b.Box(MathF.Min(x - g * 0.10f, x + g * 0.12f), MathF.Max(x - g * 0.10f, x + g * 0.12f), y - 0.02f, up, p, q, Mat.SteelWhite, 0.012f);
                foreach (var (p, q) in Cross.Without(z0 - 0.12f, z1 + 0.12f, doors)) Edge(p, q, y + band); foreach (var (p, q) in doors) Edge(p, q, f + 0.004f);
                foreach (var (p, q) in Cross.Without(z0 + corner, z1 - corner, doors)) if (q - p > 0.8f) CurtainWall(b, false, x, p, q, y + band, top - 0.05f, g, _ => false); else b.Box(x - 0.09f, x + 0.09f, y + band, top, p, q, Mat.Panel);
                var wall = new Wall(b, false, x, g); foreach (var (p, q) in new[] { (z0 - TowerOut, z0 + corner), (z1 - corner, z1 + TowerOut) }) foreach (var (m, n) in Cross.Without(p, q, doors)) if (n - m > 0.3f) wall.Clad(b.Classic ? ClassicArt.Block : clad.Wall, b.Classic ? ClassicArt.Block : clad.Wall, TowerOut + 0.004f, -0.1f, y - 0.02f, top, m, n);
                foreach (var (p, q) in doors)
                {
                    foreach (float z in new[] { p, q }) b.Box(x - 0.13f, x + 0.13f, f, top, z - 0.09f, z + 0.09f, Mat.SteelDark, 0.01f); b.Box(x - 0.13f, x + 0.13f, head - 0.04f, head + 0.16f, p, q, Mat.SteelDark, 0.01f);
                    if (top - head > 0.4f) b.Quad(P(x, head + 0.16f, p), P(x, head + 0.16f, q), P(x, top - 0.05f, q), P(x, top - 0.05f, p), P(g, 0, 0), Mat.Glass);
                }
                float end = g > 0 ? z1 : z0; b.Box(x0 - 0.12f, x1 + 0.12f, y - 0.02f, y + band, end - 0.10f, end + 0.12f, Mat.SteelWhite, 0.012f); CurtainWall(b, true, end, x0 + 0.1f, x1 - 0.1f, y + band, top - 0.05f, g, _ => false);
            }
            // under the tracks: columns up to the viaduct, not in the way to a stair
            var taken = new List<(float A, float C)>(c.Doors(1)); taken.AddRange(c.Doors(-1)); float from = e * r.Hall + 3.5f, to = e * r.To - 1.5f; int rows = Math.Max(1, (int)MathF.Round((to - from) / 7f));
            for (int i = 0; i <= rows; i++)
            {
                float z = e * (from + (to - from) * i / rows); foreach (float d in new[] { 0f, 0.5f, -0.5f, 1f, -1f, 1.5f, -1.5f, 2f, -2f, 2.5f, -2.5f, 3f, -3f }) if (!taken.Exists(q => z + d > q.A - 0.2f && z + d < q.C + 0.2f)) { z += d; break; }
                if (taken.Exists(q => z > q.A - 0.2f && z < q.C + 0.2f)) continue; foreach (float t in plan.Tracks) { b.Cylinder(P(t, f, z), P(t, ceiling, z), 0.27f, Mat.Concrete, 0.27f, 24); b.Cylinder(P(t, f, z), P(t, f + 0.28f, z), 0.33f, Mat.SteelDark, 0.33f, 24); }
            }
            // seats along the walls beyond the hall, machines beside them
            foreach (int g in new[] { -1, 1 }) foreach (var (p, q) in Cross.Without(MathF.Min(e * from, e * (to - 0.5f)), MathF.Max(e * from, e * (to - 0.5f)), c.Doors(g)))
            {
                if (q - p < 3.4f) continue; int n = Math.Max(1, (int)((q - p) / 4.2f)); b.X = Matrix4x4.CreateScale(g, 1f, 1f); float wall = g > 0 ? x1 : -x0;
                for (int i = 0; i < n; i++) { float z = p + (q - p) * (i + 0.5f) / n; if (i % 3 == 1) VendingMachine(b, wall - 0.62f, f, z); else Bench(b, wall - 0.70f, f, z, 4); } b.X = Matrix4x4.Identity;
            }
            // light
            int across = Math.Max(3, (int)MathF.Round((x1 - x0) / 4.2f)); float apart = (x1 - x0) / across;
            for (int i = 0; i < across; i++) { float x = x0 + (i + 0.5f) * apart; LightLine(b, x, 0.06f, ceiling - 0.012f, z0 + 0.8f, z1 - 0.8f, holes); for (float z = z0 + 2.2f; z < z1 - 1f; z += 4.4f) if (!shafts.Exists(h => x > h.X0 - 0.1f && x < h.X1 + 0.1f && z > h.Z0 - 0.1f && z < h.Z1 + 0.1f)) b.Lamp(P(x, ceiling - 0.3f, z), 0.9f, true); }
            // the way out, where the stairs to the street are
            var well = new Well(s); foreach (Layout.Platform p in plan.Platforms) ExitDown(b, P(Well.Middle(p), f + 2.42f, well.Far - 0.4f), 2.4f, MathF.Max(0.05f, ceiling - f - 2.42f - 0.3f));
        }

        /// <summary>Light for the lower platforms where the building is their roof. In the frame of the lower station.</summary>
        static void UnderRoom(MeshBuilder b, StationSpec s)
        {
            Cross c = s.Under; if (c?.Middle == null) return; float y = c.RoomLevel - Cross.Girder; b.X = Matrix4x4.Identity;
            for (int k = 0; k < s.Plan.Platforms.Length; k++)
            {
                Layout.Platform p = s.Plan.Platforms[k]; var (a, d) = c.Roofed(s.Plan.At(p.Middle, 0f)); if (d - a < 2f) continue; float x = p.Middle; b.Level = true;
                b.Quad(P(x - 0.07f, y - 0.015f, a + 0.8f), P(x + 0.07f, y - 0.015f, a + 0.8f), P(x + 0.07f, y - 0.015f, d - 0.8f), P(x - 0.07f, y - 0.015f, d - 0.8f), -Vector3.UnitY, Mat.LedWarm); b.LampRow(P(x, y - 0.3f, a + 1.5f), P(x, y - 0.3f, d - 1.5f), 4f, 1.1f); b.Level = false;
            }
        }
    }

    public sealed partial class Cross
    {
        /// <summary>The floor over the lower track in its middle.</summary>
        public float RoomLevel => Middle.Level + _up.Origin.Y - _low.Origin.Y;

        /// <summary>From where to where the building lies over the lower station, along a line x of that.</summary>
        public (float A, float C) Roofed(float x)
        {
            bool Is(float z) { _above.Locate(Low(x, 0f, z), out float at, out _, out float along, 500f); return at > Middle.X0 && at < Middle.X1 && along > Middle.Z0 && along < Middle.Z1; }
            float a = float.MaxValue, c = float.MinValue; for (float z = _low.Z0; z <= _low.Z1; z += 0.25f) if (Is(z)) { a = MathF.Min(a, z); c = MathF.Max(c, z); }
            // To the edge itself: a step more or less would show when the station is moved. Stations from before keep the steps they were built with.
            if (Kept.Wrap && c >= a) { float Edge(float inside, float outside) { for (int k = 0; k < 10; k++) { float m = (inside + outside) / 2f; if (Is(m)) inside = m; else outside = m; } return inside; } if (a > _low.Z0) a = Edge(a, a - 0.25f); if (c + 0.25f < _low.Z1) c = Edge(c, c + 0.25f); }
            return (a, c);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>Where the stairs in the hall have their landing at the floor between the tracks: across the station, and the node there.</summary>
        readonly List<(float X, float Z, int Node)> _landings = new List<(float, float, int)>();

        /// <summary>From those landings along that floor, and down to the lower platforms.</summary>
        void ThroughRoom(StationShape shape)
        {
            Cross c = shape.Cross; Cross.Room r = c.Middle; StationSpec low = c.Lower.Spec; Alignment under = c.Lower.Bent; const float row = -Viaduct.RowZ; float x0 = shape.Front * Viaduct.Aisle(shape.Plan, shape.Front);
            Vector3 On(float x, float z) => M(x, r.Level - _line.Rise(z), z); Vector3 Below(float x, float level, float z) => FromMap(StationShape.ToMap(under, under.Map(new Vector3(x, level - under.Rise(z), z))));
            void Straight(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            var across = new List<(float X, int Node)>(); int start = -1; foreach (var (x, z, node) in _landings) { int n = Node(); Straight(node, n, On(x, z), On(x, row)); across.Add((x, n)); if (MathF.Abs(x - x0) < 0.6f) { start = n; x0 = x; } }
            if (start < 0) { start = Node(); across.Add((x0, start)); } across.Sort((a, b) => a.X.CompareTo(b.X)); for (int i = 1; i < across.Count; i++) Straight(across[i - 1].Node, across[i].Node, On(across[i - 1].X, row), On(across[i].X, row));
            float at = row; int last = start;
            foreach (Cross.Stair s in c.Stairs.OrderBy(s => r.End * (s.Gap0 + s.Gap1)))
            {
                float z = (s.Gap0 + s.Gap1) / 2f, x = s.Middle, e = (s.Edge0 + s.Edge1) / 2f; Vector3 sill = Below(x, s.High, e); if (MathF.Abs(z - at) > 0.05f) { int parts = Parts(x0, at, z); float a = at; for (int i = 1; i <= parts; i++) { int n = Node(); float to1 = a + (z - a) * i / parts; Straight(last, n, On(x0, at), On(x0, to1)); last = n; at = to1; } }
                int from = last, to = Node(); Straight(from, to, On(x0, at), sill); from = to; to = Node(); Straight(from, to, sill, Below(x, s.High, s.Z(0f))); from = to;
                for (int i = 1; i < s.Line.Count; i++) { to = Node(); Vector2 p = s.Line[i - 1], q = s.Line[i]; Straight(from, to, Below(x, p.Y, s.Z(p.X)), Below(x, q.Y, s.Z(q.X))); from = to; }
                Straight(from, Node(), Below(x, s.Low, s.Z(s.Length)), Below(x, low.PlatformTop + under.Rise(s.Z(s.Length + 1.3f)), s.Z(s.Length + 1.3f)));
            }
        }
    }
}
