using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using StationStudio;

namespace StationStudio.Preview;

/// <summary>What is added to a station later: checks and pictures.</summary>
static class AnnexView
{
    public static void Check()
    {
        int bad = 0;
        foreach (Annex a in Annex.All)
        {
            var e = new List<string>(); Walkways w = a.Ways(); string sizes = ""; Mesh middle = null;
            for (int l = 0; l < 3; l++)
            {
                Mesh m = a.Build(l); if (l == 1) middle = m; GameModel g = GameModel.From(m); int flip = 0; Vector3 lo = new(1e9f), hi = new(-1e9f), far = default; float over = 0;
                foreach (Vtx v in m.V) { if (!float.IsFinite(v.P.X + v.P.Y + v.P.Z + v.N.X + v.N.Y + v.N.Z + v.UV.X + v.UV.Y)) { e.Add("a corner that is no number"); break; } lo = Vector3.Min(lo, v.P); hi = Vector3.Max(hi, v.P); float o = MathF.Max(MathF.Abs(v.P.X) - a.HalfX, MathF.Abs(v.P.Z) - a.HalfZ) - (v.P.Y > 3f ? .8f : 0f) /* the crown of a tree may */; if (o > over) { over = o; far = v.P; } }
                for (int i = 0; i < m.Triangles; i++) if (Vector3.Dot(Vector3.Cross(m.V[i * 3 + 1].P - m.V[i * 3].P, m.V[i * 3 + 2].P - m.V[i * 3].P), m.V[i * 3].N + m.V[i * 3 + 1].N + m.V[i * 3 + 2].N) < 0) flip++;
                if (flip > 0) e.Add($"LOD{l}: {flip} faces look the wrong way"); if (over > .001f) e.Add($"LOD{l}: {over:0.00} m outside the lot at {far}"); if (g.Parts.Count != GameMaterials.Usual || g.Parts.Any(p => p.Index.Length == 0)) e.Add("materials missing");
                foreach (var p in g.Parts) foreach (var t in p.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) { e.Add("tangents"); break; }
                sizes += $" LOD{l} {m.Triangles}"; if (l == 0) sizes += $" ({m.Lamps.Count} lamps, {m.Belts.Count} escalators, y {lo.Y:0.0} to {hi.Y:0.0})";
            }
            foreach (var p in w.Squares.Concat(w.Floors).Concat(w.Pits)) { if (FreeCheck.Crosses(p)) e.Add("an area crosses itself"); float rim = a.What == Annex.Kind.Court ? -.001f : .05f; if (p.Any(v => MathF.Abs(v.X) > a.HalfX - rim || MathF.Abs(v.Z) > a.HalfZ - rim)) e.Add("an area leaves the lot"); }
            bool Well(Vector3[] area, Vector3 p, float margin) => Enumerable.Range(0, 24).All(k => FreeCheck.Inside(area, p + margin * new Vector3(MathF.Cos(k * .2618f), 0, MathF.Sin(k * .2618f))));
            foreach (var d in w.Doors) if (!Well(w.Squares[0], d.P, .2f)) e.Add($"a door off the square at {d.P}");
            foreach (var p in w.Paths) { if (!Well(w.Squares[0], p.A, .3f)) e.Add("a path does not begin in the square"); if (MathF.Abs(p.D.Z - a.HalfZ) > .001f || Vector3.Distance(p.A, p.D) < 2f) e.Add("a path does not end at the street"); }
            if (w.Paths.Count == 0) e.Add("no way to the street");
            // nothing in the way of people on the square, but for what stands at its sides
            var tall = middle.V.Where(v => v.P.Y > .25f && v.P.Y < 1.9f).Select(v => v.P).ToList(); foreach (var p in w.Paths) if (tall.Any(v => MathF.Abs(v.X - p.A.X) < 1.2f && v.Z > p.A.Z - 1f)) e.Add("something stands on the way to the street");
            foreach (var d in w.Doors) if (tall.Any(v => Vector2.Distance(new(v.X, v.Z), new(d.P.X, d.P.Z)) < .5f)) e.Add($"something stands where people come from: {d.P}");
            FreeCheck.Stands(a.Build(0), v => v, w, e); if (a.What == Annex.Kind.Bus) FreeCheck.Turn(a.Left, 0f, 0f, w, middle, e); else if (a.What == Annex.Kind.Court) FreeCheck.Court(a.Yard(), v => v, w, middle, e);
            else
            {
                Vector3 p = a.Begin, q = a.Bottom; if (!Well(w.Squares[0], p, .3f)) e.Add("the stair does not begin in the square"); if (FreeCheck.Inside(w.Squares[0], p - new Vector3(1.2f, 0, 0))) e.Add("the square goes on over the stair");
                foreach (var f in w.Floors) foreach (var h in w.Pits) { for (float x = h.Min(v => v.X) + .05f; x < h.Max(v => v.X); x += .25f) for (float z = h.Min(v => v.Z) + .05f; z < h.Max(v => v.Z); z += .25f) if (FreeCheck.Inside(f, new(x, 0, z))) { e.Add("paving over the hole"); x = 99; break; } }
                foreach (var v in a.Meets()) if (v.Y > -7 && Vector3.Distance(v, q) > 4.5f) e.Add("the passage ends too far from where people go on");
                // the way down: on the steps, with room for the head, and nothing in it
                Mesh fine = a.Build(0); var stairs = new List<(Vector3 A, Vector3 B, Vector3 C)>(); for (int i = 0; i < fine.Triangles; i++) stairs.Add((fine.V[i * 3].P, fine.V[i * 3 + 1].P, fine.V[i * 3 + 2].P)); float off = 0, room = 99;
                for (float t = .02f; t < 1; t += .013f) foreach (float side in new[] { -.55f, .55f, -1.9f })
                {
                    Vector3 at = Vector3.Lerp(p, q, t) + new Vector3(0, 0, side); float down = 9, up = 99; foreach (var (A, B, C) in stairs)
                    {
                        float d = (B.X - A.X) * (C.Z - A.Z) - (C.X - A.X) * (B.Z - A.Z); if (MathF.Abs(d) < 1e-9f) continue; float u = ((at.X - A.X) * (C.Z - A.Z) - (C.X - A.X) * (at.Z - A.Z)) / d, v = ((B.X - A.X) * (at.Z - A.Z) - (at.X - A.X) * (B.Z - A.Z)) / d; if (u < 0 || v < 0 || u + v > 1) continue;
                        float y = A.Y + u * (B.Y - A.Y) + v * (C.Y - A.Y) - at.Y; if (y < .6f) down = MathF.Min(down, MathF.Abs(y)); else up = MathF.Min(up, y);
                    }
                    off = MathF.Max(off, down); room = MathF.Min(room, up);
                }
                sizes += $", people within {off * 100:0} cm of the steps, {room:0.00} m over them"; if (off > .22f) e.Add("the way is off the steps"); if (room < 2.1f) e.Add("too low");
                if (a.Halts().Any(h => MathF.Abs(h.Y - Annex.Rails) > 0) || a.Meets().Count(v => v.Y == Annex.Platform) != 2) e.Add("stops");
                if (p.Y != 0 || (p - q).Length() < 8f) e.Add("the way down");
            }
            if (e.Count > 0) bad++; Console.WriteLine($"{(e.Count == 0 ? "ok  " : "FAIL")} {a.Name}:{sizes}{(e.Count > 0 ? " | " + string.Join("; ", e.Distinct().Take(6)) : "")}");
        }
        // the two for buses are each other's picture in a mirror, as far as their lanes go
        Walkways l0 = Annex.All[0].Ways(), l1 = Annex.All[1].Ways(); float mid = 2 * (Annex.All[0].Lanes().At(Rotary.Wide / 2, 0).X); Vector3 M(Vector3 v) => new(mid - v.X, v.Y, v.Z);
        bool same = l0.Drives.Zip(l1.Drives).All(p => Vector3.Distance(M(p.First.A), p.Second.A) < .001f && Vector3.Distance(M(p.First.D), p.Second.D) < .001f) && Vector3.Distance(M(l0.Buses[0].P), l1.Buses[0].P) < .001f; if (!same) bad++; Console.WriteLine(same ? "ok   left is right in a mirror" : "FAIL the mirror");
        Console.WriteLine(bad == 0 ? "all ok" : bad + " failed");
    }

