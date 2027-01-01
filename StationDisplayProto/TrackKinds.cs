using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Colossal.PSI.Environment;
using Game.Prefabs;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Mesh = UnityEngine.Mesh;
using V2 = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

namespace StationDisplayProto
{
    /// <summary>
    /// Several tracks as one net, made while the game runs from the game's own parts: its tracks, shoulders and sides, and between the tracks strips of the same
    /// ballast. What such a net is like stands in its name (TrackKind), so before a city is read all of
    /// them that it knows can be made again.
    /// </summary>
    public partial class TrackKinds
    {
        private const string Strip = "StationDisplay Strip ";
        private static readonly NetPieceRequirements[] s_None = Array.Empty<NetPieceRequirements>();

        private readonly EntityManager m_Entities;
        private readonly PrefabSystem m_Prefabs;
        private readonly Dictionary<string, TrackPrefab> m_Made = new Dictionary<string, TrackPrefab>();
        private readonly Dictionary<string, NetSectionPrefab> m_Strips = new Dictionary<string, NetSectionPrefab>();
        private readonly Dictionary<string, StripMesh> m_Meshes = new Dictionary<string, StripMesh>();
        private readonly HashSet<string> m_Bad = new HashSet<string>();
        private TrackKind m_Wanted;

        public TrackKinds(EntityManager entities, PrefabSystem prefabs) { m_Entities = entities; m_Prefabs = prefabs; }

        // ------------------------------------------------------------ asking for one

        /// <summary>The net for these tracks once the game has set it up; until then null, and it is made as soon as can be.</summary>
        public TrackPrefab Get(TrackKind kind)
        {
            if (m_Made.TryGetValue(kind.Name, out TrackPrefab p)) { if (!Ready(p) || !Whole(p)) return null; SettleBeams(); return p; }
            if (!m_Bad.Contains(kind.Name)) m_Wanted = kind;
            return null;
        }

        /// <summary>It was tried and cannot be made in this session.</summary>
        public bool Failed(TrackKind kind) => m_Bad.Contains(kind.Name);

        private bool Ready(PrefabBase p) => m_Prefabs.TryGetComponentData(p, out NetGeometryData d) && d.m_DefaultWidth > 0f;

        private readonly HashSet<string> m_Whole = new HashSet<string>();

        /// <summary>Looked at once: the game has every part of it once. One that is not is no good to lay.</summary>
        private bool Whole(TrackPrefab p)
        {
            if (m_Whole.Contains(p.name)) return true;
            if (m_Bad.Contains(p.name)) return false;
            if (NewPrefabs.IsWhole(m_Entities, m_Prefabs, p, out int found)) { m_Whole.Add(p.name); return true; }
            m_Bad.Add(p.name);
            Mod.Log.Error($"The game has {found} parts of {p.name}, which has {p.m_Sections.Length}, or not all parts of these; it is not used in this session");
            return false;
        }

        /// <summary>Once a frame, before the game sets up new prefabs.</summary>
        public void Update()
        {
            TrackKind kind = m_Wanted;
            m_Wanted = null;
            if (kind == null || m_Made.ContainsKey(kind.Name) || m_Bad.Contains(kind.Name)) return;
            if (Try(kind)) Remember(kind.Name);
        }

        private List<TrackPrefab> m_Late;

        /// <summary>After a city was read: whatever else was set up meanwhile, its tracks are as they were made.</summary>
        public void LookOver()
        {
            if (m_Late == null) return;
            int whole = m_Late.Count(Whole);
            Mod.Log.Info($"{whole} of {m_Late.Count} kinds of tracks have every part once");
            m_Late = null;
        }

