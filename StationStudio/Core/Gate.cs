using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// A section of a station without a hall: people come straight from the street through a small gate house at the back of a side
    /// platform, up a few steps. For places where the tracks run near the ground.
    /// </summary>
    public static partial class ModernStation
    {
        public const float GateHalf = 4f;               // of the gate house, along the track
        const float GateDepth = 3.4f, GateLanding = 0.5f, GateStep = 0.30f, GateSteps = 2.3f;     // across it; half width of the steps
        const float SlimDepth = 1.3f, SlimLanding = 0.2f, SlimEave = 0.9f;       // where a street is right behind the platform
        /// <summary>How far below the track the ground may be, and how far a gate has to be from the ends of its section.</summary>
        public const float GateDown = 1.2f, GateSide = 12f;

        /// <summary>The same for stations with higher platforms: the steps are no longer than usual.</summary>
        /// <remarks>The highest of the classic platforms may have a few steps more.</remarks>
        public static float GateLow(float platformTop) => platformTop == ClassicForm.HighTop ? GateDown + 0.45f - ClassicForm.UsualTop : GateDown + 0.45f - platformTop;

        /// <summary>How far above the track it may be: a little higher than the platform.</summary>
        public static float GateUp(float platformTop) => MathF.Max(1f, platformTop + 0.15f);

        /// <summary>Risers from the ground at this height (from the track) to the platform.</summary>
        static int Risers(StationSpec s, float street) => Math.Max(0, (int)MathF.Ceiling((s.PlatformTop - street - 0.03f) / 0.165f));

        /// <summary>From the back of the platform to the foot of the steps before the gates. house: before a station house, see StationHouse.cs.</summary>
        public static float GateFoot(StationSpec s, float street, bool house = false, bool slim = false) => house && s.Ahead != null && s.Dress.Classic != null ? ClassicAt(s) + s.Ahead.Deep + 0.2f + Math.Max(0, Risers(s, street) - 1) * GateStep : house && s.Ahead != null ? GateFoot(s, street, false, true) + Ahead.Gap + s.Ahead.Off + s.Ahead.Deep + 0.2f : (house ? HouseDepth + HouseLanding : slim ? SlimDepth + SlimLanding : GateDepth + GateLanding) + Math.Max(0, Risers(s, street) - 1) * GateStep;
        /// <summary>Has this side the station house? The other one has a gate house.</summary>
        public static bool HouseOn(StationSpec s, int side) => s.House && side == s.Front;

        // the canopies between the ends; a footbridge interrupts them, and beyond it there is another piece (Past)
        static float Lower(StationSpec s) { float z = -MathF.Min(s.Halt ? HaltRoof : float.MaxValue, s.Roof(-1, GateSide - 1f)); return Parted(s, -1) ? MathF.Max(z, 0.5f - Near(s)) : z; }
        static float Upper(StationSpec s) { if (s.Head) return s.PlatformEnd - 0.25f; float z = MathF.Min(s.Halt ? HaltRoof : float.MaxValue, s.Roof(1, GateSide - 1f)); return Parted(s, 1) ? MathF.Min(z, Near(s) - 0.5f) : z; }
        static bool Parted(StationSpec s, int side) => s.Bridge != 0f && !s.Halt && MathF.Sign(s.Bridge) == side;
        static float Near(StationSpec s) { BridgeStairs(s, out _, out float near, out _); return near; }
        /// <summary>The canopies beyond the footbridge; false where there are none.</summary>
        static bool Past(StationSpec s, out float z0, out float z1)
        {
            z0 = z1 = 0f; if (s.Bridge == 0f || s.Halt) return false; int g = MathF.Sign(s.Bridge); float from = MathF.Abs(s.Bridge) + BridgeHalf + 0.7f, to = s.Roof(g, GateSide - 1f); if (to - from < 6f) return false;
            z0 = g > 0 ? from : -to; z1 = g > 0 ? to : -from; return true;
        }
        /// <summary>Does the section, with its wires, go on without an end on this side?</summary>
        static bool GoesOn(StationSpec s, int side) => (side > 0 ? s.To : s.From) != null && !Parted(s, side);

        /// <summary>The middle of the gate house: halfway between two columns of the canopy.</summary>
        public static float GateAt(StationSpec s)
        {
            float z0 = Lower(s), bay = Bays(s, z0, Upper(s), out _); return z0 + 1f + (MathF.Floor((-z0 - 1f) / bay) + 0.5f) * bay;
        }

        /// <summary>Is there a gate at the back of this side platform?</summary>
        static bool Opens(StationSpec s, Layout.Platform p) => s.Gate && s.Under == null && !s.Shut && !p.Island && ((p.Left >= 0 ? 1 : -1) == s.Front || s.Back);
        /// <summary>Half of the opening in the back of this platform; 0 = there is none.</summary>
        static float Opening(StationSpec s, Layout.Platform p) => !Opens(s, p) ? 0f : s.Ahead != null && s.Dress.Classic != null && HouseOn(s, p.Left >= 0 ? 1 : -1) ? ClassicOpen(s.Dress.Classic) : s.Ahead == null && HouseOn(s, p.Left >= 0 ? 1 : -1) ? HouseHalf : GateHalf;

        static readonly Dictionary<string, Part> s_Gate = new Dictionary<string, Part>
        {
            ["platform"] = (b, s) => { foreach (Face f in Faces(s)) { b.X = f.X; Platform(b, s, f.Half, f.Of.Island, Opening(s, f.Of), s.Under == null ? null : UnderOpenings(s, f.Of, 0f, 0.1f)); } if (s.Raised) Slabs(b, s); RearStrip(b, s); },
            ["canopy"] = GateCanopies,
            ["furniture"] = GateFurniture,
            ["street"] = (b, s) => { foreach (Face f in Faces(s)) if (Opens(s, f.Of)) { b.X = f.X; int side = f.Of.Left >= 0 ? 1 : -1; if (HouseOn(s, side)) { if (s.Ahead != null) AheadHouse(b, s, s.Street); else StationHouse(b, s, s.Street); } else GateHouse(b, s, side == s.Front ? s.Street : s.StreetBack); } if (s.Halt) HaltThings(b, s); else if (s.Bridge != 0f) BesideBridge(b, s); FootBridge(b, s); UnderEntries(b, s); CrossStairs(b, s); WrapWings(b, s); EndHouse(b, s); if (s.Raised) Columns(b, s); },
        };

        static void GateCanopies(MeshBuilder b, StationSpec s)
        {
            if (s.Under != null) { UnderCanopies(b, s); return; }
            float z0 = Lower(s), z1 = Upper(s);
            if (s.Dress.Roof) { if (s.Bridge != 0f) RoofAndBridge(b, s, z0, z1, p => Opening(s, p)); else GreatRoof(b, s, z0, z1, null, p => Opening(s, p)); return; }
            foreach (Layout.Platform p in s.Plan.Platforms) if (p.Island) IslandRoofs(b, s, p, z0, z1);
            foreach (Face f in Faces(s)) { b.X = f.X; if (!f.Of.Island) CanopyRun(b, s, z0, z1, null, Opening(s, f.Of)); }
            b.X = Matrix4x4.Identity; if (!s.Plan.Classic || s.Halt) foreach (int dir in new[] { 1, -1 }) if (dir > 0 || !s.Head) Portals(b, s, dir, z0, z1, open: NoRoof(s, z0, z1, null));
            if (!Past(s, out z0, out z1)) return;
            // beyond the footbridge: the same once more, with wires at the bridge and as often as the recipe wants
            float bay = Bays(s, z0, z1, out int bays); var at = new float[bays + 1]; for (int i = 0; i <= bays; i++) at[i] = z0 + 1f + i * bay; int g = MathF.Sign(s.Bridge); if (g < 0) Array.Reverse(at);
            var on = new List<float> { at[0] }; for (int i = 1; i <= bays; i++) if (i == bays ? !GoesOn(s, g) || MathF.Abs(at[i] - on[on.Count - 1]) > 20f : MathF.Abs(at[i + 1] - on[on.Count - 1]) > s.Look.Wires + 1f) on.Add(at[i]); if (g < 0) Array.Reverse(at);
            foreach (Layout.Platform p in s.Plan.Platforms) if (p.Island) IslandRoofs(b, s, p, z0, z1);
            foreach (Face f in Faces(s)) if (!f.Of.Island) { b.X = f.X; CanopyRun(b, s, z0, z1, at); }
            b.X = Matrix4x4.Identity; Portals(b, s, 1, z0, z1, on.ToArray(), open: NoRoof(s, z0, z1, null));
        }

        /// <summary>A fence along the backs of the side platforms where the footbridge interrupts the canopies.</summary>
        static void BesideBridge(MeshBuilder b, StationSpec s)
        {
            int g = MathF.Sign(s.Bridge); float from = (g > 0 ? Upper(s) : -Lower(s)) - 1f, to = Past(s, out float z0, out float z1) ? (g > 0 ? z0 : -z1) + 1f : (g > 0 ? s.Z1 : -s.Z0) - 0.35f; if (to - from < 1f) return;
            foreach (Face f in Faces(s)) if (!f.Of.Island) { b.X = f.X; BackFence(b, s, g, from, to); } b.X = Matrix4x4.Identity;
        }

        static void BackFence(MeshBuilder b, StationSpec s, int g, float a, float end)
        {
            b.Mesh.Closed.Add((b.X, MathF.Min(g * a, g * end), MathF.Max(g * a, g * end))); float x = s.Outer - 0.14f, h = s.PlatformTop; int n = Math.Max(1, (int)MathF.Round((end - a) / 2f)); float d = (end - a) / n;
            for (int i = 0; i <= n; i++) b.Beam(P(x, h + 0.1f, g * (a + i * d)), P(x, h + 1.12f, g * (a + i * d)), 0.05f, 0.05f, Mat.SteelWhite, up: Vector3.UnitX, chamfer: 0f);
            foreach (float y in new[] { 0.42f, 0.76f, 1.1f }) b.Beam(P(x, h + y, g * a), P(x, h + y, g * end), y > 1f ? 0.06f : 0.035f, y > 1f ? 0.05f : 0.035f, y > 1f ? Mat.Stainless : Mat.SteelWhite, chamfer: 0f);
        }

        static void GateFurniture(MeshBuilder b, StationSpec s) { Furnish(b, s, Lower(s), Upper(s)); if (Past(s, out float z0, out float z1)) Furnish(b, s, z0, z1); }

        static void Furnish(MeshBuilder b, StationSpec s, float z0, float z1)
        {
            Recipe look = s.Look; float bay = Bays(s, z0, z1, out int bays), gate = GateAt(s); Vector2[] wing = CanopySection(s, b.Lod);
            foreach (Face f in Faces(s))
            {
                b.X = f.X; float inner = s.Edge + f.Half, open = Opening(s, f.Of); bool island = f.Of.Island;
                var at = new Spot { S = s, H = s.PlatformTop, Back = island ? inner - 0.02f : s.Outer - 0.30f, Number = (f.Of.Island ? s.Plan.Number(f.Track) : s.Plan.Number(f.Of)) };
                if (island) at.Soffit = x => GullY(s, f.Half, inner - x); else at.Soffit = x => SideCeiling(s, wing, x);
                if (island)
                {
                    if (look.Island.Length > 0) for (int i = 0; i < bays; i++) { string n = look.Island[i % look.Island.Length]; if (!UnderFree(s, f.Of, z0 + 1f + (i + 0.5f) * bay - 1.6f, z0 + 1f + (i + 0.5f) * bay + 1.6f)) continue; if (n != "none" && !(s.Head && n != "sign" && n != "clock" && z0 + 1f + (i + 0.5f) * bay > s.Z1 - 5f)) PutThing(b, s, f, at, inner, n, z0 + 1f + (i + 0.5f) * bay); }
                    continue;
                }
                // as beside a hall, but nearer to the middle: there are no stairs
                foreach (int g in new[] { -1, 1 })
                    for (float set = 0f; set < MathF.Max(-z0, z1); set += look.Every)
                        foreach (Recipe.Item item in look.Side)
                            foreach (float a in item.At)
                            {
                                float z = g * (set + a - 14f), room = RoomFor(look, item.Name); if (item.Name == "none" || z * g < 2f) continue;
                                if (item.Name == "name") { float column = z0 + 1f + MathF.Round((z - z0 - 1f) / bay) * bay; if (MathF.Abs(z - column) < 1.45f) z = column + 1.45f; }
                                if (z - room < z0 || z + room > z1 || open > 0f && item.Name != "sign" && item.Name != "clock" && MathF.Abs(z - gate) < open + room + 0.2f) continue;
                                if (UnderFree(s, f.Of, z - 1.5f, z + 1.5f)) PutThing(b, s, f, at, inner, item.Name, z);
                            }
            }
        }

        /// <summary>In the frame of the platform's face. "street": the ground at the foot of the steps, from the track.</summary>
        static void GateHouse(MeshBuilder b, StationSpec s, float street, float? place = null, bool slim = false, Ahead ahead = null)
        {
            float h = s.PlatformTop, o = s.Outer, w = o + (slim ? SlimDepth : GateDepth), c = place ?? GateAt(s), z0 = c - GateHalf, z1 = c + GateHalf, y = h + 2.78f, top = y + 0.20f, eave = ahead != null ? o + AheadAt(s, street) - 0.05f /* right up to the building behind it */ : w + (slim ? SlimEave : 1.5f), under = MathF.Min(street, 0f) - 0.6f, floor = h + 0.004f;
            bool classic = s.Dress.Classic != null;     // a pavilion of stone, see ClassicGate
            // floor and base
            b.Box(o - 0.02f, w + 0.05f, under, h, z0 - 0.05f, z1 + 0.05f, classic ? ClassicArt.Stone : Mat.Concrete, 0f, MeshBuilder.Skip.NegY | MeshBuilder.Skip.PosY);
            // the paving of the platform goes on in here, with its pattern (see Platform)
            b.UVOrigin = Q(s.Edge + 1.26f, 0f); b.Quad(P(o - 0.28f, floor, z0), P(w + 0.05f, floor, z0), P(w + 0.05f, floor, z1), P(o - 0.28f, floor, z1), Vector3.UnitY, Mat.Paver); b.UVOrigin = Vector2.Zero;
            if (classic) { ClassicGate(b, s, o, w, c, street, under, slim); GateStair(b, s, c, w, slim ? SlimLanding : GateLanding, street, under, ClassicArt.Bronze); return; }
            // glass on three sides, open to the platform and in the middle of the front
            foreach (int g in new[] { -1, 1 }) CurtainWall(b, true, c + g * GateHalf, o - 0.1f, w, floor, y, g, _ => false, true);
            CurtainWall(b, false, w, z0, z1, floor, y, 1, z => MathF.Abs(z - c) < GateSteps - 0.5f, true);
            if (s.Look.GateRoof != null) { KitGate(b, s, o, c, ahead != null ? (eave - o) / (GateDepth + 1.5f) : slim ? (SlimDepth + SlimEave) / (GateDepth + 1.5f) : 1f, ahead == null); foreach (int g in new[] { -1, 1 }) b.Beam(P(eave - 0.2f, street - 0.4f, c + g * (GateHalf - 0.2f)), P(eave - 0.2f, y, c + g * (GateHalf - 0.2f)), 0.12f, 0.12f, Mat.SteelWhite); }
            else GateTop(b, o, w, eave, y, c, street, slim);
            GateLine(b, o + (slim ? 0.35f : 1.35f), c, floor, y, GateHalf - 0.12f);
            if (!slim)
            {
                float x = o + 2.9f, z = z1 - 0.42f; b.Box(x - 0.44f, x + 0.44f, floor, floor + 1.75f, z - 0.30f, z + 0.30f, Mat.SteelWhite, 0.02f); b.SignFace(P(x, floor + 1.20f, z - 0.304f), P(0, 0, -1), 0.74f, 0.74f, TicketMachine);
            }
            GateStair(b, s, c, w, slim ? SlimLanding : GateLanding, street, under);
            if (s.Look.GateRoof != null || ahead != null) return;
            // the name, standing on the edge of the roof
            b.Box(eave - 0.16f, eave - 0.06f, top + 0.12f, top + 0.82f, c - 2.55f, c + 2.55f, Mat.SteelDark, 0.02f); b.NameFace(P(eave - 0.052f, top + 0.47f, c), Vector3.UnitX, 4.9f, 0.6125f, false);
            foreach (float z in new[] { c - 2f, c, c + 2f }) b.Box(eave - 0.14f, eave - 0.08f, top - 0.02f, top + 0.14f, z - 0.03f, z + 0.03f, Mat.SteelDark, 0f);
        }

        /// <summary>The usual roof of a gate house, at y, from its back at o out to eave; w: the wall with the way in.</summary>
        static void GateTop(MeshBuilder b, float o, float w, float eave, float y, float c, float street, bool slim, bool posts = true)
        {
            float z0 = c - GateHalf, z1 = c + GateHalf, top = y + 0.20f;
            // a flat roof, under the canopy's gutter and out over the steps
            b.UVOrigin = Q(o, z0); b.Quad(P(o - 0.05f, y, z0 - 0.4f), P(eave, y, z0 - 0.4f), P(eave, y, z1 + 0.4f), P(o - 0.05f, y, z1 + 0.4f), -Vector3.UnitY, Mat.Wood);
            b.SwapUV = true; b.Quad(P(o - 0.05f, top, z0 - 0.4f), P(eave, top, z0 - 0.4f), P(eave, top, z1 + 0.4f), P(o - 0.05f, top, z1 + 0.4f), Vector3.UnitY, Mat.RoofMetal); b.SwapUV = false; b.UVOrigin = Vector2.Zero;
            b.Box(o - 0.10f, o - 0.05f, y - 0.03f, top + 0.03f, z0 - 0.45f, z1 + 0.45f, Mat.SteelWhite, 0.01f); b.Box(eave, eave + 0.06f, y - 0.05f, top + 0.06f, z0 - 0.45f, z1 + 0.45f, Mat.SteelWhite, 0.012f);
            foreach (int g in new[] { -1, 1 }) { float e = c + g * (GateHalf + 0.4f); b.Box(o - 0.05f, eave, y - 0.05f, top + 0.06f, e, e + g * 0.06f, Mat.SteelWhite, 0.012f); if (posts) b.Beam(P(eave - 0.2f, street - 0.4f, c + g * (GateHalf - 0.2f)), P(eave - 0.2f, y, c + g * (GateHalf - 0.2f)), 0.12f, 0.12f, Mat.SteelWhite); }
            foreach (float x in slim ? new[] { o + 0.9f } : new[] { o + 1.35f, o + 2.95f, w + 0.75f }) b.Quad(P(x - 0.05f, y - 0.012f, z0 + 0.5f), P(x + 0.05f, y - 0.012f, z0 + 0.5f), P(x + 0.05f, y - 0.012f, z1 - 0.5f), P(x - 0.05f, y - 0.012f, z1 - 0.5f), -Vector3.UnitY, Mat.LedWhite);
            if (slim) b.LampRow(P(o + 0.9f, y - 0.12f, z0 + 1f), P(o + 0.9f, y - 0.12f, z1 - 1f), 3f, 0.8f); else
            { b.LampRow(P(o + 2f, y - 0.12f, z0 + 1f), P(o + 2f, y - 0.12f, z1 - 1f), 3f, 0.8f); b.LampRow(P(w + 0.75f, y - 0.12f, z0 + 1.5f), P(w + 0.75f, y - 0.12f, z1 - 1.5f), 3f, 0.7f); }
        }

        /// <summary>The gates in a line across the way at gx, with glass from them to the walls ("wall": from the middle of the opening, from which they stand "aside") and a sign hanging from y: people walk through the middle lane.</summary>
        static void GateLine(MeshBuilder b, float gx, float c, float floor, float y, float wall, float aside = 0f)
        {
            for (int i = 0; i < 4; i++)
            {
                float z = c + (i - 1.5f) * 0.95f; b.Box(gx - 0.80f, gx + 0.80f, floor, floor + 0.98f, z - 0.11f, z + 0.11f, Mat.Stainless, 0.03f); b.Box(gx - 0.75f, gx + 0.75f, floor + 0.98f, floor + 1.02f, z - 0.10f, z + 0.10f, Mat.SteelDark, 0.01f);
                foreach (int e in new[] { -1, 1 }) b.Quad(P(gx + e * 0.805f, floor + 0.55f, z - 0.05f), P(gx + e * 0.805f, floor + 0.55f, z + 0.05f), P(gx + e * 0.805f, floor + 0.65f, z + 0.05f), P(gx + e * 0.805f, floor + 0.65f, z - 0.05f), P(e, 0, 0), Mat.WhiteLine);
            }
            foreach (int j in new[] { -1, 1 }) Guard(b, P(gx, floor, c + j * 1.6f), P(gx, floor, c - aside + j * wall));
            b.Box(gx - 0.05f, gx + 0.05f, floor + 2.22f, floor + 2.62f, c - 0.82f, c + 0.82f, Mat.SteelDark, 0.01f); foreach (float z in new[] { c - 0.7f, c + 0.7f }) b.Cylinder(P(gx, floor + 2.62f, z), P(gx, y, z), 0.016f, Mat.SteelDark, -1, 6);
            b.SignFace(P(gx + 0.055f, floor + 2.42f, c), Vector3.UnitX, 1.56f, 0.39f, SignGates); b.SignFace(P(gx - 0.055f, floor + 2.42f, c), -Vector3.UnitX, 1.56f, 0.39f, SignExit);
        }

        /// <summary>A landing before the wall at w, and steps from it down to the street, solid down into the ground.</summary>
        static void GateStair(MeshBuilder b, StationSpec s, float c, float w, float landing, float street, float under, Mat rail = Mat.Stainless)
        {
            float h = s.PlatformTop; int n = Risers(s, street); float r = n == 0 ? 0f : (h - street) / n, x0 = w + 0.05f, x1 = w + landing;
            b.Box(x0, x1, under, h, c - GateSteps, c + GateSteps, Mat.StairTread, 0f, MeshBuilder.Skip.NegY);
            for (int i = 1; i < n; i++)
            {
                float a = x1 + (i - 1) * GateStep, e = a + GateStep, t = h - i * r; b.Box(a, e, under, t, c - GateSteps, c + GateSteps, Mat.StairTread, 0f, MeshBuilder.Skip.NegY);
                if (b.Lod < 2) b.Box(e - 0.045f, e + 0.004f, t - 0.035f, t + 0.004f, c - GateSteps + 0.02f, c + GateSteps - 0.02f, i == n - 1 ? Mat.WhiteLine : Mat.NosingDark, 0f);
            }
            if (n > 0)
            {
                if (b.Lod < 2) { b.Box(x1 - 0.045f, x1 + 0.004f, h - 0.035f, h + 0.004f, c - GateSteps + 0.02f, c + GateSteps - 0.02f, Mat.WhiteLine, 0f); b.Quad(P(x1 - 0.42f, h + 0.008f, c - GateSteps + 0.1f), P(x1 - 0.12f, h + 0.008f, c - GateSteps + 0.1f), P(x1 - 0.12f, h + 0.008f, c + GateSteps - 0.1f), P(x1 - 0.42f, h + 0.008f, c + GateSteps - 0.1f), Vector3.UnitY, Mat.Tactile); }
                float foot = x1 + (n - 1) * GateStep;
                foreach (float z in new[] { c - GateSteps + 0.08f, c + GateSteps - 0.08f })
                {
                    foreach (float up in new[] { 0.65f, 0.85f }) b.Tube(new[] { P(w + MathF.Min(0.2f, landing / 2f), h + up, z), P(x1, h + up, z), P(foot, street + up, z), P(foot + 0.3f, street + up, z) }, 0.019f, rail, 8);
                    foreach (var (x, base_) in new[] { (w + MathF.Min(0.25f, landing / 2f), h), (x1, h), (foot + 0.25f, street) }) b.Cylinder(P(x, base_ - 0.1f, z), P(x, base_ + 0.86f, z), 0.019f, rail, -1, 8);
                }
            }
        }
    }

    public sealed partial class Walkways
    {
        /// <summary>A gate section: from the square up the steps and through the gates onto the platform.</summary>
        void Gate(StationSpec s)
        {
            if (s.Under != null) { Under(s); return; }
            Layout plan = s.Plan; float c = ModernStation.GateAt(s), y = s.PlatformTop; if (s.Bridge != 0f) OverBridge(s); else Open(s);
            if (s.Shut) return;
            for (int i = 0; i < (Back ? 2 : 1); i++)
            {
                int side = i == 0 ? Front : -Front; Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0]; if (p.Island) throw new ArgumentException("no platform for this gate");
                bool house = ModernStation.HouseOn(s, side); float back = side > 0 ? p.X1 : p.X0, ground = side == Front ? s.Street : s.StreetBack, foot = ModernStation.GateFoot(s, ground, house), steps = foot - (ModernStation.GateFoot(s, y, house)); float low = ground;
                Vector3 X(float x, float h) => new Vector3(back + side * x, h, c);
                if (ModernStation.IsTurned(s, side)) { int on = Node(), wall = Node(); Vector3 gate = ToBuilding(_turned.At(s.Dress.Classic.GateEnd * s.Dress.Classic.Half, s.Dress.Classic.GateMid)); Ways.Add(new Way { A = M(X(-1.2f, y)), B = Vector3.Lerp(M(X(-1.2f, y)), gate, 1f / 3f), C = Vector3.Lerp(M(X(-1.2f, y)), gate, 2f / 3f), D = gate, From = on, To = wall }); ByTurned(s, side, wall, gate, steps, s.Lot && i == 0); continue; }
                if (house && s.Ahead != null) { foot = MathF.Max(foot, s.Plan.SquareX0 + ModernStation.OutOf(s) - side * back - 0.3f); /* not before the lot */ if (s.Dress.Classic != null) ThroughClassic(s, X, low, y, foot); else ThroughAhead(s, X, low, y, foot); } else { int from = Node(), top = Node(), bottom = Node();
                Link(from, top, X(-1.2f, y), X(foot - steps, y)); if (steps < 0.5f) Link(top, bottom, X(foot - steps, y), X(foot + 1.1f, low)); else { int end = Node(); Link(top, bottom, X(foot - steps, y), X(foot + 0.1f, low)); Link(bottom, end, X(foot + 0.1f, low), X(foot + 1.1f, low)); } }
                const float inset = 0.3f; float last = s.Plan.SquareX0 + (house ? ModernStation.OutOf(s) : 0f) + (s.Lot && i == 0 ? FullDepth /* the lot */ : _depth), x0 = back + side * (foot + inset), x1 = side * (last - inset), z0 = -LotWidth * 4f + inset, z1 = -z0;
                float G(float z) => ground + _line.Rise(c) - _line.Rise(z);
                // so far out of a curve everything along the track is longer; the lot is not
                if (house && s.Dress.Classic?.Grand == true) { float longer = Vector3.Distance(M(x1, low, z0), M(x1, low, z1)) / (z1 - z0); if (longer > 1f) { z0 /= longer; z1 /= longer; } }
                Squares.Add(new[] { M(x0, G(z0), z0), M(x0, G(z1), z1), M(x1, G(z1), z1), M(x1, G(z0), z0) });
                Vector3 pa = M(side * (last - 1.5f), G(3.5f), 3.5f), pd = M(side * last, G(3.5f), 3.5f);
                Paths.Add(new Ground { A = pa, B = Vector3.Lerp(pa, pd, 1f / 3f), C = Vector3.Lerp(pa, pd, 2f / 3f), D = pd, Level = s.Lot && i == 0 });
                if (s.Lot && i == 0) foreach (float z in new[] { 1f, -5f }) Doors.Add(At(side * (last - 1f), G(z), z, side));
            }
        }

        /// <summary>How deep the square has to be, counted from Layout.SquareX0, so that people have 2.4 m before the steps.</summary>
        public static float GateRoom(StationSpec s, int side, float street)
        {
            Layout plan = s.Plan; Layout.Platform p = side > 0 ? plan.Platforms[plan.Platforms.Length - 1] : plan.Platforms[0];
            if (ModernStation.IsTurned(s, side)) return FullDepth; bool house = ModernStation.HouseOn(s, side); return MathF.Abs(side > 0 ? p.X1 : p.X0) + ModernStation.GateFoot(s, street, house) + 2.4f - plan.SquareX0 - (house ? ModernStation.OutOf(s) : 0f);
        }
    }
}
