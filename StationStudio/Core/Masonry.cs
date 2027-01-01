using System;
using System.Collections.Generic;
using System.Numerics;
using A = StationStudio.ClassicArt;

namespace StationStudio
{
    /// <summary>What a row of columns of a classic station stands on, and what goes on from there. In a record these are letters behind the ground of the row.</summary>
    [Flags]
    public enum Footings : byte
    {
        None = 0,
        /// <summary>"l": only under the platforms; between them something passes, so there is no wall across.</summary>
        Legs = 1,
        /// <summary>"f": up to the next row an arch would hang too low, so iron girders go there.</summary>
        Flat = 2,
        /// <summary>"w": a road is under the platforms; its columns stand where those of the hall over it do (Over.Reach).</summary>
        Wide = 4,
    }

    public sealed partial class StationSpec
    {
        /// <summary>For every row of columns, see Footings; null = nothing special.</summary>
        public Footings[] Footing;
        public Footings FootingOf(int row) => Footing != null && row < Footing.Length ? Footing[row] : Footings.None;

        /// <summary>Heights and footings come in one number each, so that they cannot be mixed up on the way into a station: 2000 more for every step of the footing.</summary>
        public const float FootingStep = 2000f;
        public static float With(float ground, Footings f) => float.IsNaN(ground) ? ground : ground + (int)f * FootingStep;
        public static float Apart(float mixed, out Footings f) { f = Footings.None; if (float.IsNaN(mixed) || !(mixed > FootingStep / 2f)) return mixed; int k = (int)MathF.Round(mixed / FootingStep); if (k > 7) throw new ArgumentException("ground"); f = (Footings)k; return mixed - k * FootingStep; }
    }

    /// <summary>
    /// The viaduct a classic station stands on: piers of stone as wide as the station, with arches that go through from one side to the other, as the railways of
    /// that time had them (a pier is a fifth to an eighth of the distance to the next one). Where a road leaves no room for a pier, riveted girders go across.
    /// The columns the player chooses (Posts) are inside the piers: they are what the game knows of, and nobody sees them.
    /// </summary>
    public static partial class ModernStation
    {
        /// <summary>The highest point of an arch: right under the deck of the game's own viaduct.</summary>
        public const float ArchTop = Viaduct.DeckUnder - 0.12f;
        /// <summary>From the ground to there: with less the sides are closed with a wall.</summary>
        const float LeastVault = 1.9f;
        /// <summary>How much farther out than the platforms the stone is; the pilasters on the piers; the bed a pier stands on.</summary>
        const float StoneOut = 0.15f, Pilaster = 0.36f, BedOut = 0.20f;
        /// <summary>How far the foot of a pier goes beyond the stone on either side of the station.</summary>
        public static float FootOut(Posts kind) => (kind.Round ? PierThick(kind) * 0.45f : Pilaster) + BedOut + 0.03f;

        /// <summary>How thick a pier is along the track.</summary>
        public static float PierThick(Posts kind) { float by = kind.Rows <= 10f ? 1.6f : kind.Rows <= 15f ? 2.1f : 2.6f, size = kind.Size == 0 ? 0.8f : kind.Size == 1 ? 1f : kind.Size == 2 ? 1.25f : 1.5f; return MathF.Max(by * size, 2f * kind.Along + 0.14f); }

        /// <summary>From the left side of the stone to the right one, across the station.</summary>
        public static (float L, float R) StoneSides(Layout plan)
        {
            int last = plan.Tracks.Length - 1, end = plan.Platforms.Length - 1; const float deck = Viaduct.DeckEdge + 0.14f;
            return (plan.LeftSide ? plan.Platforms[0].X0 - StoneOut : plan.Tracks[0] - deck, plan.RightSide ? plan.Platforms[end].X1 + StoneOut : plan.Tracks[last] + deck);
        }

        /// <summary>The middles of the piers, one for every row: as the row, but clear of the hall and not beyond the platforms.</summary>
        public static float[] PierPlaces(StationSpec s, float[] rows = null)
        {
            rows ??= Viaduct.Rows(s); float half = PierThick(s.Dress.Posts ?? StationStudio.Posts.Usual) / 2f, wall = s.Bare || s.Raised ? 0f : Viaduct.End(s.Extra) + 0.07f + half; var r = new float[rows.Length];
            for (int i = 0; i < r.Length; i++) { float z = rows[i]; if (wall > 0f) z = z > 0f ? MathF.Max(z, wall) : MathF.Min(z, -wall); r[i] = Math.Clamp(z, s.Z0 + half + 0.04f, s.Last - half - 0.04f); }
            return r;
        }

        /// <summary>The line of an arch from a to c, over ground so far below the vault: how high it springs over that ground, and the same under the vault; false = no arch fits.</summary>
        public static bool Arched(float a, float c, float clear, out float rise)
        {
            rise = 0f; float half = (c - a) / 2f; if (clear < LeastVault || half < Math.Clamp(clear * 0.2f, 0.8f, 2.1f) /* a slit: closed with a wall */) return false; rise = MathF.Min(half, MathF.Max(clear * 0.55f, clear - 2.2f)); return true;
        }

