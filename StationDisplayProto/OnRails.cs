using System.Collections.Generic;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    public sealed partial class StationToolSystem
    {
        /// <summary>
        /// The tracks a station along these points takes in. Where they are not found at the height of the net's own line, because the game has laid the rails
        /// higher or lower over a node between two slopes, they are looked for on the rails: the points are put there, or stay when the tracks are going to get
        /// nodes at the ends of the station (TrackCuts), after which the rails come back to them. Stations that were found before stay just as they were.
        /// </summary>
        private List<Survey.Run> TracksOnRails(ref Survey survey, ref List<V3> points, float own, bool deep)
        {
            List<Survey.Run> tracks = survey.Tracks(Settings.Neighbours, m_MostTracks, m_Widest, own);
            m_Raised = 0f;
            if (tracks.Count > 0 && !survey.Missed.Exists(m => m.Why == Survey.Why.Ends || m.Why == Survey.Why.Higher && math.abs(m.Value) < Survey.MostRise)) return tracks;
            float[] rise = survey.Rails(own);
            if (rise == null) return tracks;
            List<V3> line = points;
            Survey there;
            if (deep || Aloft(survey.Line))
            {
                there = survey.Again();
                if (!there.Allow(own)) return tracks;
            }
            else
            {
                there = survey.OnRails(own, out line);
                if (there == null) return tracks;
            }
            List<Survey.Run> more = there.Tracks(Settings.Neighbours, m_MostTracks, m_Widest, own);
            if (more.Count <= tracks.Count) return tracks;
            foreach (float r in rise) if (math.abs(r) > math.abs(m_Raised)) m_Raised = r;
            survey = there;
            points = line;
            return more;
        }

        private float m_Raised;     // how far the rails lay over the line of the nets at most, where that had to be allowed for

        /// <summary>Somewhere on this line the game has a viaduct under the tracks.</summary>
        private bool Aloft(Alignment line)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return false;
            int n = (int)math.max(1f, math.ceil(line.Length / 8f));
            for (int i = 0; i <= n; i++)
            {
                float3 p = F(StationShape.ToMap(line, line.Map(new V3(0f, 0f, line.Z0 + line.Length * i / n))));
                if (p.y - TerrainUtils.SampleHeight(ref heights, p) > 4f) return true;
            }
            return false;
        }
    }
}
