using System.Collections.Generic;
using Game.Simulation;
using StationStudio;
using Unity.Collections;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;

namespace StationDisplayProto
{
    // What the stone of an elevated classic station may stand on: whole piers, legs under the platforms only, or nothing where a road or a track is.
    public partial class StationToolSystem
    {
        /// <summary>A road, track or path that may be in the way of the stone at some place, looked up once.</summary>
        private struct Passing { public Colossal.Mathematics.Bezier4x3 Line; public float Half; public bool Track; }

        private const float StoneRoom = 0.35f;      // from the stone to a road

        /// <summary>Those that come nearer than this to a place.</summary>
        private static List<Passing> Near(List<(Colossal.Mathematics.Bezier4x3 Line, float Half, bool Track)> ways, float3 middle, float around)
        {
            var r = new List<Passing>();
            foreach (var w in ways) if (Site.Under(w.Line, w.Half + around, middle, out _)) r.Add(new Passing { Line = w.Line, Half = w.Half, Track = w.Track });
            return r;
        }

        /// <summary>The same as Feet for the piers of a classic station, see ModernStation.Masonry: the heights have Footings in them.</summary>
        private float[] StoneFeet(Alignment line, Layout plan, float from, float to, Posts posts, bool bare, bool ends, bool raised, ref TerrainHeightData heights)
        {
            Posts kind = posts ?? Posts.Usual;
            var spec = new StationSpec { From = from, To = to, Extra = m_Site.Extra, Bare = bare, HighEnd = ends, Raised = raised, Plan = plan, Dress = new Dress { Posts = posts, Classic = m_Classic } };
            float[] rows = Viaduct.Rows(spec), at = ModernStation.PierPlaces(spec, rows), r = new float[rows.Length];
            var footing = new Footings[rows.Length];
            (float left, float right) = ModernStation.StoneSides(plan);
            float half = ModernStation.PierThick(kind) / 2f, wide = right - left, middle = (left + right) / 2f, more = kind.More, beside = ModernStation.FootOut(kind) - 0.2f, legs = math.max(kind.Along + 0.10f, half * 0.62f);
            List<(Colossal.Mathematics.Bezier4x3 Line, float Half, bool Track)> ways = m_Site.Streets(line, math.max(-left, right) + 3f, math.max(math.abs(from), math.abs(to)) + 2f);
            float3 Place(float x, float z, ref TerrainHeightData h) { float3 q = F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z)))); q.y = TerrainUtils.SampleHeight(ref h, q); return q; }
            // from the ground up to the platforms: on a road or track, or through a raised one
            bool Taken(List<Passing> near, float3 foot, float z, float around)
            {
                float under = line.Origin.Y + line.Rise(z) + Viaduct.Under - 0.3f;
                foreach (Passing w in near) if (Site.Under(w.Line, w.Half + around, foot, out float y) && y > foot.y - Site.UnderTrack && y < math.max(under, foot.y + 1f)) return true;
                return false;
            }
            int across = math.clamp((int)math.ceil(wide / 1.6f), 4, 28);
            for (int i = 0; i < rows.Length; i++)
            {
                List<Passing> near = Near(ways, Place(middle, at[i], ref heights), wide / 2f + 4f);
                // the columns themselves: without all of them nothing stands in this row
                var feet = new List<float3>();
                foreach (Layout.Platform p in plan.Platforms) feet.Add(Place(Crossing.ColumnX(p, posts), rows[i], ref heights));
                var taken = new bool[feet.Count];
                for (int k = 0; k < taken.Length; k++) taken[k] = Taken(near, feet[k], rows[i], math.max(0.6f + more, legs + 0.25f));
                KeepOff(feet, taken, line, math.max(more, legs + 0.2f - Crossing.Beside));      // the legs are thicker than usual columns
                if (System.Array.IndexOf(taken, true) >= 0) { r[i] = float.NaN; continue; }
                float low = float.MaxValue;
                foreach (float3 p in feet) low = math.min(low, p.y);
                // and the whole pier
                var wall = new List<float3>();
                for (int k = 0; k <= across; k++) foreach (float d in new[] { -half, half }) wall.Add(Place(left + wide * k / across, at[i] + d, ref heights));
                foreach (float x in new[] { left - beside, right + beside }) foreach (float d in new[] { -half * 0.6f, half * 0.6f }) wall.Add(Place(x, at[i] + d, ref heights));
                var shut = new bool[wall.Count];
                bool free = true;
                for (int k = 0; k < shut.Length && free; k++) free = !Taken(near, wall[k], at[i], StoneRoom);
                if (free) { KeepOff(wall, shut, line, StoneRoom); free = System.Array.IndexOf(shut, true) < 0; }
                if (free) foreach (float3 p in wall) low = math.min(low, p.y);
                else footing[i] = Footings.Legs;
                r[i] = low - line.Origin.Y;
            }
            // what passes between two piers has to fit under the arch: cars, trains and, over the middle of a track, its wires; and a hill must not reach up to it
            for (int i = 0; i + 1 < rows.Length; i++)
            {
                if (float.IsNaN(r[i]) || float.IsNaN(r[i + 1]) || ((footing[i] | footing[i + 1]) & Footings.Legs) != 0 || !bare && !raised && rows[i] < 0f && rows[i + 1] > 0f) continue;
                float a = at[i] + half, c = at[i + 1] - half, clear = ModernStation.ArchTop - math.max(r[i] - line.Rise(at[i]), r[i + 1] - line.Rise(at[i + 1]));
                List<Passing> near = Near(ways, Place(middle, (a + c) / 2f, ref heights), math.length(new float2(wide, c - a)) / 2f + 1f);
                bool free = true;
                for (float z = a + 1f; z < c - 0.5f && free; z += 2f)
                {
                    float arch = line.Origin.Y + line.Rise(z) + Viaduct.Under - ModernStation.VaultHangs(a, c, clear, z);
                    foreach (float x in new[] { left, middle, right }) if (Place(x, z, ref heights).y > arch - 0.5f) free = false;
                }
                if (!free) { footing[i] |= Footings.Flat; continue; }
                if (near.Count == 0) continue;
                for (float z = a + 0.1f; z < c && free; z += 1f)
                {
                    float arch = line.Origin.Y + line.Rise(z) + Viaduct.Under - ModernStation.VaultHangs(a, c, clear, z);
                    for (int k = 0; k <= across && free; k++)
                    {
                        float3 q = Place(left + wide * k / across, z, ref heights);
                        foreach (Passing w in near)
                        {
                            if (!Site.Under(w.Line, math.max(w.Half - (w.Track ? 0f : 1f), 0.5f), q, out float y) || y < q.y - Site.UnderTrack || y > line.Origin.Y + line.Rise(z) + Viaduct.Under) continue;
                            if (arch < y + (w.Track ? 4.8f : 3.9f) || w.Track && arch < y + 6.3f && Site.Under(w.Line, math.max(w.Half - 1.6f, 0.5f), q, out _)) { free = false; break; }
                        }
                    }
                }
                if (!free) footing[i] |= Footings.Flat;
            }
            for (int i = 0; i < r.Length; i++) r[i] = StationSpec.With(r[i], footing[i]);
            return r;
        }

        /// <summary>The same over a road, see ModernStation.Trestle: under the platforms' edges where nothing is, else beside the road or on its pavement, as far out as the columns of the hall.</summary>
        private float[] StrideFeet(Alignment line, Layout plan, float floor, float from, float to, Over over, bool back, int front, bool ends, ref TerrainHeightData heights)
        {
            float[] rows = Viaduct.Rows(new StationSpec { From = from, To = to, Extra = m_Site.Extra, HighEnd = ends, Dress = new Dress() }), near = new float[rows.Length], wide = new float[rows.Length];
            var legs = new bool[rows.Length];
            (float left, float right) = ModernStation.StrideSides(plan, 0.5f);
            float farthest = math.max(math.abs(from), math.abs(to)) + 2f, street = line.Origin.Y + over.Street, foot = Over.FootZ(floor - line.Origin.Y, over.Street);
            List<(Colossal.Mathematics.Bezier4x3 Line, float Half, bool Track)> ways = m_Site.Streets(line, math.max(math.max(-left, right), math.max(over.Left, over.Right)) + 4f, farthest);
            Site.Pavements pavements = (over.OnWalk(1) || over.OnWalk(-1)) && Working.Unseen != null ? m_Site.PavementsOf(line, Over.Widest + 10f, farthest, street) : null;
            float3 Place(float x, float z, ref TerrainHeightData h) { float3 q = F(StationShape.ToMap(line, line.Map(new V3(x, 0f, z)))); q.y = TerrainUtils.SampleHeight(ref h, q); return q; }
            bool Free(float3 q, float z, float around, bool walk)
            {
                float under = line.Origin.Y + line.Rise(z) + Viaduct.Under - 0.3f;
                // on a pavement the road itself is there; only what goes over it counts
                foreach (var w in ways) if (Site.Under(w.Line, w.Half + around, q, out float y) && y > (walk && !w.Track ? q.y + Site.UnderTrack : q.y - Site.UnderTrack) && y < under) return false;
                var at = new List<float3> { q };
                var taken = new bool[1];
                KeepOff(at, taken, line, around);
                return !taken[0];
            }
            // the height of the ground for a column there; not a number = it cannot stand there
            float Edge(float x, float z, ref TerrainHeightData h)
            {
                int side = x > 0f ? 1 : -1;
                float u = math.abs(x);
                bool stair = z > foot + 1f && z < Over.Begin - 1f;
                if ((side == front || back) && z > foot - 7.5f && z < Over.LiftEnd + 1f && u + ModernStation.StrideMost > over.Reach(side) + (over.OnWalk(side) ? 0.45f : stair ? Over.Stair0 : Over.Lot)) return float.NaN;      // the stair, its lift or the square before it
                float3 q = Place(x, z, ref h);
                return Free(q, z, ModernStation.StrideMost + StoneRoom, false) && !m_Site.Built(new List<float3> { q }) ? q.y : float.NaN;
            }
            float Beside(int side, float z, ref TerrainHeightData h)
            {
                float x = over.Reach(side);
                if (!over.OnWalk(side)) return Edge(side * x, z, ref h);
                if (pavements == null) return float.NaN;
                float best = float.NaN;
                foreach (Site.Pavement p in pavements.At(side, z)) if (x > p.Inner + 0.35f && x < p.Outer - 0.55f && math.abs(p.Height - street - line.Rise(z)) < 4f) best = p.Height;
                if (float.IsNaN(best)) return best;
                if ((side == front || back) && (z > foot - 0.5f && z < Over.Begin + 0.5f && ModernStation.KerbMost > over.StairIn(side) - x || math.abs(z - Over.LiftZ) < 1.8f && ModernStation.KerbMost > over.LiftX(side, plan) - 1.15f - x)) return float.NaN;
                float3 q = Place(side * x, z, ref h);
                q.y = best;
                return Free(q, z, ModernStation.KerbMost, true) ? best : float.NaN;
            }
            int n = 0, m = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                float z = rows[i];
                float l = Edge(left, z, ref heights), e = float.IsNaN(l) ? l : Edge(right, z, ref heights);
                near[i] = float.IsNaN(e) ? e : math.min(l, e);
                float a = Beside(-1, z, ref heights), c = Beside(1, z, ref heights);
                wide[i] = math.abs(a - c) < 3f ? math.min(a, c) : float.NaN;
                if (!float.IsNaN(near[i])) { n++; foreach (Layout.Platform p in plan.Platforms) if (p.Island && !legs[i]) { float3 q = Place(p.Middle, z, ref heights); legs[i] = !Free(q, z, ModernStation.StrideMost + StoneRoom, false); if (!legs[i]) near[i] = math.min(near[i], q.y); } }
                if (!float.IsNaN(wide[i])) m++;
            }
            bool outside = m > n;
            var r = new float[rows.Length];
            for (int i = 0; i < r.Length; i++)
            {
                bool w = float.IsNaN(near[i]) || outside && !float.IsNaN(wide[i]);
                r[i] = StationSpec.With((w ? wide[i] : near[i]) - line.Origin.Y, w ? Footings.Wide : legs[i] ? Footings.Legs : Footings.None);
            }
            return r;
        }
    }
}
