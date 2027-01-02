using System;
using System.Collections.Generic;
using Game.Simulation;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Where the hall of a station on two crossing tracks can stand: under the upper track, beside the lower ones, where every platform below
    /// can be reached from it. Without a choice of the player it is the place nearest to the crossing. Working one place out takes some
    /// milliseconds, so that the rest of them are looked at little by little (LookOn) while the player looks around.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private const float BesideMost = 70f;       // metres from the crossing to the hall
        private const double LookOnTime = 0.004, FirstTime = 0.010;    // seconds of a frame: for the rest of the places, and until one is found

        private struct Tried
        {
            public bool Done, Door, Room; public Spot Why; public float Lack;
            /// <summary>The classic hall: on which side, and why not there.</summary>
            public int Side; public (string Ja, string En) Lost;
            /// <summary>A grand hall with its back at the lower platform: exactly where, turned by how much more, and how far from a street, less for every door there.</summary>
            public bool Rear; public float At, Skew, Score;
        }

        private int m_PairSize;                     // there is no crossing station only because the hall is too large: 1; 2 = a longer station would do, too; 3 = the text says it all
        private (Entity, float, Entity, float, int) m_PairFor;      // the crossing station that is to be seen now
        private bool m_AtOnce;                      // the search for a place is not spread over frames
        private Tried m_Pick;                       // what was settled for

        private (string, Entity, float, Entity, float, int) m_BesideFor;
        private bool m_BesideEnds;
        private int m_BesideAt;
        private float m_BesideTime;
        private Alignment m_BesideLine;
        private Layout m_BesidePlan;
        private List<V3> m_BesidePoints;
        private StationShape[] m_BesideUnders;      // the lower station: without a footbridge, or with one
        private Tried[][] m_Tried;                  // for each of these and each place, as in m_Spots
        private Spot[] m_PairSpots = Array.Empty<Spot>();
        private readonly Queue<int> m_BesideQueue = new Queue<int>();
        private float m_BesideMiddle, m_BesideHalf; // the part of the upper track over the lower station, from halfway

        private bool m_PairUse;                     // the player wants the hall at m_PairHall
        private float3 m_PairHall;

        private int BesideIndex(float there) => (int)math.round(there / SpotStep) + m_PairSpots.Length / 2;

        /// <summary>The place for the hall: where the player wants it, or the one nearest to the crossing. "place": counted from halfway. Settles m_Under.</summary>
        private bool BesideCross(Alignment line, Layout plan, List<V3> points, out float place)
        {
            using var took_ = Timing.Of("beside");
            place = 0f;
            m_RearSkew = null;
            if (m_Lowers.Count == 0) return Not("下の線路に駅を作れません", En("a station cannot be built on the lower track"));
            var now = (m_Lowers[0].Name, m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp);
            bool same = now.Equals(m_BesideFor) && m_BesideEnds == m_UpperEnds && m_PairSpots.Length == m_Spots.Length && m_PairSpots.Length > 0;
            if (!same || m_BesideQueue.Count == 0 && UnityEngine.Time.frameCount - m_BesideAt > 900 && UnityEngine.Time.realtimeSinceStartup - m_BesideTime > (m_NoPairSize > 0 ? 20f : 60f))
            {
                m_BesideFor = default;
                m_BesideQueue.Clear();
                m_LookAt = -1;
                m_BesideLine = line;
                m_BesidePlan = plan;
                m_BesidePoints = points;
                m_BesideUnders = m_Lowers.ToArray();
                m_Tried = new Tried[m_BesideUnders.Length][];
                for (int i = 0; i < m_Tried.Length; i++) m_Tried[i] = new Tried[m_Spots.Length];
                var its = new Survey(m_Lowers[0].Line);
                float low = float.MaxValue, high = float.MinValue;
                for (float z = line.Z0; z <= line.Z1; z += 1f)
                    if (Crossing.On(m_Lowers[0], its, StationShape.ToMap(line, line.Map(new V3(0f, 0f, z))), 0f, out _)) { low = math.min(low, z); high = math.max(high, z); }
                if (low > high || !m_Terrain.GetHeightData().isCreated) return Not("上の線路の範囲が、下の駅の上に来ていません", En("the selected part of the upper track is not over the lower station"));
                m_BesideMiddle = (low + high) / 2f - line.Mid;
                m_BesideHalf = (high - low) / 2f;
                float end = Viaduct.End(m_Site.Extra), near = m_BesideHalf + end + 1f;
                if (m_Classic != null) near = math.max(near, m_BesideHalf + m_Classic.Stretch + BesideHall);
                // so far that a large one is not too large everywhere
                float far = m_BesideHalf + end + BesideMost;
                if (m_Classic != null) far = math.max(far, m_BesideHalf + m_Classic.Stretch + BesideHall + 12f);
                var before = same ? m_PairSpots : null;
                m_PairSpots = (Spot[])m_Spots.Clone();
                m_RearPlaces.Clear();
                bool[] rears = { RearThere(line, -1), RearThere(line, 1) };
                foreach (int g in new[] { -1, 1 }) if (rears[(g + 1) / 2]) m_RearPlaces[BesideIndex(m_BesideMiddle + g * (m_BesideHalf + m_Classic.Stretch))] = g;
                var order = new List<(float Far, int Place)>();
                for (int i = 0; i < m_PairSpots.Length; i++)
                {
                    float d = math.abs((i - m_PairSpots.Length / 2) * SpotStep - m_BesideMiddle);
                    if (m_PairSpots[i] != Spot.Fine) continue;
                    if (rears[(i - m_PairSpots.Length / 2) * SpotStep > m_BesideMiddle ? 1 : 0])
                    {
                        float along = (i - m_PairSpots.Length / 2) * SpotStep;
                        if (!m_RearPlaces.TryGetValue(i, out int g)) m_PairSpots[i] = d < near - BesideHall - 2f ? Spot.Over : d > far ? Spot.Far : Spot.Rear;
                        else if (!m_Classic.HasPlatform(line.Length / 2f + along + SpotStep, line.Length / 2f - along + SpotStep, RearSide(g))) m_PairSpots[i] = Spot.Short;       // FlankFits says it exactly
                        else { m_PairSpots[i] = before != null ? before[i] : Spot.Unknown; order.Add((d, i)); }
                        continue;
                    }
                    if (d < near) m_PairSpots[i] = Spot.Over;
                    else if (d > far) m_PairSpots[i] = Spot.Far;
                    else
                    {
                        float along = (i - m_PairSpots.Length / 2) * SpotStep;
                        if (m_Classic != null && !m_Classic.HasPlatform(line.Length / 2f + along, line.Length / 2f - along, 1) && !m_Classic.HasPlatform(line.Length / 2f + along, line.Length / 2f - along, -1)) { m_PairSpots[i] = Spot.Short; continue; }
                        m_PairSpots[i] = before != null ? before[i] : Spot.Unknown;
                        order.Add((d, i));
                    }
                }
                order.Sort();
                foreach (var (_, i) in order) m_BesideQueue.Enqueue(i);
                m_BesideFor = now;
                m_BesideEnds = m_UpperEnds;
                m_BesideAt = UnityEngine.Time.frameCount;
                m_BesideTime = UnityEngine.Time.realtimeSinceStartup;
            }

            m_ByHand = false;
            if (m_PairUse && new Survey(line).Locate(N(m_PairHall), out _, out _, out float wanted, 3f))
            {
                // there, or as near to it as possible among those known by now
                int at = BesideIndex(Snap(wanted - line.Mid));
                foreach (var p in m_RearPlaces) if (p.Value == (wanted - line.Mid > m_BesideMiddle ? 1 : -1)) at = p.Key;       // the only one on that side
                if (at >= 0 && at < m_PairSpots.Length && Usable(m_PairSpots[at])) Look(at);
                float best = float.MaxValue;
                int nearest = 0;
                for (int i = 0; i < m_PairSpots.Length; i++) if (m_PairSpots[i] == Spot.Fine && math.abs(i - at) < best) { best = math.abs(i - at); nearest = i; }
                if (best < float.MaxValue && Settle(nearest)) { place = Settled(nearest); m_ByHand = true; return true; }
            }

            // the nearest one; with a floor between the tracks when there is height for it, else with the passage from the hall to the platform beside it
            bool room = m_CrossUp > Cross.RoomNeeds + 0.3f;
            var places = new List<int>();
            for (int i = 0; i < m_PairSpots.Length; i++) if (Usable(m_PairSpots[i])) places.Add(i);
            places.RemoveAll(m_RearPlaces.ContainsKey);
            places.Sort((a, b) => Away(a).CompareTo(Away(b)));
            (string Ja, string En) lost = default;
            double began = UnityEngine.Time.realtimeSinceStartupAsDouble;
            int looks = 0;
            // first where the back of a grand hall is at the platform below: with stairs from there as below, then nearer to a street
            for (int v = 0; v < m_BesideUnders.Length; v++)
            {
                int best = -1;
                foreach (int i in m_RearPlaces.Keys)
                {
                    if (i < 0 || i >= m_PairSpots.Length || !Usable(m_PairSpots[i])) continue;
                    if (Later(v, i)) return false;
                    Tried t = Try(v, i);
                    if (lost.Ja == null) lost = t.Lost;
                    if (t.Why == Spot.Fine && (best < 0 || t.Score < m_Tried[v][best].Score)) best = i;
                }
                if (best < 0) continue;
                m_PairSpots[best] = Spot.Fine;
                m_Under = m_BesideUnders[v];
                m_Pick = m_Tried[v][best];
                place = Settled(best);
                return true;
            }
            for (int v = 0; v < m_BesideUnders.Length; v++)
            {
                int spare = -1, plain = 0;
                foreach (int i in places)
                {
                    if (Later(v, i)) return false;
                    Tried t = Try(v, i);
                    if (lost.Ja == null) lost = t.Lost;
                    if (t.Why != Spot.Fine) continue;
                    if (room ? t.Room : t.Door || m_BesideUnders[v].Raised != null) { spare = i; break; }
                    if (spare < 0 || t.Door && !m_Tried[v][spare].Door) spare = i;
                    if (room && ++plain >= 6) break;        // it will not be better farther away
                }
                if (spare < 0) continue;
                m_PairSpots[spare] = Spot.Fine;
                m_Under = m_BesideUnders[v];
                m_Pick = m_Tried[v][spare];
                place = Settled(spare);
                return true;
            }
            m_Under = null;
            float more = 0f, Beyond = m_Classic == null ? 0f : math.ceil(m_BesideHalf + m_Classic.Stretch + BesideHall + m_Classic.LeastPlatform);
            bool roof = false, clash = false, hall = false, looked = false;
            foreach (Tried[] all in m_Tried) foreach (Tried t in all) if (t.Done) { looked = true; roof |= t.Why == Spot.Roof; if (t.Why == Spot.Roof) more = more == 0f ? t.Lack : math.min(more, t.Lack); clash |= t.Why == Spot.Clash; hall |= t.Why == Spot.Apart; }
            m_TooLow = roof;
            if (roof) return Not($"上の線路が低すぎて、下の駅の屋根にぶつかります。あと {more:0.0} m 高くしてください（今の高さの差は {m_CrossUp:0.0} m）", En($"the upper track is too low and hits the roof of the lower station; raise it by {more:0.0} m (height difference now {m_CrossUp:0.0} m)"));
            if (clash) return Not("交差する所で、上下の駅がぶつかります", En("the upper and lower stations would run into each other where they cross"));
            return hall ? Not("上下のホームを階段や通路でつなげません。どちらかの駅を長くするか、「外側にもホームを置く」をオンにしてください（交わる角度が浅すぎる場合もつなげません）", En("the upper and lower platforms cannot be joined by stairs or a passage; make one of the stations longer or turn on \"Add outer platforms\" (they also cannot be joined if the tracks cross at too shallow an angle)"))
                : m_Classic != null && lost.Ja != null ? NotThisSize($"交差する所の近くに、幅 {m_Classic.Half * 2f:0} m の駅舎を置ける場所がありません：" + lost.Ja, En($"there is no place near the crossing for a hall {m_Classic.Half * 2f:0} m wide: ") + lost.En, 1)
                : m_Classic != null && !looked && TooFar(line) ? NotThisSize($"上の線路で選んだ区間が短くて、幅 {m_Classic.Half * 2f:0} m の駅舎を置けません。始点か終点が、交差する所から {Beyond:0} m 以上離れるように、選ぶ区間を延ばしてください", En($"the selected section of the upper track is too short for a hall {m_Classic.Half * 2f:0} m wide. Extend the selection so that one end is at least {Beyond:0} m from the crossing"), 2)
                : Not("交差する所の近くに、改札のある駅舎を置ける場所がありません", En("there is no place near the crossing for a hall with ticket gates"));

            float Away(int i) => math.abs((i - m_PairSpots.Length / 2) * SpotStep - m_BesideMiddle);
            // true: enough for one frame. It goes on in the next one, and what was looked at is kept
            bool Later(int v, int i) { if (m_Tried[v][i].Done || looks++ == 0 || m_AtOnce || UnityEngine.Time.realtimeSinceStartupAsDouble - began <= FirstTime) return false; m_Waiting = true; return true; }
        }

        /// <summary>The hall goes where it was settled for (m_Pick): counted from halfway.</summary>
        private float Settled(int i)
        {
            m_RearSkew = m_Pick.Rear ? m_Pick.Skew : (float?)null;
            return m_Pick.Rear ? m_Pick.At : (i - m_PairSpots.Length / 2) * SpotStep;
        }

        /// <summary>No place is far enough from the crossing for this hall and has platform enough, but would be for a smaller one.</summary>
        private bool TooFar(Alignment line)
        {
            float least = m_BesideHalf + Viaduct.End(m_Site.Extra) + 1f;
            if (Array.IndexOf(m_PairSpots, Spot.Short) >= 0 || math.max(line.Z1 - line.Mid - m_BesideMiddle, m_BesideMiddle - line.Z0 + line.Mid) < m_BesideHalf + m_Classic.Stretch + BesideHall) return true;
            for (int i = 0; i < m_PairSpots.Length; i++) if (m_PairSpots[i] == Spot.Over && math.abs((i - m_PairSpots.Length / 2) * SpotStep - m_BesideMiddle) >= least) return true;
            return false;
        }

        private bool NotThisSize(string ja, string en, int kind) { if (m_Lack.Ja == null) m_PairSize = kind; return Not(ja, en); }

        /// <summary>Not ruled out by the track or the distance alone.</summary>
        private static bool Usable(Spot s) => s == Spot.Fine || s == Spot.Unknown || s == Spot.Taken || s == Spot.Apart || s == Spot.Roof || s == Spot.Clash || s == Spot.Gap;

        private bool Settle(int i)
        {
            for (int v = 0; v < m_BesideUnders.Length; v++) if (Try(v, i).Why == Spot.Fine) { m_Under = m_BesideUnders[v]; m_Pick = m_Tried[v][i]; return true; }
            return false;
        }

        /// <summary>Is the hall possible there, with any of the lower stations?</summary>
        private void Look(int i)
        {
            Spot why = Spot.Fine;
            for (int v = 0; v < m_BesideUnders.Length; v++)
            {
                Spot now = Try(v, i).Why;
                if (v == 0 || now == Spot.Fine) why = now;
                if (now == Spot.Fine) break;
            }
            m_PairSpots[i] = why;
        }

        /// <summary>With the hall there and that lower station.</summary>
        private Tried Try(int v, int i)
        {
            using var took_ = Timing.Of("trying");
            if (m_Tried[v][i].Done) return m_Tried[v][i];
            StationShape keep = m_Under;
            float? floor = m_Site.Floor, skew = m_RearSkew;
            m_RearSkew = null;
            var r = new Tried { Done = true };
            try { r.Why = Work(m_BesideUnders[v], i, ref r); }
            catch (ArgumentException) { r.Why = Spot.Apart; }
            finally { m_Under = keep; m_Site.Floor = floor; m_RearSkew = skew; }
            return m_Tried[v][i] = r;
        }

        private Spot Work(StationShape under, int i, ref Tried r)
        {
            float there = (i - m_PairSpots.Length / 2) * SpotStep;
            Alignment line = m_BesideLine;
            Layout plan = m_BesidePlan;
            // without platforms beside the upper tracks there are no stairs between the two, except from a floor between them
            if (under.Bridge == 0f && under.Plan.Platforms.Length > 1 && !plan.LeftSide && !plan.RightSide && m_CrossUp < Cross.RoomNeeds) return Spot.Apart;
            r.Rear = m_RearPlaces.TryGetValue(i, out int g);
            if (r.Rear && (r.Lost = FindRear(under, g, ref there, out r.Skew)).Ja != null) return Spot.Taken;
            if (r.Rear) { r.At = there; m_RearSkew = r.Skew; }
            Layout seen = there == 0f ? plan : plan.Moved(there, m_Site.Extra);
            if (seen == null) return Spot.Gap;
            m_Under = under;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (HallTaken(ref heights, plan, m_BesidePoints, line.Length, there, Near(line, 60f), null)) return Spot.Taken;
            var own = new Alignment(m_BesidePoints, line.Length / 2f + there);
            Alignment bent = own.With(seen);
            HallGround(ref heights, bent, seen, 0f, out float top, out _);
            m_Site.Floor = top;
            ClassicForm form = m_Classic;
            if (r.Rear) { r.Side = RearSide(g); if ((r.Lost = FlankFits(form, own, bent, seen, r.Side, top, out Flank q)).Ja != null) return Spot.Taken; r.Score = math.min(RoadHigh(bent, seen, r.Side, q, top), 200f); }
            else if (form != null && !HallBeside(own, bent, seen, there > m_BesideMiddle, ref r)) return Spot.Taken;
            bool ends = m_UpperEnds && ModernStation.HighEndFits(seen);
            var test = new StationShape(Settings.LookMark, m_BesidePoints, form != null ? r.Side : 1, true, plan: seen, floor: top - own.Origin.Y, ground: Feet(bent, seen, top, own.Z0, own.Z1, Settings.Posts, ends: ends), inside: true, extra: m_Site.Extra, at: there, dress: new Dress { Posts = Settings.Posts, Classic = form, Top = form == null ? Top(false) : null }, highEnd: ends);
            if (r.Rear) test.Spec.Skew = r.Skew;
            m_Site.Floor = null;
            if (r.Rear && (r.Lost = RearText(Cross.RearFits(test, under), under, test)).Ja != null) return Spot.Taken;
            Cross.Record joined;
            using (Timing.Of("between")) joined = Cross.Between(test, under, w => WayFree(test, w));
            if (joined == null) return Spot.Apart;
            r.Door = joined.Door != 0;
            r.Room = joined.Mid != 0f;
            if (r.Rear)
            {
                joined.Rear = r.Skew;
                r.Score -= 2f * Array.FindAll(new Cross(test, joined).AtBack.Doors, d => d.Open).Length + ((m_CrossUp > Cross.RoomNeeds + 0.3f ? r.Room : r.Door) ? 300f : 0f);
            }
            Crossing.Why why;
            using (Timing.Of("apart")) why = Crossing.Look(test, under, FootingOf, out r.Lack, r.Rear);
            return why == Crossing.Why.None ? Spot.Fine : why == Crossing.Why.Low ? Spot.Roof : Spot.Clash;
        }

        private int m_LookAt = -1, m_LookV;     // the place, and with which of the lower stations
        private double m_LookNext;

        /// <summary>Goes on with the places not looked at yet, for a few milliseconds.</summary>
        private void LookOn()
        {
            if (!m_Fixed || m_BesideQueue.Count == 0 || m_Shape?.Cross == null || m_Spots != m_PairSpots) return;
            double from = UnityEngine.Time.realtimeSinceStartupAsDouble;
            if (from < m_LookNext) return;
            Role role = m_Role;
            float extra = m_Site.Extra;
            m_Role = Role.Upper;
            m_Site.Extra = HallExtra;
            try
            {
                do
                {
                    int i = m_BesideQueue.Peek();
                    if (m_LookAt != i) { m_LookAt = i; m_LookV = 0; }
                    if (Try(m_LookV, i).Why != Spot.Fine && ++m_LookV < m_BesideUnders.Length) continue;       // the next one in the next frame, if need be
                    Look(m_BesideQueue.Dequeue());
                    m_LookAt = -1;
                }
                while (m_BesideQueue.Count > 0 && UnityEngine.Time.realtimeSinceStartupAsDouble - from < LookOnTime);
            }
            finally { m_Role = role; m_Site.Extra = extra; }
            m_LookNext = UnityEngine.Time.realtimeSinceStartupAsDouble + (UnityEngine.Time.realtimeSinceStartupAsDouble - from) * 3.0;      // a quarter of the time at most
            if (m_BesideQueue.Count == 0) Mod.Log.Info($"Places for the hall of the crossing station: {Array.FindAll(m_PairSpots, s => s == Spot.Fine).Length} of {m_PairSpots.Length}");
        }

        /// <summary>Those legs of the floor between the tracks that would stand on a street, a track or a building.</summary>
        private void LegsAside(StationShape upper, Cross.Record r)
        {
            if (r.Mid == 0f) return;
            List<V3> legs = Cross.LegsOf(upper, r);
            for (int i = 0; i < legs.Count; i++)
            {
                var places = new List<float3>();
                foreach (float x in new[] { -0.5f, 0.5f }) foreach (float z in new[] { -0.5f, 0.5f }) places.Add(F(legs[i]) + new float3(x, 0f, z));
                if (m_Site.At(places) != Site.Thing.Nothing) r.Without.Add(i);
            }
        }
    }
}