        /// <summary>Those a city needs that is about to be read. All of them are set up when this returns.</summary>
        public void Bring(IEnumerable<string> names)
        {
            var kinds = new List<TrackKind>();
            int known = 0;
            foreach (string name in names.Where(n => n.StartsWith(TrackKind.Prefix, StringComparison.Ordinal)).Distinct())
            {
                if (m_Made.ContainsKey(name)) { known++; continue; }
                TrackKind k = TrackKind.Read(name);
                if (k == null) Mod.Log.Error($"This city has a track that this version of the mod does not know: {name}");
                else kinds.Add(k);
            }
            if (kinds.Count + known == 0) return;
            using NewPrefabs.Aside others = kinds.Count > 0 ? NewPrefabs.OthersAside(m_Entities) : null;
            List<TrackKind> made = kinds.Where(Try).ToList();
            if (made.Count > 0) NewPrefabs.SetUp(m_Entities, m_Prefabs);
            SettleBeams();
            m_BeamsDue = true;
            foreach (TrackKind k in made) if (!Ready(m_Made[k.Name])) Mod.Log.Error("The game did not set this track up: " + k.Name);
            m_Late = made.Select(k => m_Made[k.Name]).ToList();
            foreach (TrackKind k in made) Remember(k.Name);
            Mod.Log.Info($"This city brings {kinds.Count + known} kinds of tracks laid as one: {made.Count} are made now, {known} were there");
        }

        private bool Try(TrackKind kind)
        {
            try
            {
                TrackPrefab p = Make(kind);
                m_Made[kind.Name] = p;
                m_Bad.Remove(kind.Name);
                try { Mod.NameTracks(kind); } catch (Exception e) { Mod.Log.Error(e, "Could not name the track " + kind.Name); }      // it is there all the same
                Mod.Log.Info($"Made the track \"{kind.Name}\" of {p.m_Sections.Length} parts");
                return true;
            }
            catch (Exception e) { m_Bad.Add(kind.Name); Mod.Log.Error(e, "Could not make the track " + kind.Name); return false; }
        }

        // ------------------------------------------------------------ for when a city could not be looked into

        private static string List => Path.Combine(EnvPath.kUserDataPath, "ModsData", "StationDisplayProto", "tracks.txt");
        private const int Longest = 400;

        /// <summary>All that were made on this computer, the last ones last.</summary>
        public static List<string> All()
        {
            try { return File.Exists(List) ? File.ReadAllLines(List).Where(l => l.Length > 0).ToList() : new List<string>(); }
            catch (Exception e) { Mod.Log.Warn(e, "Could not read the list of tracks"); return new List<string>(); }
        }

        private static void Remember(string name)
        {
            try
            {
                List<string> all = File.Exists(List) ? File.ReadAllLines(List).Where(l => l.Length > 0).ToList() : new List<string>();       // not All(): a list that cannot be read now is not to be written over
                if (all.Contains(name)) return;
                all.Add(name);
                Directory.CreateDirectory(Path.GetDirectoryName(List));
                Settings.WriteWhole(List, all.Skip(Math.Max(0, all.Count - Longest)).ToArray());
            }
            catch (Exception e) { Mod.Log.Warn(e, "Could not write the list of tracks"); }
        }

