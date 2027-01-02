using System;
using System.Numerics;

namespace StationStudio
{
    /// <summary>Puts the models of a plugin into a station: roofs over the platforms and things on them.</summary>
    public static partial class ModernStation
    {
        /// <summary>A roof out of a plugin over a platform, from z0 to z1. middle: x of what is 0 in the model; at: the columns when they are not evenly spread.</summary>
        static void KitRun(MeshBuilder b, StationSpec s, CanopyKit k, float middle, float width, float z0, float z1, float[] at)
        {
            float bay = Bays(s, z0, z1, out int bays), h = s.PlatformTop, half = k.Length / 2f; if (at == null) { at = new float[bays + 1]; for (int i = 0; i <= bays; i++) at[i] = z0 + 1f + i * bay; }
            bool parting = k.Island && s.Plan.Spread != null; Glb near = k.RoofFor(0, width, parting), roof = b.Lod == 0 ? near : k.RoofFor(b.Lod, width, parting), column = k.Column?.Lods[b.Lod], end = k.End?.Lods[b.Lod]; bool even = b.Even;
            for (int i = 0; i < at.Length; i++)
            {
                float c = at[i]; Span(at, i, z0, z1, half, out float lo, out float hi, out float down, out float up);
                b.Model(roof, (ref Vector3 p, ref Vector3 n) => { float w = p.Z < 0f ? down : up; float x = k.Across(p.X, width, out float wide); p = new Vector3(middle + x, h + p.Y, c + p.Z * w); n = Vector3.Normalize(new Vector3(n.X / wide, n.Y, n.Z / w)); }, lo, hi);
                foreach (Lamp l in near.Lamps) { float z = c + l.P.Z * (l.P.Z < 0f ? down : up); if (z > lo && z < hi) b.Lamp(P(middle + k.Across(l.P.X, width, out _), h + l.P.Y, z), l.Power); }
                if (column == null) continue; float to = k.Island ? middle : middle + width - k.Width;      // on a side platform it stands where it does from the back
                b.Hold(P(to, 0f, c)); b.Model(column, (ref Vector3 p, ref Vector3 n) => p = new Vector3(to + p.X, h + p.Y, c + p.Z)); b.Release();
            }
            if (end == null) return; b.Even = even;
            foreach (int g in new[] { -1, 1 })
            {
                float z = g < 0 ? z0 : z1; if (g < 0 ? s.From != null && z0 < s.From + 0.6f : s.To != null && z1 > s.To - 0.6f) continue;      // the next hall's part goes on from here
                b.Model(end, (ref Vector3 p, ref Vector3 n) => { p = new Vector3(middle + k.Across(p.X, width, out float wide), h + p.Y, z + g * p.Z); n = Vector3.Normalize(new Vector3(n.X / wide, n.Y, n.Z * g)); });
            }
        }

        /// <summary>The roof of a building out of a plugin: bays side by side across the tracks, from -half to half. y: the height that is 0 in the model.</summary>
        static void KitRow(MeshBuilder b, CanopyKit k, float half, float y, float width)
        {
            half += k.Over; int n = Math.Max(1, (int)MathF.Round(2f * half / k.Length)); float wide = 2f * half / n, w = wide / k.Length; Glb near = b.A.Strays ? k.RoofParting(0) : k.Roof.Lods[0], roof = b.A.Strays ? k.RoofParting(b.Lod) : k.Roof.Lods[b.Lod], end = k.End?.Lods[b.Lod];
            for (int i = 0; i < n; i++)
            {
                float c = -half + (i + 0.5f) * wide;
                b.Model(roof, (ref Vector3 p, ref Vector3 m) => { p = new Vector3(c + p.X * w, y + p.Y, k.Across(p.Z, width, out float s)); m = Vector3.Normalize(new Vector3(m.X / w, m.Y, m.Z / s)); });
                var lamps = near.Lamps; int parts = Math.Max(1, (int)MathF.Round(width / k.Width)); if (parts == 1 || lamps.Count == 0) { foreach (Lamp l in lamps) b.Lamp(P(c + l.P.X * w, y + l.P.Y, k.Across(l.P.Z, width, out _)), l.Power, true); continue; }
                // much longer than its model: more lamps, evenly along it, low enough to be under the ceiling everywhere
                float all = 0f, low = float.MaxValue; foreach (Lamp l in lamps) { all += l.Power; low = MathF.Min(low, l.P.Y); } for (int j = 0; j < 2 * parts; j++) b.Lamp(P(c, y + low - 0.3f, (j + 0.5f - parts) * width / (2f * parts)), MathF.Max(0.5f, MathF.Min(1.5f, all / 2f)), true);
            }
            if (end != null) foreach (int g in new[] { -1, 1 }) b.Model(end, (ref Vector3 p, ref Vector3 m) => { p = new Vector3(g * (half + p.X), y + p.Y, k.Across(p.Z, width, out float s)); m = Vector3.Normalize(new Vector3(g * m.X, m.Y, m.Z / s)); });
        }

