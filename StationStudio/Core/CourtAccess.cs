using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public static class DriveOpening
    {
        // Project the two corners of the existing flare onto the near curb.
        // The ordered outline spans just the sidewalk, plus 18 cm at each seam.
        public static Vector3[] Asphalt(Vector3 outer, Vector3 inner, Vector3 curb, Vector2 outward)
        {
            var a = new Vector2(outer.X, outer.Z);
            var b = new Vector2(inner.X, inner.Z);
            var origin = new Vector2(curb.X, curb.Z);
            var along = new Vector2(-outward.Y, outward.X);
            float x0 = Vector2.Dot(a - origin, along), x1 = Vector2.Dot(b - origin, along);
            float d0 = Vector2.Dot(a - origin, outward), d1 = Vector2.Dot(b - origin, outward);
            if (!(MathF.Abs(x1 - x0) >= 2f && MathF.Abs(x1 - x0) <= 16f &&
                  MathF.Min(d0, d1) > -.3f && MathF.Max(d0, d1) <= 15f)) return null;
            const float seam = .18f;
            var over = new Vector3(outward.X, 0f, outward.Y) * seam;
            var axis = new Vector3(along.X, 0f, along.Y);
            var outline = new[] { outer + over, inner + over, curb + axis * x1 - over, curb + axis * x0 - over };
            if (x0 > x1) Array.Reverse(outline);
            return outline;
        }
    }

    public sealed partial class Walkways
    {
        // One chain. Each pair of adjacent pieces shares a path node, including
        // the two ends of each zebra. The ordinary way under the canopy stays open.
        public readonly List<Strip> CourtWalk = new List<Strip>();
        public readonly List<(Vector3 Outer, Vector3 Inner)> DriveOpenings = new List<(Vector3, Vector3)>();

        void CourtAccess(Forecourt f)
        {
            DriveOpenings.Add((f.At(f.Outer[0]), f.At(f.Inner[0])));
            DriveOpenings.Add((f.At(f.Outer[f.Outer.Count - 1]), f.At(f.Inner[f.Inner.Count - 1])));
            if (!f.Crossings) return;
            const float leg = Forecourt.Leg;
            float last = f.Wide - leg;
            float y0 = MathF.Min(f.Street(leg), f.Street(leg + 4f)) + 2.7f;
            float y1 = MathF.Min(f.Street(last), f.Street(last - 4f)) + 2.7f;
            Vector3 Front(float x) => f.At(x, f.Street(x) + 1.35f);
            var points = new List<(Vector3 P, bool Crossing)>();
            void Add(Vector3 p, bool cross = false) => points.Add((p, cross));

            // The square sometimes finishes short of the crossing (a terminus,
            // or an oblique street). In that case use the ramp at this end too.
            void Outside(bool first, float y)
            {
                float side = first ? 1.48f : f.Wide - 1.48f;
                float ramp = first ? f.Deck0 + 1.3f : f.Deck1 - 1.3f;
                Vector3 square = f.At(first ? -2.3f : f.Wide + 2.3f, y);
                bool direct = first == f.First && Rotary.Inside(Squares[0], square, 0.6f);
                var end = direct ? square : f.At(ramp, f.Kerb + 1.5f, Forecourt.Deck);
                if (first) Add(end);
                if (!direct)
                {
                    Vector3 bend = f.At(side, f.Kerb + 1.5f), foot = f.At(side, y);
                    Add(first ? bend : foot);
                    Add(first ? foot : bend);
                }
                if (!first) Add(end);
            }

            // On a shallow lot the turn has already started at the crossing.
            // Intersect each kerb from its street end instead of assuming a
            // rectangular lane. Include the bevel at the inside corner.
            float AtY(List<Vector2> edge, bool first, float y)
            {
                int step = first ? 1 : -1, i = first ? 0 : edge.Count - 1;
                for (; i + step >= 0 && i + step < edge.Count; i += step)
                {
                    Vector2 a = edge[i], b = edge[i + step];
                    if (b.Y > a.Y && a.Y <= y && y <= b.Y)
                        return Vector2.Lerp(a, b, (y - a.Y) / (b.Y - a.Y)).X;
                }
                return edge[i].X;
            }
            float inner0 = AtY(f.Inner, true, y0) + .35f, inner1 = AtY(f.Inner, false, y1) - .35f;
            Outside(true, y0);
            Add(f.At(AtY(f.Outer, true, y0), y0));
            Add(f.At(inner0, y0), true);
            Add(Front(inner0 + 2.5f));
            Add(Front(inner1 - 2.5f));
            Add(f.At(inner1, y1));
            Add(f.At(AtY(f.Outer, false, y1), y1), true);
            Outside(false, y1);
            for (int i = 1; i < points.Count; i++)
            {
                Vector3 a = points[i - 1].P, d = points[i].P;
                CourtWalk.Add(new Strip { Name = points[i].Crossing ? Zebra : null,
                    A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d });
            }

            // Pave the strip between the planting and the street. Follow the
            // actual flares at both mouths, including on left-hand layouts.
            var front = new List<Vector3>();
            int lo = 0, hi = f.Inner.Count - 1;
            bool Before(Vector2 p) => p.Y < f.Street(p.X) + f.GardenFront;
            Vector3 Paved(Vector2 p) => f.At(p.X, MathF.Max(p.Y, f.Street(p.X)));
            while (lo < hi && Before(f.Inner[lo])) front.Add(Paved(f.Inner[lo++]));
            while (hi > lo && Before(f.Inner[hi])) hi--;
            if (hi > lo)
            {
                foreach (float x in new[] { f.Inner[lo].X, f.Inner[hi].X })
                    front.Add(f.At(x, f.Street(x) + f.GardenFront));
                hi++;
            }
            for (; hi < f.Inner.Count; hi++) front.Add(Paved(f.Inner[hi]));
            if (front.Count >= 3) Floors.Add(front.ToArray());
        }
    }
}
