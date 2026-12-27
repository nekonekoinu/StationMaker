using System.Collections.Generic;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    /// <summary>A station on one single track: one platform, on the side of the street if nothing stands there.</summary>
    public partial class StationToolSystem
    {
        /// <summary>For the panel: the station shown has one track only.</summary>
        public bool Single => m_Shape != null && m_Shape.Plan.Tracks.Length == 1;

        private static readonly Layout s_Right = Layout.Choose(new[] { 0f }, true, null, Layout.UsualRoom, false), s_Left = Layout.Choose(new[] { 0f }, true, null, Layout.UsualRoom, true);

        /// <summary>Nothing stands where the platform would be.</summary>
        private bool Free(Alignment line, Layout plan)
        {
            Layout.Platform p = plan.Platforms[0];
            var places = new List<float3>();
            for (float z = line.Z0 + 1f; z < line.Z1; z += 4f)
                foreach (float x in new[] { p.Left >= 0 ? p.X0 + 2.6f : p.X0, p.Left >= 0 ? p.X1 : p.X1 - 2.6f }) places.Add(F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z)))));
            return places.Count == 0 || m_Site.At(places) == Site.Thing.Nothing;
        }

        private bool RoomBothSides(Alignment line) => Free(line, s_Right) && Free(line, s_Left);

        /// <summary>Is the better place for the platform on the left?</summary>
        private bool OnLeft(Alignment line)
        {
            bool right = Free(line, s_Right), left = Free(line, s_Left);
            if (right != left) return left;
            return m_Site.ToRoad(line, s_Left, -1, true) < m_Site.ToRoad(line, s_Right, 1, true);
        }
    }
}
