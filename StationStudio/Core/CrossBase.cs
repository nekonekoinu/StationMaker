using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public static partial class ModernStation
    {
        /// <summary>
        /// Under the lower platforms of one building round two elevated tracks: a room on the ground, open to the hall, and storeys up to the lower viaduct, with the same lines as those of the hall.
        /// A place to wait in, see CrossWait.cs; as version 0.92.0 made it (without Record.Clear) nobody walks there and the columns of the lower station stand in it. In the frame of the lower station.
        /// </summary>
        static void WrapBase(MeshBuilder b, StationSpec s)
        {
            Cross c = s.Under; Cross.Cover o = c.Around; if (float.IsNaN(o.Ground)) return; StationSpec over = c.Over; Cladding clad = CladdingOf(over); b.X = Matrix4x4.Identity; b.Level = true; var none = new List<Hole>(); List<Hole> shafts = DownShafts(s); const float corner = 1.0f;
            float f = o.Ground, floor = f + 0.016f, high = o.Base, eaves = MathF.Min(o.Low, high - 0.40f), y = eaves + HallRoof + 0.04f, x0 = o.X0, x1 = o.X1, z0 = o.Base0, z1 = o.Base1, foot = f - 2.6f;
            b.UVOrigin = Q(x0, z0); Sheet(b, x0, x1, z0, z1, floor, Vector3.UnitY, Mat.FloorTile, none); Sheet(b, x0, x1, z0, z1, eaves - 0.004f, -Vector3.UnitY, Mat.Wood, shafts); b.UVOrigin = Vector2.Zero;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g < 0 ? x0 : x1; var w = new Wall(b, false, x, g); var open = new List<(float A, float C)>(); if (g == o.Near && o.Open1 > o.Open0) open.Add((o.Open0, o.Open1)); if (g != o.Near && c.WaitsOpen) open.Add((c.GateAt - c.FarHalf, c.GateAt + c.FarHalf));
                foreach (var (p0, q0) in Cross.Without(z0, z1, open))
                {
                    float p = p0, q = q0; if (p < z0 + 0.01f) { p = MathF.Min(q, p + corner); Pier(b, w, clad, foot, eaves + 0.02f, p0 - TowerOut, p, TowerOut); } if (q > z1 - 0.01f) { q = MathF.Max(p, q - corner); Pier(b, w, clad, foot, eaves + 0.02f, q, q0 + TowerOut, 0f, TowerOut); } if (q - p < 0.05f) continue;
                    w.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, foot, floor + 0.02f, p, q); if (q - p > 0.8f) CurtainWall(b, false, x, p, q, floor, eaves + 0.02f, g, _ => false, true); else Pier(b, w, clad, floor, eaves + 0.02f, p, q);
                }
                Belts(b, false, x, g, high, eaves, float.NaN, z0, z1, EavesOut, EavesOut);
                float end = g < 0 ? z0 : z1; var e = new Wall(b, true, end, g); foreach (int h in new[] { -1, 1 }) Pier(b, e, clad, foot, eaves + 0.02f, h < 0 ? x0 - TowerOut : x1 - corner, h < 0 ? x0 + corner : x1 + TowerOut, h < 0 ? TowerOut : 0f, h < 0 ? 0f : TowerOut);
                e.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, foot, floor + 0.02f, x0 + corner, x1 - corner); CurtainWall(b, true, end, x0 + corner, x1 - corner, floor, eaves + 0.02f, g, _ => false, true); Belts(b, true, end, g, high, eaves, float.NaN, x0, x1, 0f, 0f);
            }
            // light
            int rows = Math.Max(2, (int)MathF.Round((x1 - x0) / 4.2f)); for (int i = 0; i < rows; i++) { float x = x0 + (x1 - x0) * (i + 0.5f) / rows; LightLine(b, x, 0.06f, eaves - 0.016f, z0 + 0.8f, z1 - 0.8f, shafts); b.LampRow(P(x, eaves - 0.3f, z0 + 2f), P(x, eaves - 0.3f, z1 - 2f), c.Waits ? 9f : 6f, c.Waits ? 0.5f : 0.9f); }
            if (c.Waits)
            {
                if (c.WaitsGates) { int o1 = -o.Near; Matrix4x4 was = b.X; b.X = Matrix4x4.CreateScale(o1, 1f, 1f); float wall = o1 * (o1 > 0 ? x1 : x0); GateLine(b, wall + 1.95f, c.WayThrough, floor, eaves, c.FarHalf - 0.12f, c.WayThrough - c.GateAt); foreach (float z in new[] { c.GateAt - c.FarHalf + 0.12f, c.GateAt + c.FarHalf - 0.12f }) Guard(b, P(wall + 0.1f, floor, z), P(wall + 1.95f, floor, z)); b.X = was; }
                WaitingPlace(b, over, c, true, x0 + 0.8f, x1 - 0.8f, z0 + 0.8f, z1 - 0.8f, floor, eaves, Dice(SeedOf(over), 3, 9));
            }
            // the storeys, or a closed band where there is no room for one
            float mid = (z0 + z1) / 2f, half = (z1 - z0) / 2f; int n = Math.Max(1, (int)MathF.Round((high - y) / Storey));
            if (high - y >= LeastStorey) { var ys = new float[n + 1]; for (int i = 0; i <= n; i++) ys[i] = y + (high - y) * i / n; b.X = Matrix4x4.CreateTranslation(0f, 0f, mid); Storeys(b, over, half, shafts.ConvertAll(h => new Hole(h.X0, h.X1, h.Z0 - mid, h.Z1 - mid)), -1000f, x0, x1, ys, 1, n + 2, (p, q) => high, null, mid); b.X = Matrix4x4.Identity; }
            else foreach (int g in new[] { -1, 1 }) { Pier(b, new Wall(b, false, g < 0 ? x0 : x1, g), clad, y - 0.03f, high, z0 - TowerOut, z1 + TowerOut, TowerOut, TowerOut); Pier(b, new Wall(b, true, g < 0 ? z0 : z1, g), clad, y - 0.03f, high, x0 - TowerOut, x1 + TowerOut, TowerOut, TowerOut); }
            // the edge of the lower station's floor, all round
            foreach (int g in new[] { -1, 1 }) { new Wall(b, false, g < 0 ? x0 : x1, g).Box(-0.10f, TowerOut + 0.09f, high - 0.02f, high + 0.42f, z0 - TowerOut - 0.09f, z1 + TowerOut + 0.09f, Mat.SteelWhite, 0.012f); }
            DownStairs(b, s, eaves); b.Level = false;
        }
    }
}
