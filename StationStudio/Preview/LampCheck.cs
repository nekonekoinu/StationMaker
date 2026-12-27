using System;
using System.Linq;
using System.Numerics;
using StationStudio;

/// <summary>"glare": how near a ceiling is to a lamp whose cone of light it is in. Under a metre it is white at night.</summary>
static class LampCheck
{
    static readonly float Extra = float.Parse(Environment.GetEnvironmentVariable("EXTRA") ?? "0", System.Globalization.CultureInfo.InvariantCulture);
    public static void Run()
    {
        foreach (Recipe look in Recipe.All) foreach (float floor in new[] { StationSpec.UsualFloor, -10f })
            {
                var m = ModernStation.Build(new StationSpec { Look = look, Floor = floor, Length = 160 + Extra * 2, Extra = Extra }); int bad = 0; float least = 99; Vector3 where = default;
                foreach (var l in m.Lamps)
                {
                    float near = 99; string what = "";
                    for (int t = 0; t < m.Triangles; t++)
                    {
                        if (m.V[t * 3].N.Y > -.3f || m.M[t] == Mat.LedWarm || m.M[t] == Mat.LedWhite || m.M[t] == Mat.LedSoft) continue; Vector3 a = m.V[t * 3].P, b = m.V[t * 3 + 1].P, c = m.V[t * 3 + 2].P; if (Vector3.Cross(b - a, c - a).Length() < .8f) continue;
                        if (MathF.Min(a.X, MathF.Min(b.X, c.X)) > l.P.X + 2 || MathF.Max(a.X, MathF.Max(b.X, c.X)) < l.P.X - 2 || MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) > l.P.Z + 2 || MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) < l.P.Z - 2) continue;
                        for (int k = 0; k <= 10; k++) for (int j = 0; j <= 10 - k; j++) { Vector3 p = a + (b - a) * (k / 10f) + (c - a) * (j / 10f), d = p - l.P; float r = d.Length(); if (-d.Y > r * MathF.Cos(80 * MathF.PI / 180) && r < near && Vector3.Dot(m.V[t * 3].N, d) < 0) { near = r; what = $"{m.M[t]} facing {m.V[t * 3].N.Y:0.00}, {d.X:0.00} {d.Y:0.00} {d.Z:0.00} from it"; } }
                    }
                    if (near < 1f) { bad++; string at = $"   {l.Power:0.0} at {l.P.X:0.0} {l.P.Y:0.0} {MathF.Abs(l.P.Z):0.0}: {near:0.00} m to {what}"; if (Environment.GetEnvironmentVariable("ALL") == look.Id) Console.WriteLine(at); } if (near < least) { least = near; where = l.P; }
                }
                Console.WriteLine($"{look.Id} {(floor < 0 ? "elevated" : "ground")}: {m.Lamps.Count} lamps, {bad} with a ceiling less than 1 m away in their light, nearest {least:0.00} m at {where}");
            }
    }
}
