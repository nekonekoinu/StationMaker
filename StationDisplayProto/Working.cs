using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
using Game.Net;
using Game.Prefabs;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using V3 = System.Numerics.Vector3;
using Vector3 = UnityEngine.Vector3;

namespace StationDisplayProto
{
    /// <summary>The game's own parts that turn a model into a station: stops, waiting areas, ways for people and a street connection.</summary>
    public static class Working
    {
        public static MarkerObjectPrefab Stop { get; private set; }
        /// <summary>The same for the underground; null when the game has none, then such tracks get no stops.</summary>
        public static MarkerObjectPrefab SubwayStop { get; private set; }
        public static MarkerObjectPrefab Door { get; private set; }
        public static AreaPrefab Waiting { get; private set; }
        public static AreaPrefab Square { get; private set; }
        public static AreaPrefab Paving { get; private set; }
        /// <summary>Cuts the ground away where it lies; the game's own buildings have it over steps that go down. Null when the game has none: then there are no stations in cuttings.</summary>
        public static AreaPrefab Pit { get; private set; }
        public static NetLanePrefab Way { get; private set; }
        private static NetLanePrefab s_Way1, s_Way2;
        /// <summary>The same with less room beside its middle: 1, 2 or 3 m wide.</summary>
        public static NetLanePrefab WayOf(int width) => (width <= 1 ? s_Way1 : width == 2 ? s_Way2 : null) ?? Way;
        public static NetPrefab Path { get; private set; }
        public static ServicePrefab Transportation { get; private set; }

        // For the place beside the square where buses and taxis drive in. The three first are needed for it, the others only look good.
        /// <summary>A lane for cars, one way, that is not seen and is joined to the street by the game.</summary>
        public static NetPrefab Drive { get; private set; }
        public static MarkerObjectPrefab BusStop { get; private set; }
        public static MarkerObjectPrefab TaxiStand { get; private set; }
        private static AreaPrefab Asphalt;
        public static SurfacePrefab Apron { get; private set; }
        public static SurfacePrefab Frontage { get; private set; }
        public static readonly Dictionary<BuildingPrefab, (float3 Outer, float3 Inner)[]> Openings =
            new Dictionary<BuildingPrefab, (float3, float3)[]>();
        public static readonly Dictionary<BuildingPrefab, Walkways.Ground> CourtPaths = new Dictionary<BuildingPrefab, Walkways.Ground>();
        private static NetLanePrefab WholeLine, BrokenLine;
        private static ObjectPrefab TaxiMark;
        public static bool Wheels => Drive != null && BusStop != null && TaxiStand != null;
        /// <summary>The same with a second lane beside it, along the kerb, where buses and taxis stop: for forecourts.</summary>
        public static NetPrefab DriveBay { get; private set; }
        /// <summary>The parts for buses, taxis and the underground that Find did not find, maybe only not yet; null = all are there.</summary>
        public static string Lacking { get; private set; }
        /// <summary>The game's own trees, lights, hedges and lawns that a forecourt is made of, by name; what the game lacks is left out.</summary>
        private static readonly Dictionary<string, ObjectPrefab> s_Things = new Dictionary<string, ObjectPrefab>();
        private static readonly Dictionary<string, NetLanePrefab> s_Strips = new Dictionary<string, NetLanePrefab>();
        private static readonly Dictionary<string, AreaPrefab> s_Covers = new Dictionary<string, AreaPrefab>();

        // For the way down to an underground that is added to a station; all of them are in the game's own stations of the underground.
        private static NetPrefab SubwayTrack, WayDown;
        private static MarkerObjectPrefab SubwayMiddle, Meet;
        /// <summary>A footpath that is not seen; null when the game has none, then the paths of the stations stay as they are.</summary>
        public static NetPrefab Unseen => WayDown;
        public static bool Underground => SubwayTrack != null && WayDown != null && SubwayMiddle != null && Meet != null && Pit != null;

