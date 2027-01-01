using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace StationStudio.Preview;

static class FreeCheck
{
    /// <summary>Drives along with a given curvature and grade and turns that into Bezier curves, the way a player's track would arrive.</summary>
    public static List<Vector3> Drive(float length, Func<float, float> curv, Func<float, float> grade, float piece = 20, Vector3 at = default, float ang = 0)
    {
        var r = new List<Vector3>(); double x = at.X, y = at.Y, z = at.Z, a = ang; int n = (int)MathF.Ceiling(length / piece); double h = length / n;
        for (int i = 0; i < n; i++)
        {
            var p0 = new Vector3((float)x, (float)y, (float)z); var d0 = new Vector3((float)Math.Sin(a), grade((float)(i * h)), (float)Math.Cos(a)); const int m = 400;
            for (int j = 0; j < m; j++) { float s = (float)((i + (j + .5) / m) * h); double k = curv(s), da = k * h / m; x += Math.Sin(a + da / 2) * h / m; z += Math.Cos(a + da / 2) * h / m; y += grade(s) * h / m; a += da; }
            var p3 = new Vector3((float)x, (float)y, (float)z); var d3 = new Vector3((float)Math.Sin(a), grade((float)((i + 1) * h)), (float)Math.Cos(a)); float t = (float)h / 3;
            r.Add(p0); r.Add(p0 + d0 * t); r.Add(p3 - d3 * t); r.Add(p3);
        }
        return r;
    }

    static float Wave(float s, float l) => MathF.Sin(2 * MathF.PI * s / l);

    public static Alignment Example(string n) => n switch
    {
        "S" => new(Drive(420, s => s < 130 || s > 290 ? 0 : -Wave(s - 210, 160) / 190, s => 0.012f * MathF.Cos((s - 210) / 60))),
        "long" => new(Drive(480, s => 1 / 700f, _ => 0)),
        _ when float.TryParse(n, out float r) => new(Drive(240, s => r == 0 ? 0 : 1 / r, _ => 0)),
        _ => throw new ArgumentException(n)
    };

