using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;
using Hole = StationStudio.ClassicKit.Hole;
using Moulding = StationStudio.ClassicKit.Moulding;
using Sides = StationStudio.ClassicKit.Sides;

namespace StationStudio
{
    /// <summary>The same hall over the tracks (GrandHall): two fronts back to back, and a storey of stone below.</summary>
    static partial class ClassicHall
    {
        /// <summary>The outside above the deck. k: the frames of its two fronts, each as that of Shell.</summary>
        /// doors: over a cutting one comes in between the columns of this front.
        public static void ShellOver(ClassicKit[] k, ClassicForm c, float deep, bool plain, bool[] doors)
        {
            MeshBuilder b = k[0].B; float S = (c.Bays - 7) * 3.1f, e = 20.9f + S, X1 = c.Ends, back = 2f * deep, rx = 20.2f + S;
            for (int i = 0; i < 2; i++)
            {
                k[i].Plan(); if (i == 1 && plain) { PlainFront(k[i], c, e, doors[1]); continue; }
                b.Box(-e, e, F - GrandHall.Under - 0.02f, F, -Porch, 4.1f, Mat.StairTread, 0f, MeshBuilder.Skip.NegY | (doors[i] ? 0 : MeshBuilder.Skip.NegZ)); if (!doors[i]) k[i].Sweep(-e, e, -Porch, 4f, A.Stone, Sides.Front, new Moulding(0f, F - 0.62f).Ovolo(0.10f, F - 0.46f).Up(F - 0.40f).Out(0.18f).Up(F - 0.16f).Cyma(0.26f, F - 0.04f).To(0f, F + 0.002f));
                Colonnade(k[i], c, e, doors[i]); k[i].Plan(); if (!doors[i]) k[i].Railing(V(-e, F, -1.5f), V(e, F, -1.5f));
            }
            foreach (int g in new[] { -1, 1 }) End(k[0], c, g, e, X1, plain ? back - 2.2f : back + 1.6f, F - 0.6f, true);
            // the roof as over the other hall, only deeper
            ClassicKit o = k[0]; o.Plan(); float r0 = 4.3f, r1 = plain ? back - 2.6f : back - 4.3f, d0 = 7.2f, d1 = back - 7.2f; b.Quad(V(-e, 18.4f, r0), V(e, 18.4f, r0), V(e, 18.4f, r1), V(-e, 18.4f, r1), V(0, 1, 0), Mat.Concrete);
            foreach (var (to, off) in new[] { (0, d0), (1, d1), (2, rx), (3, -rx) }) { o.On(to, off); float p = to > 1 ? to == 2 ? d0 : -d1 : -rx, q = to > 1 ? to == 2 ? d1 : -d0 : rx; o.Wall(p, q, 18.4f, 19.5f, null, 0f, A.Block, A.Block); }
            o.Plan(); o.Sweep(-rx, rx, d0, d1, A.Stone, Sides.All, ClassicKit.Coping.At(19.5f, 1f)); b.Quad(V(-rx - 0.05f, 19.75f, d0 - 0.1f), V(rx + 0.05f, 19.75f, d0 - 0.1f), V(rx + 0.05f, 19.75f, d1 + 0.1f), V(-rx - 0.05f, 19.75f, d1 + 0.1f), V(0, 1, 0), Mat.Concrete);
            int lights = Math.Max(1, (int)MathF.Round((d1 - d0 - 2.6f) / 5.4f)); for (int i = 0; i < lights; i++) o.Skylight(true, d0 + (d1 - d0) * (i + 0.5f) / lights, -17.5f - S, 17.5f + S, 19.76f, 1.5f, 1.2f, true);
        }

        /// <summary>The back when it is no second front: the same windows between flat pilasters, without a porch.</summary>
        static void PlainFront(ClassicKit k, ClassicForm c, float e, bool doors)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; float[] bays = BaysOf(c); const float at = 2.6f;
            k.On(0, at); k.Wall(-e - 0.1f, e + 0.1f, F - 0.6f, 13.4f, bays.Select(x => new Hole(x - 2.15f, x + 2.15f, doors && Middle(x) ? F : 2.6f, 12.3f)), 2.4f, A.Block, A.Stone); foreach (float x in bays) { k.On(0, at); if (doors && Middle(x)) { k.Surround(x - 2.15f, x + 2.15f, F, 12.3f, false, 0.26f); k.On(0, at + 0.55f); k.Window(x - 2.15f, x + 2.15f, 4.4f, 12.3f, 3, near ? 2 : 1, 9, true, true, 2); if (far) b.Quad(V(x - 2.15f, F, 0), V(x + 2.15f, F, 0), V(x + 2.15f, 4.4f, 0), V(x - 2.15f, 4.4f, 0), V(0, 0, -1), Mat.PaneLit); else { k.Plan(); Doors(k, x, at + 0.55f); b.Quad(V(x - 2.15f, F + 0.004f, at), V(x + 2.15f, F + 0.004f, at), V(x + 2.15f, F + 0.004f, Z0), V(x - 2.15f, F + 0.004f, Z0), V(0, 1, 0), A.Marble); } continue; } k.Surround(x - 2.15f, x + 2.15f, 2.6f, 12.3f, true, 0.26f); k.On(0, at + 0.55f); k.Window(x - 2.15f, x + 2.15f, 2.6f, 12.3f, 3, near ? 2 : 1, 9, true, true, 2); }
            k.On(0, at); if (!far) foreach (float x in Piers(c)) { b.Box(x - 0.5f, x + 0.5f, F, 13.3f, -0.14f, 0f, A.Stone, near ? 0.02f : 0f, MeshBuilder.Skip.PosZ); if (near) for (int i = 0; i < 3; i++) b.Box(x - 0.36f + i * 0.27f, x - 0.18f + i * 0.27f, 2.6f, 12.9f, -0.2f, -0.14f, A.Stone, 0.03f, MeshBuilder.Skip.PosZ); }
            k.Plan(); foreach (var (l, r) in doors ? new[] { (-e, -8.65f), (8.65f, e) } : new[] { (-e, e) }) k.Sweep(l, r, at, at + 1f, A.Stone, Sides.Front, new Moulding(0.24f, F - 0.6f).Up(F + 0.3f).Cavetto(0.02f, F + 0.65f).Out(0f)); b.Box(-e, e, 13.3f, 19.06f, at + 0.05f, 4.3f, A.Stone, 0f, MeshBuilder.Skip.NegY); k.Sweep(-e, e, at, 5f, A.Stone, Sides.Front, new Moulding(0f, 13.3f).Out(0.06f).Up(13.6f).Out(0.09f).Up(13.95f).Ovolo(0.18f, 14.08f).Out(0.03f).Up(15.0f)); k.Sweep(-e, e, at, 5f, A.Stone, Sides.Front, ClassicKit.Cornice(15.0f, 1.2f));
            k.On(0, at + 0.02f); k.Wall(-e, e, 15.95f, 18.85f, null, 0f, A.Block, A.Block); k.Plan(); k.Sweep(-e, e, at + 0.02f, 5f, A.Stone, Sides.Front | Sides.Back, ClassicKit.Coping.At(18.8f, 1f));
        }