        /// <summary>How far under the platforms' underside the arch between two piers is at z; where there is a wall instead, down to the ground and farther.</summary>
        public static float VaultHangs(float a, float c, float clear, float z)
        {
            float top = Viaduct.Under - ArchTop; if (!Arched(a, c, clear, out float rise)) return top + clear + 10f; float u = (z - (a + c) / 2f) / ((c - a) / 2f); return MathF.Abs(u) >= 1f ? top + rise : top + rise * (1f - MathF.Sqrt(1f - u * u));
        }

        enum Row { None, Legs, Pier }

        /// <summary>The covered way from the hall to the lower one of two crossing stations goes along under the viaduct: its sides, from where to where, and the height of its roof. Piers have an opening for it.</summary>
        sealed class Gangway
        {
            public readonly float X0, X1, Z0, Z1, Top; readonly StationSpec _s;
            Gangway(StationSpec s, Cross.Way w) { _s = s; X0 = MathF.Min(w.In, w.Out) - 0.10f; X1 = MathF.Max(w.In, w.Out) + 0.10f; float a = w.End * w.Hall, c = MathF.Max(w.End * w.ZIn, w.End * w.ZOut) + 0.6f; Z0 = w.End > 0 ? a : -c; Z1 = w.End > 0 ? c : -a; Top = w.Ceiling + 0.34f; }
            public static Gangway Of(StationSpec s) => s.Cross?.Door is Cross.Way w ? new Gangway(s, w) : null;
            /// <summary>Is it between these two places along the track?</summary>
            public bool At(float a, float c) => a < Z1 && c > Z0;
            /// <summary>Its roof keeps level while the track may rise: how high that is over the track of a place.</summary>
            public float Over(float a, float c) => Top - MathF.Min(_s.Line.Rise(a), _s.Line.Rise(c));
        }

        /// <summary>Everywhere the stone of a classic station stands on the ground, about 2 m apart: across, along, and the height of the ground; null = it has none, but columns like the others.</summary>
        public static List<Vector3> StoneSpots(StationSpec s)
        {
            var r = new List<Vector3>(); float[] rows = Viaduct.Rows(s); if (s.Dress.Classic != null && s.Over != null && s.Guest == null) { bool[] on = TrestleRows(s, rows); for (int i = 0; i < rows.Length; i++) if (on[i]) foreach (float x in StrideX(s, i, 0.5f)) r.Add(P(x, s.Ground[i], rows[i])); return r; }
            if (!HasMasonry(s)) return null; Posts kind = s.Dress.Posts ?? StationStudio.Posts.Usual; float[] at = PierPlaces(s, rows); float half = PierThick(kind) / 2f; var (l, x1) = StoneSides(s.Plan); Row[] what = PierRows(s, rows, at, half, l, x1);
            for (int i = 0; i < rows.Length; i++)
            {
                if (what[i] == Row.Legs) foreach (Layout.Platform p in s.Plan.Platforms) { if (Stands(s, p, rows[i], kind)) r.Add(P(Crossing.ColumnX(p, kind), s.Ground[i], rows[i])); }
                if (what[i] == Row.Pier) for (int k = 0, n = (int)MathF.Ceiling((x1 - l) / 2f); k <= n; k++) foreach (int g in new[] { -1, 1 }) r.Add(P(l + (x1 - l) * k / n, s.Ground[i], at[i] + g * half));
            }
            return r;
        }

        /// <summary>The part of the hall's end wall that a pier is right behind: nobody looks out there.</summary>
        static (float L, float R)? PierBehind(StationSpec s, int end)
        {
            if (!HasMasonry(s) || s.Bare || s.Raised) return null; float[] rows = Viaduct.Rows(s), at = PierPlaces(s, rows); float half = PierThick(s.Dress.Posts ?? StationStudio.Posts.Usual) / 2f; var (l, r) = StoneSides(s.Plan); Row[] what = PierRows(s, rows, at, half, l, r);
            for (int i = 0; i < rows.Length; i++) if (what[i] == Row.Pier && rows[i] * end > 0f && at[i] * end - half < Viaduct.End(s.Extra) + 1.2f) return (l, r); return null;
        }

        /// <summary>Is there a stone viaduct under this part of the station?</summary>
        static bool HasMasonry(StationSpec s) => s.Dress.Classic != null && s.Guest == null && s.Over == null && (s.Elevated && s.Inside || s.Raised) && !(s.Dress.Posts ?? StationStudio.Posts.Usual).None;

