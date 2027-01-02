using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // Stations whose tracks lie in a cutting: four metres and more under the ground the game gives a track walls of its own and leaves the ground
    // beside it alone. The station has wider walls; what is between them is cut out of the ground (Working.Areas), and the game's walls go (LowParapet).
    public sealed partial class StationToolSystem
    {
        private bool m_Dug;                                     // the tracks looked at lie in a cutting
        private float m_DugFloor = StationSpec.UsualFloor;      // the highest a hall may have to be there, for the room its stairs need
        private float m_Deepest, m_Lowest;                      // the ground over the tracks: at most and at least
        private Cut m_Banks;                                    // what the station shown gets
        private float m_CutFloor;

        /// <summary>Do these tracks lie in a cutting? "line" is seen from halfway along the station.</summary>
        private void LookDug(Alignment line, Layout plan)
        {
            m_Dug = false;
            m_DugFloor = StationSpec.UsualFloor;
            m_Banks = null;
            m_Site.Street = null;
            m_Deepest = m_Lowest = 0f;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated || line.Length < TrackRules.MinLength) return;
            int n = (int)math.ceil(line.Length / 4f);
            for (int i = 0; i <= n; i++)
                foreach (float x in plan.Tracks)
                {
                    float d = EarthOver(ref heights, line, x, line.Z0 + line.Length * i / n);
                    m_Deepest = math.max(m_Deepest, d);
                    m_Lowest = math.min(m_Lowest, d);
                }
            if (m_Deepest <= MaxOffGround || -m_Lowest > m_Deepest) return;
            m_Dug = true;
            float top = 0f;
            foreach (int side in new[] { 1, -1 }) foreach (float y in Bank(ref heights, line, plan, side)) top = math.max(top, y);
            m_DugFloor = StationStudio.Cut.FloorOver(math.min(top, StationStudio.Cut.Deepest));
        }

        /// <summary>Is the track in a cutting at one of these places?</summary>
        private bool InGround(TrackPath.Point a, TrackPath.Point b)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            return heights.isCreated && math.max(TerrainUtils.SampleHeight(ref heights, a.Position) - a.Position.y, TerrainUtils.SampleHeight(ref heights, b.Position) - b.Position.y) > MaxOffGround;
        }

        /// <summary>
        /// In a cutting the game has walls and an opening in the ground of its own from node to node, so the station has to end where a node is, or
        /// far enough from any for one of its own (TrackCuts.LeastDeep). Before m_Way is shortened; it is found anew when an end moves.
        /// Elsewhere ("deep" is false) only where the tracks go to the side at a joint near an end: that can begin behind the platforms then.
        /// </summary>
        private void EndAtNodes(TrackPath.Point a, TrackPath.Point b, bool deep)
        {
            m_Joints.Clear();
            if (m_Way.Count == 0) return;
            float2 Own(TrackPath.Point p) => MathUtils.Tangent(EntityManager.GetComponentData<Curve>(p.Edge).m_Bezier, p.T).xz;
            bool fromStart = math.dot(Own(a), MathUtils.StartTangent(m_Way[0]).xz) > 0f, toStart = math.dot(Own(b), MathUtils.EndTangent(m_Way[m_Way.Count - 1]).xz) < 0f;
            if (deep) { EndInCutting(a, b, fromStart, toStart); return; }
            TrackPath.Point from = m_Path.AtNode(a, fromStart, GoesAside), to = m_Path.AtNode(b, toStart, GoesAside);
            float moved = math.max(math.distance(from.Position.xz, a.Position.xz), math.distance(to.Position.xz, b.Position.xz));
            if (moved < 0.02f) return;
            float was = WayLength();
            // not when the two ends would pass each other
            if (!m_Path.Find(from, to, m_Way, out _, out _) || WayLength() < 5f || math.abs(WayLength() - was) > 4f * TrackPath.NearNode) { m_Path.Find(a, b, m_Way, out _, out _); return; }
            if (moved > 1f) TellAtJoint();
        }

        private float WayLength() { float sum = 0f; foreach (Bezier4x3 c in m_Way) sum += MathUtils.Length(c.xz); return sum; }

        /// <summary>The two places nearest to those wanted where there is a node behind both ends, or room for one; if there are none, behind one of them.</summary>
        private void EndInCutting(TrackPath.Point a, TrackPath.Point b, bool fromStart, bool toStart)
        {
            var before = new List<Bezier4x3>(m_Way);
            float was = WayLength(), most = 4f * math.max(m_Path.Near(a.Edge), m_Path.Near(b.Edge));
            List<TrackPath.Point> starts = m_Path.Places(a, fromStart), ends = m_Path.Places(b, toStart);
            // to a node that is as close as it always had to be rather than a little aside, where a short piece of track would be left over
            float Cost(List<TrackPath.Point> all, int i, TrackPath.Point wanted) { float far = math.distance(all[i].Position.xz, wanted.Position.xz); return i == 0 && far < TrackPath.NearNode + 0.2f ? 0f : far; }
            var pairs = new List<(float Cost, int Start, int End)>();
            for (int i = 0; i < starts.Count; i++) for (int j = 0; j < ends.Count; j++) pairs.Add((Cost(starts, i, a) + Cost(ends, j, b), i, j));
            pairs.Sort();
            int best = -1;
            (int Start, int End) chosen = (-1, -1), last = (-1, -1);
            foreach (var (_, i, j) in pairs)
            {
                last = (i, j);
                // not when the two ends would pass each other, or come too near
                if (!m_Path.Find(starts[i], ends[j], m_Way, out _, out _) || WayLength() < (was >= TrackRules.MinLength ? TrackRules.MinLength : was - 0.1f) || math.abs(WayLength() - was) > most || On(before, starts[i].Position) >= On(before, ends[j].Position)) continue;
                m_Path.Around(starts[i], ends[j], m_Way, m_Joints);
                int fine = (TrackPath.Room(m_Joints, 0f, false) ? 1 : 0) + (TrackPath.Room(m_Joints, WayLength(), true) ? 1 : 0);
                if (fine > best) { best = fine; chosen = last; }
                if (fine == 2) break;
            }
            TrackPath.Point from = chosen.Start < 0 ? a : starts[chosen.Start], to = chosen.End < 0 ? b : ends[chosen.End];
            if (chosen != last || chosen.Start < 0) { m_Path.Find(from, to, m_Way, out _, out _); m_Path.Around(from, to, m_Way, m_Joints); }
            if (math.max(math.distance(from.Position.xz, a.Position.xz), math.distance(to.Position.xz, b.Position.xz)) > 1f) Tell("掘割の駅なので、駅の端を近くの線路のつなぎ目に合わせました", En("As the station is in a trench, its ends were moved to nearby nodes of the track"));
        }

        private readonly List<TrackPath.Joint> m_Joints = new List<TrackPath.Joint>();      // of the way looked at, in a cutting

        /// <summary>How far along the way the place nearest to this one is.</summary>
        private static float On(List<Bezier4x3> way, float3 place)
        {
            float best = float.MaxValue, at = 0f, sum = 0f;
            foreach (Bezier4x3 c in way)
            {
                float far = MathUtils.Distance(c.xz, place.xz, out float t);
                if (far < best) { best = far; at = sum + MathUtils.Length(c.xz, new Bounds1(0f, t)); }
                sum += MathUtils.Length(c.xz);
            }
            return at;
        }

        /// <summary>Told when there will be no node behind an end of this station in a cutting, on one of its tracks: the game leaves out its walls and the opening in the ground up to the next one.</summary>
        private void TellOfGap(StationShape shape)
        {
            float near = math.ceil(m_Cuts.NoRoom(shape));
            if (near > 0f) Tell($"注意：駅の端が線路のつなぎ目に近すぎるので、駅の先の掘割の壁と地面が欠けます。つなぎ目から {near:0} m 以上離してください", En($"Note: an end of the station is too close to a track node, so the trench walls and ground beyond the station will be missing. Keep that end at least {near:0} m from the node"), TooltipColor.Warning);
        }

        private bool GoesAside(Entity node) { RailLaneSystem rails = World.GetOrCreateSystemManaged<RailLaneSystem>(); return rails.GoesAside(node) && rails.GivesWay(node, Entity.Null); }

        private void TellAtJoint() => Tell("駅の端を、線路の並びが変わるつなぎ目に合わせました", En("The end of the station was moved to the node where the track layout changes"));

        /// <summary>The longest a station on m_Way may be so that it does not end a little behind a joint where the tracks go to the side.</summary>
        private float LongestToJoint(float longest)
        {
            float sum = 0f;
            foreach (Bezier4x3 c in m_Way) sum += MathUtils.Length(c.xz);
            if (sum <= longest) return longest;
            foreach (var (node, at) in m_Path.Nodes)
            {
                float to = at - TrackPath.BeforeNode;
                if (to > longest || at < longest - TrackPath.NearNode || to < TrackRules.MinLength || !GoesAside(node)) continue;
                if (longest - to > 1f) TellAtJoint();
                return to;
            }
            return longest;
        }

        /// <summary>The longest a station on m_Way may be to end at a node of the track or far enough from one.</summary>
        private float LongestToNode(float longest)
        {
            float sum = 0f, best = 0f;
            foreach (Bezier4x3 c in m_Way) sum += MathUtils.Length(c.xz);
            if (sum <= longest) return longest;
            // as long as can be: as it is, up to one of the nodes, or up to the last place before one that is far enough from it and from the others
            void Try(float to) { if (to > best && to <= longest && TrackPath.Room(m_Joints, to, true)) best = to; }
            Try(longest); Try(math.min(longest, TrackRules.MinLength + 0.05f));
            foreach (TrackPath.Joint j in m_Joints) { float last = j.At - TrackPath.Needs(j.Before) - TrackPath.BeforeNode; Try(j.At - TrackPath.BeforeNode); Try(last - 0.05f); Try(last - 0.001f); }
            return best >= TrackRules.MinLength ? best : longest;
        }

        /// <summary>The ground behind the wall on one side, from the track at the same place.</summary>
        private static float[] Bank(ref TerrainHeightData heights, Alignment line, Layout plan, int side)
        {
            float x = side * (StationStudio.Cut.Wall(plan, side) + StationStudio.Cut.Thick + 0.4f);
            var r = new float[StationStudio.Cut.Count(line.Length)];
            for (int i = 0; i < r.Length; i++) r[i] = math.clamp(EarthOver(ref heights, line, x, math.clamp(StationStudio.Cut.Place(i, line.Length) + line.Mid, line.Z0, line.Z1)), -29f, 59f);
            return r;
        }

        /// <summary>The highest ground under a hall at z and beside it, on one side, from the track there.</summary>
        private float UnderHall(ref TerrainHeightData heights, Alignment line, Layout plan, int side, float z)
        {
            float from = StationStudio.Cut.Wall(plan, side) + 0.3f, to = plan.HallX + 0.8f, end = new StationSpec { Extra = m_Site.Extra }.HallEnd + 1.5f, track = StationShape.ToMap(line, line.Map(new V3(0f, 0f, z))).Y, top = float.MinValue;
            for (int i = 0; i <= 2; i++)
                for (int j = 0; j <= 8; j++)
                    top = math.max(top, TerrainUtils.SampleHeight(ref heights, F(StationShape.ToMap(line, line.Map(new V3(side * math.lerp(from, to, i / 2f), 0f, z + end * (j / 4f - 1f)))))) - track);
            return top;
        }

        /// <summary>The height of the ground, on the map, where the square on this side of the hall is.</summary>
        private float SquareLevel(ref TerrainHeightData heights, Alignment line, Layout plan, int side)
        {
            float sum = 0f, z0 = Walkways.SquareZ0(false, m_Site.Extra), z1 = Walkways.SquareZ1(false, m_Site.Extra);
            for (int i = 0; i <= 2; i++)
                for (int j = 0; j <= 4; j++)
                    sum += TerrainUtils.SampleHeight(ref heights, F(StationShape.ToMap(line, line.Map(new V3(side * math.lerp(plan.SquareX0, plan.SquareX1, i / 2f), 0f, math.lerp(z0, z1, j / 4f))))));
            return sum / 15f;
        }

        /// <summary>From here on the squares on both sides are looked at where the ground is. "line" is seen from the hall.</summary>
        private void SetStreets(Alignment line, Layout plan)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            m_Site.Street = (SquareLevel(ref heights, line, plan, -1), SquareLevel(ref heights, line, plan, 1));
        }

        private Spot LookDugAt(ref TerrainHeightData heights, Alignment line, Layout plan, float z)
            => math.max(UnderHall(ref heights, line, plan, 1, z), UnderHall(ref heights, line, plan, -1, z)) > StationStudio.Cut.Deepest ? Spot.Deep : Spot.Fine;

        /// <summary>What is wrong with a station in this cutting is told; true as for the others on the ground.</summary>
        private bool InCutting(Alignment line, Layout plan)
        {
            m_Seen += $", in a cutting {m_Lowest:0.0} to {m_Deepest:0.0} m deep";
            if (Working.Pit == null) Refuse("掘割の駅に使う部品が、このゲームの版にありません", En("This version of the game lacks the parts for a station in a trench"));
#if UNDERGROUND
            else if (!Under && m_Site.InTunnel(m_Shape))
#else
            else if (m_Site.InTunnel(m_Shape))
#endif
                Refuse("線路がトンネルの中を通っています。地下の駅にはまだ対応していません（掘割にするには、線路を地面から 4〜11 m 下に）", En("The track is in a tunnel; underground stations are not supported yet (for a trench, lay the track 4 to 11 m below the ground)"));
            else if (m_Lowest < -MaxOffGround)
                Refuse($"線路が地面より {-m_Lowest:0.0} m 高い所があります（掘割の駅は {MaxOffGround:0.0} m まで）。その場所の地面を上げるか、始点か終点をずらしてください。片方の端は地上の高さでもかまいません", En($"The track rises up to {-m_Lowest:0.0} m above the ground (the limit for a trench station is {MaxOffGround:0.0} m). Raise the ground there, or move the start or end point. One end may be at ground level"));
            else if (m_Deepest > StationStudio.Cut.Deepest)
                Refuse($"掘割が深すぎます（{m_Deepest:0.0} m、{StationStudio.Cut.Deepest:0.0} m まで）", En($"The trench is too deep ({m_Deepest:0.0} m, at most {StationStudio.Cut.Deepest:0.0} m)"));
            else
                Tell($"掘割の駅：線路は地面から最大 {m_Deepest:0.0} m 下。ホームの外側の地面を切り開き、擁壁を作ります", En($"Station in a trench: the track is up to {m_Deepest:0.0} m below the ground; the ground outside the platforms is dug out and retaining walls are built"));
            SetStreets(line, plan);
            return true;
        }

        /// <summary>A hall's floor and the ground at its exits, all from the track there. "levelled": the game makes the ground before it level with the square.</summary>
        private bool HallInCut(Alignment line, Layout plan, int front, bool back, bool levelled, out float street, out float streetBack, out float floor)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            float track = line.Origin.Y;
            (float left, float right) = m_Site.Street.Value;
            float Seen(float y) => math.round((y - track) * 100f) / 100f;
            street = Seen(front > 0 ? right : left);
            streetBack = Seen(front > 0 ? left : right);
            float high = math.max(street, UnderHall(ref heights, line, plan, -front, 0f));
            if (!levelled) high = math.max(high, UnderHall(ref heights, line, plan, front, 0f));
            if (back) high = math.max(high, streetBack); else streetBack = math.clamp(streetBack, -3f, StationStudio.Cut.Deepest);
            floor = StationStudio.Cut.FloorOver(high);
            float low = math.min(street, streetBack);
            if (low < -3f) { Refuse($"出入口の広場の地面が、線路より {-low:0.0} m 低くなっています（3 m まで）", En($"The ground of the plaza at an entrance is {-low:0.0} m below the track (at most 3 m)")); return false; }
            if (high <= StationStudio.Cut.Deepest) return true;
            Refuse($"駅舎の周りの地面が高すぎます（線路から {high:0.0} m、{StationStudio.Cut.Deepest:0.0} m まで）", En($"The ground at the hall is too high ({high:0.0} m above the track, at most {StationStudio.Cut.Deepest:0.0} m)"));
            return false;
        }

        /// <summary>The first hall and the walls: m_Banks and m_CutFloor.</summary>
        private void PrepareCut(Survey survey, Alignment line, Layout plan, int front, bool back)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            HallInCut(line, plan, front, back, true, out float street, out float streetBack, out m_CutFloor);
            m_CutFloor = math.min(m_CutFloor, 19f);
            float Fit(float y) => math.clamp(y, -3f, math.min(StationStudio.Cut.Deepest, m_CutFloor - 0.05f));
            (ulong near, ulong far) = survey.Together(plan);
            m_Banks = new Cut(Fit(street), Fit(streetBack), Bank(ref heights, line, plan, 1), Bank(ref heights, line, plan, -1), line.Length, near: near, far: far);
        }

        /// <summary>
        /// The ways in go to the front of the halls, under the station's name, where nothing is in the way there; elsewhere they stay at the end.
        /// Before the first hall the ground is levelled, before the others it has to be even as it is.
        /// </summary>
        private StationShape WithFrontDoors(StationShape shape)
        {
            int fit = shape.DoorsThatFit(), doors = 0;
            if (fit == 0) return shape;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            for (int i = 0; i < shape.Sections.Count; i++)
            {
                StationShape.Section o = shape.Sections[i];
                StationSpec s = o.Spec;
                foreach (int side in new[] { o.Front, -o.Front })
                {
                    int bit = StationShape.DoorBit(i, side == o.Front);
                    if ((fit & bit) == 0) continue;
                    bool levelled = i == 0 && side == o.Front, free = true;
                    float walk = FrontDoor.WalkX(s, side);
                    var places = new List<float3>();
                    for (float z = FrontDoor.Z0 - 0.5f; z <= Walkways.SquareZ0(false, s.Extra) + 0.5f; z += 1.5f)
                        foreach (float x in new[] { s.HallX + 0.4f, (s.HallX + walk) / 2f, walk + 0.6f })
                        {
                            float3 p = F(StationShape.ToMap(o.Bent, o.Bent.Map(new V3(side * x, s.Cut.Beside(s, side, z), z))));
                            places.Add(p);
                            free &= levelled || math.abs(TerrainUtils.SampleHeight(ref heights, p) - p.y) < 0.5f;
                        }
                    if (free && m_Site.At(places) == Site.Thing.Nothing) doors |= bit;
                }
            }
            return shape.WithDoors(doors);
        }

        /// <summary>Are its halls in places where their stairs fit, and is nothing in the way between the walls?</summary>
        private void CheckCut(StationShape shape)
        {
            foreach (StationShape.Section o in shape.Sections)
            {
                float need = math.ceil(ModernStation.LeastSide(o.Spec)), room = math.min(-o.Spec.Z0, o.Spec.Z1);
                bool middle = shape.Sections.Count == 1 && o.At == 0f && o.Spec.Grand == null;
                if (middle ? shape.Line.Length >= ModernStation.Least(o.Spec) : room >= need - 1f) continue;
                m_TooLong = m_Site.Extra > 0f;
                if (middle) Refuse($"この深さの駅舎には {math.ceil(ModernStation.Least(o.Spec)):0} m 以上の駅が必要です（今は {shape.Line.Length:0} m）", En($"A hall over a trench this deep needs a station at least {math.ceil(ModernStation.Least(o.Spec)):0} m long (now {shape.Line.Length:0} m)"));
                else Refuse($"駅舎の階段が収まりません（ホームの端やほかの駅舎まで {need:0} m 以上必要、今は {room:0} m）", En($"The hall's stairs won't fit. They need at least {need:0} m of clearance to the end of the platforms or the next hall, but only {room:0} m is available"));
                break;
            }
            TellOfGap(shape);
            Site.OverCut over = m_Site.RoadsInCut(shape);
            if (over == Site.OverCut.Hall) Refuse("駅舎の場所に道路があります。駅舎の場所を選び直すか、道路をずらしてください", En("There is a road where the hall would go; choose another place for the hall or move the road"));
            else if (over == Site.OverCut.Walls) Tell("注意：掘割の壁の内側になる場所に、地面の高さの道路があります。道路の下の地面が無くなるので、離すか、橋にしてください", En("Note: a road at ground level is inside the walls of the trench, and the ground under it will be removed; move the road away or make it a bridge"), TooltipColor.Warning);
        }
    }

    public sealed partial class Site
    {
        /// <summary>The height, on the map, of the squares to the left and right of a station in a cutting; null for all others.</summary>
        public (float Left, float Right)? Street;

        private float? Base(float x) => Floor ?? (Street == null ? (float?)null : x > 0f ? Street.Value.Right : Street.Value.Left);

        /// <summary>One of the station's tracks is a tunnel somewhere.</summary>
        public bool InTunnel(StationShape shape)
        {
            foreach (Entity e in TracksUnder(shape, true))
            {
                if (!m_Entities.HasComponent<Composition>(e)) continue;
                Composition c = m_Entities.GetComponentData<Composition>(e);
                bool Tunnel(Entity part) => m_Entities.HasComponent<NetCompositionData>(part) && (m_Entities.GetComponentData<NetCompositionData>(part).m_Flags.m_General & CompositionFlags.General.Tunnel) != 0;
                if (Tunnel(c.m_Edge) || Tunnel(c.m_StartNode) && Within(shape, e, true) || Tunnel(c.m_EndNode) && Within(shape, e, false)) return true;
            }
            return false;
        }

        private bool Within(StationShape shape, Entity track, bool start)
        {
            if (!m_Entities.HasComponent<Curve>(track)) return false;
            Bezier4x3 c = m_Entities.GetComponentData<Curve>(track).m_Bezier;
            return new Survey(shape.Line).Locate(N(start ? c.a : c.d), out _, out _, out float z, 30f) && z > shape.Line.Z0 - 8f && z < shape.Line.Z1 + 8f;
        }

        public enum OverCut { Nothing, Walls, Hall }

        /// <summary>Roads through a hall over a cutting, or on ground that is opened up. Bridges over the platforms are no trouble.</summary>
        public OverCut RoadsInCut(StationShape shape)
        {
            Alignment line = shape.Line;
            Layout plan = shape.Plan;
            var survey = new Survey(line);
            float left = Cut.Wall(plan, -1) + Cut.Thick, right = Cut.Wall(plan, 1) + Cut.Thick;
            using NativeList<float3> points = Points(line, -plan.HallX - 4f, plan.HallX + 4f, line.Z0, line.Z1, 10f, out Bounds2 area);
            using NativeList<Entity> nets = Find(true, area);
            var r = OverCut.Nothing;
            for (int i = 0; i < nets.Length; i++)
            {
                if (!IsStreet(nets[i], out Bezier4x3 c, out float half) || OnTrainTrack(nets[i])) continue;
                bool bridge = m_Entities.HasComponent<Composition>(nets[i]) && m_Entities.GetComponentData<Composition>(nets[i]).m_Edge is Entity edge && m_Entities.HasComponent<NetCompositionData>(edge)
                    && (m_Entities.GetComponentData<NetCompositionData>(edge).m_Flags.m_General & (CompositionFlags.General.Elevated | CompositionFlags.General.Tunnel)) != 0;
                int n = (int)math.clamp(math.ceil(MathUtils.Length(c) / 3f), 2f, 300f);
                for (int k = 0; k <= n; k++)
                {
                    if (!survey.Locate(N(MathUtils.Position(c, k / (float)n)), out float x, out float up, out float z, half)) continue;
                    foreach (StationShape.Section o in shape.Sections)
                    {
                        float at = o.At - shape.At;
                        if (o.Spec.Grand == null /* see DugFits */ && math.abs(z - at) < o.Spec.HallEnd + half && math.abs(x) < o.Plan.HallX + half - 0.5f && up > 3f && up < o.Floor + 5f) return OverCut.Hall;
                    }
                    if (!bridge && up > 2f && x > -left - half + 0.5f && x < right + half - 0.5f && z > line.Z0 && z < line.Z1) r = OverCut.Walls;
                }
            }
            return r;
        }
    }
}
