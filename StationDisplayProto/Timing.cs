using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace StationDisplayProto
{
    /// <summary>What the menu costs while a station is looked at, by its parts: one line in the log when the tool is put away.</summary>
    internal static class Timing
    {
        private sealed class Part { public long Ticks, Most; public int Times; }
        private static readonly Dictionary<string, Part> s_Parts = new Dictionary<string, Part>();
        private static int s_Frames;

        public readonly struct Span : IDisposable
        {
            private readonly string m_Name;
            private readonly long m_From;
            public Span(string name) { m_Name = name; m_From = Stopwatch.GetTimestamp(); }
            public void Dispose()
            {
                long took = Stopwatch.GetTimestamp() - m_From;
                if (!s_Parts.TryGetValue(m_Name, out Part p)) s_Parts[m_Name] = p = new Part();
                p.Ticks += took; p.Times++; p.Most = Math.Max(p.Most, took);
            }
        }

        public static Span Of(string name) => new Span(name);
        public static void Frame() => s_Frames++;

        /// <summary>Milliseconds per frame, the longest, and how often.</summary>
        public static string Take()
        {
            string r = s_Frames < 60 ? null : $"{s_Frames} frames; ms per frame (longest, times): " + string.Join(", ", s_Parts.OrderByDescending(p => p.Value.Ticks).Select(p => FormattableString.Invariant($"{p.Key} {Ms(p.Value.Ticks) / s_Frames:0.00} ({Ms(p.Value.Most):0.0}, {p.Value.Times})")));
            s_Parts.Clear();
            s_Frames = 0;
            return r;
        }

        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    }
}
