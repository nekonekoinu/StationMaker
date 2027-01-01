using System.Collections.Generic;
using StationStudio;
using Unity.Mathematics;
using Colossal.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;

namespace StationDisplayProto
{
    /// <summary>
    /// The curves of what is drawn on the map while a station is looked at. They are drawn anew in every frame but change only
    /// when the station does: what was worked out for a line stays as long as it is the same one.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private const int MostBands = 512;      // far more than one station has; places looked at for a moment add up

        private readonly Dictionary<(int, float, float, float), (Alignment Line, Bezier4x3[] Curves)> m_Bands = new Dictionary<(int, float, float, float), (Alignment, Bezier4x3[])>();

        private Bezier4x3[] CurvesOf(Alignment line, float x, float from, float to)
        {
            var key = (line.Mark, x, from, to);
            if (m_Bands.TryGetValue(key, out var known) && known.Line.Same(line)) return known.Curves;
            List<V3> p = StationShape.Beside(line, x, from, to, line.Strays ? 10f : 40f);      // the game measures every one of them in every frame: as few as will do
            var r = new Bezier4x3[p.Count / 4];
            for (int i = 0; i < r.Length; i++) r[i] = new Bezier4x3(F(p[i * 4]), F(p[i * 4 + 1]), F(p[i * 4 + 2]), F(p[i * 4 + 3]));
            if (m_Bands.Count >= MostBands) m_Bands.Clear();
            m_Bands[key] = (line, r);
            return r;
        }
    }
}
