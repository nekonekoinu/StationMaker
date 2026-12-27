using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace StationStudio.Preview;

/// <summary>"sample folder": writes the usual look as models (.glb) for a plugin, see ModernStation.Sample.</summary>
static class SampleModels
{
    // only what a program like Blender shows; a station uses its own materials of these names. Linear, from "plugin colors".
    static float[] Show(Mat m) => m switch
    {
        Mat.Wood => new[] { .41f, .25f, .11f, 1f }, Mat.RoofMetal => new[] { .09f, .11f, .13f, 1f }, Mat.SteelWhite => new[] { .5f, .51f, .5f, 1f }, Mat.SteelDark => new[] { .02f, .025f, .03f, 1f }, Mat.Alu => new[] { .36f, .37f, .38f, 1f },
        Mat.Stainless => new[] { .38f, .39f, .39f, 1f }, Mat.SeatShell => new[] { .01f, .075f, .12f, 1f }, Mat.Glass => new[] { .6f, .7f, .7f, .3f }, Mat.LedWarm => new[] { 1f, .85f, .6f, 1f }, Mat.LedWhite => new[] { 1f, 1f, 1f, 1f }, _ => throw new Exception($"{m} is not for the models of a plugin")
    };

    public static void Run(string folder)
    {
        Directory.CreateDirectory(folder); string[] level = { "", "-middle", "-far" };      // only the finest are kept: the others would still show the old shape when somebody changes one; Station Maker makes them itself
        for (int l = 0; l < 1; l++) foreach (var (name, m) in ModernStation.Sample(l))
        {
            if (m.M.Count == 0) { Console.WriteLine($"{name}{level[l]}: nothing"); continue; }
            string file = Path.Combine(folder, name + level[l] + ".glb"); Save(file, name, m); Vector3 lo = m.V.Aggregate(new Vector3(9e9f), (a, v) => Vector3.Min(a, v.P)), hi = m.V.Aggregate(new Vector3(-9e9f), (a, v) => Vector3.Max(a, v.P));
            Console.WriteLine(FormattableString.Invariant($"{name + level[l],-22} {m.Triangles,5} triangles, X {lo.X:0.00} to {hi.X:0.00}, Y {lo.Z:0.00} to {hi.Z:0.00}, Z {lo.Y:0.00} to {hi.Y:0.00}, {string.Join(" ", m.M.Distinct().OrderBy(x => x))}, {new FileInfo(file).Length / 1024} KB"));
        }
    }

    static void Save(string file, string name, Mesh m)
    {
        var bin = new MemoryStream(); var w = new BinaryWriter(bin); var views = new List<string>(); var acc = new List<string>(); var prims = new List<string>(); var mats = new List<string>(); string F(float v) => MathF.Round(v, 5).ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture);
        int Put(string kind, int comp, int count, string more, Action write) { while (bin.Length % 4 != 0) w.Write((byte)0); w.Flush(); long at = bin.Length; write(); w.Flush(); views.Add($"{{\"buffer\":0,\"byteOffset\":{at},\"byteLength\":{bin.Length - at}}}"); acc.Add($"{{\"bufferView\":{views.Count - 1},\"componentType\":{comp},\"count\":{count},\"type\":\"{kind}\"{more}}}"); return acc.Count - 1; }
        foreach (var g in Enumerable.Range(0, m.M.Count).GroupBy(t => m.M[t]).OrderBy(g => g.Key))
        {
            var seen = new Dictionary<(Vector3, Vector3, Vector2), int>(); var v = new List<(Vector3 P, Vector3 N, Vector2 UV)>(); var ix = new List<int>(); Vector3 R(Vector3 p) => new(MathF.Round(p.X, 5), MathF.Round(p.Y, 5), MathF.Round(p.Z, 5));
            foreach (int t in g) foreach (int k in new[] { 0, 2, 1 })       // the track runs towards -z in a .glb: the other way round when seen in a mirror
            {
                Vtx q = m.V[t * 3 + k]; var e = (R(new Vector3(q.P.X, q.P.Y, -q.P.Z)), R(new Vector3(q.N.X, q.N.Y, -q.N.Z)), new Vector2(MathF.Round(q.UV.X, 4), MathF.Round(1f - q.UV.Y, 4))); if (!seen.TryGetValue(e, out int i)) { seen[e] = i = v.Count; v.Add(e); } ix.Add(i);
            }
            Vector3 lo = v.Aggregate(new Vector3(9e9f), (a, q) => Vector3.Min(a, q.P)), hi = v.Aggregate(new Vector3(-9e9f), (a, q) => Vector3.Max(a, q.P));
            int p = Put("VEC3", 5126, v.Count, $",\"min\":[{F(lo.X)},{F(lo.Y)},{F(lo.Z)}],\"max\":[{F(hi.X)},{F(hi.Y)},{F(hi.Z)}]", () => { foreach (var q in v) { w.Write(q.P.X); w.Write(q.P.Y); w.Write(q.P.Z); } }), n = Put("VEC3", 5126, v.Count, "", () => { foreach (var q in v) { w.Write(q.N.X); w.Write(q.N.Y); w.Write(q.N.Z); } }), u = Put("VEC2", 5126, v.Count, "", () => { foreach (var q in v) { w.Write(q.UV.X); w.Write(q.UV.Y); } });
            int j = Put("SCALAR", 5123, ix.Count, "", () => { foreach (int i in ix) w.Write((ushort)i); }); prims.Add($"{{\"attributes\":{{\"POSITION\":{p},\"NORMAL\":{n},\"TEXCOORD_0\":{u}}},\"indices\":{j},\"material\":{mats.Count}}}");
            float[] c = Show(g.Key); bool led = g.Key is Mat.LedWarm or Mat.LedWhite; mats.Add($"{{\"name\":\"{g.Key}\",\"pbrMetallicRoughness\":{{\"baseColorFactor\":[{string.Join(",", c.Select(F))}],\"metallicFactor\":0,\"roughnessFactor\":0.6}}{(g.Key == Mat.Glass ? ",\"alphaMode\":\"BLEND\"" : "")}{(led ? $",\"emissiveFactor\":[{F(c[0])},{F(c[1])},{F(c[2])}]" : "")}}}");
        }
        while (bin.Length % 4 != 0) w.Write((byte)0); w.Flush();
        string json = $"{{\"asset\":{{\"version\":\"2.0\",\"generator\":\"Station Maker\"}},\"scene\":0,\"scenes\":[{{\"nodes\":[0]}}],\"nodes\":[{{\"name\":\"{name}\",\"mesh\":0}}],\"meshes\":[{{\"name\":\"{name}\",\"primitives\":[{string.Join(",", prims)}]}}],\"materials\":[{string.Join(",", mats)}],\"accessors\":[{string.Join(",", acc)}],\"bufferViews\":[{string.Join(",", views)}],\"buffers\":[{{\"byteLength\":{bin.Length}}}]}}";
        while (json.Length % 4 != 0) json += " "; using var o = new BinaryWriter(File.Create(file)); o.Write(0x46546C67); o.Write(2); o.Write((int)(28 + json.Length + bin.Length)); o.Write(json.Length); o.Write(0x4E4F534A); o.Write(Encoding.ASCII.GetBytes(json)); o.Write((int)bin.Length); o.Write(0x004E4942); o.Write(bin.ToArray());
    }
}
