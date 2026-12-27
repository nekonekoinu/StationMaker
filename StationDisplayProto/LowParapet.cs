using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Mesh = UnityEngine.Mesh;

namespace StationDisplayProto
{
    /// <summary>
    /// The game's viaduct has a railing on its parapet, which would stand in the middle of our platforms. Track pieces are
    /// chosen by marks on the track; two marks that mean nothing on train tracks (they are for tram and ship stops) are used:
    /// Ours keeps the underside of the viaduct's edge, which the game drops where a train stops, and NoRailing takes a copy of
    /// the parapet without the railing in place of the game's own. Tracks without these marks look as ever.
    /// </summary>
    public static class LowParapet
    {
        public const CompositionFlags.Side Ours = CompositionFlags.Side.SecondaryStop, NoRailing = CompositionFlags.Side.TertiaryStop;
        private const CompositionFlags.Side Stop = CompositionFlags.Side.PrimaryStop;
        private const float ParapetTop = 0.36f;     // the concrete ends at 0.3 m, the railing at 1.16 m

        /// <summary>Before any city is loaded: the game puts its tracks together from these lists then. Without them stations still work, with the railing.
        /// False: the lists are not filled yet; "last": then it is given up.</summary>
        public static bool Make(EntityManager entities, PrefabSystem prefabs, EntityQuery sections, bool last)
        {
            try
            {
                if (!Filled(entities, prefabs, sections))
                {
                    if (last) Mod.Log.Error("The game's lists of track pieces are empty; elevated stations will have the game's railing on their platforms");
                    return last;
                }
                var low = new Dictionary<Entity, Entity>();
                var add = new List<PrefabBase>();
                var pairs = new List<(PrefabBase Old, PrefabBase New)>();
                foreach (string name in new[] { "Train Elevated Side Piece 0.5", "Train Elevated Side Piece 0.5 - Raised", OnWalls, "Subway Elevated Side Piece 0.5", "Subway Elevated Side Piece 0.5 - Raised", "Subway Raised Side Piece 0.5", Deep, Deep + Ending, DeepSubway, DeepSubway + Ending })
                {
                    if (!prefabs.TryGetPrefab(new PrefabID(nameof(NetPiecePrefab), name), out PrefabBase p) || !(p is NetPiecePrefab piece)) { Mod.Log.Warn("The game has no " + name); continue; }
                    NetPiecePrefab copy;
                    // without this one only stations with one end near the ground have the game's railing there
                    try { copy = Cut(piece, name.StartsWith(Deep) || name.StartsWith(DeepSubway)); } catch (Exception x) when (name == OnWalls || name.StartsWith("Subway") || name.StartsWith(Deep)) { Mod.Log.Warn(x, "No low version of " + name); continue; }
                    add.Add(copy);
                    pairs.Add((piece, copy));
                }
                foreach (PrefabBase p in add) if (!prefabs.AddPrefab(p)) throw new Exception("the game refused " + p.name);
                var flat = new HashSet<Entity>();
                foreach ((PrefabBase old, PrefabBase made) in pairs) if (old.name.StartsWith(Deep) || old.name.StartsWith(DeepSubway)) flat.Add(prefabs.GetEntity(made));
                foreach ((PrefabBase old, PrefabBase made) in pairs) low[prefabs.GetEntity(old)] = prefabs.GetEntity(made);
                // the piece under the outer edge, which the game leaves out at stops of trains (not of the underground)
                Entity edge = prefabs.TryGetPrefab(new PrefabID(nameof(NetPiecePrefab), "Train Elevated Bottom Piece 1 - Edge"), out PrefabBase e) ? prefabs.GetEntity(e) : Entity.Null;

                int changed = 0, kept = 0;
                using NativeArray<Entity> all = sections.ToEntityArray(Allocator.Temp);
                foreach (Entity section in all)
                {
                    DynamicBuffer<NetSectionPiece> pieces = entities.GetBuffer<NetSectionPiece>(section);
                    for (int i = 0, n = pieces.Length; i < n; i++)
                    {
                        NetSectionPiece was = pieces[i], more = was;
                        if (low.TryGetValue(was.m_Piece, out Entity instead))
                        {
                            was.m_CompositionNone.m_Right |= NoRailing;
                            pieces[i] = was;
                            more.m_Piece = instead;
                            // what the game has written down here of the piece it was: a wall would still be pulled up to the ground
                            if (flat.Contains(instead)) more.m_Flags &= ~(NetPieceFlags.LowerBottomToTerrain | NetPieceFlags.RaiseTopToTerrain | NetPieceFlags.SmoothTopNormal);
                            more.m_CompositionAll.m_Right |= NoRailing;
                            pieces.Add(more);
                            changed++;
                        }
                        else if (edge != Entity.Null && was.m_Piece == edge && (was.m_CompositionNone.m_Right & Stop) != 0)
                        {
                            more.m_CompositionNone.m_Right &= ~Stop;
                            more.m_CompositionAll.m_Right |= Stop | Ours;
                            pieces.Add(more);
                            kept++;
                        }
                    }
                }
                Mod.Log.Info($"Viaducts at stations: {changed} parapets without a railing, {kept} edges kept");
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not make the parapet without a railing; elevated stations will have the game's railing on their platforms"); }
            return true;
        }

        private const string Deep = "Train Lowered Side Piece 1", DeepSubway = "Subway Lowered Side Piece 1", Ending = " - Ending";     // the walls of a cutting
        private const float NoGround = 60f;     // metres over the track; a cutting is at most StationStudio.Cut.Deepest deep
        private const string OnWalls = "Train Raised Side Piece 0.5";      // 4 to 8 m up

        private static bool Filled(EntityManager entities, PrefabSystem prefabs, EntityQuery sections)
        {
            if (!prefabs.TryGetPrefab(new PrefabID(nameof(NetPiecePrefab), "Train Elevated Side Piece 0.5"), out PrefabBase p)) return false;
            Entity piece = prefabs.GetEntity(p);
            using NativeArray<Entity> all = sections.ToEntityArray(Allocator.Temp);
            foreach (Entity section in all)
            {
                DynamicBuffer<NetSectionPiece> pieces = entities.GetBuffer<NetSectionPiece>(section, true);
                for (int i = 0; i < pieces.Length; i++) if (pieces[i].m_Piece == piece) return true;
            }
            return false;
        }

        /// <summary>A copy of the piece without the triangles that reach above the concrete. "flat": a wall pressed down to a strip beside the track.</summary>
        private static NetPiecePrefab Cut(NetPiecePrefab piece, bool flat)
        {
            GeometryAsset source = piece.geometryAsset;
            var data = default(GeometryAsset.Data);         // read on its own, whatever the game is doing with the asset
            var loading = default(GeometryAsset.Loading);
            var meshes = new List<Mesh>();
            int before = 0, after = 0, vertices = 0;
            const float strip = 0.04f;
            float top = float.MinValue;
            try
            {
                GeometryAsset.LoadSync(source.database.GetAsyncReadDescriptor(source.id), uint.MaxValue, ref data, ref loading);
                for (int m = 0; m < data.meshCount; m++)
                {
                    int count = GeometryAsset.GetVertexCount(ref data, m), indices = GeometryAsset.GetIndicesCount(ref data, m);
                    var p = new NativeArray<MeshVertex>(count, Allocator.Temp);
                    using var n = new NativeArray<MeshNormal>(count, Allocator.Temp);
                    using var t = new NativeArray<MeshTangent>(count, Allocator.Temp);
                    using var u = new NativeArray<MeshUV0>(count, Allocator.Temp);
                    using var x = new NativeArray<MeshIndex>(indices, Allocator.Temp);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.Position, out VertexAttributeFormat f, out int d);
                    MeshVertex.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.Position), p, count, f, d);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.Normal, out f, out d);
                    MeshNormal.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.Normal), n, count, f, d);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.Tangent, out f, out d);
                    MeshTangent.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.Tangent), t, count, f, d);
                    GeometryAsset.GetAttributeFormat(ref data, m, VertexAttribute.TexCoord0, out f, out d);
                    MeshUV0.Unpack(GeometryAsset.GetAttributeData(ref data, m, VertexAttribute.TexCoord0), u, count, f, d);
                    MeshIndex.Unpack(GeometryAsset.GetIndices(ref data, m), x, indices, GeometryAsset.GetIndexFormat(ref data, m), 0);

                    var place = new Dictionary<int, int>();
                    var use = new List<int>();
                    var index = new List<int>();
                    before += indices / 3;
                    if (flat) for (int i = 0; i < count; i++) { MeshVertex v = p[i]; v.m_Vertex.y = math.min(v.m_Vertex.y, strip); p[i] = v; }
                    for (int i = 0; i + 2 < indices; i += 3)
                    {
                        if (flat && math.length(math.cross(p[x[i + 1].m_Index].m_Vertex - p[x[i].m_Index].m_Vertex, p[x[i + 2].m_Index].m_Vertex - p[x[i].m_Index].m_Vertex)) < 1e-4f) continue;      // pressed to nothing
                        if (math.max(p[x[i].m_Index].m_Vertex.y, math.max(p[x[i + 1].m_Index].m_Vertex.y, p[x[i + 2].m_Index].m_Vertex.y)) > ParapetTop) continue;
                        for (int k = 0; k < 3; k++)
                        {
                            int v = x[i + k].m_Index;
                            if (!place.TryGetValue(v, out int to)) { place[v] = to = use.Count; use.Add(v); }
                            index.Add(to);
                        }
                    }
                    if (index.Count == 0) throw new Exception($"nothing of mesh {m} of {piece.name} would be left");
                    var mesh = new Mesh { name = piece.name + " Low" + m, indexFormat = use.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                    mesh.SetVertices(use.Select(v => (Vector3)p[v].m_Vertex).ToArray());
                    mesh.SetNormals(use.Select(v => (Vector3)n[v].m_Normal).ToArray());
                    mesh.SetTangents(use.Select(v => (Vector4)t[v].m_Tangent).ToArray());
                    mesh.SetUVs(0, use.Select(v => (Vector2)u[v].m_Uv).ToArray());
                    mesh.SetTriangles(index, 0, true);
                    meshes.Add(mesh);
                    after += index.Count / 3;
                    vertices += use.Count;
                    foreach (int v in use) top = math.max(top, p[v].m_Vertex.y);
                }
            }
            finally
            {
                loading.Dispose();
                data.Dispose();
            }
            if (after == before && !flat) throw new Exception(piece.name + " has no railing");     // a wall is only pressed down, or grows no more once MovePieceVertices is gone
            if (after < 4 || top < 0f && !flat) throw new Exception($"{piece.name}: only {after} of {before} triangles would be left, up to {top:0.00} m");

            var copy = (NetPiecePrefab)piece.Clone("StationDisplay " + piece.name + " Low");
            copy.geometryAsset = Library.MakeGeometry(copy.name.Replace('.', '_'), meshes.ToArray());     // "0.5 Low": the game took what follows the dot for the kind of file
            if (flat)
            {
                copy.Remove<MovePieceVertices>();     // which would pull it up to the ground again
                // The game opens the ground over a track in a cutting by itself, and where two such openings lie on each other they cancel out
                // (RoadClip inverts the stencil): the ground was back over the tracks of stations. Up there the track's own opening meets no ground.
                NetTerrainPiece opening = copy.AddComponent<NetTerrainPiece>();
                opening.m_ClipHeightOffset = new float2(NoGround, NoGround);
            }
            copy.Remove<LodProperties>();       // those would bring the railing back from afar
            Bounds3 box = piece.bounds;
            box.max.y = math.min(box.max.y, top);
            copy.bounds = box;
            copy.vertexCount = vertices;
            copy.indexCount = after * 3;
            copy.indexCountLODOverride = piece.GetIndexCountForLOD();   // so that it goes at the same distance as the game's own
            copy.meshCount = meshes.Count;
            Mod.Log.Info($"{piece.name}: {after} of {before} triangles stay, up to {top:0.00} m");
            return copy;
        }
    }
}
