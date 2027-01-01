using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Where the lower tracks of a building round two crossing tracks end soon after the crossing: a hall across their end, behind the buffers.
    /// The platforms go on up to it, and people walk from them through the gates and down to the street without a stair. It is the far hall
    /// (ModernStation.FarHall) turned by a quarter, as wide as the building. The tracks end HeadTrack beyond the end of the lower line, as at a terminus.
    /// </summary>
    public sealed partial class Cross
    {
        /// <summary>Street: the ground before its steps, from the track at the end of the platforms. Reach: from the foot of the steps to the end of the path.</summary>
        public readonly struct EndHall
        {
            public readonly float Street, Reach;
            public EndHall(float street, float reach = Entry.Usual) { Street = MathF.Round(street, 2); Reach = MathF.Round(Math.Clamp(reach, Entry.Least, Entry.Usual), 2); }
        }

        /// <summary>The farthest that such a hall may be from the edge of what is above.</summary>
        const float EndMost = 34f;

        /// <summary>From the end of the platforms to the foot of its steps, and to the end of the path.</summary>
        public static float EndFoot(StationSpec s, float street) => ModernStation.EndRoom + ModernStation.FarSteps(s, street);
        public static float EndDeep(StationSpec s, EndHall e) => EndFoot(s, e.Street) + e.Reach;

        /// <summary>That hall when the ground before it is so high; null when there is no place for it: the tracks go on too far, or end below the upper station.</summary>
        public EndHall? EndFor(float street, float reach = Entry.Usual) { if (Around == null) return null; var e = new EndHall(street, reach); return EndFits(Around, e, 0f) == null ? e : (EndHall?)null; }

        /// <summary>Why it does not fit; null when it does.</summary>
        string EndFits(Cover o, EndHall e, float give)
        {
            float back = _low.Z1 + ModernStation.HeadGap, edge = o.Wings[1].Whole(o.X0, o.X1), h = Lower.Spec.PlatformTop; if (!(e.Street > -ModernStation.GateLow(h) - 0.02f && e.Street < h + 0.17f)) return "the ground before it";      // first: how far its steps go depends on that
            if (back < edge + 0.6f - give) return "the end is below the upper station"; if (back > edge + EndMost + give) return "the end is too far away";
            if (o.X1 - o.X0 < 9f) return "too narrow";
            // not where the hall of the upper station is, nor on the squares before it
            float hall = Viaduct.End(_upper.Extra) + 0.8f - give, side = Viaduct.HallX(_upper.Plan) + 0.8f - give; foreach (Vector3 p in EndGround(o, e)) if (_above.Locate(p, out float x, out _, out float z, 500f) && MathF.Abs(z) < hall && (MathF.Abs(x) < side || MathF.Abs(z) < Walkways.LotWidth * 4f && MathF.Abs(x) < _upper.Plan.SquareX1 && _upper.Spec.Exit(MathF.Sign(x)))) return "the hall of the upper station";
            return null;
        }

        /// <summary>A place of that hall in the map: so far beyond the end of the platforms and to the right of its middle, at the height of the track there. It does not follow the tracks.</summary>
        public Vector3 EndAt(float beyond, float aside) => EndAt(Around, beyond, aside);
        Vector3 EndAt(Cover o, float beyond, float aside) { Vector3 p = ModernStation.InEnd(_low, o, _low.Z1 + ModernStation.HeadGap, beyond, aside); p.Y = _low.Rise(_low.Z1 + ModernStation.HeadGap); return StationShape.ToMap(_low, p); }

        /// <summary>Places in the map, at the height of the ground before it: all of the hall, its steps and the small square.</summary>
        public List<Vector3> EndGround(EndHall e) => EndGround(Around, e);
        List<Vector3> EndGround(Cover o, EndHall e)
        {
            var r = new List<Vector3>(); float half = (o.X1 - o.X0) / 2f + 0.3f, front = EndFront, deep = EndDeep(Lower.Spec, e);
            for (float x = 0.5f; x < deep + 1f; x += 1f) { float u = MathF.Min(x, deep); float w = u < front ? half : MathF.Min(half, 8.4f); int n = (int)MathF.Ceiling(w / 1.2f); for (int i = -n; i <= n; i++) { Vector3 p = EndAt(o, u, w * i / n); p.Y += e.Street; r.Add(p); } } return r;
        }
        /// <summary>From the end of the platforms to its front wall.</summary>
        public static float EndFront => ModernStation.EndRoom + ModernStation.FarDeepness;

        /// <summary>Is a place of the lower station, or of the map, in it, on the steps and the square before it, or on the platforms beyond the end of their line?</summary>
        public bool InEnd(float x, float z, float more) => Kept.Ending != null && InEnd(Up(x, 0f, z), more);
        public bool InEnd(Vector3 map, float more)
        {
            if (!(Kept.Ending is EndHall e)) return false; Vector3 a = EndAt(0f, 0f), d = EndAt(1f, 0f) - a, q = map - a; float u = q.X * d.X + q.Z * d.Z, v = MathF.Abs(q.Z * d.X - q.X * d.Z), half = (Around.X1 - Around.X0) / 2f;
            return u > -ModernStation.HeadGap - 0.5f && u < EndDeep(Lower.Spec, e) + more && v < (u < EndFront + more ? half : MathF.Min(half, 6.5f)) + more;
        }
    }

    public static partial class ModernStation
    {
        /// <summary>Between the platforms and the place where the far hall would begin: room to walk along the gates.</summary>
        public const float EndRoom = 2.2f;
        public static float FarSteps(StationSpec s, float street) => GateFoot(s, street) + FarMore;

        /// <summary>In the frame of the lower line before it is set at a height; the building is rigid there.</summary>
        internal static Vector3 InEnd(Alignment line, Cross.Cover o, float back, float beyond, float aside)
        {
            float cx = (o.X0 + o.X1) / 2f; return line.Plain(new Vector3(cx + aside + (line.Strays ? line.Stray(new Vector3(cx, 0f, back)) : 0f), 0f, back + beyond));
        }

        static void EndHouse(MeshBuilder b, StationSpec s)
        {
            if (!(s.Under?.Kept.Ending is Cross.EndHall e) || !(s.Under.Around is Cross.Cover o)) return; float back = s.PlatformEnd, half = (o.X1 - o.X0) / 2f, cx = (o.X0 + o.X1) / 2f; Layout plan = s.Plan;
            b.X = Matrix4x4.Identity; Buffers(b, s);
            // x away from the platforms, z across them
            b.Level = true; b.X = new Matrix4x4(0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, -1f, 0f, 0f, 0f, cx, b.A.Rise(back), back, 1f); b.Hold(P(0f, 0f, 0f)); FarRoom(b, s, EndRoom, EndRoom, 0.18f, 0f, half, e.Street, FarCeiling(s, back) - b.A.Rise(back));
            // a balustrade behind the tracks
            float floor = s.PlatformTop + 0.004f, from = o.X0; for (int i = 0; i <= plan.Platforms.Length; i++) { float to = i == plan.Platforms.Length ? o.X1 : plan.Platforms[i].X0; if (to - from > 0.9f) Guard(b, P(0.12f, floor, cx - from - 0.3f), P(0.12f, floor, cx - to + 0.05f)); if (i < plan.Platforms.Length) from = plan.Platforms[i].X1; }
            b.Release(); b.Level = false; b.X = Matrix4x4.Identity;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the lower platforms on into the hall across their end, through the gates and down to the street.</summary>
        void EndWays(StationSpec s)
        {
            if (!(s.Under.Kept.Ending is Cross.EndHall e)) return; Cross.Cover o = s.Under.Around; float cx = (o.X0 + o.X1) / 2f, back = s.PlatformEnd, y = s.PlatformTop, low = e.Street;
            Vector3 X(float x, float h, float u) { Vector3 p = ModernStation.InEnd(_line, o, back, u, x - cx); p.Y = _line.Rise(back) + h; return ToBuilding(p); }
            void Go(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            int centre = Gather(s, cx, (x, h, u) => X(x, y + h, u), 1.45f, Go); float foot = Cross.EndFoot(s, low), top0 = Cross.EndFoot(s, y); int top = Node(), bottom = Node();
            Go(centre, top, X(cx, y, 1.45f), X(cx, y, top0)); if (foot - top0 < 0.5f) Go(top, bottom, X(cx, y, top0), X(cx, low, foot + 1.1f)); else { int end = Node(); Go(top, bottom, X(cx, y, top0), X(cx, low, foot + 0.1f)); Go(bottom, end, X(cx, low, foot + 0.1f), X(cx, low, foot + 1.1f)); }
            const float inset = 0.3f; float last = foot + e.Reach, half = MathF.Min(6.5f, (o.X1 - o.X0) / 2f), z0 = foot + inset, z1 = last - inset;
            Squares.Add(new[] { X(cx - half, low, z0), X(cx - half, low, z1), X(cx + half, low, z1), X(cx + half, low, z0) });
            Vector3 pa = X(cx, low, last - 1.5f), pd = X(cx, low, last); Paths.Add(new Ground { A = pa, B = Vector3.Lerp(pa, pd, 1f / 3f), C = Vector3.Lerp(pa, pd, 2f / 3f), D = pd });
        }

        /// <summary>From every platform into a hall across their end, and along it to its middle; the node there. X: (across, up from the floor, into the hall).</summary>
        int Gather(StationSpec s, float middle, Func<float, float, float, Vector3> X, float passage, Action<int, int, Vector3, Vector3> go)
        {
            int centre = Node(), before = -1; float at = 0f; bool passed = false; Vector3 mid = X(middle, 0f, passage);
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float x = p.Island ? p.Middle + MathF.Min(0.9f, p.Width * 0.2f) : p.Left >= 0 ? p.X0 + 2.6f : p.X1 - 2.6f; bool here = MathF.Abs(x - middle) < 1.2f; int start = Node(), node = here ? centre : Node(); Vector3 to = here ? mid : X(x, 0f, passage);
                go(start, node, M(x, s.PlatformTop, s.Z1 - 2.6f), to);
                if (!passed && x > middle && !here) { if (before >= 0) go(before, centre, X(at, 0f, passage), mid); before = centre; at = middle; passed = true; }
                if (before >= 0) go(before, node, X(at, 0f, passage), to); if (here) passed = true; before = node; at = here ? middle : x;
            }
            if (!passed) go(before, centre, X(at, 0f, passage), mid); return centre;
        }
    }
}
