using System;
using System.IO;
using System.Linq;

namespace StationStudio.Preview;

/// <summary>"narrow &lt;folder of records&gt;": how wide the islands of the recorded stations are along them, where that changes.</summary>
static class NarrowCheck
{
    public static void Run(string folder)
    {
        foreach (string f in Directory.GetFiles(folder, "*.txt"))
        {
            StationShape s; try { s = StationShape.Parse(File.ReadAllText(f)); } catch (Exception) { continue; }
            if (s.Plan.Spread == null) continue; float a = s.Spec.Track.Z0, c = s.Sections.Max(o => o.Spec.Z1 + (o.At - s.At));
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                if (!p.Island) continue; var wide = Enumerable.Range(0, 41).Select(i => a + (c - a) * i / 40f).Select(z => p.Width + s.Plan.Stray(p.X1, z) - s.Plan.Stray(p.X0, z)).ToArray();
                Console.WriteLine($"{Path.GetFileNameWithoutExtension(f)[19..]} {c - a,5:0} m, look {s.Template}, floor {s.Floor,5:0.0}, island {p.Width:0.0}: " + string.Join(" ", wide.Where((_, i) => i % 2 == 0).Select(w => w.ToString("0.0"))));
            }
        }
    }
}
