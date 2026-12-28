using Colossal.Mathematics;
using Game.Net;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>
    /// Makes the place where two nets of tracks meet longer, so that the tracks go over to the side bit by bit. Both nets are cut back and what is between them is
    /// made again in the way the game makes it (GeometrySystem.CalculateMiddleSegment): the rails the game lays there afterwards lie on it exactly.
    /// The idea is that of this author's Replace Any Road Stretch, where roads change their number of lanes.
    /// </summary>
    public static class JointShape
    {
        public enum Result { Done, Bend, NoGap, LongEnough, NoRoom }

        /// <summary>One of the nets, from the joint on: its half next to the joint and the other one, and how many metres of it may go into the joint; less than 0: so many metres of the joint go back to it.</summary>
        public struct Side
        {
            public Segment Near, Far;
            public float Room;

            /// <summary>The net's own curve, from the joint on. Only needed where "Room" is less than 0.</summary>
            public Bezier4x3 Line;

            /// <summary>"whole": nothing at its other end needs any of it.</summary>
            public Side(Segment near, Segment far, bool whole) { Near = near; Far = far; Line = default; Room = whole ? math.max(0f, Length(near) + Length(far) - Spare) : Length(near) * Shared; }
        }

        /// <summary>Metres of a net that always stay as they are, and how much of a half may go when there is a joint at the other end too.</summary>
        public const float Spare = 6f, Shared = 0.85f;

        /// <summary>Metres that a net's half of the joint has at least where "divide" is given.</summary>
        private const float LeastHalf = 0.5f;

        /// <summary>
        /// "nodeA" and "nodeB" are what the game made between the two nets. "wantA" and "wantB": how far the new part is to reach from halfway between them; "share": what one of the
        /// nets has no room for is taken from the other. "divide": where the halves of the two nets meet, as metres from where the first net begins now, less than 0: from where the other one does; not a number: halfway.
        /// "heights": the lowest and the highest that the new part may be, for the rails on it.
        /// </summary>
        public static Result Stretch(ref Side a, ref Side b, ref EdgeNodeGeometry nodeA, ref EdgeNodeGeometry nodeB, float wantA, float wantB, bool share, float divide, out float reached, out float2 heights)
        {
            reached = 0f; heights = 0f;
            float3 mouthA = Middle(a.Near, 0f), mouthB = Middle(b.Near, 0f);
            float2 outA = math.normalizesafe((Middle(a.Near, 0.25f) - mouthA).xz), outB = math.normalizesafe((Middle(b.Near, 0.25f) - mouthB).xz);
            if (math.dot(outA, outB) > -0.75f) return Result.Bend;
            float2 way = math.normalizesafe(outB - outA);
            float gap = math.dot((mouthB - mouthA).xz, way);
            if (math.min(math.dot((b.Near.m_Right.a - a.Near.m_Left.a).xz, way), math.dot((b.Near.m_Left.a - a.Near.m_Right.a).xz, way)) < 0.25f) return Result.NoGap;
            wantA = math.max(0f, wantA - gap * 0.5f); wantB = math.max(0f, wantB - gap * 0.5f);
            float more = wantA + wantB;
            bool back = a.Room < 0f || b.Room < 0f;
            if (more < 1f && !back) return Result.LongEnough;
            float cutA = math.min(wantA, a.Room), cutB = math.min(share ? more - cutA : wantB, b.Room);
            if (share) cutA = math.min(more - cutB, a.Room);
            if (back)
            {
                // it never gets shorter than the game made it
                if (cutA + cutB < 0f) { if (a.Room < 0f) cutA = math.min(0f, -cutB); else cutB = math.min(0f, -cutA); }
                if (more < 1f && math.min(cutA, cutB) > -0.3f) return Result.LongEnough;
            }
            else if (cutA + cutB < math.min(2f, more)) return Result.NoRoom;

            heights = new float2(float.MaxValue, float.MinValue);
            Include(ref heights, a.Near); Include(ref heights, b.Near);
            Include(ref heights, nodeA.m_Left); Include(ref heights, nodeA.m_Right); Include(ref heights, nodeB.m_Left); Include(ref heights, nodeB.m_Right);

            var fromA = new Mouth(a.Near, nodeA); var fromB = new Mouth(b.Near, nodeB);
            Side restA = Cut(a, cutA), restB = Cut(b, cutB);
            if (!Same(restA.Far, a.Far)) Include(ref heights, a.Far);
            if (!Same(restB.Far, b.Far)) Include(ref heights, b.Far);

            // the left side of the one is the right side of the other
            Bezier4x3 l = Curve(fromA, restA.Near, 0, fromB, restB.Near, 3, heights), m1 = Curve(fromA, restA.Near, 1, fromB, restB.Near, 2, heights);
            Bezier4x3 m2 = Curve(fromA, restA.Near, 2, fromB, restB.Near, 1, heights), r = Curve(fromA, restA.Near, 3, fromB, restB.Near, 0, heights);
            float whole = math.max(1f, gap + cutA + cutB), at = float.IsNaN(divide) ? 0.5f : math.clamp(divide >= 0f ? math.max(LeastHalf, divide + cutA) / whole : 1f - math.max(LeastHalf, cutB - divide) / whole, 0.01f, 0.99f);
            EdgeNodeGeometry newA = Put(nodeA, First(l, at), First(m1, at), First(m2, at), First(r, at)), newB = Put(nodeB, Last(r, at), Last(m2, at), Last(m1, at), Last(l, at));
            if (Folded(newA.m_Left) || Folded(newA.m_Right) || Folded(newB.m_Left) || Folded(newB.m_Right)) return Result.Bend;
            a = restA; b = restB; nodeA = newA; nodeB = newB;
            reached = gap + cutA + cutB;
            return Result.Done;
        }

        /// <summary>Without so much of it. When next to nothing of the half next to the joint would be left it is given half of what is left of the other one.</summary>
        private static Side Cut(Side s, float metres)
        {
            if (metres < -0.01f) { s.Near = Extend(s.Near, -metres, s.Line); return s; }
            if (metres <= 0.01f) return s;      // nothing is to be taken, however short that half is
            float half = Length(s.Near);
            if (metres < half - 1.5f) { s.Near = Cut(s.Near, metres); return s; }
            Segment rest = Cut(s.Far, math.max(0f, metres - half));
            s.Near = Measure(new Segment { m_Left = MathUtils.Cut(rest.m_Left, new float2(0f, 0.5f)), m_Right = MathUtils.Cut(rest.m_Right, new float2(0f, 0.5f)) });
            s.Far = Measure(new Segment { m_Left = MathUtils.Cut(rest.m_Left, new float2(0.5f, 1f)), m_Right = MathUtils.Cut(rest.m_Right, new float2(0.5f, 1f)) });
            return s;
        }

        /// <summary>Where the four curves of the part between begin at the mouth of a net: as a share of the way across it, from the left of who goes into the joint, and over it.</summary>
        private readonly struct Mouth
        {
            private readonly float4 m_Across, m_Over;

            public Mouth(Segment net, EdgeNodeGeometry node)
            {
                float3 left = net.m_Right.a, right = net.m_Left.a;
                float2 across = (right - left).xz;
                float all = math.max(1e-4f, math.lengthsq(across));
                float2 One(float3 p) { float t = math.dot((p - left).xz, across) / all; return new float2(t, p.y - math.lerp(left.y, right.y, t)); }
                float2 a = One(node.m_Left.m_Left.a), b = One(node.m_Left.m_Right.a), c = One(node.m_Right.m_Left.a), d = One(node.m_Right.m_Right.a);
                m_Across = new float4(a.x, b.x, c.x, d.x); m_Over = new float4(a.y, b.y, c.y, d.y);
            }

            /// <summary>The place at the mouth of the net as it is now, and the way into the joint there.</summary>
            public (float3 At, float3 In) this[Segment net, int which]
            {
                get
                {
                    Bezier4x3 c = MathUtils.Lerp(net.m_Right, net.m_Left, m_Across[which]);
                    float3 way = MathUtils.StartTangent(c);
                    way = -MathUtils.Normalize(way, way.xz);
                    way.y = math.clamp(way.y, -1f, 1f);
                    c.a.y += m_Over[which];
                    return (c.a, way);
                }
            }
        }

        private static Bezier4x3 Curve(Mouth from, Segment a, int i, Mouth to, Segment b, int j, float2 heights)
        {
            var (p, start) = from[a, i]; var (q, end) = to[b, j];
            Bezier4x3 c = NetUtils.FitCurve(p, start, -end, q);
            // Where the nets meet on a crest the curve would rise over it: the ground is made up to it, the nets are set on that ground, and it rises again, frame by frame.
            Limit(ref c, heights);
            return c;
        }

        /// <summary>Keeps what is between the ends of a curve from going lower or higher.</summary>
        public static void Limit(ref Bezier4x3 c, float2 heights)
        {
            float low = math.min(heights.x, math.min(c.a.y, c.d.y)), high = math.max(heights.y, math.max(c.a.y, c.d.y));
            c.b.y = math.clamp(c.b.y, low, high); c.c.y = math.clamp(c.c.y, low, high);
        }

        private static Bezier4x3 First(Bezier4x3 c, float to) => MathUtils.Cut(c, new float2(0f, to));
        private static Bezier4x3 Last(Bezier4x3 c, float from) => MathUtils.Invert(MathUtils.Cut(c, new float2(from, 1f)));

        private static EdgeNodeGeometry Put(EdgeNodeGeometry n, Bezier4x3 left, Bezier4x3 middleLeft, Bezier4x3 middleRight, Bezier4x3 right)
        {
            // what the game added to the box for things under and over the net
            float2 was = new float2(float.MaxValue, float.MinValue), now = was;
            Include(ref was, n.m_Left); Include(ref was, n.m_Right);
            float2 more = new float2(math.min(0f, n.m_Bounds.min.y - was.x), math.max(0f, n.m_Bounds.max.y - was.y));
            n.m_Left = Measure(new Segment { m_Left = left, m_Right = middleLeft });
            n.m_Right = Measure(new Segment { m_Left = middleRight, m_Right = right });
            n.m_Middle = MathUtils.Lerp(middleLeft, middleRight, 0.5f);
            Include(ref now, n.m_Left); Include(ref now, n.m_Right);
            Bounds3 box = MathUtils.Bounds(left) | MathUtils.Bounds(right) | MathUtils.Bounds(middleLeft) | MathUtils.Bounds(middleRight);
            box.min.y = now.x + more.x; box.max.y = now.y + more.y;
            n.m_Bounds |= box;
            return n;
        }

        /// <summary>Its left side is not on the left all along: wide nets in a narrow bend.</summary>
        private static bool Folded(Segment s)
        {
            for (int i = 0; i <= 8; i++)
            {
                float2 across = (MathUtils.Position(s.m_Right, i / 8f) - MathUtils.Position(s.m_Left, i / 8f)).xz, along = (MathUtils.Tangent(s.m_Left, i / 8f) + MathUtils.Tangent(s.m_Right, i / 8f)).xz;
                if (along.x * across.y - along.y * across.x > 0f) return true;
            }
            return false;
        }

        /// <summary>The same half seen from its other end.</summary>
        public static Segment Turn(Segment s) => new Segment { m_Left = MathUtils.Invert(s.m_Right), m_Right = MathUtils.Invert(s.m_Left), m_Length = s.m_Length.yx };

        private static Segment Measure(Segment s) { s.m_Length = new float2(MathUtils.Length(s.m_Left), MathUtils.Length(s.m_Right)); return s; }

        private static float3 Middle(Segment s, float t) => (MathUtils.Position(s.m_Left, t) + MathUtils.Position(s.m_Right, t)) * 0.5f;

        public static float Length(Segment s) => MathUtils.Length(MathUtils.Lerp(s.m_Left, s.m_Right, 0.5f));

        private static Segment Cut(Segment s, float metres)
        {
            if (metres <= 0.01f) return s;
            Bezier4x3 middle = MathUtils.Lerp(s.m_Left, s.m_Right, 0.5f);
            float low = 0f, high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float t = (low + high) * 0.5f;
                if (MathUtils.Length(MathUtils.Cut(middle, new float2(0f, t))) < metres) low = t; else high = t;
            }
            var rest = new float2((low + high) * 0.5f, 1f);
            return Measure(new Segment { m_Left = MathUtils.Cut(s.m_Left, rest), m_Right = MathUtils.Cut(s.m_Right, rest) });
        }

        /// <summary>
        /// The half of a net next to a joint, so many metres longer towards that. "line": the net's own curve, from the joint on. The sides are made from it again as the game makes them
        /// (NetUtils.OffsetCurveLeftSmooth); to follow what is left of them back over their beginnings is not exact enough far from the middle of the map.
        /// The rails come back to the height of the net's own line at its end: the game lays them higher or lower only over a node.
        /// </summary>
        public static Segment Extend(Segment s, float metres, Bezier4x3 line)
        {
            if (metres <= 0.01f) return s;
            MathUtils.Distance(line.xz, Middle(s, 0f).xz, out float now);
            float to = MathUtils.Length(line.xz, new Bounds1(0f, now)) - metres, low = 0f, high = now;
            if (to <= 0f) high = 0f;
            else for (int i = 0; i < 24; i++) { float t = (low + high) * 0.5f; if (MathUtils.Length(line.xz, new Bounds1(0f, t)) < to) low = t; else high = t; }
            return Measure(new Segment { m_Left = Again(s.m_Left, line, high), m_Right = Again(s.m_Right, line, high) });
        }

        /// <summary>One side of a net from there on ("from", on the net's own curve) to where it ends now.</summary>
        private static Bezier4x3 Again(Bezier4x3 side, Bezier4x3 line, float from)
        {
            MathUtils.Distance(line.xz, side.d.xz, out float to);
            float2 Left(float t) => MathUtils.Left(math.normalizesafe(MathUtils.Tangent(line, t).xz));
            float3 end = MathUtils.Position(line, to);
            float aside = math.dot(side.d.xz - end.xz, Left(to)), over = side.d.y - end.y;
            float3 At(float t)
            {
                float3 p = MathUtils.Position(line, t);
                p.xz += Left(t) * aside;
                p.y += over * math.saturate(t / math.max(1e-3f, to));
                return p;
            }
            float3 begins = MathUtils.Tangent(line, from), ends = MathUtils.EndTangent(side);
            begins = MathUtils.Normalize(begins, begins.xz); begins.y = math.clamp(begins.y, -1f, 1f);
            ends = MathUtils.Normalize(ends, ends.xz); ends.y = math.clamp(ends.y, -1f, 1f);
            return NetUtils.FitCurve(At(from), begins, At((from + to) * 0.5f), ends, side.d);
        }

        private static void Include(ref float2 heights, Segment s) { Include(ref heights, s.m_Left); Include(ref heights, s.m_Right); }
        private static void Include(ref float2 heights, Bezier4x3 c)
        {
            heights.x = math.min(heights.x, math.min(math.min(c.a.y, c.b.y), math.min(c.c.y, c.d.y)));
            heights.y = math.max(heights.y, math.max(math.max(c.a.y, c.b.y), math.max(c.c.y, c.d.y)));
        }

        public static bool Same(Segment x, Segment y) => Same(x.m_Left, y.m_Left) && Same(x.m_Right, y.m_Right);
        public static bool Same(EdgeNodeGeometry x, EdgeNodeGeometry y) => Same(x.m_Left, y.m_Left) && Same(x.m_Right, y.m_Right) && Same(x.m_Middle, y.m_Middle);
        private static bool Same(Bezier4x3 x, Bezier4x3 y) => math.all(x.a == y.a) && math.all(x.b == y.b) && math.all(x.c == y.c) && math.all(x.d == y.d);
    }
}