        // ---------------------------------------------------------------- the storey below

        /// <summary>A piece of wall in the plane z = 0 of its frame with a round-headed opening, "half" wide on either side of c, which goes "thick" into it. plain: only the face, for the side one sees from within.</summary>
        public static void ArchWall(ClassicKit k, float x0, float x1, float y0, float y1, float c, float half, float spring, float rise, float thick, Mat face, bool plain)
        {
            MeshBuilder b = k.B; int n = k.Near ? 20 : k.Far ? 6 : 10; Vector2 P(int i, float o = 0f) { float a = MathF.PI * i / n; return new Vector2(c - (half + o) * MathF.Cos(a), spring + (rise + o) * MathF.Sin(a)); } Vector3 o3 = V(0, 0, -1);
            foreach (int g in new[] { -1, 1 }) { float a = g < 0 ? x0 : c + half, d = g < 0 ? c - half : x1; if (d - a > 0.005f) b.Quad(V(a, y0, 0), V(d, y0, 0), V(d, y1, 0), V(a, y1, 0), o3, face); }
            for (int i = 0; i < n; i++) { Vector2 p = P(i), q = P(i + 1); b.Quad(V(p.X, p.Y, 0), V(q.X, q.Y, 0), V(q.X, y1, 0), V(p.X, y1, 0), o3, face); if (plain) continue; Vector2 m = new Vector2(c - (p.X + q.X) / 2f, spring - (p.Y + q.Y) / 2f); b.Quad(V(p.X, p.Y, 0), V(q.X, q.Y, 0), V(q.X, q.Y, thick), V(p.X, p.Y, thick), Vector3.Normalize(V(m.X, m.Y - 0.01f, 0)), A.Stone); }
            if (plain) return; foreach (int g in new[] { -1, 1 }) b.Quad(V(c + g * half, y0, 0), V(c + g * half, y0, thick), V(c + g * half, spring, thick), V(c + g * half, spring, 0), V(-g, 0, 0), A.Stone); if (k.Far) return;
            // a ring of stones round it, and the one in the middle
            float w = MathF.Min(0.5f, y1 - spring - rise - 0.03f), pr = -0.06f; if (w < 0.15f) return; for (int i = 0; i < n; i++) { Vector2 p = P(i), q = P(i + 1), po = P(i, w), qo = P(i + 1, w); b.Quad(V(p.X, p.Y, pr), V(q.X, q.Y, pr), V(qo.X, qo.Y, pr), V(po.X, po.Y, pr), o3, A.Stone); b.Quad(V(po.X, po.Y, pr), V(qo.X, qo.Y, pr), V(qo.X, qo.Y, 0), V(po.X, po.Y, 0), Vector3.Normalize(V(po.X - c, po.Y - spring + 0.01f, 0)), A.Stone); b.Quad(V(p.X, p.Y, pr), V(q.X, q.Y, pr), V(q.X, q.Y, 0), V(p.X, p.Y, 0), Vector3.Normalize(V(c - p.X, spring - p.Y - 0.01f, 0)), A.Stone); }
            b.Box(c - 0.24f, c + 0.24f, spring + rise - 0.05f, spring + rise + w + 0.02f, -0.17f, 0f, A.Stone, k.Near ? 0.03f : 0f, MeshBuilder.Skip.PosZ);
            foreach (int g in new[] { -1, 1 }) { float a = g < 0 ? MathF.Max(x0, c - half - 0.7f) : c + half, d = g < 0 ? c - half : MathF.Min(x1, c + half + 0.7f); if (d - a > 0.05f) k.Sweep(a, d, 0f, 0.1f, A.Stone, Sides.Front, new Moulding(0.02f, spring - 0.18f).Ovolo(0.08f, spring - 0.10f).Out(0.11f).Up(spring).To(0f, spring + 0.03f)); }
        }

        /// <summary>Glass in the round head of an opening, with bars like a fan.</summary>
        static void Fan(ClassicKit k, float c, float half, float spring, float rise, float z)
        {
            MeshBuilder b = k.B; if (k.Far) return; int n = k.Near ? 20 : 10; for (int i = 0; i < n; i++) { float a = MathF.PI * i / n, d = MathF.PI * (i + 1) / n; Vector3 p = V(c - half * MathF.Cos(a), spring + rise * MathF.Sin(a), z), q = V(c - half * MathF.Cos(d), spring + rise * MathF.Sin(d), z); b.Quad(V(p.X, spring, z), V(q.X, spring, z), q, p, V(0, 0, -1), Mat.Glass); if (k.Near) b.Beam(p, q, 0.07f, 0.12f, A.Bronze, up: V(0, 0, 1), caps: false, chamfer: 0f); if (i % (k.Near ? 4 : 5) == 0 && i > 0) b.Beam(V(c, spring, z), p, 0.05f, 0.08f, A.Bronze, up: V(0, 0, 1), chamfer: 0f); }
        }

        /// <summary>Doors of bronze and glass across an opening; the two in the middle stand open.</summary>
        static void Leaves(ClassicKit k, float x0, float x1, float y, float top, float z)
        {
            MeshBuilder b = k.B; const float high = 2.75f; if (k.Far) { b.Quad(V(x0, y, z), V(x1, y, z), V(x1, top, z), V(x0, top, z), V(0, 0, -1), Mat.PaneLit); return; } int n = 4; float d = (x1 - x0) / n;
            for (int i = 0; i <= n; i++) b.Box(x0 + i * d - 0.05f, x0 + i * d + 0.05f, i == n / 2 ? y + high : y, top, z - 0.08f, z + 0.08f, A.Bronze); b.Box(x0, x1, y + high, y + high + 0.16f, z - 0.12f, z + 0.1f, A.Bronze); b.Box(x0, x1, top - 0.12f, top, z - 0.12f, z + 0.1f, A.Bronze); b.Quad(V(x0, y + high + 0.16f, z), V(x1, y + high + 0.16f, z), V(x1, top - 0.12f, z), V(x0, top - 0.12f, z), V(0, 0, -1), Mat.Glass);
            for (int i = 0; i < n; i++)
            {
                bool open = i == 1 || i == 2; float hinge = i < 2 ? x0 + i * d + 0.05f : x0 + (i + 1) * d - 0.05f, to = i < 2 ? 1f : -1f, l = d - 0.1f; if (open) { b.Box(hinge, hinge + to * 0.05f, y + 0.02f, y + high - 0.02f, z + 0.05f, z + 0.05f + l, A.Bronze); continue; }
                float p = MathF.Min(hinge, hinge + to * l), q = p + l; b.Quad(V(p, y, z), V(q, y, z), V(q, y + high, z), V(p, y + high, z), V(0, 0, -1), Mat.Glass); b.Box(p, q, y, y + 0.32f, z - 0.03f, z + 0.03f, A.Bronze); b.Box(p, q, y + 1.0f, y + 1.08f, z - 0.05f, z + 0.05f, A.Gold);
            }
        }

