using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The way in through the long front of a hall over a cutting, under the station's name and straight before the ticket gates. It is there where the
    /// street lies about level with the hall: a few steps, and along the hall to the square. Elsewhere the way out is at the end of the hall (CutExit).
    /// In a record: "doors" and a number at the end of the line "cut"; two bits for every hall, the first for its front side.
    /// </summary>
    public static class FrontDoor
    {
        /// <summary>Along the hall: as wide as the row of gates behind it, three panes of the glass wall.</summary>
        public const float Z0 = -4.5f, Z1 = 0f, Middle = (Z0 + Z1) / 2f;
        const float Edge = 0.2f, Landing = 0.6f, Tread = 0.3f;

        public static float Rise(StationSpec s, int side) => s.Floor - s.Cut.Beside(s, side, Middle);
        /// <summary>From the wall of the hall to where the steps begin, and to their foot.</summary>
        public const float Top = Edge + Landing;
        public static float Foot(float rise) => Top + (Walkways.ShortSteps(rise) - 1) * Tread;
        /// <summary>From the middle of the station to where people walk along the hall.</summary>
        public static float WalkX(StationSpec s, int side) => s.HallX + Foot(Rise(s, side)) + 0.9f;
        public static float WalkEnd(StationSpec s) => Walkways.SquareZ0(false, s.Extra) + 1.3f;

        /// <summary>depth: of the square on this side.</summary>
        public static bool Fits(StationSpec s, int side, float depth)
        {
            if (s.Cut == null || s.Grand != null || s.Gate || s.Bare || s.Elevated || s.Tower > 0 || side != s.Front && !s.Back) return false;
            float rise = Rise(s, side); if (!(rise > 0.02f && rise < Walkways.ShortExit) || WalkX(s, side) > s.Plan.SquareX0 + depth - 0.8f || s.Z0 > Z0 - 1f || s.Z1 < WalkEnd(s) - 1f) return false;
            float before = s.Cut.Beside(s, side, Z0 - 0.5f); if (s.Floor - before < 0.02f) return false;
            for (float z = Z0 + 1.5f; z <= WalkEnd(s); z += 2f) { float y = s.Cut.Beside(s, side, z); if (MathF.Abs(y - before) > 0.35f) return false; before = y; }
            if (MathF.Abs(s.Level(side) - s.Line.Rise(WalkEnd(s)) - before) > 0.5f) return false;        // the square lies higher or lower
            if (s.Mall == null || side != s.Front) return true;
            // a store or its square before the hall
            var w = new Walkways(s, s.Front, s.Back); s.Mall.Place(s, out float x0, out float x1, out float z0, out float z1);
            for (float z = Z0 - 1f; z <= Walkways.SquareZ0(false, s.Extra); z += 1f) foreach (float x in new[] { s.HallX, WalkX(s, side) + 1f }) { Vector3 p = w.ToBuilding(s.Line.Map(new Vector3(side * x, 0f, z))); if (p.X > x0 - 1f && p.X < x1 + 1f && p.Z > z0 - 1f && p.Z < z1 + 1f) return false; }
            return true;
        }
    }

    public sealed partial class StationSpec
    {
        /// <summary>The way in on this side is in the front of the hall, not at its end.</summary>
        public bool FrontDoor(int side) => Cut != null && (side == Front || Back) && (Cut.Doors & (side == Front ? 1 : 2)) != 0;
    }

    public sealed partial class StationShape
    {
        /// <summary>For every hall of a station in a cutting on which sides the way in can be in the front, as in Cut.Doors of the whole station.</summary>
        public int DoorsThatFit()
        {
            int r = 0; if (Cut != null) for (int i = 0; i < Sections.Count && i < 15; i++) foreach (int side in new[] { Sections[i].Front, -Sections[i].Front }) if (StationStudio.FrontDoor.Fits(Sections[i].Spec, side, side == Sections[i].Front ? Walkways.FullDepth : Sections[i].Depth)) r |= DoorBit(i, side == Sections[i].Front); return r;
        }
        public static int DoorBit(int section, bool front) => (front ? 1 : 2) << 2 * section;

        /// <summary>The same station with these ways in.</summary>
        public StationShape WithDoors(int doors)
        {
            if (Cut == null || doors == Cut.Doors) return this; string[] lines = ToText().Split('\n');
            for (int i = 0; i < lines.Length; i++) if (lines[i].StartsWith("cut ", StringComparison.Ordinal)) { int at = lines[i].IndexOf(" doors", StringComparison.Ordinal); if (at > 0) lines[i] = lines[i].Substring(0, at); if (doors != 0) lines[i] += " doors " + doors.ToString(System.Globalization.CultureInfo.InvariantCulture); break; }
            return Parse(string.Join("\n", lines));
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>From the gates straight out, down the steps and along the hall to the square.</summary>
        void DoorWay(StationSpec s, int side, int gate)
        {
            float f = s.Floor, z = GateZ, foot = s.HallX + FrontDoor.Foot(FrontDoor.Rise(s, side)), x = FrontDoor.WalkX(s, side), to = FrontDoor.WalkEnd(s); float Ground(float at) => s.Cut.Beside(s, side, at);
            int before = gate; Vector3 was = new Vector3(side * GateX, f, z); void Go(Vector3 p) { int n = Node(); Link(before, n, was, p); before = n; was = p; }
            // one or two steps are too short for a way of their own: it begins a little before them
            Go(new Vector3(side * MathF.Min(s.HallX + FrontDoor.Top, foot - 0.6f), f, z)); Go(new Vector3(side * foot, Ground(z), z)); Go(new Vector3(side * x, Ground(z), z));
            int parts = Math.Max(1, (int)MathF.Ceiling((to - z) / 6f)); for (int i = 1; i <= parts; i++) { float at = z + (to - z) * i / parts; Go(new Vector3(side * x, i == parts ? Street(at, side) : Ground(at), at)); }
        }
    }

    public static partial class ModernStation
    {
        /// <summary>The steps before the door in the front of the hall, in the frame of its side.</summary>
        static void DoorSteps(MeshBuilder b, StationSpec s, int side)
        {
            float f = s.Floor, X = s.HallX, z0 = FrontDoor.Z0, z1 = FrontDoor.Z1, m = FrontDoor.Middle, rise = FrontDoor.Rise(s, side), x1 = X + FrontDoor.Top; int n = Walkways.ShortSteps(rise); float r = rise / n;
            float low = f - rise - 0.5f; foreach (float z in new[] { z0, z1 }) low = MathF.Min(low, s.Cut.Beside(s, side, z) - 0.4f);
            b.Box(X + 0.1f, x1, low, f, z0, z1, Mat.Concrete, 0f, MeshBuilder.Skip.PosY | MeshBuilder.Skip.NegY); b.Quad(P(X + 0.1f, f, z0), P(x1, f, z0), P(x1, f, z1), P(X + 0.1f, f, z1), Vector3.UnitY, Mat.FloorTile);
            for (int i = 1; i <= n; i++)
            {
                float y = f - i * r, a = x1 + (i - 1) * 0.3f; if (i < n) b.Box(a, a + 0.3f, low, y, z0, z1, Mat.StairTread, 0f, MeshBuilder.Skip.NegY);
                b.Box(a - 0.045f, a + 0.004f, y + r - 0.035f, y + r + 0.004f, z0 + 0.02f, z1 - 0.02f, Mat.WhiteLine, 0f);
            }
            if (rise > 0.45f) foreach (float z in new[] { z0 + 0.06f, z1 - 0.06f }) { Vector3 a = P(X + 0.3f, f, z), c = P(x1, f, z); Railing(b, a, c, true); Railing(b, c, P(X + FrontDoor.Foot(rise), f - rise, z), false); }
            // light from under the name
            b.Quad(P(X + 0.34f, f + 2.445f, m - 2.6f), P(X + 0.40f, f + 2.445f, m - 2.6f), P(X + 0.40f, f + 2.445f, m + 2.6f), P(X + 0.34f, f + 2.445f, m + 2.6f), -Vector3.UnitY, Mat.LedWhite); b.Lamp(P(X + 1.1f, f + 2.35f, m), 1f);
        }
    }
}
