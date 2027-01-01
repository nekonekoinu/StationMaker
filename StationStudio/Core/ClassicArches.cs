using System;
using System.Collections.Generic;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    public sealed partial class Cross
    {
        /// <summary>Is a place of the upper station over the tracks or platforms of the lower one, however far they go on, or right beside them?</summary>
        public bool OverLower(float x, float z, float more)
        {
            if (!_under.Locate(Up(x, 0f, z), out float across, out _, out _, 500f)) return false; Layout p = Lower.Plan; float a = p.Tracks[0] - 3f, c = p.Tracks[p.Tracks.Length - 1] + 3f; foreach (Layout.Platform q in p.Platforms) { a = MathF.Min(a, q.X0); c = MathF.Max(c, q.X1); }
            return across > a - more && across < c + more;
        }
    }

    // The elevated platforms of a classic station: what carries them is in Masonry and Trestle.
    public static partial class ModernStation
    {
        static void Arcade(MeshBuilder b, StationSpec s)
        {
            if (s.Dress.Classic == null) return; StoneEdge(b, s); if (s.Guest != null) return; if (s.Over != null) Trestle(b, s); else if (HasMasonry(s)) Masonry(b, s);
        }

        /// <summary>The platforms' faces to the street: a plain band of stone under a moulding, open where a way leads into the platform.</summary>
        static void StoneEdge(MeshBuilder b, StationSpec s)
        {
            const float u = Viaduct.Under; float top = s.PlatformTop + 0.06f, back = s.Outer, x = s.Outer + 0.15f; Matrix4x4 was = b.X;
            var line = b.Lod == 2 ? new[] { Q(back, u), Q(x, u), Q(x, top), Q(back, top) } : new[] { Q(back, u), Q(x, u), Q(x, top - 0.34f), Q(x + 0.05f, top - 0.32f), Q(x + 0.07f, top - 0.24f), Q(x + 0.16f, top - 0.12f), Q(x + 0.16f, top - 0.03f), Q(back, top) };
            foreach (Face f in Faces(s)) if (!f.Of.Island) { b.X = f.X; foreach (var (a, c) in Cross.Without(s.Z0, s.PlatformEnd, s.Gaps(f.Of))) if (c - a > 0.2f) b.Extrude(line, a, c, false, A.Stone); }
            b.X = was;
        }

        /// <summary>What carries the hall over a road: a girder of riveted iron from one side to the other, on two round columns of stone.</summary>
        static void StreetBeam(MeshBuilder b, Over o, float z, float f, float low, float under)
        {
            float a = -o.Left - (o.OnWalk(-1) ? 0.40f : 0.62f), c = o.Right + (o.OnWalk(1) ? 0.40f : 0.62f), y0 = f - 1.30f, y1 = under + 0.01f; bool near = b.Lod == 0; const Mat iron = Mat.SteelWhite;
            if (b.Lod == 2) b.Box(a, c, y0, y1, z - 0.34f, z + 0.34f, iron);
            else
            {
                b.Box(a, c, y0 + 0.07f, y1, z - 0.126f, z + 0.126f, iron); foreach (int g in new[] { -1, 1 }) Rusty(b, P(a, y0 + 0.07f, z + g * 0.13f), P(c, y0 + 0.07f, z + g * 0.13f), P(c, y1, z + g * 0.13f), P(a, y1, z + g * 0.13f), P(0, 0, g), z + g); b.Box(a - 0.02f, c + 0.02f, y0, y0 + 0.08f, z - 0.34f, z + 0.34f, iron, near ? 0.01f : 0f); b.Box(a - 0.02f, c + 0.02f, y1 - 0.09f, y1, z - 0.34f, z + 0.34f, iron, near ? 0.01f : 0f, MeshBuilder.Skip.PosY);
                int n = Math.Max(4, (int)MathF.Round((c - a) / 1.35f)); for (int i = 0; i <= n; i++) { float x = a + 0.04f + (c - a - 0.08f) * i / n; b.Box(x - 0.035f, x + 0.035f, y0 + 0.075f, y1 - 0.085f, z - 0.30f, z + 0.30f, iron, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); }
                if (near) for (float x = a + 0.2f; x < c; x += 0.30f) foreach (int g in new[] { -1, 1 }) foreach (float y in new[] { y0 + 0.13f, y1 - 0.15f }) b.Box(x - 0.022f, x + 0.022f, y - 0.022f, y + 0.022f, MathF.Min(z + g * 0.12f, z + g * 0.155f), MathF.Max(z + g * 0.12f, z + g * 0.155f), iron, 0.008f, g > 0 ? MeshBuilder.Skip.NegZ : MeshBuilder.Skip.PosZ);
            }
            foreach (float x in new[] { -o.Left, o.Right })
            {
                float r = o.OnWalk(x > 0f ? 1 : -1) ? 0.33f : 0.46f, w = r + 0.10f; int seg = near ? 32 : b.Lod == 1 ? 16 : 8; float foot = low + 0.55f;
                float mark = Shift(z, (int)MathF.Round(x)); AgedBox(b, x - w, x + w, low - 1.5f, foot, z - w, z + w, low, float.NaN, mark); AgedShaft(b, x, z, foot - 0.01f, b.Lod == 2 ? y0 + 0.004f : y0 - 0.38f, r, r * 0.87f, seg, foot, b.Lod == 2 ? y0 : y0 - 0.52f, mark); b.Box(x - w, x + w, y0 - 0.20f, y0 + 0.004f, z - w, z + w, A.Stone, near ? 0.02f : 0f); if (b.Lod == 2) continue;
                b.Cylinder(P(x, foot - 0.01f, z), P(x, foot + 0.14f, z), r + 0.085f, A.Stone, r + 0.02f, seg); b.Cylinder(P(x, y0 - 0.40f, z), P(x, y0 - 0.19f, z), r * 0.87f + 0.01f, A.Stone, r + 0.08f, seg, false); b.Cylinder(P(x, y0 - 0.52f, z), P(x, y0 - 0.46f, z), r * 0.87f + 0.035f, A.Stone, r * 0.87f + 0.035f, seg);
            }
        }
    }
}
