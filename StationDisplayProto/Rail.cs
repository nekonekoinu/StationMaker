using System.Collections.Generic;
using Game.Net;
using Game.Prefabs;
using StationStudio;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>Ordinary railways and the underground: the game lays, marks and signals both in the same way, so stations can be made along either, and along both at once.</summary>
    public static class Rail
    {
        public const Layer Any = Layer.TrainTrack | Layer.SubwayTrack;

        public static bool IsSubway(EntityManager entities, Entity net)
        {
            if (!entities.Exists(net) || !entities.HasComponent<PrefabRef>(net)) return false;
            Entity prefab = entities.GetComponentData<PrefabRef>(net).m_Prefab;
            return entities.HasComponent<NetData>(prefab) && (entities.GetComponentData<NetData>(prefab).m_RequiredLayers & Layer.SubwayTrack) != 0;
        }

        /// <summary>Which of the station's tracks belong to the underground; null when none does.</summary>
        public static bool[] Kinds(EntityManager entities, Survey survey, Layout plan, List<Entity> nets)
        {
            var r = new bool[plan.Tracks.Length];
            bool any = false;
            for (int i = 0; i < r.Length; i++) foreach (int id in survey.Lanes(plan, new[] { plan.Tracks[i] })) if (IsSubway(entities, nets[id])) any = r[i] = true;
            return any ? r : null;
        }
    }
}
