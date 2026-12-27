using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    public static partial class ModernStation
    {
        /// <summary>What the models of the sample go by, for its JSON.</summary>
        public const float SampleBay = 8f, SampleIsland = 8f, SampleHall = 6f, SampleHead = 5f;
        public static float SampleSide => new StationSpec().PlatformWidth;

        /// <summary>
        /// The usual look cut into the models a plugin brings (see Kit): a sample to begin with. In the frames of the guide: x across, y up, z along;
        /// metres. What people walk on, glass walls, stairs and signs are not here: those a station builds itself.
        /// </summary>
        public static Dictionary<string, Mesh> Sample(int lod)
        {
            var r = new Dictionary<string, Mesh>(); var s = new StationSpec(); float h = s.PlatformTop; const float run = SampleBay + 1f; float[] at = { -SampleBay, 0f, SampleBay };
            Mesh Build(Action<MeshBuilder> of) { var b = new MeshBuilder(new Alignment(), lod); of(b); return b.Mesh; }

            // over the platforms: the bay in the middle of three. A column is what stays near its middle; its arms belong to the roof, they get longer with it
            void Canopy(string name, Mesh all, Vector3 to, float column)
            {
                bool Post(Vector3 p) => MathF.Abs(p.X - column) <= 0.35f && MathF.Abs(p.Z) <= 0.45f; bool Part(Vector3 p) { foreach (float z in at) if (MathF.Abs(p.Z - z) <= 0.45f) return true; return false; }
                r[name + "-column"] = Pick(all, (a, b, c) => Post(a.P) && Post(b.P) && Post(c.P), to);
                r[name + "-roof"] = Within(Pick(all, (a, b, c) => !(Post(a.P) && Post(b.P) && Post(c.P)), to), 2, SampleBay / 2f);
                Mesh end = Pick(all, (a, b, c) => MathF.Min(a.N.Z, MathF.Min(b.N.Z, c.N.Z)) > 0.9f && MathF.Min(a.P.Z, MathF.Min(b.P.Z, c.P.Z)) > run - 0.06f && !Part(a.P), to);
                for (int i = 0; i < end.V.Count; i++) { Vtx v = end.V[i]; v.P.Z = 0f; end.V[i] = v; } r[name + "-end"] = end;
            }
            Canopy("side", Build(b => CanopyRun(b, s, -run, run, at, 0f, new List<(float, float)> { (-20f, 20f) })), new Vector3(-s.Edge, -h, 0f), s.Outer - 1.55f);
            Canopy("island", Build(b => IslandCanopy(b, s, SampleIsland / 2f, -run, run, at)), new Vector3(0f, -h, 0f), 0f);

            // the buildings: a piece out of a wide roof, and what closes it at the side
            void Row(string name, Mesh all, float length, float edge)
            {
                r[name + "-roof"] = Within(all, 0, length / 2f); Mesh end = Pick(all, (a, b, c) => MathF.Min(a.N.X, MathF.Min(b.N.X, c.N.X)) > 0.9f && MathF.Min(a.P.X, MathF.Min(b.P.X, c.P.X)) > edge - 0.001f, default);
                for (int i = 0; i < end.V.Count; i++) { Vtx v = end.V[i]; v.P.X = 0f; end.V[i] = v; } r[name + "-end"] = end;
            }
            const float X = 6.1f /* ribs at -1.5 and 1.5 */; Row("hall", Build(b => BigRoof(b, s, X, 7.5f, 3.35f, 3.2f)), SampleHall, X + 2.2f);
            Row("terminus", Build(b => HeadWave(b, 10f, HeadDeep, HeadHigh)), SampleHead, 11.3f);
            r["gate-roof"] = Build(b =>
            {
                float eave = GateDepth + 1.5f, y = 2.78f, top = y + 0.20f; GateTop(b, 0f, GateDepth, eave, y, 0f, 0f, false, false);
                foreach (float z in new[] { -2f, 0f, 2f }) b.Box(eave - 0.14f, eave - 0.08f, top - 0.02f, top + 0.14f, z - 0.03f, z + 0.03f, Mat.SteelDark, 0f);
            });

            // things on the platforms
            r["bench"] = Build(b => Bench(b, -0.42f, 0f, 0f, 4)); r["bins"] = Build(b => Bins(b, -0.3f, 0f, 0f));
            return r;
        }

        static Mesh Pick(Mesh m, Func<Vtx, Vtx, Vtx, bool> want, Vector3 to)
        {
            var r = new Mesh(); for (int t = 0; t < m.M.Count; t++)
            {
                Vtx a = m.V[t * 3], b = m.V[t * 3 + 1], c = m.V[t * 3 + 2]; if (!want(a, b, c)) continue; a.P += to; b.P += to; c.P += to; r.V.Add(a); r.V.Add(b); r.V.Add(c); r.M.Add(m.M[t]);
            }
            return r;
        }

        /// <summary>What is from -half to half along an axis (0 = x, 2 = z); the rest is cut off.</summary>
        static Mesh Within(Mesh m, int axis, float half)
        {
            var r = new Mesh(); float G(Vector3 v) => axis == 0 ? v.X : v.Z;
            List<Vtx> Cut(List<Vtx> p, float side)
            {
                var o = new List<Vtx>(); for (int i = 0; i < p.Count; i++)
                {
                    Vtx u = p[i], v = p[(i + 1) % p.Count]; float a = half - side * G(u.P), b = half - side * G(v.P); if (a >= 0f) o.Add(u); if (a * b >= 0f) continue;
                    float f = a / (a - b); var c = new Vtx { P = Vector3.Lerp(u.P, v.P, f), N = Vector3.Normalize(Vector3.Lerp(u.N, v.N, f)), UV = Vector2.Lerp(u.UV, v.UV, f) }; if (axis == 0) c.P.X = side * half; else c.P.Z = side * half; o.Add(c);
                }
                return o;
            }
            for (int t = 0; t < m.M.Count; t++)
            {
                var p = Cut(Cut(new List<Vtx> { m.V[t * 3], m.V[t * 3 + 1], m.V[t * 3 + 2] }, 1f), -1f);
                for (int i = 1; i + 1 < p.Count; i++) { if (Vector3.Cross(p[i].P - p[0].P, p[i + 1].P - p[0].P).LengthSquared() < 1e-12f) continue; r.V.Add(p[0]); r.V.Add(p[i]); r.V.Add(p[i + 1]); r.M.Add(m.M[t]); }
            }
            return r;
        }
    }
}