        /// <summary>What stands in every row, given what the record and the other station here say.</summary>
        static Row[] PierRows(StationSpec s, float[] rows, float[] at, float half, float l, float r)
        {
            var all = new Row[rows.Length]; if (s.Ground == null) return all; var legs = new List<(float X, float Z, float Foot, float Wide)>(); Posts kind = s.Dress.Posts ?? StationStudio.Posts.Usual; EndDoor door = s.Toward == 0 || s.Bare || s.Raised ? null : new EndDoor(s); Gangway way = Gangway.Of(s);
            for (int i = 0; i < rows.Length; i++)
            {
                float foot = i < s.Ground.Length ? s.Ground[i] - s.Line.Rise(at[i]) : float.NaN; if (float.IsNaN(foot) || Viaduct.Under - foot < 0.3f) continue; int there = 0; foreach (Layout.Platform p in s.Plan.Platforms) if (Stands(s, p, rows[i], kind)) there++;
                if (there == 0) continue; bool whole = there == s.Plan.Platforms.Length && (s.FootingOf(i) & Footings.Legs) == 0 && !(door != null && door.Before(at[i], half)) && (s.Inside || s.Bare || s.Raised || MathF.Abs(rows[i]) > s.Extra + 42f);
                if (way != null && way.At(at[i] - half, at[i] + half) && (way.X0 - l < 0.9f || r - way.X1 < 0.9f || way.Over(at[i] - half, at[i] + half) > ArchTop - 0.9f)) whole = false;      // no room for an opening
                for (float x = l; x <= r + 0.5f && whole; x += 1f) foreach (float z in new[] { at[i] - half, at[i] + half }) whole &= Nobody(s, x, z, 0.4f);
                all[i] = whole ? Row.Pier : Row.Legs;
            }
            return all;
        }

        /// <summary>Does a column of this platform stand in the row? The same as EachPost, for where two stations cross.</summary>
        static bool Stands(StationSpec s, Layout.Platform p, float z, Posts kind)
        {
            float x = Crossing.ColumnX(p, kind); if (s.Cross != null && s.Cross.Carries(x, z, kind.Along + 0.3f) || s.Under != null && s.Under.CarriesLower(z, kind.Along + 0.3f)) return false;
            if (s.Cross != null && (s.Cross.InFar(x, z, s.Cross.Kept.Lobby != null && kind.More > 0f ? 1.3f : 0.5f) || s.Cross.InEnd(x, z, 0.5f))) return false; return !(p.Island && s.Cross?.Middle is Cross.Room room && z > room.Z0 - 0.5f - kind.More && z < room.Z1 + 0.5f + kind.More);
        }

        /// <summary>Nothing of the other one of two crossing stations is there.</summary>
        static bool Nobody(StationSpec s, float x, float z, float more)
        {
            if (s.Cross is Cross c) return !c.OverLower(x, z, 1.6f + more) && !c.InFar(x, z, 1f + more) && !c.InEnd(x, z, 1f + more) && !c.Carries(x, z, more) && !(c.Middle is Cross.Room room && z > room.Z0 - 1f - more && z < room.Z1 + 1f + more);
            return s.Under == null || !s.Under.CarriesLower(z, more);
        }

        /// <summary>The farthest from one support to the next that our own stone and iron reach: with more the game's pillars stay.</summary>
        const float Farthest = 45f;

        /// <summary>
        /// The places along this part of a station, as pairs, where its own stone carries the tracks: the pillars the game has put under them are not needed there, and are hidden.
        /// Empty for all but classic stations, and where the player wants no columns.
        /// </summary>
        public static List<(float From, float To)> Carried(StationSpec s)
        {
            var r = new List<(float From, float To)>(); bool over = s.Dress.Classic != null && s.Over != null && s.Guest == null; if (!over && !HasMasonry(s)) return r; float[] rows = Viaduct.Rows(s); var on = new List<(float A, float C)>(); float start = s.Z0, end = s.Last;
            if (over) { bool[] there = TrestleRows(s, rows); for (int i = 0; i < rows.Length; i++) if (there[i]) on.Add((rows[i], rows[i])); }
            else { float[] at = PierPlaces(s, rows); float half = PierThick(s.Dress.Posts ?? StationStudio.Posts.Usual) / 2f; var (l, x) = StoneSides(s.Plan); Row[] what = PierRows(s, rows, at, half, l, x); for (int i = 0; i < rows.Length; i++) if (what[i] != Row.None) on.Add((at[i], at[i])); }
            if (on.Count == 0) return r; if (!s.Bare && !s.Raised) { float hall = Viaduct.End(s.Extra); on.Add((-hall, hall)); } on.Sort((p, q) => p.A.CompareTo(q.A)); float from = on[0].A - start <= Farthest / 2f ? start : on[0].A, to = on[0].C;
            for (int i = 1; i < on.Count; i++) { if (on[i].A - to > Farthest) { if (to - from > 0.1f) r.Add((from, to)); from = on[i].A; } to = MathF.Max(to, on[i].C); }
            if (end - to <= Farthest / 2f) to = end; if (to - from > 0.1f) r.Add((from, to)); return r;
        }

        /// <summary>What stands on the ground for one row, or for two that are too near to each other for two piers: from A to C along the track.</summary>
        struct Standing { public Row Kind; public float A, C, Foot; public Footings Next; public bool Hall /* the hall is right behind it */; public float Middle => (A + C) / 2f; }

