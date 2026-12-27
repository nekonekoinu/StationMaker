using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Reads the picture prints.py has drawn: beside this program, one folder further up, or where PRINTS says. Without it these things are grey.</summary>
static class PrintArt
{
    public static string File_ { get { if (Environment.GetEnvironmentVariable("PRINTS") is string p) return p; foreach (string d in new[] { AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "..") }) { string f = Path.Combine(d, "prints.raw"); if (File.Exists(f)) return f; } return null; } }

    /// <summary>What it is made of, and how much of it shines.</summary>
    static readonly Lazy<(Tex Of, Tex Shine)?> s_Read = new(() =>
    {
        if (File_ is not string file) return null; const int w = Prints.Wide, h = Prints.High, n = w * h; byte[] r = File.ReadAllBytes(file); if (r.Length != n * 9) throw new Exception(file + ": size");
        var t = new Tex { W = w, H = h, SU = 1, SV = 1, Color = new Vector4[n], Nrm = new Vector4[n] }; var g = new Tex { W = w, H = h, SU = 1, SV = 1, Color = new Vector4[n], Nrm = new Vector4[n] };
        Parallel.For(0, n, i =>
        {
            t.Color[i] = new Vector4(Tex.Lin(r[i * 3] / 255f), Tex.Lin(r[i * 3 + 1] / 255f), Tex.Lin(r[i * 3 + 2] / 255f), Math.Clamp(1f - r[n * 6 + i] / 255f, .05f, 1f)); g.Color[i] = new Vector4(Tex.Lin(r[n * 3 + i * 3] / 255f), Tex.Lin(r[n * 3 + i * 3 + 1] / 255f), Tex.Lin(r[n * 3 + i * 3 + 2] / 255f), 0);
            t.Nrm[i] = new Vector4((sbyte)r[n * 7 + i * 2] / 80f, (sbyte)r[n * 7 + i * 2 + 1] / 80f, 0, 0);
        });
        return (t, g);
    });

    public static bool Here => s_Read.Value != null;
    /// <summary>glow: as bright as white shines.</summary>
    public static Material Make(float glow) => s_Read.Value is (Tex t, Tex g) ? new Material { T = t, Shine = g, Glow = new Vector3(glow) } : new Material { Base = new Vector3(.4f), Rough = .6f };
}
