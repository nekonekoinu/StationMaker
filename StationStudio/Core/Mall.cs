using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A department store beside the square in front of the first hall. It is on the building's own lot, which is larger for it: the game
    /// levels the ground there and no houses grow into it. "Side": where it is seen from the hall looking to the street, 1 right, -1 left;
    /// "Deep": of the lot in cells of 8 m. The square reaches forward to the new front of the lot; the ways in the station stay as they are.
    /// </summary>
    public sealed class Mall
    {
        /// <summary>In place of a number of storeys: no building but something else, see ModernStation.Plaza.</summary>
        public const int Garden = 1, Bicycles = 2, Stone = 21, Water = 22, Canopy = 23, Timber = 24, Rotary = 25; public bool Open => IsOpen(Storeys); static bool IsOpen(int storeys) => storeys < LeastStoreys || storeys > MostStoreys;
        public static readonly int[] Squares = { Garden, Stone, Water, Canopy, Timber, Bicycles, Rotary, 26, 27, 28 };
        /// <summary>The place for buses and taxis as it is made since 0.32, see Forecourt, the largest first. What is chosen in the panel is still "Rotary": the tool takes the largest there is room for.</summary>
        public static readonly int[] Forecourts = { 28, 27, 26 }; public bool IsForecourt => Storeys >= 26 && Storeys <= 28; public const int MostDeep = 6;
        public const int LeastStoreys = 3, MostStoreys = 15;
        /// <summary>How much wider it makes the lot, in cells of 8 m.</summary>
        public int Cells => Apart ? 0 : Storeys == Rotary ? 6 : Storeys == 26 ? 7 : Storeys == 27 ? 8 : Storeys == 28 ? 10 : 4;
        public readonly int Storeys, Side, Deep;
        /// <summary>Since 0.36: a building of its own on a lot of its own beside that of the station, where a company moves in. The station's lot is
        /// then no wider for it, only as deep. Without the mark, as in older records, it is a part of the station and for looks only.</summary>
        public readonly bool Apart; public const int Across = 4;
        /// <summary>From the middle of the station's lot to that of the store's, along the street. Both have the same front.</summary>
        public float Aside(StationSpec s) => Side * ((s.Head ? ModernStation.HeadWidth(s.Plan) * 4f + 0.4f : Walkways.LotWidth * 4f) + Across * 4f);
        /// <summary>For buses and taxis: traffic keeps left in this city.</summary>
        public readonly bool Left;
        /// <summary>From the front of the lot to the street: at the lanes with smaller and with larger x, and before the square. 0 also when it is not known.</summary>
        public readonly float ReachLow, ReachHigh, ReachWay;
        public const float MostReach = 8.4f;
        public Mall(int storeys, int side, int deep, bool left = false, float low = 0f, float high = 0f, float way = 0f, bool apart = false)
        {
            Apart = apart; if (apart && IsOpen(storeys)) throw new ArgumentException("apart");
            float R(float r) => !(r >= 0f && r <= MostReach) ? throw new ArgumentException("reach") : MathF.Round(r, 1); ReachLow = R(low); ReachHigh = R(high); ReachWay = R(way); Left = left; if (storeys != Rotary && !(storeys >= 26 && storeys <= 28) && (left || low != 0f || high != 0f)) throw new ArgumentException("no lanes");
            if ((storeys < LeastStoreys || storeys > MostStoreys) && Array.IndexOf(Squares, storeys) < 0 || side != 1 && side != -1 || (storeys >= 26 && storeys <= 28 ? deep < 3 || deep > MostDeep : deep != 2 && deep != 3)) throw new ArgumentException("mall"); Storeys = storeys; Side = side; Deep = deep;
        }

        public const float Storey = 4.2f, Behind = 6f; public float Wide => (Apart ? Across : Cells) * 8f - 1f;
        /// <summary>So much farther than the lot the path from the square goes: it is joined to a street that is a few metres away.</summary>
        public float Beyond => MathF.Max(0f, ReachWay - StationStudio.Rotary.Spare);
        /// <summary>Its place on the lot, seen from the middle of that: x to the right, z to the street.</summary>
        public void Place(StationSpec s, out float x0, out float x1, out float z0, out float z1)
        {
            if (Apart) { Place(out x0, out x1, out z0, out z1); x0 += Aside(s); x1 += Aside(s); return; }
            int others = s.Head ? ModernStation.HeadWidth(s.Plan) : Walkways.LotWidth, lot = s.Head ? ModernStation.HeadLot : Deep; float near = -(others + Cells) * 4f + others * 8f + (s.Head ? 0.9f : 0.5f), far = near + Wide;
            x0 = Side > 0 ? near : -far; x1 = Side > 0 ? far : -near; z0 = -lot * 4f + (s.Head ? 0.4f : Behind); z1 = z0 + Deep * 8f - (s.Head ? 0.4f : Behind) - 0.6f;
        }

        /// <summary>The same on a lot of its own, seen from the middle of that.</summary>
        public void Place(out float x0, out float x1, out float z0, out float z1) { x1 = Wide / 2f; x0 = -x1; z0 = -Deep * 4f + Behind; z1 = Deep * 4f - 0.6f; }

        /// <summary>Between its back and the station; not much on the inside of a curve.</summary>
        public float Gap(StationSpec s, int front)
        {
            if (s.Head) return 1f; Place(s, out float x0, out float x1, out float z0, out _); var w = new Walkways(s, front, false); Vector3 moved = s.Mall != null ? Vector3.Zero : new Vector3(Side * Cells * 4f, 0f, (Deep - w.LotD) * 4f); Alignment line = s.Line; Layout plan = s.Plan; float gap = float.MaxValue;
            float outer = front * plan.Tracks[front > 0 ? plan.Tracks.Length - 1 : 0] + 3.6f; foreach (Layout.Platform p in plan.Platforms) outer = MathF.Max(outer, front > 0 ? p.X1 + 0.4f : -p.X0 + 0.4f);
            float hall = s.Elevated ? Viaduct.End(s.Extra) + 0.6f : 27f + s.Extra, x = s.Elevated ? s.Tower > 0 ? ModernStation.TowerHalf(plan) + 0.8f : Viaduct.HallX(plan) + 1f : s.HallX + 0.5f;
            for (float z = line.Z0 - 10f; z <= line.Z1 + 10f; z += 1f) { Vector3 p = w.ToBuilding(line.Map(new Vector3(front * (MathF.Abs(z) > hall ? outer : MathF.Max(!s.Elevated && MathF.Abs(z) <= s.HallEnd + 2.1f ? s.HallX + 2.25f /* the roof */ : x, outer)), 0f, z))) - moved; if (p.X > x0 - 0.5f && p.X < x1 + 0.5f) gap = MathF.Min(gap, z0 - p.Z); }
            return gap;
        }

        /// <summary>The outer edge of the station on the side of the lot, in the frame of that: x along the street, y towards it.</summary>
        public List<Vector2> Wall(StationSpec s, Walkways w)
        {
            int front = w.Front; Alignment line = s.Line; Layout plan = s.Plan; float outer = front * plan.Tracks[front > 0 ? plan.Tracks.Length - 1 : 0] + 3.6f; foreach (Layout.Platform p in plan.Platforms) outer = MathF.Max(outer, front > 0 ? p.X1 + 0.2f : -p.X0 + 0.2f);
            float hall = s.Elevated ? Viaduct.End(s.Extra) + 0.3f : s.HallEnd, x = MathF.Max(outer, s.Elevated ? s.Tower > 0 ? ModernStation.TowerHalf(plan) : Viaduct.HallX(plan) : s.HallX); var r = new List<Vector2>();
            void Add(float q, float z) { Vector3 p = w.ToBuilding(line.Map(new Vector3(front * q, 0f, z))); r.Add(new Vector2(p.X, p.Z)); } void Along(float q, float a, float b) { int n = Math.Max(1, (int)MathF.Ceiling((b - a) / 2f)); for (int i = 0; i <= n; i++) Add(q, a + (b - a) * i / n); }
            Add(outer, line.Z0 - 4f); Along(outer, line.Z0, MathF.Max(line.Z0 + 0.1f, -hall)); if (!s.Gate) Along(x, -hall + 0.05f, hall - 0.05f); Along(outer, MathF.Min(line.Z1 - 0.1f, hall), line.Z1); Add(outer, line.Z1 + 4f); return r;
        }
    }

    public static partial class ModernStation
    {
        static int Dice(int a, int b, int c) { unchecked { int h = (a * 73856093) ^ (b * 19349663) ^ (c * 83492791); h ^= h >> 13; h *= 1274126177; return (h ^ (h >> 16)) & 0x7fffffff; } }

        /// <summary>The store in the frame of the lot, put into that of the station.</summary>
        static void AddMall(Mesh all, StationSpec s, int lod)
        {
            if (s.Mall.Apart && !ShowApart) return;
            var w = new Walkways(s, s.Front, s.Back); var b = new MeshBuilder(new Alignment(), lod) { Swap = s.Look.Materials }; Mall m = s.Mall; m.Place(s, out float x0, out float x1, out float z0, out float z1);
            if (m.IsForecourt) Turning(b, new Forecourt(m, s, w), w); else if (m.Storeys == Mall.Rotary) Turning(b, new Rotary(s), m.Side); else if (m.Open) Plaza(b, m, x0, x1, z0, z1); else Store(b, Style.Of(s), m, x0, x1, z0, z1); if (!m.Open && !m.Apart && !s.Head && !s.Elevated && m.Side == s.Front && !w.IsGate) Bridge(b, s, w, x0, x1, z0);
            foreach (Vtx v in b.Mesh.V) all.V.Add(new Vtx { P = w.ToModel(v.P), N = w.ToModel(v.N) - w.ToModel(Vector3.Zero), UV = v.UV, Seed = v.Seed }); all.M.AddRange(b.Mesh.M);
            foreach (Lamp l in b.Mesh.Lamps) all.Lamps.Add(new Lamp { P = w.ToModel(l.P), Power = l.Power, Room = l.Room });
            foreach (Stand t in b.Mesh.Things) all.Things.Add(new Stand { Name = t.Name, P = w.ToModel(t.P), D = w.ToModel(t.D) - w.ToModel(Vector3.Zero) });
        }

        /// <summary>For pictures only: stores that are buildings of their own are drawn with their station.</summary>
        public static bool ShowApart;

        /// <summary>A store that is a building of its own, in the frame of its lot: x along the street, z towards it, 0 = level of the square.</summary>
        public static Mesh BuildStore(StationSpec s, int lod)
        {
            var b = new MeshBuilder(new Alignment(), lod) { Swap = s.Look.Materials }; s.Mall.Place(out float x0, out float x1, out float z0, out float z1); Store(b, Style.Of(s), s.Mall, x0, x1, z0, z1); return b.Mesh;
        }

        /// <summary>A glazed bridge from the hall over the tracks to the third storey.</summary>
        static void Bridge(MeshBuilder b, StationSpec s, Walkways w, float x0, float x1, float z0)
        {
            float low = Layout.SquareZ + s.Extra - 39.5f, z = low + 2f <= -4.9f ? -4.9f : 5.2f; if (z < low + 2f || z > s.HallEnd - 1.6f) return;
            Vector3 a = w.ToBuilding(s.Line.Map(new Vector3(s.Front * (s.HallX + 0.12f), s.Floor, z))); const float half = 1.5f, high = 2.9f; float y = a.Y, x = a.X, za = a.Z, zb = z0 + 0.1f; if (zb - za < 0.6f || x - half < x0 || x + half > x1) return;
            b.Box(x - half, x + half, y - 0.40f, y + 0.02f, za, zb, Mat.SteelWhite, 0.02f); b.Quad(P(x - half + 0.05f, y + 0.026f, za), P(x + half - 0.05f, y + 0.026f, za), P(x + half - 0.05f, y + 0.026f, zb), P(x - half + 0.05f, y + 0.026f, zb), Vector3.UnitY, Mat.FloorTile);
            b.Box(x - half - 0.15f, x + half + 0.15f, y + high, y + high + 0.22f, za, zb, Mat.SteelWhite, 0.02f); b.Quad(P(x - half, y + high - 0.004f, za), P(x + half, y + high - 0.004f, za), P(x + half, y + high - 0.004f, zb), P(x - half, y + high - 0.004f, zb), -Vector3.UnitY, Mat.Wood);
            foreach (int g in new[] { -1, 1 })
            {
                float at = x + g * (half - 0.03f); b.Quad(P(at, y, za), P(at, y, zb), P(at, y + high, zb), P(at, y + high, za), P(g, 0, 0), Mat.Glass); int n = Math.Max(1, (int)MathF.Round((zb - za) / 1.4f));
                for (int i = 0; i <= n; i++) { float t = za + (zb - za) * i / n; b.Box(at - 0.04f, at + 0.04f, y, y + high, t - 0.03f, t + 0.03f, Mat.SteelWhite); }
            }
            b.Quad(P(x - 0.05f, y + high - 0.016f, za + 0.2f), P(x + 0.05f, y + high - 0.016f, za + 0.2f), P(x + 0.05f, y + high - 0.016f, zb - 0.2f), P(x - 0.05f, y + high - 0.016f, zb - 0.2f), -Vector3.UnitY, Mat.LedWhite); b.Lamp(P(x, y + high - 0.3f, (za + zb) / 2f), 1f, true);
        }

        /// <summary>
        /// The store itself. The street is at z1, the square beside x0 (Side 1) or x1; 0 = level of the square. Up to six storeys are shops with a
        /// garden on the roof; a higher one has three of them, and offices stand on that. A round corner of glass looks to the square.
        /// </summary>
        static void Store(MeshBuilder b, Style t, Mall m, float x0, float x1, float z0, float z1)
        {
            const float h = Mall.Storey; int n = m.Storeys, g = -m.Side, shops = n <= 6 ? n : 3; float top = shops * h, open = MathF.Min(6f, (z1 - z0) * 0.55f);      // g: which way the square is; open: side of the glass corner
            float near = g < 0 ? x0 : x1, far = g < 0 ? x1 : x0, wall = near - g * open, zo = z1 - open; float L(float a, float c) => MathF.Min(a, c); float R(float a, float c) => MathF.Max(a, c); Mat trim = t.Bright ? Mat.SteelWhite : Mat.SteelDark; int seed = n * 5 + m.Side + m.Deep;
            b.Box(x0 - 0.05f, x1 + 0.05f, -1.6f, 0.05f, z0 - 0.05f, z1 + 0.05f, Mat.Concrete, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);

            // shops: panels with large windows, piers through all storeys, slats before some of the glass
            var line = new Outline(x0, x1, z0, z1, 0f, b.Lod); const float back = -0.08f, skin = 0.14f, pier = 0.40f;
            for (int i = 0; i < shops; i++)
            {
                float y = i * h + 0.05f, sill = y + (i == 0 ? 0.22f : 0.62f), head = y + h - (i == 0 ? 0.62f : 0.50f); Ring(b, line, y, sill, back, skin, t.Foot, true, false); Band(b, line, sill, head, back, Mat.Display, Dice(seed, i, 3) % 8 * 2); Ring(b, line, head, y + h, back, skin, t.Foot, false, true);
                if (b.Lod < 2 && i > 0) Ring(b, line, y - 0.07f, y + 0.07f, skin - 0.02f, 0.30f, trim);
            }
            if (b.Lod == 0) Posts(b, line, 0.05f, top, 1, 0.030f, back, 0.10f, Mat.SteelDark); Posts(b, line, 0.05f, top + 0.05f, 4, 0.36f, back, pier, t.Foot, true); foreach (Vector2 c in new[] { Q(x0, z0), Q(x1, z0), Q(far, z1) }) Clad(b, c.X - 0.5f, c.X + 0.5f, 0.05f, top + 0.05f, c.Y - 0.5f, c.Y + 0.5f, t.Foot);
            if (b.Lod < 2 && shops > 1) foreach (Run r in line.Runs)
            {
                Vector2 o = Out(r); int c = r.Bays, off = c % 4 / 2; for (int i = off - 4; i < c; i += 4) for (int k = 1; k < shops; k++)
                {
                    int from = Math.Max(0, i), to = Math.Min(c, i + 4); if (to - from < 2 || Dice(i, k / 2, seed + (int)(o.X * 3f + o.Y * 5f)) % 5 > 1) continue; int bars = (to - from) * (b.Lod == 0 ? 4 : 2); for (int j = 1; j < bars; j++) Post(b, Vector2.Lerp(r.A, r.B, (from + (to - from) * j / (float)bars) / c), o, b.Lod == 0 ? 0.045f : 0.08f, k * h + 0.62f, k * h + h - 0.30f, 0.16f, 0.34f, t == Style.Lines ? Mat.Wood : Mat.Alu);
                }
            }

            // the corner: round glass from the ground to above the roof, doors at its foot, a band of light on top
            float cx0 = L(near + g * 0.75f, wall), cx1 = R(near + g * 0.75f, wall), cz1 = z1 + 0.75f, crown = top + 1.9f; var turn = new Outline(cx0, cx1, zo, cz1, 1.55f, b.Lod);
            for (int i = 0; i < shops; i++) { float y = i * h + 0.05f; Ring(b, turn, y, y + 0.30f, 0f, 0.05f, Mat.SteelDark, true, false); Band(b, turn, y + 0.30f, y + h - 0.25f, 0f, Mat.Display, 3 + i * 2); Ring(b, turn, y + h - 0.25f, y + h, 0f, 0.05f, Mat.CladGlass, false, false); if (i > 0) Ring(b, turn, y - 0.10f, y + 0.10f, 0.02f, 0.34f, trim); }
            if (b.Lod == 0) Posts(b, turn, 0.05f, top, 1, 0.03f, 0f, 0.09f, Mat.SteelDark); Band(b, turn, top + 0.05f, top + 0.40f, 0.02f, Mat.GlowBand); Ring(b, turn, top + 0.40f, crown, -0.25f, 0.10f, t.Bright ? Mat.CladLight : Mat.CladDark, true, true, trim); turn.Level(b, crown - 0.3f, -0.2f, true, Mat.Concrete); foreach (Run r in turn.Runs) Pane3(b, r.A - r.NA * 0.24f, r.B - r.NB * 0.24f, -r.NA, -r.NB, top, crown, trim, 0f, 1f);
            {
                float mid = (cx0 + cx1) / 2f - g * 0.3f, half = 1.5f; b.Box(mid - half - 0.14f, mid + half + 0.14f, 0.05f, 2.78f, cz1, cz1 + 0.20f, Mat.SteelDark, 0.02f); var w = new Side(true, cz1 + 0.205f, 1); foreach (int k in new[] { -1, 1 }) w.Glass(b, mid + k * half / 2f - half / 2f + 0.04f, mid + k * half / 2f + half / 2f - 0.04f, 0.12f, 2.62f, 0f, Mat.Display, 4, 1f);
                if (b.Lod == 0) { b.Quad(P(mid - 0.02f, 0.12f, cz1 + 0.212f), P(mid + 0.02f, 0.12f, cz1 + 0.212f), P(mid + 0.02f, 2.62f, cz1 + 0.212f), P(mid - 0.02f, 2.62f, cz1 + 0.212f), Vector3.UnitZ, Mat.SteelDark); foreach (int k in new[] { -1, 1 }) b.Box(mid + k * 0.16f - 0.02f, mid + k * 0.16f + 0.02f, 0.8f, 1.7f, cz1 + 0.24f, cz1 + 0.28f, Mat.Stainless); }
            }

            // round the ground floor: a flat roof over the pavement
            const float cy = 3.55f, reach = 1.6f; float ce = near + g * reach;
            b.Box(L(far, ce), R(far, ce), cy, cy + 0.16f, z1, z1 + reach, trim, 0.02f); b.Box(L(near, ce), R(near, ce), cy, cy + 0.16f, z0 + 1f, z1, trim, 0.02f);
            b.Quad(P(L(far, ce) + 0.1f, cy - 0.004f, z1), P(R(far, ce) - 0.1f, cy - 0.004f, z1), P(R(far, ce) - 0.1f, cy - 0.004f, z1 + reach - 0.1f), P(L(far, ce) + 0.1f, cy - 0.004f, z1 + reach - 0.1f), -Vector3.UnitY, Mat.Wood); b.Quad(P(L(near, ce), cy - 0.004f, z0 + 1.1f), P(R(near, ce), cy - 0.004f, z0 + 1.1f), P(R(near, ce), cy - 0.004f, z1), P(L(near, ce), cy - 0.004f, z1), -Vector3.UnitY, Mat.Wood);
            b.LampRow(P(L(far, ce) + 1.5f, cy - 0.12f, z1 + 1.3f), P(R(far, ce) - 1.5f, cy - 0.12f, z1 + 1.3f), 5f, 0.9f); b.LampRow(P(near + g * 1.3f, cy - 0.12f, z0 + 2.5f), P(near + g * 1.3f, cy - 0.12f, z1 - 1.5f), 5f, 0.9f);
            b.Quad(P(L(far, ce) + 0.3f, cy - 0.012f, z1 + 1.26f), P(R(far, ce) - 0.3f, cy - 0.012f, z1 + 1.26f), P(R(far, ce) - 0.3f, cy - 0.012f, z1 + 1.34f), P(L(far, ce) + 0.3f, cy - 0.012f, z1 + 1.34f), -Vector3.UnitY, Mat.LedWarm); b.Quad(P(near + g * 1.3f - 0.04f, cy - 0.012f, z0 + 1.4f), P(near + g * 1.3f + 0.04f, cy - 0.012f, z0 + 1.4f), P(near + g * 1.3f + 0.04f, cy - 0.012f, z1), P(near + g * 1.3f - 0.04f, cy - 0.012f, z1), -Vector3.UnitY, Mat.LedWarm);

            // names: large on the street front, and on both sides of the corner
            float wide = MathF.Min(11f, 0.5f * MathF.Abs(far - wall)), sx = far + g * (wide / 2f + 1.8f); NameOn(b, new Side(true, z1, 1), sx, top - (shops > 2 ? 0.02f : 0.05f), wide, 0.62f); float w2 = MathF.Min(cx1 - cx0, cz1 - zo) - 2.9f, ny = top + 1.15f;
            NameOn(b, new Side(true, cz1, 1), (cx0 + cx1) / 2f, ny, w2, 0.26f); NameOn(b, new Side(false, near + g * 0.75f, g), (zo + cz1) / 2f, ny, w2, 0.26f);

            // the roof
            float y1 = top + 0.05f; if (b.Lod < 2) Ring(b, line, y1 - 0.05f, y1, 0.09f, pier + 0.05f, trim); Band(b, line, y1, y1 + 0.36f, 0.10f, Mat.GlowBand); Ring(b, line, y1 + 0.36f, y1 + 0.56f, -0.3f, pier + 0.05f, trim); line.Level(b, y1 + 0.53f, -0.29f, true, Mat.Paver); y1 += 0.56f;
            if (n > shops) { Offices(b, t, line, y1, n - shops, n, seed); return; }
            Terrace(b, line, y1, 0f, seed); RoofGarden(b, x0, x1, z0, z1, y1 - 0.03f, near, wall - g * 0.4f, zo, g, t);
        }

        /// <summary>A garden on the roof, with the machines behind it.</summary>
        static void RoofGarden(MeshBuilder b, float x0, float x1, float z0, float z1, float y, float near, float wall, float zo, int g, Style t)
        {
            float back = z0 + (z1 - z0) * 0.42f, a = MathF.Min(near, wall), c = MathF.Max(near, wall), f0 = g < 0 ? c : x0, f1 = g < 0 ? x1 : a;      // f0..f1: beside the corner room
            Machines(b, f0 + 2.6f, f1 - 2.6f, z0 + 1.2f, MathF.Max(z0 + 5.4f, back), y, t, 7);
            // beds with shrubs and small trees along the street, benches between
            int n = Math.Max(2, (int)((f1 - f0 - 2f) / 5.5f)); float d = (f1 - f0 - 2f) / n;
            for (int i = 0; i < n; i++)
            {
                float p = f0 + 1f + i * d + 0.4f, q = p + d - 2.6f; b.Box(p, q, y, y + 0.5f, z1 - 2.3f, z1 - 0.9f, Mat.Concrete, 0.03f, MeshBuilder.Skip.NegY); b.Box(p + 0.08f, q - 0.08f, y + 0.5f, y + 0.72f, z1 - 2.22f, z1 - 0.98f, Mat.Leaf, 0.05f);
                for (int k = 0; k < 3; k++) { float r = 0.42f + 0.05f * (Dice(i, k, 5) % 4), x = p + (q - p) * (k + 0.5f) / 3f; b.Sphere(P(x, y + 0.75f + r * 0.5f, z1 - 1.6f), r, Mat.Leaf, b.Lod == 0 ? 10 : 6, b.Lod == 0 ? 6 : 4); }
                if (b.Lod < 2) { b.Cylinder(P(p + 0.8f, y + 0.4f, z1 - 1.6f), P(p + 0.8f, y + 2.1f, z1 - 1.6f), 0.05f, Mat.Bark, 0.04f, 6); foreach (var (ox, oy, r) in new[] { (0f, 2.5f, 0.75f), (0.35f, 2.2f, 0.55f), (-0.3f, 2.25f, 0.5f) }) b.Sphere(P(p + 0.8f + ox, y + oy, z1 - 1.6f + ox * 0.6f), r, Mat.Leaf, b.Lod == 0 ? 10 : 6, b.Lod == 0 ? 7 : 4); }
                if (b.Lod == 0) { b.Box(q + 0.45f, q + 2.0f, y + 0.40f, y + 0.47f, z1 - 1.9f, z1 - 1.4f, Mat.Wood, 0.01f); foreach (float x in new[] { q + 0.65f, q + 1.7f }) b.Box(x, x + 0.1f, y, y + 0.4f, z1 - 1.85f, z1 - 1.45f, Mat.SteelDark); }
            }
            // a light roof on slender posts
            float m0 = (f0 + f1) / 2f - 5f, m1 = m0 + 10f, ph = y + 2.7f; foreach (float x in new[] { m0 + 0.3f, (m0 + m1) / 2f, m1 - 0.3f }) foreach (float z in new[] { back + 0.6f, back + 3f }) b.Box(x - 0.06f, x + 0.06f, y, ph, z - 0.06f, z + 0.06f, Mat.SteelWhite);
            for (float x = m0; x <= m1; x += b.Lod == 0 ? 0.5f : 1f) b.Box(x - 0.05f, x + 0.05f, ph, ph + 0.18f, back + 0.2f, back + 3.4f, Mat.Wood); foreach (float x in new[] { m0 + 2.5f, m1 - 2.5f }) b.Lamp(P(x, ph - 0.1f, back + 1.8f), 0.8f);
        }
    }
}
