using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio.Preview;

static class FrontageCheck
{
    // A four-track example. Use the actual polygons, without the large
    // illustrative square and planters of the general preview.
    public static void Show(string dir, int width, int samples, bool curve, bool before)
    {
        var track = FreeCheck.Drive(184, _ => curve ? 1f / 300f : 0f, _ => 0f);
        // FENCE=1: an island between two tracks and nothing outside; EYE, AT, FOV: another place to look from
        bool fence = Environment.GetEnvironmentVariable("FENCE") != null; Vector3? Env(string n) => Environment.GetEnvironmentVariable(n) is string t && t.Split(',') is var q ? new Vector3(float.Parse(q[0]), float.Parse(q[1]), float.Parse(q[2])) : null;
        var plan = fence ? new Layout(new float[] { -6, 6 }, false, false, null, Layout.UsualRoom) : new Layout(new float[] { -10, -6, 6, 10 }, true, true);
        var shape = new StationShape("modern", track, 1, true, plan: plan);
        var w = new Walkways(shape);
        var mesh = ModernStation.Build(shape);
        var ground = new MeshBuilder(shape.Spec.Line);
        const float far = 180;
        float g = Surroundings.Tracks(ground, shape.Spec, far);
        float walk = plan.SquareX1 + 2.4f;
        void Flat(float x0, float x1, float h, Mat mat) =>
            ground.Quad(new(x0, h, -far), new(x1, h, -far), new(x1, h, far), new(x0, h, far), Vector3.UnitY, mat);
        Flat(-130, -g, 0, Mat.Grass);
        Flat(g, walk, 0, Mat.Grass);
        Flat(walk, walk + 3f, .01f, Mat.Plaza);
        Flat(walk + 3f, walk + 13f, -.08f, Mat.Asphalt);
        Flat(walk + 7.95f, walk + 8.05f, -.07f, Mat.WhiteLine);
        Flat(walk + 13f, walk + 16f, .01f, Mat.Plaza);
        Flat(walk + 16f, 140, 0, Mat.Grass);
        var paving = new MeshBuilder(new Alignment());
        void Paint(Vector3[] poly, float y) => paving.Plate(Array.ConvertAll(poly, w.ToModel), y, y, Mat.Plaza, Mat.Plaza);
        if (!before) foreach (var p in w.Frontage(shape)) Paint(p, .01f);
        foreach (var p in w.Squares) Paint(p, .012f);
        foreach (var part in new[] { ground.Mesh, paving.Mesh }) { mesh.V.AddRange(part.V); mesh.M.AddRange(part.M); }
        var view = new View { Eye = Env("EYE") ?? new(108, 145, 0), At = Env("AT") ?? new(6, 0, 0), Fov = float.Parse(Environment.GetEnvironmentVariable("FOV") ?? "30"), Exposure = 1.15f };
        var signs = File.ReadAllBytes(Path.Combine(dir, "signs.raw"));
        var fonts = SignArt.FontsFor("ja-JP", "C:/Windows/Fonts");
        { var sheet = SignArt.Sheet(signs); SignArt.Atlas(sheet, "ja-JP", fonts); signs = sheet.Px; }
        Tracer.Plate = SignArt.Plate(null, "ja-JP", fonts).Px;
        string file = Path.Combine(dir, $"frontage{(curve ? "-curve" : "")}{(before ? "-before" : "")}.png");
        new Tracer(mesh, new Bvh(mesh), Materials.Make(false), signs, view).Render(width, width * 2 / 5, samples, file);
        Console.WriteLine(file);
    }