        /// <summary>Null when everything is there, else what is missing.</summary>
        public static string Find(PrefabSystem prefabs)
        {
            Lacking = null;
            Shops.Find(prefabs);
            var missing = new List<string>();
            T Get<T>(string type, string name) where T : PrefabBase
            {
                if (prefabs.TryGetPrefab(new PrefabID(type, name), out PrefabBase p) && p is T t) return t;
                missing.Add(name);
                return null;
            }
            Stop = Get<MarkerObjectPrefab>("MarkerObjectPrefab", "Integrated Passenger Train Stop");
            SubwayStop = prefabs.TryGetPrefab(new PrefabID("MarkerObjectPrefab", "Integrated Subway Stop - Side"), out PrefabBase metro) ? metro as MarkerObjectPrefab : null;
            if (SubwayStop == null) Mod.Log.Warn("The game has no stop for the underground");
            Door = Get<MarkerObjectPrefab>("MarkerObjectPrefab", "Pedestrian Access Location");
            Waiting = Get<AreaPrefab>("SpacePrefab", "Hangaround Area");
            Square = Get<AreaPrefab>("SpacePrefab", "Walking Area");
            Paving = Get<AreaPrefab>("SurfacePrefab", "Pavement Surface 02");
            Pit = prefabs.TryGetPrefab(new PrefabID("SurfacePrefab", "Clip Surface"), out PrefabBase clip) ? clip as AreaPrefab : null;
            if (Pit == null) Mod.Log.Warn("The game has nothing that opens the ground");
            Way = Get<NetLanePrefab>("NetLanePrefab", "Pedestrian Lane 3");
            Path = Get<NetPrefab>("PathwayPrefab", "Pavement Path");
            Transportation = Get<ServicePrefab>("ServicePrefab", "Transportation");
            var less = new List<string>();
            T Maybe<T>(string type, string name) where T : PrefabBase
            {
                if (prefabs.TryGetPrefab(new PrefabID(type, name), out PrefabBase p) && p is T t) return t;
                less.Add(name);
                return null;
            }
            s_Way1 = Maybe<NetLanePrefab>("NetLanePrefab", "Pedestrian Lane 1");
            s_Way2 = Maybe<NetLanePrefab>("NetLanePrefab", "Pedestrian Lane 2");
            Drive = Maybe<NetPrefab>("PathwayPrefab", "Invisible Car Path - 1xOneway");
            BusStop = Maybe<MarkerObjectPrefab>("MarkerObjectPrefab", "Integrated Bus Stop");
            TaxiStand = Maybe<MarkerObjectPrefab>("MarkerObjectPrefab", "Integrated Taxi Stand");
            Asphalt = Maybe<AreaPrefab>("SurfacePrefab", "Pavement Surface 01");
            Openings.Clear();
            CourtPaths.Clear();
            if (Frontage == null && Paving != null && Paving.Has<RenderedArea>())
            {
                // Same finish as the small squares. Leave roads, bridges and
                // the game's shared pavement definition untouched.
                Frontage = PrefabBase.Create<SurfacePrefab>("StationDisplay Station Paving");
                RenderedArea paint = Frontage.AddComponentFrom(Paving.GetComponent<RenderedArea>());
                paint.m_DecalLayerMask = Game.Rendering.DecalLayers.Terrain;
                paint.m_EdgeNormal = 0f;
                paint.m_EdgeNoise = new float2(0f, 1f);
                paint.m_Roundness = .02f;
                paint.m_EdgeFadeRange = new float2(.99f, .98f);
            }
            if (Apron == null && Asphalt != null && Asphalt.Has<RenderedArea>())
            {
                // Only the small extension across the sidewalk can project onto
                // roads. Never change the shared surface or the station paving.
                Apron = PrefabBase.Create<SurfacePrefab>("StationDisplay Forecourt Asphalt");
                RenderedArea paint = Apron.AddComponentFrom(Asphalt.GetComponent<RenderedArea>());
                paint.m_DecalLayerMask = Game.Rendering.DecalLayers.Roads | Game.Rendering.DecalLayers.Terrain;
                paint.m_RendererPriority = math.max(10, paint.m_RendererPriority);
                paint.m_EdgeNormal = 0f;
                paint.m_EdgeNoise = new float2(0f, 1f);
                paint.m_Roundness = 0.02f;
                paint.m_EdgeFadeRange = new float2(0.99f, 0.98f);
            }
            WholeLine = Maybe<NetLanePrefab>("NetLaneGeometryPrefab", "EU Highway Edge Line");
            BrokenLine = Maybe<NetLanePrefab>("NetLaneGeometryPrefab", "EU Car Lane Line");
            TaxiMark = Maybe<ObjectPrefab>("StaticObjectPrefab", "TaxiLogoGround01");
            DriveBay = Maybe<NetPrefab>("PathwayPrefab", "Invisible Car Path - 1xOneway 1xBay");
            s_Things.Clear(); s_Strips.Clear(); s_Covers.Clear();
            foreach (string name in Walkways.AllThings) { ObjectPrefab o = Maybe<ObjectPrefab>("StaticObjectPrefab", name); if (o != null) s_Things[name] = o; }
            foreach (string name in Walkways.AllStrips) { NetLanePrefab o = Maybe<NetLanePrefab>("NetLaneGeometryPrefab", name); if (o != null) s_Strips[name] = o; }
            foreach (string name in Walkways.AllCovers) { AreaPrefab o = Maybe<AreaPrefab>("SurfacePrefab", name); if (o != null) s_Covers[name] = o; }
            SubwayTrack = Maybe<NetPrefab>("TrackPrefab", "Double Subway Track");
            WayDown = Maybe<NetPrefab>("PathwayPrefab", "Invisible Pedestrian Path");
            SubwayMiddle = Maybe<MarkerObjectPrefab>("MarkerObjectPrefab", "Integrated Subway Stop - Middle");
            Meet = Maybe<MarkerObjectPrefab>("MarkerObjectPrefab", "Pedestrian Spawn Location");
            if (less.Count > 0) Lacking = string.Join(", ", less);
            return missing.Count == 0 ? null : string.Join(", ", missing);
        }

