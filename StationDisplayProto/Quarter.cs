using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Rendering;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using Color = UnityEngine.Color;
using V3 = System.Numerics.Vector3;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>The classic hall that is turned by a quarter (ClassicForm.Turn): its front looks along the tracks, and the lot with the street is there.</summary>
    public partial class StationToolSystem
    {
        /// <summary>How long the hall under the tracks is made. One that a turned hall stands beside is always as short as possible: it would reach past the street.</summary>
        private float HallExtra => Settings.Building == Building.Classic && Settings.ClassicQuarter != 0 && m_Role != Role.Lower ? 0f : Settings.Extra;

        /// <summary>Places on the map in the frame of the plan of the hall beside these platforms (spec.Ahead is that hall): x along its front, z from the columns inwards.</summary>
        private static Func<float, float, float3> OnQuarter(StationSpec spec, Alignment bent, int side)
        {
            TurnedPlace t = ModernStation.Turned(spec, side, bent);
            return (x, z) => F(StationShape.ToMap(bent, t.At(x, z)));
        }

        /// <summary>The lot before the columns, that high.</summary>
        private static List<float3> LotOf(ClassicForm c, Func<float, float, float3> on, float y)
        {
            var r = new List<float3>();
            float wide = Walkways.LotWidth * 4f, deep = Walkways.LotDepth * 4f;
            for (int i = 0; i <= 8; i++)
                for (int j = 0; j <= 4; j++)
                {
                    float3 p = on(math.lerp(-wide, wide, i / 8f), c.LotZ + math.lerp(-deep, deep - 0.3f, j / 4f));
                    p.y = y;
                    r.Add(p);
                }
            return r;
        }

        /// <summary>From the front edge of the lot to the nearest street.</summary>
        private float QuarterToRoad(ClassicForm c, Func<float, float, float3> on, float y, bool streets)
        {
            float3 from = on(0f, c.LotZ - Walkways.LotDepth * 4f);
            float2 away = math.normalizesafe(from.xz - on(0f, c.LotZ).xz);
            from.y = y;
            return m_Site.ToRoad(from, away, streets);
        }

        /// <summary>The same for the station shown, whose hall is a turned one on this side.</summary>
        private float QuarterToRoad(StationSpec spec, Alignment bent, int side)
        {
            float y = bent.Origin.Y + (spec.Flank != null ? spec.Floor : spec.Street);
            return QuarterToRoad(spec.Dress.Classic, spec.Flank != null ? OnFlank(spec.Flank, bent, y) : OnQuarter(spec, bent, side), y, true);
        }

        private void DrawQuarter(Paint buffer, ClassicForm c, Func<float, float, float3> on, Color hall, float neck, float half)
        {
            void Bar(float3 a, float3 b, float wide, Color color) => buffer.DrawCurve(color, color, 0f, OverlayRenderSystem.StyleFlags.Projected, new Bezier4x3(a, math.lerp(a, b, 1f / 3f), math.lerp(a, b, 2f / 3f), b), wide, default);
            float deep = c.Back + c.Porch, middle = (c.Back - c.Porch) / 2f;
            Bar(on(-c.Ends, middle), on(c.Ends, middle), deep, hall);
            if (c.Wing > 0f) foreach (int g in new[] { -1, 1 }) Bar(on(g * c.Ends, (c.WingFront + c.WingBack) / 2f), on(g * c.Half, (c.WingFront + c.WingBack) / 2f), c.WingBack - c.WingFront, hall);
            Bar(on(c.GateEnd * c.Half, c.GateMid), on(c.GateEnd * (c.Half + neck), c.GateMid), half * 2f, hall);
            Bar(on(0f, c.LotZ - Walkways.LotDepth * 4f), on(0f, c.LotZ + Walkways.LotDepth * 4f), Walkways.LotWidth * 8f, m_Allowed ? s_Square : Bad);
        }

        /// <summary>All places the ground of which is levelled for such a hall beside elevated tracks, 3 m apart, and whether each is out under the tracks.</summary>
        private static List<(float3 At, bool Under)> GroundOf(Flank q, Alignment bent, Layout plan, Func<float, float, float3> on, float extra)
        {
            ClassicForm c = q.Form;
            float3 lot = on(0f, c.LotZ);
            float2 z = math.normalizesafe(on(0f, c.LotZ - 200f).xz - lot.xz), x = new float2(z.y, -z.x);       // as the building itself lies, see QuarterGround; from far away, as places on the map are not that exact
            float2 In(float3 p) => new float2(math.dot(p.xz - lot.xz, x), math.dot(p.xz - lot.xz, z));
            QuarterGround ground = QuarterGround.Of(c, new float2(Walkways.LotWidth, Walkways.LotDepth) * 4f, (u, v) => In(on(u, v)), (u, v) => In(F(StationShape.ToMap(bent, bent.Map(new V3(u, 0f, v))))), Viaduct.HallX(plan), Viaduct.End(extra));
            float side = math.sign(In(on(c.GateEnd, 0f)).x), beyond = c.Half + Flank.Lobby;
            return ground.Places(3f).ConvertAll(p => (new float3(lot.x + x.x * p.x + z.x * p.y, lot.y, lot.z + x.y * p.x + z.y * p.y), p.x * side > beyond));
        }
    }

    /// <summary>
    /// The ground levelled for a classic hall turned by a quarter beside elevated tracks, in the frame of the building (from the middle of the lot, z towards the street): an
    /// outline of eight corners as BuildingTerraformData has it, x at the back, the sides and the front, z on the left, in the middle and on the right.
    /// </summary>
    internal struct QuarterGround
    {
        public float3 X0, X1, Z0, Z1;

        /// <summary>"at": from the plan of the hall; "track": from the tracks, whose hall reaches "wide" to both sides and "end" both ways; "half": of the lot.</summary>
        public static QuarterGround Of(ClassicForm c, float2 half, Func<float, float, float2> at, Func<float, float, float2> track, float wide, float end)
        {
            float2 a = at(-c.Half - 0.4f, c.Back + 0.4f), b = at(c.Half + 0.4f, -c.Porch - 0.3f), low = math.min(a, b), high = math.max(a, b), lot = half - 0.2f;
            int g = at(c.GateEnd * c.Half, 0f).x > 0f ? 1 : -1;        // where the tracks are, seen from behind
            float far = 0f, z0 = float.MaxValue, z1 = float.MinValue;
            for (int i = 0; i <= 12; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    float2 p = track(side * wide, end * (i / 6f - 1f));
                    far = math.max(far, g * p.x + 0.4f); z0 = math.min(z0, p.y - 0.4f); z1 = math.max(z1, p.y + 0.4f);
                }
            float corner = g > 0 ? high.x : -low.x;
            far = math.max(far, corner);
            // from the lot past the corner of the hall
            z1 = math.min(lot.y, math.max(z1, high.y + (high.y - lot.y) * (far - corner) / math.max(1f, corner - lot.x)));
            float back = math.min(low.y, z0);
            z0 = math.max(z0, back);
            return new QuarterGround
            {
                X0 = g > 0 ? new float3(low.x, low.x, -lot.x) : new float3(low.x, -far, -lot.x),
                X1 = g > 0 ? new float3(high.x, far, lot.x) : new float3(high.x, high.x, lot.x),
                Z0 = g > 0 ? new float3(back, back, z0) : new float3(z0, back, back),
                Z1 = g > 0 ? new float3(high.y, lot.y, z1) : new float3(z1, lot.y, high.y),
            };
        }

        /// <summary>Places all over it, at most so far apart, its corners and edges among them.</summary>
        public List<float2> Places(float step)
        {
            var edge = new[] { new float2(X0.x, Z0.y), new float2(X1.x, Z0.y), new float2(X1.y, Z0.z), new float2(X1.y, Z1.z), new float2(X1.z, Z1.y), new float2(X0.z, Z1.y), new float2(X0.y, Z1.x), new float2(X0.y, Z0.x) };
            var r = new List<float2>();
            for (int i = 0; i < edge.Length; i++)
            {
                float2 a = edge[i], b = edge[(i + 1) % edge.Length];
                int n = math.max(1, (int)math.ceil(math.distance(a, b) / step));
                for (int k = 0; k < n; k++) r.Add(math.lerp(a, b, k / (float)n));
            }
            float2 low = new float2(math.cmin(X0), math.cmin(Z0)), high = new float2(math.cmax(X1), math.cmax(Z1));
            for (float x = low.x + step / 2f; x < high.x; x += step)
                for (float y = low.y + step / 2f; y < high.y; y += step)
                {
                    bool inside = false;
                    for (int i = 0, j = edge.Length - 1; i < edge.Length; j = i++)
                        if (edge[i].y > y != edge[j].y > y && x < edge[j].x + (edge[i].x - edge[j].x) * (y - edge[j].y) / (edge[i].y - edge[j].y)) inside = !inside;
                    if (inside) r.Add(new float2(x, y));
                }
            return r;
        }
    }
}
