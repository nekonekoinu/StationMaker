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
    public sealed partial class ClassicForm
    {
        /// <summary>From the foot of the columns to the outer face of the wall with the gates.</summary>
        public float Back => Grand ? 96.6f : 29.6f;
    }

    /// <summary>Walls of windows, and the shops.</summary>
    static partial class ClassicHall
    {
        static bool Way(ClassicKit k, float bay) => k.Gated == null || k.Gated(bay);

        /// <summary>A wall one storey high with windows between flat pilasters, from a to d along a face.</summary>
        static void Storeys(ClassicKit k, int to, float off, float a, float d, int count, float st, float down, ref int no)
        {
            MeshBuilder b = k.B; bool near = k.Near; const float w = 2.45f, lo = 1.85f, hi = 5.95f; float mid = (a + d) / 2f, into = to == 0 || to == 3 ? 0.35f : -0.35f; var ws = Enumerable.Range(0, count).Select(i => mid + (i - (count - 1) / 2f) * st).ToArray();
            k.On(to, off); k.Wall(a, d, down, 7.45f, ws.Select(x => new Hole(x - w / 2f, x + w / 2f, lo, hi)), 0.38f, A.Block, A.Stone);
            foreach (float x in ws) { k.On(to, off + into); k.Window(x - w / 2f, x + w / 2f, lo, hi, 3, near && to == 0 ? 2 : 1, 5, false, no++ % 3 == 1); k.On(to, off); k.Surround(x - w / 2f, x + w / 2f, lo, hi, true, 0.22f); }
            if (k.Far) return; k.On(to, off); for (int i = 0; i <= count; i++) { float x = Math.Clamp(mid + (i - count / 2f) * st, a + 0.46f, d - 0.46f); b.Box(x - 0.42f, x + 0.42f, 1.1f, 6.85f, -0.09f, 0f, A.Stone, near ? 0.012f : 0f, MeshBuilder.Skip.PosZ); if (near) { b.Box(x - 0.28f, x + 0.28f, 1.7f, 6.3f, -0.115f, -0.09f, A.Stone, 0.01f, MeshBuilder.Skip.PosZ); b.Box(x - 0.48f, x + 0.48f, 6.75f, 7.0f, -0.17f, 0f, A.Stone, 0.03f, MeshBuilder.Skip.PosZ); } }
            k.On(to, off + (to == 0 || to == 3 ? 0.3f : -0.3f)); for (int i = 0; i < count; i++) Panel(k, mid + (i - (count - 1) / 2f) * st, 8.65f, st / 2f - 0.75f, 0.29f, 0.10f, 0.06f);
        }

        static readonly Mat[] s_Goods = { Mat.Paint5, Mat.Paint4, Mat.Paint2, Mat.Paint3, Mat.Paint8, Mat.Paint7 };

        /// <summary>A shop in an opening of the wall whose frame it is drawn in, 2w wide: a front of bronze and glass with an open door, shelves and a counter behind it. no = 0: the ticket office, open above a counter.</summary>
        static void Shop(ClassicKit k, float x, float w, float top, int no)
        {
            MeshBuilder b = k.B; bool near = k.Near, office = no == 0; const float deep = 3.2f; const MeshBuilder.Skip wall = MeshBuilder.Skip.PosZ; float l = x - w, r = x + w, v = near ? 0.02f : 0f, fascia = top - 0.95f;
            b.Quad(V(l, F, 0), V(r, F, 0), V(r, F, deep), V(l, F, deep), V(0, 1, 0), A.Marble); b.Quad(V(l, top, 0), V(r, top, 0), V(r, top, deep), V(l, top, deep), V(0, -1, 0), A.Cream); b.Quad(V(l, F, deep), V(r, F, deep), V(r, top, deep), V(l, top, deep), V(0, 0, -1), A.Cream);
            b.Quad(V(l, F, 0), V(l, F, deep), V(l, top, deep), V(l, top, 0), V(1, 0, 0), A.Cream); b.Quad(V(r, F, 0), V(r, F, deep), V(r, top, deep), V(r, top, 0), V(-1, 0, 0), A.Cream);
            // the frame, and the board with the name
            foreach (int g in new[] { -1, 1 }) b.Box(g > 0 ? r - 0.02f : l - 0.2f, g > 0 ? r + 0.2f : l + 0.02f, F, top + 0.2f, -0.18f, 0.12f, A.Bronze, v); b.Box(l + 0.02f, r - 0.02f, fascia, top + 0.2f, -0.18f, 0.12f, A.Bronze, v); if (office || no == 2 || no == 9) k.Cell(V(x, fascia + 0.16f, -0.185f), 3.2f, 0.8f, V(0, 0, -1), office ? A.Tickets : A.Cafe); else k.Strip(V(l + 0.25f, fascia + 0.22f, -0.185f), V(r - 0.25f, fascia + 0.22f, -0.185f), V(r - 0.25f, fascia + 0.9f, -0.185f), V(l + 0.25f, fascia + 0.9f, -0.185f), V(0, 0, -1), A.Frieze, no * 1.6f);
            b.Quad(V(l + 0.3f, top - 0.02f, 0.5f), V(r - 0.3f, top - 0.02f, 0.5f), V(r - 0.3f, top - 0.02f, 0.9f), V(l + 0.3f, top - 0.02f, 0.9f), V(0, -1, 0), Mat.LedSoft); b.Lamp(V(x, top - 0.5f, 1.3f), 1.0f, true);
            if (office)
            {
                k.Solid(l + 0.02f, r - 0.02f, F, F + 1.0f, 0.1f, 0.6f, A.Wood); b.Box(l + 0.02f, r - 0.02f, F + 1.0f, F + 1.06f, 0.0f, 0.7f, A.Stone, v); for (int i = 0; i < 5; i++) { float q = l + (i + 0.5f) * 2f * w / 5f; b.Box(q - 0.03f, q + 0.03f, F + 1.06f, fascia, 0.30f, 0.36f, A.Bronze); if (i < 4) b.Quad(V(q + 0.03f, F + 1.32f, 0.33f), V(q + 2f * w / 5f - 0.03f, F + 1.32f, 0.33f), V(q + 2f * w / 5f - 0.03f, F + 2.3f, 0.33f), V(q + 0.03f, F + 2.3f, 0.33f), V(0, 0, -1), Mat.Glass); }
                for (int i = 0; i < 2; i++) k.Cell(V(x + (i - 0.5f) * 2.7f, F + 1.5f, deep - 0.06f), 2.4f, 1.2f, V(0, 0, -1), A.Led); return;
            }
            // glass on both sides of the way in
            const float door = 0.95f; foreach (int g in new[] { -1, 1 }) { float a = g > 0 ? x + door : l, d = g > 0 ? r : x - door; b.Box(a, d, F, F + 0.45f, 0f, 0.1f, A.Bronze, 0f); b.Quad(V(a, F + 0.45f, 0.05f), V(d, F + 0.45f, 0.05f), V(d, fascia, 0.05f), V(a, fascia, 0.05f), V(0, 0, -1), Mat.Glass); foreach (float q in new[] { a, d - 0.08f }) b.Box(q, q + 0.08f, F + 0.45f, fascia, 0f, 0.1f, A.Bronze); }
            k.Solid(x + 0.9f, x + 2.5f, F, F + 1.0f, 1.5f, 2.0f, A.Wood); b.Box(x + 0.85f, x + 2.55f, F + 1.0f, F + 1.05f, 1.45f, 2.05f, A.Stone, 0f); b.Box(l + 0.1f, r - 0.1f, F, F + 2.75f, deep - 0.05f, deep - 0.01f, A.Walnut, 0f, wall);
            for (int s = 0; s < 4; s++)
            {
                float y = F + 0.35f + s * 0.62f; b.Box(l + 0.12f, r - 0.12f, y, y + 0.05f, deep - 0.45f, deep - 0.05f, A.Walnut, 0f, wall); if (!near) continue;
                float q = l + 0.25f; for (int i = 0; q < r - 0.5f; i++) { int m = (no * 7 + s * 5 + i * 3) % 6; float wide = 0.24f + 0.07f * m, high = 0.20f + 0.05f * ((m * 5 + i) % 5); b.Box(q, MathF.Min(q + wide, r - 0.2f), y + 0.05f, y + 0.05f + high, deep - 0.38f, deep - 0.12f, s_Goods[(m + i) % s_Goods.Length], 0f, MeshBuilder.Skip.NegY); q += wide + 0.06f + (i % 4 == 3 ? 0.22f : 0f); }
            }
        }
    }
}
