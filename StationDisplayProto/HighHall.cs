using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using Color = UnityEngine.Color;
using V3 = System.Numerics.Vector3;
using TooltipColor = Game.UI.Tooltip.TooltipColor;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>The classic hall beside elevated tracks (Flank): it stands on the ground in front of the hall under them, on the side of the way in.</summary>
    public partial class StationToolSystem
    {
        /// <summary>Stairs in the hall under the tracks; the classic one has no others.</summary>
        private bool StairsIn => Settings.Inside || Settings.Building == Building.Classic && m_Role == Role.None;

        /// <summary>The station looked at is an elevated one with a classic hall.</summary>
        private bool HighClassic => m_Classic != null && m_Role != Role.Lower && m_Site.Floor != null && (m_Form == Form.Elevated || m_Form == Form.Slope /* it comes down to the ground somewhere, away from the hall */);

        /// <summary>Places on the map in the frame of the hall's plan: x along its front, z from the columns inwards.</summary>
        private static Func<float, float, float3> OnFlank(Flank q, Alignment bent, float floor)
        {
            float3 On(float x) => F(StationShape.ToMap(bent, bent.Map(new V3(q.Side * x, 0f, 0f))));
            if (q.Form.Turn != 0)
            {
                V3 wall = N(On(q.Wall));
                V3 away = N(On(q.Wall + 1f)) - wall;
                TurnedPlace t = ModernStation.Turned(q.Form, q.Side, wall, q.Skew == 0f ? away : q.Out(new V3(away.X, 0f, away.Z)), StationShape.ToMap(bent, bent.Map(new V3(q.Side * q.Wall, 0f, 1f))) - wall);
                return (x, z) => { float3 p = F(t.At(x, z)); p.y = floor; return p; };
            }
            float3 o = On(q.Wall), d = On(q.Wall + 1f) - o;
            d.y = 0f;
            d = math.normalizesafe(d);
            var along = new float3(-d.z, 0f, d.x);
            return (x, z) => { float3 p = o + d * (q.Form.Back - z) + along * x; p.y = floor; return p; };
        }

        /// <summary>Why this one cannot stand on this side; (null, null) when it can.</summary>
        private (string Ja, string En) FlankFits(ClassicForm form, Alignment own, Alignment bent, Layout plan, int side, float floor, out Flank q)
        {
            q = new StationSpec { Plan = plan, Track = own, Length = own.Length, Dress = new Dress { Classic = form }, Floor = floor - own.Origin.Y, Front = side, Inside = true, Extra = m_Site.Extra, Skew = RearSkew ?? 0f }.Flank;       // also when it does not fit, to be shown
            if (float.IsNaN(Flank.Off(form, bent, plan, side))) return ($"線路のカーブが、幅 {form.Half * 2f:0} m の駅舎には急すぎます", En($"the track curves too sharply for a hall {form.Half * 2f:0} m wide"));
            if (!form.HasPlatform(-own.Z0, own.Z1, side)) return form.Turn != 0 ? ($"ホームの端に近すぎます（駅舎の正面側に {form.LeastPlatform:0} m、反対側に {form.LeastBehind:0} m のホームが必要です）", En($"it is too close to the end of the platforms ({form.LeastPlatform:0} m of platform is needed on the side the hall faces, and {form.LeastBehind:0} m on the other)"))
                : ($"ホームの端に近すぎます（両側に {form.LeastPlatform:0} m ずつのホームが必要です）", En($"it is too close to the end of the platforms ({form.LeastPlatform:0} m of platform is needed on each side)"));
            if (q == null) return default;
            if (m_Role == Role.Upper && RearSkew == null && OnLower(q, bent)) return ("下の駅のホームに近すぎます", En("it is too close to the platforms of the lower station"));
            TerrainHeightData heights = m_Terrain.GetHeightData();
            Func<float, float, float3> on = OnFlank(q, bent, floor);
            List<float3> places = new List<float3>(), tall = new List<float3>(), beneath = new List<float3>();
            (string, string) Uneven(float3 p) => ($"建物の場所の地面が、駅舎の床と {math.abs(TerrainUtils.SampleHeight(ref heights, p) - floor):0.0} m ずれています（2 m まで）", En($"the ground there differs in height from the hall floor by {math.abs(TerrainUtils.SampleHeight(ref heights, p) - floor):0.0} m (at most 2 m)"));
            bool Off(float3 p) => heights.isCreated && math.abs(TerrainUtils.SampleHeight(ref heights, p) - floor) > 2f;
            bool turned = form.Turn != 0;
            float half = form.Half + 0.5f, back = form.Back + (turned ? 0.5f : Flank.Lobby), out1 = -form.Porch - 0.1f;
            int nx = (int)math.ceil(half * 2f / 3f), nz = (int)math.ceil((back - out1) / 3f);
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float x = math.lerp(-half, half, i / (float)nx), z = math.lerp(out1, back, j / (float)nz);
                    if (!turned && z > form.Back && math.abs(x) > Flank.Half) continue;       // only the lobby
                    float3 p = on(x, z);
                    if (math.abs(x) > form.Ends + 0.5f && z < form.WingFront - 0.5f) continue;       // the wings stand back
                    if (Off(p)) return Uneven(p);
                    places.Add(p);
                    if (turned ? x * form.GateEnd < form.Half - 3.6f : z < form.Back - 3.6f) tall.Add(p);      // behind that are the tracks
                }
            if (turned)
            {
                // all that is levelled, on to the far side of the hall under the tracks, where the columns must not lose their ground
                foreach ((float3 p, bool under) in GroundOf(q, bent, plan, on, m_Site.Extra))
                {
                    (under ? beneath : places).Add(p);
                    if (!heights.isCreated) continue;
                    float d = TerrainUtils.SampleHeight(ref heights, p) - floor;
                    if (under && (d > 0.8f || d < -2f)) return ("駅舎の横で、線路の下の地面に段差があります。先に地面をならしてください", En("the ground under the tracks beside the hall is uneven; level the ground first"));
                    if (math.abs(d) > 2f) return Uneven(p);
                }
            }
            foreach (float x in new[] { -8f, 0f, 8f }) foreach (float z in new[] { -form.Porch - 1.2f, -form.Porch - 9.2f }) if (Off(on(x, z))) return Uneven(on(x, z));
            Site.Thing there = m_Site.At(places);
            if (there == Site.Thing.Nothing) there = m_Site.At(tall, form.Tall);       // no bridge through its upper parts
            if (there == Site.Thing.Nothing && beneath.Count > 0) there = m_Site.At(beneath, 3f);       // not the tracks above
            if (there != Site.Thing.Nothing) return there == Site.Thing.Building ? ("建物があります", En("a building is in the way")) : ("道路や線路があります", En("a road or track is in the way"));
            if (turned) return m_Site.At(LotOf(form, on, floor)) == Site.Thing.Nothing ? default : ("前の広場（16 m × 8 m）の場所に、道路や建物があります", En("a road or building is in the way of the plaza in front of it (16 m × 8 m)"));
            m_Site.Out = q.Aside;
            try { return m_Site.OnSquare(bent, plan, side) == Site.Thing.Nothing ? default : ("前の広場（16 m × 8 m）の場所に、道路や建物があります", En("a road or building is in the way of the plaza in front of it (16 m × 8 m)")); }
            finally { m_Site.Out = 0f; }
        }

        /// <summary>The side for the hall the player wants; as Sides.</summary>
        private int SidesHigh(Alignment own, Alignment bent, Layout plan, float floor, out bool back, out float depth)
        {
            back = false;
            depth = Walkways.FullDepth;
            m_Uneven = false;
            ClassicForm c = m_Classic;
            void Show(Flank q) { if (q != null) ShowNoRoom(c, OnFlank(q, bent, floor)); }
            if (m_Role == Role.Upper && m_Pick.Side != 0)
            {
                // settled together with its place, see BesideCross
                (string Ja, string En) now = FlankFits(c, own, bent, plan, m_Pick.Side, floor, out Flank there);       // that was a while ago
                if (now.Ja != null) { RefuseSize(c.Half * 2f, now); Show(there); return 0; }
                back = Behind(bent, plan, m_Pick.Side, out depth);
                return m_Pick.Side;
            }
            (string Ja, string En) first = default, notThere = default;
            Flank shown = null;
            int front = 0;
            float near = float.MaxValue;
            foreach (int side in m_Prefer < 0 ? new[] { -1, 1 } : new[] { 1, -1 })
            {
                (string Ja, string En) why = FlankFits(c, own, bent, plan, side, floor, out Flank q);
                if (why.Ja != null) { if (first.Ja == null) { first = why; shown = q; } if (side == m_Prefer) notThere = why; continue; }
                float road = side == m_Prefer ? -1f : RoadHigh(bent, plan, side, q, floor);
                if (front == 0 || road < near) { front = side; near = road; }
            }
            if (front == 0) { RefuseSize(c.Half * 2f, first); Show(shown); return 0; }
            if (m_Prefer != 0 && front != m_Prefer) TellNotThere(notThere.Ja, notThere.En);
            back = Behind(bent, plan, front, out depth);
            return front;
        }

        private const float BesideHall = 3f;       // metres between it and the platforms of a station below, at least

        /// <summary>Has the hall room beside the station below, and on which side of the tracks? The one with a road nearer to it.</summary>
        private bool HallBeside(Alignment own, Alignment bent, Layout plan, bool ahead, ref Tried r)
        {
            using var took_ = Timing.Of("hall beside");
            float near = float.MaxValue;
            foreach (int side in new[] { 1, -1 })
            {
                (string Ja, string En) why = FlankFits(m_Classic, own, bent, plan, side, m_Site.Floor.Value, out Flank q);
                if (why.Ja != null) { if (r.Lost.Ja == null) r.Lost = why; continue; }
                float road = RoadHigh(bent, plan, side, q, m_Site.Floor.Value);
                // a turned one looks away from the station below, where a street can come to it, unless there is one between them
                if (q != null && q.Form.Turn != 0) road = math.min(road, 200f) + (q.Form.Faces(side) > 0 == ahead ? 0f : 30f);
                if (r.Side == 0 || road < near) { r.Side = side; near = road; }
            }
            return r.Side != 0;
        }

        /// <summary>Would it stand on the lower one of two stations that cross, or right beside it?</summary>
        private bool OnLower(Flank q, Alignment bent)
        {
            if (m_Under == null) return false;
            var its = new Survey(m_Under.Line);
            Func<float, float, float3> on = OnFlank(q, bent, m_Under.Line.Origin.Y);
            float half = q.Form.Half, end = q.Form.Ends, rear = q.Form.Back;
            for (float x = -half; x <= half; x += 2f)
                foreach (float z in q.Form.Grand ? new[] { math.abs(x) > end ? q.Form.WingFront : -3.4f, 14f, 24f, 36f, 48f, 60f, 72f, 84f, rear } : new[] { math.abs(x) > end ? 2.5f : -2f, 14f, rear }) if (Crossing.On(m_Under, its, N(on(x, z)), BesideHall, out _)) return true;
            foreach (float x in new[] { -end, end }) for (float z = -1.4f; z < q.Form.WingFront; z += 2f) if (Crossing.On(m_Under, its, N(on(x, z)), BesideHall, out _)) return true;     // the sides of the porch, before the wings
            foreach (float x in new[] { -half, half }) for (float z = q.Form.WingFront; z < rear; z += 2f) if (Crossing.On(m_Under, its, N(on(x, z)), BesideHall, out _)) return true;
            if (q.Form.Turn != 0) foreach (float3 p in LotOf(q.Form, on, m_Under.Line.Origin.Y)) if (Crossing.On(m_Under, its, N(p), 0.5f, out _)) return true;
            return false;
        }

        /// <summary>The way in on the other side is as at any elevated station.</summary>
        private bool Behind(Alignment bent, Layout plan, int front, out float depth)
        {
            depth = Walkways.FullDepth;
            if (m_Site.OnSquare(bent, plan, -front) != Site.Thing.Nothing)
            {
                depth = math.floor(m_Site.Depth(bent, plan, -front) * 10f + 0.01f) / 10f;
                if (depth < Walkways.LeastDepth) { depth = Walkways.FullDepth; m_NoExit = ("道路や線路が近すぎます", En("a road or track is too close")); return false; }
                if (m_Site.Built(bent, plan, -front, depth)) { depth = Walkways.FullDepth; m_NoExit = ("建物があります", En("a building is in the way")); return false; }
            }
            float off = OffGround(bent, plan, -front, depth);
            m_Uneven = off > 1f && off <= 2f;
            if (off <= 2f) return true;
            depth = Walkways.FullDepth;
            m_NoExit = ($"地面との段差が {off:0.0} m あります。ならすと付けられます", En($"the ground height differs by {off:0.0} m; it can be added once the ground is level"));
            return false;
        }

        private float RoadHigh(Alignment bent, Layout plan, int side, Flank q, float floor)
        {
            if (q != null && q.Form.Turn != 0) return QuarterToRoad(q.Form, OnFlank(q, bent, floor), floor, true);
            m_Site.Out = q?.Aside ?? 0f;
            try { return m_Site.ToRoad(bent, plan, side, true); }
            finally { m_Site.Out = 0f; }
        }

        private void DrawFlank(Paint buffer, StationShape.Section o, Color hall, float floor)
        {
            Flank q = o.Spec.Flank;
            Func<float, float, float3> on = OnFlank(q, o.Bent, floor);
            if (q.Form.Turn != 0) { DrawQuarter(buffer, q.Form, on, hall, Flank.Lobby, Flank.Half); return; }
            void Bar(float3 a, float3 b, float wide) => buffer.DrawCurve(hall, hall, 0f, OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), wide, default);
            float rear = q.Form.Back, middle = (rear - q.Form.Porch) / 2f, wing = (q.Form.WingFront + q.Form.WingBack) / 2f;
            Bar(on(-q.Form.Ends, middle), on(q.Form.Ends, middle), q.Form.Deep);
            if (q.Form.Wing > 0f) foreach (int g in new[] { -1, 1 }) Bar(on(g * q.Form.Ends, wing), on(g * q.Form.Half, wing), q.Form.WingBack - q.Form.WingFront);
            Bar(on(0f, rear), on(0f, rear + Flank.Lobby), Flank.Half * 2f);
        }
    }
}
