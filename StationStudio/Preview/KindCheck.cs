using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio.Preview;

/// <summary>Tracks laid as one net: names that must be read back as they were written, what they are put together from, and the bed between them.</summary>
static class KindCheck
{
    public static int Run(string[] geometry)
    {
        int bad = 0, n = 0; void Must(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAIL " + what); } }
        // names that are in saves: they may never change
        foreach (var (kind, name) in new[] {
            (new TrackKind(false, TrackKind.WaysOf(4, TrackKind.Halves), new[] { 40, 40, 40 }), "StationDisplay Track train b 4.0 b 4.0 a 4.0 a"),
            (new TrackKind(false, TrackKind.WaysOf(4, TrackKind.Turns), new[] { 40, 105, 40 }), "StationDisplay Track train b 4.0 a 10.5 b 4.0 a"),
            (new TrackKind(true, TrackKind.WaysOf(3, TrackKind.Halves), new[] { 96, 200 }), "StationDisplay Track subway b 9.6 t 20.0 a") })
        { Must(kind.Name == name, kind.Name + " is not " + name); Must(kind.Equals(TrackKind.Read(name)), "not read back: " + name); }
        foreach (string s in new[] { null, "", "StationDisplay Track ", "StationDisplay Track train", "StationDisplay Track train a", "StationDisplay Track train a 4.0", "StationDisplay Track train a 4 a", "StationDisplay Track train a 04.0 a", "StationDisplay Track train a 3.9 a", "StationDisplay Track train a 20.1 a",
            "StationDisplay Track train a 4,0 a", "StationDisplay Track train a 4.05 a", "StationDisplay Track train x 4.0 a", "StationDisplay Track tram a 4.0 a", "StationDisplay Track train a 20.0 a 20.0 a 20.0 a 4.0 a", "StationDisplay Track train a 4.0 a v200", "StationDisplay Track train a 99999999999999999999999999999999.0 a", "StationDisplay Shape 1234" }) Must(TrackKind.Read(s) == null, "should not be read: " + s);
        var rnd = new Random(5);
        for (int k = 0; k < 20000; k++)
        {
            int c = rnd.Next(2, 7); var g = Enumerable.Range(0, c - 1).Select(_ => rnd.Next(2) == 0 ? 40 : rnd.Next(40, 201)).ToArray(); if (g.Sum() > TrackKind.Widest) continue;
            var t = new TrackKind(rnd.Next(2) == 0, Enumerable.Range(0, c).Select(_ => (TrackWay)rnd.Next(3)).ToArray(), g);
            Must(t.Equals(TrackKind.Read(t.Name)), t.Name);
            var parts = t.Parts(); Must(parts.Count(p => p.Middle) == 1, "one middle: " + t.Name); Must(parts.Count(p => p.Track) == c, "tracks: " + t.Name);
            Must(parts.Sum(p => p.Wide) == t.Width + 40, "as wide as it is: " + t.Name); Must(parts.All(p => p.Track || p.Middle || p.Wide > 0), "nothing without width: " + t.Name);
            float at = 0; var middles = new List<float>(); foreach (var p in parts) { if (p.Track) middles.Add(at + p.Wide / 2f); at += p.Wide; } for (int i = 0; i < g.Length; i++) Must(Math.Abs(middles[i + 1] - middles[i] - g[i]) < .01f, "distances: " + t.Name);
            var u = t; for (int i = 0; i < 6; i++) { int w = rnd.Next(5); u = w == 0 ? u.WithCount(rnd.Next(0, 9)) : w == 1 ? u.WithGap(rnd.Next(-1, 6), rnd.Next(0, 300)) : w == 2 ? u.Turn(rnd.Next(-1, 7)) : w == 3 ? u.WithWays(rnd.Next(4)) : u.As(rnd.Next(2) == 0); Must(u.Equals(TrackKind.Read(u.Name)), "after a change: " + u.Name); }
            var (sw, sg) = t.Seen(true); Must(Enumerable.Reverse(sw).SequenceEqual(t.Ways) && Enumerable.Reverse(sg).SequenceEqual(t.Gaps), "seen: " + t.Name);
        }
        for (int c = 2; c <= 6; c++) for (int p = 0; p < 4; p++) { var t = new TrackKind(false, TrackKind.WaysOf(c, p), Enumerable.Repeat(40, c - 1).ToArray()); Must(t.WithWays(p).Equals(t) && (t.Pattern == p || c == 2 && p == TrackKind.Turns), $"pattern {p} of {c}: {t.Name}"); }

        // the bed: geometry written by geo.py: bed, bed of a branch, underside, underside of a branch
        if (geometry.Length == 3)
        {
            StripMesh bed = Load(geometry[0]), under = Load(geometry[1]), underMiddle = Load(geometry[2]);
            foreach (float w in new[] { .1f, 1, 2.5f, 4, 6, 6.9f, 7, 9.6f, 12, 16 })
                foreach (var (what, m, y, full) in new[] { ("bed", StripMesh.Widen(bed, null, w), -.2f, 64f), ("underside", StripMesh.Widen(under, null, w), -2.5f, 64f), ("underside of a branch", StripMesh.Widen(under, underMiddle, w), -2.5f, 32f) })
                {
                    var (a, b) = m.Box(); Must(Math.Abs(a.X + w / 2) < .002f && Math.Abs(b.X - w / 2) < .002f, $"{what} {w} m: from {a.X} to {b.X}"); Must(Math.Abs(a.Y - y) < .01f && Math.Abs(b.Y - y) < .01f, $"{what} {w} m: height {a.Y} to {b.Y}");
                    Must(m.Facing(), $"{what} {w} m: turned the wrong way"); if (what != "underside of a branch") Must(Math.Abs(m.Area() - w * full) < .05f * w, $"{what} {w} m: {m.Area()} m2");
                    if (what == "underside of a branch") { float half = 0; for (int i = 0; i < m.Index.Length; i += 3) { Vector3 q0 = m.P[m.Index[i]], q1 = m.P[m.Index[i + 1]], q2 = m.P[m.Index[i + 2]]; if (Math.Min(q0.Z, Math.Min(q1.Z, q2.Z)) >= -.01f) half += Vector3.Cross(q1 - q0, q2 - q0).Length() / 2; } Must(Math.Abs(half - w * 32) < .05f * w, $"{what} {w} m: {half} m2 of {w * 32}"); Must(m.P.Any(v => Math.Abs(v.X) < .001f), "nothing in the middle"); }
                }
        }
        Console.WriteLine($"tracks laid as one: {n - bad}/{n}"); return bad == 0 ? 0 : 1;
    }

    static StripMesh Load(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file)); if (r.ReadInt32() != 1) throw new Exception("one mesh only"); int v = r.ReadInt32(), i = r.ReadInt32();
        var m = new StripMesh { P = new Vector3[v], N = new Vector3[v], T = new Vector4[v], UV = new Vector2[v], Index = new int[i] };
        for (int k = 0; k < v; k++) { m.P[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); m.N[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); m.UV[k] = new Vector2(r.ReadSingle(), r.ReadSingle()); m.T[k] = new Vector4(1, 0, 0, 1); }
        for (int k = 0; k < i; k++) m.Index[k] = r.ReadInt32(); return m;
    }
}
