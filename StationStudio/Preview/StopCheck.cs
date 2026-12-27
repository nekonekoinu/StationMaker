using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

/// <summary>Stations whose trains stop somewhere else than halfway along (Dress.Stop): nothing but the stops differs from the same station without that, and passengers get to them.</summary>
static class StopCheck
{
    public static int Run(string[] folders)
    {
        var files = folders.SelectMany(f => Directory.GetFiles(f, "*.txt")).ToArray(); int done = 0, left = 0, bad = 0, refused = 0, old = 0; object one = new(); float farthest = 0f;
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 12 }, file =>
        {
            string text = File.ReadAllText(file).Replace("\r\n", "\n"); StationShape was; try { was = StationShape.Parse(text); } catch (Exception x) { lock (one) { Console.WriteLine($"{Path.GetFileName(file)}: {x.Message}"); left++; } return; }
            // written by versions that had no such line; what is built now is written in the newer way
            if (text.StartsWith("StationShape 1\n") || text.StartsWith("StationShape 2\n") || text.StartsWith("StationShape 3\n")) { lock (one) old++; return; }
            if (!was.Works || was.Guest != null || was.Cross != null) { lock (one) left++; if (was.Works) Refused(was, text, 10f); return; }
            void Refused(StationShape s, string of, float by) { try { With(of, by); lock (one) { bad++; Console.WriteLine($"{Path.GetFileName(file)}: {by} was taken"); } } catch (Exception) { lock (one) refused++; } }
            float half = was.Line.Length / 2f, most = half - StationShape.LeastFromStop - 0.1f; var track = was.Track.ToList(); string before = Trouble(was, track);
            Refused(was, text, MathF.Ceiling(half));
            foreach (float by in new[] { 0.1f, -4f, 7.3f, -21.3f, 23.6f, -45f, 60f, most, -most }.Where(v => MathF.Abs(v) <= most).Select(v => MathF.Round(v * 10f) / 10f).Distinct())
            {
                var e = new List<string>(); try
                {
                    StationShape now = With(text, by); if (now.Name == was.Name) e.Add("the same name"); if (StationShape.Parse(now.ToText()).Name != now.Name || now.Dress.Stop != by) e.Add("not the same when read again");
                    string after = Trouble(now, track); if (after != before) e.Add(after + (before == "" ? "" : " (before: " + before + ")"));
                    var a = new Walkways(was); var b = new Walkways(now); if (a.Stops.Count != b.Stops.Count) e.Add("not as many stops"); if (Rest(a) != Rest(b)) e.Add("more than the stops has changed");
                    var plain = new Survey(was.Line); for (int i = 0; i < Math.Min(a.Stops.Count, b.Stops.Count); i++)
                    {
                        if (!plain.Locate(a.ToMap(a.Stops[i].P), out _, out _, out float z0) || !plain.Locate(b.ToMap(b.Stops[i].P), out _, out _, out float z1)) { e.Add("a stop off the station"); continue; }
                        // in a station of several parts it keeps 4 m from where one ends
                        float off = MathF.Abs(z1 - z0 - by); if (off > (was.Sections.Count > 1 ? 8.5f : 0.6f)) e.Add($"a stop moved {z1 - z0:0.0} m"); lock (one) farthest = MathF.Max(farthest, off);
                        if (b.Waiting.Count(w => FreeCheck.Inside(w, b.Stops[i].P)) != 1) e.Add("a stop is in no area or in two");
                    }
                }
                catch (Exception x) { e.Add(x.GetType().Name + " " + x.Message); }
                lock (one) { done++; if (e.Count > 0) { bad++; Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)} {by}: {string.Join("; ", e.Distinct().Take(3))}"); } }
            }
        });
        Console.WriteLine($"stops: {done - bad}/{done} fine, {files.Length} records, {old} of the oldest kinds, {left} left out, {refused} refused as they should be, a stop at most {farthest:0.00} m from where it was asked for"); return bad == 0 ? 0 : 1;
    }

    static string Trouble(StationShape s, List<Vector3> track) { float gap = 0, lane = 0, step = 0; return FreeCheck.Ways(s, track, ref gap, ref lane, ref step); }

    static string Rest(Walkways w)
    {
        var t = new System.Text.StringBuilder(); foreach (var q in w.Ways) t.Append(q.A).Append(q.B).Append(q.C).Append(q.D).Append(q.From).Append('/').Append(q.To); foreach (var a in w.Waiting.Concat(w.Squares).Concat(w.Kerbs)) foreach (var v in a) t.Append(v);
        foreach (var d in w.Doors) t.Append(d.P).Append(d.Heading); return t.ToString();
    }

    /// <summary>The same record with the word in it.</summary>
    static StationShape With(string text, float by)
    {
        string word = "stops:" + by.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); var lines = text.Split('\n').ToList(); int at = lines.FindIndex(l => l.StartsWith("dress "));
        if (at >= 0) { lines[at] += " " + word; return StationShape.Parse(string.Join("\n", lines)); }
        // where a record without that line would have it is for the program to know: made from its parts by the one that writes it
        for (int i = 2; i < lines.Count; i++) { var tried = new List<string>(lines); tried.Insert(i, "dress " + word); try { StationShape s = StationShape.Parse(string.Join("\n", tried)); if (s.Dress?.Stop == by) return s; } catch (Exception) { } }
        throw new InvalidDataException("no place for it");
    }
}
