using System.Collections.Generic;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// A grand hall that is turned, beside the upper one of two crossing tracks, stands with its back right at the nearer lower platform (Cross.Rear) and is turned a little more for
    /// that. So there is one place for it on each side of the crossing. Where no platform is on that side of the lower tracks, or these are elevated, it stands apart as other halls do.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private float? m_RearSkew;                  // the hall looked at now stands like that, turned by so much more; only while the upper station is worked out
        private readonly Dictionary<int, int> m_RearPlaces = new Dictionary<int, int>();        // among the places: these, and 1 = farther along the upper track than the crossing, -1 = before it

        private float? RearSkew => m_Role == Role.Upper ? m_RearSkew : null;

        /// <summary>On that side of the crossing, is there such a hall? The front looks away from the crossing then.</summary>
        private bool RearThere(Alignment line, int g)
        {
            StationShape low = m_BesideUnders[0];
            if (m_Classic == null || !m_Classic.Grand || m_Classic.Turn == 0 || low.Raised != null) return false;
            V3 beside = StationShape.ToMap(line, line.Map(new V3(0f, 0f, math.clamp(line.Mid + m_BesideMiddle + g * (m_BesideHalf + 25f), line.Z0, line.Z1))));
            return new Survey(low.Line).Locate(N(F(beside)), out float across, out _, out _, 500f) && (across > 0f ? low.Plan.RightSide : low.Plan.LeftSide);
        }

        /// <summary>Which side of the upper tracks that is.</summary>
        private int RearSide(int g) => -g * m_Classic.Turn;

        /// <summary>From halfway along the upper track to the place where the back of the hall is at the platform, and by how much it is turned more. (null, null): there it is.</summary>
        private (string Ja, string En) FindRear(StationShape under, int g, ref float there, out float skew)
        {
            using var took_ = Timing.Of("rear");
            int side = RearSide(g);
            Alignment line = m_BesideLine;
            (StationSpec, Alignment) Make(float at, float more)
            {
                Layout seen = m_BesidePlan.Moved(at, m_Site.Extra);
                if (seen == null) return (null, null);
                var own = new Alignment(m_BesidePoints, line.Length / 2f + at);
                return (new StationSpec { Plan = seen, Track = own, Length = own.Length, Dress = new Dress { Classic = m_Classic }, Floor = under.Line.Origin.Y - own.Origin.Y, Front = side, Inside = true, Extra = m_Site.Extra, Skew = more }, own.With(seen));
            }
            there = m_BesideMiddle + g * (m_BesideHalf + m_Classic.Stretch);
            return RearText(Cross.RearAt(Make, under, -g, ref there, out skew), under, null);
        }

        /// <summary>From where the tracks cross to the ends of the two stations, when that hall is wanted: below the platforms go on as far as its back does, above past the place where it stands. "low": there on the lower tracks.</summary>
        private (float Lower, float Upper) RearReaches(float reach, float3 low)
        {
            ClassicForm c = Settings.Building == Building.Classic ? Settings.Classic : null;
            if (c == null || !c.Grand || c.Turn == 0) return (reach, reach);
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated || low.y - TerrainUtils.SampleHeight(ref heights, low) > MaxOffGround) return (reach, reach);
            float most = Settings.Longest / 2f;
            return (math.max(reach, math.min(most, 2f * c.Half + 22f)), math.max(reach, math.min(most, 130f)));
        }

        private (string Ja, string En) RearText(Cross.RearWhy why, StationShape under, StationShape upper)
        {
            switch (why)
            {
                case Cross.RearWhy.None: return default;
                case Cross.RearWhy.Askew:
                    float angle = CrossAngle(under), most = Cross.RearAskew * 180f / math.PI;
                    return ($"横向きにした「壮大」の駅舎は、上下の線路がほぼ直角（90° ± {math.floor(most):0}°）に交わる場所にだけ建てられます（今は {angle:0.0}°）", En($"a \"Grand\" hall turned sideways needs tracks that cross at nearly a right angle (90° ± {math.floor(most):0}°; now {angle:0.0}°)"));
                case Cross.RearWhy.High:
                    float high = upper != null ? Cross.RearHigh(upper, under) : 0f;
                    return high < 0f ? ($"下のホームが、駅舎を建てる地面より {-high:0.0} m 低くなっています。駅舎の下の地面を下げるか、下の線路を高くしてください", En($"the lower platform is {-high:0.0} m below ground level at the hall site. Lower the ground under the hall or raise the lower track"))
                        : ($"下のホームが、駅舎を建てる地面より {high:0.0} m 高くなっています（上限は {Cross.RearRise:0.0} m）。駅舎の下の地面を上げるか、下の線路を低くしてください", En($"the lower platform is {high:0.0} m above ground level at the hall site (limit: {Cross.RearRise:0.0} m). Raise the ground under the hall or move the lower track down"));
                case Cross.RearWhy.Platform:
                    return ("下のホームが、駅舎の裏側まで届いていません。下の線路か、駅にする区間を長くしてください", En("the lower platform does not reach the back of the hall. Extend the lower track or the selected section"));
                default:
                    return ("駅舎の裏側で、線路が曲がっているか、線路の間隔が変わっています。線路がまっすぐで、間隔が一定の場所で交差させてください", En("the tracks behind the hall curve or change spacing. Make them cross where they are straight and the spacing is constant"));
            }
        }

        /// <summary>Between the two tracks where they cross, 90 at most.</summary>
        private float CrossAngle(StationShape under)
        {
            Alignment line = m_BesideLine;
            float3 On(Alignment a, float z) => F(StationShape.ToMap(a, a.Map(new V3(0f, 0f, z))));
            float z0 = math.clamp(line.Mid + m_BesideMiddle, line.Z0 + 1f, line.Z1 - 1f);
            if (!new Survey(under.Line).Locate(N(On(line, z0)), out _, out _, out float low, 500f)) return 90f;
            low = math.clamp(low, under.Line.Z0 + 1f, under.Line.Z1 - 1f);
            float2 a1 = math.normalizesafe((On(line, z0 + 1f) - On(line, z0 - 1f)).xz), b1 = math.normalizesafe((On(under.Line, low + 1f) - On(under.Line, low - 1f)).xz);
            return math.degrees(math.acos(math.min(1f, math.abs(math.dot(a1, b1)))));
        }

        /// <summary>For the panel: the ways from the back of the hall to the platform.</summary>
        private static string RearNote(Cross c)
        {
            if (c.AtBack == null) return "";
            int n = System.Array.FindAll(c.AtBack.Doors, d => d.Open).Length;
            return Mod.Japanese ? $"、駅舎の裏側の出入口 {n} か所" : En($", {n} door{(n == 1 ? "" : "s")} at the back of the hall");
        }

        private void DrawRear(Paint buffer, Cross c, UnityEngine.Color way)
        {
            if (!(c.AtBack is Cross.Rear r)) return;
            Layout.Platform p = c.Lower.Plan.Platforms[r.Platform];
            foreach (Cross.RearDoor d in r.Doors) if (d.Open) Band(buffer, c.Lower.Bent, r.Side > 0 ? p.X1 - 0.6f : p.X0 + 0.6f, d.Z - math.min(d.Half, 1.6f), d.Z + math.min(d.Half, 1.6f), 2f, way);
        }
    }
}