    public static void Check(StationShape shape, Walkways w, List<string> errors)
    {
        var facing = new List<Walkways.Facing>();
        var strips = w.Frontage(shape, facing);
        if (facing.Count != strips.Count) errors.Add("strips without a facing"); else Streets(strips, facing, errors);
        bool Paved(Vector3 p) => strips.Any(poly => FreeCheck.Inside(poly, p));
        if (strips.Any(poly => poly.Any(p => !float.IsFinite(p.LengthSquared())) || FreeCheck.Crosses(poly)))
            errors.Add("invalid frontage polygon");
        // on level ground nothing is left out; where the ground drops 6 m between two points along it, it is, and only there
        foreach (var poly in strips)
        {
            float Area(Vector3[] q) { float a = 0f; for (int i = 0; i < q.Length; i++) { var p = q[i]; var n = q[(i + 1) % q.Length]; a += p.X * n.Z - n.X * p.Z; } return MathF.Abs(a) / 2f; }
            var flat = Walkways.OnLevel(poly, _ => 3f); if (flat.Count != 1 || !flat[0].SequenceEqual(poly)) errors.Add("the frontage on level ground is cut");
            var mild = Walkways.OnLevel(poly, p => p.X * .04f); if (mild.Count != 1) errors.Add("the frontage on a mild slope is cut");
            if (Walkways.OnLevel(poly, p => p.X * .5f + p.Z * .5f).Count != 0) errors.Add("a frontage on a slope");
            int rows = poly.Length / 2; Vector3 a0 = Vector3.Lerp(poly[0], poly[^1], .5f), a1 = Vector3.Lerp(poly[rows - 1], poly[rows], .5f), d = Vector3.Normalize(a1 - a0); float length = Vector3.Distance(a0, a1); if (length < 70f) continue;
            float Drop(Vector3 p) => Math.Clamp((Vector3.Dot(p - a0, d) - length / 2f) / 16f + .5f, 0f, 1f) * -6f;
            var parts = Walkways.OnLevel(poly, Drop); if (parts.Count != 2) { errors.Add($"{parts.Count} parts of the frontage beside a slope"); continue; }
            foreach (var q in parts) { if (FreeCheck.Crosses(q)) errors.Add("a crossing part of the frontage"); foreach (var p in q) if (Drop(p) is < -1.8f and > -4.2f) { errors.Add("frontage on the slope"); break; } }
            float share = parts.Sum(Area) / Area(poly), most = 1f - 14f / length, least = 1f - 34f / length; if (share > most + .06f || share < least - .08f) errors.Add($"{share:0.00} of the frontage beside a slope, {least:0.00} to {most:0.00} expected");
        }
        int expected = shape.Spec.Head || shape.Toward != 0 ? 1 : 0;
        if (shape.Spec.Head || shape.Toward != 0)
        {
            var square = w.Squares[0];
            if (!Paved(Vector3.Lerp(square[0], square[2], .5f))) errors.Add("uncovered terminus entrance");
        }
        foreach (int side in new[] { -1, 1 })
        {
            if (!shape.Sections.Any(o => !o.Spec.Head && !o.Bare && (o.Spec.Toward != 0 ? o.Spec.Exit(side) : o.Front == side || o.Back))) continue;
            if (shape.Over != null && shape.Over.OnWalk(side)) continue;
            expected += shape.Sections.Count;
            foreach (var o in shape.Sections)
            {
                var s = o.Spec;
                var line = s.Line;
                var plan = s.Plan;
                Vector3 At(float x, float z) => w.OnLot(StationShape.ToMap(line, line.Map(new Vector3(side * x, 0, z))));
                float edge = side > 0
                    ? plan.RightSide ? plan.Platforms.Last().X1 : plan.Tracks.Last() + 2.1f
                    : plan.LeftSide ? -plan.Platforms.First().X0 : -plan.Tracks.First() + 2.1f;
                if (s.Cut != null) edge = Cut.Wall(plan, side) + Cut.Thick;
                if (s.Over != null) edge = s.Over.Reach(side) + Over.Lot + .3f;
                // Probe the platform edge, both ends and the joins, also in
                // sections that don't have an entrance of their own on this side.
                for (int i = 0; i <= 32; i++)
                {
                    float z = s.Z0 + .15f + (s.Z1 - s.Z0 - .3f) * i / 32;
                    if (!Paved(At(edge + .15f, z))) { errors.Add($"gap beside platform at {side}, {z:0.0}"); break; }
                }
                if (s.Head || o.Bare || (s.Toward != 0 ? !s.Exit(side) : o.Front != side && !o.Back)) continue;
                // Compare against the actual small walking area, independent
                // of the calculations used to generate the new strip.
                if (s.Mall != null && o.Front == side || s.Ahead != null && ModernStation.HouseOn(s, side)) continue;      // the square before a building of a plugin is farther out
                var local = new Walkways(s, o.Front, o.Back, o.Depth);
                var square = local.Squares[(side == o.Front ? 0 : 1) + (s.Toward != 0 ? 1 : 0)];
                for (int i = 0; i < 2; i++)
                {
                    // A square at the last stair may project past the platform.
                    // The old square stays there, but the new strip must stop.
                    float reach = Walkways.LotWidth * 4f - .3f;
                    float z = s.Gate ? (i == 0 ? -reach : reach) :
                        s.Over != null ? (i == 0 ? Over.SquareZ(s.Floor, s.Over.Street) - reach : Over.FootZ(s.Floor, s.Over.Street) + .1f) :
                        (i == 0 ? Walkways.SquareZ0(s.Elevated, s.Extra) + .3f : Walkways.SquareZ1(s.Elevated, s.Extra) - .3f);
                    if (z <= s.Z0 + .1f || z >= s.Z1 - .1f) continue;
                    var towardRoad = Vector3.Normalize(square[3 - i] - square[i]);
                    Vector3 Probe(float d) => w.OnLot(local.ToMap(square[3 - i] + d * towardRoad));
                    if (!Paved(Probe(-.12f)) || Paved(Probe(.12f))) errors.Add($"frontage depth differs from entrance at {o.At} side {side} corner {i} from {s.Z0} to {s.Z1}, in {Paved(Probe(-.12f))} out {Paved(Probe(.12f))}");
                }
            }
        }
        foreach (var o in shape.Sections) if (o.Spec.Ahead != null) expected += (ModernStation.HouseOn(o.Spec, 1) ? 1 : 0) + (ModernStation.HouseOn(o.Spec, -1) ? 1 : 0);
        if (strips.Count != expected) errors.Add("unexpected number of paved sides");
    }

