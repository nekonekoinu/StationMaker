using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A fence between the outermost track and the ground beside it, on a side of the station without a platform. Only for tracks on the ground:
    /// a viaduct has its parapet, a cutting its walls. It stands in line with the masts of the wires. Looks only; nobody walks there.
    /// </summary>
    public sealed partial class StationSpec
    {
        public bool HasFence => ModernStation.HasTrackFence(this, 1) || ModernStation.HasTrackFence(this, -1);
    }

    public static partial class ModernStation
    {
        /// <summary>From the middle of the outermost track.</summary>
        public const float TrackFenceX = 2.6f;
        /// <summary>Another track this near to the fence would run through it.</summary>
        public const float TrackFenceClear = 2.1f;

        public static bool HasTrackFence(StationSpec s, int side) => !s.Elevated && !s.Raised && s.Cut == null && s.Over == null && !(side > 0 ? s.Plan.RightSide : s.Plan.LeftSide);

        static void TrackFence(MeshBuilder b, StationSpec s)
        {
            b.X = Matrix4x4.Identity; Layout plan = s.Plan;
            foreach (int side in new[] { -1, 1 })
            {
                if (!HasTrackFence(s, side)) continue; float x = side < 0 ? plan.Tracks[0] - TrackFenceX : plan.Tracks[plan.Tracks.Length - 1] + TrackFenceX;
                foreach (var (a, c) in FenceRuns(s, side)) FenceRun(b, x, a, c);
            }
        }

        /// <summary>The whole length of the section but for where another track is (Dress.Open, measured from the middle of the platforms).</summary>
        static List<(float A, float C)> FenceRuns(StationSpec s, int side)
        {
            var r = new List<(float, float)>(); float at = s.Z0 + (s.From == null ? 0.1f : 0f), end = s.PlatformEnd - (s.To == null ? 0.1f : 0f);
            foreach (Dress.Gap g in s.Dress.Open)
            {
                if (g.Side != side) continue; float a = s.Mid + g.From, c = s.Mid + g.To; if (c <= at || a >= end) continue;
                if (a - at > 1f) r.Add((at, a)); at = MathF.Max(at, c);
            }
            if (end - at > 1f) r.Add((at, end)); return r;
        }

        static void FenceRun(MeshBuilder b, float x, float a, float c)
        {
            const float foot = 0.16f, top = 1.42f, low = 0.26f; int n = Math.Max(1, (int)MathF.Round((c - a) / 2.4f)); float d = (c - a) / n;
            // the base goes into the ground, which may lie a little lower beside the track
            b.Box(x - 0.08f, x + 0.08f, -0.7f, foot, a, c, Mat.Concrete, 0f, MeshBuilder.Skip.NegY);
            for (int i = 0; i <= n; i++) b.Beam(P(x, foot, a + i * d), P(x, top + 0.05f, a + i * d), 0.07f, 0.07f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0f);
            foreach (float y in new[] { low, top }) b.Beam(P(x, y, a), P(x, y, c), 0.058f, 0.058f, Mat.SteelWhite, chamfer: 0f);
            if (b.Lod > 0) return;
            // bars: flat, seen from both sides
            int k = (int)MathF.Round((c - a) / 0.125f); const float half = 0.009f;
            for (int i = 1; i < k; i++)
            {
                float z = a + (c - a) * i / k; foreach (int g in new[] { -1, 1 }) { float o = x + g * 0.004f; b.Quad(P(o, low, z - half), P(o, low, z + half), P(o, top, z + half), P(o, top, z - half), P(g, 0f, 0f), Mat.SteelWhite); }
            }
        }
    }
}