    public static bool Inside(Vector3[] poly, Vector3 p) { bool r = false; for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++) if (poly[i].Z > p.Z != poly[j].Z > p.Z && p.X < (poly[j].X - poly[i].X) * (p.Z - poly[i].Z) / (poly[j].Z - poly[i].Z) + poly[i].X) r = !r; return r; }

    /// <summary>Over a road with pavements: below the hall nothing reaches beyond the road, nor over the kerb into its lanes; the ways and squares keep to the pavement as well.</summary>
    static void OnPavement(StationShape shape, Walkways w, List<string> e)
    {
        Over o = shape.Over; if (o.WalkRight == 0f && o.WalkLeft == 0f) return; var survey = new Survey(shape.Bent); Alignment line = shape.Line; float c = MathF.Cos(line.Heading), n = MathF.Sin(line.Heading), out1 = 0f, in1 = 0f, end = Viaduct.End(shape.Extra) + 2f, low = MathF.Min(-end, Over.FootZ(shape.Floor, o.Street) - 6f) /* the columns of the platforms stand farther out, wherever there is ground */;
        float[] rows = Viaduct.Rows(shape.Spec);
        void Look(Vector3 q, string what, float street)
        {
            if (!survey.Locate(q, out float x, out _, out float z, 60f) || z > end || z < low) return; int side = x > 0f ? 1 : -1; if (!o.OnWalk(side) || what == "the model" && Array.Exists(rows, r => MathF.Abs(r - z) < 1.4f)) return; x = MathF.Abs(x) + 30f - Vector3.Distance(shape.Bent.Map(new Vector3(side * 30f, 0f, z)), shape.Bent.Map(new Vector3(0f, 0f, z))) /* where the tracks run apart, all of it moves */; float y = q.Y - street;
            if (y > shape.Floor - o.Street - 1.5f && x < Viaduct.HallX(shape.Plan) + .5f || y > shape.Floor - o.Street + 3.4f) return;
            if (x > o.Edge(side) + .06f && x - o.Edge(side) > out1 + .02f) { out1 = x - o.Edge(side); e.Add($"{what} reaches {out1:0.00} m beyond the road at {z:0.0}, {y:0.0} m up"); }
            if (y < 4.4f && x < o.Edge(side) - o.Walk(side) - .02f && o.Edge(side) - o.Walk(side) - x > in1 + .02f) { in1 = o.Edge(side) - o.Walk(side) - x; e.Add($"{what} reaches {in1:0.00} m into the road at {z:0.0}, {y:0.0} m up"); }
        }
        float level = w.Origin.Y; Mesh m = ModernStation.Build(shape, 0); for (int i = 0; i < m.V.Count; i++) { Vector3 p = m.V[i].P; if (p.Y > shape.Floor + 5f || p.Z > end + 3f || p.Z < low - 3f || MathF.Abs(p.X) < Viaduct.HallX(shape.Plan) - 1f) continue; Look(line.Origin + new Vector3(p.X * c + p.Z * n, p.Y, -p.X * n + p.Z * c), "the model", level); }
        foreach (var a in w.Squares) foreach (Vector3 p in a) Look(w.ToMap(p), "a square", level); foreach (var p in w.Paths) { Look(w.ToMap(p.A), "a path", level); Look(w.ToMap(p.D), "a path", level); }
    }

    public static bool Crosses(Vector3[] poly)
    {
        static float S(Vector3 a, Vector3 b, Vector3 c) => (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X); int n = poly.Length;
        for (int i = 0; i < n; i++) for (int j = i + 2; j < n; j++) { if (i == 0 && j == n - 1) continue; Vector3 a = poly[i], b = poly[i + 1], c = poly[j], d = poly[(j + 1) % n]; if (S(a, b, c) * S(a, b, d) < 0 && S(c, d, a) * S(c, d, b) < 0) return true; }
        return false;
    }

    static int Gates(StationShape.Section o, int k) { var p = o.Plan.Platforms[k]; return !p.Island && ((p.Left >= 0 ? 1 : -1) == o.Front || o.Back) ? 1 : 0; }

    /// <summary>Everything a passenger needs, checked against the given track and the model itself; "" when all is well.</summary>
    public static string Ways(StationShape shape, List<Vector3> bz, ref float gap, ref float lane, ref float step)
    {
        var w = new Walkways(shape); if (shape.Links != null) w.Ways.RemoveRange(w.OwnWays, w.Ways.Count - w.OwnWays); var ends = new Dictionary<int, List<Vector3>>(); var next = new Dictionary<int, List<int>>(); var spec = shape.Spec; var e = new List<string>();
        FrontageCheck.Check(shape, w, e);
        void End(int n, Vector3 p, int to) { if (!ends.ContainsKey(n)) { ends[n] = new(); next[n] = new(); } ends[n].Add(p); next[n].Add(to); }
        foreach (var q in w.Ways)
        {
            foreach (var p in new[] { q.A, q.B, q.C, q.D }) if (!float.IsFinite(p.X + p.Y + p.Z)) e.Add("not a number");
            End(q.From, q.A, q.To); End(q.To, q.D, q.From); float len = Vector3.Distance(q.A, q.D); if (len < .5f) e.Add("a way of " + len + " m"); if (q.From == q.To) e.Add("a way to itself");
            foreach (var c in new[] { q.B, q.C }) { float t = Vector3.Dot(c - q.A, q.D - q.A) / (len * len); if (t < .2f || t > .8f || Vector3.Distance(c, Vector3.Lerp(q.A, q.D, t)) > .05f * len) e.Add($"a crooked way at {w.ToModel(q.A):0.0} to {w.ToModel(q.D):0.0}"); }
        }
        foreach (var l in ends.Values) foreach (var p in l) gap = MathF.Max(gap, Vector3.Distance(p, l[0]));
        // numbers without holes, everything in one piece, every loose end in an area on its own level
        if (ends.Keys.Min() != 0 || ends.Keys.Max() != ends.Count - 1) e.Add("node numbers have holes");
        var joined = new List<(int, int)>(); var seen = new HashSet<int> { 0 }; var todo = new Stack<int>(); todo.Push(0); 
        bool crossed = shape.Sections.Exists(o => o.Bridge != 0); if (shape.Sections.Count > 1 || crossed) foreach (var area in w.Waiting) { var loose = next.Where(l => l.Value.Count == 1 && Inside(area, ends[l.Key][0]) && MathF.Abs(area.Average(v => v.Y) - ends[l.Key][0].Y) < 3f).Select(l => l.Key).ToList(); foreach (int m in loose.Skip(1)) { joined.Add((loose[0], m)); joined.Add((m, loose[0])); } }    // across a platform
        while (todo.Count > 0) { int m = todo.Pop(); foreach (int n in next[m].Concat(joined.Where(j => j.Item1 == m).Select(j => j.Item2))) if (seen.Add(n)) todo.Push(n); } if (seen.Count != ends.Count - (w.ToBuses ? w.ToBusNodes : 0) && (crossed || shape.Sections.Exists(o => !o.Gate && !o.Bare) || !shape.Sections.Exists(o => o.Back || o.Front != shape.Front) /* else each side has its own way in, and that is all */)) e.Add("the ways are in pieces");
        var areas = w.Waiting.Concat(w.Squares).ToList(); int plain = areas.Count; areas.AddRange(w.Kerbs); var served = new int[areas.Count];
        foreach (var (n, l) in next) if (l.Count == 1) { var p = ends[n][0]; int at = areas.FindIndex(a => Inside(a, p) && MathF.Abs(a.Average(v => v.Y) - p.Y) < 3f); if (at < 0) e.Add($"an end at {p} is in no area"); else { served[at]++; if (Enumerable.Range(0, 24).Any(k => !Inside(areas[at], p + .15f * new Vector3(MathF.Cos(k * .2618f), 0, MathF.Sin(k * .2618f))))) e.Add($"an end at {p} is at the very edge of its area"); } }
        var plan = spec.Plan; int np = plan.Platforms.Length; if (w.Waiting.Count != np * shape.Sections.Count || w.Stops.Count != plan.Stops || w.Squares.Count != shape.Sections.Sum(o => o.Bare ? 0 : (o.Back ? 2 : 1) + o.Spec.Flanks) || served.Take(w.Waiting.Count).Where((s, i) => s != (shape.Sections[i / np].Bare ? 0 : shape.Sections[i / np].Gate ? Gates(shape.Sections[i / np], np - 1 - i % np) + (shape.Sections[i / np].Bridge != 0 ? 1 : 0) : shape.Sections[i / np].Spec.Grand is { } grand ? grand.Sets.Length : shape.Sections[i / np].Spec.Inside || shape.Sections[i / np].Spec.Head ? 1 + (shape.Sections[i / np].Spec.Wells?.Length ?? 0) + (shape.Sections[i / np].Spec.Rising != null ? 1 : 0) : 2) + (shape.Sections[i / np].From != null ? 1 : 0) + (shape.Sections[i / np].To != null ? 1 : 0)).Any() || served.Skip(w.Waiting.Count).Where((s, i) => s != (i == 0 && w.ToBuses ? 2 : 1)).Any()) e.Add("areas served " + string.Join(",", served));
        foreach (var a in areas) if (Crosses(a)) e.Add("an area crosses itself");
        // stops: in their waiting area, beside the track that was given
        var line = new List<Vector3>(); for (int c = 0; c < bz.Count; c += 4) for (int j = 0; j <= 400; j++) line.Add(Bez(bz, c, j / 400f));
        float stop = 0; foreach (var o in shape.Sections) if (o.Spec.StopZ is float sz) stop = shape.Line.Mid + sz - o.Line.Mid;
        for (int i = 0; !plan.Classic && i < w.Stops.Count; i++)
        {
            // in its area, 1.65 m and its distance from the edge from the middle of a track of its own, looking at it, halfway along
            var s = w.Stops[i]; var m = w.ToMap(s.P); float best = (shape.Sections.Find(o => o.Spec.StopZ != null)?.Plan ?? plan).Platforms.Min(pl => { var to = w.ToMap(s.P + (Layout.TrackToEdge + pl.Stop) * new Vector3(MathF.Sin(s.Heading), 0, MathF.Cos(s.Heading))); return plan.Tracks.Min(x => Vector3.Distance(StationShape.ToMap(shape.Line, shape.Bent.Map(new Vector3(x, spec.PlatformTop, stop))), to)); }); lane = MathF.Max(lane, best); if (best > .02f) e.Add($"stop {i} is {best:0.00} m off");
            if (w.Waiting.Count(a => Inside(a, s.P)) != 1) e.Add("a stop is in no area or in two");
        }
        if (!plan.Classic) foreach (var a in w.Waiting) foreach (var v in a)
        {
            var q = shape.Bent; var here = w.ToMap(v); float d = 99; for (float z = q.Z0; z <= q.Z1; z += .5f) foreach (float x in plan.Tracks) d = MathF.Min(d, Vector3.Distance(StationShape.ToMap(q, q.Map(new Vector3(x, spec.PlatformTop, z))), here)); if (d < Layout.TrackToEdge + .3f) e.Add($"platform outline {d:0.00} m from a track");
        }
        for (int i = 0; plan.Classic && i < 2; i++)
        {
            var s = w.Stops[i]; var m = w.ToMap(s.P); var near = line.MinBy(q => Vector2.Distance(new(q.X, q.Z), new(m.X, m.Z))); lane = MathF.Max(lane, MathF.Abs(Vector2.Distance(new(near.X, near.Z), new(m.X, m.Z)) - 5.25f)); lane = MathF.Max(lane, MathF.Abs(m.Y - near.Y - spec.PlatformTop));
            var toTrack = w.ToMap(s.P + new Vector3(MathF.Sin(s.Heading), 0, MathF.Cos(s.Heading))) - m; if (Vector3.Dot(toTrack, Vector3.Normalize(near - m)) < .95f) e.Add("a stop looks the wrong way"); if (w.Waiting.Count(a => Inside(a, s.P)) != 1) e.Add("a stop outside its platform");
            foreach (var v in w.Waiting[i]) { var q = w.ToMap(v); var k = line.MinBy(x => Vector2.Distance(new(x.X, x.Z), new(q.X, q.Z))); float d = Vector2.Distance(new(k.X, k.Z), new(q.X, q.Z)); if (d < spec.Edge + .3f || d > spec.Outer || MathF.Abs(q.Y - k.Y - spec.PlatformTop) > .06f) e.Add($"platform outline {d:0.00} m from the track, height {q.Y - k.Y:0.00}"); }
        }
        // the building: its lot lies where the front square is, level with the foot of the stairs; doors and paths on it
        float hx = w.LotW * 4f, hz = w.LotD * 4f, bend = plan.Shift > 20f || spec.Aside(shape.Front) > 0f ? hx * (plan.SquareX1 + (spec.House ? ModernStation.OutOf(spec) : 0f) + spec.Aside(shape.Front)) * MathF.Abs(spec.Line.Curvature(0f)) : 0f; if (w.Squares[0].Any(p => MathF.Abs(p.X) > hx + MathF.Max(.75f, bend + .5f) + (ModernStation.HouseOn(spec, shape.Front) ? .2f : 0f) + (spec.Ahead == null ? 0f : spec.Ahead.Deep * .02f) /* a square bends along: 1/8 longer on the outside of a curve of 150 m */ || MathF.Abs(p.Z) > hz + (shape.Extra > 0 || shape.At != 0 || plan.Shift > 20f ? .65f : .45f) /* and leans where the tracks run apart */)) e.Add("the square leaves the lot " + string.Join(" ", w.Squares[0]));
        foreach (var d in w.Doors) if (!Inside(w.Squares[0], d.P)) e.Add("a door off the square"); if (w.Paths.Count != w.Squares.Count) e.Add("paths"); for (int i = 0; i < w.Paths.Count; i++) if (!Inside(w.Squares[i], w.Paths[i].A) || Inside(w.Squares[i], w.Paths[i].D)) e.Add("a path does not lead out of its square");
        if (shape.Over?.OnWalk(shape.Front) == true) { float want = shape.Over.Walk(shape.Front) - 3.6f; if (MathF.Abs(w.Paths[0].D.Z - want) > .2f || want > hz - .5f) e.Add($"the path on the pavement ends {w.Paths[0].D.Z}, not {want}"); }
        else if (MathF.Abs(w.Paths[0].D.Z - hz - (shape.Mall?.Beyond ?? 0f)) > (shape.Extra > 0 || shape.At != 0 ? .45f : .3f)) e.Add("the path ends " + w.Paths[0].D.Z);
        if (shape.Over != null) OnPavement(shape, w, e);
        if (shape.Mall?.IsForecourt == true) Court(new Forecourt(shape.Mall, shape.Spec, w), w.ToBuilding, w, ModernStation.Build(shape, 1), e); else if (shape.Mall?.Storeys == Mall.Rotary) Turn(shape.Mall.Left, shape.Mall.ReachLow, shape.Mall.ReachHigh, w, ModernStation.Build(shape, 1), e); else if (w.Drives.Count + w.Kerbs.Count + w.Buses.Count > 0) e.Add("lanes without a place for them");
        if (shape.Mall != null)
        {
            // where it is allowed, nothing of the station may be in it
            float room = shape.Mall.Gap(spec, shape.Front); shape.Mall.Place(spec, out float x0, out float x1, out float z0, out float z1); spec.Mall = null; float other = shape.Mall.Gap(spec, shape.Front); Mesh bare; try { bare = ModernStation.Build(spec, 2); } finally { spec.Mall = shape.Mall; }
            if (MathF.Abs(room - other) > .05f) e.Add($"the room for the store is {room:0.00} m or {other:0.00} m"); int inside = 0; Vector3 at = default; if (room >= .3f) for (int k = 0; k < bare.V.Count; k++) { var p = w.ToBuilding(bare.V[k].P); if (p.X > x0 + .02f && p.X < x1 - .02f && p.Z > z0 + .02f && p.Z < z1 - .02f && p.Y > .1f && p.Y < shape.Mall.Storeys * 4.2f) { inside++; at = p; } }
            if (inside > 0) e.Add($"{inside} corners of the station are in the store, one at {at}, gap {room:0.00} m");
        }
        if (shape.Mall?.Apart == true) for (int lod = 0; lod < 3; lod++)
        {
            // a building of its own: inside its lot but for the roof over the pavement and the round corner, clear of the station's square
            var m = ModernStation.BuildStore(shape.Spec, lod); float hz1 = shape.Mall.Deep * 4f, half = Mall.Across * 4f; if (m.Triangles == 0) e.Add("no store");
            int flip = 0; for (int k = 0; k < m.Triangles; k++) { Vtx a = m.V[k * 3], b = m.V[k * 3 + 1], c = m.V[k * 3 + 2]; if (!(Vector3.Dot(Vector3.Cross(b.P - a.P, c.P - a.P), a.N + b.N + c.N) >= -1e-6f)) flip++; }
            if (flip > 0) e.Add($"store lod{lod}: {flip} triangles face the wrong way");
            foreach (var v in m.V) if (MathF.Abs(v.P.X) > half + 1.25f || v.P.Z > hz1 + 1.25f || v.P.Z < -hz1 + 5.2f || !float.IsFinite(v.P.Y)) { e.Add($"store lod{lod}: a corner at {v.P} is off its lot"); break; }
            if (m.Things.Count > 0) e.Add("the store has things"); if (lod == 0 && m.Lamps.Count == 0) e.Add("the store has no lamps");
            foreach (var q in w.Squares[0]) if (q.X * shape.Mall.Side > shape.Mall.Side * shape.Mall.Aside(shape.Spec) - half + .8f) { e.Add("the square lies on the store's lot"); break; }
        }
        if (shape.TowerApart) for (int lod = 0; lod < 3; lod++)
        {
            // the two parts together are what they were in one piece, but for the roof between them
            var over = ModernStation.BuildTower(spec, lod); var under = ModernStation.Build(spec, lod); spec.TowerApart = false; int whole; Mesh one; try { one = ModernStation.Build(spec, lod); whole = one.Triangles; } finally { spec.TowerApart = true; } var had = one.V.Select(v => (v.P, v.N, v.UV)).ToHashSet(); if (over.V.Any(v => !had.Contains((v.P, v.N, v.UV)))) { var odd = over.V.First(v => !had.Contains((v.P, v.N, v.UV))); var near = one.V.MinBy(v => (v.P - odd.P).LengthSquared() + (v.N - odd.N).LengthSquared()); e.Add($"tower lod{lod}: {odd.P} {odd.N} {odd.UV} is {near.P} {near.N} {near.UV} in one piece"); }
            int more = over.Triangles + under.Triangles - whole; if (over.Triangles < 100 || more < 2 || more > 400) e.Add($"tower lod{lod}: {over.Triangles} + {under.Triangles} triangles, {whole} in one piece");
            if (over.Things.Count > 0) e.Add("the tower has things"); if (over.Belts.Count > 0) e.Add("the tower has belts"); if (over.Lamps.Count > 0) e.Add("the tower has lamps");
            float low = over.V.Min(v => v.P.Y), tx0 = over.V.Min(v => v.P.X) + .9f, tx1 = over.V.Max(v => v.P.X) - .9f, tz0 = over.V.Min(v => v.P.Z) + .9f, tz1 = over.V.Max(v => v.P.Z) - .9f; Vector3 top = under.V.Where(v => v.P.X > tx0 && v.P.X < tx1 && v.P.Z > tz0 && v.P.Z < tz1).Select(v => v.P).DefaultIfEmpty().MaxBy(v => v.Y);
            if (top.Y > low + .55f || !under.V.Any(v => MathF.Abs(v.P.Y - low) < .35f && v.P.X > tx0 - 2f && v.P.X < tx1 + 2f && v.P.Z > tz0 - 2f && v.P.Z < tz1 + 2f)) e.Add($"tower lod{lod}: begins at {low:0.00}, the station under it ends at {top}"); if (over.V.Any(v => !float.IsFinite(v.P.LengthSquared()))) e.Add("tower: not a number");
        }
        // the stairs of the model itself: the ways run on their treads
        var tread = new List<Vector3>(); var mesh = ModernStation.Build(shape, 1); float turn = w.ModelTurn, ct = MathF.Cos(turn), st = MathF.Sin(turn);
        for (int k = 0; k < mesh.Triangles; k++) if (mesh.M[k] == Mat.StairTread && mesh.V[k * 3].N.Y > .9f) for (int j = 0; j < 3; j++) { var p = mesh.V[k * 3 + j].P; tread.Add(w.ModelAt + new Vector3(p.X * ct + p.Z * st, p.Y, -p.X * st + p.Z * ct)); }
        // escalators that stand alone have no treads but their moving steps
        if (shape.RisingAt != null) foreach (Belt o in ModernStation.Build(shape, 0).Belts) for (int k = 0; k < o.Middle.Length; k++) foreach (int g in new[] { -1, 0, 1 }) { var p = o.Middle[k] + o.Side[k] * g; tread.Add(w.ModelAt + new Vector3(p.X * ct + p.Z * st, p.Y, -p.X * st + p.Z * ct)); }
        foreach (var q in w.Ways)
        {
            float rise = MathF.Abs(q.A.Y - q.D.Y); if (rise < 2f) continue; float worst = 0;
            foreach (float t in new[] { .25f, .5f, .75f }) { var p = Bez(new[] { q.A, q.B, q.C, q.D }, 0, t); p.Y += s_Lift; var near = tread.Where(v => (spec.Grand?.Dug == true && MathF.Abs(p.X) < 1f ? MathF.Abs(v.Z - p.Z) < 1.6f && MathF.Abs(v.X - p.X) < 70f : spec.Head && MathF.Abs(p.Z) < (spec.Dress.Classic?.Grand == true ? 62f : spec.Dress.Classic != null ? 26f : 14f) && MathF.Abs(p.X + (shape.Mall == null ? 0f : shape.Mall.Side * shape.Mall.Cells * 4f)) < 1f ? MathF.Abs(v.Z - p.Z) < 1.6f && MathF.Abs(v.X - p.X) < (spec.Dress.Classic != null ? 70f : 6f) /* its steps are wide */ : Vector2.Distance(new(v.X, v.Z), new(p.X, p.Z)) < (crossed || spec.Wells != null ? 2.1f /* wider where an island grows wider */ : 1.6f)) && MathF.Abs(v.Y - p.Y) < 1.5f).ToList(); worst = MathF.Max(worst, near.Count == 0 ? 9 : near.Min(v => MathF.Abs(v.Y - p.Y) )); if (near.Count > 0) { float right = near.Average(v => v.Y); var on = q.D - q.A; on.Y = 0; on = Vector3.Normalize(on); var under = near.Where(v => MathF.Abs(Vector3.Dot(v - p, on)) < .45f).ToList();
                // all of them are too high on average at the foot of a stair, those just under it beside a landing: it is off when both say so
                float off = MathF.Min(MathF.Abs(right - p.Y), under.Count == 0 ? 9f : MathF.Abs(under.Average(v => v.Y) - p.Y)); if (off > .35f) worst = MathF.Max(worst, off); } }
            step = MathF.Max(step, worst); if (worst > .35f) e.Add($"a stair way {worst:0.00} m off the treads");
        }
        if (shape.Mall != null || shape.Sections.Exists(o => o.House)) Stands(ModernStation.Build(shape, 0), w.ToBuilding, w, e, shape.Ahead);
        return string.Join("; ", e.Distinct().Take(4));
    }

    /// <summary>A building of a plugin before the gates: nothing of the station itself stands in it but at its back, one way goes in at the back and out at the front, level with its floor, and no other through its walls.</summary>
    static void HouseAhead(Stand h, Mesh mesh, Func<Vector3, Vector3> toLot, Walkways w, Ahead a, List<string> e)
    {
        Vector3 p = toLot(h.P), d = toLot(h.P + h.D) - p; if (a == null) { e.Add("a house without its size"); return; } if (MathF.Abs(d.Y) > .01f || MathF.Abs(d.Length() - 1) > .01f) { e.Add($"the house leans: {d}"); return; } Vector3 right = Vector3.Cross(Vector3.UnitY, -d);
        (float Along, float Aside, float Up) In(Vector3 q) { q -= p; return (Vector3.Dot(q, d), Vector3.Dot(q, right), q.Y); }
        // its walls: from the way through it to the left and to the right
        float x0 = -a.Half - a.Door, x1 = a.Half - a.Door; int through = 0;
        foreach (var q in w.Ways)
        {
            bool inside = false; float up = 0, aside = 0, lo = 99, hi = -99; for (int i = 0; i <= 40; i++) { var v = In(Bez(new[] { q.A, q.B, q.C, q.D }, 0, i / 40f)); if (v.Up > 6f || v.Up < -3f || v.Aside < x0 || v.Aside > x1 || v.Along < .05f || v.Along > a.Deep - .05f) continue; inside = true; up = MathF.Max(up, MathF.Abs(v.Up)); aside = MathF.Max(aside, MathF.Abs(v.Aside)); lo = MathF.Min(lo, v.Along); hi = MathF.Max(hi, v.Along); }
            if (!inside) continue; through++; if (up > .25f) e.Add($"a way through the house is {up:0.00} m off its floor"); if (aside > .6f) e.Add($"a way is {aside:0.0} m beside its door"); if (lo > .5f + a.Deep / 30 || hi < a.Deep * .9f - .5f) e.Add($"a way ends in the house, {lo:0.0} to {hi:0.0} of {a.Deep}");
        }
        if (through != 1) e.Add($"{through} ways through the house"); foreach (var q in w.Squares.SelectMany(s => s)) { var v = In(q); if (v.Aside > x0 && v.Aside < x1 && v.Along > 0 && v.Along < a.Deep - .05f && MathF.Abs(v.Up) < 3) e.Add($"the square reaches {a.Deep - v.Along:0.0} m into the house"); }
    }

    public static int Stood;
    /// <summary>To see that the check of the stairs finds something: LIFT=0.5 puts all ways so much higher.</summary>
    static readonly float s_Lift = float.Parse(Environment.GetEnvironmentVariable("LIFT") ?? "0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The game's own trees and benches in a model: in nothing, under no roof, and not where people walk.</summary>
    public static void Stands(Mesh mesh, Func<Vector3, Vector3> toLot, Walkways w, List<string> e, Ahead spec = null)
    {
        var houses = mesh.Things.Where(t => t.Name == ModernStation.AheadMark).ToList(); foreach (var h in houses) HouseAhead(h, mesh, toLot, w, spec, e); mesh.Things.RemoveAll(t => t.Name == ModernStation.AheadMark);
        if (mesh.Things.Count == 0) return; System.Threading.Interlocked.Add(ref Stood, mesh.Things.Count);
        var all = mesh.Things.Select(t => (t.Name, P: toLot(t.P), D: Vector3.Normalize(toLot(t.P + t.D) - toLot(t.P)))).Concat(w.Things.Select(t => (t.Name, t.P, D: new Vector3(MathF.Sin(t.Heading), 0, MathF.Cos(t.Heading))))).ToList();
        // how far a point is from it, seen from above; a bench is long
        static float Far((string Name, Vector3 P, Vector3 D) t, Vector3 p) { var d = p - t.P; float f = d.X * t.D.X + d.Z * t.D.Z, s = d.X * t.D.Z - d.Z * t.D.X; if (t.Name != Walkways.Bench) return MathF.Sqrt(f * f + s * s) - (t.Name == Walkways.Tree ? .22f : t.Name == Walkways.Bin ? .24f : .30f); float a = MathF.Max(0, MathF.Abs(f) - .37f), b = MathF.Max(0, MathF.Abs(s) - 1.05f); return MathF.Sqrt(a * a + b * b); }
        var near = mesh.V.Select(v => toLot(v.P)).ToList();
        foreach (var t in all.Take(mesh.Things.Count))
        {
            if (!float.IsFinite(t.P.X + t.P.Y + t.P.Z + t.D.X + t.D.Z) || MathF.Abs(t.D.Y) > .1f) { e.Add($"{t.Name}: no place"); continue; }
            foreach (var v in near) { float y = v.Y - t.P.Y; if (MathF.Abs(v.X - t.P.X) > 2 || MathF.Abs(v.Z - t.P.Z) > 2) continue; if (y > .15f && y < 1.8f && Far(t, v) < .02f) { e.Add($"{t.Name} at {t.P} in the model at {v}"); break; } if (t.Name == Walkways.Tree && y > 2.6f && y < 8.5f && Far(t, v) < 1.4f) { e.Add($"a tree at {t.P} through a roof at {v}"); break; } }
            foreach (var o in all) if (o != t && Far(t, o.P) < (o.Name == Walkways.Bench ? .40f : .24f)) e.Add($"{t.Name} at {t.P} in {o.Name}");
            void Way(IEnumerable<Vector3> way, string what) { foreach (var p in way) if (MathF.Abs(p.Y - t.P.Y) < 1.2f && Far(t, p) < .35f) { e.Add($"{t.Name} at {t.P} {what}"); return; } }
            foreach (var q in w.Ways) Way(Enumerable.Range(0, 41).Select(k => Bez(new[] { q.A, q.B, q.C, q.D }, 0, k / 40f)), "in a way");
            foreach (var q in w.Paths) Way(Enumerable.Range(0, 21).Select(k => Vector3.Lerp(q.A, q.D, k / 20f)), "in a path"); Way(w.Doors.Select(d => d.P), "where people come from");
        }
    }

    /// <summary>The same questions for a forecourt, and about the game's own trees and lights on it.</summary>
    public static void Court(Forecourt f, Func<Vector3, Vector3> toLot, Walkways w, Mesh mesh, List<string> e)
    {
        float hx = w.LotW * 4f, hz = w.LotD * 4f; var on = new List<Vector3>(); bool left = f.Left; int way = left ? -1 : 1;
        for (int i = 0; i < w.Drives.Count; i++)
        {
            var q = w.Drives[i]; if (q.From != i || q.To != i + 1) e.Add("the lanes are not one after the other"); if (Vector3.Distance(q.A, q.D) < 5.4f) e.Add($"a lane of {Vector3.Distance(q.A, q.D):0.0} m"); Vector3 Off(Vector3 p) => q.Bay ? p + new Vector3(0, 0, Forecourt.Aside) : p;     // the lane one drives on
            if (i > 0) { var o = w.Drives[i - 1]; Vector3 end = o.Bay ? o.D + new Vector3(0, 0, Forecourt.Aside) : o.D; if (Vector3.Distance(end, Off(q.A)) > .002f) e.Add($"the lane goes on {Vector3.Distance(end, Off(q.A)):0.00} m aside"); if (Vector3.Dot(Vector3.Normalize(o.D - o.C), Vector3.Normalize(q.B - q.A)) < .9995f) e.Add("a kink in the lane"); }
            for (int k = 0; k <= 60; k++) on.Add(Off(Bez(new[] { q.A, q.B, q.C, q.D }, 0, k / 60f)));
            // as tight as a bus can turn: 9 m at the middle of the lane, a little less for a moment
            if (!q.Bay) { float r = 1e9f; for (int k = 3; k < 58; k++) { Vector3 a = Bez(new[] { q.A, q.B, q.C, q.D }, 0, (k - 2) / 60f), m = Bez(new[] { q.A, q.B, q.C, q.D }, 0, k / 60f), c = Bez(new[] { q.A, q.B, q.C, q.D }, 0, (k + 2) / 60f); float area = MathF.Abs((m.X - a.X) * (c.Z - a.Z) - (m.Z - a.Z) * (c.X - a.X)) / 2; if (area > 1e-5f) r = MathF.Min(r, Vector3.Distance(a, m) * Vector3.Distance(m, c) * Vector3.Distance(c, a) / (4 * area)); } if (r < 7f) e.Add($"a turn of {r:0.0} m"); }
        }
        if (w.Drives.Count(q => q.Bay) != 1) e.Add("no bay"); else { var bay = w.Drives.Find(q => q.Bay); if (MathF.Sign(bay.D.X - bay.A.X) != way) e.Add("the lanes run against the traffic"); foreach (var p in w.Buses.Concat(w.Taxis)) { if (MathF.Abs(p.P.Z - (bay.A.Z - Forecourt.Aside)) > .01f) e.Add("a stop beside the bay"); float at = way * (p.P.X - bay.A.X), rest = way * (bay.D.X - p.P.X); if (at < 9.4f || rest < 3f) e.Add($"a stop {at:0.0} m from the beginning and {rest:0.0} m from the end of the bay"); } }
        var stops = w.Buses.Concat(w.Taxis).Select(p => p.P.X * way).ToList(); for (int i = 1; i < stops.Count; i++) if (stops[i] - stops[i - 1] < 10.9f) e.Add($"stops {stops[i] - stops[i - 1]:0.0} m apart");
        foreach (var (p, d) in new[] { (w.Drives[0].A, w.Drives[0].A - w.Drives[0].B), (w.Drives[^1].D, w.Drives[^1].D - w.Drives[^1].C) }) { bool low = p.X < 0 == (f.At(0, 0).X < 0) == !left == (p == w.Drives[0].A) || true; float reach = p == w.Drives[0].A ? f.In : f.Out, gap = hz + reach - p.Z; if (gap < -.01f || gap > Rotary.Spare + .01f) e.Add($"an end is {gap:0.00} m before the street"); if (Vector3.Normalize(d).Z < .99f) e.Add("an end leans"); }
        if (!w.ToBuses) e.Add("no way from the square to the buses");
        bool Hit(Vector3[] a, Vector3 p, float r) { for (int k = 0; k < 12; k++) if (Inside(a, p + r * new Vector3(MathF.Cos(k * .5236f), 0, MathF.Sin(k * .5236f)))) return true; return Inside(a, p); }
        bool Within(Vector3[] a, Vector3 p, float r) { for (int k = 0; k < 12; k++) if (!Inside(a, p + r * new Vector3(MathF.Cos(k * .5236f), 0, MathF.Sin(k * .5236f)))) return false; return Inside(a, p); }
        var street = w.Streets[0]; var lawn = w.Covers.Select(c => c.Outline).ToList(); var paved = w.Floors[0];
        CheckCourtAccess(f, w, e);
        foreach (var k in w.Streets.Concat(w.Floors).Concat(w.Kerbs).Concat(lawn)) { if (Crosses(k)) e.Add($"an area of {k.Length} corners crosses itself"); for (int i = 0; i < k.Length; i++) if (Vector3.Distance(k[i], k[(i + 1) % k.Length]) < .03f) e.Add("two corners of an area in one place"); }
        foreach (var p in on) { if (p.Z > hz + MathF.Min(f.In, f.Out)) continue; if (!Within(street, p, 2.4f) && p.Z < hz + MathF.Min(f.In, f.Out) - 2.5f) e.Add("a lane leaves the asphalt"); if (Hit(paved, p, 1.9f) || lawn.Any(a => Hit(a, p, 1.9f))) e.Add("a lane touches the pavement"); }
        foreach (var k in w.Kerbs) if (k.Any(p => !Inside(paved, p) || MathF.Abs(p.X) > hx - .3f || MathF.Abs(p.Z) > hz - .3f)) e.Add("the platform is not on the pavement");
        if (f.Joined && w.Squares[0].Any(p => !Inside(paved, p) && p.Z < hz - 1f && p.Z > -hz + 1f)) e.Add("the square is not on the pavement");
        // nothing stands where they drive, and nothing in anything else
        int hit = 0; Vector3 at0 = default; var near = new List<Vector3>(); foreach (var v in mesh.V) { var p = toLot(v.P); if (p.Y < .3f || p.Y > 6f || p.Z < -hz - 16) continue; near.Add(p); if (p.Y < 4.3f && MathF.Abs(p.X) < hx && on.Any(q => (q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z) < 1.7f * 1.7f)) { hit++; at0 = p; } } if (hit > 0) e.Add($"{hit} corners stand on the lanes, one at {at0}");
        foreach (var t in w.Things)
        {
            bool sign = t.Name is Walkways.BusSign or Walkways.TaxiSign; float r = t.Name switch { Walkways.Tree => 1.2f, Walkways.Fountain => 6.2f, Walkways.Bush or Walkways.Bloom => .9f, Walkways.Bench => 1.0f, Walkways.Racks => .8f, _ => .3f }; if (Hit(street, t.P, r)) e.Add($"{t.Name} on the asphalt at {f.Here(t.P)}"); bool green = t.Name is Walkways.Tree or Walkways.Bush or Walkways.Bloom or Walkways.Fountain;
            float free = sign ? .1f : r + .1f; if (near.Any(p => p.Y < 2.5f && (p.X - t.P.X) * (p.X - t.P.X) + (p.Z - t.P.Z) * (p.Z - t.P.Z) < free * free) && t.Name != Walkways.Fountain) e.Add($"{t.Name} in the station at {f.Here(t.P)}"); if (t.Name == Walkways.Tree && near.Any(p => p.Y > 2.5f && (p.X - t.P.X) * (p.X - t.P.X) + (p.Z - t.P.Z) * (p.Z - t.P.Z) < 1.7f * 1.7f)) e.Add($"a tree through a roof at {f.Here(t.P)}");
            foreach (var o in w.Things) if (!o.Equals(t)) { float R(string n) => n switch { Walkways.Tree => .5f, Walkways.Fountain => 6.1f, Walkways.Bush or Walkways.Bloom => .8f, Walkways.Bench => 1.0f, Walkways.Racks => .45f, _ => .25f }; if (Vector3.Distance(o.P, t.P) < R(o.Name) + R(t.Name) - .05f && !(green && o.Name is Walkways.Bush or Walkways.Bloom)) e.Add($"{t.Name} in {o.Name} at {f.Here(t.P)}"); }
        }
        // people get to the platform without going through a tree
        foreach (var q in w.Ways.Skip(w.OnWays)) foreach (var t in w.Things) for (int k = 0; k <= 40; k++) { var p = Vector3.Lerp(q.A, q.D, k / 40f); if (Vector2.Distance(new(p.X, p.Z), new(t.P.X, t.P.Z)) < (t.Name is Walkways.Tree or Walkways.Bench ? 1.0f : .45f)) { e.Add($"{t.Name} in the way to the buses at {f.Here(t.P)}"); break; } }
        foreach (var q in w.Ways.Skip(w.OnWays)) for (int k = 0; k <= 40; k++) if (Hit(street, Vector3.Lerp(q.A, q.D, k / 40f), .5f)) { e.Add("the way to the buses crosses the lanes"); break; }
        foreach (var l in w.Strips) if (l.Name == Walkways.Hedge) for (int k = 0; k <= 20; k++) { var p = Vector3.Lerp(l.A, l.D, k / 20f); if (Hit(street, p, .45f)) { e.Add($"a hedge on the asphalt at {f.Here(p)}"); break; } if (near.Any(v => v.Y < 2f && (v.X - p.X) * (v.X - p.X) + (v.Z - p.Z) * (v.Z - p.Z) < .4f * .4f)) { e.Add($"a hedge in the station at {f.Here(p)}"); break; } }
    }

    public static void CheckCourtAccess(Forecourt f, Walkways w, List<string> errors)
    {
        if (w.DriveOpenings.Count != 2) errors.Add("expected two openings");
        foreach (var (outer, inner) in w.DriveOpenings)
        {
            Vector3 mouth = (inner + outer) * .5f;
            foreach (float slope in new[] { -.15f, 0f, .15f })
            foreach (float depth in new[] { 1.2f, 3f, 6f })
            {
                Vector2 outward = Vector2.Normalize(new(slope, -1));
                Vector3 front = new(outward.X, 0, outward.Y);
                Vector3 curb = mouth - front * depth;
                Vector3[] paint = DriveOpening.Asphalt(outer, inner, curb, outward);
                if (paint == null || Crosses(paint) || !Inside(paint, mouth) || !Inside(paint, curb))
                    errors.Add($"asphalt misses a seam at {mouth}, depth {depth}");
                else if (paint.Any(p => Vector3.Dot(p - curb, front) < -.19f ||
                    MathF.Abs(Vector3.Dot(p - mouth, new(-outward.Y, 0, outward.X))) > 5.7f))
                    errors.Add("asphalt leaves the driveway");
            }
        }
        if (w.Paths.Count == 0 || !Inside(w.Squares[0], w.Paths[0].A) || !w.ToBuses)
            errors.Add("no path from the sidewalk through the square to the stop");
        var walk = w.CourtWalk;
        if (!f.Crossings && walk.Count == 0) return;
        if (walk.Count(s => s.Name == Walkways.Zebra) != 2) { errors.Add("missing crossings"); return; }
        foreach (Vector3 end in new[] { walk[0].A, walk[^1].D })
            if (!Inside(w.Squares[0], end) && !Inside(w.Kerbs[0], end)) errors.Add($"isolated walk at {f.Here(end)}");
        for (int i = 0; i < walk.Count; i++)
        {
            var s = walk[i];
            if (i > 0 && s.A != walk[i-1].D || Vector3.Distance(s.A, s.D) < .4f) errors.Add("broken walking chain");
            bool cross = s.Name == Walkways.Zebra;
            if (cross && !Inside(w.Streets[0], (s.A + s.D) * .5f)) errors.Add("crosswalk not over the drive");
            for (int k = 1; k < 40; k++)
            {
                Vector3 p = Vector3.Lerp(s.A, s.D, k / 40f);
                if (!cross && Inside(w.Streets[0], p) && MathF.Min(Vector3.Distance(p, s.A), Vector3.Distance(p, s.D)) > .15f)
                { errors.Add($"walk crosses unmarked asphalt at {f.Here(p)}"); break; }
                if (w.Covers.Any(c => Inside(c.Outline, p))) { errors.Add($"walk crosses planting at {f.Here(p)}"); break; }
                var obstacle = w.Things.Find(t => Vector3.Distance(t.P, p) < (t.Name == Walkways.Tree ? 1f : .45f));
                if (obstacle.Name != null) { errors.Add($"{obstacle.Name} blocks walk at {f.Here(p)}"); break; }
            }
        }
    }

    /// <summary>The lanes for buses and taxis: do they hang together, can the game join them to the street, are the stops on them, is nothing in their way?</summary>
    public static void Turn(bool left, float reachLow, float reachHigh, Walkways w, Mesh mesh, List<string> e)
    {
        float hx = w.LotW * 4f, hz = w.LotD * 4f; var nodes = new Dictionary<int, List<(Vector3 P, Vector3 T, bool Out)>>(); var on = new List<Vector3>();
        foreach (var q in w.Drives)
        {
            void N(int n, Vector3 p, Vector3 t, bool o) { if (!nodes.ContainsKey(n)) nodes[n] = new(); nodes[n].Add((p, Vector3.Normalize(t), o)); }
            N(q.From, q.A, q.B - q.A, true); N(q.To, q.D, q.D - q.C, false); for (int i = 0; i <= 60; i++) on.Add(Bez(new[] { q.A, q.B, q.C, q.D }, 0, i / 60f)); if (Vector3.Distance(q.A, q.D) < 5.5f) e.Add($"a lane of {Vector3.Distance(q.A, q.D):0.0} m");
        }
        if (w.Drives.Count != 6 || nodes.Count != 6) e.Add("lanes " + w.Drives.Count + ", nodes " + nodes.Count);
        foreach (var (n, l) in nodes)
        {
            if (l.Any(x => x.P != l[0].P)) e.Add("the ends of the lanes at " + n + " are not the same place"); if (l.Any(x => Vector3.Dot(x.T, l[0].T) < .999f)) e.Add("a kink at " + n);
            if (l.Count == 1) { bool begin = n == 0, low = begin != left; Vector3 away = l[0].T * (l[0].Out ? -1 : 1); if (n != 0 && n != 5 || l[0].Out != begin) e.Add("a loose end"); if (away.Z < .75f) e.Add($"an end leans too much: {away.Z:0.00}"); float reach = low ? reachLow : reachHigh, gap = hz + reach - l[0].P.Z; if (gap < 0f || gap > Rotary.Spare + .01f) e.Add($"an end is {gap:0.00} m before the street"); }
            else if (!l.Any(x => x.Out) || l.All(x => x.Out)) e.Add("nobody can drive on at " + n);
        }
        if (nodes.TryGetValue(0, out var a) && nodes.TryGetValue(5, out var b) && a[0].P.X < b[0].P.X == left) e.Add("the lanes run against the traffic");
        if (w.Buses.Count != 1 || w.Taxis.Count != 1) e.Add("stops for buses or taxis");
        foreach (var (p, before) in w.Buses.Select(x => (x.P, 10f)).Concat(w.Taxis.Select(x => (x.P, 9f))))
        {
            var lane = w.Drives.OrderBy(q => Enumerable.Range(0, 61).Min(i => Vector3.Distance(p, Bez(new[] { q.A, q.B, q.C, q.D }, 0, i / 60f)))).First(); if (on.Min(x => Vector3.Distance(x, p)) > .2f) e.Add("a stop off the lane"); if (Vector3.Distance(p, lane.A) < before || Vector3.Distance(p, lane.D) < 2f) e.Add($"a stop {Vector3.Distance(p, lane.A):0.0} m from the beginning of its lane, {Vector3.Distance(p, lane.D):0.0} m from the end");
            float walk = w.Kerbs.SelectMany(k => k.Select((v, i) => (v, k[(i + 1) % k.Length]))).Min(s => { var d = s.Item2 - s.v; float t = Math.Clamp(Vector3.Dot(p - s.v, d) / d.LengthSquared(), 0, 1); return Vector3.Distance(p, s.v + d * t); }); if (walk > 3f) e.Add($"the pavement is {walk:0.0} m from a stop");
            // on the side where the doors are
            var t = Vector3.Normalize(lane.D - lane.A); var door = p + new Vector3(t.Z, 0, -t.X) * (left ? -1 : 1) * 2.4f; if (door.Z > p.Z) e.Add("the doors open to the street");
        }
        if (!w.ToBuses) e.Add("no way from the square to the buses");
        foreach (var k in w.Kerbs.Concat(w.Streets)) { if (Crosses(k)) e.Add("an area of the lanes crosses itself"); for (int i = 0; i < k.Length; i++) if (Vector3.Distance(k[i], k[(i + 1) % k.Length]) < .1f) e.Add("two corners of an area in one place"); }
        foreach (var k in w.Kerbs) { if (k.Any(p => MathF.Abs(p.X) > hx - .3f || MathF.Abs(p.Z) > hz - .3f)) e.Add("the pavement leaves the lot"); if (on.Any(p => Enumerable.Range(0, 12).Any(i => Inside(k, p + 1.4f * new Vector3(MathF.Cos(i * .5236f), 0, MathF.Sin(i * .5236f)))))) e.Add("a lane touches the pavement"); if (k.Any(p => Inside(w.Squares[0], p)) || w.Squares[0].Any(p => Inside(k, p))) e.Add("the pavement lies on the square"); }
        foreach (var k in w.Streets) { if (on.Any(p => p.Z < hz + .2f && Enumerable.Range(0, 12).Any(i => { var q = p + 1.3f * new Vector3(MathF.Cos(i * .5236f), 0, MathF.Sin(i * .5236f)); return q.Z < hz && !Inside(k, q); }))) e.Add("a lane leaves its paving"); if (k.Any(p => Inside(w.Squares[0], p)) || w.Squares[0].Any(p => Inside(k, p))) e.Add("the lanes lie on the square"); float z = k.Max(p => p.Z); if (z < hz + MathF.Max(reachLow, reachHigh)) e.Add("the paving ends before the street"); }
        // nothing stands where they drive
        int hit = 0; Vector3 at = default; foreach (var v in mesh.V) { var p = w.ToBuilding(v.P); if (p.Y < .2f || p.Y > 4.3f || MathF.Abs(p.X) > hx || p.Z < -hz) continue; if (on.Any(q => (q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z) < 1.45f * 1.45f)) { hit++; at = p; } } if (hit > 0) e.Add($"{hit} corners stand on the lanes, one at {at}");
    }

    public static Vector3 Bez(IReadOnlyList<Vector3> b, int c, float t) { float u = 1 - t; return b[c] * (u * u * u) + b[c + 1] * (3 * u * u * t) + b[c + 2] * (3 * u * t * t) + b[c + 3] * (t * t * t); }

    public static void Run()
    {
        int bad = 0; void Say(bool ok, string t) { if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + t); }
        // 1. a free curve that happens to be an arc must give the same station as the exact arc
        foreach (var (r, sl) in new[] { (0f, 0f), (300f, .015f), (-150f, -.03f), (1000f, .02f) })
        {
            var a = new Alignment(r, sl); var f = new Alignment(Drive(200, _ => r == 0 ? 0 : 1 / r, _ => sl, 25, new(5210, 480, -3120), 2.1f)); float e = 0, en = 0;
            for (float z = -99; z <= 99; z += .37f) foreach (float x in new[] { -15f, 0, 15 }) { e = MathF.Max(e, Vector3.Distance(a.Map(new(x, 3, z)), f.Map(new(x, 3, z)))); var n = Vector3.Normalize(new Vector3(.3f, .8f, .5f)); en = MathF.Max(en, Vector3.Distance(a.MapNormal(n, z), f.MapNormal(n, z))); }
            Say(e < .005f && en < .002f, $"arc R={r} slope={sl}: free curve differs from the exact arc by {e * 1000:0.00} mm, normals {en:0.00000}");
        }
        // 2. free shapes within the limits: whole stations
        var rnd = new Random(7); var shapes = new List<(string, List<Vector3>, float)>();
        foreach (float len in new[] { 80f, 124, 220, 480 })
        {
            shapes.Add(($"S-curve {len}", Drive(len, s => Wave(s - len / 2, len) / (len < 100 ? 185 : 155), _ => 0), len)); shapes.Add(($"hill {len}", Drive(len, _ => 0, s => .029f * Wave(s - len / 2, len)), len));
            shapes.Add(($"tightening {len}", Drive(len, s => s / len / 155, s => .02f * s / len), len)); shapes.Add(($"S and hill {len}", Drive(len, s => -Wave(s - len / 2, len) / 160, s => -.028f * Wave(s - len / 2, len), 12), len));
        }
        for (int i = 0; i < 36; i++)
        {
            float len = 80 + 400 * rnd.NextSingle(), k1 = rnd.NextSingle() * 2 - 1, k2 = rnd.NextSingle() * 2 - 1, g1 = rnd.NextSingle() * 2 - 1, g2 = rnd.NextSingle() * 2 - 1, w1 = 60 + 200 * rnd.NextSingle(), w2 = 60 + 200 * rnd.NextSingle();
            shapes.Add(($"random {i}", Drive(len, s => (k1 * Wave(s, w1) + k2 * Wave(s + 31, w2)) / 2 / 152, s => (g1 * Wave(s, w2) + g2 * Wave(s + 17, w1)) / 2 * .0295f, 10 + 40 * rnd.NextSingle(), new(rnd.Next(-7000, 7000), rnd.Next(300, 900), rnd.Next(-7000, 7000)), 6 * rnd.NextSingle()), len));
        }
        var lines = new string[shapes.Count]; var oks = new bool[shapes.Count];
        Parallel.For(0, shapes.Count, i =>
        {
            var (name, bz, len) = shapes[i]; var al = new Alignment(bz); var spec = new StationSpec { Length = al.Length, Track = al }; float edge = 0, high = 0; int nan = 0, flip = 0, tris = 0, tang = 0; double tm = 0; var issues = TrackRules.Check(al, al.Length).Where(x => x.Problem != TrackProblem.HallTooTight && x.Problem != TrackProblem.HallTooSteep).ToList();
            // the given curves, densely, in the station's frame: measured without using the table
            float ca = MathF.Cos(al.Heading), sa = MathF.Sin(al.Heading); var line = new List<Vector3>();
            for (int c = 0; c < bz.Count; c += 4) for (int j = 0; j < 400; j++) { var q = Bez(bz, c, j / 400f) - al.Origin; line.Add(new(q.X * ca - q.Z * sa, q.Y, q.X * sa + q.Z * ca)); }
            // tightest radius straight from the formula of the curves
            float kmax = 0; for (int c = 0; c < bz.Count; c += 4) for (int j = 0; j <= 400; j++)
            {
                float t = j / 400f, u = 1 - t; var d1 = 3 * (u * u * (bz[c + 1] - bz[c]) + 2 * u * t * (bz[c + 2] - bz[c + 1]) + t * t * (bz[c + 3] - bz[c + 2])); var d2 = 6 * (u * (bz[c + 2] - 2 * bz[c + 1] + bz[c]) + t * (bz[c + 3] - 2 * bz[c + 2] + bz[c + 1]));
                kmax = MathF.Max(kmax, MathF.Abs(d1.X * d2.Z - d1.Z * d2.X) / MathF.Pow(d1.X * d1.X + d1.Z * d1.Z, 1.5f));
            }
            float formula = kmax < 1e-4f ? 0 : 1 / kmax; bool radiusOk = formula == 0 ? al.Radius == 0 || MathF.Abs(al.Radius) > 9000 : MathF.Abs(MathF.Abs(al.Radius) / formula - 1) < .06f;
            for (int l = 0; l < 3; l++)
            {
                var sw = Stopwatch.StartNew(); var m = ModernStation.Build(spec, l); if (l == 0) { tm = sw.Elapsed.TotalMilliseconds; tris = m.Triangles; }
                var g = GameModel.From(m); if (g.Parts.Count != GameMaterials.Usual) nan++; foreach (var p in g.Parts) foreach (var t in p.T) if (!(MathF.Abs(new Vector3(t.X, t.Y, t.Z).Length() - 1) < .01f)) tang++;
                for (int k = 0; k < m.Triangles; k++)
                {
                    Vtx p = m.V[k * 3], q = m.V[k * 3 + 1], t = m.V[k * 3 + 2]; var c = Vector3.Cross(q.P - p.P, t.P - p.P); if (!float.IsFinite(c.X + c.Y + c.Z + p.N.X + p.UV.X)) nan++; if (Vector3.Dot(c, p.N + q.N + t.N) < 0) flip++;
                    if (l == 0 && m.M[k] == Mat.Coping && p.N.Y > .9f) foreach (var v in new[] { (p.P + q.P) / 2, (q.P + t.P) / 2, (t.P + p.P) / 2 })
                    {
                        float best = 1e9f, y = 0; int at = 0; for (int j = 0; j < line.Count; j++) { float dx = line[j].X - v.X, dz = line[j].Z - v.Z, d = dx * dx + dz * dz; if (d < best) { best = d; y = line[j].Y; at = j; } }
                        if (at == 0 || at == line.Count - 1) continue;  // beyond the very ends
                        edge = MathF.Max(edge, spec.Edge - MathF.Sqrt(best)); high = MathF.Max(high, MathF.Abs(v.Y - y - spec.PlatformTop));
                    }
                }
            }
            oks[i] = nan == 0 && flip == 0 && tang == 0 && edge < .006f && high < .01f && issues.Count == 0 && radiusOk;
            lines[i] = $"{name}: L={al.Length:0} Rmin={al.Radius:0} (formula {formula:0}) steepest={al.Slope * 1000:0.0}‰ {tris} tris {tm:0} ms, broken {nan}, flipped {flip}, tangents {tang}, too close to the track {edge * 1000:0.0} mm, height off {high * 1000:0.0} mm" + (issues.Count > 0 ? " issues " + string.Join(",", issues) : "");
        });
        for (int i = 0; i < lines.Length; i++) if (!oks[i] || i < 12) Say(oks[i], lines[i]); Console.WriteLine($"{oks.Count(o => o)} of {oks.Length} free shapes ok");
        // 3. the limits
        void Rule(string n, List<Vector3> b, params TrackProblem[] want) { var a = new Alignment(b); var r = TrackRules.Check(a, a.Length); Say(r.Select(x => x.Problem).SequenceEqual(want), $"rule {n}: " + (r.Count == 0 ? "allowed" : string.Join(", ", r.Select(x => $"{x.Problem} at {x.At:0} m ({x.Value:0.###})")))); }
        Rule("straight", Drive(124, _ => 0, _ => 0)); Rule("R300 15‰", Drive(124, _ => 1 / 300f, _ => .015f)); Rule("R200", Drive(124, _ => 1 / 200f, _ => 0), TrackProblem.HallTooTight); Rule("R120 at one end", Drive(124, s => s > 100 ? 1 / 120f : 0, _ => 0), TrackProblem.TooTight);
        Rule("40‰", Drive(124, _ => 0, _ => .04f), TrackProblem.TooSteep); Rule("25‰", Drive(124, _ => 0, _ => .025f), TrackProblem.HallTooSteep); Rule("S-curve R137", Drive(80, s => Wave(s - 40, 80) / 155, _ => 0), TrackProblem.TooTight); Rule("60 m", Drive(60, _ => 0, _ => 0), TrackProblem.TooShort); Rule("500 m", Drive(500, _ => 0, _ => 0), TrackProblem.TooLong);
        var kink = Drive(62, _ => 0, _ => 0); kink.AddRange(Drive(62, _ => 0, _ => 0, 20, kink[^1], .05f)); Rule("kink of 3 degrees", kink, TrackProblem.TooTight);
        // 4. the record of a shape: read back it must give the same name and the same station, and lines beside the track must lie on it
        int same = 0; var names = new HashSet<string>(); float off = 0, side = 0;
        foreach (var (_, bz, _) in shapes)
        {
            var a = new StationShape("modern", bz); var b = StationShape.Parse(a.ToText().Replace("\n", "\r\n")); if (a.Name == b.Name && a.Track.SequenceEqual(b.Track) && a.Line.Length == b.Line.Length) same++; names.Add(a.Name);
            var line = new List<Vector3>(); for (int c = 0; c < bz.Count; c += 4) for (int j = 0; j <= 400; j++) line.Add(Bez(bz, c, j / 400f));
            foreach (float x in new[] { 0f, 6.45f, -6.45f })
            {
                var l = StationShape.Beside(a.Line, x, -a.Line.Length / 2, a.Line.Length / 2);
                for (int c = 0; c < l.Count; c += 4) for (int j = 0; j <= 10; j++) { var v = Bez(l, c, j / 10f); float d = line.Min(q => Vector3.Distance(q with { Y = 0 }, v with { Y = 0 })); if (x == 0) off = MathF.Max(off, d); else side = MathF.Max(side, MathF.Abs(d - MathF.Abs(x))); }
            }
        }
        Say(same == shapes.Count && names.Count == shapes.Count, $"shapes read back the same: {same} of {shapes.Count}, different names: {names.Count}"); Say(off < .4f && side < .05f, $"lines beside the track: middle within {off:0.000} m, platforms within {side:0.000} m");
        // 5. a working station: records, and the ways people take
        int same2 = 0, walk = 0, i2 = 0; float worstGap = 0, worstLane = 0, worstStep = 0; var names2 = new HashSet<string>();
        foreach (var (name, bz, _) in shapes)
        {
            int front = i2 % 2 == 0 ? 1 : -1; bool back = i2++ % 3 != 0; var a = new StationShape("modern", bz, front, back); var b = StationShape.Parse(a.ToText().Replace("\n", "\r\n"));
            if (a.Name == b.Name && a.Track.SequenceEqual(b.Track) && b.Front == front && b.Back == back && b.Works) same2++; names2.Add(a.Name); names2.Add(new StationShape("modern", bz).Name);
            string err = Ways(a, bz, ref worstGap, ref worstLane, ref worstStep); if (err == "") walk++; else Say(false, "ways of " + name + ": " + err);
        }
        Say(same2 == shapes.Count && names2.Count == 2 * shapes.Count, $"working stations read back the same: {same2} of {shapes.Count}, names differ from the decoration's");
        Say(walk == shapes.Count, $"ways through the station: {walk} of {shapes.Count} whole; ends that share a node are within {worstGap * 1000:0.00} mm, stops within {worstLane * 1000:0} mm of their place beside the track, stair ways within {worstStep * 100:0.0} cm of the treads");
        foreach (string junk in new[] { "", "StationShape 1\ntemplate modern\n1 2\n1 2 3\n1 2 3\n1 2 3", "StationShape 2\ntemplate modern\nfront up\nback no\n0 0 0\n0 0 40\n0 0 80\n0 0 124", "StationShape 1\ntemplate modern\nNaN 0 0\n1 2 3\n1 2 3\n1 2 3", "StationShape 1\ntemplate modern\n0 0 0\n1 2 3\n1 2 3\n1 2 3\n1 2 3" }) { bool threw = false; try { StationShape.Parse(junk); } catch (Exception) { threw = true; } Say(threw, "a damaged record is refused"); }
        Console.WriteLine(bad == 0 ? "all ok" : bad + " failed");
    }
}