        public static float3 F(V3 v) => new float3(v.X, v.Y, v.Z);

        public struct Part { public AreaPrefab Prefab; public float3[] Nodes; public bool OnGround; }

        /// <summary>All areas of a station, in the building's coordinates.</summary>
        public static List<Part> Areas(Walkways w)
        {
            var r = new List<Part>();
            foreach (V3[] a in w.Waiting) r.Add(new Part { Prefab = Waiting, Nodes = Array.ConvertAll(a, F) });
            foreach (V3[] a in w.Squares) r.Add(new Part { Prefab = Square, Nodes = Array.ConvertAll(a, F), OnGround = true });
            foreach (V3[] a in w.Floors.Count > 0 || w.OnRoad ? w.Floors : w.Squares) r.Add(new Part { Prefab = Paving, Nodes = Array.ConvertAll(a, F), OnGround = true });
            if (Pit != null) foreach (V3[] a in w.Pits) r.Add(new Part { Prefab = Pit, Nodes = Array.ConvertAll(a, F), OnGround = true });
            if (Asphalt != null) foreach (V3[] a in w.Streets) r.Add(new Part { Prefab = Asphalt, Nodes = Array.ConvertAll(a, F), OnGround = true });
            foreach (var (name, a) in w.Covers) if (s_Covers.TryGetValue(name, out AreaPrefab cover)) r.Add(new Part { Prefab = cover, Nodes = Array.ConvertAll(a, F), OnGround = true });
            foreach (V3[] a in w.Kerbs) r.Add(new Part { Prefab = Waiting, Nodes = Array.ConvertAll(a, F) });
            return r;
        }

        public static Bezier4x3 Curve(Walkways.Ground p) => new Bezier4x3(F(p.A), F(p.B), F(p.C), F(p.D));
        public static Bezier4x3 Curve(Walkways.Way p) => new Bezier4x3(F(p.A), F(p.B), F(p.C), F(p.D));

        /// <summary>One of the lanes for buses and taxis and what it is made of. Where the game lacks the one with a bay, buses stop on the only lane.</summary>
        public static NetPrefab Lane(Walkways.Way p, out Bezier4x3 c)
        {
            c = Curve(p);
            if (!p.Bay) return Drive;
            if (DriveBay != null) return DriveBay;
            c += new float3(0f, 0f, Forecourt.Aside);
            return Drive;
        }

