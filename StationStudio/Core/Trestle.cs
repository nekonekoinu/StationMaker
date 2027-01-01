using System;
using System.Collections.Generic;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>
    /// What a classic station over a road stands on: round columns of stone beside the road, far apart as those of the old elevated railways were (15 to 20 m),
    /// a riveted girder across from one to the other, and girders along both sides. There are as many rows in a record as ever; most of them stay without columns.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>From one pair of columns to the next at most.</summary>
        public const float Stride = 20.5f;

        /// <summary>Which rows get columns: from the ends of the platforms towards the hall, as few as can be.</summary>
        public static bool[] Strides(float[] rows, Func<int, bool> can, float hall)
        {
            var r = new bool[rows.Length]; foreach (int g in new[] { -1, 1 })
            {
                int i = g > 0 ? rows.Length - 1 : 0; bool In(int k) => k >= 0 && k < rows.Length && rows[k] * g > 0f; while (In(i) && !can(i)) i -= g; if (!In(i)) continue;
                while (true)
                {
                    r[i] = true; if (rows[i] * g - hall <= Stride) break; int next = -1; for (int k = i - g; In(k); k -= g) { if (!can(k)) continue; if (next >= 0 && MathF.Abs(rows[i] - rows[k]) > Stride) break; next = k; } if (next < 0) break; i = next;
                }
            }
            return r;
        }

        /// <summary>The columns under the edges of the platforms.</summary>
        public static (float L, float R) StrideSides(Layout plan, float radius) { var (l, r) = StoneSides(plan); return (l + StoneOut + 0.25f - radius * 0.5f, r - StoneOut - 0.25f + radius * 0.5f); }
        /// <summary>The thickest of them, half as wide as its foot is.</summary>
        public const float StrideMost = 0.62f + 0.26f;
        /// <summary>Those on a pavement are as thin as the ones of the hall: people pass by, and cars.</summary>
        const float OnKerb = 0.34f;
        /// <summary>Half the foot of one of those.</summary>
        public const float KerbMost = OnKerb + 0.13f;

        /// <summary>The columns of one row: where they are across the station.</summary>
        public static List<float> StrideX(StationSpec s, int row, float radius)
        {
            var (l, r) = StrideSides(s.Plan, radius); Over o = s.Over; Footings f = s.FootingOf(row); if ((f & Footings.Wide) != 0) return new List<float> { -o.Left, o.Right };
            var x = new List<float> { l, r }; if ((f & Footings.Legs) == 0 && r - l > 26f) foreach (Layout.Platform p in s.Plan.Platforms) if (p.Island) x.Insert(x.Count - 1, p.Middle); return x;
        }

        static bool[] TrestleRows(StationSpec s, float[] rows) => Strides(rows, i => s.Ground != null && i < s.Ground.Length && !float.IsNaN(s.Ground[i]) && Viaduct.DeckUnder + s.Line.Rise(rows[i]) - s.Ground[i] > 3f, Over.BeamZ);

        static void Trestle(MeshBuilder b, StationSpec s)
        {
            Matrix4x4 was = b.X; bool level = b.Level; b.X = Matrix4x4.Identity; b.Level = false; b.UVOrigin = Vector2.Zero; bool near = b.Lod == 0, far = b.Lod == 2; float[] rows = Viaduct.Rows(s); var (l, r) = StoneSides(s.Plan); float Foot(int i) => s.Ground[i] - s.Line.Rise(rows[i]);
            bool[] on = TrestleRows(s, rows); const float top = Viaduct.DeckUnder - 0.02f;
            for (int i = 0; i < rows.Length; i++)
            {
                if (!on[i]) continue; float z = Math.Clamp(rows[i], s.Z0 + 0.75f, s.Last - 0.75f), foot = Foot(i), radius = Math.Clamp((top - foot) * 0.052f, 0.42f, 0.62f); List<float> xs = StrideX(s, i, radius); float span = 0f; for (int k = 0; k + 1 < xs.Count; k++) span = MathF.Max(span, xs[k + 1] - xs[k]);
                float deep = Math.Clamp(span * 0.065f, 0.95f, 1.9f), low = top - deep, a = MathF.Min(xs[0] - radius - 0.12f, l + 0.02f), c = MathF.Max(xs[xs.Count - 1] + radius + 0.12f, r - 0.02f); Riveted(b, true, a, c, low, top, z, 0.34f);
                foreach (float x in xs) { bool kerb = (s.FootingOf(i) & Footings.Wide) != 0 && s.Over.OnWalk(x > 0f ? 1 : -1); RoundPier(b, x, z, foot, low, kerb ? OnKerb : radius, kerb ? 0.08f : 0.16f); }
                // curved plates between the girder across and those along the sides
                if (!far) foreach (int g in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 })
                {
                    float x = (g > 0 ? r : l) - g * 0.22f, under = top - 0.08f, rad = MathF.Min(1.5f, deep - 0.05f); int n = near ? 8 : 4; float z0 = z + j * 0.30f; if (MathF.Abs(z0 + j * rad) > (j * z > 0f ? (j > 0 ? s.Last : -s.Z0) : float.MaxValue)) continue;
                    for (int k = 0; k < n; k++)
                    {
                        float t = k * MathF.PI / 2f / n, u = (k + 1) * MathF.PI / 2f / n; Vector2 p = Q(z0 + j * rad * (1f - MathF.Cos(t)), under - rad + rad * MathF.Sin(t)), q = Q(z0 + j * rad * (1f - MathF.Cos(u)), under - rad + rad * MathF.Sin(u));
                        foreach (int e in new[] { -1, 1 }) b.Quad(P(x + e * 0.05f, p.Y, p.X), P(x + e * 0.05f, q.Y, q.X), P(x + e * 0.05f, under + 0.02f, q.X), P(x + e * 0.05f, under + 0.02f, p.X), P(e, 0, 0), A.Steel);
                        Vector3 away = P(0f, -MathF.Sin(t), j * MathF.Cos(t)); b.Beam(P(x, p.Y, p.X), P(x, q.Y, q.X), 0.26f, 0.05f, A.Steel, up: away, caps: false, chamfer: 0f);
                    }
                }
            }
            // along both sides, all the way but for the hall
            float hall = Viaduct.End(s.Extra) + 0.55f; Girders(b, s, s.Z0 + 0.04f, -hall, l, r); Girders(b, s, hall, s.Last - 0.04f, l, r);
            b.X = was; b.Level = level; b.UVOrigin = Vector2.Zero;
        }

        /// <summary>A round column of stone on a high pedestal, under iron.</summary>
        static void RoundPier(MeshBuilder b, float x, float z, float foot, float top, float r, float more)
        {
            bool near = b.Lod == 0, far = b.Lod == 2; int seg = near ? 36 : far ? 8 : 16; float w = r + more, e = more * 0.6f /* how far the base goes */, high = MathF.Min(1.35f, (top - foot) * 0.22f), y = foot + high, head = r * 0.86f; b.Hold(P(x, 0f, z));
            float mark = Shift(z, (int)MathF.Round(x)); AgedBox(b, x - w, x + w, foot - 1.6f, y, z - w, z + w, foot, float.NaN, mark); AgedShaft(b, x, z, y - 0.01f, far ? top : top - 0.40f, r, head, seg, y, far ? top : top - 0.60f, mark); b.Box(x - w - 0.04f, x + w + 0.04f, top - 0.20f, top + 0.004f, z - w - 0.04f, z + w + 0.04f, A.Stone, near ? 0.03f : 0f);
            if (!far)
            {
                b.Box(x - w - e, x + w + e, foot - 1.6f, foot + 0.26f, z - w - e, z + w + e, A.Stone, near ? 0.03f : 0f, MeshBuilder.Skip.NegY); b.Box(x - w - 0.07f, x + w + 0.07f, y - 0.14f, y + 0.05f, z - w - 0.07f, z + w + 0.07f, A.Stone, near ? 0.03f : 0f);
                b.Cylinder(P(x, y + 0.04f, z), P(x, y + 0.20f, z), r + more * 0.7f, A.Stone, r + 0.03f, seg); b.Cylinder(P(x, top - 0.42f, z), P(x, top - 0.19f, z), head + 0.01f, A.Stone, r + more * 0.75f, seg, false); b.Cylinder(P(x, top - 0.60f, z), P(x, top - 0.53f, z), head + 0.05f, A.Stone, head + 0.05f, seg);
            }
            b.Release();
        }
    }
}
