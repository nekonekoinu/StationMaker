using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio.Preview;

/// <summary>Escalators: every stair between hall and platforms has one, its steps come out of the floor and go back into it, and there is room over them.</summary>
static class BeltCheck
{
    public static void Run(StationShape shape, Mesh still, List<string> e)
    {
        int want = shape.Sections.Sum(s => s.Gate || s.Spec.Head || s.Elevated && shape.Inside && s.Spec.Rising == null ? 0 : s.Plan.Platforms.Length * 2) + (shape.Cross?.Stairs.Length ?? 0); var bent = shape.Plan.Spread ?? shape.Cross?.Lower.Plan.Spread;
        if (ModernStation.CanMove(shape) != (want > 0)) e.Add("CanMove"); if (still.Belts.Count != want && !(bent != null && still.Belts.Count >= want / 2)) { e.Add($"{still.Belts.Count} escalators, not {want}"); return; }
        foreach (Belt b in still.Belts)
        {
            Vector3 lo = b.Middle.Aggregate(Vector3.Min) - new Vector3(1, .1f, 1), hi = b.Middle.Aggregate(Vector3.Max) + new Vector3(1, 3, 1);
            var near = Enumerable.Range(0, still.Triangles).Where(k => { Vector3 p = still.V[k * 3].P, q = still.V[k * 3 + 1].P, r = still.V[k * 3 + 2].P, a = Vector3.Min(p, Vector3.Min(q, r)), c = Vector3.Max(p, Vector3.Max(q, r)); return c.X > lo.X && a.X < hi.X && c.Z > lo.Z && a.Z < hi.Z && c.Y > lo.Y && a.Y < hi.Y; }).ToArray();
            float Over(Vector3 p, out Mat what)
            {
                float best = 99; what = default;
                foreach (int k in near)
                {
                    Vector3 a = still.V[k * 3].P - p, c = still.V[k * 3 + 1].P - p, d = still.V[k * 3 + 2].P - p; float s0 = a.X * c.Z - a.Z * c.X, s1 = c.X * d.Z - c.Z * d.X, s2 = d.X * a.Z - d.Z * a.X, sum = s0 + s1 + s2;
                    if (MathF.Abs(sum) < 1e-6f || !(s0 >= 0 && s1 >= 0 && s2 >= 0 || s0 <= 0 && s1 <= 0 && s2 <= 0)) continue; float y = (a.Y * s1 + c.Y * s2 + d.Y * s0) / sum; if (y > .0005f && y < best) { best = y; what = still.M[k]; }
                }
                return best;
            }
            if (b.Steps < 8) e.Add($"an escalator of {b.Steps} steps"); float drop = 0;
            foreach (float moved in new[] { 0f, .25f, .5f, .75f, 1f })
                for (int k = 0; k < b.Steps; k++)
                {
                    b.Step(k, moved, out var mid, out var side, out var ahead); if (!float.IsFinite(mid.X + side.X + ahead.X) || MathF.Abs(side.Length() - .4f) > (bent == null ? .06f : .12f) || MathF.Abs(ahead.Length() - .2f) > .001f) { e.Add($"step {k} of {b.Steps} out of shape: {side.Length():0.000} {ahead.Length():0.000} {mid}"); return; }
                    bool first = k == 0 && moved == (b.Back ? 1 : 0), last = k == b.Steps - 1 && moved == (b.Back ? 0 : 1);
                    if (first || last) { foreach (float t in new[] { -.95f, 0f, .95f }) { float h = Over(mid + ahead * t, out Mat m); if (h > .08f) e.Add($"a step is seen where it {(first ? "begins" : "ends")}: {h:0.00} m under {m}"); } continue; }
                    if (k > 2 && k < b.Steps - 3) foreach (float x in new[] { -.8f, 0f, .8f }) { float h = Over(mid + side * x + new Vector3(0, .14f, 0), out Mat m); if (h < 2.0f) e.Add($"only {h:0.0} m over an escalator, {m} at {mid + side * x}"); }
                    if (k > 0) { b.Step(k - 1, moved, out var before, out _, out _); drop = MathF.Max(drop, MathF.Abs(before.Y - mid.Y)); }
                }
            if (drop > Belt.Front - .02f) e.Add($"gaps between the steps ({drop:0.00} m)");
        }
    }
}
