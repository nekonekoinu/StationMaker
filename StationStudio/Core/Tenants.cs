using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What is on the floors over a hall: each is one large room from wall to wall and up to the open space over the hall, a department store, a book shop, a
    /// place with restaurants, or an office. (Up to 0.62.0 there were rooms of eight metres beside each other.) What stands there keeps to a few quiet colours.
    /// Everything here is for looks: nobody walks there. It is worked out from the seed alone, so all levels of detail agree. Heights are level.
    /// </summary>
    public static partial class ModernStation
    {
        enum Use { Store, Food, Books, Office }
        /// <summary>For the program's own pictures: what all floors are. -1 = as the seed says.</summary>
        public static int ShownUse = -1;

        /// <summary>Is there a stair, a lift or a column within so much of a place?</summary>
        static bool Taken(StationSpec s, List<Hole> holes, float x, float z, float rx, float rz, float off)
        {
            foreach (Hole h in holes) if (x + rx > h.X0 && x - rx < h.X1 && z + rz > h.Z0 && z - rz < h.Z1) return true;
            foreach (float t in s.Plan.Tracks) if (MathF.Abs(x - t) < rx + 0.45f) for (float c = 12.5f; c < Viaduct.End(s.Extra) + 8f; c += 7.3f) if (MathF.Abs(MathF.Abs(z + off) - c) < rz + 0.45f) return true;
            return false;
        }

        /// <summary>
        /// Everything on one floor between x0 and x1, z0 and z1. Things stand in rows with ways between them. Near the glass they are made in detail, further in
        /// and far behind a closed wall simpler, and the middle of a broad floor stays empty but for a core with the lifts for goods and the back rooms.
        /// blank: where the long walls are closed; wall0, wall1: there is a wall at that end too, else the open space.
        /// </summary>
        static void Furnish(MeshBuilder b, StationSpec s, float x0, float x1, float z0, float z1, float f, float ceiling, List<Zone> blank, List<Hole> holes, int seed, int storey, int storeys, float off, bool wall0, bool wall1)
        {
            if (z1 - z0 < 2f) return; float mid = (x0 + x1) / 2f, wide = x1 - x0, light = s.Look.Upstairs, room = ceiling - f; bool full = b.Lod < 2, fine = b.Lod == 0; int dice = Dice(seed, storey, 5); const Mat dark = Mat.SteelDark, wood = Oak;
            Use use = storeys == 1 ? (dice % 2 == 0 ? Use.Food : Use.Store) : storey == 0 ? Use.Store : storey == storeys - 1 ? (storeys > 2 ? Use.Office : Use.Food) : storey % 2 == 1 ? (dice % 2 == 0 ? Use.Food : Use.Books) : Use.Store; if (ShownUse >= 0) use = (Use)ShownUse;
            Mat cloth = (dice / 3 % 3) switch { 0 => Mat.ClothA, 1 => Mat.SeatShell, _ => Mat.ClothC }, chair = (dice / 5 % 3) switch { 0 => Mat.SteelDark, 1 => White, _ => Oak };
            b.Boards = 3.4f;
            // how far behind a closed wall a place is: from the next glass, or from the open space; 0 = behind glass
            float Behind(float z)
            {
                foreach (Zone q in blank) if (z > q.A && z < q.B) { float d = 99f; if (q.A > z0 + 1.5f || !wall0) d = MathF.Min(d, z - q.A); if (q.B < z1 - 1.5f || !wall1) d = MathF.Min(d, q.B - z); return d; } return 0f;
            }
            float most = fine ? 99f : full ? 4.5f : 0f;
            // light: long lines from end to end, the same on every floor
            foreach (int g in new[] { -1, 1 }) foreach (float d in new[] { 1.6f, 4.6f }) if (d < wide / 2f - 0.8f) LightLine(b, (g > 0 ? x1 : x0) - g * d, 0.05f, ceiling - 0.012f, z0 + 0.3f, z1 - 0.3f, holes);
            int lamps = Math.Max(1, (int)MathF.Round((z1 - z0) / 7.4f)); foreach (int g in new[] { -1, 1 }) for (int i = 0; i < lamps; i++) { float x = (g > 0 ? x1 : x0) - g * MathF.Min(2.8f, wide * 0.25f), z = z0 + (z1 - z0) * (i + 0.5f) / lamps; if (!Taken(s, holes, x, z, 0f, 0f, off)) b.Lamp(P(x, ceiling - 0.3f, z), light * 0.9f, true); }
            // the core
            float ch = MathF.Min(2.4f, wide * 0.13f), c0 = (z0 + z1) / 2f - 3.2f, c1 = c0 + 6.4f; bool core = z1 - z0 > 11f && wide > 13f && !Taken(s, holes, mid, (c0 + c1) / 2f, ch + 0.3f, 3.5f, off);
            if (core)
            {
                b.Box(mid - ch, mid + ch, f, ceiling, c0, c1, Mat.Wood); if (full && use != Use.Food) foreach (int g in new[] { -1, 1 })
                {
                    foreach (float z in new[] { c0 + 1.5f, c0 + 3.2f, c0 + 4.9f }) { b.Box(MathF.Min(mid + g * (ch - 0.02f), mid + g * (ch + 0.03f)), MathF.Max(mid + g * (ch - 0.02f), mid + g * (ch + 0.03f)), f, f + 2.15f, z - 0.55f, z + 0.55f, Mat.Stainless, 0.008f); if (fine) b.Box(MathF.Min(mid + g * (ch + 0.02f), mid + g * (ch + 0.034f)), MathF.Max(mid + g * (ch + 0.02f), mid + g * (ch + 0.034f)), f, f + 2.12f, z - 0.008f, z + 0.008f, dark); }
                    if (use == Use.Store && room > 2.95f) Put(b, mid + g * ch, f, (c0 + c1) / 2f, g > 0 ? 0f : MathF.PI, () => { foreach (int e in new[] { -1, 1 }) Framed(b, 2.56f, 1.04f, 0.52f, Prints.Board(Prints.Of(dice / 11, e + 2))); });
                }
                if (full) foreach (int e in new[] { -1, 1 }) foreach (int g in ch > 1.7f ? new[] { -1, 1 } : new[] { 0 }) Put(b, mid + g * ch * 0.5f, f, e < 0 ? c0 : c1, e > 0 ? -Right : Right, () => Framed(b, 1.45f, 1.16f, 1.74f, Prints.Poster(dice / 13 + e + g * 2)));
            }
            bool Free(float x, float z, float rx, float rz) => !(core && MathF.Abs(x - mid) < ch + rx + 0.5f && z + rz > c0 - 0.4f && z - rz < c1 + 0.4f) && !Taken(s, holes, x, z, rx, rz, off);
            // rows from both long walls inwards
            float reach = MathF.Min(wide / 2f - 0.6f, 8.2f);
            foreach (int g in new[] { -1, 1 })
            {
                Matrix4x4 was = b.X; float front = g > 0 ? x1 : -x0; b.X = Matrix4x4.CreateScale(g, 1f, 1f) * was; bool Ok(float d, float z, float rx, float rz) => z - rz > z0 - 0.3f && z + rz < z1 + 0.3f && Free(g * (front - d), z, rx, rz); int cell = 0, side = (g + 1) * 50;
                void Rows(float d0, float dx, float dz, float rx, float rz, Action<int, int, bool> put, Action far)
                {
                    int n = Math.Max(1, (int)((z1 - z0) / dz)), row = 0; for (float d = d0; d + rx < reach + 0.4f; d += dx, row++) for (int i = 0; i < n; i++, cell++)
                    {
                        float z = z0 + (z1 - z0) * (i + 0.5f) / n, behind = Behind(z); if (behind > most || !Ok(d, z, rx, rz)) continue; int c = cell, r = row; bool near = fine && row < 2 && behind < 3.5f; Put(b, front - d, f, z, 0f, () => { if (full) put(c, r, near); else far(); });
                    }
                }
                // beside the glass, piece by piece
                void Edge(float step, float d, float rx, float rz, Action<int, bool> put) { if (full) for (int i = 0; ; i++) { float z = z0 + 0.4f + (i + 0.5f) * step; if (z + rz > z1) break; if (Behind(z - rz) > 0f || Behind(z + rz) > 0f || !Ok(d, z, rx, rz)) continue; int c = i; Put(b, front - d, f, z, 0f, () => put(c, fine)); } }
                // before the closed walls, and at the end of the building: their front looks into the room
                void Walls(float step, float deep, Action<int, bool> put)
                {
                    if (!full) return; foreach (Zone q in blank)
                    {
                        float a = MathF.Max(q.A, z0) + 0.25f, c = MathF.Min(q.B, z1) - 0.25f; int n = (int)((c - a) / step); for (int i = 0; i < n; i++) { float z = (a + c) / 2f + (i - (n - 1) / 2f) * step, behind = Behind(z); if (behind > most || !Ok(InnerWall + deep / 2f, z, deep / 2f, step / 2f - 0.05f)) continue; int k = i + side; Put(b, front - InnerWall, f, z, MathF.PI, () => put(k, fine)); }
                    }
                    if (fine) foreach (int e in new[] { -1, 1 }) { if (e < 0 ? !wall0 : !wall1) continue; float z = e < 0 ? z0 - 0.25f : z1 + 0.25f; for (float d = 1.9f; d + step / 2f < wide / 2f; d += step) { if (!Ok(d, z - e * 0.4f, step / 2f - 0.05f, 0.3f)) continue; int k = (int)(d * 3f) + side; Put(b, front - d, f, z, e < 0 ? -Right : Right, () => put(k, false)); } }
                }
                switch (use)
                {
                    case Use.Store:
                        // a department every few metres: clothes, cosmetics and the like, things for the home
                        Rows(1.75f, 2.5f, 2.35f, 0.62f, 0.85f, (i, row, near) =>
                        {
                            int d = Dice(dice, i, side); int part = Dice(dice, (int)((i % Math.Max(1, (int)((z1 - z0) / 2.35f))) / 4), 41) % 3;
                            if (part == 1) { if (d % 4 == 0) Counter(b, d, near); else Shelving(b, 0.82f, 0.62f, 1.38f, 3, true, k => k == 2 && d % 3 == 0 ? Prints.Row.Covers : Prints.Row.Goods, d, near, d % 2 == 0 ? White : wood, d); return; }
                            if (part == 2 && d % 3 == 0) { Sofa(b, 0.80f, cloth, near, true); return; } if (part == 2 && d % 3 == 1) { Shelving(b, 0.80f, 0.50f, 1.06f, 2, true, _ => d % 2 == 0 ? Prints.Row.Covers : Prints.Row.Novels, d, near, wood); return; }
                            if (d % 3 != 0) Rack(b, d, near); else Piles(b, d, near);
                        }, () => b.Box(-0.4f, 0.4f, 0f, 0.95f, -0.7f, 0.7f, Mat.ClothC, 0f, MeshBuilder.Skip.NegY));
                        Walls(2.3f, 0.5f, (i, near) =>
                        {
                            int d = Dice(dice, i, 77); if (d % 4 == 0) { Framed(b, 1.62f, 1.30f, 1.95f, Prints.Poster(d / 4)); return; }
                            if (d % 4 == 1) { Framed(b, 2.30f, 1.40f, 0.70f, Prints.Board(Prints.Of(dice / 11, d / 4))); Put(b, 0.28f, 0f, 0f, 0f, () => Garments(b, Prints.Row.Tops, -1.0f, 1.0f, 1.55f, 0.72f, d % 60 * 0.1f, d / 3, true)); if (b.Lod == 0) b.Cylinder(P(0.28f, 1.55f, -1.05f), P(0.28f, 1.55f, 1.05f), 0.013f, dark, 0.013f, 5, false); return; }
                            Put(b, 0.18f, 0f, 0f, 0f, () => Shelving(b, 1.08f, 0.36f, MathF.Min(2.15f, room - 0.5f), 5, false, k => d % 4 == 2 ? Prints.Row.Goods : k > 2 ? Prints.Row.Covers : Prints.Row.Novels, d, near, d % 2 == 0 ? White : wood));
                        });
                        if (fine && room > 3.0f) for (float z = z0 + 4.2f; z < z1 - 2f; z += 8.6f) if (Behind(z) < 3f && Ok(3.0f, z, 0.7f, 0.1f)) { float at = z; Put(b, front - 3.0f, f, at, 0f, () => Hanging(b, room, Prints.Of(dice / 11, (int)(at - z0)))); }
                        break;
                    case Use.Food:
                        // a long board by the glass with stools, small tables, benches that face each other; bars along the core
                        Edge(4.0f, 0.75f, 0.5f, 1.75f, (i, near) => { if (i % 4 == 3) { foreach (int e in new[] { -1, 0, 1 }) Put(b, 0.1f, 0f, e * 1.2f, 0f, () => Plant(b, 0.95f, i * 7 + e)); return; } b.Box(-0.05f, 0.37f, 0.98f, 1.03f, -1.7f, 1.7f, wood, 0.012f); foreach (int e in new[] { -1, 1 }) b.Box(0.10f, 0.20f, 0f, 0.98f, e * 1.6f - 0.02f, e * 1.6f + 0.02f, dark); for (int k = 0; k < 5; k++) Put(b, -0.35f, 0f, -1.35f + k * 0.675f, 0f, () => Stool(b, cloth)); });
                        Rows(2.55f, 2.1f, 2.0f, 0.55f, 0.95f, (i, row, near) => { int d = Dice(dice, i, side); if (row == 1) Booth(b, cloth, near); else if (d % 9 == 0) Plant(b, 1.1f, d); else Round(b, 0.36f, 2 + (row > 0 ? d % 3 / 2 : 0), chair, near, Right + (d % 5 - 2) * 0.14f); if (row < 2 && near) Lampshade(b, 1.80f, room, 0.19f); }, () => b.Box(-0.33f, 0.33f, 0.4f, 0.74f, -0.6f, 0.6f, dark));
                        Walls(2.4f, 1.3f, (i, near) => { Put(b, 0.40f, 0f, 0f, 0f, () => Sofa(b, 1.18f, cloth, near, false)); foreach (int e in new[] { -1, 1 }) Put(b, 1.02f, 0f, e * 0.58f, 0f, () => { Disc(b, 0.30f, 0.71f, 0.74f, wood, wood, near ? 14 : 8); if (b.Lod == 0) b.Cylinder(Vector3.Zero, P(0f, 0.71f, 0f), 0.03f, dark, 0.03f, 5, false); }); if (i % 2 == 0) Framed(b, 1.75f, 1.40f, 0.70f, Prints.Board((i / 2 % 3) switch { 0 => Prints.Brand.Perlow, 1 => Prints.Brand.Arvel, _ => Prints.Brand.Nevaro })); else foreach (int e in new[] { -1, 0, 1 }) Put(b, 0f, 0f, e * 0.62f, 0f, () => Framed(b, 1.72f, 0.46f, 0.69f, Prints.Poster((e & 1) == 0 ? 0 : e < 0 ? 6 : 3))); });
                        if (core) Bar(b, ch + (g > 0 ? mid : -mid), c0 + 0.4f, c1 - 0.4f, f, room, dark, dice, fine, g);
                        break;
                    case Use.Books:
                        // places to read by the glass, shelves across the room
                        Edge(2.9f, 1.0f, 0.5f, 1.3f, (i, near) => { if (i % 3 == 2) { Put(b, 0.05f, 0f, 0f, 0f, () => Low(b, near, i)); foreach (int e in new[] { -1, 1 }) Put(b, 0f, 0f, e * 0.86f, e * Right, () => Seat(b, chair, near)); return; } Put(b, 0f, 0f, -0.25f, MathF.PI, () => Sofa(b, 0.92f, cloth, near, true)); Put(b, 0.1f, 0f, 1.08f, 0f, () => Plant(b, 1.05f, i)); });
                        Rows(2.95f, 3.1f, 1.75f, 1.15f, 0.25f, (i, row, near) => { int d = Dice(dice, i, side); Put(b, 0f, 0f, 0f, Right, () => Shelving(b, 1.12f, 0.40f, 1.46f, 4, true, k => k == 3 && d % 2 == 0 ? Prints.Row.Covers : d % 3 == 0 ? Prints.Row.Novels : Prints.Row.Books, d, near, wood, d)); }, () => b.Box(-1.12f, 1.12f, 0f, 1.42f, -0.17f, 0.17f, wood, 0f, MeshBuilder.Skip.NegY));
                        Walls(2.3f, 0.45f, (i, near) => { int d = Dice(dice, i, 77); Put(b, 0.17f, 0f, 0f, 0f, () => Shelving(b, 1.13f, 0.34f, MathF.Min(2.35f, room - 0.3f), 6, false, k => k == 2 || k == 3 && d % 2 == 0 ? Prints.Row.Covers : k % 2 == 0 ? Prints.Row.Books : Prints.Row.Novels, d, near, wood)); });
                        break;
                    default:
                        Rows(2.5f, 3.4f, 2.7f, 1.35f, 1.1f, (i, row, near) =>
                        {
                            int d = Dice(dice, i, side); if (d % 7 == 0) { Round(b, 0.62f, 4, chair, near, 0.4f); return; } if (d % 7 == 1 && row == 0) { foreach (int e in new[] { -1, 1 }) Put(b, 0f, 0f, e * 0.78f, e * Right, () => Sofa(b, 0.78f, cloth, near, true)); Low(b, near, d); Put(b, -1.15f, 0f, 0f, 0f, () => Plant(b, 1.15f, d)); return; }
                            Put(b, 0f, 0f, 0f, Right, () => Desk(b, dark, d, near));
                        }, () => b.Box(-1.35f, 1.35f, 0.70f, 0.74f, -0.68f, 0.68f, wood));
                        Walls(2.3f, 0.45f, (i, near) => { int d = Dice(dice, i, 77); Put(b, 0.20f, 0f, 0f, 0f, () => Shelving(b, 1.10f, 0.40f, 0.92f, 2, false, _ => Prints.Row.Novels, d, near, White)); if (d % 2 == 0) Framed(b, 1.70f, 0.72f, 1.08f, Prints.Poster(d / 2)); else foreach (int e in new[] { -1, 1 }) Put(b, 0.20f, 0.52f, e * 0.7f, 0f, () => Plant(b, 0.6f, d + e)); });
                        break;
                }
                if (full) foreach (float z in new[] { z0 + 0.5f, z1 - 0.5f }) if (Behind(z) < 3f && Ok(0.65f, z, 0.35f, 0.35f)) { float at = z; Put(b, front - 0.65f, f, at, 0f, () => Plant(b, 1.0f, (int)(at * 7f) & 63)); }
                b.X = was;
            }
            b.Boards = 1f;
        }

        /// <summary>A bar before the core: a counter with a round corner at each end, a case with cakes, bottles behind, the name over it. back: the core's wall, everything else towards +x of the frame.</summary>
        static void Bar(MeshBuilder b, float back, float z0, float z1, float f, float room, Mat m, int dice, bool fine, int g)
        {
            float half = (z1 - z0) / 2f; if (half < 0.6f) return; Put(b, back, f, (z0 + z1) / 2f, 0f, () =>
            {
                Put(b, 1.55f, 0f, 0f, 0f, () => { Slab(b, 0.30f, half, 0f, 1.02f, 0.18f, m, Oak); Slab(b, 0.37f, half + 0.06f, 1.02f, 1.06f, 0.24f, White, White); });
                for (int r = 0; r < 2; r++) { b.Box(0f, 0.30f, 1.13f + r * 0.44f, 1.155f + r * 0.44f, -half + 0.1f, half - 0.1f, Mat.SteelDark); Stocked(b, P(0.24f, 0f, half - 0.14f), P(0.24f, 0f, -half + 0.14f), 1.155f + r * 0.44f, 1.50f + r * 0.44f, Vector3.UnitX, Prints.Row.Goods, 1.7f * r + dice % 9 * 0.2f); }
                b.Box(0f, 0.55f, 0f, 0.90f, -half + 0.1f, half - 0.1f, Mat.Stainless, 0f, MeshBuilder.Skip.NegX | MeshBuilder.Skip.NegY); if (!fine) return;
                Prints.Brand name = ((dice / 3 + (g > 0 ? 1 : 0)) % 3) switch { 0 => Prints.Brand.Perlow, 1 => Prints.Brand.Arvel, _ => Prints.Brand.Nevaro }; if (room > 2.9f) Framed(b, 2.50f, 1.24f, 0.62f, Prints.Board(name));
                // the case
                Put(b, 1.55f, 1.06f, half * 0.45f, 0f, () => { const float w = 0.62f, h = 0.36f; Stocked(b, P(0.02f, 0f, w), P(0.02f, 0f, -w), 0.02f, 0.32f, Vector3.UnitX, Prints.Row.Food, 2.1f); Stocked(b, P(-0.02f, 0f, -w), P(-0.02f, 0f, w), 0.02f, 0.32f, -Vector3.UnitX, Prints.Row.Food, 2.1f); b.Box(-0.20f, 0.20f, h - 0.02f, h, -w, w, Mat.SteelDark); b.Box(-0.20f, 0.20f, 0f, 0.02f, -w, w, Mat.SteelDark); b.Quad(P(0.20f, 0.02f, -w), P(0.20f, 0.02f, w), P(0.20f, h - 0.02f, w), P(0.20f, h - 0.02f, -w), Vector3.UnitX, Mat.Glass); });
                // the coffee machine and the till
                Put(b, 0.33f, 0.90f, -half * 0.45f, 0f, () => { b.Box(-0.20f, 0.20f, 0.05f, 0.42f, -0.36f, 0.36f, Mat.Stainless, 0.03f); foreach (int e in new[] { -1, 1 }) { b.Cylinder(P(0.24f, 0.16f, e * 0.17f), P(0.24f, 0.24f, e * 0.17f), 0.035f, Mat.SteelDark, 0.035f, 8); b.Box(0.20f, 0.36f, 0.18f, 0.21f, e * 0.17f - 0.012f, e * 0.17f + 0.012f, Mat.SteelDark); } for (int i = 0; i < 4; i++) b.Cylinder(P(-0.05f, 0.42f, -0.24f + i * 0.16f), P(-0.05f, 0.50f, -0.24f + i * 0.16f), 0.032f, White, 0.040f, 7); });
                Put(b, 1.42f, 1.06f, -half * 0.55f, 0.2f, () => { b.Box(-0.02f, 0.02f, 0f, 0.12f, -0.03f, 0.03f, Mat.SteelDark); b.Box(-0.02f, 0.02f, 0.10f, 0.32f, -0.16f, 0.16f, Mat.SteelDark, 0.008f); b.PrintFace(P(-0.024f, 0.21f, 0f), -Vector3.UnitX, 0.29f, 0.19f, Prints.Screen(3)); });
                for (int i = 0; i < 4; i++) Put(b, 1.55f, 0f, -half + (i + 0.5f) * half / 2f, 0f, () => Lampshade(b, 1.95f, room, 0.15f)); for (float z = -half + 0.5f; z < half - 0.3f; z += 0.72f) Put(b, 2.20f, 0f, z, 0f, () => Stool(b, Oak));
            });
        }

        /// <summary>A lamp on a cord; y: its lower edge.</summary>
        static void Lampshade(MeshBuilder b, float y, float ceiling, float r)
        {
            if (y + 0.25f > ceiling || b.Lod > 0) return; b.Cylinder(P(0f, y + 0.2f, 0f), P(0f, ceiling, 0f), 0.008f, Mat.SteelDark, 0.008f, 4, false); b.Cylinder(P(0f, y, 0f), P(0f, y + 0.13f, 0f), r, Mat.SteelDark, r * 0.72f, 12, false); b.Cylinder(P(0f, y + 0.13f, 0f), P(0f, y + 0.20f, 0f), r * 0.72f, Mat.SteelDark, r * 0.16f, 12, false);
            var o = new List<Vector3>(); for (int i = 0; i < 8; i++) { float t = i * MathF.PI / 4f; o.Add(P(r * 0.6f * MathF.Cos(t), y + 0.015f, r * 0.6f * MathF.Sin(t))); } for (int i = 1; i < 7; i++) b.Tri(o[0], o[i], o[i + 1], -Vector3.UnitY, Mat.LedWarm);
        }

        // ---------------------------------------------------------------- the hall below

        /// <summary>
        /// What stands along the glass of a long hall, with its back to it; x: the glass. Never nearer to the middle of the hall than a bench or a machine was
        /// before (0.92 m), and never more than 1.1 m to both sides of z: people walk beside it.
        /// </summary>
        static void AlongGlass(MeshBuilder b, float x, float f, float z, int slot, int seed)
        {
            // seats most of the time, then things that stand in groups; a gap now and then
            int[] row = { 0, 0, 1, 2, 0, 3, 5, 0, 4, 1, 0, 2 }; int kind = row[(slot + seed) % row.Length];
            void Back(float half, float high, bool posters)      // so that one does not look at the backs of machines from the street
            {
                b.Box(x - 0.17f, x - 0.13f, f, f + high, z - half, z + half, Mat.SteelDark); if (!posters || b.Lod > 0) return; foreach (int g in new[] { -1, 1 }) b.SignFace(P(x - 0.126f, f + 1.10f, z + g * 0.54f), Vector3.UnitX, 0.90f, 1.31f, (slot + g & 2) == 0 ? Poster1 : Poster2);
            }
            switch (kind)
            {
                case 0: Bench(b, x - 0.62f, f, z, 4); return;
                case 1:         // green
                    b.Box(x - 0.85f, x - 0.35f, f, f + 0.48f, z - 1.05f, z + 1.05f, Mat.Wood, 0.015f); if (b.Lod < 2) for (int i = 0; i < 5; i++) b.Sphere(P(x - 0.60f, f + 0.62f + 0.07f * (Dice(seed, slot, i) % 4), z - 0.82f + i * 0.41f), 0.27f + 0.02f * (Dice(slot, i, 3) % 3), Mat.Leaf, 8, 5); return;
                case 2: foreach (int g in new[] { -1, 1 }) VendingMachine(b, x - 0.55f, f, z + g * 0.56f); Back(1.1f, 1.95f, true); return;
                case 3:         // lockers
                    b.Box(x - 0.75f, x - 0.19f, f, f + 1.86f, z - 1.05f, z + 1.05f, Mat.SteelWhite, 0.01f); Back(1.1f, 1.95f, false); if (b.Lod > 0) return;
                    for (int i = 0; i <= 6; i++) { float at = z - 1.05f + i * 0.35f; b.Box(x - 0.757f, x - 0.74f, f + 0.08f, f + 1.80f, MathF.Max(at - 0.012f, z - 1.05f), MathF.Min(at + 0.012f, z + 1.05f), Mat.SteelDark); }
                    foreach (float h in new[] { 0.08f, 0.50f, 0.92f, 1.34f, 1.78f }) b.Box(x - 0.757f, x - 0.74f, f + h - 0.012f, f + h + 0.012f, z - 1.05f, z + 1.05f, Mat.SteelDark);
                    for (int i = 0; i < 6; i++) for (int r = 0; r < 4; r++) b.Box(x - 0.765f, x - 0.75f, f + 0.26f + r * 0.42f, f + 0.36f + r * 0.42f, z - 0.80f + i * 0.35f, z - 0.76f + i * 0.35f, Dice(seed, i, r + slot) % 3 == 0 ? Mat.ClothB : Mat.Tactile);
                    return;
                case 4: foreach (int g in new[] { -1, 1 }) PosterCase(b, x - 0.40f, f, z + g * 0.50f, g < 0 ? Poster2 : Poster1); return;
            }
        }
    }
}