        /// <summary>The wall at the street between -half and half: arches in the bays, or doors under a canopy between windows. door: people come in here.</summary>
        public static void StreetWall(ClassicKit k, int to, float off, GrandHall g, float half, float ground, bool door, bool inside)
        {
            MeshBuilder b = k.B; bool near = k.Near, far = k.Far; const float thick = 0.95f; float fl = ground + GrandHall.Step, top = F - 0.55f, sign = to == 2 ? -1f : 1f; int back = to == 2 ? 3 : 2; float high = fl + 4.3f;
            if (inside) k.On(back, off + sign * thick); else k.On(to, off); Mat face = inside ? A.Travertine : A.Block;
            if (g.Along)
            {
                var c = new ClassicForm { Bays = g.Bays }; float[] bays = BaysOf(c); float edge = bays[bays.Length - 1] + 3.1f; const float w = 2.0f, rise = 1.75f; float spring = MathF.Min(high, top - rise - 0.5f);
                foreach (float x in bays)
                {
                    bool way = door && MathF.Abs(x) < 7f; ArchWall(k, x - 3.1f, x + 3.1f, ground - 0.6f, top, x, w, spring, rise, thick, face, inside); if (inside) continue; if (!way) b.Box(x - w, x + w, ground - 0.6f, fl + 0.5f, 0.35f, thick, A.Stone, 0f, MeshBuilder.Skip.NegY);
                    if (way) Leaves(k, x - w, x + w, fl, spring, 0.75f); else k.On(to, off - sign * -0.75f); if (!way) { k.Window(x - w, x + w, fl + 0.5f, spring, 3, near ? 2 : 1, 4, true, true); k.On(to, off); } if (far) { b.Quad(V(x - w, spring, 0.75f), V(x + w, spring, 0.75f), V(x + w * 0.6f, spring + rise * 0.8f, 0.75f), V(x - w * 0.6f, spring + rise * 0.8f, 0.75f), V(0, 0, -1), Mat.PaneLit); continue; }
                    b.Box(x - w, x + w, spring - 0.08f, spring + 0.10f, 0.63f, 0.87f, A.Bronze); Fan(k, x, w, spring, rise, 0.75f);
                }
                foreach (int s in new[] { -1, 1 })
                {
                    float l = MathF.Min(s * edge, s * half), r = MathF.Max(s * edge, s * half), cx = (l + r) / 2f; k.Wall(l, r, ground - 0.6f, top, inside ? null : new[] { new Hole(cx - 1.2f, cx + 1.2f, fl + 1.3f, fl + 4.9f) }, 0.4f, face, A.Stone); if (inside) continue; k.On(to, off + sign * 0.38f); k.Window(cx - 1.2f, cx + 1.2f, fl + 1.3f, fl + 4.9f, 3, near ? 2 : 1, 6, false, s > 0, 2); k.On(to, off); k.Surround(cx - 1.2f, cx + 1.2f, fl + 1.3f, fl + 4.9f, true, 0.24f);
                    k.Sweep(l, r, 0f, 1f, A.Stone, Sides.Front, new Moulding(0.26f, ground - 0.6f).Up(ground + 0.9f).Cavetto(0.02f, ground + 1.2f).Out(0f));
                }
                if (!inside && !far) foreach (float x in Piers(c).Where(x => MathF.Abs(x) < 17f)) Sconce(k, x, fl + 2.6f);
                return;
            }
            var doors = (door ? new[] { -4.9f, 0f, 4.9f } : Array.Empty<float>()); var windows = (door ? new[] { -15.6f, -10.6f, 10.6f, 15.6f } : new[] { -15.6f, -10.6f, -5.3f, 0f, 5.3f, 10.6f, 15.6f }); const float dw = 1.75f, ww = 1.2f, dh = 5.0f;
            k.Wall(-half, half, ground - 0.6f, top, doors.Select(x => new Hole(x - dw, x + dw, fl, fl + dh)).Concat(windows.Select(x => new Hole(x - ww, x + ww, fl + 1.3f, fl + dh))), inside ? 0f : thick, face, A.Stone); if (inside) return;
            foreach (float x in doors) { k.On(to, off); Leaves(k, x - dw, x + dw, fl, fl + dh, 0.75f); k.Surround(x - dw, x + dw, fl, fl + dh, false, 0.26f); } foreach (float x in windows) { k.On(to, off + sign * 0.42f); k.Window(x - ww, x + ww, fl + 1.3f, fl + dh, 3, near ? 2 : 1, 6, true, true, 2); k.On(to, off); k.Surround(x - ww, x + ww, fl + 1.3f, fl + dh, true, 0.24f); }
            k.On(to, off); foreach (int s in new[] { -1, 1 }) { float a = door ? 7.6f : 0f; k.Sweep(MathF.Min(s * a, s * half), MathF.Max(s * a, s * half), 0f, 1f, A.Stone, Sides.Front | (door ? s > 0 ? Sides.Left : Sides.Right : 0), new Moulding(0.26f, ground - 0.6f).Up(ground + 0.9f).Cavetto(0.02f, ground + 1.2f).Out(0f)); } if (!door || far) return;
            // over the doors a canopy of bronze and glass, on rods
            float y = fl + dh + 0.85f; if (y + 1.4f > top) return; b.Box(-8.2f, 8.2f, y, y + 0.32f, -2.6f, -0.02f, A.Bronze, near ? 0.04f : 0f); if (near) for (float x = -8.1f; x < 8.1f; x += 0.32f) b.Box(x, x + 0.14f, y + 0.05f, y + 0.27f, -2.66f, -2.6f, A.Gold, 0f, MeshBuilder.Skip.PosZ); b.Quad(V(-7.9f, y - 0.004f, -2.4f), V(7.9f, y - 0.004f, -2.4f), V(7.9f, y - 0.004f, -0.2f), V(-7.9f, y - 0.004f, -0.2f), V(0, -1, 0), Mat.LedSoft);
            foreach (float x in new[] { -7.35f, -2.45f, 2.45f, 7.35f }) { b.Beam(V(x, y + 0.3f, -2.4f), V(x, y + 1.35f, -0.03f), 0.05f, 0.05f, A.Bronze, chamfer: 0f); Sconce(k, x, fl + 2.2f); } foreach (float x in doors) b.Lamp(V(x, y - 0.2f, -1.4f), 1.3f);
        }

        // ---------------------------------------------------------------- the hall