        static void Masonry(MeshBuilder b, StationSpec s)
        {
            Matrix4x4 was = b.X; bool level = b.Level; b.X = Matrix4x4.Identity; b.Level = false; b.UVOrigin = Vector2.Zero; Posts kind = s.Dress.Posts ?? StationStudio.Posts.Usual; float[] rows = Viaduct.Rows(s), at = PierPlaces(s, rows); float half = PierThick(kind) / 2f; var (l, r) = StoneSides(s.Plan);
            Row[] what = PierRows(s, rows, at, half, l, r); var all = new List<Standing>(); bool halls = !s.Bare && !s.Raised;
            for (int i = 0; i < rows.Length; i++)
            {
                bool last = halls && rows[i] < 0f && i + 1 < rows.Length && rows[i + 1] > 0f; if (what[i] == Row.None) { all.Add(new Standing { Hall = last, A = at[i], C = at[i] }); continue; } float foot = s.Ground[i] - s.Line.Rise(at[i]), w = what[i] == Row.Pier ? half : 0f;
                if (what[i] == Row.Pier && all.Count > 0 && all[all.Count - 1] is Standing o && o.Kind == Row.Pier && !o.Hall && at[i] - half - o.C < 0.5f) { o.C = at[i] + half; o.Foot = MathF.Min(o.Foot, foot); o.Next = s.FootingOf(i); o.Hall = last; all[all.Count - 1] = o; continue; }
                all.Add(new Standing { Kind = what[i], A = at[i] - w, C = at[i] + w, Foot = foot, Next = s.FootingOf(i), Hall = last });
            }
            // which spans are arches: from a pier to the next one
            int n = all.Count; var arch = new bool[n]; var clear = new float[n];
            for (int i = 0; i + 1 < n; i++)
            {
                if (all[i].Kind != Row.Pier || all[i + 1].Kind != Row.Pier || all[i].Hall || (all[i].Next & Footings.Flat) != 0) continue; clear[i] = ArchTop - MathF.Max(all[i].Foot, all[i + 1].Foot); bool free = true;
                if (s.Cross != null || s.Under != null) for (float z = all[i].C; z <= all[i + 1].A && free; z += 2f) for (float x = l; x <= r + 1f && free; x += 2f) free = Nobody(s, x, z, 0f);
                arch[i] = free;
            }
            // an arch over the gangway springs from above its roof
            Gangway way = Gangway.Of(s); float Least(int i) => way != null && way.At(all[i].C - 0.1f, all[i + 1].A + 0.1f) ? way.Over(all[i].C, all[i + 1].A) + 0.34f : float.NegativeInfinity;
            for (int i = 0; i + 1 < n; i++) if (arch[i] && ArchTop - Least(i) < 0.35f * (all[i + 1].A - all[i].C) / 2f) arch[i] = false;
            float SpringOf(int i) => Arched(all[i].C, all[i + 1].A, clear[i], out float rise) ? MathF.Max(ArchTop - rise, Least(i)) : float.NaN;
            for (int i = 0; i < n; i++)
            {
                Standing o = all[i]; if (o.Kind == Row.None) continue; if (o.Kind == Row.Legs) { Legs(b, s, kind, o.Middle, o.Foot, half, l, r, way); continue; }
                Pier(b, s, kind, o.Middle, (o.C - o.A) / 2f, o.Foot, l, r, i > 0 && arch[i - 1] ? SpringOf(i - 1) : float.NaN, arch[i] ? SpringOf(i) : float.NaN, way != null && way.At(o.A, o.C) ? way : null); if (arch[i]) Span(b, s, kind, o.C, all[i + 1].A, SpringOf(i), l, r, MathF.Min(o.Foot, all[i + 1].Foot));
            }
            // girders over everything else, from stone to stone; the hall carries what is above it
            float hall = Viaduct.End(s.Extra) + 0.07f, from = s.Z0 + 0.04f;
            for (int i = 0; i < n; i++)
            {
                Standing o = all[i]; if (o.Kind != Row.None) { if (!float.IsNaN(from) && o.A - from > 0.35f) Girders(b, s, from, o.A, l, r); from = arch[i] ? float.NaN : o.C; }
                if (o.Hall) { if (!float.IsNaN(from) && -hall - from > 0.35f) Girders(b, s, from, -hall, l, r); from = hall; }
            }
            if (!float.IsNaN(from) && s.Last - 0.04f - from > 0.35f) Girders(b, s, from, s.Last - 0.04f, l, r);
            b.X = was; b.Level = level; b.UVOrigin = Vector2.Zero;
        }

        /// <summary>Are the platforms there at this end of the stone, and not only a track?</summary>
        static bool Beside(StationSpec s, int side) => side > 0 ? s.Plan.RightSide : s.Plan.LeftSide;
        /// <summary>Up to where the stone goes at a side: to the band along a platform, or beside a track to its deck.</summary>
        static float StoneTop(StationSpec s, int side) => Beside(s, side) ? Viaduct.Under + 0.0005f : -0.16f;

