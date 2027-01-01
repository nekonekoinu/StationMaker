using Game.Common;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Mathematics;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Which side of the tracks a hall, station house or gates look to. The side of the cursor when the place is clicked; without a click
    /// the tool chooses, by the streets. With one track that is also the side of the platform.
    /// </summary>
    public partial class StationToolSystem
    {
        private const float BesideReach = 12f;      // from the middle of the outermost track

        /// <summary>A place beside the track; Sign is 0 where nothing is said. Far: how the setting for the other side was then, as switching it turns the side round.
        /// Look: 1 = the cursor means the way in to a street that crosses there, -1 = the ways beside the tracks, 0 = by the setting; Door: at which end of the hall that is, and Flank: as Sign, for a way in at the side of that hall.</summary>
        private struct Aim { public float3 At; public int Sign, Look, Door, Flank; public bool Far; }

        private Aim m_AimNow, m_HallAim, m_TryingAim;       // of the station shown, of the place that is chosen, of the further one at the cursor
        private bool m_Guessed;                             // m_Prefer is not from the player
        private float OverExtra => m_Classic != null ? 0f : m_Site.Extra;       // of a hall over the tracks: "Hall length" is not for classic ones
        private int m_Prefer;                               // for what is worked out at the moment: 1 right, -1 left, 0 nothing said

        /// <summary>The cursor is over the station or beside it: where along it, and on which side of its tracks.</summary>
        private bool AtStation(out float3 at, out float along, out Aim aim)
        {
            at = default;
            along = 0f;
            aim = default;
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (m_Shape == null || m_Shape.Cross != null || m_Spots.Length == 0 || camera == null || (m_ToolRaycastSystem.raycastFlags & (RaycastFlags.UIDisable | RaycastFlags.ToolDisable)) != 0) return false;
            Line3Ray(camera, out float3 a, out float3 way);
            if (way.y > -0.02f) return false;
            Alignment line = m_Shape.Line;
            Layout plan = m_Shape.Plan;
            var survey = new Survey(line);
            float y = line.Origin.Y, x = 0f, z = 0f;
            for (int i = 0; i < 2; i++)     // the track may climb
            {
                at = a + way * ((y - a.y) / way.y);
                if (!survey.Locate(N(at), out x, out _, out z, 60f)) return false;
                y = line.Origin.Y + line.Rise(math.clamp(z, line.Z0, line.Z1));
            }
            if (z < line.Z0 || z > line.Z1) return false;
            float left = plan.At(plan.Tracks[0], z), right = plan.At(plan.Tracks[plan.Tracks.Length - 1], z);
            if (x < left - BesideReach || x > right + BesideReach) return false;
            along = Snap(z - line.Mid);
            float aside = x - (left + right) / 2f;
            // on the middle itself it does not jump to and fro
            if (math.abs(aside) > 0.6f) aim = new Aim { At = at, Sign = aside > 0f ? 1 : -1, Far = Settings.FarSide };
            else aim = FirstSet ? m_TryingAim : m_AimNow;
            return true;
        }

        /// <summary>The side of a place, seen along a line that may run the other way than the station did when it was clicked.</summary>
        private int Towards(Alignment line, Aim aim)
        {
            if (aim.Sign == 0 || m_Role != Role.None || !new Survey(line).Locate(N(aim.At), out float x, out _, out _, 60f) || math.abs(x) < 0.05f) return 0;
            return x > 0f ? 1 : -1;
        }

        /// <summary>Is the platform of a single track on its left?</summary>
        private bool PlatformLeft(Alignment line)
        {
            int side = Towards(line, m_AimNow);
            return side == 0 ? OnLeft(line) != Settings.FarSide : side < 0 != (m_AimNow.Far != Settings.FarSide);
        }

        private void TellNotThere(string ja, string en) => Tell("選んだ側には出入口の正面を置けないので、反対側に置きます：" + ja, En("The entrance cannot face the side you chose, so it faces the other side: ") + en, Game.UI.Tooltip.TooltipColor.Warning);
    }
}
