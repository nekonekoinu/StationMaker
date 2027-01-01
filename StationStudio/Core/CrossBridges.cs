using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Footbridges over the lower tracks, beside the gates there (CrossGates.cs): from these people come to all other platforms without the way
    /// through the hall. They look like that of a station on the ground, see FootBridge.cs; at most one on either side of the upper viaduct.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>In the frame of the lower station. Down: which way along the track its stairs go down.</summary>
        public readonly struct Span { public readonly float Z; public readonly int Down; public Span(float z, int down) { Z = MathF.Round(z * 2f) / 2f; Down = down; } }

        /// <summary>From the gates (their middle) to the open end of the platform's roof before the foot of the stairs, and to that behind the bridge.</summary>
        const float BeforeFoot = 5.5f, Behind = 5.6f;

        static bool Meet((float A, float C) p, (float A, float C) q) => p.A < q.C && p.C > q.A;

        void CheckBridges()
        {
            if (Kept.Bridges.Count == 0) return; StationSpec low = Lower.Spec; low.Under = this; if (Kept.Bridges.Count > 2 || Lower.Bridge != 0f || Lower.Plan.Platforms.Length < 2) throw new ArgumentException("cross: bridges");
            var on = Kept.Bridges.Select(o => ModernStation.BridgeStrip(low, o)).ToList(); if (on.Exists(p => p.A < low.Wait0 || p.C > low.Wait1) || on.Count > 1 && Meet(on[0], on[1])) throw new ArgumentException("cross: bridges");
        }

        /// <summary>The best places for footbridges beside the gates, none on a side of the viaduct where there are no gates or no room.</summary>
        public List<Span> BridgesFor()
        {
            var r = new List<Span>(); StationSpec low = Lower.Spec; low.Under = this; Layout plan = Lower.Plan; if (Lower.Bridge != 0f || plan.Platforms.Length < 2 || Kept.Gates.Count == 0) return r;
            // the upper station, then its stairs and the building, and where people come from the hall
            var no = new List<(float A, float C)>(); float x0 = plan.Platforms[0].X0 - 1f, x1 = plan.Platforms[plan.Platforms.Length - 1].X1 + 1f, a0 = float.MaxValue, a1 = float.MinValue;
            for (float z = low.Z0; z <= low.Z1; z += 0.5f) for (float x = x0; x <= x1; x += 1f) if (Crossing.On(_upper, _above, Low(x, 8f, z), 1f, out _)) { a0 = MathF.Min(a0, z); a1 = MathF.Max(a1, z); break; }
            if (a1 < a0) return r; no.Add((a0 - 0.5f, a1 + 0.5f)); float middle = (a0 + a1) / 2f;
            for (int k = 0; k < plan.Platforms.Length; k++) no.AddRange(ModernStation.StairsCover(low, k, true));
            foreach (Stair t in Stairs) { float a = t.Z(-1f), c = t.Z(t.Length + 1.5f); no.Add((MathF.Min(a, c), MathF.Max(a, c))); } if (Door != null) no.Add((Door.Gap0 - 2f, Door.Gap1 + 2f)); if (Around != null) no.Add((Around.Least - 0.6f, Around.Most + 0.6f)); if (AtBack is Rear back) foreach (RearDoor d in back.Doors) if (d.Wing == 0 && d.Open) no.Add((d.Z - 1.2f, d.Z + 1.2f));
            foreach (int end in new[] { -1, 1 })
            {
                var ours = Kept.Gates.Where(g => end * (g.Z - middle) > 0f).ToList(); if (ours.Count == 0) continue; float best = float.MaxValue; Span? found = null;
                for (float z = MathF.Ceiling(low.Wait0); z < low.Wait1; z += 0.5f) if (end * (z - middle) > 0f) foreach (int down in new[] { -end, end })
                    {
                        var o = new Span(z, down); var strip = ModernStation.BridgeStrip(low, o); if (strip.A < low.Wait0 + 0.5f || strip.C > low.Wait1 - 0.5f || no.Exists(p => Meet(p, strip))) continue; float before = down > 0 ? BeforeFoot : Behind, after = down > 0 ? Behind : BeforeFoot;
                        // "before": the gates lie beyond its end with the higher z
                        if (Kept.Gates.Exists(g => g.Z < strip.C + before && g.Z > strip.A - after)) continue; float foot = ModernStation.BridgeFoot(low, o), far = ours.Sum(g => MathF.Abs(g.Z - foot)); if (far < best - 0.01f) { best = far; found = o; }
                    }
                if (found != null) r.Add(found.Value);
            }
            return r;
        }

        string BridgesText() => Kept.Bridges.Count == 0 ? "" : " bridges " + string.Join(" ", Kept.Bridges.Select(o => string.Format(CultureInfo.InvariantCulture, "{0:0.#}:{1}", o.Z, o.Down > 0 ? "on" : "back")));

        static void ParseBridges(Record r, ref string[] w)
        {
            int at = Array.IndexOf(w, "bridges"); if (at < 0) return;
            foreach (string p in w.Skip(at + 1)) { string[] q = p.Split(':'); if (q.Length != 2 || q[1] != "on" && q[1] != "back" || !float.TryParse(q[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) throw new InvalidDataException("cross"); r.Bridges.Add(new Span(z, q[1] == "on" ? 1 : -1)); }
            w = w.Take(at).ToArray(); if (r.Bridges.Count == 0) throw new InvalidDataException("cross");
        }
    }

    public static partial class ModernStation
    {
        internal static float BridgeFoot(StationSpec s, Cross.Span o) => o.Z + o.Down * (BridgeHalf + BridgeRun(s));
        /// <summary>Where the roofs of the platforms leave room for it.</summary>
        public static (float A, float C) BridgeStrip(StationSpec s, Cross.Span o) { float a = o.Z - o.Down * (BridgeHalf + 0.7f), c = BridgeFoot(s, o) + o.Down * 1.5f; return (MathF.Min(a, c), MathF.Max(a, c)); }
    }
}
