using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Game.Common;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI.Tooltip;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Ways into the lower platforms of a station on two crossing tracks, straight from the street beside them (StationStudio.Cross.Entry): a click
    /// at the back of such a platform puts gates there, another click on them takes them away. They are optional and come in addition to the hall.
    /// </summary>
    public sealed partial class StationToolSystem
    {
        private sealed class GatePlace
        {
            public int Side; public float Z; public float3 At;      // At: the back of the platform there
            public bool Room, Fine; public string Ja = "", En = ""; public Cross.Entry Entry; public List<V3> Ground;
        }

        private readonly List<float3> m_GatesAt = new List<float3>();       // chosen by clicks
        private int m_GateStamp;                                            // goes up with every change of these
        private List<GatePlace> m_GatePlaces = new List<GatePlace>();
        private string m_GateKey = "";
        private int m_GateSeen = -1000;
        private Crossing.Footing m_GateFoot;
        private Task<Crossing.Footing> m_GateWork;                          // that for m_GateFor, made beside the game
        private string m_GateFor = "";
        private (string Ja, string En) m_GateLost;                          // why a chosen one is left out
        private GatePlace m_GateAim;                                        // at the cursor

        private void ForgetGates()
        {
            if (m_GatesAt.Count > 0) m_GateStamp++;
            m_GatesAt.Clear();
            m_GateLost = default;
            m_GateAim = null;
        }

        /// <summary>The places as well.</summary>
        private void NoGates()
        {
            if (m_GatesAt.Count == 0 && m_GatePlaces.Count == 0) return;
            ForgetGates();
            m_GatePlaces.Clear();
            m_GateKey = "";
            m_GateFoot = null;
        }

        /// <summary>The right button: the last ones go first.</summary>
        private bool TakeGateBack()
        {
            if (m_GatesAt.Count == 0) return false;
            m_GatesAt.RemoveAt(m_GatesAt.Count - 1);
            m_GateStamp++;
            return true;
        }

        /// <summary>Looks at every place at the backs of the lower platforms. "s": with or without gates, that makes no difference.</summary>
        private void FindGatePlaces(StationShape s, bool now = false)
        {
            Cross c = s.Cross;
            string text = c.ToLines()[0];
            int wrap = text.IndexOf(" wrap", StringComparison.Ordinal);
            string round = wrap > 0 ? text.Substring(wrap) : "";
            if (wrap > 0) text = text.Substring(0, wrap);
            int cut = text.IndexOf(" gates ", StringComparison.Ordinal);
            if (cut > 0) text = text.Substring(0, cut);     // with the footbridges
            string key = $"{text}{round}|{c.Lower.Key}|{s.Line.Origin}|{s.Line.Heading}|{s.At}|{s.Extra}|{s.Floor}";
            bool same = key == m_GateKey;
            if (same && UnityEngine.Time.frameCount - m_GateSeen < 300) return;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) { m_GatePlaces.Clear(); m_GateKey = ""; return; }
            // what of the upper station comes down to where people walk: its hall, its columns, its squares
            if (!same || m_GateFoot == null)
            {
                if (m_GateWork == null || m_GateWork.IsCompleted && m_GateFor != key)
                {
                    float below = c.Lower.Line.Origin.Y + 5f;
                    m_GateFor = key;
                    m_GateWork = Task.Run(() => new Crossing.Footing(s, below));
                }
                if (now && m_GateFor != key) m_GateFoot = new Crossing.Footing(s, c.Lower.Line.Origin.Y + 5f);
                else if (now || m_GateWork.IsCompleted && m_GateFor == key) { m_GateFoot = m_GateWork.GetAwaiter().GetResult(); m_GateWork = null; }
                else { m_GatePlaces.Clear(); m_GateKey = ""; return; }
            }
            var r = new List<GatePlace>();
            StationSpec low = c.Lower.Spec;
            foreach (var (side, z, room) in c.EntryPlaces())
            {
                var p = new GatePlace { Side = side, Z = z, Room = room, At = F(c.EntryAt(side, z, 0f)) };
                r.Add(p);
                if (!room) { p.Ja = "階段・高架の下の駅舎・ホームの端に近すぎます"; p.En = En("too close to the stairs, the building under the elevated track or the end of the platform"); continue; }
                float sum = 0f, top = float.MinValue, bottom = float.MaxValue;
                int n = 0;
                foreach (float x in new[] { 4.5f, 6f, 7.5f })
                    foreach (float d in new[] { -3f, 0f, 3f })
                    {
                        float h = TerrainUtils.SampleHeight(ref heights, F(c.EntryAt(side, z + d, x))) - p.At.y;
                        sum += h; n++; top = math.max(top, h); bottom = math.min(bottom, h);
                    }
                float street = sum / n, least = ModernStation.GateLow(low.PlatformTop);
                if (street > low.PlatformTop + 0.15f) { p.Ja = $"地面がホームより {street - low.PlatformTop:0.0} m 高くなっています"; p.En = En($"the ground is {street - low.PlatformTop:0.0} m higher than the platform"); continue; }
                if (street < -least) { var most = MostSteps(low.PlatformTop, -street); p.Ja = $"地面が線路より {-street:0.0} m 低くなっています（{most.Ja}）"; p.En = En($"the ground is {-street:0.0} m below the track ({most.En})"); continue; }
                if (top - bottom > 1f) { p.Ja = $"地面に {top - bottom:0.0} m の高低差があります（1.0 m まで）"; p.En = En($"the ground differs in height by {top - bottom:0.0} m (at most 1.0 m)"); continue; }
                p.Entry = new Cross.Entry(side, z, street);
                p.Ground = c.EntryGround(p.Entry);
                if (p.Ground.Exists(q => m_GateFoot.Covers(q, 0.3f) || c.InLobby(q, 0.3f))) { p.Ja = "上の線路の柱か駅舎とぶつかります"; p.En = En("a column or the station hall for the upper track is in the way"); continue; }
                Site.Thing there = m_Site.At(p.Ground.ConvertAll(F));
                if (there == Site.Thing.Building) { p.Ja = "建物があります"; p.En = En("a building is in the way"); }
                else if (there == Site.Thing.Track) { p.Ja = $"線路が近すぎます（ホームの裏に {Cross.Deep(low, street):0.0} m ほど必要）"; p.En = En($"a track is too close ({Cross.Deep(low, street):0.0} m of space is needed behind the platform)"); }
                else if (there == Site.Thing.Road)
                {
                    // a street right before the steps is where the gates should lead to: the path ends on its pavement
                    float free = FreeBefore(c, p.Entry, BeforeSteps);
                    var slim = new Cross.Entry(side, z, street, Cross.Entry.Usual, true);
                    float slimFree = free < 0f ? FreeBefore(c, slim, 0f) : -1f;       // no room for the house: the gates in the back of the platform
                    if (slimFree >= 0f) { p.Entry = new Cross.Entry(side, z, street, slimFree, true); p.Ground = c.EntryGround(p.Entry, slimFree); p.Fine = true; }
                    else if (free < 0f) { p.Ja = $"道路が近すぎます（ホームの裏に {Cross.Deep(low, street, 0f, true):0.0} m ほど必要）"; p.En = En($"a road is too close ({Cross.Deep(low, street, 0f, true):0.0} m of space is needed behind the platform)"); }
                    else { p.Entry = new Cross.Entry(side, z, street, free); p.Ground = c.EntryGround(p.Entry, free); p.Fine = true; }
                }
                else p.Fine = true;
            }
            if (!same) Mod.Log.Info($"Gates at the lower platforms: {r.FindAll(p => p.Fine).Count} of {r.Count} places are free");
            m_GatePlaces = r;
            m_GateKey = key;
            m_GateSeen = UnityEngine.Time.frameCount;
        }

        private const float BeforeSteps = 0.25f;

        /// <summary>How far from the foot of the steps a street begins; less than 0: it is under them.</summary>
        private float FreeBefore(Cross c, Cross.Entry e, float least)
        {
            for (float far = Cross.Entry.Usual; far >= least; far -= 0.25f)
                if (m_Site.At(c.EntryGround(e, far).ConvertAll(F)) == Site.Thing.Nothing) return far;
            return -1f;
        }

        private GatePlace GateNear(float3 at)
        {
            GatePlace best = null;
            float least = 7f;
            foreach (GatePlace p in m_GatePlaces) { float d = math.distance(p.At.xz, at.xz); if (d < least) { least = d; best = p; } }
            return best;
        }

        /// <summary>Puts the chosen gates into the record; those that do not fit any more are left out, and that is told.</summary>
        private void AddGates(Cross.Record r, Func<Cross.Record, StationShape> make)
        {
            m_GateLost = default;
            if (m_GatesAt.Count == 0) return;
            FindGatePlaces(make(r), true);
            foreach (float3 at in m_GatesAt)
            {
                GatePlace p = GateNear(at);
                if (p != null && p.Fine && r.Gates.Count < Cross.MostGates && !r.Gates.Exists(e => e.Near(p.Entry))) r.Gates.Add(p.Entry);
                else if (p == null || !p.Fine) m_GateLost = p == null ? ("地上ホームの範囲が変わりました", En("the area of the lower platforms has changed")) : (p.Ja, p.En);
            }
            // from the gates over the tracks to the other platforms
            if (Settings.FootBridge && r.Gates.Count > 0) r.Bridges.AddRange(make(r).Cross.BridgesFor());
        }

        /// <summary>For the panel: how many footbridges there are, or that there is no room for one.</summary>
        private static string BridgesNote(Cross c)
        {
            if (c.Kept.Gates.Count == 0 || c.Lower.Bridge != 0f || c.Lower.Plan.Platforms.Length < 2 || !Settings.FootBridge) return "";
            int n = c.Kept.Bridges.Count;
            if (n == 0) return Mod.Japanese ? "（跨線橋を置く長さがありません）" : En(" (too short for a footbridge)");
            return Mod.Japanese ? $"、跨線橋 {n} 本" : En($", {n} footbridge{(n == 1 ? "" : "s")}");
        }

        /// <summary>Where the chosen gates stand, from above: no shops there.</summary>
        private bool AtGates(Cross.Record r, V3 p)
        {
            foreach (GatePlace g in m_GatePlaces)
                if (g.Ground != null && r.Gates.Exists(e => e.Side == g.Side && math.abs(e.Z - g.Z) < 0.1f) && g.Ground.Exists(q => (q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z) < 2.5f)) return true;
            return false;
        }

        /// <summary>Does the cursor point at the lower platforms or their tracks? "aim": the place nearest to it, none where the platform has none.</summary>
        private bool OverLower(out GatePlace aim)
        {
            aim = null;
            Cross c = m_Shape?.Cross;
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (c == null || camera == null || (m_ToolRaycastSystem.raycastFlags & (RaycastFlags.UIDisable | RaycastFlags.ToolDisable)) != 0) return false;
            Line3Ray(camera, out float3 a, out float3 way);
            if (way.y > -0.02f) return false;
            Alignment line = c.Lower.Line;
            Layout plan = c.Lower.Plan;
            var survey = new Survey(line);
            float y = line.Origin.Y + c.Lower.Spec.PlatformTop, x = 0f, z = 0f;
            float3 at = default;
            for (int i = 0; i < 2; i++)     // the track may climb
            {
                at = a + way * ((y - a.y) / way.y);
                if (!survey.Locate(N(at), out x, out _, out z, 60f)) return false;
                y = line.Origin.Y + c.Lower.Spec.PlatformTop + line.Rise(math.clamp(z, line.Z0, line.Z1));
            }
            if (z < line.Z0 || z > line.Z1 || math.distance(at.xz, m_End.Position.xz) < 8f && !m_Away) return false;
            // what is over it is meant there
            if (Crossing.On(m_Shape, new Survey(m_Shape.Line), N(at), 1f, out _)) return false;
            int side = plan.RightSide && (x > 0f || !plan.LeftSide) ? 1 : plan.LeftSide ? -1 : 0;
            if (side == 0) return false;
            float back = side > 0 ? plan.At(plan.Platforms[plan.Platforms.Length - 1].X1, z) : -plan.At(plan.Platforms[0].X0, z);
            if (side * x > back + 7f || side * x < -2f) return false;
            m_Away = true;
            float least = 5f;
            foreach (GatePlace p in m_GatePlaces) if (p.Side == side && math.abs(p.Z - z) < least) { least = math.abs(p.Z - z); aim = p; }
            return true;
        }

        private static void Line3Ray(UnityEngine.Camera camera, out float3 from, out float3 way)
        {
            Colossal.Mathematics.Line3.Segment s = ToolRaycastSystem.CalculateRaycastLine(camera);
            from = s.a;
            way = math.normalizesafe(s.b - s.a);
        }

        private int ChosenGate(GatePlace p) => p == null ? -1 : m_GatesAt.FindIndex(q => GateNear(q) == p);

        /// <summary>A click with the cursor over the lower platforms. True: there is something new to work out.</summary>
        private bool ClickGate()
        {
            GatePlace p = m_GateAim;
            int old = ChosenGate(p);
            if (old >= 0) { m_GatesAt.RemoveAt(old); m_GateStamp++; Mod.Log.Info($"The gates at {p.At} are not wanted any more"); return true; }
            if (p == null || !p.Fine || m_GatesAt.Count >= Cross.MostGates || GateBeside(p)) return false;
            m_GatesAt.Add(p.At);
            m_GateStamp++;
            Mod.Log.Info($"Gates are wanted at {p.At}, {(p.Side > 0 ? "right" : "left")} of the lower track, {p.Z:0} m along, ground {p.Entry.Street:0.00}");
            return true;
        }

        private bool GateBeside(GatePlace p) => m_GatesAt.Exists(q => GateNear(q) is GatePlace o && o != p && o.Ground != null && p.Ground != null && o.Entry.Near(p.Entry));

        /// <summary>At the cursor, while it is over the lower platforms.</summary>
        private void TellGate()
        {
            GatePlace p = m_GateAim;
            if (ChosenGate(p) >= 0) Tell("クリックで、この改札口をやめる", En("Click to remove these ticket gates"));
            else if (p == null) Tell("ここには改札口を置けません：ホームの端か、階段・駅舎に近すぎます", En("Can't place ticket gates here: too close to the end of the platform, the stairs or the hall"), TooltipColor.Error);
            else if (!p.Fine) Tell("ここには改札口を置けません：" + p.Ja, En("Can't place ticket gates here: ") + p.En, TooltipColor.Error);
            else if (m_GatesAt.Count >= Cross.MostGates) Tell($"地上ホームの改札口は {Cross.MostGates} か所までです（置いた改札口をクリックすると、やめられます）", En($"You can place up to {Cross.MostGates} sets of ticket gates on the lower platforms (click a set to remove it)"));
            else if (GateBeside(p)) Tell("ここには改札口を置けません：もう 1 つの改札口に近すぎます", En("Can't place ticket gates here: too close to the other ticket gates"), TooltipColor.Error);
            else Tell($"クリックで、地上ホームの改札口をここに置く（{m_GatesAt.Count + 1} / {Cross.MostGates}）", En($"Click to put ticket gates for the lower platforms here ({m_GatesAt.Count + 1} / {Cross.MostGates})"));
        }

        /// <summary>White at the backs of the lower platforms where gates can be, red where something is in the way, and those chosen.</summary>
        private void DrawGates(Paint buffer, Cross c)
        {
            if (!m_Fixed || m_GatePlaces.Count == 0 || c.Lower.Raised != null) return;
            Alignment low = c.Lower.Bent;
            Layout plan = c.Lower.Plan;
            float right = plan.RightSide ? plan.Platforms[plan.Platforms.Length - 1].X1 : 0f, left = plan.LeftSide ? plan.Platforms[0].X0 : 0f;
            bool more = m_GatesAt.Count < Cross.MostGates;
            float over0 = plan.Platforms[0].StairX - 1.4f, over1 = plan.Platforms[plan.Platforms.Length - 1].StairX + 1.4f;
            foreach (Cross.Span o in c.Kept.Bridges)
            {
                Band(buffer, low, (over0 + over1) / 2f, o.Z - ModernStation.BridgeHalf, o.Z + ModernStation.BridgeHalf, over1 - over0, m_Allowed ? s_GoodHall : BadHall);
                var strip = ModernStation.BridgeStrip(c.Lower.Spec, o);
                foreach (Layout.Platform p in plan.Platforms) Band(buffer, low, p.StairX, o.Down > 0 ? o.Z : strip.A + 1.5f, o.Down > 0 ? strip.C - 1.5f : o.Z, 2.7f, m_Allowed ? s_GoodHall : BadHall);
            }
            foreach (GatePlace p in m_GatePlaces)
            {
                float back = p.Side > 0 ? right : left;
                bool aim = p == m_GateAim, chosen = c.Kept.Gates.Exists(e => e.Side == p.Side && math.abs(e.Z - p.Z) < 0.1f);
                if (chosen || aim && p.Fine && more) Band(buffer, low, back + p.Side * (p.Entry.Slim ? 1.2f : 2.4f), p.Z - ModernStation.GateHalf, p.Z + ModernStation.GateHalf, p.Entry.Slim ? 2.4f : 4.8f, aim && !chosen ? s_Free : m_Allowed ? s_Entry : BadHall);
                else if (more && p.Room) Band(buffer, low, back - p.Side * 0.7f, p.Z - 1.9f, p.Z + 1.9f, 1.4f, p.Fine ? s_Free : s_NotFree);
            }
        }
    }
}
