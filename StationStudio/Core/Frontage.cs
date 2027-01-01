using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class Walkways
    {
        // Decorative ground only. Keep the little walking areas, the building
        // lot and the street connections at their original sizes.
        // "facing": for each strip which of its halves is at the station, see Facing.
        public List<Vector3[]> Frontage(StationShape shape, List<Facing> facing = null)
        {
            facing ??= new List<Facing>();
            var result = new List<Vector3[]>();
            if (shape.Spec.Head)
            {
                // At a terminus the street faces the end wall, across the tracks.
                StationSpec s = shape.Spec;
                ModernStation.HeadHalf(s.Plan, out float centre, s.Dress.Classic);
                float half = ModernStation.HeadWidth(s.Plan, s.Dress.Classic) * 4f - .3f;
                // the wings of a grand hall stand far back beside its porch
                float start = s.Dress.Classic is ClassicForm c && c.Grand && c.Wings ? ModernStation.HeadEdge(c) - c.Porch - c.WingFront - .5f : ModernStation.HeadEdge(s.Dress.Classic) - ModernStation.HeadLanding - .15f, end = ModernStation.HeadCells(s.Dress.Classic) * 8f - .3f;
                Vector3 Point(float x, float z) => ToBuilding(InHead(s, centre + x, s.Street - s.PlatformTop, z));
                result.Add(new[] { Point(-half, start), Point(-half, end), Point(half, end), Point(half, start) });
                facing.Add(Facing.End);
            }

            if (_end != null)
            {
                // Before the end wall of the hall, as wide as that, under the tracks.
                float wide = Viaduct.HallX(shape.Plan), a = -wide - _end.Side * _end.X, c = wide - _end.Side * _end.X, near = -LotDepth * 4f - EndDoor.Gap - .15f, far = LotDepth * 4f - .3f;
                result.Add(new[] { new Vector3(a, 0f, near), new Vector3(a, 0f, far), new Vector3(c, 0f, far), new Vector3(c, 0f, near) });
                facing.Add(Facing.End);
            }

            for (int side = -1; side <= 1; side += 2)
            {
                // An entrance anywhere along a side serves its whole length.
                // Keep the depth of the nearest entrance when halls alternate sides.
                foreach (StationShape.Section section in shape.Sections)
                {
                    StationShape.Section exit = null;
                    foreach (var hall in shape.Sections)
                        if (!hall.Spec.Head && !hall.Bare && (hall.Spec.Toward != 0 ? hall.Spec.Exit(side) : hall.Front == side || hall.Back) &&
                            (exit == null || MathF.Abs(hall.At - section.At) < MathF.Abs(exit.At - section.At)))
                            exit = hall;
                    if (exit == null) break;

                    StationSpec s = section.Spec;
                    if (s.Over != null && s.Over.OnWalk(side)) continue;     // the road has a pavement of its own
                    Layout plan = s.Plan;
                    float depth = side == exit.Front && exit.Spec.Toward == 0 && (!exit.Spec.Gate || exit.Spec.Lot) ? FullDepth : exit.Depth;
                    float outer = plan.SquareX0 + depth - .3f;
                    if (ModernStation.HouseOn(exit.Spec, side) && exit.Spec.Ahead == null) outer += ModernStation.HouseOut;
                    // Tuck the inner edge under the platform or retaining wall.
                    float inner = (side > 0 ? plan.RightSide : plan.LeftSide)
                        ? (side > 0 ? plan.Platforms[plan.Platforms.Length - 1].X1 : -plan.Platforms[0].X0) - .15f
                        : side * plan.Tracks[side > 0 ? plan.Tracks.Length - 1 : 0] + 2f;
                    if (s.Cut != null) inner = Cut.Wall(plan, side) + .05f;
                    if (s.Over != null)
                    {
                        // The road is underneath the station, inside the stairs.
                        float edge = s.Over.Reach(side) + Over.Lot;
                        inner = edge + .3f;
                        outer = edge + FullDepth - .3f;
                    }

                    Alignment line = s.Line;
                    Vector3 Point(float x, float z)
                    {
                        Vector3 p = line.Map(new Vector3(side * x, 0f, z));
                        return section == shape.Sections[0] ? ToBuilding(p) : FromMap(StationShape.ToMap(line, p));
                    }
                    // Follow curved and fanning tracks. Overlap only at internal
                    // joins, never beyond the two platform ends.
                    float z0 = s.Z0 - (s.From.HasValue ? .1f : 0f), z1 = s.Z1 + (s.To.HasValue ? .1f : 0f);
                    int steps = Math.Max(1, (int)MathF.Ceiling((z1 - z0) / 4f));
                    var rows = new List<(Vector3 Near, Vector3 Far)>(steps + 1);
                    for (int i = 0; i <= steps; i++)
                    {
                        float z = z0 + (z1 - z0) * i / steps;
                        Vector3 a = Point(inner, z), b = Point(outer, z);
                        // A short rail segment in an old record can double back
                        // over its neighbour. Keep the end but skip overlapping
                        // intermediate rows rather than folding the surface.
                        while (rows.Count > 1)
                        {
                            var last = rows[rows.Count - 1];
                            Vector3 right = side * (b - a);
                            Vector3 forward = new Vector3(-right.Z, 0f, right.X);
                            float min = .25f * forward.Length();
                            if (Vector3.Dot(a - last.Near, forward) > min &&
                                Vector3.Dot(b - last.Far, forward) > min) break;
                            rows.RemoveAt(rows.Count - 1);
                        }
                        rows.Add((a, b));
                    }
                    var strip = new Vector3[2 * rows.Count];
                    for (int i = 0; i < rows.Count; i++)
                    {
                        strip[i] = rows[i].Near;
                        strip[strip.Length - 1 - i] = rows[i].Far;
                    }
                    if (side < 0) Array.Reverse(strip);
                    result.Add(strip);
                    facing.Add(s.Over != null ? side > 0 ? Facing.RightOver : Facing.LeftOver : side > 0 ? Facing.Right : Facing.Left);
                    if (ModernStation.IsTurned(s, side))
                    {
                        // round a hall that is turned: from the strip beside the platforms, which bends with the track, to its far side, which does not
                        ClassicForm c = s.Dress.Classic; TurnedPlace t = ModernStation.Turned(s, side, line); int faces = c.Faces(side); float mid = s.Flank != null ? 0f : ModernStation.GateAt(s), a = -c.Porch, d = c.Back + (shape.Cross?.AtBack != null ? -0.6f : 2f), down = s.Flank != null ? .02f : s.PlatformTop - s.Street; int parts = (int)MathF.Ceiling((d - a) / 4f); var round = new Vector3[2 * parts + 2];
                        Vector3 Far(float x, float z) { Vector3 p = t.At(x, z); p.Y -= down; return section == shape.Sections[0] ? ToBuilding(p) : FromMap(StationShape.ToMap(line, p)); }
                        // where the line across the building at "z" meets that strip
                        Vector3 origin = Far(0f, 0f), deep = Vector3.Normalize(Far(0f, 1f) - origin); Vector3 Beside(float z) { float at = mid + faces * (c.GateMid - z); for (int n = 0; n < 6; n++) at -= faces * (z - Vector3.Dot(Point(outer - .1f, at) - origin, deep)); Vector3 p = Point(outer - .1f, at); p.Y = origin.Y /* on the ground, not at the platforms */; return p; }
                        float edge = c.Turn * (c.Half + 2f);
                        for (int i = 0; i <= parts; i++) { float z = faces > 0 ? d + (a - d) * i / parts : a + (d - a) * i / parts; round[i] = Beside(z); round[round.Length - 1 - i] = Far(edge, z); }
                        if (side < 0) Array.Reverse(round); result.Add(round); facing.Add(side > 0 ? Facing.Right : Facing.Left);
                        // and before its front, all the way to the street there
                        float end = c.LotZ - LotDepth * 4f + .3f; result.Add(edge > 0f ? new[] { Far(edge, a), Far(edge, end), Beside(end), Beside(a) } : new[] { Beside(a), Beside(end), Far(edge, end), Far(edge, a) }); facing.Add(Facing.End); continue;
                    }
                    if (s.Flank is Flank flank && flank.Side == side)
                    {
                        // round the classic hall in front of the tracks
                        float half = flank.Form.Half + (shape.Cross != null ? 0.5f : 2f) /* the lower platforms may be near */, end = plan.SquareX0 + flank.Aside + FullDepth - .3f, from = MathF.Max(z0, -half), to = MathF.Min(z1, half);
                        if (shape.Cross != null)
                        {
                            // never on the platforms or the tracks of the station below
                            StationShape low = shape.Cross.Lower; var its = new Survey(low.Line); Layout under = low.Plan; float a0 = MathF.Min(under.Tracks[0] - 2f, under.LeftSide ? under.Platforms[0].X0 : float.MaxValue) - .3f, a1 = MathF.Max(under.Tracks[under.Tracks.Length - 1] + 2f, under.RightSide ? under.Platforms[under.Platforms.Length - 1].X1 : float.MinValue) + .3f;
                            bool Hits(float z) { for (float x = outer; ; x += 1f) { float q = MathF.Min(x, end); if (its.Locate(ToMap(Point(q, z)), out float u, out _, out float v, 60f) && v > low.Line.Z0 - 1f && v < low.Line.Z1 + 1f && u > under.At(a0, v) && u < under.At(a1, v)) return true; if (q >= end) return false; } }
                            while (from < -Flank.Half && Hits(from)) from += .5f; while (to > Flank.Half && Hits(to)) to -= .5f;
                        }
                        int parts = Math.Max(1, (int)MathF.Ceiling((to - from) / 4f)); var round = new Vector3[2 * parts + 2]; for (int i = 0; i <= parts; i++) { float z = from + (to - from) * i / parts; round[i] = Point(outer - .1f, z); round[round.Length - 1 - i] = Point(end, z); }
                        if (side < 0) Array.Reverse(round); result.Add(round); facing.Add(side > 0 ? Facing.Right : Facing.Left);
                    }
                    if (s.Ahead != null && ModernStation.HouseOn(s, side))
                    {
                        // around a building of a plugin, which may reach far beyond that
                        float at = ModernStation.GateAt(s), end = plan.SquareX0 + ModernStation.OutOf(s) + FullDepth - .3f, from = MathF.Max(z0, at - s.Ahead.Reach(side, -1) - 2f), to = MathF.Min(z1, at + s.Ahead.Reach(side, 1) + 2f);
                        int parts = Math.Max(1, (int)MathF.Ceiling((to - from) / 4f)); var round = new Vector3[2 * parts + 2]; for (int i = 0; i <= parts; i++) { float z = from + (to - from) * i / parts; round[i] = Point(outer - .1f, z); round[round.Length - 1 - i] = Point(end, z); }
                        if (side < 0) Array.Reverse(round); result.Add(round); facing.Add(side > 0 ? Facing.Right : Facing.Left);
                    }
                }
            }
            if (shape.Cross != null) BesideLower(shape, result, facing);
            if (shape.Dress != null && shape.Dress.Unpaved) OnlyEntrances(result, facing);
            return result;
        }

        /// <summary>Beside the platforms of the track that crosses under the station, from end to end but not in the hall.</summary>
        void BesideLower(StationShape shape, List<Vector3[]> result, List<Facing> facing)
        {
            StationShape low = shape.Cross.Lower; if (low.Raised != null) return;       // it stands on columns
            Alignment line = low.Bent;
            Layout plan = low.Plan;
            var above = new Survey(shape.Line);
            float hall = Viaduct.HallX(shape.Plan) + .4f, end = Viaduct.End(shape.Extra) + .4f;
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = (side > 0 ? plan.RightSide : plan.LeftSide)
                    ? (side > 0 ? plan.Platforms[plan.Platforms.Length - 1].X1 : -plan.Platforms[0].X0) - .15f
                    : side * plan.Tracks[side > 0 ? plan.Tracks.Length - 1 : 0] + 2f;
                float outer = inner + 5f;
                int steps = Math.Max(1, (int)MathF.Ceiling(line.Length / 4f));
                Vector3 Map(float x, float z) => StationShape.ToMap(line, line.Map(new Vector3(side * x, 0f, z)));
                bool Hall(float z)
                {
                    if (shape.Cross.AtBack is Cross.Rear r && r.Side == side && z > r.Z0 - 0.5f && z < r.Z1 + 0.5f) return true;
                    foreach (float x in new[] { inner, inner + 1.7f, inner + 3.4f, outer })
                        if (above.Locate(Map(x, z), out float across, out _, out float along, 60f) && MathF.Abs(across) < hall && MathF.Abs(along) < end) return true;
                    return false;
                }
                var rows = new List<(Vector3 Near, Vector3 Far)>();
                void Done()
                {
                    if (rows.Count > 1)
                    {
                        var strip = new Vector3[2 * rows.Count];
                        for (int i = 0; i < rows.Count; i++) { strip[i] = rows[i].Near; strip[strip.Length - 1 - i] = rows[i].Far; }
                        if (side < 0) Array.Reverse(strip);
                        result.Add(strip);
                        facing.Add(side > 0 ? Facing.Right : Facing.Left);
                    }
                    rows.Clear();
                }
                for (int i = 0; i <= steps; i++)
                {
                    float z = line.Z0 + line.Length * i / steps;
                    if (Hall(z)) Done(); else rows.Add((FromMap(Map(inner, z)), FromMap(Map(outer, z))));
                }
                Done();
            }
        }

        /// <summary>Steeper than this the ground is a slope: nobody would pave it. What lies beside such a place and is steeper than Even belongs to it.</summary>
        const float Steep = 0.18f, Even = 0.07f;

        /// <summary>
        /// The parts of a strip (see Frontage: point j lies across from point n - 1 - j) that lie on fairly level ground. The outermost points are
        /// left out of the comparison across, as the ground may drop to the track there.
        /// </summary>
        public static List<Vector3[]> OnLevel(Vector3[] strip, Func<Vector3, float> ground)
        {
            int rows = strip.Length / 2, cells = rows - 1; var result = new List<Vector3[]>();
            Vector3 At(int row, float t) => Vector3.Lerp(strip[row], strip[strip.Length - 1 - row], t);
            float[] across = { 0.1f, 0.35f, 0.65f, 0.9f };
            // a cell is up to 4 m long, one of a terminus the whole square: look at least every 4 m
            var tilt = new float[cells];
            for (int c = 0; c < cells; c++)
            {
                float length = Vector3.Distance(At(c, 0.5f), At(c + 1, 0.5f)); int parts = Math.Max(1, (int)MathF.Ceiling(length / 4.5f)); float worst = 0f;
                var before = new float[across.Length]; var here = new float[across.Length];
                for (int i = 0; i <= parts; i++)
                {
                    Vector3 Point(float t) => Vector3.Lerp(At(c, t), At(c + 1, t), (float)i / parts);
                    for (int k = 0; k < across.Length; k++) here[k] = ground(Point(across[k]));
                    if (i > 0) for (int k = 0; k < across.Length; k++) worst = MathF.Max(worst, MathF.Abs(here[k] - before[k]) / MathF.Max(1f, length / parts));
                    float wide = MathF.Max(1f, Vector3.Distance(Point(across[1]), Point(across[2]))); worst = MathF.Max(worst, MathF.Abs(here[2] - here[1]) / wide);
                    Array.Copy(here, before, here.Length);
                }
                tilt[c] = worst;
            }
            var off = new bool[cells];
            for (int c = 0; c < cells; c++) off[c] = tilt[c] > Steep;
            for (int c = 1; c < cells; c++) off[c] |= off[c - 1] && tilt[c] > Even;
            for (int c = cells - 2; c >= 0; c--) off[c] |= off[c + 1] && tilt[c] > Even;
            for (int c = 0; c < cells;)
            {
                if (off[c]) { c++; continue; }
                int end = c; while (end < cells && !off[end]) end++;
                // no scraps between two slopes
                if (end - c >= 2 || end - c == cells)
                {
                    int n = end - c + 1; var part = new Vector3[2 * n];
                    for (int i = 0; i < n; i++) { part[i] = strip[c + i]; part[2 * n - 1 - i] = strip[strip.Length - 1 - c - i]; }
                    result.Add(part);
                }
                c = end;
            }
            return result;
        }
    }
}