        /// <summary>With several halls, their paths may leave in any direction: the track bends.</summary>
        private static BuildingAccessType Access(Walkways w)
        {
            bool back = false;
            foreach (Walkways.Ground p in w.Paths)
            {
                V3 d = V3.Normalize(new V3(p.D.X - p.A.X, 0f, p.D.Z - p.A.Z));
                if (math.abs(d.Z) < 0.8f) return BuildingAccessType.All;
                back |= d.Z < 0f;
            }
            return back ? BuildingAccessType.FrontAndBack : BuildingAccessType.Front;
        }

        /// <summary>Makes the prefab a building that works as a station. The game itself puts stops and ways in place when the building is made; areas and paths it wants ordered, see DisplaySystem.Place.</summary>
        public static BuildingPrefab MakeBuilding(Walkways w, int served)
        {
            var b = ScriptableObject.CreateInstance<BuildingPrefab>();
            b.m_LotWidth = w.LotW;
            b.m_LotDepth = w.LotD;
            b.m_AccessType = w.Paths.Count > (w.Back ? 2 : 1) ? Access(w) : w.Back ? BuildingAccessType.FrontAndBack : BuildingAccessType.Front;    // the game joins paths to streets only on these sides
            b.AddComponent<TransportStation>().m_ComfortFactor = 0.5f;
            bool wheels = Wheels && w.Drives.Count > 0;
            Services.Equip(b, Transportation, served, wheels);
            Fill(b, w, wheels, Enumerable.Empty<ObjectSubObjectInfo>(), Enumerable.Empty<ObjectSubNetInfo>());
            return b;
        }

        /// <summary>
        /// What is added to a station later: a building of its own that the game counts to the station. The game's tool puts all of its parts in place.
        /// Under the ground everything is as in the game's own stations: where people come from the foot of the stair to the platform nothing is
        /// seen, the game joins the "spawn locations" of one group.
        /// </summary>
        public static BuildingPrefab MakeAnnex(Annex a, Walkways w)
        {
            var b = ScriptableObject.CreateInstance<BuildingPrefab>();
            b.m_LotWidth = w.LotW;
            b.m_LotDepth = w.LotD;
            b.m_AccessType = BuildingAccessType.Front;
            bool subway = a.What == Annex.Kind.Subway;
            b.AddComponent<TransportStation>().m_ComfortFactor = subway ? 0.2f : 0.1f;
            Services.Equip(b, subway);
            var objects = new List<ObjectSubObjectInfo>();
            var nets = new List<ObjectSubNetInfo>();
            if (subway && Underground)
            {
                const int group = 1;        // as the game's own underground beside a railway station
                objects.AddRange(a.Halts().Select(p => new ObjectSubObjectInfo { m_Object = SubwayMiddle, m_Position = F(p), m_Rotation = quaternion.identity, m_ParentMesh = 0, m_Probability = 100 }));
                objects.AddRange(a.Meets().Select(p => new ObjectSubObjectInfo { m_Object = Meet, m_Position = F(p), m_Rotation = quaternion.RotateY(math.PI), m_ParentMesh = 0, m_GroupIndex = group, m_Probability = 100 }));
                int node = w.Paths.Count * 2;
                nets.Add(new ObjectSubNetInfo { m_NetPrefab = SubwayTrack, m_BezierCurve = NetUtils.StraightCurve(F(a.TrackA), F(a.TrackB)), m_NodeIndex = new int2(node, node + 1), m_ParentMesh = new int2(0, 0), m_Upgrades = Array.Empty<NetPieceRequirements>() });
                nets.Add(new ObjectSubNetInfo { m_NetPrefab = WayDown, m_BezierCurve = NetUtils.StraightCurve(F(a.Begin), F(a.Bottom)), m_NodeIndex = new int2(node + 2, node + 3), m_ParentMesh = new int2(-1, 0), m_Upgrades = Array.Empty<NetPieceRequirements>() });
            }
            Fill(b, w, Wheels && w.Drives.Count > 0, objects, nets);
            return b;
        }