        /// <summary>The walls, ceiling and lanterns of the hall. Its floor has openings and is laid by ModernStation.</summary>
        public static void RoomOver(ClassicKit[] k, ClassicForm c, float deep, bool[] doors, GrandHall g, int front)
        {
            ClassicKit o = k[0]; if (o.Far) return; MeshBuilder b = o.B; bool near = o.Near; float S = (c.Bays - 7) * 3.1f, X = 25f + S, half = deep - Z0; float[] bays = BaysOf(c), piers = Piers(c);
            for (int i = 0; i < 2; i++)
            {
                bool plain = i == 1 && c.Plain, way = plain && doors[1]; k[i].On(1, Z0); k[i].Wall(-X, X, F, 16f, bays.Select(x => new Hole(x - 2.15f, x + 2.15f, plain && !(way && Middle(x)) ? 2.6f : F, 12.3f)), 0f, A.Travertine, A.Travertine); foreach (float x in piers.Append(-21.7f - S).Append(21.7f + S)) Pilaster(k[i], x);
                float at = -X; foreach (float x in bays.Where(q => !plain || way && Middle(q)).Select(q => q - 2.15f).Append(X)) { if (x - at > 0.1f) Dado(k[i], at, x, near); at = x + 4.3f; } Crown(k[i], X, near);
            }
            if (g.Rows.Length > 0) { Naves(o, g, front, X); return; }
            foreach (int e in new[] { -1, 1 }) Short(o, e, X, deep, half, near);
            Ceil(o, X, Z0, 2f * deep - Z0); int rows = Math.Max(2, (int)MathF.Round(2f * half / 11f)); foreach (float x in bays.Where((_, i) => i % 2 == 0)) for (int j = 0; j < rows; j++) Lantern(o, x, Z0 + 2f * half * (j + 0.5f) / rows);
        }

        /// <summary>The foot of a wall of the hall: dark marble.</summary>
        static void Dado(ClassicKit k, float a, float d, bool near) { k.Solid(a, d, F, 0.75f, -0.14f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); k.Solid(a, d, 0.75f, 1.35f, -0.10f, 0f, A.DarkMarble, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); k.B.Box(a, d, 1.35f, 1.45f, -0.15f, 0f, A.Travertine, near ? 0.02f : 0f, MeshBuilder.Skip.PosZ); }

        /// <summary>A ring of dark marble in the floor.</summary>
        static void Ring(ClassicKit k, float x0, float x1, float z0, float z1, float w, float y) { k.Flat(x0, x1, z0, z0 + w, y, A.DarkMarble); k.Flat(x0, x1, z1 - w, z1, y, A.DarkMarble); k.Flat(x0, x0 + w, z0 + w, z1 - w, y, A.DarkMarble); k.Flat(x1 - w, x1, z0 + w, z1 - w, y, A.DarkMarble); }

