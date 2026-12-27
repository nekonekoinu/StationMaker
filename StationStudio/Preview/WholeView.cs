using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using StationStudio;

/// <summary>WHOLE=file.bin[:quarters:height:beside:along]: a station of another maker, read by geo.py, laid along the example's track in place of ours; to see what bending does to it.</summary>
static class WholeView
{
    public static Whole.Body[] Read(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file)); var all = new Whole.Body[r.ReadInt32()];
        for (int i = 0; i < all.Length; i++)
        {
            var b = all[i] = new Whole.Body(); int v = r.ReadInt32(), n = r.ReadInt32(); Vector3 V() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            for (int k = 0; k < v; k++) b.V.Add(new Whole.Point { P = V(), N = V(), UV = new(r.ReadSingle(), r.ReadSingle()), T = new(1, 0, 0, 1) }); for (int k = 0; k < n; k++) b.I.Add(r.ReadInt32());
        }
        return all;
    }

    public static Whole.Seat Seat; public static Alignment Line;

    public static Mesh Make(string say, Alignment a)
    {
        var q = say.Split(new[] { (char)124 }); var f = q[1].Split(':').Select(float.Parse).ToArray(); Seat = new Whole.Seat((int)f[0], f[1], f[2], f[3]); Line = a; var m = new Mesh(); int before = 0, after = 0, k = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var b in Read(q[0]))
        {
            var r = Whole.Bend(b, Seat, a, MathF.Max(1.5f, a.Step)); before += b.I.Count / 3; after += r.I.Count / 3;
            for (int i = 0; i < r.I.Count; i += 3)
            {
                Whole.Point A = r.V[r.I[i]], B = r.V[r.I[i + 1]], C = r.V[r.I[i + 2]]; foreach (var p in new[] { A, B, C }) m.V.Add(new Vtx { P = p.P, N = p.N, UV = new(p.P.X, p.P.Z) });
                float up = A.N.Y; m.M.Add(k > 0 ? Mat.Glass : up > .3f && A.P.Y > 5 ? Mat.RoofMetal : up > .8f ? Mat.Paver : Mat.SteelWhite);
            }
            k++;
        }
        Console.WriteLine($"{before} triangles, {after} after cutting along a track with curves of {a.Radius:0} m, steps of {MathF.Max(1.5f, a.Step):0.0} m, {clock.ElapsedMilliseconds} ms"); return m;
    }
}
