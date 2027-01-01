using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using static StationStudio.MeshBuilder;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    public static partial class ModernStation
    {
        /// <summary>The walls of the storeys over the hall under high tracks, as Elevation, but of stone: rows of upright windows, a tall one before the open space, a ledge right under the platforms.</summary>
        static void StoneElevation(MeshBuilder b, float[] ys, List<Zone> zones, float x0, float x1, float half, Func<float, float, float> upper)
        {
            Matrix4x4 was = b.X; var k = new ClassicKit(b, was); bool near = b.Lod == 0; float low = ys[0] - 0.02f, deck = ys[ys.Length - 1];
            // one piece of wall; a, c: along it in its own frame. seen: there is a room behind it, else the windows are dark. inset: no windows so far from its ends
            void Piece(int to, float line, int g, float a, float c, float top, bool tall, bool seen, float inset = 0f)
            {
                var rows = new List<(float Low, float High)>(); if (tall) rows.Add((low + 1.05f, deck - 1.15f)); else for (int i = 0; i + 1 < ys.Length; i++) rows.Add((ys[i] + 1.05f, ys[i + 1] - (i + 2 == ys.Length ? 1.15f : 0.80f)));
                rows.RemoveAll(r => r.High - r.Low < 0.9f); float wide = c - a - 1.0f - 2f * inset; int n = wide < 1.4f ? 0 : Math.Max(1, (int)MathF.Round(wide / 2.9f)); float d = n == 0 ? 0f : wide / n, w = MathF.Min(tall ? 1.7f : 1.35f, d - 0.9f); if (w < 0.7f) n = 0;
                var holes = new List<ClassicKit.Hole>(); for (int i = 0; i < n; i++) { float m = a + inset + 0.5f + (i + 0.5f) * d; foreach (var (lo, hi) in rows) holes.Add(new ClassicKit.Hole(m - w / 2f, m + w / 2f, lo, hi)); }
                k.On(to, line + g * TowerOut); k.Wall(a, c, low, top, holes, TowerOut - WallIn, A.Block, A.Stone); foreach (ClassicKit.Hole h in holes) k.Surround(h.A, h.C, h.Low, h.High, true, 0.18f);
                k.On(to, line + g * (TowerOut - 0.11f)); foreach (ClassicKit.Hole h in holes) k.Window(h.A, h.C, h.Low, h.High, 1, 2, Math.Max(2, (int)MathF.Round((h.High - h.Low) / 0.62f)), seen);
                if (!seen) return; k.On(to ^ 1, line + g * WallIn); k.Wall(-c, -a, low, top, holes.Select(h => new ClassicKit.Hole(-h.C, -h.A, h.Low, h.High)), 0f, Mat.Panel, Mat.Panel);
            }
            // the ledges below and above, all along a side
            void Ledges(int to, float line, int g, float a, float c)
            {
                // in short pieces, for the building is bent with its track: a long one would be a straight beam, and in the way of the stairs behind it
                // those across the tracks have the corners
                k.On(to, line + g * TowerOut); bool side = to >= 2; if (side) { a += 0.02f; c -= 0.02f; } int n = side ? Math.Max(1, (int)MathF.Ceiling((c - a) / 4f)) : 1;
                void Band(float y0, float y1, float o, float bevel, Skip skip)
                {
                    for (int i = 0; i < n; i++) b.Box(a + (c - a) * i / n - (side ? 0f : o), a + (c - a) * (i + 1) / n + (side ? 0f : o), y0, y1, -o, 0.02f, A.Stone, bevel, skip | (side ? Skip.NegX | Skip.PosX : 0));
                }
                Band(low, low + 0.42f, 0.06f, 0f, Skip.PosZ | Skip.NegY); if (b.Lod == 2) return; Band(deck - 0.42f, deck - 0.30f, 0.07f, near && n == 1 ? 0.015f : 0f, Skip.PosZ); Band(deck - 0.30f, deck - 0.03f, 0.15f, near && n == 1 ? 0.03f : 0f, Skip.PosZ);
            }
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? x1 : x0; int to = g > 0 ? 2 : 3;
                for (int i = 0; i < zones.Count; i++)
                {
                    Zone z = zones[i]; float a = i == 0 ? z.A - TowerOut : z.A, c = i == zones.Count - 1 ? z.B + TowerOut : z.B, up = MathF.Max(upper(x, z.A), upper(x, z.B));
                    Piece(to, x, g, g > 0 ? a : -c, g > 0 ? c : -a, up, z.Kind == Space.Void, z.Kind != Space.Closed);
                }
                float from = zones[0].A - TowerOut, end = zones[zones.Count - 1].B + TowerOut; Ledges(to, x, g, g > 0 ? from : -end, g > 0 ? end : -from);
                Zone last = g > 0 ? zones[zones.Count - 1] : zones[0], next = zones.Count == 1 ? last : g > 0 ? zones[zones.Count - 2] : zones[1]; int at = g > 0 ? 1 : 0; bool shut = Shut(last, x1 - x0); float p = x0 - TowerOut, q = x1 + TowerOut;
                Piece(at, g * half, g, g > 0 ? -q : p, g > 0 ? -p : q, deck, !shut && next.Kind == Space.Void, !shut, shut ? 0f : Bookend + TowerOut - 0.5f /* the walls behind its corners, see Backs */); Ledges(at, g * half, g, g > 0 ? -q : p, g > 0 ? -p : q);
                // the walls beside the track go up a little more than those across it: their ends there
                b.X = was; foreach (int o in new[] { -1, 1 }) { float s = o > 0 ? x1 : x0, up = upper(s, g * half); if (up > deck + 0.02f) b.Box(MathF.Min(s + o * WallIn, s + o * (TowerOut - 0.004f)), MathF.Max(s + o * WallIn, s + o * (TowerOut - 0.004f)), deck - 0.02f, up, MathF.Min(g * half - g * 0.1f, g * (half + TowerOut - 0.004f)), MathF.Max(g * half - g * 0.1f, g * (half + TowerOut - 0.004f)), A.Block, 0f, Skip.NegY); }
            }
            b.X = was; b.UVOrigin = Vector2.Zero;
        }
    }
}
