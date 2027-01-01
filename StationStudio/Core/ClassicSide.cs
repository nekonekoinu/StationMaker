using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    public sealed partial class ClassicForm
    {
        /// <summary>From the front edge of the porch to the wall with the gates.</summary>
        public float Deep => Grand ? 100f : 31.5f;
        /// <summary>From the foot of the columns to the front edge of the porch.</summary>
        public float Porch => 1.9f * Scale;
        /// <summary>From that wall to the platform where they are nearest; by how much the platform may bend away from the building, or towards it.</summary>
        public const float Room = 3.2f, MostSpread = 3f;
        /// <summary>By how much the platform may rise from the middle of the hall to its end.</summary>
        public const float MostRise = 0.3f;

        /// <summary>On the way through the hall, in from the columns: behind the doors, beside the desk, before the gates.</summary>
        public float WayIn => Grand ? 24f : 7f;
        public float WayMid => Grand ? ClassicHall.RoomMid : 16.75f;
        public float WayOut => Grand ? 90f : 26.5f;

        /// <summary>The building beside a platform, as the station's record keeps it: see StationStudio.Ahead.</summary>
        public Ahead Ahead => Turn != 0 ? TurnedAhead : new Ahead(Deep, Half, 0f);
        /// <summary>This one, and then smaller and smaller ones for a place where it does not fit.</summary>
        public IEnumerable<ClassicForm> Smaller()
        {
            if (Grand) { foreach (bool wings in Wings ? new[] { true, false } : new[] { false }) yield return new ClassicForm { Grand = true, Wings = wings, High = High, Along = Along, Broad = Broad, Plain = Plain, Turn = Turn }; }
            for (int n = Grand ? Large : Bays; n >= Least; n -= 2) foreach (bool wings in Wings ? new[] { true, false } : new[] { false }) yield return new ClassicForm { Bays = n, Wings = wings, High = High, Along = Along, Broad = Broad, Plain = Plain, Turn = Turn };
        }
        public ClassicForm With(int bays) => new ClassicForm { Bays = bays, Wings = Wings, High = High, Along = Along, Broad = Broad, Plain = Plain, Turn = Turn };

        /// <summary>As Ahead.Needs, only that the hall has a room of its own behind it, which may not get too wide. NaN: the track bends too much for one this long.</summary>
        public float Needs(Alignment line, Layout plan, int side, float at)
        {
            Ahead all = Ahead, hall = new Ahead(Deep, Behind, 0f); float off = 0f;
            foreach (float by in new[] { -5f, 0f, 5f })
            {
                hall.Behind(line, plan, side, at + by, out float near, out float away); if (near + away > MostSpread) return float.NaN;
                all.Behind(line, plan, side, at + by, out float wings, out _); off = MathF.Max(off, MathF.Max(near, wings - 1.8f));
            }
            return off > Ahead.MostOff ? float.NaN : off;
        }

        /// <summary>Is the platform level enough beside it?</summary>
        public bool Even(Alignment line, float at) { float y = line.Rise(at); return MathF.Abs(line.Rise(at + Behind) - y) <= MostRise && MathF.Abs(line.Rise(at - Behind) - y) <= MostRise; }
        /// <summary>Half of what of it has to be right behind the platform.</summary>
        public float Behind => Turn != 0 ? GateFace : Ends;
    }

    /// <summary>The classic hall beside the tracks: its floor is as high as the platform, which goes on under a long roof of glass up to the gates.</summary>
    public static partial class ModernStation
    {
        /// <summary>From the back of the platform to the wall with the gates, at the way through it.</summary>
        static float ClassicAt(StationSpec s) => ClassicForm.Room + s.Ahead.Off;
        /// <summary>Half of the opening in the back of the platform.</summary>
        static float ClassicOpen(ClassicForm c) => c.Turn != 0 ? ClassicForm.GateFace : 20.9f + (c.Bays - 7) * 3.1f;

        /// <summary>In the frame of the platform's face, like AheadHouse.</summary>
        static void ClassicSide(MeshBuilder b, StationSpec s, float street)
        {
            ClassicForm c = s.Dress.Classic; const float F = ClassicKit.Floor; float wall = c.Back; Matrix4x4 was = b.X; float at = GateAt(s), o = s.Outer, h = s.PlatformTop; bool near = b.Lod == 0, far = b.Lod == 2;
            // its own right, up, and away from the street
            Vector3 back = b.Place(P(o, h, at)), d = b.Place(P(o + 1f, h, at)) - back; d.Y = 0f; d = Vector3.Normalize(d); Vector3 right = Vector3.Cross(Vector3.UnitY, -d), zero = back + d * (ClassicAt(s) + wall) - new Vector3(0f, F, 0f);
            var place = new Matrix4x4(right.X, 0f, right.Z, 0f, 0f, 1f, 0f, 0f, -d.X, 0f, -d.Z, 0f, zero.X, zero.Y, zero.Z, 1f); Matrix4x4.Invert(place, out Matrix4x4 plan);
            // the back of the platform, seen from there
            float K = ClassicOpen(c) + 0.1f; var edge = new List<Vector3>(); for (float z = -K - 12f; z <= K + 12f; z += 2f) edge.Add(Vector3.Transform(b.Place(P(o, h, at + z)), plan)); edge.Sort((p, q) => p.X.CompareTo(q.X));
            Vector3 Edge(float x) { int i = 1; while (i < edge.Count - 1 && edge[i].X < x) i++; Vector3 p = edge[i - 1], q = edge[i]; return Vector3.Lerp(p, q, Math.Clamp((x - p.X) / (q.X - p.X), 0f, 1f)); }
            b.Free(place); var k = new ClassicKit(b, place); bool turned = c.Turn != 0; var hall = turned ? new ClassicKit(b, TurnedAt(c, wall) * place) { Gated = _ => false } : k; ClassicHall.Shell(hall, c, street - h + F); ClassicHall.Room(hall, c, _ => 0);

            // ---- between it and the platform: the paving goes on
            const float y0 = 5.75f; float front = c.Grand || turned ? wall + 2.95f : 32.55f, down = MathF.Min(street - h, -h) - 0.6f + F; k.Plan(); int n = Math.Max(2, 2 * (int)MathF.Round(K / 3.1f)); if (far) n = 4;
            bool shed = s.Dress.Roof; float over = shed ? -0.25f : 0.75f;
            for (int i = 0; i < n; i++)
            {
                float x0 = -K + 2f * K * i / n, x1 = -K + 2f * K * (i + 1) / n; Vector3 e0 = Edge(x0), e1 = Edge(x1); const float into = 0.28f, up = 0.004f; b.UVOrigin = Vector2.Zero;
                b.Quad(P(x0, F + up, wall), P(x1, F + up, wall), P(x1, e1.Y + up, e1.Z + into), P(x0, e0.Y + up, e0.Z + into), Vector3.UnitY, Mat.Paver);
                // from the glass to the roof of the platform
                float r0 = e0.Z + over, r1 = e1.Z + over; if (r0 < front + 0.1f && r1 < front + 0.1f) continue; r0 = MathF.Max(r0, front + 0.02f); r1 = MathF.Max(r1, front + 0.02f);
                b.Quad(P(x0, y0 - 0.02f, front), P(x1, y0 - 0.02f, front), P(x1, y0 - 0.02f, r1), P(x0, y0 - 0.02f, r0), -Vector3.UnitY, Mat.Wood); b.SwapUV = true; b.Quad(P(x0, y0 + 0.16f, front), P(x1, y0 + 0.16f, front), P(x1, y0 + 0.16f, r1), P(x0, y0 + 0.16f, r0), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false;
                b.Quad(P(x0, y0 - 0.1f, r0), P(x1, y0 - 0.1f, r1), P(x1, y0 + 0.2f, r1), P(x0, y0 + 0.2f, r0), Vector3.UnitZ, A.Cream); b.Quad(P(x0, y0 - 0.1f, r0), P(x1, y0 - 0.1f, r1), P(x1, y0 + 0.2f, r1), P(x0, y0 + 0.2f, r0), -Vector3.UnitZ, A.Cream);
            }
            // a side of stone at both ends, with a window where there is room for one
            foreach (int g in new[] { -1, 1 })
            {
                float end = Edge(g * K).Z + 0.1f, from = c.Grand || turned ? wall - 0.05f : 30.35f; k.Plan(); if (end - from < 0.3f) continue; bool window = end - from > 2.6f && !far; float x0 = MathF.Min(g * K, g * (K + 0.4f)), x1 = x0 + 0.4f, lo = 1.5f, hi = 5.0f;
                if (!window) { b.Box(x0, x1, down, y0, from, end, A.Block, 0f, MeshBuilder.Skip.NegY); continue; }
                float w0 = from + 0.6f, w1 = end - 0.6f; b.Box(x0, x1, down, lo, from, end, A.Block, 0f, MeshBuilder.Skip.NegY); b.Box(x0, x1, hi, y0, from, end, A.Block); b.Box(x0, x1, lo, hi, from, w0, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); b.Box(x0, x1, lo, hi, w1, end, A.Block, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
                k.On(2, g * (K + 0.2f)); k.Window(w0, w1, lo, hi, 2, near ? 2 : 1, 4, true, true);
            }
            // the long light on its girders, one along the wall, one on iron columns
            k.Plan(); k.Skylight(true, (wall + 0.1f + front) / 2f, -K, K, y0 + 0.1f, (front - wall - 0.1f) / 2f, 1.5f, false);
            foreach (float z in new[] { wall + 0.15f, front - 0.15f }) { b.Box(-K, K, y0 - 0.5f, y0, z - 0.14f, z + 0.14f, A.Steel); if (near) foreach (int g in new[] { -1, 1 }) k.Strip(P(-K, y0 - 0.45f, z + g * 0.145f), P(K, y0 - 0.45f, z + g * 0.145f), P(K, y0 - 0.05f, z + g * 0.145f), P(-K, y0 - 0.05f, z + g * 0.145f), P(0, 0, g), A.Plate); }
            int fields = turned ? 3 : c.Bays; float each = turned ? 4.8f : ClassicForm.Bay, first = -(fields - 2) / 2f * each; for (int i = -1; i < fields; i++) { float x = i < 0 ? -K + 0.3f : i == fields - 1 ? K - 0.3f : first + i * each; Iron(k, x, front - 0.15f, F, y0 - 0.5f, F + 0.6f, true); }
            float mid = (wall + front) / 2f; if (!far) for (int i = 0; i < fields; i++)
            {
                float x = first + (i - 0.5f) * each; b.Beam(P(x, y0 - 0.1f, wall + 0.2f), P(x, y0 - 0.1f, front - 0.2f), 0.10f, 0.14f, A.Steel, caps: false, chamfer: 0f); b.Cylinder(P(x, y0 - 0.1f, mid), P(x, y0 - 0.65f, mid), 0.02f, A.Bronze, -1, 6, false);
                if (near) b.Sphere(P(x, y0 - 0.85f, mid), 0.22f, Mat.LedSoft, 12, 8); else b.Box(x - 0.2f, x + 0.2f, y0 - 1.05f, y0 - 0.65f, mid - 0.2f, mid + 0.2f, Mat.LedSoft); b.Lamp(P(x, y0 - 1.15f, mid), 1.1f);
            }
            ClassicFront(hall, s, c, street - h); b.Bound(was);
        }

        /// <summary>From the plan of a turned hall to one whose z leads to the platform, with the gates in the middle and their wall at "wall".</summary>
        static Matrix4x4 TurnedAt(ClassicForm c, float wall) => new Matrix4x4(0f, 0f, -c.Turn, 0f, 0f, 1f, 0f, 0f, c.Turn, 0f, 0f, 0f, -c.Turn * c.GateMid, 0f, wall - c.Half, 1f);

        /// <summary>The steps along the whole front between the solid ends, and the name over the columns. street: from the floor.</summary>
        static void ClassicFront(ClassicKit k, StationSpec s, ClassicForm c, float street)
        {
            const float F = ClassicKit.Floor; MeshBuilder b = k.B; bool near = k.Near, far = k.Far; k.Plan(); float down = MathF.Min(street, -s.PlatformTop) - 0.6f + F;
            int risers = Risers(s, s.PlatformTop + street); float r = risers == 0 ? 0f : -street / risers, G = c.Scale, half = c.Grand ? ClassicHall.BlockHalf + 0.25f : 20.7f + (c.Bays - 7) * 3.1f, edge = -c.Porch;
            for (int i = 1; i < risers; i++) { float z = edge - (i - 1) * GateStep; b.Box(-half, half, down, F - i * r, z - GateStep, z, Mat.StairTread, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosZ); }
            // a grand porch is open at its sides too
            float beside = c.Wings ? MathF.Min(10.6f, c.WingFront - ClassicHall.TerraceDeep - (risers - 1) * ClassicHall.TerraceStep - 0.03f) : 10.6f; if (c.Grand && beside > 4.4f) foreach (int g in new[] { -1, 1 }) for (int i = 1; i < risers; i++) { float x = half + (i - 1) * GateStep; b.Box(MathF.Min(g * x, g * (x + GateStep)), MathF.Max(g * x, g * (x + GateStep)), down, F - i * r, 3.4f, beside, Mat.StairTread, 0f, MeshBuilder.Skip.NegY | (g > 0 ? MeshBuilder.Skip.NegX : MeshBuilder.Skip.PosX)); }
            if (risers > 1 && !far) foreach (int g in new[] { -1, 1 }) foreach (float at in new[] { 0.98f, 0.40f }) { float x = g * half * at, foot = edge - (risers - 1) * GateStep; foreach (float up in new[] { 0.9f, 0.6f }) b.Tube(new[] { P(x, F + up, edge + 0.4f), P(x, F + up, edge), P(x, F + street + up, foot), P(x, F + street + up, foot - 0.3f) }, 0.022f, A.Bronze, 6); foreach (var (z, y) in new[] { (edge + 0.35f, F), (edge, F), (foot - 0.25f, F + street) }) b.Cylinder(P(x, y - 0.05f, z), P(x, y + 0.9f, z), 0.025f, A.Bronze, -1, 6); }
            b.Lamp(P(0f, 6f, -4f * G), 1.6f); foreach (int g in new[] { -1, 1 }) b.Lamp(P(g * half * 0.7f, 6f, -4f * G), 1.6f);
            // the name on the beam over the columns
            if (c.Grand) { b.Box(-6.3f, 6.3f, 23.95f, 25.65f, -1.83f, -1.6f, A.Bronze, near ? 0.03f : 0f); b.NameFace(P(0f, 24.8f, -1.838f), -Vector3.UnitZ, 11.9f, 1.49f, false); return; }
            b.Box(-4.3f, 4.3f, 14.10f, 15.02f, -1.06f, -0.93f, A.Bronze, near ? 0.02f : 0f); b.NameFace(P(0f, 14.56f, -1.068f), -Vector3.UnitZ, 6.8f, 0.85f, false);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the platform through the gate in the middle, round the desk in the hall on either side, out between the columns and down to the street.</summary>
        /// <param name="place">metres from the back of the platform, height over the track</param>
        void ThroughClassic(StationSpec s, Func<float, float, Vector3> place, float ground, float y, float end)
        {
            Vector3 at(float u, float h) { Vector3 v = place(u, h); return M(v.X, v.Y, v.Z); }
            ClassicForm c = s.Dress.Classic; float wall = ClassicForm.Room + s.Ahead.Off, edge = c.Grand ? wall + c.Back + c.Porch : wall + c.Deep; Vector3 o = at(0f, y), d = at(1f, y) - o; d.Y = 0f; d = Vector3.Normalize(d); Vector3 aside = Vector3.Cross(Vector3.UnitY, d);
            Vector3 X(float u, float h, float x = 0f) => o + d * u + aside * x + new Vector3(0f, h - y, 0f); float U(float z) => wall + c.Back - z;      // z as in the drawings of the hall
            _hall = (x, z) => X(U(z), y, -x);
            void Go(int from, int to, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to });
            int start = Node(), one = Node(), two = Node(), top = Node(), bottom = Node(); Vector3 p = X(U(c.WayOut), y), q = X(U(c.WayIn), y); Go(start, one, X(-1.2f, y), p);
            foreach (int g in new[] { -1, 1 }) { int beside = Node(); Vector3 m = X(U(c.WayMid), y, g * 4.2f); Go(one, beside, p, m); Go(beside, two, m, q); }
            Go(two, top, q, X(edge, y)); float foot = ModernStation.GateFoot(s, ground, true) - 0.1f; if (foot - edge < 0.5f) { Go(top, bottom, X(edge, y), X(end + 1.1f, ground)); return; }
            int last = Node(); Go(top, bottom, X(edge, y), X(foot, ground)); Go(bottom, last, X(foot, ground), X(end + 1.1f, ground));
        }
    }
}