        /// <summary>One pier. spring0, spring1: where an arch begins on either side of it; not a number = there is none, and the pier is seen up to the platforms.</summary>
        static void Pier(MeshBuilder b, StationSpec s, Posts kind, float z, float half, float foot, float l, float r, float spring0, float spring1, Gangway way)
        {
            bool near = b.Lod == 0, far = b.Lod == 2; float down = foot - 1.6f, bed = foot + Math.Clamp((ArchTop - foot) * 0.13f, 0.35f, 1.25f), mark = Shift(z), head = way == null ? 0f : way.Over(z - half, z + half);
            if (way != null)
            {
                // the opening for the gangway
                float a = z - half, c = z + half; foreach (float x in new[] { way.X0, way.X1 })
                {
                    Vector3 to = P(x == way.X0 ? 1f : -1f, 0, 0); float y = far ? bed : bed + 0.10f; b.Quad(P(x, y, a), P(x, y, c), P(x, head, c), P(x, head, a), to, A.Block); if (!far) b.Quad(P(x, down, a - BedOut), P(x, down, c + BedOut), P(x, bed - 0.16f, c + BedOut), P(x, bed - 0.16f, a - BedOut), to, A.Block);      // the course of the bed is between them
                }
                b.Quad(P(way.X0, head, a), P(way.X1, head, a), P(way.X1, head, c), P(way.X0, head, c), -Vector3.UnitY, A.Block);
            }
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? r : l, top = StoneTop(s, g); Aged(b, P(g, 0, 0), bed, top, mark + (g > 0 ? 0.5f : 0f), P(x, down, z - half), P(x, down, z + half), P(x, top, z + half), P(x, top, z - half));
                float spring = g < 0 ? spring0 : spring1, zs = z + g * half, up = float.IsNaN(spring) ? Viaduct.Under : spring; void Face(float x0, float x1, float y0, float y1) => Aged(b, P(0, 0, g), bed, float.IsNaN(spring) ? Viaduct.DeckUnder - 0.42f : spring - 0.30f, mark + (g > 0 ? 0.25f : 0.75f), P(x0, y0, zs), P(x1, y0, zs), P(x1, y1, zs), P(x0, y1, zs));
                if (way == null) Face(l, r, down, up); else { Face(l, way.X0, down, up); Face(way.X1, r, down, up); Face(way.X0, way.X1, head, up); }
                if (float.IsNaN(spring)) { float beside = 0.05f; b.Box(l - 0.05f, r + 0.05f, Viaduct.DeckUnder - 0.42f, Viaduct.DeckUnder - 0.12f, MathF.Min(zs, zs + g * beside), MathF.Max(zs, zs + g * beside), A.Stone); }
            }
            // the bed: a course that stands out all round
            foreach (var (x0, x1) in way == null ? new[] { (l - BedOut, r + BedOut) } : new[] { (l - BedOut, way.X0), (way.X1, r + BedOut) })
            {
                MeshBuilder.Skip open = way == null || far ? MeshBuilder.Skip.None : x1 == way.X0 ? MeshBuilder.Skip.PosX : MeshBuilder.Skip.NegX;      // the wall of the opening is there
                AgedBox(b, x0, x1, down, bed, z - half - BedOut, z + half + BedOut, foot, float.NaN, mark + 0.5f, open); if (!far) b.Box(x0 == l - BedOut ? x0 - 0.03f : x0, x1 == r + BedOut ? x1 + 0.03f : x1, bed - 0.16f, bed + 0.10f, z - half - BedOut - 0.03f, z + half + BedOut + 0.03f, A.Stone, near ? 0.05f : 0f, MeshBuilder.Skip.NegY);
            }
            // on both faces a pilaster up to the cornice, or a round buttress
            float from = bed + 0.09f;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? r : l, top = Beside(s, g) ? s.PlatformTop - 0.27f : -0.16f, w = half * 0.72f, o = x + g * Pilaster; float cap = Beside(s, g) ? Viaduct.Under : top - 0.35f;
                if (kind.Round)
                {
                    float rad = half * 0.9f, rest = (float.IsNaN(spring0) ? float.IsNaN(spring1) ? Viaduct.DeckUnder - 0.6f : spring1 : spring0) + 0.1f; Buttress(b, x, g, z, rad, down, rest, foot, mark); if (!far) Buttress(b, x, g, z, rad + BedOut, down, bed, foot, mark, 0.05f); w = half * 0.6f; from = rest;
                }
                else
                {
                    // the bed goes round its foot
                    float e = o + g * BedOut; MeshBuilder.Skip back = g > 0 ? MeshBuilder.Skip.NegX : MeshBuilder.Skip.PosX; AgedBox(b, MathF.Min(x, e), MathF.Max(x, e), down, bed + 0.01f, z - w - BedOut, z + w + BedOut, foot, float.NaN, mark + 0.25f, back);
                    if (!far) b.Box(MathF.Min(x, e + g * 0.03f), MathF.Max(x, e + g * 0.03f), bed - 0.15f, bed + 0.11f, z - w - BedOut - 0.03f, z + w + BedOut + 0.03f, A.Stone, near ? 0.05f : 0f, MeshBuilder.Skip.NegY | back); from = bed + 0.10f;
                }
                MeshBuilder.Skip wall = g > 0 ? MeshBuilder.Skip.NegX : MeshBuilder.Skip.PosX; float split = far ? top : MathF.Min(top, cap - 0.08f); AgedBox(b, MathF.Min(x - g * 0.02f, o), MathF.Max(x - g * 0.02f, o), from, split, z - w, z + w, kind.Round ? float.NaN : bed, far ? top : cap - 0.34f, mark + (g > 0 ? 0.25f : 0f), wall, top - split < 0.01f); if (top - split > 0.01f) AgedBox(b, MathF.Min(x - g * 0.02f, o), MathF.Max(x - g * 0.02f, o), split, top, z - w, z + w, float.NaN, top, mark + (g > 0 ? 0.5f : 0.75f), wall); from = bed + 0.09f; if (far) continue;
                foreach (var (y0, y1, e) in new[] { (cap - 0.34f, cap - 0.10f, 0.07f), (cap - 0.10f, cap + 0.06f, 0.13f) }) b.Box(MathF.Min(x - g * 0.02f, o + g * e), MathF.Max(x - g * 0.02f, o + g * e), y0, y1, z - w - e, z + w + e, A.Stone, near ? 0.02f : 0f, g > 0 ? MeshBuilder.Skip.NegX : MeshBuilder.Skip.PosX);
                b.Box(MathF.Min(x - g * 0.02f, o + g * 0.10f), MathF.Max(x - g * 0.02f, o + g * 0.10f), top - 0.05f, Beside(s, g) ? s.PlatformTop + 0.075f : top + 0.10f, z - w - 0.10f, z + w + 0.10f, A.Stone, near ? 0.03f : 0f, MeshBuilder.Skip.NegY);
            }
            if (far) return;
            // where the arches rest
            foreach (int g in new[] { -1, 1 }) { float spring = g < 0 ? spring0 : spring1; if (float.IsNaN(spring)) continue; float zs = z + g * half; b.Box(l - 0.09f, r + 0.09f, spring - 0.30f, spring, MathF.Min(zs - g * 0.12f, zs + g * 0.10f), MathF.Max(zs - g * 0.12f, zs + g * 0.10f), A.Stone, near ? 0.03f : 0f); }
        }

        /// <summary>Half a round tower before a pier, with a low cap like a cone.</summary>
        static void Buttress(MeshBuilder b, float x, int g, float z, float rad, float y0, float y1, float foot, float mark, float slope = 0.55f)
        {
            int n = b.Lod == 0 ? 14 : b.Lod == 1 ? 8 : 4; Vector3 At(int i, float y, float by) { float t = MathF.PI * i / n; return P(x + g * by * MathF.Sin(t), y, z + by * MathF.Cos(t)); } Vector3 N(int i) { float t = MathF.PI * i / n; return P(g * MathF.Sin(t), 0f, MathF.Cos(t)); } float cap = rad * slope;
            for (int i = 0; i < n; i++)
            {
                Edge3 E(int j, float y) => new Edge3(At(j, y, rad), N(j), z + rad * MathF.PI * j / n); Aged(b, foot, slope < 0.1f ? float.NaN : y1, mark, 1f, 0f, E(i, y0), E(i + 1, y0), E(i + 1, y1), E(i, y1)); Vector3 up = Vector3.Normalize(N(i) * slope + Vector3.UnitY), up1 = Vector3.Normalize(N(i + 1) * slope + Vector3.UnitY);
                float q = rad + 0.07f; b.Quad(At(i, y1 - 0.02f, q), At(i + 1, y1 - 0.02f, q), At(i + 1, y1 + 0.16f, q), At(i, y1 + 0.16f, q), N(i), N(i + 1), N(i + 1), N(i), A.Stone); b.Quad(At(i, y1 + 0.16f, q), At(i + 1, y1 + 0.16f, q), P(x, y1 + 0.16f + cap, z), P(x, y1 + 0.16f + cap, z), up, up1, up1, up, A.Stone);
                if (b.Lod == 0) b.Quad(At(i, y1 - 0.02f, rad - 0.01f), At(i + 1, y1 - 0.02f, rad - 0.01f), At(i + 1, y1 - 0.02f, q), At(i, y1 - 0.02f, q), -Vector3.UnitY, A.Stone);      // from below
            }
        }

        /// <summary>One arch through the whole viaduct, from a to c, with the walls over it on both sides.</summary>
        static void Span(MeshBuilder b, StationSpec s, Posts kind, float a, float c, float spring, float l, float r, float low)
        {
            bool near = b.Lod == 0, far = b.Lod == 2; float mid = (a + c) / 2f, half = (c - a) / 2f;
            if (float.IsNaN(spring))
            {
                // the ground is right under it: a wall on both sides
                foreach (int g in new[] { -1, 1 }) { float x = g > 0 ? r : l; Aged(b, P(g, 0, 0), low + 0.45f, StoneTop(s, g), Shift(mid, g), P(x, low - 1.6f, a), P(x, low - 1.6f, c), P(x, StoneTop(s, g), c), P(x, StoneTop(s, g), a)); if (!far) b.Box(MathF.Min(x, x + g * 0.12f), MathF.Max(x, x + g * 0.12f), low - 1.6f, low + 0.45f, a, c, A.Stone, 0f, g > 0 ? MeshBuilder.Skip.NegX : MeshBuilder.Skip.PosX); }
                return;
            }
            float rise = ArchTop - spring, ring = Math.Clamp(half * 0.115f, 0.42f, 0.95f); int n = near ? 24 : far ? 6 : 12; var line = new Vector2[n + 1]; var up = new Vector2[n + 1];      // z and height; which way is out of the ring there
            for (int i = 0; i <= n; i++) { float t = MathF.PI * i / n, u = -MathF.Cos(t), w = MathF.Sin(t); line[i] = new Vector2(mid + half * u, spring + rise * w); up[i] = Vector2.Normalize(new Vector2(u / half, w / rise)); }
            Vector3 At(float x, Vector2 p) => P(x, p.Y, p.X); Vector3 In(Vector2 v) => P(0f, -v.Y, -v.X);
            for (int i = 0; i < n; i++) b.Quad(At(l, line[i]), At(r, line[i]), At(r, line[i + 1]), At(l, line[i + 1]), In(up[i]), In(up[i]), In(up[i + 1]), In(up[i + 1]), A.Block);
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? r : l, top = StoneTop(s, g); Vector3 to = P(g, 0, 0);
                for (int i = 0; i < n; i++) Aged(b, to, float.NaN, top, Shift(mid, g), At(x, line[i]), At(x, line[i + 1]), P(x, top, line[i + 1].X), P(x, top, line[i].X)); if (far) continue;
                // the stones of the ring, every second one a little farther out
                float Out(int i) => near ? i % 2 == 0 ? 0.10f : 0.07f : 0.08f;
                Vector2 Edge(int i, float by) { Vector2 q = line[i] + up[i] * by; q.X = Math.Clamp(q.X, a, c); return q; }
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = line[i], q = line[i + 1], pp = Edge(i, ring), qq = Edge(i + 1, ring); float o = x + g * Out(i); b.Quad(At(o, p), At(o, q), At(o, qq), At(o, pp), to, A.Stone);
                    Vector3 e = P(0f, up[i].Y, up[i].X), f = P(0f, up[i + 1].Y, up[i + 1].X); b.Quad(At(x, pp), At(o, pp), At(o, qq), At(x, qq), e, e, f, f, A.Stone); b.Quad(At(x, p), At(o, p), At(o, q), At(x, q), In(up[i]), In(up[i]), In(up[i + 1]), In(up[i + 1]), A.Stone);
                    if (near) foreach (int j in new[] { i, i + 1 }) { Vector2 m = Edge(j, ring); Vector2 side = Vector2.Normalize(j == i ? p - q : q - p); b.Quad(At(x + g * 0.05f, line[j]), At(o, line[j]), At(o, m), At(x + g * 0.05f, m), P(0f, side.Y, side.X), A.Stone); }
                }
                // the one in the middle
                float w0 = ring * 0.34f, w1 = ring * 0.46f, k0 = ArchTop - 0.07f, k1 = ArchTop + ring + 0.14f, f0 = x + g * 0.02f, f1 = x + g * 0.19f; Vector3 K(float d, float y, float z) => P(d, y, mid + z);
                b.Quad(K(f1, k0, -w0), K(f1, k0, w0), K(f1, k1, w1), K(f1, k1, -w1), to, A.Stone); b.Quad(K(f0, k0, -w0), K(f1, k0, -w0), K(f1, k0, w0), K(f0, k0, w0), -Vector3.UnitY, A.Stone); b.Quad(K(f0, k1, -w1), K(f1, k1, -w1), K(f1, k1, w1), K(f0, k1, w1), Vector3.UnitY, A.Stone);
                foreach (int j in new[] { -1, 1 }) b.Quad(K(f0, k0, j * w0), K(f1, k0, j * w0), K(f1, k1, j * w1), K(f0, k1, j * w1), P(0, 0, j), A.Stone);
            }
        }

        /// <summary>Only under the platforms: a pier of its own for every column, and a girder across where there is room for that.</summary>
        static void Legs(MeshBuilder b, StationSpec s, Posts kind, float z, float foot, float half, float l, float r, Gangway way)
        {
            bool near = b.Lod == 0, far = b.Lod == 2; float along = MathF.Max(kind.Along + 0.10f, half * 0.62f), y = Viaduct.DeckUnder - 0.02f, beam = y - 0.85f; bool across = foot < -8.4f && MathF.Max(-l, r) < 60f; z = Math.Clamp(z, s.Z0 + along + 0.05f, s.Last - along - 0.05f);
            if (!s.Bare && !s.Raised) { float wall = Viaduct.End(s.Extra) + 0.07f + along; z = z > 0f ? MathF.Max(z, wall) : MathF.Min(z, -wall); }
            if (way != null && way.At(z - 0.4f, z + 0.4f) && way.Over(z - 0.4f, z + 0.4f) > beam - 0.05f) across = false;      // the girder would come through the gangway's roof
            foreach (Layout.Platform p in s.Plan.Platforms)
            {
                if (!Stands(s, p, z, kind)) continue; float x, wide; if (p.Island) { x = p.Middle; wide = kind.Island + 0.10f; } else { bool right = p.Left >= 0; float edge = right ? r : l; wide = MathF.Max(kind.Side + 0.16f, 0.55f); x = edge + (right ? 1f : -1f) * (Pilaster - wide); }
                float top = p.Island && across ? beam - (far ? -0.01f : 0.10f) /* the capital is between them */ : Viaduct.Under - 0.03f; float bed = foot + 0.55f; AgedBox(b, x - wide, x + wide, foot - 1.6f, top, z - along, z + along, bed, (across ? beam : Viaduct.DeckUnder) - 0.42f, Shift(z, (int)MathF.Round(x))); b.Box(x - wide - 0.14f, x + wide + 0.14f, foot - 1.6f, bed, z - along - 0.14f, z + along + 0.14f, A.Stone, near ? 0.04f : 0f, MeshBuilder.Skip.NegY); if (far) continue;
                float cap = across ? beam : Viaduct.DeckUnder; foreach (var (y0, y1, e) in new[] { (cap - 0.42f, cap - 0.20f, 0.07f), (cap - 0.20f, cap + 0.01f, 0.15f) }) b.Box(x - wide - e, x + wide + e, y0, y1, z - along - e, z + along + e, A.Stone, near ? 0.02f : 0f);
                if (p.Island && !across && top > cap) b.Box(x - wide - 0.02f, x + wide + 0.02f, top - 0.5f, top, z - along - 0.02f, z + along + 0.02f, A.Stone);
            }
            if (across) Riveted(b, true, l + 0.1f, r - 0.1f, beam, y, z, 0.26f);
        }

        /// <summary>A girder of riveted iron: a web between two flanges, with ribs. across: along x at z "at", else along z at x "at".</summary>
        static void Riveted(MeshBuilder b, bool across, float a, float c, float y0, float y1, float at, float wide)
        {
            bool near = b.Lod == 0, far = b.Lod == 2; void Box(float p, float q, float lo, float hi, float w0, float w1, float bevel = 0f, MeshBuilder.Skip skip = MeshBuilder.Skip.None) { if (across) b.Box(p, q, lo, hi, at + w0, at + w1, A.Steel, bevel, skip); else b.Box(at + w0, at + w1, lo, hi, p, q, A.Steel, bevel, skip); }
            if (far) { Box(a, c, y0, y1, -wide * 0.6f, wide * 0.6f); return; } const float flange = 0.07f; foreach (float y in new[] { y0, y1 - flange }) Box(a, c, y, y + flange, -wide, wide, 0f, y == y0 ? MeshBuilder.Skip.NegY : MeshBuilder.Skip.None); Vector3 F(float p, float y, float w) => across ? P(p, y, at + w) : P(at + w, y, p); Rusty(b, F(a, y0, -wide), F(c, y0, -wide), F(c, y0, wide), F(a, y0, wide), -Vector3.UnitY, a);
            int n = Math.Max(1, (int)MathF.Round((c - a) / 1.5f)); for (int i = 0; i < n; i++) foreach (int g in new[] { -1, 1 }) { float p = a + (c - a) * i / n, q = a + (c - a) * (i + 1) / n, w = g * 0.05f; Rusty(b, F(p, y0 + flange, w), F(q, y0 + flange, w), F(q, y1 - flange, w), F(p, y1 - flange, w), across ? P(0, 0, g) : P(g, 0, 0), p + g * 31f + at); } for (int i = 0; i <= n; i++) { float p = Math.Clamp(a + (c - a) * i / n, a + 0.03f, c - 0.03f); Box(p - 0.03f, p + 0.03f, y0 + flange, y1 - flange, -wide * 0.86f, wide * 0.86f, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY); } if (!near) return;
            // rows of rivets along the flanges
            var k = new ClassicKit(b, b.X); foreach (int g in new[] { -1, 1 })
            {
                float w = at + g * 0.054f, edge = at + g * (wide + 0.004f); Vector3 N = across ? P(0, 0, g) : P(g, 0, 0); void Row(float y, float high, float off) { Vector3 V(float p, float h) => across ? P(p, h, off) : P(off, h, p); k.Strip(V(a, y), V(c, y), V(c, y + high), V(a, y + high), N, A.Plate, a); }
                if (y1 - y0 > 0.9f) foreach (float y in new[] { y0 + flange, y1 - flange - 0.25f }) Row(y, 0.25f, w); else Row(y0 + flange, y1 - y0 - 2f * flange, w); Row(y0 + 0.002f, flange - 0.004f, edge);
            }
            b.UVOrigin = Vector2.Zero;
        }

        /// <summary>Iron from one pier to another, where no stone can stand below: a girder along each side, and beams under the platforms.</summary>
        static void Girders(MeshBuilder b, StationSpec s, float a, float c, float l, float r)
        {
            foreach (int g in new[] { -1, 1 })
            {
                float x = (g > 0 ? r : l) - g * 0.22f, top = Beside(s, g) ? Viaduct.Under + 0.002f : -0.30f; Riveted(b, false, a, c, Viaduct.DeckUnder - 0.10f, top, x, 0.24f); if (b.Lod == 2 || !Beside(s, g)) continue;
                Layout p = s.Plan; float inner = g > 0 ? p.Tracks[p.Tracks.Length - 1] + Viaduct.DeckEdge : p.Tracks[0] - Viaduct.DeckEdge; if (MathF.Abs(x - inner) < 0.6f) continue; int n = Math.Max(1, (int)MathF.Round((c - a) / 2.6f));
                for (int i = 0; i < n; i++) { float z = a + (c - a) * (i + 0.5f) / n; b.Box(MathF.Min(x, inner), MathF.Max(x, inner), Viaduct.Under - 0.46f, Viaduct.Under + 0.01f, z - 0.09f, z + 0.09f, A.Steel, 0f, MeshBuilder.Skip.PosY); }
            }
        }
    }
}
