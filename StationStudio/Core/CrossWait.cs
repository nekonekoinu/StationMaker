using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Two elevated tracks with one building round them (Record.Clear): the ground under the lower platforms is a place to wait in, open to the hall. People walk through it: from the gates of the
    /// hall, or from the street by the doors of the room beyond (Lobby) and the gates there.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>It is there, and the hall has no wall at that end.</summary>
        internal bool Waits => Kept.Clear && Around != null && Aloft;
        /// <summary>From there one gets into the room beyond.</summary>
        internal bool WaitsOpen => Waits && Kept.Lobby != null && FarHalf > 1.6f;
        /// <summary>That has doors, so that there are gates in between.</summary>
        internal bool WaitsGates => WaitsOpen && (Kept.Lobby.Value.Opens(-1) || Kept.Lobby.Value.Opens(1));
        /// <summary>The middle of the opening in the wall on the far side, along the lower platform.</summary>
        internal float GateAt => Kept.Far?.Z ?? FarAt(Around);

        /// <summary>Where the gates on the far side are, along the lower platform: in the middle of the opening, or where people come from the stairs of the lower platforms.</summary>
        public float WayThrough => ThroughOf(Down);
        float ThroughOf(Well w) { if (w == null) return GateAt; float room = MathF.Max(0f, FarHalf - 1.75f); return Math.Clamp(w.Z(-Viaduct.RowZ), GateAt - room, GateAt + room); }

        /// <summary>Where people come in from the hall: as near to the line of the stairs as its walls allow.</summary>
        float EnterAt(float row, float near, int o)
        {
            float r = row, best = float.MaxValue; bool In(float x, float z) { _above.Locate(Low(x, 0f, z), out float u, out _, out float v, 500f); u = InPlan(_upper.Plan, u, v); return u > Left0 + 1f && u < Right1 - 1f; }
            if (In(near - o * 0.8f, row) && In(near, row)) return row; for (float z = Around.Open0 + 1f; z <= Around.Open1 - 1f; z += 0.25f) if (MathF.Abs(z - row) < best && In(near - o * 0.8f, z) && In(near, z)) { best = MathF.Abs(z - row); r = z; } return r;
        }

        /// <summary>
        /// Where people walk there, in the map, at the height of the floor: from the hall's own gates on that side to the far side, and on through the gates there. Its last place is the middle of the room beyond.
        /// With stairs from the lower platforms it goes along the line of their feet. "join": from this place on it is the same for both sides; "feet": the place before the stair of every platform.
        /// </summary>
        internal List<Vector3> WaitWay(int side, out int join, out int[] feet) => WaitWay(side, Down, out join, out feet);
        List<Vector3> WaitWay(int side, Well w, out int join, out int[] feet)
        {
            int e = Towards; float x = side * Viaduct.Aisle(_upper.Plan, side), at = Math.Clamp(x, Left0 + 1.2f, Right1 - 1.2f), begin = e > 0 ? Well.GateZ : -Viaduct.RowZ, end = e * Viaduct.End(_upper.Extra), into = Reaches(at, 0f) + e * 1.9f, floor = _up.Origin.Y + _upper.Floor; var r = new List<Vector3>(); feet = null;
            void On(float ax, float az) { Vector3 p = Up(ax, 0f, az); p.Y = floor; r.Add(p); } void Under(float ax, float az) { Vector3 p = Low(ax, 0f, az); p.Y = floor; r.Add(p); }
            void Straight(float ax, float from, float to) { int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(to - from) / 6f)); for (int i = r.Count == 0 ? 0 : 1; i <= n; i++) On(ax, from + (to - from) * i / n); }
            float turn = end - e * 0.9f, before = end - e * 3f; if (e * before > e * begin) { Straight(x, begin, before); begin = before; } if (r.Count == 0) On(x, begin); On(at, turn);
            float far = Around.Near > 0 ? Around.X0 : Around.X1, near = Around.Near > 0 ? Around.X1 : Around.X0, through = ThroughOf(w); int o = -Around.Near;
            if (w == null)
            {
                // askew the straight way might lead out through the end wall of the room
                _under.Locate(Up(at, 0f, into), out _, out _, out float row, 500f); float enter = row > Around.Open0 + 0.9f && row < Around.Open1 - 0.9f ? row : EnterAt(row, near, o); if (enter == row) Straight(at, turn, into); else { Under(near - o * 0.8f, enter); Under(near + o * 1.9f, enter); }
                Under(far - o * 2.2f, through); join = r.Count - 1;
            }
            else
            {
                float row = w.Z(-Viaduct.RowZ); join = r.Count; float enter = EnterAt(row, near, o); Under(near - o * 0.8f, enter); if (MathF.Abs(enter - row) > 0.05f) Under(near + o * 0.8f, enter); Layout.Platform[] all = Lower.Plan.Platforms; feet = new int[all.Length]; for (int i = 0; i < all.Length; i++) { int k = o > 0 ? i : all.Length - 1 - i; feet[k] = r.Count; Under(Well.LaneX(all[k], -w.Side), row); }
                if (WaitsOpen) Under(far - o * 0.9f, through);
            }
            if (!WaitsOpen) return r; Under(far + o * (w == null ? 3.6f : 2.9f), through); On((Left0 + Right1) / 2f, LobbyDoor); return r;
        }

        /// <summary>All of these ways, as many as the hall has gates.</summary>
        internal IEnumerable<List<Vector3>> WaitWays() => WaitWays(Down);
        IEnumerable<List<Vector3>> WaitWays(Well w) { yield return WaitWay(_upper.Front, w, out _, out _); if (_upper.Back) yield return WaitWay(-_upper.Front, w, out _, out _); }

        /// <summary>From a place in the map to the nearest of them.</summary>
        internal static float FromWays(List<List<Vector3>> ways, Vector3 p)
        {
            float r = float.MaxValue; foreach (List<Vector3> w in ways) for (int i = 1; i < w.Count; i++) { Vector2 a = new Vector2(w[i - 1].X, w[i - 1].Z), d = new Vector2(w[i].X, w[i].Z) - a, q = new Vector2(p.X, p.Z) - a; float t = Math.Clamp(Vector2.Dot(q, d) / MathF.Max(1e-6f, d.LengthSquared()), 0f, 1f); r = MathF.Min(r, (q - d * t).Length()); } return r;
        }
        internal Vector3 PlaceOf(bool lower, float x, float z) => lower ? Low(x, 0f, z) : Up(x, 0f, z);
    }

    public static partial class ModernStation
    {
        /// <summary>Seats, tables, a shop, machines, pictures and plants on a floor, all over it but for where people walk. In the frame of the lower station or of the upper one.</summary>
        static void WaitingPlace(MeshBuilder b, StationSpec s, Cross c, bool lower, float x0, float x1, float z0, float z1, float f, float ceiling, int seed)
        {
            const float deep = 6.6f, wide = 4.9f, hx = 1.75f, hz = 2.65f; int n = (int)((x1 - x0) / wide), m = (int)((z1 - z0) / deep); if (n < 1 || m < 1) return; bool fine = b.Lod == 0; var ways = new List<List<Vector3>>(c.WaitWays()); ways.AddRange(c.DownFloor()); float dx = (x1 - x0) / n, dz = (z1 - z0) / m;
            var cells = new List<(float X, float Z, float Away, int I, int J)>(); float Away(float x, float z) => MathF.Min(Cross.FromWays(ways, c.PlaceOf(lower, x, z)), lower ? c.FromDown(x, z) + 0.7f : float.MaxValue);
            for (int j = 0; j < m; j++) for (int i = 0; i < n; i++)
            {
                float x = x0 + dx * (i + 0.5f), z = z0 + dz * (j + 0.5f), least = float.MaxValue; for (int u = -1; u <= 1; u++) for (int v = -2; v <= 2; v++) least = MathF.Min(least, Away(x + u * hx, z + v * hz / 2f));
                if (least > 1.5f) cells.Add((x, z, least, i, j)); else foreach (int g in new[] { -1, 1 }) if (Away(x, z + g * hz) > 1.9f) Put(b, x, f, z + g * hz, 0f, () => Plant(b, 1.25f, Dice(seed, i, j)));
            }
            // the shop stands where most people pass
            int shop = -1; for (int k = 0; k < cells.Count; k++) if (shop < 0 || cells[k].Away < cells[shop].Away) shop = k; if (cells.Count < 3 || ceiling - f < 3.1f) shop = -1;
            Mat cloth = (seed / 3 % 3) switch { 0 => Mat.ClothA, 1 => Mat.SeatShell, _ => Mat.ClothC };
            for (int k = 0; k < cells.Count; k++)
            {
                var (x, z, _, i, j) = cells[k]; int dice = Dice(seed, i + 7, j), kind = (i * 2 + j + seed % 4) % 4;
                Put(b, x, f, z, 0f, () =>
                {
                    if (k == shop) { bool right = Away(x + 2f, z) < Away(x - 2f, z); Put(b, 0f, 0f, 0f, right ? Right : -Right, () => Kiosk(b, -2.6f, 2.6f, 0f, -1.05f, ceiling - f)); return; }
                    switch (kind)
                    {
                        case 0: case 2 when ceiling - f < 2.8f:        // two rows of seats, back to back
                            foreach (int g in new[] { -1, 1 }) { Put(b, g * 0.34f, 0f, 0f, g > 0 ? MathF.PI : 0f, () => Bench(b, 0f, 0f, 0f, 7)); Put(b, 0f, 0f, g * 2.25f, 0f, () => Plant(b, 1.15f, dice + g)); }
                            break;
                        case 1:     // sofas round low tables
                            foreach (int g in new[] { -1, 1 }) { Put(b, g * 1.2f, 0f, 0f, g > 0 ? MathF.PI : 0f, () => Sofa(b, 1.45f, cloth, fine, true)); Put(b, 0f, 0f, g * 0.62f, 0f, () => Low(b, fine, dice + g)); Put(b, g * 1.2f, 0f, g * 1.95f, 0f, () => Plant(b, 1.25f, dice / 5 + g)); }
                            break;
                        case 2:     // a screen of wood: machines on one side, a picture over seats on the other
                            b.SwapUV = true; b.Box(-0.14f, 0.14f, 0f, 2.35f, -2.3f, 2.3f, Mat.Wood, 0.01f); b.SwapUV = false; b.Box(-0.17f, 0.17f, 2.35f, 2.41f, -2.33f, 2.33f, Mat.SteelDark, 0.01f); if (b.Lod == 2) break;
                            foreach (float a in new[] { -1.5f, -0.3f }) VendingMachine(b, -0.51f, 0f, a); Bins(b, -0.38f, 0f, 1.0f); Put(b, 0.14f, 0f, 0f, 0f, () => Framed(b, 1.62f, 2.0f, 1.0f, Prints.Board(Prints.Of(dice, k)))); Put(b, 0.52f, 0f, 0f, MathF.PI, () => Bench(b, 0f, 0f, 0f, 7));
                            break;
                        default:    // tables with chairs
                            foreach (int g in new[] { -1, 1 }) Put(b, g * 0.35f, 0f, g * 1.3f, 0f, () => Round(b, 0.42f, 3, cloth, fine, dice % 6 + g)); Put(b, -1.2f, 0f, 1.9f, 0f, () => Plant(b, 1.35f, dice / 7)); break;
                    }
                });
            }
        }

        /// <summary>Between the hall and the room under the lower platforms the same. In the frame of the upper station.</summary>
        static void WaitingBefore(MeshBuilder b, StationSpec s)
        {
            Cross c = s.Cross; if (c == null || !c.Waits) return; int e = c.Towards; float x0 = c.Left0, x1 = c.Right1, from = e * Viaduct.End(s.Extra), to = float.MaxValue; for (int i = 0; i <= 6; i++) to = MathF.Min(to, e * c.Reaches(x0 + (x1 - x0) * i / 6f, 0f)); from += e * 0.8f; to -= 0.8f; if (to - e * from < 1f) return;
            b.Level = true; WaitingPlace(b, s, c, false, x0 + 0.7f, x1 - 0.7f, MathF.Min(from, e * to), MathF.Max(from, e * to), s.Floor + 0.02f, s.Floor + 4.1f, Dice(SeedOf(s), 5, 3)); b.Level = false;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the hall through that place, and to the gates and the doors beyond it (LobbyWays goes on from there), and to the stairs of the lower platforms. Gives the node at its end, -1 = there is none.</summary>
        int WaitWays(Cross c)
        {
            if (!c.Waits || !c.WaitsGates && c.Down == null) return -1; int[] shared = null; int last = 0;
            void Go(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            foreach (int side in Back ? new[] { Front, -Front } : new[] { Front })
            {
                if (!_aisles.TryGetValue(side, out var aisle)) continue; List<Vector3> w = c.WaitWay(side, out int join, out int[] feet).ConvertAll(FromMap); int at = c.Towards > 0 ? aisle.Gate : aisle.Row; bool first = shared == null;
                // without a door there it ends at the last of the stairs
                if (first) { last = w.Count - 1; if (!c.WaitsGates) { last = 0; foreach (int f in feet) last = Math.Max(last, f); } shared = new int[last - join + 1]; for (int i = 0; i < shared.Length; i++) shared[i] = Node(); }
                for (int i = 1; i <= join; i++) { int to = i == join ? shared[0] : Node(); Go(at, to, w[i - 1], w[i]); at = to; } if (!first) continue;
                last -= join; for (int i = 1; i <= last; i++) Go(shared[i - 1], shared[i], w[join + i - 1], w[join + i]);
                if (c.Down != null) DownWays(c, Array.ConvertAll(feet, f => shared[f - join]));
            }
            return shared == null ? -1 : shared[shared.Length - 1];
        }
    }
}
