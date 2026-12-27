using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A small station without a hall: every platform has its own gate house towards the street, a short canopy on either side of it,
    /// and lamps along the rest. For tracks on the ground with no island platforms.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>How far the canopies of a small station reach from the gates.</summary>
        public const float HaltRoof = 15f;

        /// <summary>Has every platform a way out with gates on these sides?</summary>
        public static bool HaltFits(Layout plan, int front, bool back, bool bridge = false)
        {
            if (bridge) return BridgeFits(plan, front, back);
            foreach (Layout.Platform p in plan.Platforms) if (p.Island || (p.Left >= 0 ? 1 : -1) != front && !back) return false;
            return plan.Platforms.Length == (back ? 2 : 1);
        }

        /// <summary>What stands on the platforms beyond the canopies.</summary>
        static void HaltThings(MeshBuilder b, StationSpec s)
        {
            float z0 = Lower(s), z1 = Upper(s), h = s.PlatformTop;
            HaltIslands(b, s, z0, z1);
            foreach (Face f in Faces(s))
            {
                if (f.Of.Island) continue; b.X = f.X; float lamp = s.Outer - 0.62f;
                foreach (int g in new[] { -1, 1 })
                {
                    float a = g > 0 ? z1 : -z0, end = (g > 0 ? s.PlatformEnd : -s.Z0) - 0.3f; if (end - a < 1.5f) continue;
                    BackFence(b, s, g, a, end);
                    // lamps, seats and boards with the name
                    int k = 0; for (float z = a + 6f; z < end - 1f; z += 14f, k++)
                    {
                        if (Stairs(s, g, z, 0.8f)) continue; Vector3 foot = P(lamp, h, g * z); b.Box(lamp - 0.13f, lamp + 0.13f, h, h + 0.03f, g * z - 0.13f, g * z + 0.13f, Mat.SteelDark, 0.005f);
                        b.Beam(foot, P(lamp, h + 3.7f, g * z), 0.11f, 0.11f, Mat.SteelWhite, 0.08f, 0.08f, chamfer: 0.01f); b.Beam(P(lamp, h + 3.66f, g * z), P(lamp - 1.5f, h + 3.78f, g * z), 0.08f, 0.06f, Mat.SteelWhite, chamfer: 0f);
                        b.Box(lamp - 1.6f, lamp - 0.8f, h + 3.74f, h + 3.82f, g * z - 0.12f, g * z + 0.12f, Mat.SteelDark, 0.01f); b.Quad(P(lamp - 1.56f, h + 3.735f, g * z - 0.09f), P(lamp - 0.84f, h + 3.735f, g * z - 0.09f), P(lamp - 0.84f, h + 3.735f, g * z + 0.09f), P(lamp - 1.56f, h + 3.735f, g * z + 0.09f), -Vector3.UnitY, Mat.LedWhite);
                        b.Lamp(P(lamp - 1.2f, h + 3.55f, g * z), 1f);
                        if (k % 3 == 0 && z + 5.5f < end && !Stairs(s, g, z + 4f, 1.2f)) NameBoard(b, s.Outer - 0.36f, h, g * (z + 4f));
                    }
                }
            }
            b.X = Matrix4x4.Identity;
            // the wires where there is no roof to carry the beams
            var at = new List<float>(); float every = s.Look.Wires; foreach (int g in new[] { -1, 1 }) { float a = g > 0 ? z1 : -z0, end = (g > 0 ? s.PlatformEnd : -s.Z0) - 2f; for (float z = a - 1f + every; z < end; z += every) { if (Stairs(s, g, z - 0.5f, 0.6f)) z = MathF.Abs(s.Bridge) + BridgeHalf + 1.5f; if (z < end) at.Add(g * (z - 0.5f)); } }
            if (at.Count > 0) Portals(b, s, 1, z0, z1, at.ToArray(), true);
        }
    }
}