        /// <summary>Names of tracks of this mod that the city just read has and the game did not find.</summary>
        public List<string> Missing()
        {
            var r = new List<string>();
            if (typeof(PrefabSystem).GetField("m_LoadedObsoleteIDs", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(m_Prefabs) is Dictionary<int, PrefabID> ids)
                foreach (PrefabID id in ids.Values) if (id.GetName() is string n && n.StartsWith(TrackKind.Prefix, StringComparison.Ordinal)) r.Add(n);
            return r;
        }

        // ------------------------------------------------------------ putting one together

        private T Find<T>(string name) where T : PrefabBase => m_Prefabs.TryGetPrefab(new PrefabID(typeof(T).Name, name), out PrefabBase p) && p is T t ? t : throw new Exception("the game has no " + name);

        private TrackPrefab Make(TrackKind kind)
        {
            string rail = kind.Subway ? "Subway" : "Train";
            bool same = kind.Ways.All(w => w == TrackWay.Along);
            // the one it is like where it leaves the map; all else but the parts across is the same for the game's tracks
            TrackPrefab like = Find<TrackPrefab>((same ? "Oneway " : kind.Subway ? "Twoway " : "Double ") + rail + " Track");
            NetSectionInfo[] own = like.m_Sections;
            if (own.Length < 5 || own[0].m_Section.name != rail + " Side 0" || !own[1].m_Section.name.StartsWith(rail + " Shoulder")) throw new Exception(like.name + " is not built as it was");
            NetSectionPrefab one = Find<NetSectionPrefab>(rail + " Track Section 4"), both = Find<NetSectionPrefab>(rail + " Track Twoway Section 4"), nothing = null;
            var parts = new List<NetSectionInfo> { Like(own[0]), Like(own[1]) };
            if (BeamsOf(kind) is NetSectionInfo beams) parts.Add(beams);
            bool left = true;
            foreach (TrackKind.Part p in kind.Parts())
            {
                if (p.Middle) left = false;
                NetSectionPrefab section = p.Track ? (p.Way == TrackWay.Both ? both : one) : p.Wide == 0 ? nothing ??= Find<NetSectionPrefab>(rail + " Median 0") : StripOf(kind.Subway, p.Wide);
                parts.Add(new NetSectionInfo
                {
                    m_Section = section, m_RequireAll = s_None, m_RequireAny = s_None, m_RequireNone = s_None, m_Median = p.Middle,
                    m_Invert = p.Track && (p.Way == TrackWay.Against || p.Way == TrackWay.Both && left),
                });
            }
            parts.Add(Like(own[own.Length - 2]));
            parts.Add(Like(own[own.Length - 1]));

            var track = (TrackPrefab)like.Clone(kind.Name);
            track.Remove<ObsoleteIdentifiers>();
            track.Remove<UIObject>();       // in no list of the game: this mod's own menu has it
            if (track.TryGet(out PlaceableNet laying)) { laying.m_AllowParallelMode = false; laying.m_UndergroundPrefab = null; }        // the game keeps "two at once" for nets in none of its lists, and lays wide ones into each other
            track.m_Sections = parts.ToArray();
            track.m_EdgeStates = Array.Empty<NetEdgeStateInfo>();
            track.m_NodeStates = Array.Empty<NetNodeStateInfo>();
            if (!m_Prefabs.AddPrefab(track)) throw new Exception("the game refused it");
            return track;
        }

        private static NetSectionInfo Like(NetSectionInfo s) => new NetSectionInfo
        {
            m_Section = s.m_Section, m_RequireAll = s.m_RequireAll ?? s_None, m_RequireAny = s.m_RequireAny ?? s_None, m_RequireNone = s.m_RequireNone ?? s_None,
            m_HiddenLayers = s.m_HiddenLayers, m_Invert = s.m_Invert, m_Flip = s.m_Flip, m_Median = s.m_Median, m_HalfLength = s.m_HalfLength, m_Offset = s.m_Offset,
        };

        // ------------------------------------------------------------ the strip between two tracks

        /// <summary>
        /// Made after the game's part for one track, with all it has under a viaduct and over a tunnel, and the ballast the tracks lie in as its bed.
        /// </summary>
        private NetSectionPrefab StripOf(bool subway, int wide)
        {
            string rail = subway ? "Subway" : "Train", name = Strip + rail.ToLowerInvariant() + " " + wide / 10 + "." + wide % 10;
            if (m_Strips.TryGetValue(name, out NetSectionPrefab there)) return there;
            const string Branch = " - Intersection Middle";
            string track = rail + " Track Piece 4", trackBranch = rail + " Track Middle Piece 4";
            float width = wide / 10f;
            var pieces = new List<NetPieceInfo>();
            var made = new Dictionary<string, NetPiecePrefab>();
            NetPiecePrefab Wide(string of, string branch)
            {
                string key = branch ?? of;
                if (made.TryGetValue(key, out NetPiecePrefab p)) return p;
                NetPiecePrefab like = Find<NetPiecePrefab>(key);
                StripMesh mesh = StripMesh.Widen(MeshOf(of), branch == null ? null : MeshOf(branch), width);
                return made[key] = Copy(like, mesh, name + key.Substring(rail.Length), width, wide / 40f);
            }
            void Put(NetPiecePrefab p, NetPieceRequirements[] all, params NetPieceRequirements[] none) =>
                pieces.Add(new NetPieceInfo { m_Piece = p, m_RequireAll = all, m_RequireAny = s_None, m_RequireNone = none });

            Put(Wide(track, null), s_None, NetPieceRequirements.Intersection);
            Put(Wide(track, null), new[] { NetPieceRequirements.Intersection }, NetPieceRequirements.Median);
            Put(Wide(track, trackBranch), new[] { NetPieceRequirements.Intersection, NetPieceRequirements.Median });
            foreach (NetPieceInfo i in Find<NetSectionPrefab>(rail + " Track Section 4").m_Pieces)
            {
                if (i.m_Piece == null || i.m_Piece.m_Layer == NetPieceLayer.Surface) continue;
                string n = i.m_Piece.name;
                NetPiecePrefab p = n.EndsWith(Branch, StringComparison.Ordinal) ? Wide(n.Substring(0, n.Length - Branch.Length), n) : Wide(n, null);
                pieces.Add(new NetPieceInfo { m_Piece = p, m_RequireAll = i.m_RequireAll ?? s_None, m_RequireAny = i.m_RequireAny ?? s_None, m_RequireNone = i.m_RequireNone ?? s_None, m_Offset = i.m_Offset });
            }
            foreach (NetPiecePrefab p in made.Values) if (!m_Prefabs.AddPrefab(p)) throw new Exception("the game refused " + p.name);

            var section = ScriptableObject.CreateInstance<NetSectionPrefab>();
            section.name = name;
            section.m_SubSections = Array.Empty<NetSubSectionInfo>();
            section.m_Pieces = pieces.ToArray();
            if (!m_Prefabs.AddPrefab(section)) throw new Exception("the game refused " + name);
            m_Strips[name] = section;
            return section;
        }

        /// <summary>A piece in the place of the game's own but as wide as the strip, without rails, crossings and things on it.</summary>
        private static NetPiecePrefab Copy(NetPiecePrefab like, StripMesh mesh, string name, float width, float share)
        {
            var copy = (NetPiecePrefab)like.Clone(name);     // a copy keeps the material
            copy.Remove<ObsoleteIdentifiers>();
            copy.Remove<NetPieceLanes>();
            copy.Remove<NetPieceCrosswalk>();
            copy.Remove<NetPieceObjects>();
            copy.Remove<LodProperties>();
            if (copy.TryGet(out PlaceableNetPiece cost))
            {
                if (like.m_Layer == NetPieceLayer.Surface) share *= 0.25f;       // the bed without rails and wires
                cost.m_ConstructionCost = (uint)math.round(cost.m_ConstructionCost * share);
                cost.m_ElevationCost = (uint)math.round(cost.m_ElevationCost * share);
                cost.m_UpkeepCost *= share;
            }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            m.SetVertices(Array.ConvertAll(mesh.P, v => new Vector3(v.X, v.Y, v.Z)));
            m.SetNormals(Array.ConvertAll(mesh.N, v => new Vector3(v.X, v.Y, v.Z)));
            m.SetTangents(Array.ConvertAll(mesh.T, v => new Vector4(v.X, v.Y, v.Z, v.W)));
            m.SetUVs(0, Array.ConvertAll(mesh.UV, v => new Vector2(v.X, v.Y)));
            m.SetTriangles(mesh.Index, 0, true);
            copy.geometryAsset = Library.MakeGeometry(name.Replace('.', '_'), new[] { m });
            (V3 a, V3 b) = mesh.Box();
            copy.bounds = new Bounds3(new float3(a.X, a.Y, a.Z), new float3(b.X, b.Y, b.Z));
            copy.surfaceArea = mesh.Area();
            copy.vertexCount = mesh.P.Length;
            copy.indexCount = mesh.Index.Length;
            copy.indexCountLODOverride = like.GetIndexCountForLOD();        // so that it goes at the same distance as the game's own
            copy.meshCount = 1;
            copy.m_Width = width;
            return copy;
        }

        private StripMesh MeshOf(string piece) => m_Meshes.TryGetValue(piece, out StripMesh m) ? m : m_Meshes[piece] = Read(Find<NetPiecePrefab>(piece));

        private static StripMesh Read(NetPiecePrefab piece)
        {
            GeometryAsset source = piece.geometryAsset;
            var data = default(GeometryAsset.Data);         // read on its own, whatever the game is doing with the asset
            var loading = default(GeometryAsset.Loading);
            try
            {
                GeometryAsset.LoadSync(source.database.GetAsyncReadDescriptor(source.id), uint.MaxValue, ref data, ref loading);
                if (data.meshCount != 1) throw new Exception($"{piece.name} has {data.meshCount} meshes");
                int count = GeometryAsset.GetVertexCount(ref data, 0), indices = GeometryAsset.GetIndicesCount(ref data, 0);
                using var p = new NativeArray<MeshVertex>(count, Allocator.Temp);
                using var n = new NativeArray<MeshNormal>(count, Allocator.Temp);
                using var t = new NativeArray<MeshTangent>(count, Allocator.Temp);
                using var u = new NativeArray<MeshUV0>(count, Allocator.Temp);
                using var x = new NativeArray<MeshIndex>(indices, Allocator.Temp);
                GeometryAsset.GetAttributeFormat(ref data, 0, VertexAttribute.Position, out VertexAttributeFormat f, out int d);
                MeshVertex.Unpack(GeometryAsset.GetAttributeData(ref data, 0, VertexAttribute.Position), p, count, f, d);
                GeometryAsset.GetAttributeFormat(ref data, 0, VertexAttribute.Normal, out f, out d);
                MeshNormal.Unpack(GeometryAsset.GetAttributeData(ref data, 0, VertexAttribute.Normal), n, count, f, d);
                GeometryAsset.GetAttributeFormat(ref data, 0, VertexAttribute.Tangent, out f, out d);
                MeshTangent.Unpack(GeometryAsset.GetAttributeData(ref data, 0, VertexAttribute.Tangent), t, count, f, d);
                GeometryAsset.GetAttributeFormat(ref data, 0, VertexAttribute.TexCoord0, out f, out d);
                MeshUV0.Unpack(GeometryAsset.GetAttributeData(ref data, 0, VertexAttribute.TexCoord0), u, count, f, d);
                MeshIndex.Unpack(GeometryAsset.GetIndices(ref data, 0), x, indices, GeometryAsset.GetIndexFormat(ref data, 0), 0);
                var m = new StripMesh { P = new V3[count], N = new V3[count], T = new V4[count], UV = new V2[count], Index = new int[indices] };
                for (int i = 0; i < count; i++)
                {
                    float3 a = p[i].m_Vertex, b = n[i].m_Normal;
                    float4 c = t[i].m_Tangent;
                    float2 e = u[i].m_Uv;
                    m.P[i] = new V3(a.x, a.y, a.z);
                    m.N[i] = new V3(b.x, b.y, b.z);
                    m.T[i] = new V4(c.x, c.y, c.z, c.w);
                    m.UV[i] = new V2(e.x, e.y);
                }
                for (int i = 0; i < indices; i++) m.Index[i] = x[i].m_Index;
                (V3 low, V3 high) = m.Box();
                if (low.X < -StripMesh.Piece / 2f - 0.05f || high.X > StripMesh.Piece / 2f + 0.05f) throw new Exception($"{piece.name} goes from {low.X:0.00} to {high.X:0.00} m across");
                return m;
            }
            finally
            {
                loading.Dispose();
                data.Dispose();
            }
        }
    }
}
