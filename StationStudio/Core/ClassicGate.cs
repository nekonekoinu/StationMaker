using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    // The small way in of a classic station: a pavilion of stone where others have a gate house of glass (Gate.cs). It takes the same place, and people
    // walk through it in the same way.
    public static partial class ModernStation
    {
        /// <summary>In the frame of the platform's face, like GateHouse. o: the back of the platform, w: where the steps begin, c: the middle.</summary>
        static void ClassicGate(MeshBuilder b, StationSpec s, float o, float w, float c, float street, float under, bool slim)
        {
            const float F = ClassicKit.Floor, half = GateHalf, thick = 0.42f, door = 2.25f, open = F + 3.25f, wall = F + 3.6f, band = F + 4.3f, link = F + 2.78f, clear = 0.70f /* the gutter of the platform's roof ends before it */;
            Matrix4x4 was = b.X; var at = new Matrix4x4(0, 0, 1, 0, 0, 1, 0, 0, -1, 0, 0, 0, w, s.PlatformTop - F, c, 1f) * was; var k = new ClassicKit(b, at); bool near = k.Near, far = k.Far;
            float back = w - o - clear, foot = under - s.PlatformTop + F, floor = F + 0.004f, v = near ? 0.02f : 0f;
            // the walls: the way in between two windows, a window on either side, open to the platform
            bool lights = !slim && !far; const float w0 = 2.85f, w1 = 3.45f, lo = F + 1.0f, hi = F + 2.9f;
            ClassicKit.Hole In(float a, float e, float y0, float y1) => new ClassicKit.Hole(a, e, y0, y1);
            k.On(0, 0f); k.Wall(-half, half, foot, wall, new[] { In(-w1, -w0, lo, hi), In(-door, door, F, open), In(w0, w1, lo, hi) }, thick, A.Block, A.Stone);
            k.On(1, thick); k.Wall(-half + thick, half - thick, F, wall, new[] { In(-w1, -w0, lo, hi), In(-door, door, F, open), In(w0, w1, lo, hi) }, 0f, A.Travertine, A.Travertine);
            k.On(0, thick * 0.55f); foreach (int g in new[] { -1, 1 }) { float m = g * (w0 + w1) / 2f, r = (w1 - w0) / 2f; k.Window(m - r, m + r, lo, hi, 1, 2, 5, true); }
            foreach (int g in new[] { -1, 1 })
            {
                float a = 0.95f, e = back - 0.35f; var hole = lights ? new[] { In(a, e, lo, hi) } : null; var seen = lights ? new[] { In(-e, -a, lo, hi) } : null;
                // outside and inside; the two frames run in opposite directions along the wall
                if (g > 0) { k.On(2, half); k.Wall(0f, back, foot, wall, hole, thick, A.Block, A.Stone); k.On(3, half - thick); k.Wall(-back, -thick, F, wall, seen, 0f, A.Travertine, A.Travertine); if (lights) { k.On(2, half - thick * 0.45f); k.Window(a, e, lo, hi, 2, 2, 5, true); } }
                else { k.On(3, -half); k.Wall(-back, 0f, foot, wall, seen, thick, A.Block, A.Stone); k.On(2, -half + thick); k.Wall(thick, back, F, wall, hole, 0f, A.Travertine, A.Travertine); if (lights) { k.On(3, -half + thick * 0.45f); k.Window(-e, -a, lo, hi, 2, 2, 5, true); } }
            }
            k.On(1, back); k.Wall(-half, half, F, wall, new[] { In(-half + thick - 0.01f, half - thick + 0.01f, F, link) }, thick, A.Block, A.Stone); k.Plan();
            // from there a low roof goes in under that of the platform
            float end = back + clear - 0.02f, deep = back + clear + 0.05f;
            foreach (int g in new[] { -1, 1 }) { float a = g > 0 ? half - thick : -half; b.Box(a, a + thick, foot, link, back, end, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.NegZ | MeshBuilder.Skip.PosY); }
            b.Quad(P(-half, link, back), P(half, link, back), P(half, link, deep), P(-half, link, deep), -Vector3.UnitY, A.Cream); b.SwapUV = true; b.Quad(P(-half - 0.1f, link + 0.18f, back), P(half + 0.1f, link + 0.18f, back), P(half + 0.1f, link + 0.18f, deep), P(-half - 0.1f, link + 0.18f, deep), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false;
            b.Box(-half - 0.1f, half + 0.1f, link - 0.03f, link + 0.2f, deep, deep + 0.05f, A.Steel); foreach (int g in new[] { -1, 1 }) b.Box(g > 0 ? half : -half - 0.1f, g > 0 ? half + 0.1f : -half, link - 0.03f, link + 0.2f, back, deep, A.Steel);
            // a ceiling, a frieze, a cornice and a low wall round the roof
            const float lid = wall - 0.01f; b.Quad(P(-half + thick, lid, thick), P(half - thick, lid, thick), P(half - thick, lid, back), P(-half + thick, lid, back), -Vector3.UnitY, A.Cream);
            b.Box(-half - 0.04f, half + 0.04f, wall, band, -0.04f, back + 0.04f, A.Stone, v, MeshBuilder.Skip.PosY); if (!far) k.Sweep(-half - 0.04f, half + 0.04f, -0.04f, back + 0.04f, A.Stone, ClassicKit.Sides.All, new ClassicKit.Moulding(0f, wall).Out(0.05f).Up(wall + 0.12f).To(0f, wall + 0.14f));
            k.Sweep(-half - 0.04f, half + 0.04f, -0.04f, back + 0.04f, A.Stone, ClassicKit.Sides.All, ClassicKit.Cornice(band, 0.55f)); const float top = band + 0.44f, rim = 0.28f; float high = top + 0.42f;
            foreach (var (x0, x1, z0, z1) in new[] { (-half, half, 0f, rim), (-half, half, back - rim, back), (-half, -half + rim, rim, back - rim), (half - rim, half, rim, back - rim) }) if (z1 - z0 > 0.02f) b.Box(x0, x1, top - 0.1f, high, z0, z1, A.Stone, v, MeshBuilder.Skip.NegY);
            if (back > 2f * rim) b.Quad(P(-half + rim, top, rim), P(half - rim, top, rim), P(half - rim, top, back - rim), P(-half + rim, top, back - rim), Vector3.UnitY, Mat.Concrete);
            // two columns in the way in, where there is room beside the gates
            if (!slim) foreach (int g in new[] { -1, 1 })
            {
                Vector3 p = P(g * 1.78f, 0f, thick / 2f); const float r = 0.19f; b.Box(p.X - 0.25f, p.X + 0.25f, F, F + 0.12f, p.Z - 0.25f, p.Z + 0.25f, A.Stone, v, MeshBuilder.Skip.NegY);
                k.Lathe(p, new[] { (r * 1.28f, F + 0.12f), (r * 1.3f, F + 0.18f), (r * 1.15f, F + 0.24f), (r, F + 0.32f), (r * 0.97f, F + 1.5f), (r * 0.84f, open - 0.36f), (r * 0.98f, open - 0.33f), (r * 0.84f, open - 0.29f), (r * 0.86f, open - 0.2f), (r * 1.25f, open - 0.11f) }, A.Stone, 24); b.Box(p.X - 0.25f, p.X + 0.25f, open - 0.11f, open, p.Z - 0.25f, p.Z + 0.25f, A.Stone, v, MeshBuilder.Skip.PosY);
            }
            // a plinth, lamps beside the way in and one in the middle
            foreach (int g in new[] { -1, 1 }) b.Box(g > 0 ? door + 0.08f : -half - 0.06f, g > 0 ? half + 0.06f : -door - 0.08f, foot, F + 0.42f, -0.06f, 0f, A.Stone, v, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ);
            foreach (int g in new[] { -1, 1 }) if (!far) { float x = g * 2.55f, y = F + 2.35f; b.Box(x - 0.07f, x + 0.07f, y - 0.32f, y + 0.02f, -0.05f, 0f, A.Bronze, 0f, MeshBuilder.Skip.PosZ); b.Beam(P(x, y - 0.12f, -0.02f), P(x, y - 0.06f, -0.20f), 0.035f, 0.035f, A.Bronze, chamfer: 0f); b.Cylinder(P(x, y - 0.08f, -0.20f), P(x, y - 0.02f, -0.20f), 0.07f, A.Bronze, -1, 10); b.Sphere(P(x, y + 0.10f, -0.20f), 0.13f, Mat.LedSoft, near ? 12 : 8, near ? 8 : 6); }
            foreach (int g in new[] { -1, 1 }) b.Lamp(P(g * 2.55f, F + 2.3f, -0.35f), 0.6f);
            float mid = (thick + back) / 2f; if (!slim) { if (!far) { b.Cylinder(P(0f, wall, mid), P(0f, F + 3.32f, mid), 0.015f, A.Bronze, -1, 6, false); b.Sphere(P(0f, F + 3.14f, mid), 0.19f, Mat.LedSoft, near ? 14 : 8, near ? 8 : 6); } b.Lamp(P(0f, F + 2.9f, mid), 1.0f); }
            // the gates stand where those of a gate house do, with rails from them to the walls
            float line = slim ? 0.95f : 2.05f; for (int i = 0; i < 4; i++) { float q = (i - 1.5f) * 0.95f; b.Box(q - 0.11f, q + 0.11f, floor, F + 0.98f, line - 0.75f, line + 0.75f, A.Bronze, v); b.Box(q - 0.12f, q + 0.12f, F + 0.98f, F + 1.03f, line - 0.76f, line + 0.76f, A.Gold, 0f); }
            foreach (int g in new[] { -1, 1 }) k.Railing(P(g * 1.62f, F, line), P(g * (half - thick - 0.05f), F, line));
            if (!far) { b.Box(-0.84f, 0.84f, F + 2.24f, F + 2.66f, line - 0.05f, line + 0.05f, A.Bronze, v); foreach (float x in new[] { -0.7f, 0.7f }) b.Cylinder(P(x, F + 2.66f, line), P(x, line > back ? link : wall, line), 0.016f, A.Bronze, -1, 6); }
            if (!slim) { float x = half - thick - 0.32f, z = 0.62f + 0.44f; b.Box(x - 0.26f, x + 0.26f, floor, F + 1.75f, z - 0.44f, z + 0.44f, A.Bronze, v); }
            b.X = was; b.UVOrigin = Vector2.Zero;
            // in the frame of the platform: what can be read
            float h = s.PlatformTop, gx = w - line; b.SignFace(P(gx + 0.056f, h + 2.45f, c), Vector3.UnitX, 1.56f, 0.39f, SignGates); b.SignFace(P(gx - 0.056f, h + 2.45f, c), -Vector3.UnitX, 1.56f, 0.39f, SignExit);
            if (!slim) b.SignFace(P(w - 1.06f, h + 1.2f, c + half - thick - 0.584f), -Vector3.UnitZ, 0.74f, 0.74f, TicketMachine);
            b.Box(w + 0.04f, w + 0.10f, h + 3.70f, h + 4.24f, c - 2.2f, c + 2.2f, A.Bronze, v); b.NameFace(P(w + 0.106f, h + 3.97f, c), Vector3.UnitX, 3.84f, 0.48f, false);
        }
    }
}
