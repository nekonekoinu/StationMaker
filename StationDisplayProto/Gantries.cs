using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace StationDisplayProto
{
    public static partial class Library
    {
        /// <summary>As PostFar: seen about as far away as the game's masts beside it.</summary>
        private const float GantryFar = 0f;

        /// <summary>
        /// A beam for the overhead wires as a thing of its own (see StationStudio.Gantry), with places for the wires as the game's mast has them. Like that one it counts as a pole for the
        /// game, so it goes with the net it stands on, and stations hide it with the masts (PoleSystem).
        /// </summary>
        public static StaticObjectPrefab MakeGantry(PrefabSystem prefabs, Gantry gantry, StaticObjectPrefab mast)
        {
            ObjectSubLaneInfo[] held = mast.GetComponent<ObjectSubLanes>()?.m_SubLanes ?? Array.Empty<ObjectSubLaneInfo>();
            NetLanePrefab Held(string name) => held.FirstOrDefault(l => l.m_LanePrefab != null && l.m_LanePrefab.name.StartsWith(name, StringComparison.Ordinal))?.m_LanePrefab ?? throw new Exception($"{mast.name} does not hold a {name}");
            (NetLanePrefab Lane, float High)[] wires = { (Held("Train Contact"), Gantry.Wire), (Held("Train Catenary"), Gantry.Carrier) };

            Built b = Build(gantry.Build).GetAwaiter().GetResult();
            var add = new List<PrefabBase>();
            StaticObjectPrefab r = MakePost(gantry.Name, b, Variant.ToolGlass, s_Surfaces[GameMaterials.Name], add, GantryFar);
            r.Remove<PlaceableObject>();        // nobody puts one down
            Game.Prefabs.UtilityObject own = r.AddComponent<Game.Prefabs.UtilityObject>();
            own.m_UtilityType = mast.GetComponent<Game.Prefabs.UtilityObject>().m_UtilityType;
            own.m_UtilityPosition = new float3(gantry.Place.X, gantry.Place.Y, gantry.Place.Z);
            StandingObject legs = r.AddComponent<StandingObject>();     // trains go through below the beam
            legs.m_LegSize = new float3(0.3f, Gantry.Mast, 0.3f); legs.m_LegGap = float2.zero; legs.m_CircularLeg = false;
            int node = 0;
            r.AddComponent<ObjectSubLanes>().m_SubLanes = gantry.Inner.SelectMany(x => wires.Select(w => new ObjectSubLaneInfo
            {
                m_LanePrefab = w.Lane, m_BezierCurve = new Bezier4x3(new float3(x, w.High, 0f), new float3(x, w.High, 0f), new float3(x, w.High, 0f), new float3(x, w.High, 0f)), m_NodeIndex = new int2(node, node++), m_ParentMesh = int2.zero,
            })).ToArray();
            foreach (PrefabBase p in add) if (!prefabs.AddPrefab(p)) throw new Exception("the game refused " + p.name);
            Forget(b);
            return r;
        }
    }

    // The beams that hold the wires over the inner tracks: a part of the net without width or looks that has them where the game's own parts have the masts.
    public partial class TrackKinds
    {
        private readonly Dictionary<string, (NetSectionPrefab Section, StaticObjectPrefab Beam, StaticObjectPrefab Open)> m_Beams = new Dictionary<string, (NetSectionPrefab, StaticObjectPrefab, StaticObjectPrefab)>();
        private readonly HashSet<string> m_BeamsFailed = new HashSet<string>();
        private bool m_BeamsDue;

        /// <summary>Null when it needs none, or when they cannot be made: a track without them is better than none.</summary>
        private NetSectionInfo BeamsOf(TrackKind kind)
        {
            Gantry g = Gantry.For(kind);
            if (g == null || m_BeamsFailed.Contains(g.Name)) return null;
            try
            {
                if (!m_Beams.TryGetValue(g.Name, out var made)) m_Beams[g.Name] = made = MakeBeams(g);
                return new NetSectionInfo { m_Section = made.Section, m_RequireAll = s_None, m_RequireAny = s_None, m_RequireNone = s_None };
            }
            catch (Exception e) { m_BeamsFailed.Add(g.Name); Mod.Log.Error(e, "Could not make what holds the wires over inner tracks"); return null; }
        }

        private (NetSectionPrefab, StaticObjectPrefab, StaticObjectPrefab) MakeBeams(Gantry g)
        {
            const string Mast = "TrainPowerPole01";
            NetPieceObjectInfo[] masts = Find<NetPiecePrefab>("Train Shoulder Piece 1").GetComponent<NetPieceObjects>()?.m_PieceObjects?.Where(o => o.m_Object != null && o.m_Object.name == Mast).ToArray();
            if (masts == null || masts.Length == 0) throw new Exception("the game's tracks have no " + Mast);
            StaticObjectPrefab beam = Library.MakeGantry(m_Prefabs, g, (StaticObjectPrefab)masts[0].m_Object), open = g.Open == g ? beam : Library.MakeGantry(m_Prefabs, g.Open, (StaticObjectPrefab)masts[0].m_Object);

            var piece = ScriptableObject.CreateInstance<NetPiecePrefab>();
            NetPiecePrefab like = Find<NetPiecePrefab>("Train Track Piece 4");
            piece.name = g.Name + " Piece";
            piece.m_Layer = NetPieceLayer.Bottom; piece.m_Width = 0f; piece.m_Length = like.m_Length; piece.m_HeightRange = like.m_HeightRange;
            piece.m_WidthOffset = 0f; piece.m_NodeOffset = 0f; piece.m_SideConnectionOffset = 0f; piece.m_SurfaceHeights = float4.zero;
            piece.surfaceAssets = Array.Empty<Colossal.IO.AssetDatabase.SurfaceAsset>(); piece.meshCount = 0; piece.bounds = like.bounds;
            // It is beside the outermost track at the left. The beam belongs over the middle, but where a track ends the game takes the directions of things from the edges of the net round
            // that end, and one in the middle comes out turned by a quarter: so it is put where the mast is, and moved over from there.
            const float At = -0.5f;
            piece.AddComponent<NetPieceObjects>().m_PieceObjects = masts.Select(m => new NetPieceObjectInfo
            {
                m_Object = m.m_RequireAny != null && m.m_RequireAny.Contains(NetPieceRequirements.Intersection) ? open : beam, m_Position = new float3(At, 0f, 0f), m_Offset = new float3(2f - g.Tracks[0] - At, 0f, 0f), m_Rotation = quaternion.identity,
                m_RequireAll = m.m_RequireAll ?? s_None, m_RequireAny = m.m_RequireAny ?? s_None, m_RequireNone = m.m_RequireNone ?? s_None, m_Probability = m.m_Probability, m_MinLength = m.m_MinLength,
                m_CurveOffsetRange = m.m_CurveOffsetRange, m_Spacing = new float3(0f, m.m_Spacing.y, m.m_Spacing.z), m_UseCurveRotation = m.m_UseCurveRotation, m_FlipWhenInverted = true, m_EvenSpacing = m.m_EvenSpacing,
            }).ToArray();
            if (!m_Prefabs.AddPrefab(piece)) throw new Exception("the game refused " + piece.name);

            var section = ScriptableObject.CreateInstance<NetSectionPrefab>();
            section.name = g.Name + " Section";
            section.m_SubSections = Array.Empty<NetSubSectionInfo>();
            section.m_Pieces = new[] { new NetPieceInfo { m_Piece = piece, m_RequireAll = s_None, m_RequireAny = s_None, m_RequireNone = s_None } };
            if (!m_Prefabs.AddPrefab(section)) throw new Exception("the game refused " + section.name);
            return (section, beam, open);
        }

        /// <summary>Once the game knows a beam: it stands over the middle of the tracks, where the game would leave it out at a level crossing for the cars.</summary>
        private void SettleBeams()
        {
            foreach (StaticObjectPrefab b in m_Beams.Values.SelectMany(b => new[] { b.Beam, b.Open }))
            {
                if (!m_Prefabs.TryGetComponentData(b, out ObjectGeometryData g) || g.m_Size.x <= 0f || (g.m_Flags & Game.Objects.GeometryFlags.IgnoreSecondaryCollision) != 0) continue;
                g.m_Flags |= Game.Objects.GeometryFlags.IgnoreSecondaryCollision;
                m_Entities.SetComponentData(m_Prefabs.GetEntity(b), g);
            }
        }

        /// <summary>Once after a city was read: tracks that were laid before there were beams get them, as the game puts such things up only where a net has changed.</summary>
        public void PutUpBeams()
        {
            if (!m_BeamsDue) return;
            m_BeamsDue = false;
            var nets = new Dictionary<Entity, (Entity Beam, Entity Open)>();
            foreach (TrackPrefab t in m_Made.Values)
                foreach (var b in m_Beams.Values) if (t.m_Sections.Any(s => s.m_Section == b.Section)) nets[m_Prefabs.GetEntity(t)] = (m_Prefabs.GetEntity(b.Beam), m_Prefabs.GetEntity(b.Open));
            if (nets.Count == 0) return;
            bool Has(Entity net, Entity beam)
            {
                if (!m_Entities.HasBuffer<Game.Objects.SubObject>(net)) return false;
                DynamicBuffer<Game.Objects.SubObject> things = m_Entities.GetBuffer<Game.Objects.SubObject>(net, true);
                for (int i = 0; i < things.Length; i++) if (m_Entities.HasComponent<PrefabRef>(things[i].m_SubObject) && m_Entities.GetComponentData<PrefabRef>(things[i].m_SubObject).m_Prefab == beam) return true;
                return false;
            }
            var bare = new HashSet<Entity>(); int pieces = 0;
            using (EntityQuery all = m_Entities.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Edge>(), ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Game.Net.SubLane>() },
                None = new[] { ComponentType.ReadOnly<Deleted>(), ComponentType.ReadOnly<Temp>() },
            }))
            using (NativeArray<Entity> edges = all.ToEntityArray(Allocator.Temp))
                foreach (Entity e in edges)
                {
                    if (!nets.TryGetValue(m_Entities.GetComponentData<PrefabRef>(e).m_Prefab, out var own)) continue;
                    Edge ends = m_Entities.GetComponentData<Edge>(e);
                    if (Has(e, own.Beam) || Has(ends.m_Start, own.Open) || Has(ends.m_End, own.Open)) continue;
                    bare.Add(e); bare.Add(ends.m_Start); bare.Add(ends.m_End); pieces++;
                }
            foreach (Entity e in bare) if (!m_Entities.HasComponent<Updated>(e)) m_Entities.AddComponent<Updated>(e);
            if (pieces > 0) Mod.Log.Info($"{pieces} pieces of track laid as one get beams for the wires over their inner tracks");
        }
    }
}