    /// <summary>"annexview out-folder width spp number view[,view] [lod] [language]"</summary>
    public static void Show(string[] args)
    {
        string dir = args[1]; int wide = int.Parse(args[2]), spp = int.Parse(args[3]); Annex a = Annex.All[int.Parse(args[4])]; var want = args[5].Split(','); int lod = args.Length > 6 ? int.Parse(args[6]) : 0; string tongue = args.Length > 7 ? args[7] : "ja-JP";
        ModernStation.StillSteps = true; Mesh st = a.Build(lod); Walkways w = a.Ways(); var b = new MeshBuilder(new Alignment()); float hx = a.HalfX, hz = a.HalfZ; int own = st.Triangles; Vector3 P(float x, float y, float z) => new(x, y, z);
        void Flat(float x0, float x1, float z0, float z1, float y, Mat m) => b.Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), Vector3.UnitY, m);
        // the ground with its hole, what the game paves, the street
        if (w.Pits.Count > 0) { float x0 = w.Pits[0].Min(v => v.X), x1 = w.Pits[0].Max(v => v.X), z0 = w.Pits[0].Min(v => v.Z), z1 = w.Pits[0].Max(v => v.Z); Flat(-300, 300, -300, z0, 0, Mat.Grass); Flat(-300, 300, z1, hz, 0, Mat.Grass); Flat(-300, x0, z0, z1, 0, Mat.Grass); Flat(x1, 300, z0, z1, 0, Mat.Grass); } else Flat(-300, 300, -300, hz, 0, Mat.Grass);
        foreach (var p in w.Floors.Count > 0 ? w.Floors : w.Squares) b.Plate(p, .012f, .012f, Mat.Plaza, Mat.Plaza); foreach (var p in w.Paths) Flat(p.A.X - 1.5f, p.A.X + 1.5f, p.A.Z, p.D.Z, .016f, Mat.Plaza);
        Flat(-300, 300, hz, hz + 3, .015f, Mat.Plaza); b.Box(-300, 300, -.1f, .02f, hz + 3, hz + 3.15f, Mat.Concrete); Flat(-300, 300, hz + 3.15f, hz + 13, -.10f, Mat.Asphalt); b.Box(-300, 300, -.1f, .02f, hz + 13, hz + 13.15f, Mat.Concrete); Flat(-300, 300, hz + 13.15f, hz + 16, .015f, Mat.Plaza); Flat(-300, 300, hz + 16, 300, 0, Mat.Grass); for (float x = -200; x < 200; x += 8) Flat(x, x + 4, hz + 8.0f, hz + 8.15f, -.095f, Mat.WhiteLine);
        if (a.What != Annex.Kind.Subway) Surroundings.Wheels(b, w, a.Left);
        if (a.What == Annex.Kind.Court)
        {
            foreach (var (outer, inner) in w.DriveOpenings)
            {
                var curb = (outer + inner) * .5f;
                curb.Z = hz + 3.15f;
                var patch = DriveOpening.Asphalt(outer, inner, curb, -Vector2.UnitY);
                if (patch != null) b.Plate(patch, .024f, .024f, Mat.Asphalt, Mat.Asphalt);
            }
        }
        else if (a.What == Annex.Kind.Bus)
        {
            foreach (var p in w.Streets)
            {
                float x0 = p.Min(v => v.X), x1 = p.Max(v => v.X);
                Flat(x0, x0 + 3.5f, hz, hz + 3.2f, .024f, Mat.Asphalt);
                Flat(x1 - 3.5f, x1, hz, hz + 3.2f, .024f, Mat.Asphalt);
            }
        }
        var rnd = new Random(4); for (int i = 0; i < 26; i++) Surroundings.Tree(b, P(-120 + i * 9.7f + 4 * (float)rnd.NextDouble(), 0, -hz - 9 - 14 * (float)rnd.NextDouble()), 8 + 4 * (float)rnd.NextDouble(), rnd); for (int i = 0; i < 12; i++) { float x = -96 + i * 17f; if (MathF.Abs(x) > hx + 6) Surroundings.Tree(b, P(x, 0, hz - 2), 7, rnd); }
        Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell }; void Man(Vector3 p, float yaw, bool walks) => Surroundings.Person(b, p, yaw, cl[rnd.Next(5)], cl[rnd.Next(5)], walks);
        if (a.What == Annex.Kind.Subway) { for (int i = 0; i < 9; i++) { float t = .06f + i * .105f; Vector3 p = Vector3.Lerp(a.Begin, a.Bottom, t) + P(0, 0, i % 2 == 0 ? .55f : -.55f); Man(p, i % 2 == 0 ? -1.57f : 1.57f, i % 3 == 0); } foreach (var (x, z, y) in new[] { (7.6f, .4f, -1.4f), (9f, 3.2f, .2f), (10.5f, 5.5f, 2.6f), (2f, 6.6f, 1.5f), (-6f, 6.4f, -1.5f), (12.4f, 6.6f, 1.6f), (8.4f, -1.4f, -1.7f), (-11f, 6.7f, 1.6f) }) Man(P(x, 0, z), y, true); }
        else foreach (var (x, z, y) in new[] { (-24.5f, 1f, 3f), (-23f, 5f, 0f), (-22.4f, -3f, 1.4f), (-24f, 9f, .2f), (-25.2f, -5f, 3.1f) }) Man(P(x, 0, z), y, true);
        for (int i = 0; i < 9; i++) Man(P(-40 + i * 9.5f, .015f, hz + 1 + 1.2f * (float)rnd.NextDouble()), i % 2 == 0 ? 1.57f : -1.57f, true);
        if (a.What == Annex.Kind.Subway) Surroundings.Things(b, w); var stands = Surroundings.Stands(st); st.V.AddRange(stands.V); st.M.AddRange(stands.M); st.V.AddRange(b.Mesh.V); st.M.AddRange(b.Mesh.M); var bvh = new Bvh(st); byte[] signs = File.ReadAllBytes(Path.Combine(dir, "signs.raw")); var fonts = SignArt.FontsFor(tongue, "C:/Windows/Fonts"); { var sheet = SignArt.Sheet(signs); SignArt.Atlas(sheet, tongue, fonts); signs = sheet.Px; } Tracer.Plate = SignArt.Plate(null, tongue, fonts).Px;
        View V(string n, Vector3 e, Vector3 at, float fov, float exp = 1.05f, bool night = false) => new() { Name = n, Eye = e, At = at, Fov = fov, Exposure = exp, Night = night, Sun = Vector3.Normalize(new(.45f, .62f, .50f)) };
        float s = hx / 16f; Vector3 bus = w.Buses.Count > 0 ? w.Buses[0].P : default; var views = new List<View>
        {
            V("look", P(30 * s, 17 * s, 30 * s), P(0, 0, 0), 40), V("night", P(26 * s, 13 * s, 30 * s), P(0, .5f, 0), 40, 5f, true), V("air", P(-6, 44 * s, 34 * s), P(0, 0, 0), 36), V("back", P(-24 * s, 13 * s, -26 * s), P(0, 0, 0), 42), V("street", P(3, 1.75f, hz + 12), P(0, 1.7f, 0), 62),
            V("near", P(13.5f, 2.4f, 5.2f), P(3, .9f, -1), 64, 1.1f), V("down", P(5.4f, 1.72f, -.4f), P(-3f, -3.6f, -1), 74, 1.5f), V("foot", P(-7.6f, -4.7f, -1.9f), P(3f, .6f, -.6f), 74, 1.7f), V("deep", P(-4f, -3.0f, -1.9f), P(-12f, -5.2f, -.6f), 70, 1.7f), V("side", P(1f, 1.8f, 11.5f), P(0f, 1.3f, 0f), 60, 1.05f),
            V("room", P(-20.5f, 1.8f, 2.2f), P(-24.4f, 1.6f, -9f), 60, 1.05f), V("stop", P(-14f, 2.6f, 11f), P(-2, 1.3f, 0), 62, 1.05f), a.What == Annex.Kind.Court ? V("icon", bus + P(a.Left ? 20 : -20, 17f, 27f), bus + P(a.Left ? -3 : 3, 0f, a.Deep == 4 ? 2f : 0f), 38, 1.1f) : a.What == Annex.Kind.Bus ? V("icon", bus + P(a.Left ? -15 : 15, 4.6f, 1.2f), bus + P(a.Left ? -1f : 1f, 1.5f, -1.2f), 40, 1.15f) : V("icon", P(17.5f, 8f, 17f), P(4.6f, 1.6f, .6f), 31, 1.15f),
        };
        Material[] day = null, night = null;
        foreach (View v in views.Where(v => want.Contains(v.Name))) { string f = Path.Combine(dir, $"annex{args[4]}_{v.Name}{(lod > 0 ? "_lod" + lod : "")}.png"); new Tracer(st, bvh, v.Night ? night ??= Materials.Make(true) : day ??= Materials.Make(false), signs, v).Render(wide, wide * 9 / 16, spp, f); Console.WriteLine($"{f} {own} triangles"); }
    }
}
