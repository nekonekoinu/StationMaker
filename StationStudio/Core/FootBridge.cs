using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The footbridge of a small station: a covered bridge over all tracks beyond the short canopies, with a stair down to every platform
    /// towards the gates. With it one way in is enough for all of them, and there may be platforms between the tracks.
    /// </summary>
    public static partial class ModernStation
    {
        public const float BridgeHalf = 1.7f;
        /// <summary>How long a stair is, from the bridge to its foot, with the same sum as in Stair; and with its roof.</summary>
        static float BridgeRun(StationSpec s) { int n = (int)MathF.Ceiling((s.Floor - s.PlatformTop) / 0.165f); return (n - 1) * 0.30f + 1.2f; }
        /// <summary>The middle of the bridge from that of the station, and how far the platforms have to reach on that side.</summary>
        /// <param name="small">A small station (Halt), whose canopies end before the stairs; elsewhere they are interrupted, and the stairs begin just beyond the station house.</param>
        public static float BridgeAt(float platform, bool small = true) => MathF.Ceiling(((small ? HaltRoof + 0.6f + 1.3f : HouseHalf + 5f) + BridgeRun(new StationSpec { PlatformTop = platform }) + BridgeHalf) * 2f) / 2f;
        public static float BridgeReach(float platform, bool small = true) => BridgeAt(platform, small) + BridgeHalf + (small ? 1.6f : 3.6f /* people go on to the next part of the station */);

        /// <summary>Is there a platform on the side of the way in, and another to go to?</summary>
        public static bool BridgeFits(Layout plan, int front, bool back) => plan.Platforms.Length > 1 && (front > 0 ? plan.RightSide : plan.LeftSide) && (!back || plan.LeftSide && plan.RightSide);

        /// <summary>The part of the platforms where the stairs are, on the side of the bridge: from nearer to the middle to farther.</summary>
        static void BridgeStairs(StationSpec s, out int g, out float near, out float far) { g = MathF.Sign(s.Bridge); far = MathF.Abs(s.Bridge) - BridgeHalf; near = far - BridgeRun(s); }

        static void FootBridge(MeshBuilder b, StationSpec s)
        {
            if (s.Bridge != 0f) FootBridge(b, s, MathF.Sign(s.Bridge), MathF.Abs(s.Bridge)); if (s.Under != null) foreach (Cross.Span o in s.Under.Kept.Bridges) FootBridge(b, s, -o.Down, -o.Down * o.Z);
        }

        /// <summary>The bridge is at g * m, its stairs go down towards -g.</summary>
        static void FootBridge(MeshBuilder b, StationSpec s, int g, float m)
        {
            float far = m - BridgeHalf, y = s.Floor, h = s.PlatformTop, top = y + 2.55f; const float w = BridgeHalf; Layout plan = s.Plan;
            var open = new List<(float A, float C)>();
            foreach (Layout.Platform p in plan.Platforms)
            {
                float a = p.StairX - StairHalf, c = p.StairX + StairHalf; open.Add((a, c)); b.X = Matrix4x4.CreateTranslation(p.StairX, 0, 0); b.Even = p.Island;
                float end = Stair(b, -StairHalf, StairHalf, g * far, -g, y, h, true); if (!Opens(s, p) && (s.Under == null || p.Island || !s.Under.Kept.Gates.Exists(e => e.Side > 0 == p.Left >= 0))) HangingSign(b, P(0f, h + 2.42f, end - g * 0.20f), 2.5f, SignExit, 0.3f);
                // what carries the bridge: two pairs of columns with a beam
                foreach (float z in new[] { m - w + 0.35f, m + w - 0.35f })
                {
                    foreach (float x in new[] { -StairHalf + 0.15f, StairHalf - 0.15f }) { b.Beam(P(x, h, g * z), P(x, y - 0.34f, g * z), 0.26f, 0.26f, Mat.SteelWhite, up: Vector3.UnitZ, chamfer: 0.02f); if (b.Lod < 2) b.Box(x - 0.17f, x + 0.17f, h, h + 0.55f, g * z - 0.17f, g * z + 0.17f, Mat.SteelDark, 0.02f); }
                }
                b.Even = false;
            }
            b.X = Matrix4x4.Identity; open.Sort((p, q) => p.A.CompareTo(q.A)); float x0 = open[0].A - 0.12f, x1 = open[open.Count - 1].C + 0.12f;
            // it is cut into pieces that follow the tracks where these run apart
            var cuts = new List<float> { x0 }; foreach (var (a, c) in open) { cuts.Add(a); cuts.Add(c); } cuts.Add(x1);
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i], c = cuts[i + 1]; bool stair = i % 2 == 1; float z0 = MathF.Min(g * (m - w), g * (m + w)), z1 = z0 + 2f * w;
                b.Quad(P(a, y, z0), P(c, y, z0), P(c, y, z1), P(a, y, z1), Vector3.UnitY, Mat.FloorTile); b.Quad(P(a, y - 0.34f, z0), P(c, y - 0.34f, z0), P(c, y - 0.34f, z1), P(a, y - 0.34f, z1), -Vector3.UnitY, Mat.SteelWhite);
                if (b.Lod == 0) b.Quad(P(a, y + 0.004f, g * m - 0.15f), P(c, y + 0.004f, g * m - 0.15f), P(c, y + 0.004f, g * m + 0.15f), P(a, y + 0.004f, g * m + 0.15f), Vector3.UnitY, Mat.Tactile);
                foreach (int side in new[] { -1, 1 })
                {
                    float z = g * (m + side * w), o = g * side * 0.05f; float l = MathF.Min(z, z + o), r = MathF.Max(z, z + o);
                    if (b.Classic) { ClassicBridgeSide(b, a, c, y, top, z, g * side, side < 0 && stair); continue; }
                    if (side < 0 && stair) { b.Box(a, c, y - 0.42f, y, l, r, Mat.SteelWhite); b.Box(a, c, top - 0.05f, top + 0.2f, l, r, Mat.SteelWhite); continue; }     // the way to the stair
                    b.Box(a, c, y - 0.42f, y + 0.95f, l, r, Mat.SteelWhite); b.Box(a, c, y + 2.2f, top + 0.1f, l, r, Mat.SteelWhite);
                    if (c - a < 0.3f) { b.Box(a, c, y + 0.95f, y + 2.2f, l, r, Mat.SteelWhite); continue; }
                    b.Box(a, c, y + 0.30f, y + 0.52f, MathF.Min(z + o, z + o * 1.2f), MathF.Max(z + o, z + o * 1.2f), Mat.TrainStripe);
                    b.Quad(P(a, y + 0.95f, z + o * 0.5f), P(c, y + 0.95f, z + o * 0.5f), P(c, y + 2.2f, z + o * 0.5f), P(a, y + 2.2f, z + o * 0.5f), P(0, 0, g * side), Mat.Glass);
                    int n = Math.Max(1, (int)MathF.Round((c - a) / 1.6f)); float d = (c - a) / n; for (int k = 0; k <= n; k++) b.Box(a + k * d - 0.035f, a + k * d + 0.035f, y - 0.42f, top, MathF.Min(z, z + o * 1.8f), MathF.Max(z, z + o * 1.8f), Mat.SteelWhite);
                    if (b.Lod < 2) { float rail = z - g * side * 0.10f; b.Cylinder(P(a, y + 0.86f, rail), P(c, y + 0.86f, rail), 0.02f, Mat.Stainless, -1, 8); }
                }
                // a low roof, its ridge along the bridge
                float e0 = z0 - 0.30f, e1 = z1 + 0.30f, zm = (z0 + z1) / 2f, ridge = top + 0.52f, eave = top + 0.16f, ra = i == 0 ? a - 0.35f : a, rc = i + 2 == cuts.Count ? c + 0.35f : c; Vector3 n0 = Vector3.Normalize(P(0f, zm - e0, e0 - zm + (zm - e0) - (ridge - eave))), n1 = P(0f, n0.Y, -n0.Z);
                b.SwapUV = true; b.Quad(P(ra, eave, e0), P(rc, eave, e0), P(rc, ridge, zm), P(ra, ridge, zm), n0, Mat.RoofMetal); b.Quad(P(ra, ridge, zm), P(rc, ridge, zm), P(rc, eave, e1), P(ra, eave, e1), n1, Mat.RoofMetal); b.SwapUV = false;
                b.Quad(P(ra, top + 0.1f, e0), P(rc, top + 0.1f, e0), P(rc, top + 0.1f, e1), P(ra, top + 0.1f, e1), -Vector3.UnitY, Mat.Wood);
                foreach (float z in new[] { e0, e1 }) b.Box(ra, rc, top + 0.08f, eave + 0.02f, z - 0.03f, z + 0.03f, Mat.SteelWhite);
                foreach (var (x, on) in new[] { (ra, i == 0), (rc, i + 2 == cuts.Count) }) if (on)
                    {
                        // both ends are closed
                        Vector3 nx = P(x < (x0 + x1) / 2f ? -1f : 1f, 0f, 0f); b.Quad(P(x, top + 0.1f, e0), P(x, top + 0.1f, e1), P(x, eave, e1), P(x, eave, e0), nx, Mat.SteelWhite); b.Quad(P(x, eave, e0), P(x, eave, e1), P(x, ridge, zm + 0.02f), P(x, ridge, zm - 0.02f), nx, Mat.SteelWhite);
                        float at = nx.X < 0f ? x0 : x1; if (b.Classic) { ClassicBridgeEnd(b, at, nx.X, y, top, z0, z1); continue; } b.Box(at - 0.05f, at + 0.05f, y - 0.42f, y + 0.95f, z0, z1, Mat.SteelWhite); b.Box(at - 0.05f, at + 0.05f, y + 2.2f, top + 0.1f, z0, z1, Mat.SteelWhite); b.Quad(P(at, y + 0.95f, z0), P(at, y + 0.95f, z1), P(at, y + 2.2f, z1), P(at, y + 2.2f, z0), nx, Mat.Glass);
                    }
            }
            if (b.Classic) for (float x = x0 + 2f; b.Lod < 2 && x < x1 - 1.5f; x += 5f) { b.Cylinder(P(x, top + 0.1f, g * m), P(x, top - 0.15f, g * m), 0.02f, ClassicArt.Bronze, -1, 6, false); if (b.Lod == 0) b.Sphere(P(x, top - 0.29f, g * m), 0.16f, Mat.LedSoft, 12, 8); }
            else if (b.Lod < 2) b.Quad(P(x0 + 0.4f, top + 0.09f, g * m - 0.05f), P(x1 - 0.4f, top + 0.09f, g * m - 0.05f), P(x1 - 0.4f, top + 0.09f, g * m + 0.05f), P(x0 + 0.4f, top + 0.09f, g * m + 0.05f), -Vector3.UnitY, Mat.LedWhite);
            b.LampRow(P(x0 + 1.2f, top, g * m), P(x1 - 1.2f, top, g * m), 5f, 0.7f);
        }

        /// <summary>Lamps, seats and names on the islands of a small station beyond its canopies.</summary>
        static void HaltIslands(MeshBuilder b, StationSpec s, float z0, float z1)
        {
            float h = s.PlatformTop;
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                if (!p.Island) continue; b.X = Centre(p); b.Even = true;
                foreach (int g in new[] { -1, 1 })
                {
                    float a = g > 0 ? z1 : -z0, end = (g > 0 ? s.PlatformEnd : -s.Z0) - 2f; int k = 0;
                    for (float z = a + 6f; z < end; z += 14f, k++)
                    {
                        if (Stairs(s, g, z, 1f)) continue;
                        IslandLamp(b, s, g * z, 0.7f, 0.7f, 1.4f);
                        if (k % 2 == 0 && z + 5.5f < end && !Stairs(s, g, z + 4f, 2.6f)) { b.Hold(P(0f, 0f, g * (z + 4f))); NameBoard(b, 0f, h, g * (z + 4f)); b.X = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(p.Middle, 0f, 0f); NameBoard(b, 0f, h, -g * (z + 4f)); b.X = Centre(p); b.Release(); }
                    }
                }
                b.Even = false;
            }
            b.X = Matrix4x4.Identity;
        }

        /// <summary>Are the stairs of the footbridge or the bridge itself there?</summary>
        static bool Stairs(StationSpec s, int g, float z, float room)
        {
            if (s.Bridge == 0f || g != MathF.Sign(s.Bridge)) return false; BridgeStairs(s, out _, out float near, out _); return z > near - 1.5f - room && z < MathF.Abs(s.Bridge) + BridgeHalf + 0.3f + room;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>The platforms of a small station with a footbridge, and the ways over it.</summary>
        void OverBridge(StationSpec s)
        {
            Layout plan = s.Plan; float y = s.PlatformTop, m = MathF.Abs(s.Bridge); int g = MathF.Sign(s.Bridge); Flight f = Steps(s.Floor, y); float far = m + ModernStation.BridgeHalf + 0.2f, near = m - ModernStation.BridgeHalf - f.End - 0.25f; float za = g > 0 ? near : -far, zb = g > 0 ? far : -near, start = s.Wait0, end = s.Wait1;
            for (int i = plan.Platforms.Length - 1; i >= 0; i--)
            {
                Layout.Platform p = plan.Platforms[i];
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), y, s.StopZ.Value, 1));
                if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), y, s.StopZ.Value, -1));
                var a = new List<Vector3>(); void Along(float x, float from, float to) => Line(a, x, y, from, to); const float half = StairHalf + 0.2f, gap = 0.6f;
                if (p.Island)
                {
                    // round the stair, with a narrow gap from it to one edge: an area cannot have a hole
                    float r = p.X1 - 0.5f, l = p.X0 + 0.5f, x = p.StairX, cut = (za + zb) / 2f; Along(r, start, end); Along(l, end, cut + gap / 2f); Along(x - half, cut + gap / 2f, zb); Along(x + half, zb, za); Along(x - half, za, cut - gap / 2f); Along(l, cut - gap / 2f, start);
                }
                else if (p.Left >= 0) { Along(p.X0 + 0.5f, start, end); Along(p.X1 - 0.35f, end, zb); Along(p.StairX - half, zb, za); Along(p.X1 - 0.35f, za, start); }
                else { Along(p.X1 - 0.5f, start, end); Along(p.X0 + 0.35f, end, zb); Along(p.StairX + half, zb, za); Along(p.X0 + 0.35f, za, start); }
                Waiting.Add(a.ToArray());
            }
            BridgeWays(s, g, m, f);
        }

        void BridgeWays(StationSpec s, int g, float m, Flight f)
        {
            Layout plan = s.Plan; float y = s.PlatformTop;
            void Straight(int from, int to, Vector3 p, Vector3 q) { Vector3 a = M(p.X, p.Y, p.Z), d = M(q.X, q.Y, q.Z); Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to }); }
            int last = -1; float before = 0f; float top = m - ModernStation.BridgeHalf;
            foreach (Layout.Platform p in plan.Platforms)
            {
                int on = Node(), head = Node(), a = Node(), b = Node(), c = Node(), foot = Node(); float x = p.StairX; Vector3 V(float t, float h) => new Vector3(x, h, g * (top - t)); if (last >= 0) Straight(last, on, new Vector3(before, s.Floor, g * m), new Vector3(x, s.Floor, g * m)); last = on; before = x;
                Straight(on, head, new Vector3(x, s.Floor, g * m), V(0f, s.Floor)); Link(head, a, V(0f, s.Floor), V(f.LandingTop, f.LandingY)); Link(a, b, V(f.LandingTop, f.LandingY), V(f.LandingBottom, f.LandingY)); Link(b, c, V(f.LandingBottom, f.LandingY), V(f.End, y)); Link(c, foot, V(f.End, y), V(f.End + 1f, y));
            }
        }
    }
}
