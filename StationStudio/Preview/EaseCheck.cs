using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio.Preview;

/// <summary>Tracks whose curves do not fit where they meet: are such places laid anew, and real curves left alone?</summary>
static class EaseCheck
{
    static int s_Bad;
    static void Say(bool ok, string t) { if (!ok) s_Bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + t); }

    static Vector3 Side(Vector3 way, float x) { way.Y = 0; way = Vector3.Normalize(way); return new Vector3(way.Z, 0, -way.X) * x; }

    /// <summary>Two pieces of track of these curvatures: the second one turned by some degrees at the joint and moved aside.</summary>
    static List<Vector3> Two(float la, float lb, float ka, float kb, float degrees, float aside, Vector3 at, float ang)
    {
        var a = FreeCheck.Drive(la, _ => ka, _ => .004f, 40, at, ang); Vector3 way = a[^1] - a[^2]; float turn = MathF.Atan2(way.X, way.Z) + degrees * MathF.PI / 180f;
        a.AddRange(FreeCheck.Drive(lb, _ => kb, _ => .004f, 40, a[^1] + Side(way, aside), turn)); return a;
    }

    static float Tightest(List<Vector3> p) { var a = new Alignment(p); float k = 0; for (float z = a.Z0; z <= a.Z1; z += .5f) k = MathF.Max(k, MathF.Abs(a.Curvature(z))); return k < 1e-5f ? 99999 : 1 / k; }

    static void Case(string what, List<Vector3> p, float least, bool laid = true)
    {
        var q = new List<Vector3>(p); float before = Tightest(p); int n = Easing.Ease(q); float after = Tightest(q); bool same = n == 0 && q.SequenceEqual(p); float far = 0, gap = 0;
        for (int c = 4; c < q.Count; c += 4) gap = MathF.Max(gap, Vector3.Distance(q[c], q[c - 1]));
        var a = new Alignment(p); var s = new Survey(new Alignment(q)); for (float z = a.Z0 + 2; z < a.Z1 - 2; z += .5f) if (s.Locate(StationShape.ToMap(a, a.Map(new(0, 0, z))), out float x, out _, out _, 5)) far = MathF.Max(far, MathF.Abs(x));
        bool ok = laid ? n > 0 && after >= least * .99f : same; int parts = TrackRules.Places(new Alignment(q), new Alignment(q).Length).Count;
        Say(ok, $"{what}: radius {before:0} -> {after:0} m, {n} laid anew, at most {far:0.00} m aside, gap left {gap:0.000}, too tight at {parts} places");
    }

    public static void Run(string[] args)
    {
        var at = new Vector3(-3900, 513, -370);
        foreach (float ang in new[] { 0f, 1.1f, 3.05f })
        {
            foreach (float d in new[] { .5f, 1f, 2f, 3f, -3f, 4f }) Case($"straight, turned {d} degrees", Two(100, 90, 0, 0, d, 0, at, ang), 150);
            foreach (float d in new[] { 2f, -2f }) Case($"R400, turned {d} degrees", Two(100, 90, 1 / 400f, 1 / 400f, d, 0, at, ang), 150);
            foreach (float g in new[] { .1f, .5f, 1.75f, -3f }) Case($"R400, {g} m aside", Two(100, 90, 1 / 400f, 1 / 400f, 0, g, at, ang), 150);
            foreach (float g in new[] { 1.75f, -3f }) Case($"straight, {g} m aside", Two(100, 90, 0, 0, 0, g, at, ang), 150);
            Case("4 m from the end, 3 degrees", Two(180, 4, 0, 0, 3, 0, at, ang), 150); Case("12 m from the end, 3 degrees", Two(180, 12, 1 / 500f, 1 / 500f, 3, 0, at, ang), 150); Case("4 m from the start, 3 degrees", Two(4, 180, 0, 0, -3, 0, at, ang), 150);
            // the last metres bent hard, as when a node is pulled aside
            var hook = FreeCheck.Drive(190, _ => 1 / 600f, _ => 0, 45, at, ang); hook[^1] += Side(hook[^1] - hook[^2], .4f); hook[^2] = hook[^1] - Vector3.Normalize(hook[^2] - hook[^3]) * 2f; Case("a hook at the end", hook, 150);
            Case("straight", FreeCheck.Drive(200, _ => 0, _ => 0, 40, at, ang), 0, false); Case("R300", FreeCheck.Drive(200, _ => 1 / 300f, _ => 0, 40, at, ang), 0, false); Case("R160", FreeCheck.Drive(200, _ => 1 / 160f, _ => 0, 40, at, ang), 0, false); Case("R100", FreeCheck.Drive(200, _ => 1 / 100f, _ => 0, 40, at, ang), 0, false);
            Case("30 m of R100", FreeCheck.Drive(200, z => z > 80 && z < 110 ? 1 / 100f : 0, _ => 0, 40, at, ang), 0, false); Case("a corner of 12 degrees", Two(100, 90, 0, 0, 12, 0, at, ang), 0, false);
        }
        // six tracks laid as one, a net with a wider gap before the joint than behind it; the rails go over bit by bit
        foreach (float d in new[] { 0f, 1.5f }) foreach (float ang in new[] { .7f, 2.2f })
        {
            float[] left = { -10, -6, -2, 2, 11.9f, 15.9f }, right = { -12, -8, -4, 0, 9.2f, 13.2f }; const float shift = 1.95f;       // the first four go straight on
            for (int i = 0; i < 6; i++) { left[i] -= 2.95f; right[i] += 2f - 2.95f + 0f; }
            var way = Two(110, 90, 1 / 500f, 1 / 500f, d, 0, at, ang); var line = new Alignment(way); var lanes = new List<Survey.Lane>(); float joint = line.Z0 + 110;
            for (int i = 0; i < 6; i++) { float f(float z) { float t = Math.Clamp((z - joint) / 50f + .5f, 0, 1); return left[i] + (right[i] - left[i]) * t * t * (3 - 2 * t); } var b = StationShape.Beside(line, f, line.Z0, line.Z1, 6); for (int c = 0; c < b.Count; c += 4) lanes.Add(new() { A = b[c], B = b[c + 1], C = b[c + 2], D = b[c + 3], Id = i }); }
            // the curves the game keeps lie elsewhere before and behind the joint
            var curves = new List<Vector3>(); curves.AddRange(StationShape.Beside(line, 1.5f, line.Z0, joint)); curves.AddRange(StationShape.Beside(line, -shift + 1.5f, joint, line.Z1));
            foreach (bool ease in new[] { false, true })
            {
                var p = new List<Vector3>(curves); int n = ease ? Easing.Ease(p) : 0; var s = new Survey(new Alignment(p), lanes); var runs = s.Tracks(true, own: 16f); var c = p; var plan = s.Plan(runs, false, ref c); float r = plan == null ? 0 : Tightest(c);
                string t = $"six tracks, joint {shift} m aside, turned {d}: {(ease ? "laid anew" : "as they are")}: {runs.Count} tracks, {(plan == null ? "no plan" : $"{plan.Platforms.Length} platforms, radius {r:0}")}, lost at {s.Lost:0}"; if (ease) Say(runs.Count == 6 && plan != null && r >= 149, t); else Console.WriteLine("     " + t);
            }
        }
        Console.WriteLine(s_Bad == 0 ? "all fine" : s_Bad + " wrong"); Environment.ExitCode = s_Bad == 0 ? 0 : 1;
    }
}
