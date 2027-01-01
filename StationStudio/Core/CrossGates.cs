using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// Ways into the lower platforms from the street beside them: small gate houses at their backs, as before other stations on the ground, wherever
    /// the player wants them between two columns of the canopy. They come in addition to the hall under the upper track.
    /// </summary>
    public sealed partial class Cross
    {
        public const int MostGates = 4;

        /// <summary>
        /// In the frame of the lower station. Side: 1 = the platform on the right; Street: the ground before its steps, from the track there.
        /// Reach: from the foot of the steps to the end of the path; less than usual where the pavement of a street is nearer.
        /// Slim: the gates stand in the back of the platform, with hardly a house around them, where there is no room for one before a street.
        /// </summary>
        public readonly struct Entry
        {
            public const float Usual = 3f, Least = 2f;
            public readonly int Side; public readonly float Z, Street, Reach; public readonly bool Slim; /* the second hall of a building round both tracks */ public readonly bool Hall;
            public Entry(int side, float z, float street, float reach = Usual, bool slim = false, bool hall = false) { Hall = hall; Slim = slim; Side = side; Z = MathF.Round(z, 2); Street = MathF.Round(street, 2); Reach = MathF.Round(Math.Clamp(reach, Least, Usual), 2); }
            /// <summary>Half of it along the platform.</summary>
            public float Half => Hall ? ModernStation.FarHalf : ModernStation.GateHalf;
            public bool Near(Entry o) => Side == o.Side && MathF.Abs(Z - o.Z) < 2f * ModernStation.GateHalf + 1f;
        }

        /// <summary>Every place where one could be, and whether the platform has room there: stairs, columns and the passage from the hall are in the way of some.</summary>
        public List<(int Side, float Z, bool Room)> EntryPlaces()
        {
            Lower.Spec.Under = this; var r = new List<(int, float, bool)>(); Layout plan = Lower.Plan; if (Lower.Raised != null) return r;      // high above the street
            foreach (int side in new[] { -1, 1 }) if (side > 0 ? plan.RightSide : plan.LeftSide) foreach (var (z, room) in ModernStation.EntryBays(Lower.Spec, side)) r.Add((side, z, room));
            return r;
        }

        /// <summary>Places on the ground, in the map, where a gate house with its steps and the small square before it would stand.</summary>
        public List<Vector3> EntryGround(Entry e) => EntryGround(e, e.Reach);

        /// <summary>The same, only so far from the foot of the steps.</summary>
        public List<Vector3> EntryGround(Entry e, float beyond)
        {
            var r = new List<Vector3>(); float back = MathF.Abs(BackOf(e.Side)), deep = Deep(Lower.Spec, e, beyond), y = e.Street + _low.Rise(e.Z); int n = e.Hall ? 8 : 4;
            for (float x = 0.5f; x < deep + 1f; x += 1f) for (int i = -n; i <= n; i++) { float z = e.Z + i * 1.05f; r.Add(Low(e.Side * (back + MathF.Min(x, deep)), y - _low.Rise(z), z)); } return r;
        }

        /// <summary>In the map, at the height of the lower track there: so far out from the back of the platform.</summary>
        public Vector3 EntryAt(int side, float z, float beyond) => Low(side * (MathF.Abs(BackOf(side)) + beyond), 0f, z);

        /// <summary>From the back of the platform to the foot of its steps, and to a place in the map.</summary>
        public float FarSteps(Entry e) => FootOf(Lower.Spec, e, e.Street);
        public float FarOut(Entry e, Vector3 p) => _under.Locate(p, out float x, out _, out float z, 500f) ? e.Side * (x - Lower.Plan.At(BackOf(e.Side), Math.Clamp(z, _low.Z0, _low.Z1))) : 0f;

        float BackOf(int side) => side > 0 ? Lower.Plan.Platforms[Lower.Plan.Platforms.Length - 1].X1 : Lower.Plan.Platforms[0].X0;

        /// <summary>From the back of the platform to the end of the path.</summary>
        public static float Deep(StationSpec s, float street, float reach = Entry.Usual, bool slim = false) => ModernStation.GateFoot(s, street, false, slim) + reach;

        public static float Deep(StationSpec s, Entry e, float reach) => FootOf(s, e, e.Street) + reach;

        /// <summary>From the back of the platform to the foot of the steps when the ground is so high.</summary>
        internal static float FootOf(StationSpec s, Entry e, float street) => ModernStation.GateFoot(s, street, false, e.Slim) + (e.Hall ? ModernStation.FarMore : 0f);

        /// <summary>All ways in from the street to the lower platforms.</summary>
        public IEnumerable<Entry> Entries => Kept.Far is Entry f ? Kept.Gates.Append(f) : Kept.Gates;

        void CheckEntries()
        {
            StationSpec low = Lower.Spec; if (Kept.Gates.Count > MostGates) throw new ArgumentException("cross: too many gates");
            for (int i = 0; i < Kept.Gates.Count; i++)
            {
                Entry e = Kept.Gates[i]; if (!(e.Side > 0 ? Lower.Plan.RightSide : Lower.Plan.LeftSide) || !(e.Z > low.Wait0 + 4f && e.Z < low.Wait1 - 4f) || !(e.Street > -ModernStation.GateLow(low.PlatformTop) - 0.02f && e.Street < low.PlatformTop + 0.17f)) throw new ArgumentException("cross: gates");
                for (int k = 0; k < i; k++) if (e.Near(Kept.Gates[k])) throw new ArgumentException("cross: gates too near to each other");
            }
        }

        string EntriesText() => Kept.Gates.Count == 0 ? "" : " gates " + string.Join(" ", Kept.Gates.Select(e => string.Format(CultureInfo.InvariantCulture, e.Slim ? "{0}:{1:0.##}:{2:0.##}:{3:0.##}:slim" : e.Reach == Entry.Usual ? "{0}:{1:0.##}:{2:0.##}" : "{0}:{1:0.##}:{2:0.##}:{3:0.##}", e.Side > 0 ? "right" : "left", e.Z, e.Street, e.Reach)));

        static void ParseEntries(Record r, ref string[] w)
        {
            int at = Array.IndexOf(w, "gates"); if (at < 0) return; bool Number(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
            foreach (string p in w.Skip(at + 1)) { string[] q = p.Split(':'); float reach = Entry.Usual; if (q.Length < 3 || q.Length > 5 || q.Length == 5 && q[4] != "slim" || q[0] != "right" && q[0] != "left" || !Number(q[1], out float z) || !Number(q[2], out float street) || q.Length >= 4 && (!Number(q[3], out reach) || !(reach >= Entry.Least && reach <= Entry.Usual))) throw new InvalidDataException("cross"); r.Gates.Add(new Entry(q[0] == "right" ? 1 : -1, z, street, reach, q.Length == 5)); }
            w = w.Take(at).ToArray(); if (r.Gates.Count == 0) throw new InvalidDataException("cross");
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The middles between the columns of the canopy, and whether gates fit there. Under is set.</summary>
        public static IEnumerable<(float Z, bool Room)> EntryBays(StationSpec s, int side)
        {
            float z0 = Lower(s), z1 = Upper(s), bay = Bays(s, z0, z1, out int bays); int k = side > 0 ? s.Plan.Platforms.Length - 1 : 0; Cross.Way door = s.Under.Door; if (door != null && door.Platform != k) door = null;
            for (int i = 0; i < bays; i++)
            {
                float c = MathF.Round(z0 + 1f + (i + 0.5f) * bay, 2); bool room = false;
                foreach (var (a, e) in Cross.Without(z0, z1, Covered(s, k, false))) room |= c - a > (a > z0 + 0.1f ? 5.4f : GateHalf + 0.9f) && e - c > (e < z1 - 0.1f ? 5.4f : GateHalf + 0.9f);
                foreach (Cross.Stair t in s.Under.Stairs) if (t.Platform == k) foreach (float at in Posts(t, s)) room &= MathF.Abs(t.Z(at) - c) > 1.9f;      // what carries a stair, in the way between the gates and the platform
                yield return (c, room && (door == null || c < door.Gap0 - GateHalf - 2.2f || c > door.Gap1 + GateHalf + 2.2f) && !(s.Under.AtBack is Cross.Rear r && r.Side == side && c > r.Z0 - GateHalf - 1f && c < r.Z1 + GateHalf + 1f));
            }
        }

        /// <summary>The openings in the back of a lower platform.</summary>
        static List<(float A, float C)> UnderOpenings(StationSpec s, Layout.Platform p, float more, float moreDoor)
        {
            var r = new List<(float, float)>(); if (s.Under == null || p.Island) return r; Cross.Way w = s.Under.Door; if (w != null && s.Plan.Platforms[w.Platform].X0 == p.X0) r.Add((w.Gap0 - moreDoor, w.Gap1 + moreDoor));
            if (s.Under.AtBack is Cross.Rear back && back.Side > 0 == p.Left >= 0 && back.To > back.From) r.Add((back.From, back.To));
            foreach (Cross.Entry e in s.Under.Entries) if (e.Side > 0 == p.Left >= 0) { float half = e.Hall ? s.Under.FarHalf - (FarHalf - FarOpen) : GateHalf; r.Add((e.Z - half - more, e.Z + half + more)); } return r;
        }

        static void UnderEntries(MeshBuilder b, StationSpec s)
        {
            if (s.Under == null) return; foreach (Cross.Entry e in s.Under.Entries) foreach (Face f in Faces(s)) if (!f.Of.Island && e.Side > 0 == f.Of.Left >= 0) { b.X = f.X; if (e.Hall && s.Under.Kept.Lobby != null) LobbyLine(b, s, e); else if (e.Hall) FarHall(b, s, e); else GateHouse(b, s, e.Street, e.Z, e.Slim); } b.X = Matrix4x4.Identity;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the lower platforms through their own gates and down to the street.</summary>
        void UnderEntries(StationSpec s)
        {
            Layout plan = s.Plan; float y = s.PlatformTop;
            foreach (Cross.Entry e in s.Under.Entries)
            {
                if (e.Hall && s.Under.Kept.Lobby != null) continue; /* see LobbyWays */ int side = e.Side; Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0]; float back = side > 0 ? p.X1 : p.X0, c = e.Z, low = e.Street, foot = Cross.FootOf(s, e, low), steps = foot - Cross.FootOf(s, e, y);
                int from = Node(), top = Node(), bottom = Node(); Vector3 X(float x, float h) => new Vector3(back + side * x, h, c);
                Link(from, top, X(-1.2f, y), X(foot - steps, y)); if (steps < 0.5f) Link(top, bottom, X(foot - steps, y), X(foot + 1.1f, low)); else { int end = Node(); Link(top, bottom, X(foot - steps, y), X(foot + 0.1f, low)); Link(bottom, end, X(foot + 0.1f, low), X(foot + 1.1f, low)); }
                const float inset = 0.3f; float last = Cross.Deep(s, e, e.Reach), x0 = back + side * (foot + inset), x1 = back + side * (last - inset), half = e.Hall ? 6.5f : 3.7f, z0 = c - half, z1 = c + half;
                float G(float z) => low + _line.Rise(c) - _line.Rise(z); var square = new[] { M(x0, G(z0), z0), M(x0, G(z1), z1), M(x1, G(z1), z1), M(x1, G(z0), z0) }; if (side * Front < 0) Array.Reverse(square); Squares.Add(square);
                Vector3 pa = M(back + side * (last - 1.5f), low, c), pd = M(back + side * last, low, c); Paths.Add(new Ground { A = pa, B = Vector3.Lerp(pa, pd, 1f / 3f), C = Vector3.Lerp(pa, pd, 2f / 3f), D = pd });
            }
        }
    }
}
