using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Simulation;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Working;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // Other stations of ours near by: over or under this one, or joined to it by a covered way.
    public sealed partial class StationToolSystem
    {
        private readonly Dictionary<string, Crossing.Footing> m_Footings = new Dictionary<string, Crossing.Footing>();     // of standing stations; the mesh is worked out for it, so only once
        private (string Name, Crossing.Footing Footing) m_OwnFooting;

        private Crossing.Footing FootingOf(StationShape s)
        {
            using var took_ = Timing.Of("footing");
            if (m_Footings.TryGetValue(s.Key, out Crossing.Footing f)) return f;
            if (m_OwnFooting.Name == s.Key) return m_OwnFooting.Footing;
            f = NewFooting(s);
            m_OwnFooting = (s.Key, f);
            return f;
        }

        /// <summary>Stations not much farther away than "reach".</summary>
        private List<StationShape> Near(Alignment line, float reach)
        {
            List<StationShape> r = m_Display.Standing(true);
            if (m_Under != null) r.Add(m_Under);
            r.RemoveAll(o => V3.Distance(new V3(o.Line.Origin.X, 0f, o.Line.Origin.Z), new V3(line.Origin.X, 0f, line.Origin.Z)) > (o.Line.Length + line.Length) / 2f + math.abs(o.Line.Mid) + math.abs(line.Mid) + reach + o.Plan.Shift + 70f);
            foreach (StationShape o in r) if (!m_Footings.ContainsKey(o.Key)) m_Footings[o.Key] = NewFooting(o);
            return r;
        }

        /// <summary>No column of the new station may stand in another one.</summary>
        private void KeepOff(List<float3> at, bool[] taken, Alignment line, float more)
        {
            foreach (StationShape o in Near(line, 60f)) for (int i = 0; i < taken.Length; i++) if (!taken[i]) taken[i] = m_Footings[o.Key].Covers(N(at[i]), Crossing.Beside + more);
            foreach (V3[] way in WaysNear(line, 60f)) for (int i = 0; i < taken.Length; i++) if (!taken[i]) taken[i] = Passage.Beside(way, N(at[i]), Crossing.Beside + more, 20f, 6f);      // a column is given by its foot, and that may stand far below
        }

        // ------------------------------------------------------------ over and under each other

        private (string Name, bool Rear, int Frame) m_MetFor;
        private (Crossing.Why Why, float More) m_Met;
        private bool m_MetWay;                  // a covered way of another station

        private long m_MetTook;
        private const long MostMeeting = 5;     // milliseconds
        private bool m_Rests;                   // the station looked at is the same as before

        /// <summary>The first thing that keeps the station from standing among the others.</summary>
        private (Crossing.Why Why, float More) Meet(StationShape shape)
        {
            using var took_ = Timing.Of("meeting");
            bool rear = RearSkew.HasValue && m_Under != null;       // its back is right at the platform of the lower station: closer than Look allows, which counts in square metres of the map
            if (m_MetFor.Name == shape.Name && m_MetFor.Rear == rear && UnityEngine.Time.frameCount - m_MetFor.Frame < 60) return m_Met;
            m_Met = default;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            m_MetWay = OnWay(shape);
            foreach (StationShape o in Near(shape.Line, 60f))
            {
                Crossing.Why why = Crossing.Look(shape, o, FootingOf, out float more, rear && o.Key == m_Under.Key);
                if (why == Crossing.Why.None) continue;
                m_Met = (why, more);
                break;
            }
            m_MetFor = (shape.Name, rear, UnityEngine.Time.frameCount);
            m_MetTook = clock.ElapsedMilliseconds;
            return m_Met;
        }

        private void TellMet((Crossing.Why Why, float More) met, bool beside)
        {
            if (met.Why == Crossing.Why.None && m_MetWay) Refuse("ここには、ほかの駅の連絡通路があります。先にその通路を撤去するか、駅の位置をずらしてください", En("Another station's covered walkway is in the way. Demolish that walkway first, or choose a different position for the new station"));
            switch (met.Why)
            {
                case Crossing.Why.Same:
                    Refuse(beside ? "ここ、または隣の線路に、すでに駅舎があります（隣の駅と分けるときは「隣の線路も駅に含める」をオフに）" : "ここにはすでに駅舎があります", beside ? En("There is already a station hall here or on an adjacent track (to keep the stations apart, turn off \"Include adjacent tracks\")") : En("There is already a station hall here"));
                    break;
                case Crossing.Why.Low:
                    Refuse($"交差する駅にぶつかります。上の線路をあと {met.More:0.0} m 高くするか、下の駅の駅舎やビルから離してください", En($"This station would hit the station it crosses: raise the upper track by {met.More:0.0} m more, or move this station away from the lower station's hall or building"));
                    break;
                case Crossing.Why.Hall:
                    Refuse("高架駅の駅舎や広場が、交差する駅に重なります。2 の「駅舎の場所と向き」で、駅舎を交差する所から離してください", En("The elevated station's hall or plaza would overlap the station it crosses. In step 2, use \"Hall location and facing\" to move the hall farther from where the tracks cross"));
                    break;
                case Crossing.Why.Column:
                    Refuse("上の駅の柱が、この駅の場所に立っています。位置をずらすか、先に下の駅を作ってから上の駅を作ってください", En("Columns of the station above stand here; move this station, or build the lower station first and then the upper one"));
                    break;
            }
        }

        // ------------------------------------------------------------ a free place for the hall

        private (Entity, float, Entity, float, int, float) m_FreeFor;
        private float m_FreeHall;
        private int m_FreeAt = -1000;
        private bool m_FreeLate;                // the end still follows the cursor and there was no time to look everywhere yet: it goes on from m_FreeNext
        private bool m_FreeLater;               // the same for the station looked at, and nothing speaks against a place so far
        private bool m_Looking;                 // not finished in this frame
        private int m_FreeNext, m_FreeLooks;
        private (Entity, float, int) m_FreeNoneFor;     // from this start there was no place the last time everything was looked at: shown so until there is one
        private bool m_Dodged;                  // a road or a building is where the hall would have gone
        private const long MostLooking = 12;    // milliseconds for that in one frame

        /// <summary>Does something stand where the hall would, "z" from halfway along? For looking at some places only: it takes a while.</summary>
        private bool HallTaken(ref TerrainHeightData heights, Layout plan, List<V3> points, float length, float z, List<StationShape> near, List<(Bezier4x3 Line, float Half, bool Track)> streets)
        {
            using var took_ = Timing.Of("hall taken");
            Layout there = UnderTracks(plan, z);
            if (there == null) return true;
            var own = new Alignment(points, length / 2f + z);
            Alignment bent = own.With(there);
            HallGround(ref heights, bent, there, 0f, out float top, out _);
            float? before = m_Site.Floor;
            m_Site.Floor = top;
            try
            {
                float reach = Viaduct.End(m_Site.Extra), half = Viaduct.HallX(there);
                // a few places first: a road across it is found at once
                if (streets != null) for (float d = -reach; d <= reach; d += 4f)
                    for (int i = -1; i <= 1; i++)
                    {
                        float3 p = F(StationShape.ToMap(bent, bent.Map(new V3(i * half, 0f, d))));
                        p.y = top;
                        foreach (var s in streets) if (Site.Covers(s.Line, s.Half, p, out _)) return true;
                    }
                if (m_Site.InHall(bent, there, reach) != Site.Thing.Nothing) return true;
                if (m_Site.OnSquare(bent, there, 1) != Site.Thing.Nothing && m_Site.OnSquare(bent, there, -1) != Site.Thing.Nothing) return true;
                foreach (StationShape o in near)
                    for (float d = -reach; d <= reach; d += 3f) for (float x = -half; x <= half; x += 3f) if (m_Footings[o.Key].Covers(new V3(0f, top, 0f) + Flat(StationShape.ToMap(own, bent.Map(new V3(x, 0f, d)))), 1f)) return true;
                return false;
            }
            finally { m_Site.Floor = before; }
        }

        private static V3 Flat(V3 v) => new V3(v.X, 0f, v.Z);

        /// <summary>The player's own place for a hall under the tracks, or the nearest one beside what stands there: a road that crosses, say.</summary>
        private float FreeByHand(Alignment line, Layout plan, List<V3> points, float z)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated || m_Dug || m_Role != Role.None || !High(ref heights, line, z)) return z;
            float limit = math.floor((line.Length / 2f - Viaduct.End(m_Site.Extra) - 3f) / 2f) * 2f, least = LeastSide(points, plan, true);
            return FreeHall(ref heights, line, plan, points, z, limit, at => { TerrainHeightData h = m_Terrain.GetHeightData(); return Look(ref h, line, plan, true, least, at) == Spot.Fine; });
        }

        /// <summary>The place nearest to "z" that is not over a road, a track or another station; "z" when there is none near.</summary>
        private float FreeHall(ref TerrainHeightData heights, Alignment line, Layout plan, List<V3> points, float z, float limit, Func<float, bool> fits)
        {
            if (!m_Fixed && m_Role != Role.None) return z;
            var now = (m_Start.Edge, m_Start.T, m_End.Edge, m_End.T, Settings.Stamp, z);
            var around = (m_Start.Edge, m_Start.T, Settings.Stamp);
            bool same = now.Equals(m_FreeFor), goOn = same && m_FreeLate;
            if (same && !m_FreeLate && UnityEngine.Time.frameCount - m_FreeAt < (m_Fixed ? 180 : 600))
            {
                m_Dodged = m_FreeHall != z;
                return m_FreeHall;
            }
            bool hurry = !m_Fixed && (!same || goOn);       // what is known already is looked at again in one go
            m_FreeFor = now;
            m_FreeAt = UnityEngine.Time.frameCount;
            m_FreeHall = z;
            m_FreeLate = false;
            if (!goOn) m_FreeNext = m_FreeLooks = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<StationShape> near = Near(line, 60f);
            List<(Bezier4x3 Line, float Half, bool Track)> streets = m_Site.Streets(line, Viaduct.HallX(plan) + 4f, line.Length / 2f + 4f);
            if (!goOn && !HallTaken(ref heights, plan, points, line.Length, z, near, streets)) return Found(z);
            bool Above(float place)
            {
                if (!Settings.OverRoad || m_FreeLooks++ > 8) return false;
                Layout there = UnderTracks(plan, place);
                if (there == null) return false;
                Alignment bent = new Alignment(points, line.Length / 2f + place).With(there);
                return FindOver(bent, there, out _, out _, out _) != null;
            }
            float Found(float place) { m_FreeNoneFor = default; m_FreeHall = place; m_Dodged = place != z; return place; }
            if (!goOn && Above(z)) return Found(z);
            // first with long steps, then all the places between those
            const float step = 6f, fine = 2f;
            float most = math.min(limit * 2f, 150f);
            int coarse = (int)(most / step), all = coarse + (int)(most / fine);
            for (int first = m_FreeNext; m_FreeNext < all * 2; m_FreeNext++)
            {
                if (hurry && m_FreeNext > first && clock.ElapsedMilliseconds >= MostLooking) { m_FreeLate = m_Looking = true; m_FreeLater = !around.Equals(m_FreeNoneFor); return z; }
                int i = m_FreeNext / 2 + 1;
                if (i > coarse && (i - coarse) % 3 == 0) continue;      // looked at with the long steps
                float d = i <= coarse ? i * step : (i - coarse) * fine, place = math.round((m_FreeNext % 2 == 0 ? z + d : z - d) / 2f) * 2f;
                if (math.abs(place) > limit || !fits(place) || HallTaken(ref heights, plan, points, line.Length, place, near, streets) && !Above(place)) continue;
                return Found(place);
            }
            m_FreeNoneFor = around;
            return z;
        }

        // ------------------------------------------------------------ covered ways

        private (string Name, int Frame) m_LinkSeen;       // the station a way is wanted for, and since when it has been the same
        private (string Name, int Frame) m_LinkFor;
        private readonly List<V3[]> m_Links = new List<V3[]>();
        private bool m_LinkMissing;

        /// <summary>Ways from the squares of "shape" to those of stations near by, one for each. They are looked for when the station has stayed the same for a moment, or "now".</summary>
        private List<V3[]> FindLinks(StationShape shape, bool now)
        {
            int frame = UnityEngine.Time.frameCount;
            if (!now && m_LinkFor.Name == shape.Name && frame - m_LinkFor.Frame < 240) return m_Links;       // what is made is looked at anew
            if (m_LinkSeen.Name != shape.Name) m_LinkSeen = (shape.Name, frame);
            if (!now && frame - m_LinkSeen.Frame < 12) { m_Links.Clear(); m_LinkFor = default; m_LinkMissing = false; return m_Links; }
            m_LinkFor = (shape.Name, frame);
            m_Links.Clear();
            m_LinkMissing = false;
            List<StationShape> near = Near(shape.Line, Passage.Longest);
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (near.Count == 0 || !heights.isCreated) return m_Links;
            var ways = new Walkways(shape);
            List<V3[]> own = ways.Squares.ConvertAll(a => Array.ConvertAll(a, ways.ToMap));
            float Ground(V3 p) => TerrainUtils.SampleHeight(ref heights, F(p));
            foreach (StationShape o in near)
            {
                if (m_Links.Count == 2) break;
                if (o.Over != null) continue;       // its squares are narrow, between a stair and the road
                var its = new Walkways(o);
                var found = new List<(float Length, V3[] Way, V3[] From, V3[] To)>();
                foreach (V3[] from in own)
                    foreach (V3[] square in its.Squares)
                    {
                        V3[] to = Array.ConvertAll(square, its.ToMap);
                        foreach (V3[] way in Passage.Ways(from, to))
                        {
                            float length = 3f * (way.Length - 4);
                            for (int i = 1; i < way.Length; i++) length += V3.Distance(Flat(way[i - 1]), Flat(way[i]));
                            found.Add((length, way, from, to));
                        }
                    }
                found.Sort((a, b) => a.Length.CompareTo(b.Length));
                int looks = 0;
                bool any = false;
                foreach (var (_, way, from, to) in found)
                {
                    if (looks >= 24) break;
                    V3[] laid = Passage.Lay(way, from, to, Ground);
                    if (laid == null) continue;
                    List<V3> places = Passage.Places(laid, from, to);
                    if (places.Exists(p => FootingOf(shape).Covers(p, 0.2f)) || near.Exists(x => places.Exists(p => m_Footings[x.Key].Covers(p, 0.2f)))) continue;
                    looks++;
                    if (places.Count > 0 && m_Site.At(places.ConvertAll(F)) != Site.Thing.Nothing) continue;
                    m_Links.Add(laid);
                    any = true;
                    break;
                }
                m_LinkMissing |= !any && found.Count > 0;
            }
            return m_Links;
        }

        private void TellLinks()
        {
            float length = 0f;
            foreach (V3[] way in m_Links) for (int i = 1; i < way.Length; i++) length += V3.Distance(way[i - 1], way[i]);
            if (m_Links.Count > 0) Tell($"連絡通路：近くの駅と、屋根付きの通路でつなぎます（{length:0} m）。不要なら「建物・飾り」の「近くの駅とつなぐ」をオフにしてください", En($"Covered walkway ({length:0} m) to the nearby station. To leave it out, turn off \"Connect to nearby stations\" under \"Buildings & extras\""), TooltipColor.Success);
            else if (m_LinkMissing) Tell("近くの駅との連絡通路は付きません（間に道路・線路・建物か急な坂があります）", En("No covered walkway to the nearby station: there is a road, track, building or steep slope in between"));
        }

        private void DrawLinks(Paint buffer)
        {
            UnityEngine.Color color = m_Allowed ? s_GoodHall : BadHall;
            foreach (V3[] way in m_Shape.Passages)
                for (int i = 1; i < way.Length; i++)
                {
                    float3 a = F(way[i - 1]), b = F(way[i]);
                    buffer.DrawCurve(color, color, 0f, Game.Rendering.OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), Passage.Half * 2f, default);
                }
        }
    }
}