        /// <summary>Stops, ways, areas and lanes, as the walkways tell, and what else there is.</summary>
        private static void Fill(BuildingPrefab b, Walkways w, bool wheels, IEnumerable<ObjectSubObjectInfo> moreObjects, IEnumerable<ObjectSubNetInfo> moreNets)
        {
            if (wheels && w.DriveOpenings.Count != 0)
            {
                Openings[b] = w.DriveOpenings.Select(o => (F(o.Outer), F(o.Inner))).ToArray();
                if (w.Paths.Count > 0) CourtPaths[b] = w.Paths[0];
            }
            if (w.Drives.Count > 0 && !w.ToBuses) Mod.Log.Warn("No way from the square to the buses");
            ObjectSubObjectInfo Put(ObjectPrefab o, Walkways.Place p, int mesh) => new ObjectSubObjectInfo { m_Object = o, m_Position = F(p.P), m_Rotation = quaternion.RotateY(p.Heading), m_ParentMesh = mesh, m_Probability = 100 };
            b.AddComponent<ObjectSubObjects>().m_SubObjects = w.Stops.Where(p => !p.Subway || SubwayStop != null).Select(p => Put(p.Subway ? SubwayStop : Stop, p, 0)).Concat(w.Doors.Select(p => Put(Door, p, -1)))
                .Concat(wheels ? w.Buses.Select(p => Put(BusStop, p, -1)).Concat(w.Taxis.Select(p => Put(TaxiStand, p, -1))) : Enumerable.Empty<ObjectSubObjectInfo>())
                .Concat(TaxiMark != null ? w.Marks.Select(p => Put(TaxiMark, p, -1)) : Enumerable.Empty<ObjectSubObjectInfo>())
                .Concat(w.Things.Where(t => s_Things.ContainsKey(t.Name)).Select(t => Thing(t.Name, F(t.P), quaternion.RotateY(t.Heading), -1))).Concat(moreObjects).ToArray();

            b.AddComponent<ObjectSubLanes>().m_SubLanes = w.Ways.Select((p, i) => new ObjectSubLaneInfo
            {
                m_LanePrefab = w.Widths == null ? Way : WayOf(w.Widths[i]),
                m_BezierCurve = new Bezier4x3(F(p.A), F(p.B), F(p.C), F(p.D)),
                m_NodeIndex = new int2(p.From, p.To),
                m_ParentMesh = new int2(0, 0),
            }).Concat(Lines(w)).ToArray();

            b.AddComponent<ObjectSubAreas>().m_SubAreas = Areas(w).Select(a => new ObjectSubAreaInfo
            {
                m_AreaPrefab = a.Prefab,
                m_NodePositions = a.Nodes,
                m_ParentMeshes = a.Nodes.Select(_ => a.OnGround ? -1 : 0).ToArray(),
            }).ToArray();

            ObjectSubNets nets = b.AddComponent<ObjectSubNets>();
            nets.m_SubNets = w.Paths.Select((p, i) => new ObjectSubNetInfo
            {
                m_NetPrefab = Path,
                m_BezierCurve = Curve(p),
                m_NodeIndex = new int2(i * 2, i * 2 + 1),
                m_ParentMesh = new int2(-1, -1),
                m_Upgrades = Array.Empty<NetPieceRequirements>(),
            }).Concat(wheels ? w.Drives.Select(p => new ObjectSubNetInfo
            {
                m_NetPrefab = Lane(p, out Bezier4x3 c),
                m_BezierCurve = c,
                m_NodeIndex = new int2(p.From, p.To) + w.Paths.Count * 2,
                m_ParentMesh = new int2(-1, -1),
                m_Upgrades = Array.Empty<NetPieceRequirements>(),
            }) : Enumerable.Empty<ObjectSubNetInfo>()).Concat(moreNets).ToArray();
        }

        private static ObjectSubObjectInfo Thing(string name, float3 at, quaternion turn, int mesh)
        {
            var o = new ObjectSubObjectInfo { m_Object = s_Things[name], m_Position = at, m_Rotation = turn, m_ParentMesh = mesh, m_Probability = 100 };
            if (name != Walkways.Tree) return o;
            // full grown from the first day, and it stays so; without this the game begins with a seedling. Not all of them are equally old.
            o.m_Age = 0.30f + 0.02f * (((int)math.floor(at.x * 3f) * 7 + (int)math.floor(at.z * 3f) * 13 & 0x7fffffff) % 10);
            o.m_PreserveAge = true;
            return o;
        }

