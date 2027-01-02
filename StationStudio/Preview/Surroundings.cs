using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio.Preview;

/// <summary>Stand-ins for what the game itself provides (track, ground, trains, people, trees), so the pictures have scale.</summary>
static class Surroundings
{
    static Vector3 P(float x, float y, float z) => new(x, y, z);

    /// <summary>Elevated stations: how much higher than the hall's floor the ground is at z; null = level.</summary>
    public static Func<float, float> Slope;

    /// <summary>A terminus: the street before its hall, from the track; null = tracks that go on.</summary>
    public static float? Head;

    /// <summary>Tracks, trains and people of a station, nothing beside it.</summary>
    public static Mesh Plain(StationSpec s)
    {
        var b = new MeshBuilder(s.Line); float far = 230, bed = s.Plan.Tracks[^1] + 2; void Flat(float x0, float x1, float z0, float z1, float y, Mat m) => b.Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), Vector3.UnitY, m);
        if (s.Elevated) { float half = s.Length / 2; Deck(b, s, far); } else Flat(-bed, bed, -far, far, -.07f, Mat.Ballast);
        foreach (float c in s.Plan.Tracks)
        {
            if (s.Elevated) Flat(c - 1.6f, c + 1.6f, -far, far, -.07f, Mat.Ballast); for (float z = -far; z < far; z += .62f) b.Box(c - 1.15f, c + 1.15f, -.16f, -.045f, z - .12f, z + .12f, Mat.Sleeper, .015f, MeshBuilder.Skip.NegY);
            foreach (float r in new[] { -.55f, .55f }) b.Box(c + r - .04f, c + r + .04f, -.05f, .1f, -far, far, Mat.Stainless);
        }
        var rnd = new Random(3); Train(b, s.Plan.Tracks[0], s.Line.Mid - 60, 5); Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell };
        foreach (var pl in s.Plan.Platforms) for (int i = 0; i < 22; i++) Person(b, P(i % 2 == 0 ? pl.X0 + 1.6f : pl.X1 - 1.6f, s.PlatformTop, s.Line.Mid - 80 + 160 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], i % 4 == 0);
        return b.Mesh;
    }

    /// <summary>A hillside that falls away along the tracks: "depth" below them, counted from the first way in. Where it is near, they lie on an embankment.</summary>
    public static Mesh Hill(StationSpec s, Func<float, float> depth)
    {
        Mesh m = Plain(s); var b = new MeshBuilder(s.Line); float bed = s.Plan.Tracks[^1] + 2.6f; const float far = 230, step = 4; var rnd = new Random(5);
        for (float z = -far; z < far; z += step)
        {
            float a = -depth(z) - .12f, c = -depth(z + step) - .12f; b.Quad(P(-140, a, z), P(140, a, z), P(140, c, z + step), P(-140, c, z + step), Vector3.UnitY, Mat.Grass); bool high = depth(z + step / 2) > 4f;
            if (high) b.Extrude(new[] { new Vector2(-bed + .5f, -2.5f), new Vector2(bed - .5f, -2.5f), new Vector2(bed, -.6f), new Vector2(bed, -.1f), new Vector2(-bed, -.1f), new Vector2(-bed, -.6f) }, z, z + step, false, Mat.Concrete);
            else foreach (int g in new[] { -1, 1 }) b.Quad(P(g * bed, -.08f, z), P(g * bed, -.08f, z + step), P(g * (bed + 1.2f * -c), c, z + step), P(g * (bed + 1.2f * -a), a, z), P(g, .8f, 0), Mat.Grass);
        }
        for (float z = -far + 8; z < far; z += 28) if (depth(z) > 6f) b.Box(-1f, 1f, -depth(z) - 1, -2.4f, z - .8f, z + .8f, Mat.Concrete, .1f);
        for (int i = 0; i < 26; i++) { float x = (i % 2 == 0 ? 1 : -1) * (34 + 60 * (float)rnd.NextDouble()), z = -150 + 300 * (float)rnd.NextDouble(); Tree(b, P(x, -depth(z), z), 7 + 5 * (float)rnd.NextDouble(), rnd); }
        m.V.AddRange(b.Mesh.V); m.M.AddRange(b.Mesh.M); return m;
    }

    /// <summary>Tracks over the middle of a broad road, pavements and trees beside it.</summary>
    public static Mesh Road(StationSpec s)
    {
        var o = s.Over; float street = o.Street, far = 230; float keep = s.Floor; Mesh under; s.Floor = street; try { under = Plain(s); } finally { s.Floor = keep; }
        var b = new MeshBuilder(s.Line); b.Level = true; void Flat(float x0, float x1, float z0, float z1, float y, Mat m) => b.Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), Vector3.UnitY, m);
        float r = o.Right - (o.OnWalk(1) ? Over.Kerb : .9f), l = -o.Left + (o.OnWalk(-1) ? Over.Kerb : .9f); Flat(l, r, -far, far, street - .12f, Mat.Asphalt);
        // "MEDIAN=7.6": a green strip that wide on either side of the middle, under the columns
        float mid = float.Parse(Environment.GetEnvironmentVariable("MEDIAN") ?? "0");
        if (mid > 0)
        {
            Flat(-mid, mid, -far, far, street, Mat.Grass); foreach (int g in new[] { -1, 1 }) { b.Box(g * mid - .15f, g * mid + .15f, street - .3f, street + .03f, -far, far, Mat.Concrete, .02f); Flat(g * (mid + .35f) - .06f, g * (mid + .35f) + .06f, -far, far, street - .11f, Mat.WhiteLine); }
        }
        var lines = new List<float>(); if (mid == 0) for (float x = l + 3.4f; x < r - 2; x += 3.4f) lines.Add(x);
        else for (float x = mid + .5f + 3.4f; x < 40; x += 3.4f) { if (x < r - 2) lines.Add(x); if (-x > l + 2) lines.Add(-x); }
        foreach (float x in lines) for (float z = -far; z < far; z += 8) Flat(x - .07f, x + .07f, z, z + 4, street - .11f, Mat.WhiteLine);
        foreach (int g in new[] { -1, 1 }) { float e = g > 0 ? r : l, a = e + g * (o.OnWalk(g) ? o.Walk(g) : 11), c = e + g * 90; b.Box(MathF.Min(e, e + g * .3f), MathF.Max(e, e + g * .3f), street - .3f, street + .02f, -far, far, Mat.Concrete, .02f); Flat(MathF.Min(e, a), MathF.Max(e, a), -far, far, street, Mat.Plaza); Flat(MathF.Min(a, c), MathF.Max(a, c), -far, far, street - .01f, Mat.Grass); }
        var rnd = new Random(5); for (int i = 0; i < 26; i++) foreach (int g in new[] { -1, 1 }) Tree(b, P((g > 0 ? r : l) + g * (14 + 7 * (float)rnd.NextDouble()), street, -far + 18 * i), 7f + 4 * (float)rnd.NextDouble(), rnd);
        Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell }; for (int i = 0; i < 40; i++) { int g = i % 2 == 0 ? 1 : -1; Person(b, P((g > 0 ? r : l) + g * (1.6f + 8 * (float)rnd.NextDouble()), street, -50 + 90 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], true); }
        for (int i = 0; i < 8; i++) Person(b, P(-8 + 16 * (float)rnd.NextDouble(), keep, -5 + 9 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], true);
        // boxes about the size of cars
        for (int i = 0; i < 22; i++) { float x = l + 1.7f + 3.4f * rnd.Next((int)((r - l) / 3.4f)), z = -160 + 15 * i; if (mid > 0) { int g = i % 2 == 0 ? -1 : 1, lanes = (int)(((g > 0 ? r : -l) - mid - .4f) / 3.4f); x = g * (mid + .5f + 1.7f + 3.4f * rnd.Next(lanes)); } Mat m = cl[rnd.Next(5)]; b.Box(x - .9f, x + .9f, street + .15f, street + .85f, z - 2.1f, z + 2.1f, m, .15f); b.Box(x - .8f, x + .8f, street + .85f, street + 1.4f, z - 1.2f, z + 1.1f, Mat.SteelDark, .15f); }
        b.Mesh.V.AddRange(under.V); b.Mesh.M.AddRange(under.M); return b.Mesh;
    }

    /// <summary>Tracks in the game's own cutting, the land on both sides, a street in front.</summary>
    public static Mesh Cutting(StationSpec s)
    {
        var b = new MeshBuilder(s.Line); var plain = Plain(s); float far = 230, st = 36f + s.Plan.Shift; var rnd = new Random(5); Cut c = s.Cut;
        void Land(float x0, float x1, float z0, float z1, Func<float, float> y, Mat m) { int n = Math.Max(1, (int)MathF.Ceiling((z1 - z0) / 4)); for (int i = 0; i < n; i++) { float a = z0 + (z1 - z0) * i / n, e = z0 + (z1 - z0) * (i + 1) / n; b.Quad(P(x0, y(a), a), P(x1, y(a), a), P(x1, y(e), e), P(x0, y(e), e), Vector3.UnitY, m); } }
        foreach (int g in new[] { 1, -1 })
        {
            float w = Cut.Wall(s.Plan, g) + Cut.Thick / 2, own = g * s.Plan.Tracks[g > 0 ? s.Plan.Tracks.Length - 1 : 0] + 4f; Func<float, float> y = z => c.Beside(s, g, z); void Side(float x0, float x1, float z0, float z1, float up, Mat m) => Land(MathF.Min(g * x0, g * x1), MathF.Max(g * x0, g * x1), z0, z1, z => y(z) + up, m);
            Side(w, own < w ? w + .01f : own, s.Z0, s.Z1, 0, Mat.Grass); Side(own, 90, -far, s.Z0, 0, Mat.Grass); Side(own, 90, s.Z1, far, 0, Mat.Grass); float open = g == s.Front ? 11 + s.Plan.Shift : 90; Side(w, open, s.Z0, s.Z1, 0, Mat.Grass);
            if (g == s.Front) { Side(open, st, s.Z0, -34, 0, Mat.Grass); Side(open, st, 44, s.Z1, 0, Mat.Grass); Side(open, st, -34, 44, .01f, Mat.Plaza); Side(st, st + 9, s.Z0, s.Z1, -.05f, Mat.Asphalt); Side(st + 9, 90, s.Z0, s.Z1, 0, Mat.Plaza); }
            foreach (int e in new[] { -1, 1 })
            {
                // the game's walls beyond the station
                float z0 = e > 0 ? s.Z1 : -far, z1 = e > 0 ? far : s.Z0; for (float z = z0; z < z1 - .1f; z += 6) { float q = MathF.Min(z + 6, z1); b.Box(MathF.Min(g * (own - 1), g * own), MathF.Max(g * (own - 1), g * own), -.4f, MathF.Max(y(z), y(q)) + .3f, z, q, Mat.Concrete); }
            }
            for (int i = 0; i < 16; i++) Tree(b, P(g * ((g == s.Front ? st + 14 : w + 6) + 9 * (float)rnd.NextDouble()), y(-100 + i * 14), -100 + i * 14 + 4 * (float)rnd.NextDouble()), 7f + 4 * (float)rnd.NextDouble(), rnd);
        }
        Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell }; for (int i = 0; i < 18; i++) { float z = -22 + 56 * (float)rnd.NextDouble(); Person(b, P(s.Front * (s.Plan.Shift + 17 + 17 * (float)rnd.NextDouble()), c.Beside(s, s.Front, z), z), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], true); }
        for (int i = 0; i < 9; i++) Person(b, P(-8 + 16 * (float)rnd.NextDouble(), s.Floor, -5 + 9 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], true);
        b.Mesh.V.AddRange(plain.V); b.Mesh.M.AddRange(plain.M); return b.Mesh;
    }

    static Mesh BuildHead(StationSpec s, float street)
    {
        var b = new MeshBuilder(s.Line); float far = 230, end = s.Z1 + ModernStation.HeadTrack, hall = s.PlatformEnd, half = ModernStation.HeadHalf(s.Plan, out float mid, s.Dress.Classic), lot = hall + 8 * ModernStation.HeadCells(s.Dress.Classic), bed = s.Plan.Tracks[^1] + 2; var rnd = new Random(5);
        void Flat(float x0, float x1, float z0, float z1, float y, Mat m) => b.Quad(P(x0, y, z0), P(x1, y, z0), P(x1, y, z1), P(x0, y, z1), Vector3.UnitY, m);
        Flat(s.Plan.Tracks[0] - 2, bed, -far, end, -.07f, Mat.Ballast);
        foreach (float c in s.Plan.Tracks)
        {
            for (float z = -far; z < end; z += .62f) b.Box(c - 1.15f, c + 1.15f, -.16f, -.045f, z - .12f, z + .12f, Mat.Sleeper, .015f, MeshBuilder.Skip.NegY);
            foreach (float r in new[] { -.55f, .55f }) { float x = c + r; b.Extrude(new[] { new Vector2(x - .07f, -.05f), new Vector2(x + .07f, -.05f), new Vector2(x + .07f, -.035f), new Vector2(x + .012f, -.02f), new Vector2(x + .012f, .06f), new Vector2(x + .034f, .07f), new Vector2(x + .034f, .095f), new Vector2(x + .02f, .10f), new Vector2(x - .02f, .10f), new Vector2(x - .034f, .095f), new Vector2(x - .034f, .07f), new Vector2(x - .012f, .06f), new Vector2(x - .012f, -.02f), new Vector2(x - .07f, -.035f) }, -far, end, false, Mat.Rail); }
        }
        Flat(-90, 90, -far, hall, -.12f, Mat.Grass); Flat(-90, mid - half - 1, hall, lot, street - .02f, Mat.Grass); Flat(mid + half + 1, 90, hall, lot, street - .02f, Mat.Grass); Flat(mid - half - 1, mid + half + 1, hall + (s.Dress.Classic == null ? 15 : ModernStation.HeadEdge(s.Dress.Classic) - 2), lot, street, Mat.Plaza);
        Flat(-120, 120, lot, lot + 4, street, Mat.Plaza); b.Box(-120, 120, street - .3f, street + .02f, lot + 4, lot + 4.3f, Mat.Concrete, .02f); Flat(-120, 120, lot + 4.3f, lot + 14, street - .12f, Mat.Asphalt); for (float x = -120; x < 120; x += 8) Flat(x, x + 4, lot + 9, lot + 9.15f, street - .11f, Mat.WhiteLine); Flat(-120, 120, lot + 14, 230, street - .02f, Mat.Grass);
        for (int i = 0; i < 18; i++) { float z = -110 + 13 * i; if (z > hall - 6) break; Tree(b, P(mid - half - 6 - 9 * (float)rnd.NextDouble(), -.1f, z), 7f + 3 * (float)rnd.NextDouble(), rnd); Tree(b, P(mid + half + 6 + 9 * (float)rnd.NextDouble(), -.1f, z + 5), 7f + 3 * (float)rnd.NextDouble(), rnd); }
        Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell }; Mat C() => cl[rnd.Next(5)];
        for (int i = 0; i < s.Plan.Tracks.Length; i += 2) Train(b, s.Plan.Tracks[i], s.Z1 - 98, 5);
        foreach (var pl in s.Plan.Platforms) for (int i = 0; i < 14; i++) Person(b, P(i % 2 == 0 ? pl.X0 + 1.6f : pl.X1 - 1.6f, s.PlatformTop, s.Z1 + 3 - 70 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, C(), C(), i % 5 == 0);
        for (int i = 0; i < 16; i++) Person(b, P(mid + (half - 2) * (2 * (float)rnd.NextDouble() - 1), s.PlatformTop, hall + 1.5f + 12 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, C(), C(), true);
        for (int i = 0; i < 14; i++) Person(b, P(mid + half * (2 * (float)rnd.NextDouble() - 1), street, lot - 1 + 4.5f * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, C(), C(), true);
        var f = new MeshBuilder(new Alignment()); f.Quad(P(-3000, -2.6f, -3000), P(3000, -2.6f, -3000), P(3000, -2.6f, 3000), P(-3000, -2.6f, 3000), Vector3.UnitY, Mat.Grass); b.Mesh.V.AddRange(f.Mesh.V); b.Mesh.M.AddRange(f.Mesh.M);
        Wheels(b, s, 0f);
        return b.Mesh;
    }

    public static float Tracks(MeshBuilder b, StationSpec s, float far)
    {
        float g = s.Plan.Classic ? s.Edge + .34f : s.Plan.Tracks[^1] + 1.99f;
        b.Quad(P(-g, -.07f, -far), P(g, -.07f, -far), P(g, -.07f, far), P(-g, -.07f, far), Vector3.UnitY, Mat.Ballast);
        foreach (float c in s.Plan.Tracks)
        {
            for (float z = -far; z < far; z += .62f) b.Box(c - 1.15f, c + 1.15f, -.16f, -.045f, z - .12f, z + .12f, Mat.Sleeper, .015f, MeshBuilder.Skip.NegY);
            foreach (float r in new[] { -.55f, .55f }) { float x = c + r; b.Extrude(new[] { new Vector2(x - .07f, -.05f), new Vector2(x + .07f, -.05f), new Vector2(x + .07f, -.035f), new Vector2(x + .012f, -.02f), new Vector2(x + .012f, .06f), new Vector2(x + .034f, .07f), new Vector2(x + .034f, .095f), new Vector2(x + .02f, .10f), new Vector2(x - .02f, .10f), new Vector2(x - .034f, .095f), new Vector2(x - .034f, .07f), new Vector2(x - .012f, .06f), new Vector2(x - .012f, -.02f), new Vector2(x - .07f, -.035f) }, -far, far, false, Mat.Rail); }
        }
        return g;
    }

    public static Mesh Build(StationSpec s, bool people)
    {
        if (Head != null) return BuildHead(s, Head.Value);
        var b = new MeshBuilder(s.Line); float far = 230;
        float g = Tracks(b, s, far), wide = s.Plan.Shift;
        // ground: lawn, plaza on the right, street behind it
        void Flat(float x0, float x1, float z0, float z1, float y, Mat m) { int n = Slope == null ? 1 : (int)MathF.Ceiling((z1 - z0) / 4); for (int i = 0; i < n; i++) { float a = z0 + (z1 - z0) * i / n, c = z0 + (z1 - z0) * (i + 1) / n; b.Quad(P(x0, y, a), P(x1, y, a), P(x1, y, c), P(x0, y, c), Vector3.UnitY, m); } }
        float low = s.Elevated ? s.Floor : 0f; if (s.Elevated) Deck(b, s, far); int lawn = b.Mesh.V.Count; if (s.Elevated) { b.Level = true; b.X = Matrix4x4.CreateTranslation(0, low, 0); Flat(-g, g, -far, far, 0, Mat.Grass); }
        float st = s.Flank != null ? s.Plan.SquareX0 + s.Flank.Aside + 24f : s.Mall != null ? 38f + wide : s.Dress.Classic != null ? 49f + wide : 36f;     // the street
        bool wheels = s.Mall != null && (s.Mall.Storeys == Mall.Rotary || s.Mall.IsForecourt), court = s.Mall?.IsForecourt == true;
        if (wheels) { var w = new Walkways(s, s.Front, s.Back); st = w.ToModel(new Vector3(0, 0, w.LotD * 4f)).X + s.Mall.ReachLow; }
        Flat(-70, -g, -far, far, 0, Mat.Grass); Flat(g, 11 + wide, -far, far, 0, Mat.Grass); Flat(11, st, -far, -34, 0, Mat.Grass); Flat(11, st, 44, far, 0, Mat.Grass);
        bool turned = ModernStation.IsTurned(s, s.Front); if (turned) Flat(g, 230, -far, far, 0, Mat.Grass); else { if (court) Flat(9.4f + wide, st, -34, 44, 0, Mat.Grass); else Flat(9.4f + wide, st, -34, 44, .012f, Mat.Plaza); b.Box(st - .2f, st + .1f, 0, wheels ? .03f : .14f, -far, far, Mat.Concrete, .01f); Flat(st + .1f, st + 9, -far, far, -.10f, Mat.Asphalt); b.Box(st + 9, st + 9.3f, 0, .14f, -far, far, Mat.Concrete, .02f); Flat(st + 9.3f, st + 13, -far, far, .02f, Mat.Plaza); Flat(st + 13, 90, -far, far, 0, Mat.Grass);
        for (float z = -far; z < far; z += 8) Flat(st + 4.45f, st + 4.6f, z, z + 4, -.095f, Mat.WhiteLine); }
        // plaza: planters with trees, benches
        var rnd = new Random(5); if (turned) { var c = s.Dress.Classic; int faces = c.Faces(s.Front); float mid = s.Flank != null ? 0 : ModernStation.GateAt(s), z0 = mid + faces * (c.GateMid - c.LotZ + 4), z1 = z0 + 9 * faces, near = 12 + wide; Flat(near, 230, MathF.Min(z0, z1), MathF.Max(z0, z1), .01f, Mat.Asphalt); for (float x = near; x < 230; x += 8) Flat(x, x + 4, (z0 + z1) / 2 - .07f, (z0 + z1) / 2 + .07f, .015f, Mat.WhiteLine); float back = mid + faces * (c.GateMid - c.Back - 2); Flat(g, near + 2 * c.Half + 6, MathF.Min(z0, back), MathF.Max(z0, back), .012f, Mat.Plaza); }
        if (s.Mall == null && !turned) foreach (float z in new[] { -26f, -14f, 30f, 40f }) { b.Box(25, 29, 0, .48f, z - 2, z + 2, Mat.Concrete, .03f); Flat(25.2f, 28.8f, z - 1.8f, z + 1.8f, .49f, Mat.Grass); Tree(b, P(27, .45f, z), 6.4f + 1.5f * (float)rnd.NextDouble(), rnd); }
        for (int i = 0; i < 15; i++) Tree(b, P(-19 - 9 * (float)rnd.NextDouble(), 0, -100 + i * 14 + 5 * (float)rnd.NextDouble()), 7f + 4 * (float)rnd.NextDouble(), rnd);
        if (!turned) for (int i = 0; i < 12; i++) Tree(b, P(st + 16 + 7 * (float)rnd.NextDouble(), 0, -110 + i * 19 + 5 * (float)rnd.NextDouble()), 7f + 3 * (float)rnd.NextDouble(), rnd);
        b.Level = false; b.X = Matrix4x4.Identity;
        if (Slope != null) for (int i = lawn; i < b.Mesh.V.Count; i++) { var v = b.Mesh.V[i]; v.P.Y += Slope(v.P.Z); b.Mesh.V[i] = v; }
        Train(b, s.Plan.Tracks[0], -52, 5); if (s.Plan.Tracks.Length > 3) Train(b, s.Plan.Tracks[2], -80, 5);
        if (people)
        {
            float x = s.Edge, h = s.PlatformTop; Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell };
            if (!s.Plan.Classic) foreach (var pl in s.Plan.Platforms) for (int i = 0; i < 14; i++) Person(b, P(i % 2 == 0 ? pl.X0 + 1.6f : pl.X1 - 1.6f, h, -60 + 120 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], i % 5 == 0);
            if (s.Plan.Classic) for (int i = 0; i < 26; i++) Person(b, P((i % 2 == 0 ? 1 : -1) * (x + 1.7f + 1.9f * (float)rnd.NextDouble()), h, -44 + 88 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], i % 3 == 0);
            b.Level = s.Elevated; if (!wheels && !turned) for (int i = 0; i < 14; i++) Person(b, P(16 + 17 * (float)rnd.NextDouble(), low, -22 + 56 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], true);
            if (!s.Gate) for (int i = 0; i < 9; i++) Person(b, P(-8 + 16 * (float)rnd.NextDouble(), s.Floor, -5 + 9 * (float)rnd.NextDouble()), (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], true);
        }
        b.X = Matrix4x4.Identity; b.Level = false;
        Wheels(b, s, low);
        // land beyond, not bent
        var f = new MeshBuilder(new Alignment()); f.Quad(P(-3000, low - .6f, -3000), P(3000, low - .6f, -3000), P(3000, low - .6f, 3000), P(-3000, low - .6f, 3000), Vector3.UnitY, Mat.Grass); b.Mesh.V.AddRange(f.Mesh.V); b.Mesh.M.AddRange(f.Mesh.M);
        return b.Mesh;
    }

    /// <summary>What the game adds to the lanes beside the square: asphalt, white lines, and about what a bus and taxis look like.</summary>
    static void Wheels(MeshBuilder all, StationSpec s, float low)
    {
        if (s.Mall != null && (s.Mall.Storeys == Mall.Rotary || s.Mall.IsForecourt)) Wheels(all, new Walkways(s, s.Front, s.Back), s.Mall.Left);
    }

    public static void Wheels(MeshBuilder all, Walkways w, bool left)
    {
        var b = new MeshBuilder(new Alignment());
        foreach (var a in w.Streets) b.Plate(a, .02f, .02f, Mat.Asphalt, Mat.Asphalt);
        if (w.Covers.Count > 0) { foreach (var a in w.Floors) b.Plate(a, .012f, .012f, Mat.Plaza, Mat.Plaza); foreach (var (name, a) in w.Covers) b.Plate(a, .014f, .014f, Mat.Grass, Mat.Grass); Things(b, w); }
        foreach (var (p, q, broken) in w.Lines) { int n = broken ? (int)(Vector3.Distance(p, q) / 2) : 1; for (int i = 0; i < n; i++) { Vector3 c = Vector3.Lerp(p, q, i / (float)n), d = Vector3.Lerp(p, q, (i + (broken ? .5f : 1f)) / n); b.Box(MathF.Min(c.X, d.X), MathF.Max(c.X, d.X), .021f, .03f, c.Z - .07f, c.Z + .07f, Mat.WhiteLine); } }
        int way = left ? -1 : 1; var rnd = new Random(8);
        void Car(Vector3 at, float length, float wide, float high, float glass0, float glass1, Mat paint, bool taxi)
        {
            void Bx(float a, float c, float y0, float y1, float in_, Mat m, float bevel = .05f) => b.Box(MathF.Min(at.X + way * a, at.X + way * c), MathF.Max(at.X + way * a, at.X + way * c), y0, y1, at.Z - wide / 2 + in_, at.Z + wide / 2 - in_, m, bevel);
            float f = 2f, r = f - length;
            if (taxi) { Bx(r, f, .28f, .82f, 0, paint, .14f); Bx(r + 1.0f, f - 1.35f, .82f, 1.40f, .10f, Mat.TrainGlass, .20f); Bx(r + 1.35f, f - 1.75f, 1.38f, 1.44f, .16f, paint, .02f); Bx(r + 2.1f, r + 2.45f, 1.44f, 1.58f, .55f, Mat.LedWarm, .02f); }
            else { Bx(r, f, .32f, high, 0, paint, .12f); Bx(r + .3f, f + .01f, glass0, glass1, -.012f, Mat.TrainGlass, .03f); for (float x = r + 1.6f; x < f - 1; x += 1.5f) Bx(x, x + .08f, glass0, glass1, -.016f, Mat.SteelDark, 0); Bx(f - .02f, f + .03f, 2.55f, 2.85f, .5f, Mat.LedWarm, 0); }
            foreach (float x in new[] { f - (taxi ? .85f : 2.6f), r + (taxi ? .85f : 3.0f) }) foreach (int g in new[] { -1, 1 }) { float rad = taxi ? .33f : .48f; Vector3 c = at + new Vector3(way * x, rad, g * (wide / 2 - .12f)); b.Cylinder(c - new Vector3(0, 0, .13f), c + new Vector3(0, 0, .13f), rad, Mat.Rubber, rad, 20); b.Cylinder(c + new Vector3(0, 0, g * .12f), c + new Vector3(0, 0, g * .14f), rad * .6f, Mat.Stainless, rad * .6f, 16); }
        }
        foreach (var p in w.Buses) Car(p.P, 11.2f, 2.5f, 3.05f, 1.15f, 2.25f, Mat.SteelWhite, false); foreach (var p in w.Taxis) { Car(p.P, 4.6f, 1.76f, 1.5f, 0, 0, Mat.SeatShell, true); Car(p.P - new Vector3(way * 6.0f, 0, 0), 4.6f, 1.76f, 1.5f, 0, 0, Mat.SteelDark, true); }
        Mat[] cl = { Mat.ClothA, Mat.ClothB, Mat.ClothC, Mat.SteelDark, Mat.SeatShell }; var k = w.Kerbs[0]; float x0 = k.Min(v => v.X), x1 = k.Max(v => v.X), z0 = k.Min(v => v.Z), z1 = k.Max(v => v.Z);
        for (int i = 0; i < 26; i++) { var p = new Vector3(x0 + (x1 - x0) * (float)rnd.NextDouble(), Rotary.Kerb, z0 + (z1 - z0) * (float)rnd.NextDouble()); if (Rotary.Inside(k, p, .4f)) Person(b, p, (float)rnd.NextDouble() * 6.28f, cl[rnd.Next(5)], cl[rnd.Next(5)], i % 3 > 0); }
        foreach (Vtx v in b.Mesh.V) all.Mesh.V.Add(new Vtx { P = w.ToModel(v.P), N = w.ToModel(v.N) - w.ToModel(Vector3.Zero), UV = v.UV }); all.Mesh.M.AddRange(b.Mesh.M);
    }

    /// <summary>About what the game's own trees, hedges, lights and seats look like.</summary>
    public static void Things(MeshBuilder b, Walkways w)
    {
        var rnd = new Random(11);
        foreach (var l in w.Strips.Concat(w.CourtWalk.Where(s => s.Name == Walkways.Zebra)))
        {
            Vector3 d = l.D - l.A; float n = d.Length(); d /= n; void Bar(float s, float e, float half, float y0, float y1, Mat m, float bevel = 0) { Vector3 p = l.A + d * s, q = l.A + d * e; b.Beam(P(p.X, (y0 + y1) / 2, p.Z), P(q.X, (y0 + y1) / 2, q.Z), half * 2, y1 - y0, m); }
            if (l.Name == Walkways.Hedge) { Bar(0, n, .35f, 0, .75f, Mat.Leaf); for (float t = .2f; t < n; t += .3f) foreach (int g in new[] { -1, 1 }) b.Sphere(l.A + d * t + P(-d.Z, 0, d.X) * (g * .18f) + P(0, .62f, 0), .24f + .08f * (float)rnd.NextDouble(), Mat.Leaf, 7, 5); }
            else if (l.Name == Walkways.Zebra) for (float t = .1f; t < n - .4f; t += 1f) Bar(t, t + .5f, 1.5f, .021f, .03f, Mat.WhiteLine);
            else if (l.Name == Walkways.EdgeLine) Bar(0, n, .07f, .021f, .03f, Mat.WhiteLine); else for (float t = 0; t < n; t += 1.5f) Bar(t, MathF.Min(n, t + .75f), .07f, .021f, .03f, Mat.WhiteLine);
        }
        Things(b, w.Things);
    }

    /// <summary>What stands in a model of the game's own.</summary>
    public static Mesh Stands(Mesh model)
    {
        var b = new MeshBuilder(new Alignment()); Things(b, model.Things.Select(t => new Walkways.Thing { Name = t.Name, P = t.P, Heading = MathF.Atan2(t.D.X, t.D.Z) })); return b.Mesh;
    }

    static void Things(MeshBuilder b, IEnumerable<Walkways.Thing> things)
    {
        var rnd = new Random(12);
        foreach (var t in things)
        {
            if (t.Name == Walkways.Tree) { Tree(b, t.P, 7.5f + 1.8f * (float)rnd.NextDouble(), rnd); continue; }
            b.X = Matrix4x4.CreateRotationY(t.Heading) * Matrix4x4.CreateTranslation(t.P); Mat metal = Mat.SteelDark;
            switch (t.Name)
            {
                case Walkways.Bush: for (int i = 0; i < 7; i++) b.Sphere(P(.4f * MathF.Cos(i * 2.4f), .45f + .08f * i, .4f * MathF.Sin(i * 2.4f)), .42f, Mat.Leaf, 9, 6); break;
                case Walkways.Bloom: for (int i = 0; i < 7; i++) b.Sphere(P(.4f * MathF.Cos(i * 2.4f), .35f + .07f * i, .4f * MathF.Sin(i * 2.4f)), .38f, Mat.Leaf, 9, 6); for (int i = 0; i < 40; i++) { float a = i * 2.4f, r = .75f * MathF.Sqrt(i / 40f); b.Sphere(P(r * MathF.Cos(a), .95f - .4f * r * r, r * MathF.Sin(a)), .06f, i % 3 == 0 ? Mat.ClothC : Mat.SteelWhite, 5, 4); } break;
                case Walkways.StreetLight: b.Cylinder(P(0, 0, 0), P(0, 7, 0), .09f, metal, .06f); b.Beam(P(0, 6.9f, 0), P(0, 7, 1.9f), .08f, .08f, metal); b.Box(-.14f, .14f, 6.9f, 6.98f, 1.2f, 1.9f, metal); break;
                case Walkways.TwinLight: b.Cylinder(P(0, 0, 0), P(0, 7, 0), .09f, metal, .06f); b.Beam(P(-1.9f, 7, 0), P(1.9f, 7, 0), .08f, .08f, metal); break;
                case Walkways.ParkLight: b.Cylinder(P(0, 0, 0), P(0, 3.1f, 0), .06f, metal, .05f); b.Box(-.25f, .25f, 3.05f, 3.2f, -.12f, .7f, metal, .03f); break;
                case Walkways.Bench: b.Box(-1.05f, 1.05f, .40f, .47f, -.3f, .25f, Mat.Wood); b.Box(-1.05f, 1.05f, .55f, .95f, -.36f, -.30f, Mat.Wood); foreach (float x in new[] { -.8f, .8f }) b.Box(x - .04f, x + .04f, 0, .9f, -.35f, .25f, metal); break;
                case Walkways.Bollard: b.Cylinder(P(0, 0, 0), P(0, .9f, 0), .06f, metal, .06f); break;
                case Walkways.Bin: b.Cylinder(P(0, 0, 0), P(0, .95f, 0), .25f, metal, .27f); break;
                case Walkways.Racks: foreach (float x in new[] { -.5f, 0, .5f }) { b.Tube(new[] { P(x, 0, -.3f), P(x, .48f, -.3f), P(x, .48f, .3f), P(x, 0, .3f) }, .025f, Mat.Stainless); } break;
                case Walkways.BusSign: case Walkways.TaxiSign: b.Box(-.45f, .45f, 0, 1.6f, -.07f, .07f, metal, .02f); foreach (int g in new[] { -1, 1 }) b.SignFace(P(0, 1.25f, g * .075f), P(0, 0, g), .84f, .42f, t.Name == Walkways.BusSign ? new Vector4(1024, 1920, 256, 128) : new Vector4(1280, 1920, 256, 128)); break;
                case Walkways.Fountain: b.Cylinder(P(0, 0, 0), P(0, .55f, 0), 4.65f, Mat.Coping, 4.65f, 48); b.Cylinder(P(0, .5f, 0), P(0, .56f, 0), 4.2f, Mat.SeatShell, 4.2f, 48); for (int i = 0; i < 160; i++) { float a = i * 2.4f, h = (float)rnd.NextDouble(); b.Sphere(P(.9f * (1 - h) * MathF.Cos(a), .6f + 3 * h, .9f * (1 - h) * MathF.Sin(a)), .05f, Mat.ClothC, 5, 3); } break;
            }
            b.X = Matrix4x4.Identity;
        }
    }

    /// <summary>The game's viaduct: 3.5 m beyond the outer rails' middle, with its parapet but, inside the station, without the railing; pillars every 30 m that the hall takes the place of.</summary>
    static void Deck(MeshBuilder b, StationSpec s, float far)
    {
        float[] t = s.Plan.Tracks; float half = s.Length / 2;
        for (int i = 0; i < t.Length; i++)
        {
            float x0 = t[i] - 3.5f, x1 = t[i] + 3.5f; if (i + 1 < t.Length && t[i + 1] - t[i] < 4.5f) x1 = t[++i] + 3.5f;
            b.Extrude(new[] { new Vector2(x0 + 1.5f, -2.5f), new Vector2(x1 - 1.5f, -2.5f), new Vector2(x1 - 1.26f, -1.15f), new Vector2(x1 - 1.14f, -1f), new Vector2(x1 - .99f, -.86f), new Vector2(x1 - .82f, -.74f), new Vector2(x1 - .5f, -.6f), new Vector2(x1, -.31f), new Vector2(x1, .3f), new Vector2(x1 - .3f, .3f), new Vector2(x1 - .4f, -.2f), new Vector2(x0 + .4f, -.2f), new Vector2(x0 + .3f, .3f), new Vector2(x0, .3f), new Vector2(x0, -.31f), new Vector2(x0 + .5f, -.6f), new Vector2(x0 + .82f, -.74f), new Vector2(x0 + .99f, -.86f), new Vector2(x0 + 1.14f, -1f), new Vector2(x0 + 1.26f, -1.15f) }, -far, far, false, Mat.Panel);
            foreach (float x in new[] { x0 + .15f, x1 - .15f }) foreach (int g in new[] { -1, 1 }) for (float z = half; z < far; z += 2) { b.Beam(P(x, .3f, g * z), P(x, 1.16f, g * z), .05f, .05f, Mat.SteelDark); b.Beam(P(x, 1.13f, g * z), P(x, 1.13f, g * (z + 2)), .05f, .05f, Mat.SteelDark); }
            b.Level = true; var ours = ModernStation.Carried(s); for (float z = -far + 5; z < far; z += 30) if (MathF.Abs(z) > 9.6f && !ours.Exists(o => z > o.From && z < o.To) && !(s.Cross?.InLobby(StationShape.ToMap(s.Line, P((x0 + x1) / 2, 0, z)), 1.9f) ?? false) && !(s.Cross?.Around != null && s.Cross.Lower.Raised != null && s.Cross.Kept.Clear && s.Cross.Towards * z > 0f && (s.Cross.BeforeLower(0f, z) || s.Cross.InBase(StationShape.ToMap(s.Line, P((x0 + x1) / 2, 0, z)), 1.2f))) && (Slope == null || s.Floor + Slope(z) < -8f)) { float m = (x0 + x1) / 2, top = s.Line.Rise(z); b.Box(m - 1f, m + 1f, s.Floor - 1, top - 2.4f, z - .8f, z + .8f, Mat.Panel, .1f); } b.Level = false;
            if (Slope != null) for (float z = -far; z < far; z += 4) if (MathF.Abs(z + 2) > 10 && s.Floor + Slope(z) >= -8f) foreach (float x in new[] { x0 + .2f, x1 - .2f }) b.Box(x - .2f, x + .2f, -9f, -.6f, z, z + 4, Mat.Concrete);
        }
    }

    public static void Tree(MeshBuilder b, Vector3 p, float h, Random r)
    {
        b.Cylinder(p, p + P(0, h * .45f, 0), h * .022f, Mat.Bark, h * .014f, 8); float cr = h * .30f; Vector3 c = p + P(0, h * .66f, 0); var blob = new List<(Vector3, float)>();
        for (int i = 0; i < 9; i++) { float a = 6.28f * i / 9 + (float)r.NextDouble(), e = (float)r.NextDouble() - .45f; var o = P(MathF.Cos(a) * cr * .55f, e * cr * 1.2f, MathF.Sin(a) * cr * .55f); blob.Add((c + o, cr * (.45f + .25f * (float)r.NextDouble()))); if (i % 2 == 0) b.Cylinder(p + P(0, h * .40f, 0), c + o, h * .010f, Mat.Bark, h * .004f, 5, false); }
        blob.Add((c + P(0, cr * .7f, 0), cr * .55f)); Vector3 U() { float z = 2 * (float)r.NextDouble() - 1, a = 6.28f * (float)r.NextDouble(), q = MathF.Sqrt(1 - z * z); return P(q * MathF.Cos(a), z, q * MathF.Sin(a)); }
        foreach (var (o, q) in blob) for (int i = 0; i < 420; i++) { var d = U(); var c0 = o + d * q * (.72f + .33f * (float)r.NextDouble()); var n = Vector3.Normalize(d + U() * .9f + P(0, .4f, 0)); var t = Vector3.Normalize(Vector3.Cross(n, U())); var u = Vector3.Cross(n, t); float s = .10f + .09f * (float)r.NextDouble(); b.Quad(c0 - t * s, c0 + u * s * .55f, c0 + t * s, c0 - u * s * .55f, n, Mat.Leaf); }
    }

    public static void Person(MeshBuilder b, Vector3 p, float yaw, Mat top, Mat leg, bool walk)
    {
        b.X = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(p); float k = walk ? .20f : .03f;
        foreach (int g in new[] { -1, 1 }) { b.Cylinder(P(g * .085f, .05f, g * k), P(g * .08f, .86f, 0), .055f, leg, .08f, 9); b.Box(g * .085f - .045f, g * .085f + .045f, 0, .08f, g * k - .08f, g * k + .17f, Mat.Rubber, .02f); b.Cylinder(P(g * .20f, 1.40f, 0), P(g * .25f, 1.12f, -g * k * .3f), .048f, top, .042f, 8); b.Cylinder(P(g * .25f, 1.12f, -g * k * .3f), P(g * .23f, .86f, .06f - g * k * .5f), .040f, top, .03f, 8); b.Sphere(P(g * .23f, .84f, .06f - g * k * .5f), .045f, Mat.Skin, 8, 5); }
        b.Sphere(P(0, 1.16f, 0), 1, top, 14, 10, P(.185f, .34f, .125f)); b.Sphere(P(0, .90f, 0), 1, leg, 12, 8, P(.16f, .13f, .12f)); b.Cylinder(P(0, 1.44f, 0), P(0, 1.55f, 0), .05f, Mat.Skin, .05f, 8); b.Sphere(P(0, 1.64f, .01f), 1, Mat.Skin, 14, 10, P(.085f, .115f, .10f)); b.Sphere(P(0, 1.675f, -.015f), 1, Mat.Rubber, 14, 10, P(.094f, .105f, .105f)); b.X = Matrix4x4.Identity;
    }

    /// <summary>The floor at the doors of the trains, above the track; SILL for another: 0.85 for the game's own passenger cars, 1.04 for its underground.</summary>
    static readonly float Sill = float.Parse(Environment.GetEnvironmentVariable("SILL") ?? "1.13", System.Globalization.CultureInfo.InvariantCulture);

    static void Train(MeshBuilder b, float x, float z0, int cars)
    {
        float low = Sill - 1.13f; Vector2 V(float a, float y) => new(x + a, y + low); const float L = 20f;
        for (int c = 0; c < cars; c++)
        {
            float a = z0 + c * L + .25f, e = z0 + (c + 1) * L - .25f; var body = new List<Vector2> { V(-1.38f, .95f), V(1.38f, .95f), V(1.42f, 1.15f), V(1.38f, 3.3f), V(1.25f, 3.62f), V(.9f, 3.80f), V(0, 3.88f), V(-.9f, 3.80f), V(-1.25f, 3.62f), V(-1.38f, 3.3f), V(-1.42f, 1.15f) }; b.Extrude(body, a, e, false, Mat.TrainBody, true);
            b.Box(x - 1.1f, x + 1.1f, .45f + low, .95f + low, a + 5, e - 5, Mat.TrainDark, .05f); if (c + 1 < cars) b.Box(x - .75f, x + .75f, 1.1f + low, 3.2f + low, e - .02f, e + .52f, Mat.Rubber);
            foreach (float t in new[] { a + 2.8f, e - 2.8f }) { b.Box(x - .95f, x + .95f, .40f, .75f, t - 1.4f, t + 1.4f, Mat.TrainDark, .05f); foreach (float w in new[] { -1.05f, 1.05f }) foreach (int g in new[] { -1, 1 }) b.Cylinder(P(x + g * .52f, .53f, t + w), P(x + g * .62f, .53f, t + w), .43f, Mat.Stainless, -1, 20); }
            foreach (int g in new[] { -1, 1 })
            {
                Vector3 n = P(g, 0, 0); float S(float y) => x + g * (1.42f - .04f * (y - 1.15f) / 2.15f);
                void Band(float y0, float y1, float s0, float s1, float o, Mat m) => b.Quad(P(S(y0) + g * o, y0 + low, s0), P(S(y0) + g * o, y0 + low, s1), P(S(y1) + g * o, y1 + low, s1), P(S(y1) + g * o, y1 + low, s0), n, m);
                Band(1.62f, 1.76f, a, e, .003f, Mat.TrainStripe); Band(3.12f, 3.26f, a, e, .003f, Mat.TrainStripe);
                for (int d = 0; d < 4; d++) { float dc = a + 2.35f + d * 4.93f; Band(1.13f, 3.08f, dc - .68f, dc + .68f, .006f, Mat.Rubber); foreach (int h in new[] { -1, 1 }) { float q = dc + h * .33f; Band(1.15f, 3.06f, q - .315f, q + .315f, .010f, Mat.Stainless); Band(2.0f, 2.92f, q - .22f, q + .22f, .013f, Mat.TrainGlass); } if (d < 3) { Band(1.95f, 2.92f, dc + .98f, dc + 3.95f, .008f, Mat.TrainGlass); Band(1.95f, 2.92f, dc + 2.44f, dc + 2.49f, .011f, Mat.Rubber); } }
            }
            b.Box(x - .85f, x + .85f, 3.82f + low, 4.06f + low, (a + e) / 2 - 1.6f, (a + e) / 2 + 1.6f, Mat.Alu, .06f);
        }
        foreach (var (z, g) in new[] { (z0 + .25f, -1), (z0 + cars * L - .25f, 1) })
        {   // cab front
            float f = z + g * .01f; Vector3 n = P(0, 0, g); void R(float x0, float x1, float y0, float y1, float o, Mat m) => b.Quad(P(x + x0, y0 + low, f + g * o), P(x + x1, y0 + low, f + g * o), P(x + x1, y1 + low, f + g * o), P(x + x0, y1 + low, f + g * o), n, m);
            R(-1.2f, 1.2f, 2.05f, 3.35f, .004f, Mat.TrainGlass); R(-1.36f, 1.36f, 1.2f, 1.9f, .004f, Mat.TrainStripe); foreach (int k in new[] { -1, 1 }) R(k * 1.0f - .14f, k * 1.0f + .14f, 1.45f, 1.65f, .01f, Mat.LedWhite); R(-.55f, .55f, 3.10f, 3.30f, .012f, Mat.LedWarm); b.Box(x - 1.2f, x + 1.2f, .35f, .95f, f - g * .3f, f + g * .12f, Mat.TrainDark, .06f);
        }
    }
}
