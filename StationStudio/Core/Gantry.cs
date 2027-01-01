using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// What holds the overhead wires over the inner ones of several tracks laid as one net. The game has masts at the sides of a net only, and each end of a wire goes to whatever
    /// is nearest that can hold it: without these the wires of the inner tracks hung together with those of the outer ones. A beam from mast to mast, like those of the stations.
    /// </summary>
    public sealed class Gantry
    {
        /// <summary>Heights over the rails, as the masts of the game have them: of the wire, of the one that carries it, and of a mast.</summary>
        public const float Wire = 5.985f, Carrier = 7.102f, Mast = 7.65f;
        /// <summary>From the outermost track to the beam's end, over a mast beyond ballast and one on a viaduct.</summary>
        private const float End = 2.98f;
        /// <summary>Between two tracks as far apart as this a post finds room; longer than Span the beam should not go without one.</summary>
        private const int Room = 60;
        private const float Span = 14f;

        /// <summary>Places of the tracks, from the middle of the outermost two.</summary>
        public readonly float[] Tracks;
        public readonly float[] Posts;
        private readonly string m_Gaps;

        /// <summary>The same without posts, for where tracks come together or a road goes across: a post would stand in the way there. Itself when it has none.</summary>
        public readonly Gantry Open;

        private Gantry(Gantry of) { Tracks = of.Tracks; Posts = Array.Empty<float>(); m_Gaps = of.m_Gaps + " open"; Open = this; }

        private Gantry(TrackKind kind)
        {
            Tracks = new float[kind.Count]; Tracks[0] = -kind.Width / 20f; for (int i = 1; i < Tracks.Length; i++) Tracks[i] = Tracks[i - 1] + kind.Gaps[i - 1] / 10f;
            m_Gaps = string.Join(" ", kind.Gaps.Select(g => g / 10 + "." + g % 10));
            var room = new List<float>(); for (int i = 1; i < Tracks.Length; i++) if (kind.Gaps[i - 1] >= Room) room.Add((Tracks[i - 1] + Tracks[i]) / 2f);
            // the fewest that leave nothing longer than Span, or else what leaves the least
            float best = float.MaxValue; Posts = Array.Empty<float>();
            for (int pick = 0; pick < 1 << room.Count; pick++)
            {
                float[] posts = room.Where((_, i) => (pick >> i & 1) != 0).ToArray(); float from = Tracks[0] - End, most = 0f;
                foreach (float x in posts.Append(-Tracks[0] + End)) { most = MathF.Max(most, x - from); from = x; }
                float cost = MathF.Max(0f, most - Span) * 1000f + posts.Length * 100f + most;
                if (cost < best - 0.001f) { best = cost; Posts = posts; }
            }
            Open = Posts.Length == 0 ? this : new Gantry(this);
        }

        /// <summary>Null where none is needed: the two masts hold the wires of two tracks, and the underground has none.</summary>
        public static Gantry For(TrackKind kind) => kind.Subway || kind.Count < 3 ? null : new Gantry(kind);

        /// <summary>What the game knows it by; the ways the trains go make no difference. A city knows it by this name, so it must never change.</summary>
        public string Name => "StationDisplay Wires " + m_Gaps;

        /// <summary>A number that is hardly ever the same for two of them with other gaps.</summary>
        private int Mark { get { int h = 17; foreach (float t in Tracks) h = unchecked(h * 31 + (int)MathF.Round((t - Tracks[0]) * 10f)); return h & 0x7fffffff; } }

        /// <summary>
        /// The game has only one of two whose places by this are less than a metre apart. So there is one where two nets with the same gaps meet, and both where the gaps differ,
        /// or where they are not the same from both sides and the nets were laid towards one another.
        /// </summary>
        public Vector3 Place => new Vector3(Tracks.Select((t, i) => MathF.Abs(t + Tracks[Tracks.Length - 1 - i])).Max() > 0.05f ? 1f : 0f, 8f + 1.5f * (Mark % 400), 0f);

        public IEnumerable<float> Inner => Tracks.Skip(1).Take(Tracks.Length - 2);

        /// <summary>The middle of the tracks at the height of the rails is zero, the tracks go along z.</summary>
        public Mesh Build(int lod)
        {
            // thin as it all is, a builder for a coarse level would leave most of it out
            var b = new MeshBuilder(new Alignment()); const Mat steel = Mat.SteelDark; Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            // Where nets with other gaps meet, two of these can stand in the same place: no face of one should lie in one of the other.
            float more = 0.003f * ((Tracks.Length - 3) * 3 + Mark % 3), low = Mast + 0.05f + more, high = low + 0.46f + more, x0 = Tracks[0] - End - more, x1 = -x0, wide = 0.12f + 2f * more;
            foreach (float x in Posts)
            {
                b.Beam(P(x, -0.45f, 0f), P(x, high, 0f), 0.26f, 0.26f, steel, 0.20f, 0.20f, chamfer: lod == 0 ? 0.02f : 0f);
                if (lod == 0) b.Box(x - 0.32f, x + 0.32f, -0.45f, 0.10f, -0.32f, 0.32f, Mat.Concrete, 0.03f);
            }
            if (lod == 2) b.Beam(P(x0, (low + high) / 2f, 0f), P(x1, (low + high) / 2f, 0f), 0.30f, wide, steel, chamfer: 0f);
            else
            {
                foreach (float y in new[] { low, high }) b.Beam(P(x0, y, 0f), P(x1, y, 0f), wide, 0.10f, steel, chamfer: lod == 0 ? 0.01f : 0f);
                int panels = Math.Max(2, 2 * (int)MathF.Round((x1 - x0) / 2f)); float d = (x1 - x0) / panels;
                for (int k = 0; k < panels; k++) b.Beam(P(x0 + k * d, k % 2 == 0 ? low : high, 0f), P(x0 + (k + 1) * d, k % 2 == 0 ? high : low, 0f), 0.06f, 0.06f, steel, caps: false, chamfer: 0f);
                foreach (float x in new[] { x0 + 0.05f, x1 - 0.05f }) b.Beam(P(x, low, 0f), P(x, high, 0f), 0.08f, 0.08f, steel, caps: false, chamfer: 0f);
            }
            foreach (float t in Inner)
            {
                int side = t > 0f ? -1 : 1;
                if (lod == 2) { b.Cylinder(P(t, low, 0f), P(t, Wire, 0f), 0.04f, steel, 0.04f, 4, false); continue; }
                // an insulator, the arm down to the wire, and a stay against the sway
                b.Cylinder(P(t, low, 0f), P(t, low - 0.10f, 0f), 0.045f, steel, 0.045f, 8);
                b.Cylinder(P(t, low - 0.10f, 0f), P(t, low - 0.42f, 0f), 0.065f, steel, 0.065f, lod == 0 ? 10 : 6);
                b.Cylinder(P(t, low - 0.42f, 0f), P(t, Wire, 0f), 0.028f, Mat.Alu, 0.028f, lod == 0 ? 8 : 4);
                b.Cylinder(P(t + side * 0.95f, low, 0f), P(t + side * 0.02f, Wire + 0.42f, 0f), 0.022f, Mat.Alu, 0.022f, lod == 0 ? 8 : 4);
                if (lod == 0) { b.Box(t - 0.03f, t + 0.03f, Wire - 0.01f, Wire + 0.06f, -0.12f, 0.12f, steel); b.Box(t - 0.03f, t + 0.03f, Carrier - 0.03f, Carrier + 0.04f, -0.08f, 0.08f, steel); }
            }
            return b.Mesh;
        }
    }
}
