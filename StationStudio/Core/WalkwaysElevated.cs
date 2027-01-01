using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class Walkways
    {
        /// <summary>
        /// Elevated tracks: from the square through the gates into the hall on the ground, there along two rows across the
        /// tracks to the feet of all stairs, and up to the platforms.
        /// </summary>
        void FromBelow(StationSpec s)
        {
            var v = new Viaduct(s); Layout plan = s.Plan; float floor = s.Floor;
            Vector3 On(float x, float z) => new Vector3(x, floor - _line.Rise(z), z);
            for (int i = plan.Platforms.Length - 1; i >= 0; i--)
            {
                Layout.Platform p = plan.Platforms[i];
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), s.PlatformTop, s.StopZ.Value, 1));       // halfway along the platforms, wherever the hall is
                if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), s.PlatformTop, s.StopZ.Value, -1));
                Waiting.Add(Around(s, v, p));
            }
            // where the rows are met: by the ways from the gates and by the stairs
            if (_end != null) { ByEnd(s, v, On); return; }
            if (v.Inner != null) { ByWell(s, v, On); return; }
            var rows = new[] { new List<(float X, int Node)>(), new List<(float X, int Node)>() };
            for (int i = 0; i < (Back ? 2 : 1); i++)
            {
                int side = i == 0 ? Front : -Front, outside = Node(), gate = Node(); float x = side * Viaduct.Aisle(plan, side);
                Link(outside, gate, On(side * (SquareX0 + 0.9f), 0f), On(x, 0f));
                for (int j = 0; j < 2; j++) { int n = Node(); float z = j == 0 ? Viaduct.RowZ : -Viaduct.RowZ; Link(gate, n, On(x, 0f), On(x, z)); rows[j].Add((x, n)); }
                Square(side);
            }
            foreach (Layout.Platform p in plan.Platforms)
                for (int j = 0; j < 2; j++)
                {
                    Viaduct.Climb c = v.Stair(j == 0 ? 1 : -1); int foot = Node(), at = -1; float x = p.StairX, z = c.Dir * Viaduct.RowZ;
                    foreach (var (rx, n) in rows[j]) if (MathF.Abs(rx - x) < 0.6f) { at = n; Link(n, foot, On(rx, z), On(x, c.Dir * c.Foot)); }
                    if (at < 0) { at = Node(); rows[j].Add((x, at)); Link(at, foot, On(x, z), On(x, c.Dir * c.Foot)); }
                    Vector3 From(Vector2 q) => new Vector3(x, q.Y - _line.Rise(c.Z(q.X)), c.Z(q.X));
                    for (int k = 1; k < c.Line.Count; k++) { int next = Node(); Link(foot, next, From(c.Line[k - 1]), From(c.Line[k])); foot = next; }
                    Link(foot, Node(), From(c.Line[c.Line.Count - 1]), new Vector3(x, s.PlatformTop, c.Dir * (c.Top + 1f)));
                }
            for (int j = 0; j < 2; j++)
            {
                List<(float X, int Node)> r = rows[j]; r.Sort((a, b) => a.X.CompareTo(b.X)); float z = j == 0 ? Viaduct.RowZ : -Viaduct.RowZ;
                for (int i = 1; i < r.Count; i++) Link(r[i - 1].Node, r[i].Node, On(r[i - 1].X, z), On(r[i].X, z));
            }
        }

        /// <summary>Platforms without a way in of their own: people come from the sections beside them.</summary>
        void Along(StationSpec s)
        {
            foreach (Layout.Platform p in System.Linq.Enumerable.Reverse(s.Plan.Platforms))
            {
                if (s.StopZ != null && p.Right >= 0) Stop(s, p.Right, At(StopX(s, p.X1 - p.Stop, p.Right), s.PlatformTop, s.StopZ.Value, 1));
                if (s.StopZ != null && p.Left >= 0) Stop(s, p.Left, At(StopX(s, p.X0 + p.Stop, p.Left), s.PlatformTop, s.StopZ.Value, -1));
                float a = p.Island ? p.X0 + 0.5f : p.Left >= 0 ? p.X0 + 0.5f : p.X1 - 0.5f, b = p.Island ? p.X1 - 0.5f : p.Left >= 0 ? p.X0 + Layout.SideWidth - 0.35f : p.X1 - Layout.SideWidth + 0.35f;
                var area = new List<Vector3>(); Line(area, a, s.PlatformTop, s.Wait0, s.Wait1); Line(area, b, s.PlatformTop, s.Wait1, s.Wait0); Waiting.Add(area.ToArray());
            }
        }

        /// <summary>The stairs are inside: from the gates along the hall to its far end, there across to all stairs, and up in their shafts.</summary>
        void ByWell(StationSpec s, Viaduct v, Func<float, float, Vector3> on)
        {
            Layout plan = s.Plan; Well w = v.Inner; const float z = -Viaduct.RowZ; var row = new List<(float X, int Node)>();
            for (int i = 0; i < (Back ? 2 : 1); i++)
            {
                int side = i == 0 ? Front : -Front, outside = s.Over != null ? FromStreet(s, side) : s.Flank?.Side == side ? -1 : Node(), gate = Node(), n = Node(); float x = side * Viaduct.Aisle(plan, side);
                if (s.Flank?.Side == side) ThroughFlank(s, gate, on(x, Well.GateZ)); else Link(outside, gate, on(side * (s.Over != null ? Viaduct.HallX(plan) + 0.2f : SquareX0 - _aside + 0.9f), Well.GateZ), on(x, Well.GateZ)); Link(gate, n, on(x, Well.GateZ), on(x, z)); row.Add((x, n)); _aisles[side] = (x, gate, n); if (s.Over == null && (_turned == null || side != Front)) Square(side);
            }
            UpWells(s, w, z, row, on); if (v.Rising != null) UpRising(s, v.Rising, on);
            // the stairs further out: on along the hall, there across once more
            foreach (Well o in v.More)
            {
                float there = o.Z(-Viaduct.RowZ), from = there > 0f ? Well.GateZ : z; var next = new List<(float X, int Node)>(); int parts = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(there - from) / 9f));
                for (int i = 0; i < (Back ? 2 : 1); i++)
                {
                    var (x, gate, n) = _aisles[i == 0 ? Front : -Front]; int last = there > 0f ? gate : n; for (int k = 1; k <= parts; k++) { int here = Node(); Link(last, here, on(x, from + (there - from) * (k - 1) / parts), on(x, from + (there - from) * k / parts)); last = here; }
                    next.Add((x, last));
                }
                UpWells(s, o, there, next, on);
            }
        }

        /// <summary>From a row across the hall at z up one stair to every platform. row: where one comes to it already.</summary>
        void UpWells(StationSpec s, Well w, float z, List<(float X, int Node)> row, Func<float, float, Vector3> on)
        {
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                float a = Well.LaneX(p, -w.Side), b = Well.LaneX(p, w.Side); int foot = Node(), at = -1; Vector3 On(float x, float y, float d) => new Vector3(x, y - _line.Rise(w.Z(d)), w.Z(d));
                foreach (var (rx, n) in row) if (MathF.Abs(rx - a) < 0.6f) { at = n; Link(n, foot, on(rx, z), on(a, w.Z(w.Flights[0].From))); break; }
                if (at < 0) { at = Node(); row.Add((a, at)); Link(at, foot, on(a, z), on(a, w.Z(w.Flights[0].From))); }
                for (int i = 0; i < w.Flights.Length; i++)
                {
                    Well.Flight f = w.Flights[i]; float x = f.Dir > 0 ? a : b, y = f.Y1; int next = Node(); Link(foot, next, On(x, f.Y0, f.From), On(x, y, f.To)); foot = next;
                    if (i + 1 == w.Flights.Length) break;
                    var (z0, z1) = w.Landing(i); float turn = (z0 + z1) / 2f, to = f.Dir > 0 ? b : a; int c = Node(), d = Node(), e = Node();
                    if (i == w.Door) _landings.Add((x, turn, c)); Link(foot, c, On(x, y, f.To), On(x, y, turn)); Link(c, d, On(x, y, turn), On(to, y, turn)); Link(d, e, On(to, y, turn), On(to, y, w.Flights[i + 1].From)); foot = e;
                }
                Link(foot, Node(), On(b, w.High, w.Top), new Vector3(b, s.PlatformTop, w.Z(w.Top - 1f)));
            }
            row.Sort((a, b) => a.X.CompareTo(b.X)); for (int i = 1; i < row.Count; i++) Link(row[i - 1].Node, row[i].Node, on(row[i - 1].X, z), on(row[i].X, z));
        }

        /// <summary>A platform without the openings over the stairs; what lies between them stays out too on an island, which has a narrow gap from there to one edge.</summary>
        Vector3[] Around(StationSpec s, Viaduct v, Layout.Platform o)
        {
            float y = s.PlatformTop, z0 = s.Wait0, end = s.Wait1; bool inside = v.Inner != null; float up = inside ? v.Lift + 1.4f : v.Stair(1).Top + 0.25f, down = inside ? v.Inner.Top - 0.25f : -v.Stair(-1).Top - 0.25f; var p = new List<Vector3>();
            if (o.Island)
            {
                float m = o.Middle, stair = StairHalf + 0.2f, r = o.X1 - 0.5f, l = o.X0 + 0.5f, on = end; float gap0 = v.Lift - 0.3f, gap1 = v.Lift + 0.3f; void At(float x, float a, float b) => Line(p, x, y, a, b);
                void Hole(float low, float high, float g0, float g1) { At(l, on, g1); At(m - stair, g1, high); At(m + stair, high, low); At(m - stair, low, g0); on = g0; }
                At(r, z0, end); var hatches = new List<(float A, float B, int Out)>(v.Hatches); hatches.Reverse(); foreach (var (a, b, _) in hatches) if (a > 0f) { Hole(a - 0.25f, b + 0.25f, (a + b) / 2f - 0.3f, (a + b) / 2f + 0.3f); }
                Hole(down, up, gap0, gap1); foreach (var (a, b, _) in hatches) if (a < 0f) { Hole(a - 0.25f, b + 0.25f, (a + b) / 2f - 0.3f, (a + b) / 2f + 0.3f); }
                At(l, on, z0); return p.ToArray();
            }
            int g = o.Left >= 0 ? 1 : -1; float from = g > 0 ? o.X0 : o.X1; void Along(float x, float a, float b) => Line(p, from + g * x, y, a, b);
            if (inside) { const float broad = Layout.SideWidth - 0.35f, slim = Layout.SideWidth - 3.3f; float on = end; void Hole(float low, float high) { Along(broad, on, high); Along(slim, high, low); on = low; }
                Along(0.5f, z0, end); var hatches = new List<(float A, float B, int Out)>(v.Hatches); hatches.Reverse(); foreach (var (a, b, _) in hatches) if (a > 0f) Hole(a - 0.25f, b + 0.25f);
                Hole(down, up); foreach (var (a, b, _) in hatches) if (a < 0f) Hole(a - 0.25f, b + 0.25f);
                Along(broad, on, z0); return p.ToArray();
            }
            float open = v.Stair(1).Foot + v.Stair(1).Opening - 0.3f, shut = -v.Stair(-1).Foot - v.Stair(-1).Opening + 0.3f; const float wide = Layout.SideWidth - 0.35f, strip = Layout.SideWidth - 3.3f, lift0 = Viaduct.LiftZ - 1.4f, lift1 = Viaduct.LiftZ + 1.4f;
            Along(0.5f, z0, end); Along(wide, end, up); Along(strip, up, open); Along(wide, open, lift1); Along(strip, lift1, lift0); Along(wide, lift0, shut); Along(strip, shut, down); Along(wide, down, z0);
            return p.ToArray();
        }
    }
}
