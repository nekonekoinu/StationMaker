using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class Layout
    {
        /// <summary>An island is nowhere less wide than this: the strips along its two edges would lie on each other, and at 1.3 m over the tracks.</summary>
        public const float Thinnest = 2.5f;

        public float WidthAt(Platform p, float z) => Spread == null ? p.Width : p.Width + Stray(p.X1, z) - Stray(p.X0, z);

        /// <summary>Where along the whole station this platform is less wide than that.</summary>
        public List<(float A, float C)> Thin(Platform p, float least)
        {
            var r = new List<(float A, float C)>(); if (Spread == null || !p.Island) return r; const float step = 0.5f;
            float z0 = Spread.Mid - Spread.Half, z1 = Spread.Mid + Spread.Half, from = float.NaN; int n = Math.Max(1, (int)MathF.Ceiling((z1 - z0) / step));
            for (int i = 0; i <= n; i++)
            {
                float z = z0 + (z1 - z0) * i / n; bool thin = WidthAt(p, z) < least;
                if (thin && float.IsNaN(from)) from = i == 0 ? z0 : z; if (!thin && !float.IsNaN(from)) { r.Add((from, z)); from = float.NaN; }
            }
            if (!float.IsNaN(from)) r.Add((from, z1)); return r;
        }
    }

    /// <summary>
    /// Where an island gets thin because its two tracks come together, it has neither a roof nor screens with doors: only itself, a few lamps and the posts of the wires.
    /// The other platforms keep theirs. Up to 0.74.0 both went on to the end, however little was left between the tracks.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>With a roof and screens an island is at least so wide.</summary>
        public const float LeastCovered = 4f;

        /// <summary>The parts of an island without a roof and screens, or null when there are none. What is thin for a few metres only does not count, and no short piece is left between two of them or at an end.</summary>
        public static List<(float A, float C)> Uncovered(StationSpec s, Layout.Platform p)
        {
            if (!p.Island || s.Plan.Spread == null) return null; const float little = 5f, piece = 25f; List<(float A, float C)> thin = s.Plan.Thin(p, LeastCovered); thin.RemoveAll(t => t.C - t.A < little); if (thin.Count == 0) return null;
            float z0 = s.Plan.Spread.Mid - s.Plan.Spread.Half, z1 = s.Plan.Spread.Mid + s.Plan.Spread.Half; var r = new List<(float A, float C)>();
            foreach (var t in thin) { float a = t.A - (r.Count > 0 ? r[r.Count - 1].C : z0) < piece ? r.Count > 0 ? r[r.Count - 1].A : z0 : t.A; if (r.Count > 0 && a == r[r.Count - 1].A) r[r.Count - 1] = (a, t.C); else r.Add((a, t.C)); }
            if (z1 - r[r.Count - 1].C < piece) r[r.Count - 1] = (r[r.Count - 1].A, z1); return r;
        }

        static float[] Evenly(StationSpec s, float z0, float z1) { float bay = Bays(s, z0, z1, out int bays); var at = new float[bays + 1]; for (int i = 0; i <= bays; i++) at[i] = z0 + 1f + i * bay; return at; }

        /// <summary>The roofs over this platform instead of one from z0 to z1 on these columns (null = evenly spread): each ends a metre beyond a column, where all of the platform under it is wide enough.</summary>
        static List<(float Z0, float Z1, float[] At)> Roofs(StationSpec s, Layout.Platform p, float z0, float z1, float[] at)
        {
            List<(float A, float C)> open = Uncovered(s, p); if (open == null || !open.Exists(o => o.A < z1 && o.C > z0)) return new List<(float, float, float[])> { (z0, z1, at) };
            var r = new List<(float, float, float[])>(); at ??= Evenly(s, z0, z1); const float past = 1f;
            foreach (var (a, c) in Cross.Without(z0, z1, open))
            {
                float[] on = at.Where(z => (a == z0 || z - past >= a) && (c == z1 || z + past <= c)).ToArray(); if (on.Length < 2) continue;
                r.Add((a == z0 ? z0 : on[0] - past, c == z1 ? z1 : on[on.Length - 1] + past, on));
            }
            return r;
        }

        static void IslandRoofs(MeshBuilder b, StationSpec s, Layout.Platform p, float z0, float z1, float[] at = null)
        {
            b.X = Centre(p); b.Even = true; List<(float Z0, float Z1, float[] At)> roofs = Roofs(s, p, z0, z1, at); foreach (var r in roofs) IslandCanopy(b, s, p.Width / 2f, r.Z0, r.Z1, r.At);
            if (roofs.Count != 1 || roofs[0].Z0 != z0 || roofs[0].Z1 != z1)
            {
                // some light where there is no roof, between the columns there would be: the posts of the wires stand in their places
                at ??= Evenly(s, z0, z1); bool lamp = true;
                for (int i = 0; i + 1 < at.Length; i++) { float z = (at[i] + at[i + 1]) / 2f; if (at[i + 1] - at[i] < 3f || roofs.Exists(r => z > r.Z0 - 2f && z < r.Z1 + 2f)) { lamp = true; continue; } if (lamp) IslandLamp(b, s, z, 0.25f, 0.6f, 1f); lamp = !lamp; }
            }
            b.Even = false;
        }

        /// <summary>For Portals: is there no roof over this platform at this place for the post of the wires to stand on?</summary>
        static Func<Layout.Platform, float, bool> NoRoof(StationSpec s, float z0, float z1, float[] at)
        {
            if (s.Plan.Spread == null) return null; var known = new Dictionary<float, List<(float Z0, float Z1, float[] At)>>();
            return (p, z) => { if (!p.Island) return false; if (!known.TryGetValue(p.X0, out var r)) known[p.X0] = r = Roofs(s, p, z0, z1, at); return !r.Exists(o => z > o.Z0 - 0.1f && z < o.Z1 + 0.1f); };
        }

        /// <summary>Does something that hangs from the roof of an island have one there?</summary>
        static bool UnderRoof(StationSpec s, Layout.Platform p, float z)
        {
            if (s.Dress.Roof || Uncovered(s, p) == null) return true; RoofRun(s, z, out float z0, out float z1, out float[] at); return Roofs(s, p, z0, z1, at).Exists(r => z > r.Z0 + 0.3f && z < r.Z1 - 0.3f);
        }

        /// <summary>A post in the middle of an island with a lamp to either side. from, wide: of the lamps, from the middle.</summary>
        static void IslandLamp(MeshBuilder b, StationSpec s, float z, float from, float wide, float power)
        {
            float h = s.PlatformTop;
            b.Hold(P(0f, 0f, z)); b.Box(-0.15f, 0.15f, h, h + 0.03f, z - 0.15f, z + 0.15f, Mat.SteelDark, 0.005f); b.Beam(P(0f, h, z), P(0f, h + 3.8f, z), 0.12f, 0.12f, Mat.SteelWhite, 0.09f, 0.09f, chamfer: 0.01f);
            foreach (int o in new[] { -1, 1 })
            {
                b.Beam(P(0f, h + 3.66f, z), P(o * (from + wide - 0.1f), h + 3.78f, z), 0.08f, 0.06f, Mat.SteelWhite, chamfer: 0f); float l = MathF.Min(o * from, o * (from + wide)), r = l + wide;
                b.Box(l, r, h + 3.74f, h + 3.82f, z - 0.12f, z + 0.12f, Mat.SteelDark, 0.01f); b.Quad(P(l + 0.04f, h + 3.735f, z - 0.09f), P(r - 0.04f, h + 3.735f, z - 0.09f), P(r - 0.04f, h + 3.735f, z + 0.09f), P(l + 0.04f, h + 3.735f, z + 0.09f), -Vector3.UnitY, Mat.LedWhite);
            }
            b.Lamp(P(0f, h + 3.55f, z), power); b.Release();
        }
    }
}