        /// <summary>What stands on the floor of a hall over tracks, wherever nothing else is. k: the plan of the building, x across the tracks. taken: stairs, lifts and ways.</summary>
        public static void FurnishOver(ClassicKit k, float hx, float hz, List<(float X0, float X1, float Z0, float Z1)> taken, GrandHall hall)
        {
            if (k.Far) return; MeshBuilder b = k.B; bool near = k.Near; k.Plan(); foreach (float x in hall.Rows) foreach (float z in hall.Posts) taken.Add((x - 1.15f, x + 1.15f, z - 1f, z + 1f)); bool naves = hall.Rows.Length > 0; float v = near ? 0.03f : 0f; const float up = F + 0.006f; bool Free(float x0, float x1, float z0, float z1) => x0 > -hx + 1.2f && x1 < hx - 1.2f && z0 > -hz + 1.2f && z1 < hz - 1.2f && !taken.Any(t => x0 < t.X1 && x1 > t.X0 && z0 < t.Z1 && z1 > t.Z0);
            Ring(k, -hx + 0.55f, hx - 0.55f, -hz + 0.55f, hz - 0.55f, 0.45f, up);
            int nx = Math.Max(1, (int)MathF.Floor((2f * hx - 3f) / 6.2f)), nz = Math.Max(1, (int)MathF.Floor((2f * hz - 3f) / 6.2f)); var none = new List<(float X0, float X1, float Z0, float Z1)>();
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) { float x = (i - (nx - 1) / 2f) * 6.2f, z = (j - (nz - 1) / 2f) * 6.2f; if (taken.Any(t => t.Z1 - t.Z0 > 2.1f && x - 2.6f < t.X1 && x + 2.6f > t.X0 && z - 2.6f < t.Z1 && z + 2.6f > t.Z0)) continue; Ring(k, x - 2.55f, x + 2.55f, z - 2.55f, z + 2.55f, 0.2f, up); if (near) Ring(k, x - 0.7f, x + 0.7f, z - 0.7f, z + 0.7f, 0.25f, up); }
            // the free place of this size nearest to one that would be good; it is taken then
            bool Room(float w, float d, float x, float z, out float px, out float pz) { px = pz = 0f; float best = float.MaxValue; for (float i = -hx; i <= hx; i += 0.5f) for (float j = -hz; j <= hz; j += 0.5f) { float far = (i - x) * (i - x) + (j - z) * (j - z); if (far < best && Free(i - w / 2f, i + w / 2f, j - d / 2f, j + d / 2f)) { best = far; px = i; pz = j; } } if (best == float.MaxValue) return false; taken.Add((px - w / 2f - 1f, px + w / 2f + 1f, pz - d / 2f - 1f, pz + d / 2f + 1f)); return true; }
            if (Room(4.4f, 4.4f, 0f, 0f, out float x1, out float z1)) Desk(k, x1, z1);
            if (Room(5.6f, 5.4f, hx * 0.45f, hz * 0.4f, out x1, out z1)) Cafe(k, x1, z1); int seats = naves ? 6 : hx * hz > 700f ? 3 : 2; for (int i = 0; i < seats; i++) if (Room(4.2f, 1.6f, i > 2 ? (i % 2 == 0 ? -hx : hx) * 0.72f : i % 2 == 0 ? -hx * 0.45f : hx * 0.2f, i > 2 ? (i < 5 ? -hz : hz) * 0.35f : i < 2 ? hz * 0.5f : -hz * 0.6f, out x1, out z1)) Benches(k, x1, z1);
            foreach (float z in hall.Sets.Select(o => o.Passage)) for (int i = 0; i < 2; i++) { float x = naves ? hall.Boards(i == 0 ? -1 : 1) : (i == 0 ? -1f : 1f) * MathF.Min(hx * 0.45f, 12f); k.Plan(); b.Box(x - 2.0f, x + 2.0f, 6.9f, 9.0f, z - 0.125f, z + 0.125f, A.Bronze, v); k.Cell(V(x, 7.0f, z - 0.13f), 3.8f, 1.9f, V(0, 0, -1), A.Led); foreach (int g in new[] { -1, 1 }) b.Cylinder(V(x + g * 1.6f, 9.0f, z), V(x + g * 1.6f, Ceiling + 0.2f, z), 0.02f, A.Bronze, -1, 5, false); k.Cell(V(x, 7.0f, z + 0.13f), 3.8f, 1.9f, V(0, 0, 1), A.Board); }
        }
    }

    public static partial class ModernStation
    {
        const float KitFloor = ClassicKit.Floor;

        /// <summary>All of a classic building over the tracks, see GrandHall.</summary>
        static void GrandStation(MeshBuilder b, StationSpec s)
        {
            GrandHall g = s.Grand; Alignment line = b.A; Layout plan = s.Plan; bool near = b.Lod == 0, far = b.Lod == 2; const float F = KitFloor; Matrix4x4 lift = Matrix4x4.CreateTranslation(0f, g.Floor - F, 0f), place = lift * GrandHall.Frame(line); Matrix4x4.Invert(place, out Matrix4x4 plane);
            float Y(float y) => y - g.Floor + F; float Deck = F - GrandHall.Under, planeX = g.Along ? g.Deep + 1.9f : g.Ends, planeZ = g.Along ? g.Ends : g.Deep + 1.6f, base0 = line.Rise(0f); Vector3 Bent(float x, float z) => Vector3.Transform(line.Map(P(x, 0f, GrandHall.Along2(line, x, z))), plane); float Px(int side) => g.Along && g.Form.Plain && side != s.Front ? g.Face(side) : planeX; float Tall(float x, float z) => g.Top + line.Rise(GrandHall.Along2(line, x, z)) - base0;
            // the escalators know which way people go from the track's own frame
            var moving = new Moving[g.Sets.Length]; b.X = Matrix4x4.Identity; for (int i = 0; i < moving.Length; i++) { Moving m = Mover(b, s, -g.Sets[i].Way, i % 2 == 0, g.Floor - g.Top, g.Sets[i].Head + g.Sets[i].Way * (14.7f + g.Longer)); m.Side *= g.Sets[i].Way; moving[i] = m; }
            b.Free(place); var k = new ClassicKit(b, place); var form = new ClassicForm { Bays = g.Bays, Wings = false, Along = g.Along, Plain = g.Along && g.Form.Plain }; float d = g.Deep;
            Matrix4x4 One(int side) => !g.Along ? new Matrix4x4(-side, 0, 0, 0, 0, 1, 0, 0, 0, 0, -side, 0, 0, 0, side * d, 1) : new Matrix4x4(0, 0, side, 0, 0, 1, 0, 0, -side, 0, 0, 0, side * d, 0, 0, 1);
            var fronts = new[] { new ClassicKit(b, One(g.Along ? s.Front : -1) * place), new ClassicKit(b, One(g.Along ? -s.Front : 1) * place) };
            bool Way(int side) => side == s.Front || s.Back; var doors = new[] { g.Dug, g.Dug && s.Back }; ClassicHall.ShellOver(fronts, form, d, form.Plain, doors); ClassicHall.RoomOver(fronts, form, d, doors, g, g.Along ? s.Front : -1);
            foreach (ClassicKit o in fronts) { if (o == fronts[1] && form.Plain) continue; o.Plan(); b.Box(-4.3f, 4.3f, 14.10f, 15.02f, -1.06f, -0.93f, A.Bronze, near ? 0.02f : 0f); b.NameFace(P(0f, 14.56f, -1.068f), -Vector3.UnitZ, 6.8f, 0.85f, false); }

            // ---- floor and ceiling below it, with an opening over every stair
            var taken = new List<(float X0, float X1, float Z0, float Z1)>();
            void Sheet(float x0, float x1, float hz, float y, int up, Mat m)
            {
                var xs = new List<(float X, bool Bends)> { (x0, false), (x1, false) }; var zs = new List<float> { -hz, hz }; foreach (Layout.Platform p in plan.Platforms) { xs.Add((p.StairX - GrandHall.Half, true)); xs.Add((p.StairX + GrandHall.Half, true)); } foreach (int side in new[] { -1, 1 }) if (Way(side) && !g.Dug) { xs.Add((side * g.Stair0, false)); xs.Add((side * g.Stair1, false)); } foreach (GrandHall.Set o in g.Sets) { zs.Add(o.Head); zs.Add(o.Hole); } xs.Sort((p, q) => p.X.CompareTo(q.X)); zs.Sort();
                bool Open(float x, float z) => g.Sets.Any(o => z > MathF.Min(o.Head, o.Hole) && z < MathF.Max(o.Head, o.Hole)) && (plan.Platforms.Any(p => MathF.Abs(x - p.StairX) < GrandHall.Half) || !g.Dug && MathF.Abs(x) > g.Stair0 && MathF.Abs(x) < g.Stair1 && Way(x > 0f ? 1 : -1));
                Vector3 At(int i, int j) { var (x, bends) = xs[i]; float z = zs[j]; return P(bends ? Bent(x, z).X : x, y, z); }
                k.Plan(); for (int i = 0; i + 1 < xs.Count; i++) for (int j = 0; j + 1 < zs.Count; j++) if (!Open((xs[i].X + xs[i + 1].X) / 2f, (zs[j] + zs[j + 1]) / 2f)) b.Quad(At(i, j), At(i + 1, j), At(i + 1, j + 1), At(i, j + 1), P(0, up, 0), m);
            }
            Sheet(-g.RoomX - 0.9f, g.RoomX + 0.9f, g.RoomZ + 0.9f, F, 1, A.Marble); Sheet(0.05f - Px(-1), Px(1) - 0.05f, planeZ - 0.05f, Deck, -1, A.Cream);

            // ---- under the deck: beams over the tracks, piers that go with the platforms, light
            var rows = new List<float>(); foreach (GrandHall.Set o in g.Sets) { rows.Add(o.Head - o.Way * 3.6f); rows.Add(o.Lift + o.Way * 3.6f); } for (float z = -planeZ + 4.5f; z < planeZ - 4f; z += 4.4f) if (!g.Sets.Any(o => z > MathF.Min(o.Head, o.Lift) - 4.5f && z < MathF.Max(o.Head, o.Lift) + 4.5f) || g.Sets.Length > 1 && MathF.Abs(z) < 3f) rows.Add(z); rows.RemoveAll(z => MathF.Abs(z) > planeZ - 1.5f); rows.Sort();
            float Wall(int side) => side * (g.Dug ? Cut.Wall(plan, side) + 0.03f : g.Outer + GrandHall.Walk); k.Plan(); foreach (float z in rows)
            {
                b.Box(g.Dug ? Bent(Wall(-1), z).X : -Px(-1) + 0.5f, g.Dug ? Bent(Wall(1), z).X : Px(1) - 0.5f, F - GrandHall.Beams, Deck, z - 0.25f, z + 0.25f, A.Stone, near ? 0.02f : 0f, MeshBuilder.Skip.PosY);
                foreach (Layout.Platform p in plan.Platforms) { if (!p.Island) continue; Vector3 c = Bent(p.Middle, z); float foot = Y(Tall(p.Middle, z)); b.Box(c.X - 0.42f, c.X + 0.42f, foot, F - GrandHall.Beams, z - 0.42f, z + 0.42f, A.Stone, near ? 0.05f : 0f, MeshBuilder.Skip.NegY); if (far) continue; b.Box(c.X - 0.55f, c.X + 0.55f, foot, foot + 0.55f, z - 0.55f, z + 0.55f, Mat.Concrete, near ? 0.03f : 0f, MeshBuilder.Skip.NegY); b.Box(c.X - 0.58f, c.X + 0.58f, F - GrandHall.Beams - 0.35f, F - GrandHall.Beams, z - 0.58f, z + 0.58f, A.Stone, near ? 0.03f : 0f, MeshBuilder.Skip.PosY); }
            }
            if (!far) foreach (Layout.Platform p in plan.Platforms) { int n = Math.Max(2, (int)MathF.Round(2f * planeZ / 6.6f)); for (int i = 0; i < n; i++) { float z = (i - (n - 1) / 2f) * 2f * planeZ / n; if (rows.Any(q => MathF.Abs(q - z) < 0.6f)) z += 0.7f; foreach (float o in p.Island ? new[] { -1f, 1f } : new[] { 0f }) { float x = p.Island ? p.Middle + o * MathF.Min(2.35f, p.Width / 2f - 0.8f) : p.Left >= 0 ? p.X0 + 1.7f : p.X1 - 1.7f; Vector3 c = Bent(x, z); b.Cylinder(P(c.X, Deck + 0.02f, c.Z), P(c.X, Deck - 0.10f, c.Z), 0.30f, Mat.LedWarm, -1, near ? 18 : 8); b.Cylinder(P(c.X, Deck + 0.02f, c.Z), P(c.X, Deck - 0.06f, c.Z), 0.36f, A.Bronze, -1, near ? 18 : 8); b.Lamp(P(c.X, Deck - 0.3f, c.Z), p.Island ? 1.8f : 2.2f); } } }

            // ---- the faces over the tracks: an arch between every two piers
            foreach (int f in new[] { -1, 1 })
            {
                float z = f * planeZ, spring = F - 3.2f, crown = F - 1.15f; k.On(f < 0 ? 0 : 1, z); var at = new List<(float X, bool Wall)> { (-f * Bent(Wall(-1), z).X, true), (-f * Bent(Wall(1), z).X, true) }; foreach (Layout.Platform p in plan.Platforms) if (p.Island) at.Add((-f * Bent(p.Middle, z).X, false)); at.Sort((p, q) => p.X.CompareTo(q.X));
                for (int i = 0; i + 1 < at.Count; i++) { float a = at[i].X, c = at[i + 1].X, l = a + (at[i].Wall ? 0f : 1.1f), r = c - (at[i + 1].Wall ? 0f : 1.1f), half = (r - l) / 2f; ClassicHall.ArchWall(k, a, c, spring - 0.001f, Deck, (l + r) / 2f, half, spring, crown - spring, 1.3f, A.Block, false); }
                foreach (Layout.Platform o in plan.Platforms) if (o.Island) { float x = -f * Bent(o.Middle, z).X, y = Y(Tall(o.Middle, z)); b.Box(x - 1.1f, x + 1.1f, y, spring, 0f, 1.3f, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); if (!far) b.Box(x - 1.22f, x + 1.22f, y, y + 0.7f, -0.12f, 1.42f, A.Stone, near ? 0.04f : 0f, MeshBuilder.Skip.NegY); }
                // beside them the ends of the rooms at the street
                foreach (int side in new[] { -1, 1 })
                {
                    float low = Y(g.Ground(side)), w = -f * Bent(Wall(side), z).X, x0 = MathF.Min(w, -f * side * Px(side)), x1 = MathF.Max(w, -f * side * Px(side)), cx = (x0 + x1) / 2f + (g.Along ? -f * side * 1.5f : 0f), top = F - 0.55f; k.On(f < 0 ? 0 : 1, z); if (g.Dug) { if (top > low - 0.4f) k.Wall(x0, x1, low - 0.6f, top, null, 0f, A.Block, A.Block); continue; } k.Wall(x0, x1, low - 0.6f, top, new[] { new ClassicKit.Hole(cx - 1.2f, cx + 1.2f, low + 1.5f, low + 5.1f) }, 0.4f, A.Block, A.Stone); k.On(f < 0 ? 0 : 1, z - f * 0.38f); k.Window(cx - 1.2f, cx + 1.2f, low + 1.5f, low + 5.1f, 3, near ? 2 : 1, 6, false, f * side > 0, 2); k.On(f < 0 ? 0 : 1, z); k.Surround(cx - 1.2f, cx + 1.2f, low + 1.5f, low + 5.1f, true, 0.24f);
                    k.Sweep(x0, x1, 0f, 1f, A.Stone, ClassicKit.Sides.Front | (-f * side > 0 ? ClassicKit.Sides.Right : ClassicKit.Sides.Left), new ClassicKit.Moulding(0.26f, low - 0.6f).Up(low + 0.9f).Cavetto(0.02f, low + 1.2f).Out(0f));
                }
                if (g.Along) { k.On(f < 0 ? 0 : 1, z); k.Sweep(f > 0 ? -Px(1) : -Px(-1), f > 0 ? Px(-1) : Px(1), 0f, 1f, A.Stone, ClassicKit.Sides.Front, new ClassicKit.Moulding(0f, F - 0.62f).Ovolo(0.10f, F - 0.46f).To(0.02f, F - 0.42f)); }
            }

            // ---- over a cutting the ground is right below: a plain foot, the steps, and what closes it towards the tracks
            if (g.Dug) foreach (int side in new[] { -1, 1 })
            {
                float low = Y(g.Ground(side)), top = F - 0.55f, face = side * Px(side); int to = side > 0 ? 2 : 3, at = side == s.Front ? 0 : 1; if (top > low - 0.4f) { k.On(to, face); k.Wall(-planeZ, planeZ, low - 0.6f, top, null, 0f, A.Block, A.Block); }
                k.Plan(); int n = far ? 6 : Math.Max(4, (int)MathF.Round(2f * planeZ / 4f)); if (Deck > low - 0.4f) for (int i = 0; i < n; i++) { float z0 = -planeZ + 2f * planeZ * i / n, z1 = -planeZ + 2f * planeZ * (i + 1) / n; Vector3 p = Bent(Wall(side), z0), q = Bent(Wall(side), z1); b.Quad(P(p.X, low - 0.6f, z0), P(q.X, low - 0.6f, z1), P(q.X, Deck, z1), P(p.X, Deck, z0), P(-side, 0, 0), A.Block); }
                if (!Way(side)) continue; bool flat = form.Plain && at == 1; ClassicHall.StepsDown(fronts[at], d - g.Face(side), flat ? 8.75f : 20.9f + (g.Bays - 7) * 3.1f, low, flat ? 2.6f : -1.6f);
                float a0 = MathF.Min(-1.5f, g.Sets.Min(o => o.Passage) - 1.3f), a1 = MathF.Max(1.5f, g.Sets.Max(o => o.Passage) + 1.3f), x0 = side * (g.Lobby - 1.3f), x1 = side * (g.RoomX + 0.9f); taken.Add((MathF.Min(x0, side * (g.Lobby + 1.3f)), MathF.Max(x0, side * (g.Lobby + 1.3f)), a0, a1)); taken.Add((MathF.Min(x0, x1), MathF.Max(x0, x1), -1.5f, 1.5f));
            }

            // ---- the rooms at the street
            if (!g.Dug) foreach (int side in new[] { -1, 1 })
            {
                bool door = Way(side); float low = Y(g.Ground(side)), fl = low + GrandHall.Step, face = side * Px(side), into = side * (MathF.Abs(face) - 0.95f); int to = side > 0 ? 2 : 3; ClassicHall.StreetWall(k, to, face, g, planeZ, low, door, false); k.Plan();
                if (door) { b.Box(MathF.Min(face - side * 0.92f, side * (g.FaceX + 0.32f)), MathF.Max(face - side * 0.92f, side * (g.FaceX + 0.32f)), low - 0.5f, fl - 0.003f, -8.7f, 8.7f, Mat.StairTread, 0f, MeshBuilder.Skip.NegY); }
                // the wall beside the platform goes with it, on both sides
                int n = Math.Max(4, (int)MathF.Round(2f * planeZ / 4f)); if (far) n = 6; for (int i = 0; i < n; i++)
                {
                    float z0 = -planeZ + 2f * planeZ * i / n, z1 = -planeZ + 2f * planeZ * (i + 1) / n; Vector3 p = Bent(Wall(side), z0), q = Bent(Wall(side), z1), p1 = P(p.X, 0, z0), q1 = P(q.X, 0, z1); b.Quad(p1 + P(0, low - 0.6f, 0), q1 + P(0, low - 0.6f, 0), q1 + P(0, Deck, 0), p1 + P(0, Deck, 0), P(-side, 0, 0), A.Block); if (far) continue;
                    Vector3 o = P(side * 0.35f, 0, 0); b.Quad(p1 + o + P(0, fl, 0), q1 + o + P(0, fl, 0), q1 + o + P(0, Deck, 0), p1 + o + P(0, Deck, 0), P(side, 0, 0), A.Travertine); k.Strip(p1 + o * 1.1f + P(0, fl, 0), q1 + o * 1.1f + P(0, fl, 0), q1 + o * 1.1f + P(0, fl + 1f, 0), p1 + o * 1.1f + P(0, fl + 1f, 0), P(side, 0, 0), A.DarkMarble, z0);
                    b.Quad(p1 + o + P(0, fl, 0), q1 + o + P(0, fl, 0), P(into, fl, z1), P(into, fl, z0), P(0, 1, 0), A.Marble);
                }
                if (far) continue; ClassicHall.StreetWall(k, to, face, g, planeZ, low, door, true); k.Plan();
                foreach (int f in new[] { -1, 1 }) { float z = f * (planeZ - 0.42f), x = Bent(Wall(side), f * planeZ).X; b.Quad(P(x, fl, z), P(into, fl, z), P(into, Deck, z), P(x, Deck, z), P(0, 0, -f), A.Travertine); }
                float m = (g.Stair1 * side + into) / 2f; int lamps = Math.Max(3, (int)MathF.Round(2f * planeZ / 7f)); for (int i = 0; i < lamps; i++) { float z = (i - (lamps - 1) / 2f) * 2f * planeZ / lamps; b.Box(m - 0.55f, m + 0.55f, Deck - 0.14f, Deck, z - 1.1f, z + 1.1f, A.Bronze, near ? 0.03f : 0f); b.Box(m - 0.47f, m + 0.47f, Deck - 0.17f, Deck - 0.13f, z - 1.02f, z + 1.02f, Mat.LedWarm); b.Lamp(P(m, Deck - 0.4f, z), 2.2f, true); }
            }

            // ---- stairs and lifts
            for (int i = 0; i < g.Sets.Length; i++)
            {
                GrandHall.Set o = g.Sets[i]; taken.Add((g.Dug ? -g.Lobby - 1.3f : -g.Stair1, g.Dug ? g.Lobby + 1.3f : g.Stair1, o.Passage - 1.3f, o.Passage + 1.3f)); float z0 = MathF.Min(o.Passage, o.Hole + o.Way * 0.4f), z1 = MathF.Max(o.Passage, o.Hole + o.Way * 0.4f);
                foreach (Layout.Platform p in plan.Platforms)
                {
                    GrandHall.Flight f = g.Down(line, p, o); OpenStair(b, f, GrandHall.Half, moving[i], true); taken.Add((p.StairX - 2.1f, p.StairX + 2.1f, z0, z1)); taken.Add((p.StairX - 1.5f, p.StairX + 1.5f, o.Lift - 2.6f, o.Lift + 2.6f));
                    int one = plan.Number(p); b.X = Matrix4x4.CreateTranslation(0f, g.Floor - F, 0f) * f.At; TrackSign(b, P(0f, F + 2.62f, -0.2f), p.Island ? 2.75f : 2.2f, one, p.Island ? plan.Number(p.Left) : 0, 0.1f, WayDown); HangingSign(b, P(0f, Y(f.Down) + 2.9f, f.End + 0.9f), 2.5f, SignExit, Deck - Y(f.Down) - 2.9f - 0.31f);
                    // the lift stands on the platform where that is
                    float h = Tall(p.StairX, o.Lift); Vector3 q = Bent(p.StairX, o.Lift); b.X = place; LiftTower(b, q.X, o.Lift, Y(h), F);
                }
                foreach (int side in new[] { -1, 1 }) if (Way(side) && !g.Dug) { Moving m = moving[i]; OpenStair(b, g.Up(line, side, o), GrandHall.StreetHalf, m, false); taken.Add((side > 0 ? g.Stair0 - 0.5f : -g.Stair1 - 0.5f, side > 0 ? g.Stair1 + 0.5f : -g.Stair0 + 0.5f, z0, z1)); }
            }
            ClassicHall.FurnishOver(k, g.RoomX, g.RoomZ, taken, g); b.Bound(Matrix4x4.Identity);
        }

        /// <summary>A stair that comes up through the floor of the great hall: steps between strings of stone, bronze rails, and round its opening a balustrade.</summary>
        static void OpenStair(MeshBuilder b, GrandHall.Flight f, float hole, Moving moving, bool gates)
        {
            const float F = KitFloor; Matrix4x4 place = Matrix4x4.CreateTranslation(0f, f.Up - F, 0f) * f.At; var k = new ClassicKit(b, place); bool near = b.Lod == 0, far = b.Lod == 2; k.Plan(); float h = hole - 0.15f, r = f.Riser, low = F - (f.Up - f.Down), mid = F - f.First * r, end = f.End, t1 = f.T1, t2 = f.T2;
            float w0 = moving.Side < 0 ? -h + EscalatorWidth : -h, w1 = moving.Side > 0 ? h - EscalatorWidth : h; float LineY(float t) => t <= 0f ? F : t <= t1 ? F - r - (f.First - 1) * r * (t / t1) : t <= t2 ? mid : MathF.Max(low, mid - (t - t2) / 0.3f * r); var ts = new[] { 0f, t1, t2, end };
            if (far) for (int i = 0; i < 3; i++) b.Quad(P(-h, LineY(ts[i]), ts[i]), P(h, LineY(ts[i]), ts[i]), P(h, LineY(ts[i + 1]), ts[i + 1]), P(-h, LineY(ts[i + 1]), ts[i + 1]), Vector3.UnitY, Mat.StairTread);
            else for (int i = 0; i < f.Steps - 1; i++)
            {
                bool land = i == f.First - 1; float a = i < f.First ? i * 0.3f : i * 0.3f + 1.2f, c = a + (land ? 1.5f : 0.3f), y = F - (i + 1) * r; b.Box(w0 + 0.05f, w1 - 0.05f, y - r - 0.02f, y, a, c, Mat.StairTread); if (near) b.Box(w0 + 0.08f, w1 - 0.08f, y - 0.03f, y + 0.004f, c - 0.045f, c + 0.004f, i == 0 || i == f.Steps - 2 || land || i == f.First ? Mat.WhiteLine : Mat.NosingDark);
            }
            // strings, what is under them, rails
            float head = low + 2.35f, store = end; for (float t = 0f; t < end; t += 0.1f) if (LineY(t) - 0.42f < head) { store = t; break; }
            foreach (int g in new[] { -1, 1 })
            {
                float x = g * h; var poly = new List<Vector2>(); foreach (float t in ts) poly.Add(Q(t, LineY(t) + 0.14f)); poly.Add(Q(end, low)); poly.Add(Q(MathF.Min(end - 0.05f, t2 + (mid - 0.42f - low) / r * 0.3f), low)); for (int i = 2; i >= 0; i--) poly.Add(Q(ts[i], LineY(ts[i]) - 0.42f)); b.Extrude(poly, x - 0.06f, x + 0.06f, true, A.Stone);
                b.Quad(P(x - g * 0.02f, low, store), P(x - g * 0.02f, low, end - 0.2f), P(x - g * 0.02f, LineY(end - 0.2f), end - 0.2f), P(x - g * 0.02f, LineY(store) - 0.1f, store), P(g, 0, 0), A.Travertine);
                if (far || moving.Side == g) continue; float up = 0.14f; for (int i = 0; i < 3; i++) k.Railing(P(x, LineY(ts[i]) + up, ts[i]), P(x, LineY(ts[i + 1]) + up, ts[i + 1]));
            }
            b.Quad(P(-h, low, store), P(h, low, store), P(h, LineY(store) - 0.3f, store), P(-h, LineY(store) - 0.3f, store), P(0, 0, -1), A.Travertine); for (int i = 0; i < 3; i++) b.Quad(P(-h, LineY(ts[i]) - 0.36f, ts[i]), P(h, LineY(ts[i]) - 0.36f, ts[i]), P(h, LineY(ts[i + 1]) - 0.36f, ts[i + 1]), P(-h, LineY(ts[i + 1]) - 0.36f, ts[i + 1]), -Vector3.UnitY, A.Cream);
            if (moving.Side != 0) Escalator(b, moving.Side * h, moving.Side, new[] { Q(0f, F), Q(t1, mid), Q(t2, mid), Q(end, low) }, t => t, !moving.Up);
            else if (!far) { foreach (float hr in new[] { 0.65f, 0.85f }) { var path = new List<Vector3>(); foreach (float t in ts) path.Add(P(0f, LineY(t) + hr + 0.04f, t)); path.Add(P(0f, low + hr, end + 0.3f)); b.Tube(path, 0.019f, Mat.Stainless, 8); } for (float t = 0.3f; t < end; t += 1.5f) b.Cylinder(P(0f, LineY(t) - 0.05f, t), P(0f, LineY(t) + 0.88f, t), 0.019f, Mat.Stainless, -1, 8); }

            // the opening in the floor: its sides, a curb, a balustrade on three sides, and a frame of bronze where one goes down
            k.Plan(); const float open = GrandHall.Open; float under = F - GrandHall.Under; foreach (int g in new[] { -1, 1 }) b.Quad(P(g * hole, under, 0f), P(g * hole, under, open), P(g * hole, F, open), P(g * hole, F, 0f), P(-g, 0, 0), A.Travertine); b.Quad(P(-hole, under, open), P(hole, under, open), P(hole, F, open), P(-hole, F, open), P(0, 0, -1), A.Travertine); b.Quad(P(-hole, under, 0f), P(hole, under, 0f), P(hole, F, 0f), P(-hole, F, 0f), P(0, 0, 1), A.Travertine); if (far) return;
            foreach (int g in new[] { -1, 1 }) { k.Solid(MathF.Min(g * hole, g * (hole + 0.26f)), MathF.Max(g * hole, g * (hole + 0.26f)), F, F + 0.16f, 0f, open + 0.26f, A.DarkMarble); k.Railing(P(g * (hole + 0.13f), F + 0.16f, 0.1f), P(g * (hole + 0.13f), F + 0.16f, open + 0.13f)); } k.Solid(-hole, hole, F, F + 0.16f, open, open + 0.26f, A.DarkMarble); k.Railing(P(-hole - 0.13f, F + 0.16f, open + 0.13f), P(hole + 0.13f, F + 0.16f, open + 0.13f));
            float post = hole + 0.13f, v = near ? 0.03f : 0f; foreach (int g in new[] { -1, 1 }) { b.Box(g * post - 0.13f, g * post + 0.13f, F, F + 3.5f, -0.33f, -0.07f, A.Bronze, v, MeshBuilder.Skip.NegY); if (near) b.Box(g * post - 0.17f, g * post + 0.17f, F + 3.38f, F + 3.5f, -0.37f, -0.03f, A.Gold, 0.02f); } b.Box(-post, post, F + 3.05f, F + 3.4f, -0.29f, -0.11f, A.Bronze, v); if (near) for (float x = -post + 0.2f; x < post - 0.2f; x += 0.3f) b.Box(x, x + 0.14f, F + 3.12f, F + 3.33f, -0.32f, -0.08f, A.Gold);
            if (!gates) return; foreach (float x in new[] { -1.42f, -0.5f, 0.5f, 1.42f }) { b.Box(x - 0.11f, x + 0.11f, F, F + 0.98f, -2.2f, -0.8f, A.Bronze, v, MeshBuilder.Skip.NegY); b.Box(x - 0.12f, x + 0.12f, F + 0.98f, F + 1.03f, -2.2f, -0.8f, A.Gold); }
        }
    }
}
