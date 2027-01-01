using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using StationStudio;
using StationStudio.Preview;

/// <summary>The grand classic hall, turned, beside the upper one of two tracks that cross, with its back to the lower platforms (Cross.Rear).</summary>
static class GrandCross
{
    static readonly CultureInfo I = CultureInfo.InvariantCulture;

    /// <summary>A straight line through a place of the map, "at" metres from its start.</summary>
    /// <summary>The whole of it so far aside on the map: what is looked up by the square metre must not depend on that. GRANDAT=x,z.</summary>
    static readonly Vector2 Aside = Environment.GetEnvironmentVariable("GRANDAT") is string t ? new Vector2(float.Parse(t.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(t.Split(',')[1], System.Globalization.CultureInfo.InvariantCulture)) : default;
    static List<Vector3> Line(float len, float turn, float y, float at, float slope = 0f)
    {
        const int n = 10; var r = new List<Vector3>(); var d = new Vector3(MathF.Sin(turn), slope, MathF.Cos(turn)); var o = new Vector3(3000 + Aside.X, y, -2000 + Aside.Y) - d * at; float h = len / n;
        for (int i = 0; i < n; i++) for (int k = 0; k < 4; k++) r.Add(o + d * h * (i + k / 3f)); return r;
    }

    /// <summary>"grandcross out.txt low high angle up lowLength side end wings high": side: of the upper tracks the hall is on, end: 1 = beyond the crossing. Without "rear" it stands 3 m off.</summary>
    /// <summary>"grandcross ways <record>...": can people get from the street to every end of a way; are the ways as steep as steps at most; does every open door have one.</summary>
    static void Ways(string file)
    {
        StationShape r = StationShape.Parse(System.IO.File.ReadAllText(file)); var w = new Walkways(r); var next = new Dictionary<int, List<int>>(); void Join(int a, int b) { if (!next.TryGetValue(a, out var l)) next[a] = l = new List<int>(); l.Add(b); } foreach (var q in w.Ways) { Join(q.From, q.To); Join(q.To, q.From); }
        var place = new Dictionary<int, Vector3>(); int odd = 0; float worst = 0f, longest = 0f; foreach (var q in w.Ways) { foreach (var (n, p) in new[] { (q.From, q.A), (q.To, q.D) }) if (!place.TryAdd(n, p) && Vector3.Distance(place[n], p) > 0.06f) { odd++; Console.WriteLine($"  node {n} is at {place[n]} and {p}"); } Vector3 d = q.D - q.A; float flat = MathF.Sqrt(d.X * d.X + d.Z * d.Z); longest = MathF.Max(longest, d.Length()); if (flat > 0.05f) worst = MathF.Max(worst, MathF.Abs(d.Y) / flat); }
        int start = w.Ways[0].From; var seen = new HashSet<int> { start }; var todo = new Queue<int>(seen); while (todo.Count > 0) foreach (int n in next[todo.Dequeue()]) if (seen.Add(n)) todo.Enqueue(n); int doors = 0, open = 0; if (r.Cross?.AtBack is Cross.Rear k) { var under = r.Cross.Lower.Bent; foreach (var d in k.Doors) if (d.Open) { open++; float x = k.Side > 0 ? r.Cross.Lower.Plan.Platforms[k.Platform].X1 - 1.7f : r.Cross.Lower.Plan.Platforms[k.Platform].X0 + 1.7f; Vector3 at = StationShape.ToMap(under, under.Map(new Vector3(x, r.Cross.Lower.Spec.PlatformTop, d.Z))); if (place.Any(p => seen.Contains(p.Key) && Vector3.Distance(w.ToMap(p.Value), at) < 0.1f)) doors++; } }
        Console.WriteLine($"{System.IO.Path.GetFileNameWithoutExtension(file)}: {w.Ways.Count} ways, {place.Count} nodes, {place.Count - seen.Count} not reached, {odd} odd, steepest {worst:0.00}, longest {longest:0.0}, doors {doors} of {open}");
    }

    /// <summary>"grandcross clear <record>...": does anything stand where people walk, from their knees to their heads? By the height of the way: what stands on a slope is measured from there.</summary>
    static void Clear(string file)
    {
        StationShape r = StationShape.Parse(System.IO.File.ReadAllText(file)); var w = new Walkways(r); Mesh m = ModernStation.Build(r, 0, true); const float cell = 1f, half = 0.24f, low = 0.45f, tall = 1.8f; var grid = new Dictionary<(int, int), List<int>>();
        Vector3 Map(Vector3 p) => StationShape.ToMap(r.Line, p);
        var v = new Vector3[m.V.Count]; for (int i = 0; i < v.Length; i++) v[i] = Map(m.V[i].P);
        for (int i = 0; i < v.Length; i += 3)
        {
            Vector3 lo = Vector3.Min(v[i], Vector3.Min(v[i + 1], v[i + 2])), hi = Vector3.Max(v[i], Vector3.Max(v[i + 1], v[i + 2])); for (int x = (int)MathF.Floor(lo.X / cell); x <= (int)MathF.Floor(hi.X / cell); x++) for (int z = (int)MathF.Floor(lo.Z / cell); z <= (int)MathF.Floor(hi.Z / cell); z++) { if (!grid.TryGetValue((x, z), out var l)) grid[(x, z)] = l = new List<int>(); l.Add(i); }
        }
        // a triangle against an upright box
        bool Hits(int i, Vector3 at) { var c = new Vector3(at.X, at.Y + (low + tall) / 2f, at.Z); var h = new Vector3(half, (tall - low) / 2f, half); Vector3 p = v[i] - c, q = v[i + 1] - c, s = v[i + 2] - c; bool Apart(Vector3 n) { if (n.LengthSquared() < 1e-10f) return false; float x = Vector3.Dot(p, n), y = Vector3.Dot(q, n), z = Vector3.Dot(s, n), e = h.X * MathF.Abs(n.X) + h.Y * MathF.Abs(n.Y) + h.Z * MathF.Abs(n.Z); return MathF.Min(x, MathF.Min(y, z)) > e || MathF.Max(x, MathF.Max(y, z)) < -e; } if (Apart(Vector3.UnitX) || Apart(Vector3.UnitY) || Apart(Vector3.UnitZ) || Apart(Vector3.Cross(q - p, s - p))) return false; foreach (Vector3 d in new[] { q - p, s - q, p - s }) if (Apart(Vector3.Cross(d, Vector3.UnitX)) || Apart(Vector3.Cross(d, Vector3.UnitY)) || Apart(Vector3.Cross(d, Vector3.UnitZ))) return false; return true; }
        int ways = 0, k = 0; var said = new List<string>(); foreach (var q in w.Ways)
        {
            Vector3 a = w.ToMap(q.A), b = w.ToMap(q.B), c = w.ToMap(q.C), d = w.ToMap(q.D); int n = Math.Max(2, (int)((d - a).Length() / 0.3f)); string hit = null; int hits = 0; for (int i = 1; i < n; i++) { float t = i / (float)n, u = 1 - t; Vector3 p = u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d; if (grid.TryGetValue(((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Z / cell)), out var l)) foreach (int j in l) if (Hits(j, p)) { hits++; hit ??= $"at {t * (d - a).Length():0.0} of {(d - a).Length():0.0} m, {p}: {m.M[j / 3]}"; break; } }
            if (hits > 0) { ways++; if (said.Count < 12) said.Add($"   way {k} ({a} to {d}): {hits} places, {hit}"); } k++;
        }
        Console.WriteLine($"{System.IO.Path.GetFileNameWithoutExtension(file)}: {ways} of {w.Ways.Count} ways have something in them"); foreach (string s in said) Console.WriteLine(s);
    }

    public static void Run(string[] a)
    {
        if (a[1] == "ways") { foreach (string f in a.Skip(2)) Ways(f); return; }
        if (a[1] == "size")     // of the hall of a terminus, whose front looks along the tracks: everything beyond the platforms
        {
            foreach (string f in a.Skip(2)) { var r = StationShape.Parse(System.IO.File.ReadAllText(f)); var m = ModernStation.Build(r, 0, true); float from = r.Spec.Z1 + 1f; var v = m.V.Where(q => q.P.Z > from).Select(q => q.P).ToList(); var high = v.Where(q => q.Y > 3f).ToList(); Console.WriteLine($"{System.IO.Path.GetFileNameWithoutExtension(f)}: wide {high.Max(q => q.X) - high.Min(q => q.X):0.0}, deep {high.Max(q => q.Z) - high.Min(q => q.Z):0.0} from {high.Min(q => q.Z):0.0}, top {v.Max(q => q.Y):0.0} over the rails, street {r.Head:0.00}"); } return;
        }
        if (a[1] == "clear") { foreach (string f in a.Skip(2)) Clear(f); return; }
        if (a[1] == "meet")     // does the finished station still pass, as it is looked at in the game: without a word about its back, and with it
        {
            foreach (string f in a.Skip(2)) { var whole = StationShape.Parse(System.IO.File.ReadAllText(f)); var below = whole.Cross.Lower; string Try(bool rear) { var w = Crossing.Look(whole, below, o => new Crossing.Footing(o), out float m, rear); return w + (m > 0 ? " " + m : ""); } Console.WriteLine($"{System.IO.Path.GetFileName(f)}: back at the platform {whole.Cross.AtBack != null}; {Try(false)}, told {Try(true)}"); } return;
        }
        var s = Make(a[2], a[3], float.Parse(a[4], I), float.Parse(a[5], I), float.Parse(a[6], I), int.Parse(a[7]), int.Parse(a[8]), a[9] != "0", a.Length > 10 && a[10] != "0", a.Contains("rear"), a.Contains("wrap"), out string note); Console.WriteLine(note); if (s != null) System.IO.File.WriteAllText(a[1], s.ToText());
    }

    public static StationShape Make(string low, string high, float angle, float up, float lowLength, int side, int end, bool wings, bool tall, bool rear, bool wrap, out string note)
    {
        note = ""; var lp = LayoutCheck.Parse(low, lowLength / 2); const float upper = 400f; float floor = -.4f - up; var plan0 = LayoutCheck.Parse(high, upper / 2); var form = new ClassicForm { Grand = true, Wings = wings, High = tall }; form.Turn = -side * end;       // Faces(side) == end: its back is to the crossing
        var lowLine = Line(lowLength, 0, 500, lowLength / 2); var line = Line(upper, angle * MathF.PI / 180, 500 + up, upper / 2); var own0 = new Dress { Classic = form };
        StationShape Under(int g) => new StationShape("classic", lowLine, g, false, plan: lp, gates: (-.4f, -.4f), bridge: 0, shut: true, dress: new Dress { Classic = new ClassicForm { High = tall } }); var its = new Survey(Under(1).Line); string lack = "no place";
        float exact = float.NaN, skew = 0f; if (rear)
        {
            var u0 = Under(side * (angle < 0 ? -1 : 1)); (StationSpec, Alignment) At(float at, float s) { var plan = plan0.Moved(at, 0f); var probe = new Alignment(line, upper / 2 + at); return (new StationSpec { Plan = plan, Track = probe, Length = probe.Length, Dress = own0, Floor = floor, Front = side, Inside = true, Skew = s }, probe.With(plan)); }
            float place = end * 46f; var no = Cross.RearAt(At, u0, -end, ref place, out skew); if (no != Cross.RearWhy.None) { note = "none: " + no + " at " + place + ", turned " + skew * 180 / MathF.PI; return null; } exact = place;
        }
        for (float d = 20; d <= 110; d += .5f)
        {
            if (rear && d > 20) break; float at = rear ? exact : end * d; var plan = plan0.Moved(at, 0f); if (plan == null) continue; var probe = new Alignment(line, upper / 2 + at); its.Locate(probe.Origin, out float x, out _, out _, 300); var u = Under(MathF.Sign(x)); var taken = new Crossing.Footing(u);
            bool Rails(Vector3 p) => its.Locate(p, out float q, out _, out float v, 300) && lp.Tracks.Any(t => MathF.Abs(q - u.Plan.At(t, v)) < 2.6f); float[] ground = Viaduct.Rows(new StationSpec { From = -upper / 2 - at, To = upper / 2 - at }).Select(z => plan.Platforms.Any(q => { Vector3 p = StationShape.ToMap(probe, probe.Map(new Vector3(Crossing.ColumnX(q, null), floor, z))); return Rails(p) || taken.Covers(p, Crossing.Beside); }) ? float.NaN : floor).ToArray();
            StationShape Upper(Cross.Record c) => new StationShape("classic", line, side, true, plan: plan, floor: floor, ground: ground, inside: true, at: at, cross: c, dress: own0); StationShape b; try { b = Upper(null); } catch (ArgumentException e) { lack = e.Message; continue; } b.Spec.Skew = skew;
            if (rear && Environment.GetEnvironmentVariable("MEET") != null) foreach (float over in (new[] { 0f, 1f, -1f }).Select(o => o * (ModernStation.BridgeAt(-.4f + 1.25f, false) + 1f))) { try { var w = new StationShape("classic", lowLine, MathF.Sign(x), false, plan: lp, gates: (-.4f, -.4f), bridge: over, shut: true, dress: new Dress { Classic = new ClassicForm { High = tall } }); string Say(bool r1) { var y = Crossing.Look(b, w, o => new Crossing.Footing(o), out float m1, r1); return y + (m1 > 0 ? $" {m1:0.00}" : ""); } Console.WriteLine($"   footbridge {over}: as Meet {Say(false)}, as Work {Say(true)}"); } catch (ArgumentException e) { Console.WriteLine($"   footbridge {over}: {e.Message}"); } }
            var why = Crossing.Look(b, u, o => ReferenceEquals(o, u) ? taken : new Crossing.Footing(o), out float most, rear); if (why != Crossing.Why.None) { lack = why + " " + most; continue; } var r = Cross.Between(b, u); if (r == null) { lack = "a platform is not reached"; continue; } if (wrap) { r.Wrap = true; r.Clear = true; } if (rear) r.Rear = skew;
            try { var made = Upper(r); note = $"hall {at:0.00} m aside, door {r.Door}, stairs {r.Stairs.Count}, floor between {r.Mid:0.0}"; if (made.Cross.AtBack is Cross.Rear k) note += $"\nback wall on side {k.Side}, skew {skew * 180 / MathF.PI:0.000}, galleries {k.Left:0.00} {k.Right:0.00}: " + string.Join(" ", k.Doors.Select(o => $"{o.Wing}:{o.X:0.0}@{o.Z:0.0} gap {o.Gap:0.00} up {o.High:0.00}{(o.Open ? "" : " shut")}")); return made; } catch (ArgumentException e) { lack = e.Message; }
        }
        note = "none: " + lack; return null;
    }
}
