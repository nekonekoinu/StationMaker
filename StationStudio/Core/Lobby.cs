using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// One building round two crossing tracks with shops under the viaduct: beyond the lower tracks it goes on up to the first of these, in all of its storeys, so that no gap is
    /// left between them. On the ground there is a room with the gates of the lower platforms in it and doors to both sides, in place of the small far hall (ModernStation.FarHall).
    /// Heights of the ground are from the lower track at the middle of the gates, as those of the far hall (Entry); all else is in the frame of the upper station.
    /// </summary>
    public sealed partial class Cross
    {
        public readonly struct Lobby
        {
            /// <summary>Its end along the upper track.</summary>
            public readonly float To;
            readonly float _street0, _street1, _reach0, _reach1;
            /// <summary>Reach: from the foot of the steps to the end of the path; 0 = no door on that side.</summary>
            public Lobby(float to, float street0, float reach0, float street1, float reach1) { float R(float v) => MathF.Round(v, 2); To = R(to); _street0 = R(street0); _reach0 = R(reach0); _street1 = R(street1); _reach1 = R(reach1); }
            /// <summary>g: -1 = the wall at the lower x, 1 = the other one.</summary>
            public float Street(int g) => g > 0 ? _street1 : _street0;
            public float Reach(int g) => g > 0 ? _reach1 : _reach0;
            public bool Opens(int g) => Reach(g) > 0f;
        }

        /// <summary>Its walls beside the upper track: those of the storeys over the hall.</summary>
        public float Left0 => Middle?.X0 ?? -ModernStation.UpperWall(_upper.Plan, -1); public float Right1 => Middle?.X1 ?? ModernStation.UpperWall(_upper.Plan, 1);
        /// <summary>Both tracks are elevated. Then there may be no door where there is no room for one.</summary>
        internal bool Aloft => Lower.Raised != null;
        /// <summary>As version 0.92.0 made it then: without gates and doors, it only fills the gap.</summary>
        internal bool Sealed => Aloft && !Kept.Clear;
        /// <summary>From its floor down to where the heights of the ground are counted from: the lower track, or as much under the floor.</summary>
        float Under => Sealed ? 0f : Lower.Spec.PlatformTop;

        /// <summary>From the gates to its end wall at least, and from the storey over the lower tracks at most.</summary>
        public const float LobbyRoom = 5.4f, LobbyLongest = 30f; const float LobbyGates = 3.4f;

        /// <summary>Where a line x of the upper station is so far beyond the outer wall on the other side of the lower tracks.</summary>
        public float Beyond(float x, float off)
        {
            int e = Towards, side = -Around.Near; float wall = side > 0 ? Around.X1 : Around.X0; float Past(float z) { _under.Locate(Up(x, 0f, z), out float across, out _, out float at, 500f); return side * (across - Lower.Plan.At(wall, Math.Clamp(at, _low.Z0, _low.Z1))) - off; }
            float a = Viaduct.End(_upper.Extra) - 5f, c = Middle != null ? e * Middle.Last + LobbyLongest + 10f : e > 0 ? _up.Z1 : -_up.Z0; if (Past(e * a) > 0f || Past(e * c) < 0f) return float.NaN; for (int i = 0; i < 22; i++) { float m = (a + c) / 2f; if (Past(e * m) < 0f) a = m; else c = m; } return e * c;
        }
        float Outmost(float off) { int e = Towards; float r = float.MinValue; for (int i = 0; i <= 4; i++) { float z = Beyond(Left0 + (Right1 - Left0) * i / 4f, off); if (float.IsNaN(z)) return z; r = MathF.Max(r, e * z); } return e * r; }
        /// <summary>From here on it goes from wall to wall.</summary>
        public float LobbyStart => float.IsNaN(_start) ? _start = Outmost(0.35f) : _start; float _start = float.NaN, _door = float.NaN;
        /// <summary>The nearest place for its end.</summary>
        public float LobbyLeast => Sealed ? LobbyStart + Towards * 2.8f : Outmost(LobbyGates) + Towards * LobbyRoom;
        /// <summary>The middle of its doors.</summary>
        public float LobbyDoor => float.IsNaN(_door) ? _door = (Outmost(LobbyGates) + Kept.Lobby.Value.To) / 2f : _door;
        /// <summary>Half of the opening between the lower platform and that hall, along the platform.</summary>
        public float FarHalf { 
            get
            {
                if (Kept.Lobby == null) return ModernStation.FarHalf; if (!float.IsNaN(_half)) return _half; float x = Around.Near > 0 ? Around.X0 : Around.X1, at = GateAt, h = MathF.Min(ModernStation.FarHalf, MathF.Min(Around.Wings[1].Edge(x) - at, at - Around.Wings[0].Edge(x)) - 0.35f);
                // the gates stand farther in, where its walls may be somewhere else along the platform
                bool In(float half) { foreach (int g in new[] { -1, 1 }) { _above.Locate(Low(x - Around.Near * 2f, 0f, at + g * half), out float u, out _, out float v, 500f); u = InPlan(_upper.Plan, u, v); if (u < Left0 + 0.25f || u > Right1 - 0.25f) return false; } return true; }
                while (h > 1f && !In(h)) h -= 0.1f; return _half = h;
            }
        }
        float _half = float.NaN;
        /// <summary>Half of the square before a door: not as far as the shops.</summary>
        public float LobbySide => MathF.Min(3.7f, MathF.Abs(Kept.Lobby.Value.To - LobbyDoor));
        /// <summary>From its wall to the foot of the steps before a door.</summary>
        public float LobbyFoot(int g) => ModernStation.FarSteps(Lower.Spec, Kept.Lobby.Value.Street(g)) - ModernStation.FarDeepness;
        public float LobbyWall(int g) => g > 0 ? Right1 : -Left0;
        /// <summary>The height of its floor from the lower track in its middle: that of the platform before the gates.</summary>
        internal float LobbyFloor => Aloft ? Around.Ground : Lower.Spec.PlatformTop + _low.Rise(Kept.Far.Value.Z);

        /// <summary>Stricter than what is asked of a record, as WrapRefused.</summary>
        public bool LobbyFits() { Cover o = WrapOf(out _, 0f); if (o == null || !Aloft && float.IsNaN(o.Eaves)) return false; try { CheckLobby(0f); return true; } catch (ArgumentException) { return false; } }

        void CheckLobby(float give)
        {
            if (!(Kept.Lobby is Lobby l)) return; ArgumentException No(string why) => new ArgumentException("cross: the building does not reach the shops, " + why);
            if (Around == null || (Aloft ? Kept.Far != null || Sealed && (l.Opens(-1) || l.Opens(1)) : Middle == null || float.IsNaN(Around.Eaves) || Kept.Far == null)) throw No("no storey between"); int e = Towards; float least = LobbyLeast, h = Lower.Spec.PlatformTop;
            if (float.IsNaN(least) || float.IsNaN(LobbyStart) || float.IsNaN(Outmost(0.6f)) || float.IsNaN(Outmost(-0.05f)) || !(e * l.To > e * least - give) || !(e * l.To < e * (Middle?.Last ?? LobbyStart) + LobbyLongest + give) || e * l.To > (e > 0 ? _upper.Spec.PlatformEnd : -_up.Z0) - 0.75f + give) throw No("its length");
            if (!Sealed && Middle != null && ModernStation.LowestDeck(_up, Middle.Z0, Middle.Z1) - Middle.Level < RoomHigh - give) throw No("too low"); if (Sealed || Aloft && !l.Opens(-1) && !l.Opens(1)) return; if (!(FarHalf > 3.6f - give)) throw No("too narrow"); if (give == 0f && !Aloft && MathF.Abs(ModernStation.FarCeiling(Lower.Spec, Around, Kept.Far.Value.Z) - Around.Eaves) > 0.01f) throw No("the heights");
            if (!l.Opens(-1) && !l.Opens(1)) throw No("no door"); foreach (int g in new[] { -1, 1 }) if (l.Opens(g) && !(l.Reach(g) >= Entry.Least && l.Reach(g) <= Entry.Usual && l.Street(g) > -ModernStation.GateLow(h) - 0.02f && l.Street(g) < h + 0.17f)) throw No("the ground before it");
            // askew the lower platforms or the walls beside them may come to the steps before a door
            float wall = Around.Near > 0 ? Around.X0 : Around.X1; foreach (int g in new[] { -1, 1 }) if (l.Opens(g)) foreach (Vector3 p in LobbyBefore(g, l.Reach(g))) { _under.Locate(p, out float across, out _, out float along, 500f); if (along > _low.Z0 - 1f && along < _low.Z1 + 1f && -Around.Near * (across - Lower.Plan.At(wall, Math.Clamp(along, _low.Z0, _low.Z1))) < 0.6f - give) throw No("the platforms before a door"); }
        }

        /// <summary>Is a place of the upper station in it, or before its doors?</summary>
        bool InLobby(float x, float z, float more)
        {
            Lobby l = Kept.Lobby.Value; int e = Towards; bool ends = e * z >= e * l.To + more - 1.3f; if (ends && !Kept.Clear) return false; /* as before */ if (!ends && x > Left0 - more && x < Right1 + more && (e * z > e * LobbyStart || e * z > e * Beyond(Math.Clamp(x, Left0, Right1), 0f) - more)) return true;
            int g = x > 0f ? 1 : -1; return l.Opens(g) && MathF.Abs(z - LobbyDoor) < LobbySide + more && g * x > 0f && g * x < LobbyWall(g) + LobbyFoot(g) + l.Reach(g) + more;
        }

        /// <summary>From where a place really is to where it is in the plan, before the tracks spread there: the other way round than Layout.At.</summary>
        float InPlan(Layout plan, float x, float z) { if (!Kept.Clear) { /* as in version 0.92.0 */ float r = x; for (int i = 0; i < 6; i++) r = x - plan.Stray(r, z); return r; } if (plan.Spread == null) return x; float a = x - 12f, c = x + 12f; for (int i = 0; i < 24; i++) { float m = (a + c) / 2f; if (plan.At(m, z) < x) a = m; else c = m; } return (a + c) / 2f; }

        /// <summary>The same for a place in the map.</summary>
        public bool InLobby(Vector3 map, float more) { if (Kept.Lobby == null) return false; _above.Locate(map, out float x, out _, out float z, 500f); return InLobby(InPlan(_upper.Plan, x, z), z, more); }

        /// <summary>Two elevated tracks: does the building stand under the upper viaduct here, from the hall to the far side of the lower one or to the shops? No shop there.</summary>
        public bool Fills(float z0, float z1)
        {
            if (Around == null || !Aloft) return false; int e = Towards; float from = Viaduct.End(_upper.Extra) - 1f, far = LobbyStart, to = float.IsNaN(far) ? float.MaxValue : e * far + 1f; if (Kept.Lobby is Lobby l) to = MathF.Max(to - 1f, e * l.To + 0.37f); return MathF.Max(e * z0, e * z1) > from && MathF.Min(e * z0, e * z1) < to;
        }

        /// <summary>Is a column of the upper station here, x in the plan, in the building between the hall and the other side of the lower tracks? That carries the viaduct itself. "more": half of the column.</summary>
        internal bool Carries(float x, float z, float more)
        {
            if (!Kept.Clear || Around == null || !Around.Joined) return false; int e = Towards; if (e * z <= 0f) return false; if (e * z < e * Reaches(x, 0f) + more) return true;
            if (Kept.Lobby is Lobby l && e * z < e * l.To + more) return true; if (!Aloft) return false; float far = Beyond(Math.Clamp(x, Left0, Right1), 0f); return !float.IsNaN(far) && e * z < e * far + more;
        }

        /// <summary>The same for a place along the lower station when it is elevated, too: over the room on the ground.</summary>
        internal bool CarriesLower(float z, float more) => Kept.Clear && Around != null && Aloft && z > Around.Base0 - more && z < Around.Base1 + more;

        /// <summary>For a pillar of the game: in that room or in its walls, seen from the lower station?</summary>
        public bool InBase(float x, float z, float more) => Around != null && !float.IsNaN(Around.Ground) && z > Around.Base0 - more && z < Around.Base1 + more && x > Lower.Plan.At(Around.X0, z) - more && x < Lower.Plan.At(Around.X1, z) + more;

        /// <summary>The same for a place in the map.</summary>
        public bool InBase(Vector3 map, float more) { if (Around == null || float.IsNaN(Around.Ground) || !_under.Locate(map, out float x, out _, out float z, 500f)) return false; return InBase(x, z, more); }

        /// <summary>From the floor on the ground up to the underside of the viaduct over it: the upper one, or the lower one when both are elevated.</summary>
        public float HighOver(bool under) => under ? Around.Base - Around.Ground : Aloft ? Viaduct.DeckUnder - _upper.Floor + Under : _up.Origin.Y - _low.Origin.Y + Viaduct.DeckUnder;

        /// <summary>Places in the map under its floor, at the height of the lower track at the gates.</summary>
        public List<Vector3> LobbyGround()
        {
            var r = new List<Vector3>(); int e = Towards; int n = (int)MathF.Ceiling((Right1 - Left0) / 1.4f); for (int i = 0; i <= n; i++) { float x = Left0 + (Right1 - Left0) * i / n, a = e * Beyond(x, 0.2f), c = e * Kept.Lobby.Value.To - 0.2f; int k = Math.Max(1, (int)MathF.Ceiling((c - a) / 1.4f)); for (int j = 0; j <= k; j++) r.Add(LobbyAt(x, e * (a + (c - a) * j / k))); } return r;
        }

        /// <summary>Two elevated tracks: places in the map all over the room under the lower platforms and a little outside of it, at the height of its floor.</summary>
        public List<Vector3> BaseGround(float off)
        {
            var r = new List<Vector3>(); if (Around == null || float.IsNaN(Around.Ground)) return r; Cover o = Around; float x0 = o.X0 - off, x1 = o.X1 + off, z0 = o.Base0 - off, z1 = o.Base1 + off; int n = (int)MathF.Ceiling((x1 - x0) / 1.5f), k = (int)MathF.Ceiling((z1 - z0) / 1.5f);
            for (int i = 0; i <= n; i++) for (int j = 0; j <= k; j++) { Vector3 p = Low(x0 + (x1 - x0) * i / n, 0f, z0 + (z1 - z0) * j / k); p.Y = _up.Origin.Y + _upper.Floor; r.Add(p); } return r;
        }

        /// <summary>The same before its door on that side, so far beyond the foot of the steps.</summary>
        public List<Vector3> LobbyBefore(int g, float beyond)
        {
            var r = new List<Vector3>(); float wall = LobbyWall(g), deep = LobbyFoot(g) + beyond, z = LobbyDoor, side = LobbySide / 3f; for (float x = 0.4f; x < deep + 1f; x += 1f) for (int i = -3; i <= 3; i++) r.Add(LobbyAt(g * (wall + MathF.Min(x, deep)), z + i * side)); return r;
        }
        Vector3 LobbyAt(float x, float z) { Vector3 p = Up(x, 0f, z); p.Y = Aloft ? _up.Origin.Y + _upper.Floor - Under : _low.Origin.Y + _low.Rise(Kept.Far.Value.Z); return p; }

        string LobbyText() => Kept.Lobby is Lobby l ? string.Format(CultureInfo.InvariantCulture, " lobby:{0:0.##}:{1:0.##}:{2:0.##}:{3:0.##}:{4:0.##}", l.To, l.Street(-1), l.Reach(-1), l.Street(1), l.Reach(1)) : "";
        static Lobby ParseLobby(string[] q)
        {
            var v = new float[5]; if (q.Length != 6) throw new InvalidDataException("cross"); for (int i = 0; i < 5; i++) if (!float.TryParse(q[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || !(MathF.Abs(v[i]) < 1000f)) throw new InvalidDataException("cross"); return new Lobby(v[0], v[1], v[2], v[3], v[4]);
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The gates in the opening between the platform and that room. In the frame of the platform's face.</summary>
        static void LobbyLine(MeshBuilder b, StationSpec s, Cross.Entry e)
        {
            Cross c = s.Under; float o = s.Outer, half = c.FarHalf, floor = s.PlatformTop + 0.004f, z0 = e.Z - half, z1 = e.Z + half, y = FarCeiling(s, e.Z) - s.Line.Rise(e.Z);
            b.UVOrigin = Q(o, z0); b.Quad(P(o - 0.28f, floor, z0), P(o + Cross.WallOff + 0.1f, floor, z0), P(o + Cross.WallOff + 0.1f, floor, z1), P(o - 0.28f, floor, z1), Vector3.UnitY, Mat.FloorTile); b.UVOrigin = Vector2.Zero;
            GateLine(b, o + 2.4f, e.Z, floor, y, half - 0.12f); foreach (float z in new[] { z0 + 0.12f, z1 - 0.12f }) Guard(b, P(o + Cross.WallOff + 0.1f, floor, z), P(o + 2.4f, floor, z));
        }

        /// <summary>The room on the ground, its walls, doors and steps, and the storey between it and the floor over the lower tracks. In the frame of the upper station.</summary>
        static void LobbyRoom(MeshBuilder b, StationSpec s)
        {
            Cross c = s.Cross; if (!(c?.Kept.Lobby is Cross.Lobby l)) return; Cross.Room r = c.Middle; Cross.Cover o = c.Around; bool aloft = c.Sealed; StationSpec low = c.Lower.Spec; Cladding clad = CladdingOf(s); b.X = Matrix4x4.Identity; b.Level = true;
            float up = s.Line.Origin.Y - low.Line.Origin.Y, f = c.LobbyFloor - up, floor = f + (c.Aloft && !aloft ? 0.02f : 0.004f), eaves = (c.Aloft ? o.Low : o.Eaves) - up, over = HallTop(s, out _, out _) + OverHall, x0 = c.Left0, x1 = c.Right1, to = l.To, start = c.LobbyStart, y = r != null ? r.Level - 0.05f : LowestDeck(s.Line, MathF.Min(start, to) - 4f, MathF.Max(start, to)), door = aloft ? 0f : c.LobbyDoor; int e = c.Towards; const float half = 2.4f, corner = Bookend;
            float ground = aloft ? f : f - low.PlatformTop, under = ground + MathF.Min(0f, MathF.Min(l.Opens(-1) ? l.Street(-1) : 0f, l.Opens(1) ? l.Street(1) : 0f)) - (aloft ? 1.6f : c.Aloft ? 1.2f : 0.8f); var none = new List<Hole>();
            // floor and ceiling, up to the wall beside the lower platforms, which may run askew
            int n = Math.Max(1, (int)MathF.Ceiling((x1 - x0) / 1.6f)); b.UVOrigin = Q(x0, start); for (int i = 0; i < n; i++)
            {
                float p = x0 + (x1 - x0) * i / n, q = x0 + (x1 - x0) * (i + 1) / n, a = c.Beyond(p, -0.05f), d = c.Beyond(q, -0.05f); b.Quad(P(p, floor, a), P(q, floor, d), P(q, floor, to), P(p, floor, to), Vector3.UnitY, Mat.FloorTile); b.Quad(P(p, eaves - 0.004f, a), P(q, eaves - 0.004f, d), P(q, eaves - 0.004f, to), P(p, eaves - 0.004f, to), -Vector3.UnitY, Mat.Wood);
            }
            b.UVOrigin = Vector2.Zero;
            foreach (int g in new[] { -1, 1 })
            {
                float x = g > 0 ? x1 : x0, wall = g * x, a = c.Beyond(x, 0.05f), m = to - e * corner, p = MathF.Min(a, m), q = MathF.Max(a, m); var w = new Wall(b, false, x, g); bool open = l.Opens(g);
                Pier(b, w, clad, under, eaves + 0.02f, MathF.Min(m, to), MathF.Max(m, to)); w.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, under, floor + 0.02f, p, q); w.Box(-0.22f, WallIn, under, floor - 0.02f, p, q, Mat.Panel);
                CurtainWall(b, false, x, p, q, floor, eaves + 0.02f, g, z => open && MathF.Abs(z - door) < half - 0.3f, true); Belts(b, false, x, g, y, eaves, float.NaN, MathF.Min(a, to), MathF.Max(a, to));
                // beside the storey over it, where the wall beside the platforms runs askew; with no floor there up to the platforms, as the corners of the storeys: up to 0.98.0 it ended under the dark strip, which begins farther out
                if (MathF.Abs(start - a) > 0.02f) Pier(b, w, clad, over - 0.02f, r != null ? y : HighestOver(s, x, a, start), MathF.Min(a, start), MathF.Max(a, start));
                if (!open) continue; b.X = new Matrix4x4(g, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, ground, 0f, 1f); float h = low.PlatformTop, cy = h + 2.95f, reach = 1.9f;
                GateStair(b, low, door, wall, FarLanding, l.Street(g), under - ground);
                // a flat roof over the way in, with the name on it
                b.Box(wall, wall + reach, cy, cy + 0.20f, door - half - 0.5f, door + half + 0.5f, Mat.SteelWhite, 0.02f); b.Quad(P(wall + 0.05f, cy - 0.004f, door - half - 0.4f), P(wall + reach - 0.1f, cy - 0.004f, door - half - 0.4f), P(wall + reach - 0.1f, cy - 0.004f, door + half + 0.4f), P(wall + 0.05f, cy - 0.004f, door + half + 0.4f), -Vector3.UnitY, Mat.Wood); b.LampRow(P(wall + 1f, cy - 0.1f, door - 2f), P(wall + 1f, cy - 0.1f, door + 2f), 2f, 0.8f);
                b.Box(wall + reach - 0.12f, wall + reach - 0.02f, cy + 0.20f, cy + 0.86f, door - 2.55f, door + 2.55f, Mat.SteelDark, 0.02f); b.NameFace(P(wall + reach - 0.012f, cy + 0.53f, door), Vector3.UnitX, 4.9f, 0.6125f, false); b.X = Matrix4x4.Identity;
            }
            // the end beside the shops, closed; machines, pictures and seats before it
            var end = new Wall(b, true, to, e); end.Clad(clad.Wall, clad.Wall, TowerOut, WallIn, under, eaves + 0.02f, x0, x1); float back = to - e * 0.03f; b.Quad(P(x0, floor, back), P(x1, floor, back), P(x1, eaves, back), P(x0, eaves, back), P(0f, 0f, -e), Mat.Panel);
            // where no column of the viaduct is before it: the machines at the widest place, pictures over seats at the others
            var spans = new List<(float A, float C)>(); float from = x0 + 0.5f; foreach (float x in s.Plan.Platforms.Select(p => Crossing.ColumnX(p, s.Dress?.Posts ?? StationStudio.Posts.Usual)).OrderBy(x => x)) { if (x - 1.4f > from) spans.Add((from, MathF.Min(x - 1.4f, x1 - 0.5f))); from = MathF.Max(from, x + 1.4f); } if (x1 - 0.5f > from) spans.Add((from, x1 - 0.5f));
            var inside = new Wall(b, true, back, -e); int dice = Dice(SeedOf(s), 11, 7), k = 0; foreach (var (p, q) in spans.OrderByDescending(v => MathF.Round(v.C - v.A, 1)))
            {
                float at = (p + q) / 2f; if (k++ == 0) { int m = Math.Clamp((int)(q - p), 1, 4); for (int i = 0; i < m; i++) { float x = at + i - (m - 1) / 2f, z = to - e * 0.36f; b.Box(x - 0.44f, x + 0.44f, floor, floor + 1.75f, z - 0.30f, z + 0.30f, Mat.SteelWhite, 0.02f); b.SignFace(P(x, floor + 1.20f, z - e * 0.304f), P(0f, 0f, -e), 0.74f, 0.74f, TicketMachine); } if (spans.Count > 1) continue; }
                if (c.Kept.Clear && spans.Count == 1 && q - p > 9f && b.Lod < 2) foreach (int g in new[] { -1, 1 }) Put(b, at + g * 3.9f, floor, to - e * 0.62f, e > 0 ? -Right : Right, () => Bench(b, 0f, 0f, 0f, 5));
                if (q - p < 3f) continue; Board(inside, clad, 0f, floor + 2.75f, at, 2.6f, 1.3f, Prints.Board(Prints.Of(dice, k))); if (spans.Count == 1) continue;
                float y0 = to - e * 0.55f; b.Box(at - 1.3f, at + 1.3f, floor + 0.40f, floor + 0.46f, y0 - 0.25f, y0 + 0.25f, Mat.Wood, 0.015f); foreach (float x in new[] { at - 1.0f, at + 0.9f }) b.Box(x, x + 0.10f, floor, floor + 0.40f, y0 - 0.18f, y0 + 0.18f, Mat.SteelDark, 0.01f);
            }
            foreach (int g in new[] { -1, 1 }) if (c.Kept.Clear && b.Lod < 2) Put(b, (g > 0 ? x1 : x0) - g * 0.62f, floor, to - e * 0.62f, 0f, () => Plant(b, 1.35f, dice + g));
            // light
            int rows = Math.Max(2, (int)MathF.Round((x1 - x0) / 4.2f)); for (int i = 0; i < rows; i++)
            {
                float x = x0 + (x1 - x0) * (i + 0.5f) / rows, a = c.Beyond(x, 0.6f), d = to - e * 0.9f; LightLine(b, x, 0.06f, eaves - 0.016f, MathF.Min(a, d), MathF.Max(a, d), none); b.LampRow(P(x, eaves - 0.3f, a + e * 1f), P(x, eaves - 0.3f, d - e * 0.6f), c.Waits ? 7f : 4.4f, c.Waits ? 0.55f : 0.9f);
            }
            // the storey over it, with its walls all round
            float mid = (start + to) / 2f, along = MathF.Abs(to - start) / 2f; if (y - over >= LeastStorey)
            {
                int n2 = r != null ? 1 : Math.Max(1, (int)MathF.Round((y - over) / Storey)); var ys = new float[n2 + 1]; for (int i = 0; i <= n2; i++) ys[i] = over + (y - over) * i / n2; Func<float, float, float> above = PlatformsOver(s);
                b.X = Matrix4x4.CreateTranslation(0f, 0f, mid); if (r != null) Storeys(b, s, along, none, -1000f, x0, x1, ys, 1, 3, (p, q) => y, null, mid); else Storeys(b, s, along, none, -1000f, x0, x1, ys, 1, n2 + 1, (p, q) => above(p, q + mid), null, mid); b.X = Matrix4x4.Identity;
            }
            else foreach (int g in new[] { -1, 1 }) Pier(b, new Wall(b, false, g > 0 ? x1 : x0, g), clad, over - 0.02f, y, MathF.Min(start, to), MathF.Max(start, to));
            b.Level = false; if (r == null) Attic(b, s, x0, x1, MathF.Min(start, to), MathF.Max(start, to), y);
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the lower platform through its gates into that room, and through its doors down to the street.</summary>
        void LobbyWays(StationShape shape)
        {
            Cross c = shape.Cross; int inner = WaitWays(c); if (!(c.Kept.Lobby is Cross.Lobby l) || c.Aloft && !c.WaitsGates) return; Cross.Entry far = c.Kept.Far ?? default; StationSpec low = c.Lower.Spec; Alignment under = c.Lower.Bent; float f = c.LobbyFloor, up = c.Lower.Spec.Line.Origin.Y - shape.Spec.Line.Origin.Y, ground = f - low.PlatformTop + up, door = c.LobbyDoor, middle = (c.Left0 + c.Right1) / 2f, back = MathF.Abs(far.Side > 0 ? low.Plan.Platforms[low.Plan.Platforms.Length - 1].X1 : low.Plan.Platforms[0].X0);
            Vector3 Below(float x) => FromMap(StationShape.ToMap(under, under.Map(new Vector3(far.Side * x, f - under.Rise(far.Z), far.Z)))); Vector3 On(float x, float level, float z) => M(x, level - _line.Rise(z), z);
            void Go(int from, int to, Vector3 a, Vector3 d) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, d, 1f / 3f), C = Vector3.Lerp(a, d, 2f / 3f), D = d, From = from, To = to });
            int centre = inner; Vector3 mid = On(middle, f + up, door); if (inner < 0) { int first = Node(), gates = Node(); centre = Node(); Go(first, gates, Below(back - 1.2f), Below(back + 4.1f)); Go(gates, centre, Below(back + 4.1f), mid); } else if (!c.WaitsOpen) return;
            foreach (int g in new[] { -1, 1 })
            {
                if (!l.Opens(g)) continue; float wall = c.LobbyWall(g), foot = wall + c.LobbyFoot(g), top0 = wall + ModernStation.FarSteps(low, low.PlatformTop) - ModernStation.FarDeepness, street = ground + l.Street(g), last = foot + l.Reach(g); int top = Node(), bottom = Node(); Vector3 X(float x, float level) => On(g * x, level, door);
                Go(centre, top, mid, X(top0, f + up)); if (foot - top0 < 0.5f) Go(top, bottom, X(top0, f + up), X(foot + 1.1f, street)); else { int end = Node(); Go(top, bottom, X(top0, f + up), X(foot + 0.1f, street)); Go(bottom, end, X(foot + 0.1f, street), X(foot + 1.1f, street)); }
                const float inset = 0.3f; float half = c.LobbySide; var square = new[] { On(g * (foot + inset), street, door - half), On(g * (foot + inset), street, door + half), On(g * (last - inset), street, door + half), On(g * (last - inset), street, door - half) }; if (g * shape.Front < 0) Array.Reverse(square); Squares.Add(square);
                Vector3 pa = X(last - 1.5f, street), pd = X(last, street); Paths.Add(new Ground { A = pa, B = Vector3.Lerp(pa, pd, 1f / 3f), C = Vector3.Lerp(pa, pd, 2f / 3f), D = pd });
            }
        }
    }
}
