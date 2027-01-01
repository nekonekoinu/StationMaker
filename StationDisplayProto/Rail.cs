using System.Collections.Generic;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>Ordinary railways and the underground: the game lays, marks and signals both in the same way, so stations can be made along either, and along both at once.</summary>
    public static class Rail
    {
        public const Layer Any = Layer.TrainTrack | Layer.SubwayTrack;

        public static bool IsSubway(EntityManager entities, Entity net)
        {
            if (!entities.Exists(net) || !entities.HasComponent<PrefabRef>(net)) return false;
            return (MadeAs(entities, entities.GetComponentData<PrefabRef>(net).m_Prefab) & TrackTypes.Subway) != 0;
        }

        /// <summary>
        /// What a kind of track was made as. Other mods (Metro Train Through Service) let trains and the underground run on each other's tracks,
        /// and for that mark the data of every kind of track as both; what it was made as they leave alone.
        /// </summary>
        public static TrackTypes MadeAs(EntityManager entities, Entity prefab)
        {
            const TrackTypes rail = TrackTypes.Train | TrackTypes.Subway;
            PrefabSystem prefabs = entities.World.GetExistingSystemManaged<PrefabSystem>();
            if (prefabs != null && entities.HasComponent<PrefabData>(prefab) && prefabs.TryGetPrefab(prefab, out PrefabBase made) && made is TrackPrefab track) return track.m_TrackType & rail;
            Layer layers = entities.HasComponent<NetData>(prefab) ? entities.GetComponentData<NetData>(prefab).m_RequiredLayers : 0;
            return ((layers & Layer.TrainTrack) != 0 ? TrackTypes.Train : 0) | ((layers & Layer.SubwayTrack) != 0 ? TrackTypes.Subway : 0);
        }

        /// <summary>Which of the station's tracks belong to the underground where trains stop; null when none does.</summary>
        public static bool[] Kinds(EntityManager entities, Survey survey, Layout plan, List<Entity> nets)
        {
            var r = new bool[plan.Tracks.Length];
            bool any = false;
            for (int i = 0; i < r.Length; i++) { int id = survey.LaneInMiddle(plan, plan.Tracks[i]); if (id >= 0 && IsSubway(entities, nets[id])) any = r[i] = true; }
            return any ? r : null;
        }

        /// <summary>Which of the station's ordinary tracks have no overhead wires: other mods have such, for diesel trains or with a third rail. Null when all have them.</summary>
        public static bool[] Unwired(EntityManager entities, Survey survey, Layout plan, List<Entity> nets, Alignment line)
        {
            var r = new bool[plan.Tracks.Length];
            bool any = false;
            for (int i = 0; i < r.Length; i++)
            {
                int id = survey.LaneInMiddle(plan, plan.Tracks[i]);
                if (id < 0 || IsSubway(entities, nets[id])) continue;
                System.Numerics.Vector3 p = StationShape.ToMap(line, line.Map(new System.Numerics.Vector3(plan.At(plan.Tracks[i], 0f), 0f, 0f)));
                if (NoWires(entities, nets[id], new float2(p.X, p.Z))) any = r[i] = true;
            }
            return any ? r : null;
        }

        /// <summary>The track of this net that comes nearest to that place has no wires over it. When in doubt it has: then all is as ever.</summary>
        private static bool NoWires(EntityManager entities, Entity net, float2 at)
        {
            if (WiresAtStops(entities, net) is bool wires) return !wires;       // what lies there now may look otherwise once trains stop
            if (!entities.HasBuffer<Game.Net.SubLane>(net)) return false;
            DynamicBuffer<Game.Net.SubLane> lanes = entities.GetBuffer<Game.Net.SubLane>(net, true);
            Entity nearest = Entity.Null;
            float best = float.MaxValue;
            for (int i = 0; i < lanes.Length; i++)
            {
                Entity lane = lanes[i].m_SubLane;
                if (!entities.HasComponent<Curve>(lane) || !entities.HasComponent<PrefabRef>(lane)) continue;
                float far = MathUtils.Distance(entities.GetComponentData<Curve>(lane).m_Bezier.xz, at, out _);
                Entity prefab = entities.GetComponentData<PrefabRef>(lane).m_Prefab;
                if (far < 1.5f && IsWire(entities, prefab)) return false;
                if (far < best && entities.HasComponent<Game.Net.TrackLane>(lane)) { best = far; nearest = prefab; }
            }
            return nearest != Entity.Null && !HasWire(entities, nearest);
        }

        /// <summary>Whether this net has wires where trains stop, by the pieces it shows there (see StopLooks): these may be the game's own, with wires, although the
        /// rest of the track has none. Null when it shows the same there as anywhere, or when that is not the same for all of its tracks.</summary>
        private static bool? WiresAtStops(EntityManager entities, Entity net)
        {
            if (!entities.HasComponent<PrefabRef>(net)) return null;
            Entity prefab = entities.GetComponentData<PrefabRef>(net).m_Prefab;
            if (!entities.HasBuffer<NetGeometrySection>(prefab)) return null;
            bool with = false, without = false, always = false;
            DynamicBuffer<NetGeometrySection> sections = entities.GetBuffer<NetGeometrySection>(prefab, true);
            for (int i = 0; i < sections.Length; i++) Look(sections[i].m_Section, 0);
            return with == without || always ? (bool?)null : with;

            void Look(Entity section, int deep)
            {
                if (entities.HasBuffer<NetSectionPiece>(section))
                {
                    DynamicBuffer<NetSectionPiece> pieces = entities.GetBuffer<NetSectionPiece>(section, true);
                    bool track = false, stop = false;
                    for (int i = 0; i < pieces.Length; i++)
                    {
                        if (!entities.HasBuffer<NetPieceLane>(pieces[i].m_Piece)) continue;
                        DynamicBuffer<NetPieceLane> lanes = entities.GetBuffer<NetPieceLane>(pieces[i].m_Piece, true);
                        bool rails = false, wire = false;
                        for (int k = 0; k < lanes.Length; k++) { rails |= entities.HasComponent<TrackLaneData>(lanes[k].m_Lane); wire |= IsWire(entities, lanes[k].m_Lane) || HasWire(entities, lanes[k].m_Lane); }
                        track |= rails;
                        if (!rails || ((pieces[i].m_CompositionAny.m_Left | pieces[i].m_CompositionAny.m_Right) & CompositionFlags.Side.PrimaryStop) == 0) continue;
                        stop = true;
                        with |= wire;
                        without |= !wire;
                    }
                    always |= track && !stop;
                }
                if (deep > 3 || !entities.HasBuffer<NetSubSection>(section)) return;
                DynamicBuffer<NetSubSection> more = entities.GetBuffer<NetSubSection>(section, true);
                for (int i = 0; i < more.Length; i++) Look(more[i].m_SubSection, deep + 1);
            }
        }

        /// <summary>This kind of track comes with wires.</summary>
        private static bool HasWire(EntityManager entities, Entity lane)
        {
            if (!entities.HasBuffer<AuxiliaryNetLane>(lane)) return false;
            DynamicBuffer<AuxiliaryNetLane> more = entities.GetBuffer<AuxiliaryNetLane>(lane, true);
            for (int i = 0; i < more.Length; i++) if (IsWire(entities, more[i].m_Prefab)) return true;
            return false;
        }

        private static bool IsWire(EntityManager entities, Entity lane) => entities.HasComponent<UtilityLaneData>(lane) && (entities.GetComponentData<UtilityLaneData>(lane).m_UtilityTypes & UtilityTypes.Catenary) != 0;
    }
}
