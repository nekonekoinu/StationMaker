using System.Collections.Generic;
using System.Linq;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// How many cars fit beside a platform. Trains stop with their middle at the middle of the station (the game lets them run
    /// on half their length), so what counts is the plain length. The ordinary train is measured in the game: the distance
    /// between couplings, as the game itself adds it up.
    /// </summary>
    public static class TrainLengths
    {
        /// <summary>16 cars of an N700S are 404 m.</summary>
        private const float HighSpeedCar = 25.25f;

        private static float s_Car = 25f;       // of the game's own passenger train
        private static int s_Cars;              // in that train; 0 = not measured
        private static float s_SubwayCar = 18f;     // the same for the underground
        private static int s_SubwayCars;
        private static bool s_Looked;

        public static void Measure(EntityManager em, PrefabSystem prefabs)
        {
            if (s_Looked) return;
            s_Looked = true;
            var found = new List<(string Name, int Cars, float Length)>();
            var metro = new List<(string Name, int Cars, float Length)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>(), ComponentType.ReadOnly<TrainEngineData>(), ComponentType.ReadOnly<TrainData>(), ComponentType.ReadOnly<PublicTransportVehicleData>());
            using NativeArray<Entity> engines = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in engines)
            {
                TransportType kind = em.GetComponentData<PublicTransportVehicleData>(e).m_TransportType;
                if (kind != TransportType.Train && kind != TransportType.Subway || !em.HasBuffer<VehicleCarriageElement>(e)) continue;
                int cars = 1;
                float length = math.csum(em.GetComponentData<TrainData>(e).m_AttachOffsets);
                foreach (VehicleCarriageElement c in em.GetBuffer<VehicleCarriageElement>(e, true))
                {
                    if (c.m_Prefab == Entity.Null || !em.HasComponent<TrainData>(c.m_Prefab)) continue;
                    cars += c.m_Count.y;
                    length += c.m_Count.y * math.csum(em.GetComponentData<TrainData>(c.m_Prefab).m_AttachOffsets);
                }
                (kind == TransportType.Subway ? metro : found).Add((prefabs.GetPrefabName(e), cars, length));
            }
            foreach (string own in new[] { "NA_TrainPassengerEngine01", "EU_TrainPassengerEngine01" })
                foreach (var t in found)
                    if (t.Name == own && t.Length > 5f * t.Cars) { s_Cars = t.Cars; s_Car = t.Length / t.Cars; }
            foreach (var t in metro) if ((s_SubwayCars == 0 || t.Name == "SubwayEngine01") && t.Length > 5f * t.Cars) { s_SubwayCars = t.Cars; s_SubwayCar = t.Length / t.Cars; }
            Mod.Log.Info($"Underground car {s_SubwayCar:0.00} m, {s_SubwayCars} in a train: " + string.Join(", ", metro.OrderBy(t => t.Name).Take(20).Select(t => $"{t.Name} {t.Cars} cars {t.Length:0.0} m")));
            Mod.Log.Info($"Ordinary car {s_Car:0.00} m, {s_Cars} in a train. {found.Count} passenger trains: " + string.Join(", ", found.OrderBy(t => t.Name).Take(60).Select(t => $"{t.Name} {t.Cars} cars {t.Length:0.0} m")));
        }

        /// <summary>For the cursor and the panel.</summary>
        public static string Guide(float metres, bool metro = false)
        {
            if (metro) { int n = (int)((metres + 0.5f) / s_SubwayCar); return Mod.Japanese ? $"収まる目安　地下鉄の列車 {n} 両" : En($"Room for about {n} subway cars"); }
            // a train drawn a few centimetres longer than the platform still counts
            int ordinary = (int)((metres + 0.5f) / s_Car), fast = (int)((metres + 0.5f) / HighSpeedCar);
            return Mod.Japanese
                ? $"収まる目安　標準の列車 {ordinary} 両 ／ 新幹線 {fast} 両"
                : En($"Room for about {ordinary} standard / {fast} high-speed train cars");
        }

        public static string Short(float metres, bool metro = false)
        {
            if (metro) { int n = (int)((metres + 0.5f) / s_SubwayCar); return Mod.Japanese ? $"地下鉄 {n} 両" : En($"{n} subway cars"); }
            int ordinary = (int)((metres + 0.5f) / s_Car), fast = (int)((metres + 0.5f) / HighSpeedCar);
            return Mod.Japanese ? $"標準 {ordinary} 両 ／ 新幹線 {fast} 両" : En($"{ordinary} standard / {fast} high-speed cars");
        }

        /// <summary>The game's own train, when it is longer than the platform; otherwise null.</summary>
        public static string TooShort(float metres, bool metro = false)
        {
            if (metro)
            {
                if (s_SubwayCars == 0 || s_SubwayCars * s_SubwayCar <= metres + 0.5f) return null;
                return Mod.Japanese ? $"注意：本体の地下鉄の列車（{s_SubwayCars} 両・{s_SubwayCars * s_SubwayCar:0} m）は、ホームからはみ出します" : En($"Note: the game's own subway train ({s_SubwayCars} cars, {s_SubwayCars * s_SubwayCar:0} m) is longer than the platforms");
            }
            if (s_Cars == 0 || s_Cars * s_Car <= metres + 0.5f) return null;
            return Mod.Japanese
                ? $"注意：本体の旅客列車（{s_Cars} 両・{s_Cars * s_Car:0} m）は、ホームからはみ出します"
                : En($"Note: the game's own passenger train ({s_Cars} cars, {s_Cars * s_Car:0} m) is longer than the platforms");
        }
    }
}
