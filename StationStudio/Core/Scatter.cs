using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The pictures of floors, roofs and kerbs cover a few metres. Since they show stains and rust (0.99.1) the same patch was seen to come back at every step along a platform.
    /// Here faces are cut where their pictures have joints, and every sheet, slab or board gets the picture of another one, taken by chance but always the same for the same station.
    /// In the paving stains go over the joints: it is painted so that all its cells are alike along their edges, see WearArt.Cloud.
    /// Only texture coordinates change; the new corners lie on the old faces.
    /// </summary>
    public static class Scatter
    {
        /// <summary>U, V: metres from cut to cut (0 = not cut that way). Nu, Nv: how many places there are to choose from, Su, Sv metres apart. Turn: +1 = may be turned round along u, 2 = along v.</summary>
        readonly struct Way
        {
            public readonly float U, V, Su, Sv; public readonly int Nu, Nv, Turn;
            public Way(float u, float v, int nu, float su, int nv, float sv, int turn = 0) { U = u; V = v; Nu = nu; Su = su; Nv = nv; Sv = sv; Turn = turn; }
        }

        /// <summary>Cells of 1.2 m in the paving: what WearArt keeps alike at the edges.</summary>
        public const int PaverCells = 4;

        /// <summary>Far away cells are four times as large, and each begins like the first one near by, so that not everything changes on the way there (long roofs do).</summary>
        static int Far(int lod) => lod == 2 ? 4 : 1;

        static Way? Of(Mat m, bool classic, int lod)
        {
            int far = Far(lod);
            switch (m)
            {
                case Mat.RoofMetal: case Mat.RoofDark: return new Way(0.9f * far, 0f, 16, 0.45f, 16, 0.45f);      // two sheets at a time; along a sheet anything goes
                case Mat.Wood: return classic ? new Way(0.6f * far, 0f, 32, 0.15f, 16, 0.3f) : (Way?)null;
                case Mat.Paver: return new Way(1.2f * far, 1.2f * far, PaverCells, 1.2f, PaverCells, 1.2f);
                case Mat.Concrete: return new Way(4f * far, 0f, 2, 4f, 16, 0.5f, 1);     // from joint to joint
                case Mat.Coping: return new Way(0f, 2f * far, 1, 0f, 4, 2f, 2);
                case Mat.Tactile: return new Way(0f, 1.2f * far, 1, 0f, 16, 0.3f, 2);
                case Mat.TrackWall: return new Way(1f / 6f * far, 0f, 6, 1f / 6f, 1, 0f, 1);        // in bands, see Trims
                default: return null;
            }
        }

        /// <summary>A sheet of a roof is so wide and so long. On a long roof every sheet is taken by chance, not only every row of them.</summary>
        const float Sheet = 0.45f, SheetLong = 3.6f, LongRoof = 6f;
        /// <summary>Where the sheets of a row end, in eighths of a sheet: the picture is painted by this.</summary>
        public static int End(int row) => (row * 5 + (row >> 3) * 3) % 8;

        static uint Hash(int a, int b, int c, int d)
        {
            unchecked { uint h = (uint)(a * 374761393 + b * 668265263 + c * 1274126177 + d * 1103515245); h = (h ^ h >> 13) * 1274126177u; h ^= h >> 16; h = (h ^ h >> 15) * 2246822519u; return h ^ h >> 13; }
        }

        /// <summary>Changes the mesh. look: a picture that a plugin has brought stays as it is, as nobody knows where its joints are. lod: less than 0 = nothing is changed.</summary>
        public static void Apply(Mesh m, Recipe look, int lod)
        {
            if (lod < 0) return; var ways = new Way?[(int)Mat.Count]; for (int i = 0; i < ways.Length; i++) if (look == null || look.Skins == null || !Brought(look, (Mat)i)) ways[i] = Of((Mat)i, look != null && look.Classic, lod);
            var all = new List<Vtx>(16); var row = new List<Vtx>(16); var one = new List<Vtx>(16); var rest = new List<Vtx>(16); var left = new List<Vtx>(16);
            int far = Far(lod); bool second = false; Vector2 lo = default, hi = default; for (int t = 0, n = m.Triangles; t < n; t++)
            {
                Mat mat = m.M[t]; if (!(ways[(int)mat] is Way w)) { second = false; continue; }
                Vtx a = m.V[t * 3], b = m.V[t * 3 + 1], c = m.V[t * 3 + 2]; bool first = true;
                // how large the face is, not this half of it: both halves must be treated alike
                if (second) second = false;
                else
                {
                    lo = Vector2.Min(a.UV, Vector2.Min(b.UV, c.UV)); hi = Vector2.Max(a.UV, Vector2.Max(b.UV, c.UV));
                    if (t + 1 < n && m.M[t + 1] == mat && Halves(a, b, c, m.V[t * 3 + 3], m.V[t * 3 + 4], m.V[t * 3 + 5])) { second = true; for (int k = 3; k < 6; k++) { lo = Vector2.Min(lo, m.V[t * 3 + k].UV); hi = Vector2.Max(hi, m.V[t * 3 + k].UV); } }
                }
                float least = Least(mat); if (hi.X - lo.X < least || hi.Y - lo.Y < least || (w.U == 0f ? 1f : (hi.X - lo.X) / w.U) * (w.V == 0f ? 1f : (hi.Y - lo.Y) / w.V) > 20000f) continue; Vector3 face = Vector3.Cross(b.P - a.P, c.P - a.P);
                float vlo = MathF.Min(a.UV.Y, MathF.Min(b.UV.Y, c.UV.Y)), vhi = MathF.Max(a.UV.Y, MathF.Max(b.UV.Y, c.UV.Y)); bool sheets = (mat == Mat.RoofMetal || mat == Mat.RoofDark) && lod < 2 && hi.Y - lo.Y > LongRoof; if (sheets) w = new Way(Sheet, SheetLong, 16, Sheet, 2, SheetLong);
                var (u0, u1) = Range(a.UV.X, b.UV.X, c.UV.X, w.U); var (v0, v1) = Range(vlo, vhi, vhi, w.V);
                all.Clear(); all.Add(a); all.Add(b); all.Add(c);
                for (int i = u0; i <= u1; i++)
                {
                    if (i < u1) { Split(all, false, (i + 1) * w.U, row, rest); (all, rest) = (rest, all); } else { row.Clear(); row.AddRange(all); }
                    float off = 0f; if (sheets) { off = Hash(i, 0, a.Seed, 77) % 8 * SheetLong / 8f; (v0, v1) = Range(vlo - off, vhi - off, vhi - off, w.V); }
                    for (int j = v0; j <= v1; j++)
                    {
                        if (j < v1) { Split(row, true, (j + 1) * w.V + off, one, left); (row, left) = (left, row); } else { one.Clear(); one.AddRange(row); }
                        if (one.Count < 3) continue; uint h = Hash(i * far, j * far, a.Seed, (int)GameMaterials.GroupOf(mat));
                        for (int k = 0; k < one.Count; k++) { Vtx v = one[k]; v.UV = new Vector2(Moved(v.UV.X, i, w.U, w.Su, (int)(h % (uint)w.Nu), (w.Turn & 1) != 0 && (h >> 20 & 1) != 0, far), Moved(v.UV.Y, j, w.V, w.Sv, (int)((h >> 8) % (uint)w.Nv), (w.Turn & 2) != 0 && (h >> 21 & 1) != 0, far)); if (sheets) v.UV.Y -= off + End((int)(h % 16)) * SheetLong / 8f; one[k] = v; }
                        for (int k = 1; k + 1 < one.Count; k++)
                        {
                            if (!(Vector3.Dot(Vector3.Cross(one[k].P - one[0].P, one[k + 1].P - one[0].P), face) > 0f)) continue;      // no area, or so thin that rounding has turned it over
                            if (first) { m.V[t * 3] = one[0]; m.V[t * 3 + 1] = one[k]; m.V[t * 3 + 2] = one[k + 1]; first = false; } else { m.V.Add(one[0]); m.V.Add(one[k]); m.V.Add(one[k + 1]); m.M.Add(mat); }
                        }
                    }
                }
            }
        }

        /// <summary>On a beam or a fascia nobody sees stains come back, and there are very many of them.</summary>
        static float Least(Mat m) => m == Mat.Concrete ? 0.7f : m == Mat.TrackWall ? 0f : m == Mat.Tactile || m == Mat.Coping ? 0.05f : 0.3f;

        /// <summary>Are these the two triangles of one four-sided face, as MeshBuilder.Quad makes them?</summary>
        static bool Halves(in Vtx a, in Vtx b, in Vtx c, in Vtx p, in Vtx q, in Vtx r)
        {
            if (a.Seed != p.Seed) return false; return Same(a, p) && (Same(c, q) || Same(b, r));      // (a, b, c) and (a, c, d), or both turned over
        }

        static bool Same(in Vtx a, in Vtx b) => a.P == b.P && a.UV == b.UV;

        static bool Brought(Recipe look, Mat m)
        {
            foreach (var e in look.Skins) if (e.Key == m || GameMaterials.GroupOf(e.Key) == GameMaterials.GroupOf(m)) return true; return false;
        }

        static float Moved(float x, int cell, float size, float step, int to, bool turned, int far)
        {
            if (size == 0f) return x + to * step; x -= cell * size; return to * step + (turned ? size / far - x : x);
        }

        /// <summary>From which cell to which; what reaches over an edge by a thousandth of a cell does not count.</summary>
        static (int, int) Range(float a, float b, float c, float size)
        {
            if (size == 0f) return (0, 0); int lo = (int)MathF.Floor(MathF.Min(a, MathF.Min(b, c)) / size + 1e-3f), hi = (int)MathF.Ceiling(MathF.Max(a, MathF.Max(b, c)) / size - 1e-3f) - 1; return (lo, Math.Max(lo, hi));
        }

        static void Split(List<Vtx> p, bool v, float at, List<Vtx> below, List<Vtx> above)
        {
            below.Clear(); above.Clear(); float D(in Vtx x) => (v ? x.UV.Y : x.UV.X) - at;
            for (int i = 0; i < p.Count; i++)
            {
                Vtx a = p[i], b = p[(i + 1) % p.Count]; float da = D(a), db = D(b); if (da <= 0f) below.Add(a); if (da >= 0f) above.Add(a); if (!(da < 0f && db > 0f || da > 0f && db < 0f)) continue;
                // from the lower end always: the face on the other side of this edge gets the very same corner
                if (da > 0f) { (a, b) = (b, a); (da, db) = (db, da); } float f = da / (da - db); Vector3 to = Vector3.Lerp(a.N, b.N, f);
                var c = new Vtx { P = Vector3.Lerp(a.P, b.P, f), N = to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : a.N, UV = Vector2.Lerp(a.UV, b.UV, f), Seed = a.Seed }; if (v) c.UV.Y = at; else c.UV.X = at; below.Add(c); above.Add(c);
            }
        }
    }
}