        /// <summary>The roof of a gate house, and its name where the plugin wants it. o: the back of the platform; c: the middle along it.</summary>
        static void KitGate(MeshBuilder b, StationSpec s, float o, float c, float deep = 1f, bool name = true)
        {
            Recipe look = s.Look; float h = s.PlatformTop; Glb g = look.GateRoof.Lods[b.Lod]; b.Model(g, (ref Vector3 p, ref Vector3 n) => p = new Vector3(o + p.X * deep, h + p.Y, c + p.Z));
            foreach (Lamp l in look.GateRoof.Lods[0].Lamps) b.Lamp(P(o + l.P.X * deep, h + l.P.Y, c + l.P.Z), l.Power);
            if (!name) return; float x = o + look.GateName.X * deep, y = h + look.GateName.Y; b.Box(x - 0.10f, x, y - 0.35f, y + 0.35f, c - 2.55f, c + 2.55f, Mat.SteelDark, 0.02f); b.NameFace(P(x + 0.008f, y, c), Vector3.UnitX, 4.9f, 0.6125f, false);
        }

        /// <summary>Where a post for the overhead wires stands: on the roof, or on the platform where there is none.</summary>
        static float PostFoot(StationSpec s, bool island, float x, float width)
        {
            CanopyKit k = island ? s.Look.IslandRoof : s.Look.SideRoof; if (k == null) return s.PlatformTop + (Leaves(s) ? LeafDeck + LeafThick : 2.98f + 0.22f); float y = k.Top(x, width); return float.IsNaN(y) ? s.PlatformTop + 0.1f : s.PlatformTop + y;
        }

        /// <summary>The ceiling over a side platform.</summary>
        static float SideCeiling(StationSpec s, Vector2[] wing, float x, float z = float.NaN)
        {
            CanopyKit k = s.Look.SideRoof; if (s.Dress.Roof || k == null && Leaves(s)) return s.PlatformTop + BoomY; if (k == null) return SoffitY(wing, wing.Length / 2, x);
            float y = k.Under(x - s.Edge, s.Outer - s.Edge, InBay(s, k, z)); return s.PlatformTop + (float.IsNaN(y) ? 3.4f : y);
        }

        /// <summary>Where a place along the station is in the bay of the roof over it, as in the model; the same bays as in KitRun.</summary>
        static float InBay(StationSpec s, CanopyKit k, float z)
        {
            if (float.IsNaN(z)) return 0f; RoofRun(s, z, out float z0, out float z1, out float[] at);
            int n = 0; for (int i = 1; i < at.Length; i++) if (MathF.Abs(z - at[i]) < MathF.Abs(z - at[n])) n = i;
            Span(at, n, z0, z1, k.Length / 2f, out _, out _, out float down, out float up); float d = z - at[n]; return d / (d < 0f ? down : up);
        }

        /// <summary>The roof there would be at this place along the station over a platform that is wide enough everywhere: from where to where, and its columns.</summary>
        static void RoofRun(StationSpec s, float z, out float z0, out float z1, out float[] at)
        {
            at = null;
            if (s.Head || s.Gate) { z0 = Lower(s); z1 = Upper(s); if ((z < z0 || z > z1) && Past(s, out float p0, out float p1)) { z0 = p0; z1 = p1; } } else if (s.Elevated) { z0 = s.Roof0; z1 = s.Roof1; at = new Viaduct(s).Columns(z0, z1, s.Bay); }
            else { int dir = z < 0f ? -1 : 1; float a = dir * (StairReach(s) - 0.9f), b = dir * s.Roof(dir, LeastSide(s) - 1f); z0 = MathF.Min(a, b); z1 = MathF.Max(a, b); }
            float bay = Bays(s, z0, z1, out int bays); if (at == null) { at = new float[bays + 1]; for (int i = 0; i <= bays; i++) at[i] = z0 + 1f + i * bay; }
        }

        /// <summary>The bay around a column: from where to where, and how much longer than its model either half is. Between two columns the halves meet; at the ends the bay is cut off, or made longer when it does not reach.</summary>
        static void Span(float[] at, int i, float z0, float z1, float half, out float lo, out float hi, out float down, out float up)
        {
            float c = at[i], next = at.Length < 2 ? half : (i > 0 ? c - at[i - 1] : at[1] - c) / 2f, after = at.Length < 2 ? half : (i + 1 < at.Length ? at[i + 1] - c : c - at[i - 1]) / 2f;
            lo = i > 0 ? c - next : z0; hi = i + 1 < at.Length ? c + after : z1; down = MathF.Max(c - lo, next) / half; up = MathF.Max(hi - c, after) / half;
        }

        static Thing OwnThing(Model3 m) => (b, a, z) =>
        {
            Glb g = m.Lods[b.Lod]; if (g != null) b.Model(g, (ref Vector3 p, ref Vector3 n) => p = new Vector3(a.Back + p.X, a.H + p.Y, z + p.Z));
            foreach (Lamp l in m.Lods[0].Lamps) b.Lamp(P(a.Back + l.P.X, a.H + l.P.Y, z + l.P.Z), l.Power);
        };

        static Thing ThingOf(Recipe look, string n) => look.Things != null && look.Things.TryGetValue(n, out Model3 m) ? OwnThing(m) : s_Things[n];

        /// <summary>From its middle to either side along the platform, with some room.</summary>
        static float RoomFor(Recipe look, string n) => look.Things != null && look.Things.TryGetValue(n, out Model3 m) ? MathF.Max(-m.Lods[0].Min.Z, m.Lods[0].Max.Z) + 0.1f : n == "posters" ? 1.75f : 1.2f;
    }
}
