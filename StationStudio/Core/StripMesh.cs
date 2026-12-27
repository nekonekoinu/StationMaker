using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The bed between two tracks of a net. The game bends the pieces of a net but does not stretch them, so a strip of any width needs meshes of its own:
    /// they are made from the game's pieces for the bed of a track, which are 4 m wide.
    /// </summary>
    public sealed class StripMesh
    {
        public const float Piece = 4f;

        public Vector3[] P, N;
        public Vector4[] T;
        public Vector2[] UV;
        public int[] Index;

        /// <summary>"middle": the game's piece for the middle of a branch, whose rows of points meet in the middle; it is used there once, with ordinary ones beside it. Null = the same everywhere.</summary>
        public static StripMesh Widen(StripMesh piece, StripMesh middle, float width)
        {
            int count = TrackKind.PiecesOf((int)MathF.Round(width * 10f)); float each = width / count, by = each / Piece;
            var p = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var uv = new List<Vector2>(); var ix = new List<int>();
            for (int k = 0; k < count; k++)
            {
                StripMesh m = middle != null && k == count / 2 ? middle : piece; float at = (k - (count - 1) / 2f) * each; int first = p.Count;
                foreach (Vector3 v in m.P) p.Add(new Vector3(v.X * by + at, v.Y, v.Z));
                n.AddRange(m.N); t.AddRange(m.T); uv.AddRange(m.UV); foreach (int i in m.Index) ix.Add(first + i);
            }
            return new StripMesh { P = p.ToArray(), N = n.ToArray(), T = t.ToArray(), UV = uv.ToArray(), Index = ix.ToArray() };
        }

        public (Vector3 Min, Vector3 Max) Box()
        {
            var a = new Vector3(float.MaxValue); var b = new Vector3(float.MinValue); foreach (Vector3 v in P) { a = Vector3.Min(a, v); b = Vector3.Max(b, v); } return (a, b);
        }

        public float Area() { float s = 0; for (int i = 0; i + 2 < Index.Length; i += 3) s += Vector3.Cross(P[Index[i + 1]] - P[Index[i]], P[Index[i + 2]] - P[Index[i]]).Length() / 2; return s; }

        /// <summary>Do all triangles face the way their points' normals say?</summary>
        public bool Facing()
        {
            for (int i = 0; i + 2 < Index.Length; i += 3) if (Vector3.Dot(Vector3.Cross(P[Index[i + 1]] - P[Index[i]], P[Index[i + 2]] - P[Index[i]]), N[Index[i]]) < 0) return false;
            return true;
        }
    }
}