    // A street 3 m behind the outer edge, and for a station over a road one 4 m inside the inner edge: the paving ends under their edges.
    static void Streets(List<Vector3[]> strips, List<Walkways.Facing> facing, List<string> errors)
    {
        for (int k = 0; k < strips.Count; k++)
        {
            var strip = strips[k]; var f = facing[k]; int n = strip.Length;
            var rows = new List<(Vector3 Near, Vector3 Far)>();
            if (f == Walkways.Facing.End) { rows.Add((strip[0], strip[1])); rows.Add((strip[3], strip[2])); }
            else for (int i = 0; i < n / 2; i++) rows.Add(f is Walkways.Facing.Left or Walkways.Facing.LeftOver ? (strip[n - 1 - i], strip[i]) : (strip[i], strip[n - 1 - i]));
            float Edge(Vector3 p, Func<(Vector3 Near, Vector3 Far), (Vector3 On, Vector3 Way)> at)
            {
                // metres before the line through the points "On", seen along "Way"
                float best = float.MaxValue, value = 0f;
                for (int i = 0; i + 1 < rows.Count; i++)
                {
                    var (a, wa) = at(rows[i]); var (b, _) = at(rows[i + 1]); Vector3 d = b - a; float t = Math.Clamp(Vector3.Dot(p - a, d) / d.LengthSquared(), 0f, 1f); Vector3 q = a + d * t; float l = Vector3.Distance(p, q);
                    if (l < best) { best = l; value = Vector3.Dot(p - q, wa) >= 0f ? -l : l; }
                }
                return value;
            }
            (Vector3, Vector3) Out((Vector3 Near, Vector3 Far) r) { var w = Vector3.Normalize(r.Far - r.Near); return (r.Far + w * 3f, w); }
            (Vector3, Vector3) In((Vector3 Near, Vector3 Far) r) { var w = Vector3.Normalize(r.Near - r.Far); return (r.Near + w * 4f, w); }
            bool over = f is Walkways.Facing.LeftOver or Walkways.Facing.RightOver;
            float Area(Vector3[] q) { float a = 0f; for (int i = 0; i < q.Length; i++) { var p = q[i]; var m = q[(i + 1) % q.Length]; a += p.X * m.Z - m.X * p.Z; } return a / 2f; }
            float Away(Vector3 p) => MathF.Min(Edge(p, Out), over ? Edge(p, In) : float.MaxValue);
            var grown = Walkways.ToStreets(strip, f, Away, _ => 0f, _ => true);
            if (FreeCheck.Crosses(grown)) errors.Add("the paving up to a street crosses itself");
            if (Area(grown) * Area(strip) <= 0f) errors.Add("the paving up to a street is turned over");
            float length = 0f; for (int i = 0; i + 1 < rows.Count; i++) length += Vector3.Distance((rows[i].Near + rows[i].Far) / 2f, (rows[i + 1].Near + rows[i + 1].Far) / 2f);
            float more = (MathF.Abs(Area(grown)) - MathF.Abs(Area(strip))) / length, wanted = 3.3f + (over ? 4.3f : 0f);
            if (MathF.Abs(more - wanted) > 0.5f) errors.Add($"{more:0.00} m of paving up to the streets instead of {wanted:0.0} ({f})");
            // nothing changes without a street, with one too far away, over a step or into a building
            foreach (var (what, same) in new[] { ("no street", Walkways.ToStreets(strip, f, _ => float.MaxValue, _ => 0f, _ => true)), ("a building", Walkways.ToStreets(strip, f, Away, _ => 0f, _ => false)), ("a step", Walkways.ToStreets(strip, f, Away, p => Away(p) < 1.5f ? 2f : 0f, _ => true)) })
                if (MathF.Abs(MathF.Abs(Area(same)) - MathF.Abs(Area(strip))) > 0.05f) errors.Add("paved in spite of " + what);
        }
    }

    public static void Records(string folder)
    {
        int total = 0, failed = 0;
        foreach (string file in Directory.GetFiles(folder, "*.txt"))
        {
            var shape = StationShape.Parse(File.ReadAllText(file));
            if (!shape.Works) continue;
            var errors = new List<string>();
            Check(shape, new Walkways(shape), errors);
            total++;
            if (errors.Count == 0) continue;
            failed++;
            Console.WriteLine($"FAIL {shape.Name}: {string.Join(", ", errors.Distinct())}");
        }
        Console.WriteLine($"Frontage: {total - failed}/{total} stations passed");
        if (failed != 0 || total == 0) Environment.ExitCode = 1;
    }
}
