using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace StationStudio
{
    public sealed partial class ClassicForm
    {
        /// <summary>The three doors in the end of a wing lead to a street of their own: there is a square before their steps, and people walk through the wing to the great hall.</summary>
        public sealed class EndDoor
        {
            /// <summary>The ground there over the floor of the hall; and from the foot of the steps to the street, at the side of the square towards the columns and at the other one: it may run past aslant.</summary>
            public readonly float Street, Reach, Inner;
            public const float Lowest = -2.6f, Least = 2.4f, Most = 24f, Wide = 7.1f;
            public EndDoor(float street, float reach) : this(street, reach, reach) { }
            public EndDoor(float street, float reach, float inner)
            {
                if (!(street <= 0f && street >= Lowest)) throw new ArgumentException("the ground before a side door"); if (!Fits(reach) || !Fits(inner)) throw new ArgumentException("the square before a side door");
                Street = MathF.Round(street, 2); Reach = MathF.Round(reach, 2); Inner = MathF.Round(inner, 2);
            }
            public static bool Fits(float reach) => reach >= Least && reach <= Most;
            /// <summary>So far from the middle of the doors, inwards: from the foot of the steps to the street.</summary>
            public float To(float z) => Reach + (Inner - Reach) * (z + Wide) / (2f * Wide);
            int Steps => (int)MathF.Ceiling(-Street / 0.17f - 0.05f);
            /// <summary>From the wall to where the first step goes down, and to the foot of the last one.</summary>
            public float Top => Steps < 1 ? 0f : ClassicHall.StreetLanding;
            public float Foot => Steps < 1 ? 0.2f : ClassicHall.StreetLanding + (Steps - 1) * ClassicHall.TerraceStep;
            /// <summary>The same for ground that is so high.</summary>
            public static float FootOf(float street) => new EndDoor(Math.Clamp(street, Lowest, 0f), Least).Foot;
        }

        /// <summary>At the end with x over 0 on the plan, and at the other one. Null: the doors there are closed. People walk here: a station keeps what it was built with.</summary>
        public EndDoor Right { get; private set; }
        public EndDoor Left { get; private set; }
        public EndDoor End(int g) => g > 0 ? Right : Left;

        /// <summary>Can there be one: a grand hall with its wings, and not where the gates are.</summary>
        public bool HasEnd(int g) => Grand && Wings && (Turn == 0 || g != GateEnd);

        public bool HasDoors => Right != null || Left != null;

        /// <summary>The same hall with these.</summary>
        public ClassicForm WithEnds(EndDoor right, EndDoor left)
        {
            if (right != null && !HasEnd(1) || left != null && !HasEnd(-1)) throw new ArgumentException("a side door"); return new ClassicForm { Bays = Bays, Grand = Grand, Wings = Wings, High = High, Along = Along, Broad = Broad, Plain = Plain, Turn = Turn, Right = right, Left = left };
        }

        string EndsText() { string Of(string name, EndDoor d) => d == null ? "" : string.Format(CultureInfo.InvariantCulture, d.Inner == d.Reach ? ":{0}{1:0.##}/{2:0.##}" : ":{0}{1:0.##}/{2:0.##}/{3:0.##}", name, d.Street, d.Reach, d.Inner); return Of("a", Right) + Of("b", Left); }

        /// <summary>One of the words of the record; false: it is another one.</summary>
        bool ParseEnd(string w)
        {
            if (w.Length < 4 || w[0] != 'a' && w[0] != 'b' || End(w[0] == 'a' ? 1 : -1) != null) return false; string[] p = w.Substring(1).Split('/'); if (p.Length != 2 && p.Length != 3) return false; var v = new float[3];
            for (int i = 0; i < p.Length; i++) if (!float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return false; if (p.Length == 2) v[2] = v[1]; if (!(v[0] <= 0f && v[0] >= EndDoor.Lowest) || !EndDoor.Fits(v[1]) || !EndDoor.Fits(v[2])) return false;
            var d = new EndDoor(v[0], v[1], v[2]); if (w[0] == 'a') Right = d; else Left = d; return true;
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>A place on the plan of a classic hall, at the height of its floor.</summary>
        Func<float, float, Vector3> _hall;

        /// <summary>The same in the map; null = the first hall is not a classic one, or people do not come through it.</summary>
        public Vector3? HallAt(float x, float z) => _hall == null ? (Vector3?)null : ToMap(_hall(x, z));

        /// <summary>All classic halls of a station that stand beside the tracks or beyond their end: the middle of the columns, one metre to the right on the plan, one metre inwards. In the map.</summary>
        public static List<(Vector3 At, Vector3 Right, Vector3 In, ClassicForm Form)> Halls(StationShape s)
        {
            var r = new List<(Vector3, Vector3, Vector3, ClassicForm)>(); if (s.Dress?.Classic == null || !s.Works) return r;
            foreach (StationShape.Section o in s.Sections) if (!o.Bare) { var w = new Walkways(o.Spec, o.Front, o.Back, o.Depth); if (w.HallAt(0f, 0f) is Vector3 at) r.Add((at, (w.HallAt(100f, 0f).Value - at) / 100f, (w.HallAt(0f, 100f).Value - at) / 100f, o.Spec.Dress.Classic)); }
            return r;
        }

        /// <summary>The node at a place where ways meet already.</summary>
        int Known(Vector3 p) { foreach (Way w in Ways) { if (Vector3.Distance(w.D, p) < 0.05f) return w.To; if (Vector3.Distance(w.A, p) < 0.05f) return w.From; } throw new ArgumentException("no way through the hall"); }

        /// <summary>From the great hall through its wings, out of their ends and over the squares there.</summary>
        void WingWays(StationSpec s)
        {
            ClassicForm c = s.Dress?.Classic; if (c == null || c.Right == null && c.Left == null) return; if (_hall == null) throw new ArgumentException("no hall for the side doors");
            void Go(int from, int to, Vector3 a, Vector3 e) => Ways.Add(new Way { A = a, B = Vector3.Lerp(a, e, 1f / 3f), C = Vector3.Lerp(a, e, 2f / 3f), D = e, From = from, To = to });
            foreach (int g in new[] { 1, -1 })
            {
                ClassicForm.EndDoor d = c.End(g); if (d == null) continue; const float lane = 0.53f; /* through one leaf of the doors, not where they meet */ float X = c.Half, foot = X + d.Foot;
                Vector3 At(float x, float y, float z) { Vector3 p = _hall(g * x, c.GateMid + z); p.Y += y; return p; }
                float begin = c.Turn == 0 ? 0f : -6f; Vector3 a = At(4.2f, 0f, begin), mouth = At(ClassicHall.RoomHalf + 0.6f, 0f, lane), sill = At(X + 0.9f, 0f, lane), end = At(foot + 1.3f, d.Street, 0f); int one = Node(), two = Node(), last = Node(); Go(Known(a), one, a, mouth); Go(one, two, mouth, sill);
                if (d.Top == 0f) Go(two, last, sill, end); else { int top = Node(), bottom = Node(); Vector3 t = At(X + d.Top, 0f, lane), u = At(foot + 0.1f, d.Street, lane); Go(two, top, sill, t); Go(top, bottom, t, u); Go(bottom, last, u, end); }
                const float inset = 0.3f; float x0 = foot + inset, x1 = foot - inset, w = ClassicForm.EndDoor.Wide; var square = new[] { At(x0, d.Street, -w), At(x0, d.Street, w), At(x1 + d.Inner, d.Street, w), At(x1 + d.Reach, d.Street, -w) };
                float Turned(Vector3[] p) { float sum = 0f; for (int i = 0; i < p.Length; i++) { Vector3 q = p[(i + 1) % p.Length]; sum += p[i].X * q.Z - q.X * p[i].Z; } return sum; }
                if (Turned(square) * Turned(Squares[0]) < 0f) Array.Reverse(square); Squares.Add(square);
                Vector3 pa = At(foot + d.To(0f) - 1.5f, d.Street, 0f), pd = At(foot + d.To(0f), d.Street, 0f); Paths.Add(new Ground { A = pa, B = Vector3.Lerp(pa, pd, 1f / 3f), C = Vector3.Lerp(pa, pd, 2f / 3f), D = pd });
            }
        }
    }
}
