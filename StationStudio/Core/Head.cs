using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The hall of a terminus: it stands across the end of the tracks. The platforms go on past the last sleeper and lead, without a
    /// step, into one large room with the gates in the middle and the doors to the street beyond them.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>From the end of the station's line to where the hall begins; the tracks themselves end HeadTrack beyond the line.</summary>
        public const float HeadGap = 5.5f, HeadTrack = 4f;
        /// <summary>The section is seen from here, that far before the end of the line.</summary>
        public const float HeadAt = 12f;
        /// <summary>How deep the hall is, the room before the steps, and how far below the track the street may lie.</summary>
        public const float HeadDeep = 15f, HeadLanding = 1.2f, HeadDown = 2f;
        public const int HeadLot = 3;       // depth of the lot in cells of 8 m; it begins with the hall
        const float HeadHigh = 6.4f, HeadDoor = 3.1f, HeadGates = 6f, HeadLintel = 4.1f;

        /// <summary>The middle of the hall across the tracks; the result is half its width.</summary>
        public static float HeadHalf(Layout plan, out float middle, ClassicForm classic = null)
        {
            float a = MathF.Min(plan.Platforms[0].X0, plan.Tracks[0] - 2.3f), c = MathF.Max(plan.Platforms[plan.Platforms.Length - 1].X1, plan.Tracks[plan.Tracks.Length - 1] + 2.3f);
            middle = (a + c) / 2f; return HeadWidth(plan, classic) * 4f - 0.6f;
        }

        /// <summary>Of the lot, in cells of 8 m.</summary>
        public static int HeadWidth(Layout plan, ClassicForm classic = null)
        {
            float a = MathF.Min(plan.Platforms[0].X0, plan.Tracks[0] - 2.3f), c = MathF.Max(plan.Platforms[plan.Platforms.Length - 1].X1, plan.Tracks[plan.Tracks.Length - 1] + 2.3f);
            int wide = Math.Max(3, (int)MathF.Ceiling(((c - a) / 2f + 1.7f) / 4f)); return classic == null ? wide : Math.Max(wide, (int)MathF.Ceiling((classic.Half + 1.4f) / 4f));
        }

        /// <summary>From the back of the hall to the foot of its steps.</summary>
        public static float HeadFoot(StationSpec s) => HeadEdge(s.Dress.Classic) + Math.Max(0, Risers(s, s.Street) - 1) * GateStep;

        static readonly Dictionary<string, Part> s_Head = new Dictionary<string, Part>
        {
            ["platform"] = (b, s) => { foreach (Face f in Faces(s)) { b.X = f.X; Platform(b, s, f.Half, f.Of.Island); } b.X = Matrix4x4.Identity; Buffers(b, s); },
            ["canopy"] = GateCanopies,
            ["furniture"] = GateFurniture,
            ["concourse"] = (b, s) => { if (s.Dress.Classic != null) ClassicHead(b, s, s.Dress.Classic); else HeadHouse(b, s); },
        };

        /// <summary>The usual roof over the room before the tracks: X half as wide as the walls, D deep, H up to the ceiling.</summary>
        static void HeadWave(MeshBuilder b, float X, float D, float H)
        {
            // the roof: level over the room, curling up and out over the steps like a wave
            float side = X + 1.3f; int n = b.Lod == 0 ? 14 : b.Lod == 1 ? 8 : 4; var under1 = new List<Vector2> { Q(-0.7f, H) }; var top = new List<Vector2>();
            for (int i = 0; i <= n; i++) { float t = i / (float)n, z = D - 0.2f + 4.4f * t; under1.Add(Q(z, H + 0.75f * t * t)); }
            for (int i = 0; i <= n; i++) { float t = i / (float)n, z = -0.7f + (D + 4.9f) * t, y = H + 0.42f + 0.95f * MathF.Pow(MathF.Sin(MathF.PI * MathF.Min(t * 1.15f, 1f) / 2f), 0.9f); top.Add(Q(z, MathF.Max(y, H + 0.2f))); }
            top[n] = Q(D + 4.2f, H + 0.75f + 0.16f); for (int i = n - 1; i > 0; i--) if (top[i].X > D - 1f) top[i] = Q(top[i].X, MathF.Max(top[i].Y - 0.42f * (top[i].X - D + 1f) / 5.2f, H + 0.75f + 0.2f));
            var prof = new List<Vector2>(under1); for (int i = n; i >= 0; i--) prof.Add(top[i]); int below = under1.Count - 1;
            b.UVOrigin = Q(-side, 0f); b.Extrude(prof, -side, side, true, i => i < below ? Mat.Wood : i == below || i == prof.Count - 1 ? Mat.SteelWhite : Mat.RoofMetal, Mat.SteelWhite, true); b.UVOrigin = Vector2.Zero;
        }

        /// <summary>What the tracks end at, and the floor between there and the hall.</summary>
        static void Buffers(MeshBuilder b, StationSpec s)
        {
            float z = s.Z1 + HeadTrack - 0.75f, end = s.PlatformEnd;
            float left = s.Plan.Tracks[0] - 1.95f, right = s.Plan.Tracks[s.Plan.Tracks.Length - 1] + 1.95f; b.Quad(P(left, -0.04f, z + 0.5f), P(right, -0.04f, z + 0.5f), P(right, -0.04f, end), P(left, -0.04f, end), Vector3.UnitY, Mat.Concrete);
            foreach (float t in s.Plan.Tracks)
            {
                b.Hold(P(t, 0f, z));
                b.Box(t - 1.25f, t + 1.25f, 0.72f, 1.08f, z - 0.10f, z + 0.10f, Mat.Tactile, 0.02f);
                for (int i = 0; i < 3; i++) { float x = t - 0.84f + i * 0.84f; b.Box(x - 0.15f, x + 0.15f, 0.715f, 1.085f, z - 0.107f, z + 0.107f, Mat.SteelDark, 0f); }
                foreach (int g in new[] { -1, 1 })
                {
                    float x = t + g * 0.55f; b.Box(x - 0.09f, x + 0.09f, 0.05f, 0.75f, z - 0.08f, z + 0.10f, Mat.SteelDark, 0.01f);
                    b.Beam(P(x, 0.92f, z + 0.08f), P(x, 0.10f, z + 0.95f), 0.10f, 0.12f, Mat.SteelDark); b.Box(x - 0.10f, x + 0.10f, 0.02f, 0.12f, z - 0.9f, z + 1.05f, Mat.SteelDark, 0.01f);
                    b.Cylinder(P(t + g * 0.85f, 0.90f, z - 0.10f), P(t + g * 0.85f, 0.90f, z - 0.34f), 0.07f, Mat.SteelDark, 0.07f, 10); b.Cylinder(P(t + g * 0.85f, 0.90f, z - 0.34f), P(t + g * 0.85f, 0.90f, z - 0.40f), 0.19f, Mat.SteelDark, 0.19f, 14);
                }
                b.Release();
            }
        }

        static void HeadHouse(MeshBuilder b, StationSpec s)
        {
            Layout plan = s.Plan; float X = HeadHalf(plan, out float middle), D = HeadDeep, H = HeadHigh, back = s.PlatformEnd, street = s.Street - s.PlatformTop, under = MathF.Min(street, -s.PlatformTop) - 0.6f, floor = 0.004f;
            // level at the height of the platforms where they end; x from the middle of the hall, z from its back
            b.Level = true; b.X = Matrix4x4.CreateTranslation(middle, s.PlatformTop + b.A.Rise(back), back); b.Hold(P(0f, 0f, 0f));
            b.Box(-X, X, under, 0f, 0f, D, Mat.Concrete, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); b.Quad(P(-X, floor, 0f), P(X, floor, 0f), P(X, floor, D), P(-X, floor, D), Vector3.UnitY, Mat.FloorTile);
            if (b.Lod < 2) b.Quad(P(1.75f, floor + 0.003f, 0.8f), P(2.05f, floor + 0.003f, 0.8f), P(2.05f, floor + 0.003f, D + 0.8f), P(1.75f, floor + 0.003f, D + 0.8f), Vector3.UnitY, Mat.Tactile);

            // towards the platforms: open where one arrives, a balustrade behind the tracks, glass beside the outermost ones; glass above all of it
            float from = -X;
            for (int i = 0; i <= plan.Platforms.Length; i++)
            {
                bool last = i == plan.Platforms.Length; float to = last ? X : plan.Platforms[i].X0 - middle, wide = to - from;
                if (i == 0 || last) { if (wide > 1.5f) CurtainWall(b, true, 0.12f, from, to, floor, HeadLintel, -1, _ => false, true); else if (wide > 0.1f) b.Box(from, to, 0f, HeadLintel, 0.04f, 0.20f, Mat.Panel, 0f); }
                else { Guard(b, P(from + 0.05f, floor, 0.25f), P(to - 0.05f, floor, 0.25f)); Tree(b, P((from + to) / 2f, 0f, 0.75f), H, MathF.Min(1.9f, wide / 2f)); }
                if (!last) from = plan.Platforms[i].X1 - middle;
            }
            b.Box(-X, X, HeadLintel, HeadLintel + 0.28f, 0f, 0.26f, Mat.SteelWhite, 0.015f); if (s.Tower == 0) CurtainWall(b, true, 0.12f, -X, X, HeadLintel + 0.26f, H, -1, _ => false, true);
            foreach (Layout.Platform p in plan.Platforms) { int one = plan.Number(p); TrackSign(b, P(p.Middle - middle, HeadLintel - 0.48f, 0.13f), p.Island ? 2.75f : 2.2f, one, p.Island ? plan.Number(p.Left) : 0, 0.2f, WayAhead); }

            // the other sides, with a rail halfway up
            if (s.Tower == 0) foreach (int g in new[] { -1, 1 }) CurtainWall(b, false, g * X, 0.12f, D, floor, H, g, _ => false, true);
            CurtainWall(b, true, D, -X, X, floor, H, 1, x => MathF.Abs(x) < HeadDoor, true);
            foreach (int g in new[] { -1, 1 }) b.Box(g * X - 0.05f, g * X + 0.05f, HeadLintel + 0.05f, HeadLintel + 0.17f, 0.2f, D - 0.1f, Mat.SteelWhite, 0.01f);
            b.Box(-X, X, HeadLintel + 0.05f, HeadLintel + 0.17f, D - 0.05f, D + 0.05f, Mat.SteelWhite, 0.01f);

            // columns that branch out under the ceiling
            for (float x = 4.4f; x < X - 2.2f; x += 7.6f) foreach (int g in new[] { -1, 1 }) Tree(b, P(g * x, 0f, D - 2.4f), H, 1.9f);

            if (s.Tower > 0) TowerOnHead(b, s, X, D, H, under); else if (s.Look.HeadRoof != null) KitRow(b, s.Look.HeadRoof, X, 0f, s.Look.HeadRoof.Width); else HeadWave(b, X, D, H);

            // hanging lines of light, and spots over the steps
            foreach (float z in new[] { 2.2f, 4.6f, 8.6f, 11.2f })
            {
                float y = 4.9f, e = X - 1.4f; b.Box(-e, e, y, y + 0.09f, z - 0.075f, z + 0.075f, Mat.SteelWhite, 0.01f); b.Quad(P(-e + 0.05f, y - 0.005f, z - 0.05f), P(e - 0.05f, y - 0.005f, z - 0.05f), P(e - 0.05f, y - 0.005f, z + 0.05f), P(-e + 0.05f, y - 0.005f, z + 0.05f), -Vector3.UnitY, Mat.LedWhite);
                for (float x = -e + 1f; x < e; x += (2f * e - 2f) / Math.Max(2, (int)(e / 2.5f)) - 1e-3f) b.Cylinder(P(x, y + 0.08f, z), P(x, H, z), 0.012f, Mat.SteelDark, -1, 6);
                if (z != 4.6f && z != 8.6f) b.LampRow(P(-e, y - 0.10f, z), P(e, y - 0.10f, z), 6f, 1.1f);
            }
            for (float x = -X + 1.6f; x <= X - 1.5f; x += (2f * X - 3.2f) / Math.Max(2, (int)(X / 1.8f)) - 1e-3f) b.Quad(P(x - 0.12f, H + 0.105f, D + 1.4f), P(x + 0.12f, H + 0.105f, D + 1.4f), P(x + 0.12f, H + 0.185f, D + 2.0f), P(x - 0.12f, H + 0.185f, D + 2.0f), -Vector3.UnitY, Mat.LedWarm);
            b.LampRow(P(-HeadDoor * 2f, H - 0.3f, D + 1.8f), P(HeadDoor * 2f, H - 0.3f, D + 1.8f), 4f, 1.4f);

            // gates: an odd number of lanes, people walk through the middle one
            int lanes = Math.Clamp(2 * plan.Platforms.Length + 3, 5, 11); const float lane = 0.95f; float gz = HeadGates, bank = lanes * lane / 2f;
            for (int i = 0; i <= lanes; i++)
            {
                float x = -bank + i * lane; b.Box(x - 0.11f, x + 0.11f, floor, floor + 0.98f, gz - 0.80f, gz + 0.80f, Mat.Stainless, 0.03f); b.Box(x - 0.10f, x + 0.10f, floor + 0.98f, floor + 1.02f, gz - 0.75f, gz + 0.75f, Mat.SteelDark, 0.01f);
                foreach (int e in new[] { -1, 1 }) b.Quad(P(x - 0.05f, floor + 0.55f, gz + e * 0.805f), P(x + 0.05f, floor + 0.55f, gz + e * 0.805f), P(x + 0.05f, floor + 0.65f, gz + e * 0.805f), P(x - 0.05f, floor + 0.65f, gz + e * 0.805f), P(0, 0, e), Mat.WhiteLine);
            }
            foreach (int g in new[] { -1, 1 }) Guard(b, P(g * (bank + 0.2f), floor, gz), P(g * (X - 0.15f), floor, gz));
            float sign = MathF.Min(bank, 2.6f); b.Box(-sign, sign, 2.45f, 3.05f, gz - 0.06f, gz + 0.06f, Mat.SteelDark, 0.01f); foreach (int g in new[] { -1, 1 }) b.Cylinder(P(g * (sign - 0.3f), 3.05f, gz), P(g * (sign - 0.3f), H, gz), 0.02f, Mat.SteelDark, -1, 6);
            b.SignFace(P(0f, 2.75f, gz + 0.065f), Vector3.UnitZ, 2.24f, 0.56f, SignGates); b.SignFace(P(0f, 2.75f, gz - 0.065f), -Vector3.UnitZ, 2.24f, 0.56f, SignExit);

            // before them: machines on one side, the shop on the other, seats at the glass
            int machines = Math.Clamp((int)((X - bank) / 1.5f), 3, 6);
            for (int i = 0; i < machines; i++) { float x = -X + 0.45f, z = 8.2f + i * 1.0f; if (z > D - 1.5f) break; b.Box(x - 0.30f, x + 0.30f, floor, 1.75f, z - 0.44f, z + 0.44f, Mat.SteelWhite, 0.02f); b.SignFace(P(x + 0.304f, 1.20f, z), Vector3.UnitX, 0.74f, 0.74f, TicketMachine); }
            Kiosk(b, X - 5.7f, X - 0.5f, 0f, gz + 0.35f); Seats(b, X - 3.2f, 0f, 3.1f); if (X > 14f) Seats(b, -X + 3.4f, 0f, 3.1f);
            b.SignFace(P(0f, HeadLintel + 1.25f, D + 0.10f), Vector3.UnitZ, 1.3f, 1.3f, Clock); b.Box(-0.72f, 0.72f, HeadLintel + 0.53f, HeadLintel + 1.97f, D + 0.03f, D + 0.09f, Mat.SteelDark, 0.02f);

            // steps along the doors, solid down into the ground
            int risers = Risers(s, s.Street); float r = risers == 0 ? 0f : -street / risers, half = HeadDoor + 2.4f, edge = D + HeadLanding;
            b.Box(-half, half, under, 0f, D, edge, Mat.StairTread, 0f, MeshBuilder.Skip.NegY);
            for (int i = 1; i < risers; i++)
            {
                float a = edge + (i - 1) * GateStep, e = a + GateStep, y = -i * r; b.Box(-half, half, under, y, a, e, Mat.StairTread, 0f, MeshBuilder.Skip.NegY);
                if (b.Lod < 2) b.Box(-half + 0.02f, half - 0.02f, y - 0.035f, y + 0.004f, e - 0.045f, e + 0.004f, i == risers - 1 ? Mat.WhiteLine : Mat.NosingDark, 0f);
            }
            if (risers > 0)
            {
                if (b.Lod < 2) { b.Box(-half + 0.02f, half - 0.02f, -0.035f, 0.004f, edge - 0.045f, edge + 0.004f, Mat.WhiteLine, 0f); b.Quad(P(-half + 0.1f, floor, edge - 0.42f), P(half - 0.1f, floor, edge - 0.42f), P(half - 0.1f, floor, edge - 0.12f), P(-half + 0.1f, floor, edge - 0.12f), Vector3.UnitY, Mat.Tactile); }
                float foot = edge + (risers - 1) * GateStep;
                foreach (float x in new[] { -half + 0.08f, -HeadDoor + 0.6f, HeadDoor - 0.6f, half - 0.08f })
                {
                    foreach (float up in new[] { 0.65f, 0.85f }) b.Tube(new[] { P(x, up, D + 0.55f), P(x, up, edge), P(x, street + up, foot), P(x, street + up, foot + 0.3f) }, 0.019f, Mat.Stainless, 8);
                    foreach (var (z, y) in new[] { (D + 0.6f, 0f), (edge, 0f), (foot + 0.25f, street) }) b.Cylinder(P(x, y - 0.1f, z), P(x, y + 0.86f, z), 0.019f, Mat.Stainless, -1, 8);
                }
            }

            // the name, standing on the edge of the roof
            float ny = s.Tower > 0 ? H + 0.35f : H + 0.95f, nz = D + 3.7f; bool kit = s.Tower == 0 && s.Look.HeadRoof != null; if (kit) { nz = s.Look.HeadName.X; ny = s.Look.HeadName.Y - 0.70f; } b.Box(-4.2f, 4.2f, ny + 0.16f, ny + 1.24f, nz - 0.10f, nz, Mat.SteelDark, 0.02f); b.NameFace(P(0f, ny + 0.70f, nz + 0.008f), Vector3.UnitZ, 8.1f, 1.0125f, false);
            if (!kit) foreach (float x in new[] { -3.6f, -1.2f, 1.2f, 3.6f }) b.Box(x - 0.04f, x + 0.04f, ny - 0.15f, ny + 0.2f, nz - 0.09f, nz - 0.03f, Mat.SteelDark, 0f);
            b.Release(); b.Level = false; b.X = Matrix4x4.Identity;
        }

        /// <summary>A round column with four arms to the ceiling, "reach" to every side.</summary>
        static void Tree(MeshBuilder b, Vector3 foot, float height, float reach)
        {
            float fork = height - MathF.Max(1.6f, reach * 1.05f); b.Cylinder(foot, foot + P(0, fork + 0.1f, 0), 0.20f, Mat.SteelWhite, 0.16f, 20); b.Cylinder(foot, foot + P(0, 0.14f, 0), 0.30f, Mat.SteelDark, 0.27f, 20);
            foreach (int g in new[] { -1, 1 }) foreach (int f in new[] { -1, 1 }) b.Beam(foot + P(0, fork, 0), P(foot.X + g * reach, height + 0.02f, foot.Z + f * MathF.Min(reach, foot.Z < 2f ? 0.5f : reach)), 0.16f, 0.16f, Mat.SteelWhite, 0.09f, 0.09f, chamfer: 0.02f);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>The lot of the building, in cells of 8 m.</summary>
        public readonly int LotW = LotWidth, LotD = LotDepth;

        /// <summary>A place in a terminus' hall: x from the middle of the tracks' plan, z from its back, y from the floor. The hall does not follow the tracks.</summary>
        Vector3 InHead(StationSpec s, float x, float y, float z)
        {
            ModernStation.HeadHalf(s.Plan, out float middle, s.Dress.Classic); float back = s.PlatformEnd, aside = _line.Strays ? _line.Stray(new Vector3(middle, 0f, back)) : 0f;
            Vector3 p = _line.Plain(new Vector3(x + aside, 0f, back + z)); p.Y = _line.Rise(back) + s.PlatformTop + y; return p;
        }

        /// <summary>From every platform straight on into the hall, along it to the middle, through the gates and down to the street.</summary>
        void Head(StationSpec s)
        {
            Layout plan = s.Plan; ModernStation.HeadHalf(plan, out float middle, s.Dress.Classic); const float passage = 3f; Open(s);
            Vector3 X(float x, float y, float z) => ToBuilding(InHead(s, x, y, z));
            void Go(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            int centre = Node(), before = -1; float at = 0f; bool passed = false; Vector3 mid = X(middle, 0f, passage);
            foreach (Layout.Platform p in plan.Platforms)
            {
                float x = p.Island ? p.Middle + MathF.Min(0.9f, p.Width * 0.2f) : p.Left >= 0 ? p.X0 + 2.6f : p.X1 - 2.6f; bool here = MathF.Abs(x - middle) < 1.2f; int start = Node(), node = here ? centre : Node(); Vector3 to = here ? mid : X(x, 0f, passage);
                Go(start, node, M(x, s.PlatformTop, s.Z1 - 2.6f), to);
                if (!passed && x > middle && !here) { if (before >= 0) Go(before, centre, X(at, 0f, passage), mid); before = centre; at = middle; passed = true; }
                if (before >= 0) Go(before, node, X(at, 0f, passage), to); if (here) passed = true; before = node; at = here ? middle : x;
            }
            if (!passed) Go(before, centre, X(at, 0f, passage), mid);
            float edge = ModernStation.HeadEdge(s.Dress.Classic), foot = ModernStation.HeadFoot(s), low = s.Street - s.PlatformTop; int top = Node(), bottom = Node();
            if (s.Dress.Classic == null) Go(centre, top, mid, X(middle, 0f, edge));
            else
            {
                // through the gate in the middle, round the desk in the hall on either side, and out between the columns
                const float desk = 4.2f; float to = ClassicHall.ToPlatforms(s.Dress.Classic); Vector3 a = X(middle, 0f, to - s.Dress.Classic.WayOut), d = X(middle, 0f, to - s.Dress.Classic.WayIn); int one = Node(), two = Node(); Go(centre, one, mid, a); _hall = (x, z) => X(middle - x, 0f, to - z);
                foreach (int g in new[] { -1, 1 }) { int beside = Node(); Vector3 m = X(middle + g * desk, 0f, to - s.Dress.Classic.WayMid); Go(one, beside, a, m); Go(beside, two, m, d); }
                Go(two, top, d, X(middle, 0f, edge));
            }
            if (foot - edge < 0.5f) Go(top, bottom, X(middle, 0f, edge), X(middle, low, foot + 1.1f)); else { int end = Node(); Go(top, bottom, X(middle, 0f, edge), X(middle, low, foot + 0.1f)); Go(bottom, end, X(middle, low, foot + 0.1f), X(middle, low, foot + 1.1f)); }
            const float inset = 0.3f; float half = ModernStation.HeadWidth(plan, s.Dress.Classic) * 4f - inset, z0 = foot + inset, z1 = LotD * 8f - inset;
            Squares.Add(new[] { X(middle - half, low, z0), X(middle - half, low, z1), X(middle + half, low, z1), X(middle + half, low, z0) });
            Vector3 a0 = X(middle, low, LotD * 8f - 1.5f), d0 = X(middle, low, LotD * 8f + (_mall?.Beyond ?? 0f)); Paths.Add(new Ground { A = a0, B = Vector3.Lerp(a0, d0, 1f / 3f), C = Vector3.Lerp(a0, d0, 2f / 3f), D = d0, Level = true });
            foreach (float x in new[] { -2.5f, 2.5f }) Doors.Add(new Place { P = X(middle + x, low, LotD * 8f - 1.2f), Heading = 0f });
        }

        /// <summary>Stops and waiting areas of platforms without stairs.</summary>
        void Open(StationSpec s)
        {
            Layout plan = s.Plan; float y = s.PlatformTop;
            for (int i = plan.Platforms.Length - 1; i >= 0; i--)
            {
                Layout.Platform p = plan.Platforms[i];
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), y, s.StopZ.Value, 1));
                if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), y, s.StopZ.Value, -1));
                var a = new List<Vector3>(); float l = p.X0 + (p.Island || p.Left >= 0 ? 0.5f : 0.35f), r = p.X1 - (p.Island || p.Right >= 0 ? 0.5f : 0.35f);
                Line(a, r, y, s.Wait0, s.Wait1); Line(a, l, y, s.Wait1, s.Wait0); Waiting.Add(a.ToArray());
            }
        }
    }
}