        /// <summary>Where the game's own trees, benches and so on stand on a building, by its prefab; in the building's coordinates.</summary>
        public static readonly Dictionary<BuildingPrefab, float3[]> Standing = new Dictionary<BuildingPrefab, float3[]>();

        /// <summary>Puts what stands in the model (Mesh.Things) on the building. at, turn: where the model is in it.</summary>
        public static void Put(BuildingPrefab b, IEnumerable<Stand> things, float3 at, quaternion turn)
        {
            var own = new List<ObjectSubObjectInfo>();
            foreach (Stand t in things)
            {
                if (!s_Things.ContainsKey(t.Name)) continue;
                float3 p = at + math.rotate(turn, F(t.P)), d = math.rotate(turn, F(t.D));
                own.Add(Thing(t.Name, p, quaternion.RotateY(math.atan2(d.x, d.z)), p.y < 0.03f ? -1 : 0));     // -1: on the ground, whatever its height is there
            }
            ObjectSubObjects all = b.GetComponent<ObjectSubObjects>();
            if (own.Count > 0) all.m_SubObjects = all.m_SubObjects.Concat(own).ToArray();
            var ours = new HashSet<ObjectPrefab>(s_Things.Values);
            float3[] places = all.m_SubObjects.Where(o => ours.Contains(o.m_Object)).Select(o => o.m_Position).ToArray();
            if (places.Length > 0) Standing[b] = places;
        }

        /// <summary>White lines on the asphalt.</summary>
        private static IEnumerable<ObjectSubLaneInfo> Lines(Walkways w)
        {
            int node = w.Ways.Count == 0 ? 0 : w.Ways.Max(p => math.max(p.From, p.To)) + 1;
            // Crosswalks are pedestrian lanes too. Giving each its own pair of
            // unused nodes leaves two isolated islands in ConnectionWarningSystem.
            s_Strips.TryGetValue(Walkways.Zebra, out NetLanePrefab zebra);
            bool walkable = zebra != null && zebra.Has<Game.Prefabs.PedestrianLane>();
            foreach (Walkways.Strip s in w.CourtWalk)
            {
                bool crossing = s.Name == Walkways.Zebra;
                var curve = new Bezier4x3(F(s.A), F(s.B), F(s.C), F(s.D));
                yield return new ObjectSubLaneInfo { m_LanePrefab = crossing && walkable ? zebra : Way,
                    m_BezierCurve = curve, m_NodeIndex = new int2(node, node + 1), m_ParentMesh = new int2(0, 0) };
                node++;
            }
            if (w.CourtWalk.Count != 0) node++;
            // Some road packs provide paint only. Keep the walking lane above.
            if (zebra != null && !walkable)
                foreach (Walkways.Strip s in w.CourtWalk.Where(p => p.Name == Walkways.Zebra))
                {
                    yield return new ObjectSubLaneInfo { m_LanePrefab = zebra, m_BezierCurve = new Bezier4x3(F(s.A), F(s.B), F(s.C), F(s.D)), m_NodeIndex = new int2(node, node + 1), m_ParentMesh = new int2(-1, -1) };
                    node += 2;
                }
            foreach (var (a, b, broken) in w.Lines)
            {
                NetLanePrefab lane = broken ? BrokenLine : WholeLine;
                if (lane == null) continue;
                yield return new ObjectSubLaneInfo { m_LanePrefab = lane, m_BezierCurve = NetUtils.StraightCurve(F(a), F(b)), m_NodeIndex = new int2(node, node + 1), m_ParentMesh = new int2(-1, -1) };
                node += 2;
            }
            foreach (Walkways.Strip s in w.Strips)
            {
                if (!s_Strips.TryGetValue(s.Name, out NetLanePrefab lane)) continue;
                yield return new ObjectSubLaneInfo { m_LanePrefab = lane, m_BezierCurve = new Bezier4x3(F(s.A), F(s.B), F(s.C), F(s.D)), m_NodeIndex = new int2(node, node + 1), m_ParentMesh = new int2(-1, -1) };
                node += 2;
            }
        }
    }
}
