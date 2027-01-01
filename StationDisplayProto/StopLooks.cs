using System;
using System.Collections.Generic;
using System.Linq;
using Game.Net;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>
    /// Where trains stop, a track shows another piece, which trains can use in both directions (see BothWays). Some tracks of other mods name the game's own piece
    /// for that, and so a track on concrete became an ordinary one inside a station. When the mod has the same track for both directions as well, that one is taken.
    /// </summary>
    public static class StopLooks
    {
        private const CompositionFlags.Side Stop = CompositionFlags.Side.PrimaryStop;

        /// <summary>Before a city is loaded, when the lists of all mods are filled; what was done before stays.</summary>
        public static void Keep(EntityManager entities, PrefabSystem prefabs, EntityQuery sections)
        {
            try
            {
                var changed = new List<string>();
                Dictionary<NetPiecePrefab, NetPieceFlags> theirs = null;
                using NativeArray<Entity> all = sections.ToEntityArray(Allocator.Temp);
                foreach (Entity section in all)
                {
                    DynamicBuffer<NetSectionPiece> pieces = entities.GetBuffer<NetSectionPiece>(section);
                    for (int i = 0; i < pieces.Length; i++)
                    try
                    {
                        NetSectionPiece at = pieces[i];
                        if (((at.m_CompositionAny.m_Left | at.m_CompositionAny.m_Right) & Stop) == 0 || !(Of(prefabs, at.m_Piece) is NetPiecePrefab stop) || !stop.isBuiltin || LaneOf(stop) == null) continue;
                        NetPiecePrefab usual = null;
                        for (int k = 0; k < pieces.Length && usual == null; k++)
                            if (Instead(at, pieces[k]) && Of(prefabs, pieces[k].m_Piece) is NetPiecePrefab p && !p.isBuiltin && LaneOf(p) != null) usual = p;
                        if (usual == null || Same(stop, usual)) continue;
                        theirs ??= Pieces(entities, prefabs, sections);
                        List<NetPiecePrefab> both = IsBoth(usual) ? new List<NetPiecePrefab> { usual } : theirs.Keys.Where(p => Alike(p, usual)).ToList();
                        NetPiecePrefab better = both.FirstOrDefault(p => From(p) == From(usual)) ?? both.FirstOrDefault();
                        string name = prefabs.GetPrefabName(section);
                        if (better == null) { Mod.Log.Info($"Stations show the game's own track on {name}: it has no piece of its own for both directions"); continue; }
                        at.m_Piece = prefabs.GetEntity(better);
                        at.m_Flags = theirs[better];
                        pieces[i] = at;
                        changed.Add($"{name} ({better.name})");
                    }
                    catch (Exception e) { Mod.Log.Warn($"Could not see how {prefabs.GetPrefabName(section)} looks at stations: {e.Message}"); }       // the others are still looked at
                }
                if (changed.Count > 0) Mod.Log.Info("Tracks that keep their looks at stations: " + string.Join(", ", changed));
            }
            catch (Exception e) { Mod.Log.Error(e, "Could not keep the looks of other tracks at stations; they will look like the game's own there"); }
        }

        /// <summary>The one is there where trains stop, the other under the very same conditions where they do not.</summary>
        private static bool Instead(NetSectionPiece stop, NetSectionPiece usual)
        {
            if ((usual.m_CompositionNone.m_Left & usual.m_CompositionNone.m_Right & Stop) == 0) return false;
            stop.m_CompositionAny.m_Left &= ~Stop;
            stop.m_CompositionAny.m_Right &= ~Stop;
            usual.m_CompositionNone.m_Left &= ~Stop;
            usual.m_CompositionNone.m_Right &= ~Stop;
            return stop.m_CompositionAny == default && stop.m_CompositionAll == usual.m_CompositionAll && stop.m_CompositionAny == usual.m_CompositionAny && stop.m_CompositionNone == usual.m_CompositionNone
                && stop.m_SectionAll == usual.m_SectionAll && stop.m_SectionAny == usual.m_SectionAny && stop.m_SectionNone == usual.m_SectionNone
                && stop.m_Offset.Equals(usual.m_Offset);
        }

        /// <summary>The mod it comes from.</summary>
        private static string From(PrefabBase prefab)
        {
            try { return prefab.asset?.GetMeta().platformID ?? ""; } catch (Exception) { return ""; }
        }

        private static PrefabBase Of(PrefabSystem prefabs, Entity e) => prefabs.TryGetPrefab(e, out PrefabBase p) ? p : null;

        /// <summary>Every piece of other mods that carries one track, and what the game has written down of it.</summary>
        private static Dictionary<NetPiecePrefab, NetPieceFlags> Pieces(EntityManager entities, PrefabSystem prefabs, EntityQuery sections)
        {
            var r = new Dictionary<NetPiecePrefab, NetPieceFlags>();
            var seen = new HashSet<Entity>();
            using NativeArray<Entity> all = sections.ToEntityArray(Allocator.Temp);
            foreach (Entity section in all)
            {
                DynamicBuffer<NetSectionPiece> pieces = entities.GetBuffer<NetSectionPiece>(section, true);
                for (int i = 0; i < pieces.Length; i++)
                    try { if (seen.Add(pieces[i].m_Piece) && Of(prefabs, pieces[i].m_Piece) is NetPiecePrefab p && !p.isBuiltin && LaneOf(p) != null) r[p] = pieces[i].m_Flags; }
                    catch (Exception) { /* it is none to take, then */ }
            }
            return r;
        }

        /// <summary>Its track, when it has just one and that for trains.</summary>
        private static NetLaneGeometryPrefab LaneOf(NetPiecePrefab piece)
        {
            NetLaneInfo[] lanes = piece.GetComponent<NetPieceLanes>()?.m_Lanes;
            return lanes != null && lanes.Length == 1 && lanes[0].m_Lane is NetLaneGeometryPrefab l && l.GetComponent<Game.Prefabs.TrackLane>() is Game.Prefabs.TrackLane t && (t.m_TrackType & (TrackTypes.Train | TrackTypes.Subway)) != 0 ? l : null;
        }

        private static bool Alike(NetPiecePrefab piece, NetPiecePrefab usual)
        {
            try { return IsBoth(piece) && Same(piece, usual); } catch (Exception) { return false; }
        }

        private static bool IsBoth(NetPiecePrefab piece) => LaneOf(piece).GetComponent<Game.Prefabs.TrackLane>().m_Twoway;

        /// <summary>The same bed, rails and wires, for the same trains.</summary>
        private static bool Same(NetPiecePrefab a, NetPiecePrefab b)
        {
            NetLaneGeometryPrefab x = LaneOf(a), y = LaneOf(b);
            Game.Prefabs.TrackLane s = x.GetComponent<Game.Prefabs.TrackLane>(), t = y.GetComponent<Game.Prefabs.TrackLane>();
            return s.m_TrackType == t.m_TrackType && a.GetComponent<NetPieceLanes>().m_Lanes[0].m_Position.Equals(b.GetComponent<NetPieceLanes>().m_Lanes[0].m_Position) && a.geometryAsset == b.geometryAsset && a.surfaceAssets.SequenceEqual(b.surfaceAssets) && a.m_Width == b.m_Width
                && Meshes(x).SetEquals(Meshes(y)) && Beside(x).SetEquals(Beside(y));
        }

        private static HashSet<RenderPrefab> Meshes(NetLaneGeometryPrefab lane) => new HashSet<RenderPrefab>((lane.m_Meshes ?? Array.Empty<NetLaneMeshInfo>()).Select(m => m.m_Mesh).Where(m => m != null));

        private static HashSet<NetLanePrefab> Beside(NetLaneGeometryPrefab lane) => new HashSet<NetLanePrefab>((lane.GetComponent<AuxiliaryLanes>()?.m_AuxiliaryLanes ?? Array.Empty<AuxiliaryLaneInfo>()).Select(a => a.m_Lane).Where(l => l != null));
    }
}
