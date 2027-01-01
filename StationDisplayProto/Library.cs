using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Colossal.IO.AssetDatabase;
using Colossal.Mathematics;
using Game.Prefabs;
using Game.Prefabs.Effects;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Hash128 = Colossal.Hash128;
using Mesh = UnityEngine.Mesh;
using Picture = StationStudio.GamePicture;

namespace StationDisplayProto
{
    /// <summary>Turns generated stations into the game's own assets and prefabs.</summary>
    public static partial class Library
    {
        private const int Lods = 3;

        private static Task s_Register;
        private static Task<List<Picture>> s_Pictures;
        private static Task<Built>[] s_Models;
        private static SurfaceAsset[] s_Surfaces;
        private static SurfaceAsset s_RoofDark;
        private static SurfaceAsset[] s_Glass;      // one per Variant.Glasses
        private static Picture s_Plate, s_Tablet;   // the station sign without a name; that of the classic building
        private static Dictionary<string, TextureAsset> s_Textures;
        private static string s_FirstLanguage;      // of the signs as they are written to disk
        private static EffectPrefab s_PlatformLight, s_RoomLight, s_HallLight;

        /// <summary>A generated station, before the game knows about it.</summary>
        public sealed class Built { public GameModel[] Models; public List<Lamp> Lamps; public List<Belt> Belts; public List<Stand> Things; public int[] Widths /* of the lanes for people, see Elbow */; public Built Shop /* a building of its own beside it */, Tower /* and one on it */; public Built[] Rows /* and the shops under the tracks */, Passages /* and the covered ways to other stations */; public Dictionary<string, Built> Posts /* the columns that are things of their own, by Post.Kind */; public long Milliseconds; /* brings colours or pictures of its own; null = the usual ones */ public Recipe Look; /* the files of its models */ public List<(string Name, long Size)> Files = new List<(string, long)>(); /* they are there from the last time, see Kept */ public bool Kept; /* where they are in the building */ public Bounds3? Around; }

        /// <summary>What has to be put right in the game's own data of a station, see DisplaySystem.Settle.</summary>
        public sealed class Info
        {
            public StationShape Shape;
            public Bounds3 Bounds;
            // Escalators and decorative paving in the building's coordinates.
            public Belt[] Belts;
            public float3[][] Frontage;
            public StationStudio.Walkways.Facing[] Facing;
            /// <summary>The store that is placed with it, or null.</summary>
            public BuildingPrefab Shop;
            /// <summary>The storeys over it, when they are a building of their own, or null.</summary>
            public BuildingPrefab Tower;
            public Bounds3 TowerBounds;
            /// <summary>The shops under the tracks when companies move in there, one building for each company.</summary>
            public BuildingPrefab[] Rows = Array.Empty<BuildingPrefab>();
            public Bounds3[] RowBounds;
            /// <summary>The buildings that stand in the same place as the station and go with it.</summary>
            public IEnumerable<(BuildingPrefab Prefab, Bounds3 Bounds, bool Below)> Lodgers()
            {
                if (Tower != null) yield return (Tower, TowerBounds, false);
                for (int i = 0; i < Rows.Length; i++) yield return (Rows[i], RowBounds[i], true);
            }
            /// <summary>The covered ways to other stations, see CoveredWays.cs.</summary>
            public CoveredWay[] Passages = Array.Empty<CoveredWay>();
            public int[] Widths;
            /// <summary>The columns that are things of their own, see PostThings.cs, and where they stand in the station's coordinates.</summary>
            public (StaticObjectPrefab Prefab, Post Post)[] Posts = Array.Empty<(StaticObjectPrefab, Post)>();
            public Game.Objects.Transform[] PostPlaces = Array.Empty<Game.Objects.Transform>();
            /// <summary>What levels the ground under its halls, see Grounds.cs.</summary>
            public (StaticObjectPrefab Prefab, LevelGround At)[] Grounds = Array.Empty<(StaticObjectPrefab, LevelGround)>();
            /// <summary>Where the station was built. It may stand somewhere else by now, see MovedStations.cs.</summary>
            public Game.Objects.Transform Built;
        }

        private static readonly Dictionary<StaticObjectPrefab, Info> s_Infos = new Dictionary<StaticObjectPrefab, Info>();

        /// <summary>Null for the samples.</summary>
        public static Info Of(StaticObjectPrefab p) => s_Infos.TryGetValue(p, out Info i) ? i : null;

        public static bool Ready => s_Register.IsCompleted && s_Pictures.IsCompleted && s_Models.All(t => t.IsCompleted) && s_AnnexModels.All(t => t.IsCompleted) && s_Cleaned.IsCompleted;

        /// <summary>Everything that needs no Unity object runs beside the game's start.</summary>
        public static void Start()
        {
            s_FirstLanguage = Settings.Language;
            Workroom.Keep = true;       // until Create has the models
            try { s_Register = StationDb.Register(); }
            catch (Exception e) { s_Register = Task.FromException(e); }
            Plugins.Start();
            s_Pictures = Task.Run(() => ReadPictures(null));
            s_Models = Variant.All.Select(v => Build(v.Spec)).ToArray();
            s_AnnexModels = Annex.All.Select(a => Build(l => a.Build(l), null, mesh => Elbow.Widths(mesh, a.Ways()))).ToArray();
            s_Cleaned = Task.Run(() => { try { Plugins.Wait(); s_Register.Wait(); Kept.Clean(); } catch (Exception e) { Mod.Log.Warn(e, "Could not look through the models of earlier sessions"); } });
        }
        private static Task s_Cleaned;

        public static Task<Built> Build(StationSpec spec) => Build(l => ModernStation.Build(spec, l));
        /// <summary>For one that was made before: with the files of the last time when they still fit.</summary>
        public static Task<Built> Rebuild(StationShape shape) => Task.Run(() => Kept.Find(shape) is Built b ? Task.FromResult(b) : Build(shape));
        public static Task<Built> Build(StationShape shape)
        {
            Task<Built> station = Build(l => ModernStation.Build(shape, l), shape.Spec.Look, shape.Works && shape.Guest == null ? mesh => Elbow.Widths(mesh, new Walkways(shape)) : (Func<StationStudio.Mesh, int[]>)null);
            if (shape.Mall != null && shape.Mall.Apart) station = WithShop(station, shape);
            if (shape.TowerApart) station = WithTower(station, shape);
            if (shape.Dress != null && shape.Dress.Let) station = WithRows(station, shape);
            if (shape.Passages != null) station = WithPassages(station, shape);
            return shape.Dress?.Posts != null ? WithPosts(station, shape) : station;
        }

        /// <summary>So many models are made at a time. More do not get done sooner, as the main thread takes about a fifth of a second for each station, and all of them need room.</summary>
        private static readonly int Abreast = Math.Min(Math.Max(Environment.ProcessorCount - 2, 2), 8);
        private static readonly SemaphoreSlim s_Benches = new SemaphoreSlim(Abreast);

        private static Task<Built> Build(Func<int, StationStudio.Mesh> make, Recipe look = null, Func<StationStudio.Mesh, int[]> widths = null) => Task.Run(async () =>
        {
            await s_Benches.WaitAsync().ConfigureAwait(false);
            Workroom room = Workroom.Borrow();
            try
            {
                if (look != null && ArtOf(look) == null) look = null;
                var clock = Stopwatch.StartNew();
                var b = new Built { Models = new GameModel[Lods], Look = look };
                for (int l = 0; l < Lods; l++)
                {
                    room.Open();
                    StationStudio.Mesh mesh = make(l);
                    room.Close();
                    if (l == 0) { b.Lamps = mesh.Lamps; b.Belts = mesh.Belts; b.Things = mesh.Things; b.Widths = widths?.Invoke(mesh); }
                    b.Models[l] = GameModel.From(mesh, look, l, room);
                }
                b.Milliseconds = clock.ElapsedMilliseconds;
                return b;
            }
            finally { Workroom.Return(room); s_Benches.Release(); }
        });

        /// <summary>The game has the models of a station: what it was made from is not needed any more, only what Kept writes down.</summary>
        private static void Forget(Built b)
        {
            if (b == null) return;
            foreach (GameModel m in b.Models) foreach (GamePart p in m.Parts) p.Forget();
            Forget(b.Shop); Forget(b.Tower);
            if (b.Rows != null) foreach (Built r in b.Rows) Forget(r);
            if (b.Passages != null) foreach (Built p in b.Passages) Forget(p);
            if (b.Posts != null) foreach (Built p in b.Posts.Values) Forget(p);
        }

        public static void WaitReady()
        {
            try { Task.WaitAll(new Task[] { s_Register, s_Pictures }.Concat(s_Models).Concat(s_AnnexModels).Append(s_Cleaned).ToArray(), 60000); }
            catch (AggregateException) { /* Create tells of what it cannot do without */ }
        }

        /// <summary>The sign atlas before any words are drawn into it.</summary>
        public static byte[] SignPixels() => ReadPictures("Sign.c")[0].Data;

        private static List<Picture> ReadPictures(string only)
        {
            using Stream s = typeof(Library).Assembly.GetManifestResourceStream("textures.bin");
            List<Picture> list = Picture.ReadAll(s, only);
            if (only != null) return list;
            Picture signs = list.Single(p => p.Name == "Sign.c");
            signs.Data = Signs.DrawAtlas(signs.Data, s_FirstLanguage, out signs.Mips);
            signs.H = SignArt.AtlasH;
            signs.Format = 1;
            s_Plate = new Picture { Name = "Name.c", Format = 1, Srgb = true, W = SignArt.PlateW, H = SignArt.PlateH };
            s_Plate.Data = Signs.DrawPlate(null, s_FirstLanguage, false, out s_Plate.Mips);
            list.Add(s_Plate);
            return list;
        }

        private static AssetDatabase<StationDb> Db => AssetDatabase<StationDb>.instance;

        /// <summary>What a thing's file is called. No dots: the game takes what follows one for the kind of file and refuses it. The ids of patterns out of plugins have some,
        /// and since 0.58.0 the columns are named after the pattern: up to 0.62.0 no elevated station could be built with these.</summary>
        internal static string FileName(string name) => name.Replace('.', '_');

        private static T Add<T>(string folder, string name) where T : IAssetData
            => Db.AddAsset<T>(AssetDataPath.Create(folder, FileName(name), EscapeStrategy.None), Hash128.CreateGuid("StationDisplayProto/" + folder + "/" + name + "/" + typeof(T).Name));

        // ------------------------------------------------------------ pictures and materials

        private static TextureAsset MakeTexture(Picture p) => MakeTexture(p, p.Name.Replace('.', '_'));

        private static TextureAsset MakeTexture(Picture p, string name)
        {
            TextureFormat format = p.Format == 1 ? TextureFormat.DXT1 : p.Format == 5 ? TextureFormat.DXT5 : TextureFormat.RGBA32;
            var t = new Texture2D(p.W, p.H, format, p.Mips, !p.Srgb)
            {
                name = p.Name,
                filterMode = p.Name.StartsWith("Palette") ? FilterMode.Point : FilterMode.Trilinear,
                wrapMode = p.Name.StartsWith("Sign") || p.Name.StartsWith("Name") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat,
                anisoLevel = p.Mips > 1 ? 16 : 1,
            };
            t.LoadRawTextureData(p.Data);
            t.Apply(false, false);
            var asset = Add<TextureAsset>("Textures", name);
            asset.SetData(t);
            asset.Save(true);
            asset.Unload(true);
            return asset;
        }

        private static SurfaceAsset[] MakeSurfaces()
        {
            Dictionary<string, TextureAsset> tex = s_Textures = s_Pictures.Result.ToDictionary(p => p.Name, p => MakeTexture(p));
            tex["Name.m"] = tex["Sign.m"];
            Signs.SetAtlas(tex["Sign.c"], s_FirstLanguage);
            var surfaces = new SurfaceAsset[GameMaterials.Groups.Length];
            for (int g = 0; g < GameMaterials.Usual; g++) surfaces[g] = MakeSurface(g, GameMaterials.Groups[g], Variant.Glasses[Variant.ToolGlass], tex);
            for (int g = GameMaterials.Own; g < surfaces.Length; g++) surfaces[g] = surfaces[GameMaterials.GroupOf(Mat.Concrete)];      // never seen: only for a plugin whose picture fails at the last moment
            s_Glass = Variant.Glasses.Select((c, i) => i == Variant.ToolGlass ? surfaces[GameMaterials.Glass] : MakeSurface(GameMaterials.Glass, "Glass" + i, c, tex)).ToArray();
            s_RoofDark = MakeSurface(GameMaterials.GroupOf(Mat.RoofDark), nameof(Mat.RoofDark), default, tex);
            return surfaces;
        }

        /// <summary>The lines of light under ceilings, as strong as the user chose them in the game (0.1.4), when four channels added up to 16 times.</summary>
        private const float LineLight = 16f;

        private static SurfaceAsset MakeSurface(int g, string group, Color glass, Dictionary<string, TextureAsset> tex)
        {
            {
                string template = g == GameMaterials.Glass ? "DefaultGlass" : "Default";
                Material source = AssetDatabase.global.resources.materialLibrary.GetMaterial(template);
                if (source == null) throw new Exception("The game has no material template " + template);
                var keywords = new HashSet<string>(source.shaderKeywords.Where(k => k != "ENABLE_VT"));     // the glass shader exists only with refraction; dropping that keyword changes nothing
                var textures = new Dictionary<string, TextureAsset>();
                var colors = new Dictionary<string, Color>();
                var floats = new Dictionary<string, float>();
                if (g == GameMaterials.Glass)
                {
                    // Must be set: the template's own mask is a picture of a mopped floor, whose streaks blurred the view like brush strokes (up to 0.1.4).
                    textures["_MaskMap"] = tex["Glass.m"];
                    textures["_NormalMap"] = tex["Flat.n"];
                    colors["_BaseColor"] = glass;
                    colors["Color_b691fc2629c043449a5a20d568cfa7bb"] = Color.white;
                    floats["Vector1_8e366ffa9d1246a7bb0c0e9c44f5879c"] = 1f;
                    floats["_CoatMask"] = .2f; floats["_Metallic"] = 0f; floats["_NormalStrength"] = 0f;
                    floats["_RefractionDistance"] = 1f; floats["_Smoothness"] = 1f /* below 1 the game smears what is behind the glass */; floats["_Thickness"] = 0f;
                }
                else
                {
                    textures["_BaseColorMap"] = tex[group + ".c"];
                    textures["_MaskMap"] = tex[group + ".m"];
                    textures["_NormalMap"] = tex.TryGetValue(group + ".n", out TextureAsset n) ? n : tex["Flat.n"];
                    // Without _EMISSIVE_PROCEDURAL: with it the game takes each channel of the picture for a lamp of its own and adds them up,
                    // the opaque alpha too, so that even what is black in the picture shines (up to 0.34.2: towers white from top to bottom).
                    if (g == GameMaterials.Led || g == GameMaterials.Soft || g == GameMaterials.Print) textures["_EmissiveColorMap"] = tex[group + ".e"];
                }
                var asset = Add<SurfaceAsset>("Surfaces", "Station_" + group);
                asset.SetData(new Colossal.AssetPipeline.Surface("Station_" + group, template));
                asset.UpdateKeywords(keywords);
                asset.UpdateTextures(textures);
                asset.UpdateColors(colors);
                asset.UpdateFloats(floats);
                // On disk before anything asks for it: the game reads a surface's header from its file.
                asset.Save(0, force: true, saveTextures: false, vt: false);
                asset.Unload(true);
                if (g != GameMaterials.Name) Mod.Log.Info($"Material {group}: {template}, keywords [{string.Join(" ", keywords)}]");
                return asset;
            }
        }

        // ------------------------------------------------------------ looks with colours or pictures of their own

        private sealed class Dressed
        {
            public readonly Dictionary<string, SurfaceAsset> Patterns = new Dictionary<string, SurfaceAsset>();
            public SurfaceAsset Palette, Glass;
            /// <summary>Null = the usual one.</summary>
            public SurfaceAsset For(GamePart p) => p.Group == GameMaterials.Glass ? Glass : p.Group == GameMaterials.Palette ? Palette : p.Look != null && Patterns.TryGetValue(p.Look, out SurfaceAsset s) ? s : null;
        }

        private static readonly ConcurrentDictionary<Recipe, Lazy<Dictionary<string, Picture>>> s_Art = new ConcurrentDictionary<Recipe, Lazy<Dictionary<string, Picture>>>();
        private static readonly Dictionary<Recipe, Dressed> s_Dressed = new Dictionary<Recipe, Dressed>();
        // what a look can change of the program's own pictures
        private static readonly Lazy<Dictionary<string, Picture>> s_Own = new Lazy<Dictionary<string, Picture>>(() =>
        {
            using Stream s = typeof(Library).Assembly.GetManifestResourceStream("textures.bin");
            var wanted = new HashSet<string>(Skins.Patterns.Select(m => m + ".c")) { "Palette.c", "Palette.m" };
            return Picture.ReadAll(s).Where(p => wanted.Contains(p.Name)).ToDictionary(p => p.Name);
        });

        /// <summary>The pictures of a look, made once, off the main thread. Null: it has none, or they cannot be made, and stations get the usual ones.</summary>
        private static Dictionary<string, Picture> ArtOf(Recipe look) => look.Colors.Count + look.Skins.Count == 0 ? null : s_Art.GetOrAdd(look, l => new Lazy<Dictionary<string, Picture>>(() =>
        {
            try
            {
                Dictionary<string, Picture> made = Skins.Make(l, n => s_Own.Value[n]);
                if (l.Classic) { using Stream s = typeof(Library).Assembly.GetManifestResourceStream("classic.bin"); foreach (Picture p in Picture.ReadAll(s)) made[p.Name] = p; }
                return made;
            }
            catch (Exception e) { Mod.Log.Warn($"The pictures of the look {l.Id} cannot be used, it gets the usual ones: {e.Message}"); return null; }
        })).Value;

        private static Dressed Dress(Recipe look)
        {
            if (look == null) return null;
            if (s_Dressed.TryGetValue(look, out Dressed d)) return d;
            try
            {
                var clock = Stopwatch.StartNew();
                Dictionary<string, Picture> art = ArtOf(look);
                string tag = "_" + look.Id.Replace('.', '_').Replace('-', '_') + "_" + (s_Dressed.Count + 1);
                SurfaceAsset Surface(int g, string name)
                {
                    string id = name + tag;
                    var tex = new Dictionary<string, TextureAsset> { ["Flat.n"] = s_Textures["Flat.n"], ["Glass.m"] = s_Textures["Glass.m"] };
                    foreach (string end in new[] { ".c", ".m", ".n" })
                        if (art.TryGetValue(name + end, out Picture p)) tex[id + end] = MakeTexture(p, id + end.Replace('.', '_'));
                        else if (s_Textures.TryGetValue(name + end, out TextureAsset own)) tex[id + end] = own;
                    return MakeSurface(g, id, look.Colors.TryGetValue(Mat.Glass, out Shade c) ? new Color(c.Rgb.X, c.Rgb.Y, c.Rgb.Z, c.Alpha) : default, tex);
                }
                d = new Dressed();
                if (art.ContainsKey("Palette.c")) d.Palette = Surface(GameMaterials.Palette, "Palette");
                if (look.Colors.ContainsKey(Mat.Glass)) d.Glass = Surface(GameMaterials.Glass, "Glass");
                foreach (Mat m in Skins.WithOwn) if (art.ContainsKey(m + ".c")) d.Patterns[m.ToString()] = Surface(GameMaterials.GroupOf(m), m.ToString());
                Mod.Log.Info($"Look {look.Id}: {art.Count} pictures of its own, ready after {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception e) { d = null; Mod.Log.Error(e, $"The materials of the look {look.Id} could not be made, it gets the usual ones"); }
            return s_Dressed[look] = d;
        }

        /// <summary>A station's own sign: at first the word for station, later whatever the station is called.</summary>
        private static SurfaceAsset MakePlate(string station, bool classic)
        {
            if (classic && s_Tablet == null)
            {
                var made = new Picture { Name = "Name.c", Format = 1, Srgb = true, W = SignArt.PlateW, H = SignArt.High(true) };
                made.Data = Signs.DrawPlate(null, s_FirstLanguage, true, out made.Mips);
                s_Tablet = made;
            }
            string id = "Name_" + station.Substring(station.Length - 16);
            TextureAsset picture = MakeTexture(classic ? s_Tablet : s_Plate, id);
            Signs.AddPlate(station, picture, s_FirstLanguage, classic);
            return MakeSurface(GameMaterials.Name, id, default, new Dictionary<string, TextureAsset> { [id + ".c"] = picture, [id + ".m"] = s_Textures["Name.m"], ["Flat.n"] = s_Textures["Flat.n"] });
        }

        // ------------------------------------------------------------ models

        private static Vector3 U(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        public static GeometryAsset MakeGeometry(string name, Mesh[] meshes)
        {
            Kept.Forget(name);
            var geometry = Add<GeometryAsset>("Geometry", name);
            geometry.SetData(meshes);
            geometry.Save(false);
            geometry.Unload(false);
            return geometry;
        }

#if UNDERGROUND
        /// <summary>For trying out stations under the ground (StationMakerTester): models that are seen only when one looks at the tunnels.</summary>
        internal static bool AllBelow;
#endif

        /// <summary>One model of the station (some of its materials) in one LOD, with the same materials in every LOD.</summary>
        private static RenderPrefab MakeMesh(string name, Built built, int lod, int[] groups, int glass, float light, SurfaceAsset plate, Dressed look)
        {
            GameModel model = built.Models[lod];
            GamePart[] parts = groups.Select(g => model.Parts.Single(p => p.Group == g)).ToArray();
            var meshes = new Mesh[built.Kept ? 0 : parts.Length];
            for (int i = 0; i < meshes.Length; i++)
            {
                GamePart p = parts[i];
                var m = new Mesh { name = name + "_" + GameMaterials.Groups[p.Group], indexFormat = p.P.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(Array.ConvertAll(p.P, U));
                m.SetNormals(Array.ConvertAll(p.N, U));
                m.SetTangents(Array.ConvertAll(p.T, t => new Vector4(t.X, t.Y, t.Z, t.W)));
                m.SetUVs(0, Array.ConvertAll(p.UV, t => new Vector2(t.X, t.Y)));
                m.SetTriangles(p.Index, 0, true);
                meshes[i] = m;
            }
            GeometryAsset geometry;
            if (built.Kept)
            {
                if (!built.Files.Any(f => f.Name == name)) throw new Exception("there is no file for " + name);
                geometry = Add<GeometryAsset>("Geometry", name);        // reads the file when the station is first seen, as after Unload
            }
            else { geometry = MakeGeometry(name, meshes); built.Files.Add((name, 0)); }

            var prefab = ScriptableObject.CreateInstance<RenderPrefab>();
            prefab.name = name;
            prefab.geometryAsset = geometry;
            prefab.surfaceAssets = parts.Select(p => look?.For(p) ?? (p.Group == GameMaterials.Glass ? s_Glass[glass] : p.Group == GameMaterials.Name ? plate : p.Look == nameof(Mat.RoofDark) ? s_RoofDark : s_Surfaces[p.Group])).ToArray();
            // Size, area and the triangle count for LODs are the whole station's, so that all its models switch at the same distance.
            prefab.bounds = new Bounds3(new float3(model.Min.X, model.Min.Y, model.Min.Z), new float3(model.Max.X, model.Max.Y, model.Max.Z));
            prefab.surfaceArea = model.Area;
            prefab.vertexCount = parts.Sum(p => p.Points);
            prefab.indexCount = parts.Sum(p => p.Corners);
            prefab.indexCountLODOverride = model.Indices;
            prefab.meshCount = parts.Length;
            prefab.isImpostor = false;
            prefab.manualVTRequired = false;
#if UNDERGROUND
            if (AllBelow) prefab.AddComponent<UndergroundMesh>().m_IsTunnel = true;
#endif
            if (groups[0] != GameMaterials.Led && groups[0] != GameMaterials.Soft && groups[0] != GameMaterials.Print) return prefab;
            bool soft = groups[0] != GameMaterials.Led;
            Lamps.Add(prefab, soft, new Color(1f, .90f, .76f), light * (soft ? GameMaterials.SoftLight : LineLight));
            return prefab;
        }

        /// <summary>The kind of light the lamps throw; how strong is set per lamp. Made like the game's own roof lights.
        /// Always on: the game looks at a "night only" condition again only when the object or the camera changes, so such lamps would miss dusk.</summary>
        private static EffectPrefab MakeLight(string name, float range, Color color)
        {
            var prefab = ScriptableObject.CreateInstance<EffectPrefab>();
            prefab.name = name;
            LightEffect light = prefab.AddComponent<LightEffect>();
            light.m_Type = Game.Rendering.LightType.Spot;
            light.m_SpotShape = Game.Rendering.SpotLightShape.Cone;
            light.m_SpotAngle = 160f;
            light.m_InnerSpotPercentage = 60f;
            light.m_Range = range;
            light.m_LuxAtDistance = 5f;
            light.m_Intensity = 1f;
            light.m_LightUnit = Game.Rendering.LightUnit.Lux;
            light.m_LightIntensity = new LightIntensity { m_Intensity = 1f, m_LightUnit = Game.Rendering.LightUnit.Lux };
            light.m_Color = color;
            return prefab;
        }

        /// <summary>The prefabs of one station: its models and, last, the station itself.</summary>
        private static List<PrefabBase> MakeStation(string name, Built b, int glass, StationShape shape = null)
        {
            // A working station is a building with its origin on the square to the street; the model is made around the middle of the track.
            Walkways ways = shape != null && shape.Works ? new Walkways(shape) : null;
            if (ways != null) ways.Widths = b.Widths;
            float3 at = ways == null ? float3.zero : Working.F(ways.ModelAt);
            quaternion turn = ways == null ? quaternion.identity : quaternion.RotateY(ways.ModelTurn);
            var add = new List<PrefabBase>();
            var parts = new List<ObjectMeshInfo>();
            SurfaceAsset plate = shape == null ? s_Surfaces[GameMaterials.Name] : MakePlate(name, shape.Dress?.Classic != null);
            BuildingPrefab shop = null;
            if (b.Shop != null)
            {
                if (Shops.Possible) shop = MakeShop(shape, b.Shop, glass, plate, add);
                else Mod.Log.Error($"{name}: the store beside it cannot be made");
            }
            BuildingPrefab tower = null;
            if (b.Tower != null)
            {
                if (Shops.Possible) tower = MakeTower(shape, ways, b.Tower, glass, plate, at, turn, add);
                else Mod.Log.Error($"{name}: the building over it cannot be made");
            }
            var rows = new List<BuildingPrefab>();
            if (b.Rows != null)
            {
                if (Shops.CanLet) for (int i = 0; i < b.Rows.Length; i++) rows.Add(MakeRow(shape, ways, b.Rows[i], i, glass, plate, at, turn, add));
                else Mod.Log.Error($"{name}: the shops under the tracks cannot be made");
            }
            var passages = new List<CoveredWay>();
            if (b.Passages != null) for (int i = 0; i < b.Passages.Length; i++) passages.Add(MakePassage(shape, b.Passages[i], i, glass, plate, add));
            // The game puts a concrete base under a building, from the model's height 0 down to the ground. That height is the track's here:
            // on the ground nobody sees it, but on a viaduct it was a wall all the way down (0.8.2).
            Guests.Dressed guest = shape?.Guest == null ? null : Guests.Make(name, shape, at, turn, add);
            if (guest == null) MakeModels(name, b, glass, plate, shape != null && (shape.AnyElevated || shape.Cut != null), at, turn, add, parts);
            else parts = guest.Parts;
            var aheadThings = new List<ObjectSubObjectInfo>();
            var aheadLights = new List<EffectSource.EffectSettings>();
            if (shape?.Ahead != null && ways != null) Houses.Put(name, Recipe.Get(shape.Template).House, b.Things, at, turn, parts, aheadThings, aheadLights);
            StaticObjectPrefab station = ways == null ? ScriptableObject.CreateInstance<StaticObjectPrefab>() : Working.MakeBuilding(ways, shape.Plan.Stops + (shape.Cross?.Lower.Plan.Stops ?? 0));
            if (guest != null) { ObjectSubObjects own = station.GetComponent<ObjectSubObjects>(); own.m_SubObjects = own.m_SubObjects.Concat(guest.Things).ToArray(); }
            else if (station is BuildingPrefab lot) Working.Put(lot, b.Things, at, turn);
            if (aheadThings.Count > 0) { ObjectSubObjects own = station.GetComponent<ObjectSubObjects>(); own.m_SubObjects = own.m_SubObjects.Concat(aheadThings).ToArray(); }
            station.name = name;
            station.m_Meshes = parts.ToArray();
            station.AddComponent<EffectSource>().m_Effects = guest?.Effects ?? (aheadLights.Count == 0 ? Lights(b, at, turn) : Lights(b, at, turn).Concat(aheadLights).ToList());
            station.AddComponent<PlaceableObject>().m_ConstructionCost = 0;
            add.Add(station);
            if (shape != null)
            {
                Bounds3 Around(Built of)
                {
                    if (of.Around.HasValue) return of.Around.Value;
                    var r = new Bounds3(float.MaxValue, float.MinValue);
                    foreach (GamePart part in of.Models[0].Parts)
                        foreach (System.Numerics.Vector3 v in part.P) r |= at + math.rotate(turn, Working.F(v));
                    of.Around = r;
                    return r;
                }
                System.Numerics.Vector3 InBuilding(System.Numerics.Vector3 v) { float3 p = at + math.rotate(turn, Working.F(v)); return new System.Numerics.Vector3(p.x, p.y, p.z); }
                var facing = new List<StationStudio.Walkways.Facing>();
                s_Infos[station] = new Info {
                    Shape = shape, Built = new Game.Objects.Transform(Working.F(ways?.Origin ?? shape.Line.Origin), quaternion.RotateY(ways?.Heading ?? shape.Line.Heading)), Bounds = guest?.Bounds ?? Around(b), Widths = b.Widths, Shop = shop, Tower = tower, TowerBounds = tower == null ? default : Around(b.Tower), Passages = passages.ToArray(), Rows = rows.ToArray(), RowBounds = rows.Select((r, i) => Around(b.Rows[i])).ToArray(),
                    Belts = guest != null || b.Belts.Count == 0 ? null : b.Belts.Select(e => e.Moved(InBuilding)).ToArray(),
                    Frontage = guest != null || shape.Guest != null ? Array.Empty<float3[]>() : ways?.Frontage(shape, facing).Select(p => Array.ConvertAll(p, Working.F)).ToArray(), Facing = facing.ToArray()
                };
            }
            Say(name, b);
            if (shape != null)
            {
                // last, as other stations use the same columns: nothing can go wrong with this one any more
                var own = new List<PrefabBase>();
                var posts = s_Infos[station].Posts = MakePosts(shape, b, glass, plate, own);
                var grounds = s_Infos[station].Grounds = MakeGrounds(shape, own);
                add.InsertRange(add.Count - 1, own);
                if (posts.Length > 0) PutPosts(station, s_Infos[station]);
                if (grounds.Length > 0) PutGrounds(station, s_Infos[station]);
                if (posts.Length > 0) Mod.Log.Info($"{name}: {posts.Length} columns of {posts.Select(p => p.Prefab).Distinct().Count()} kinds, {own.OfType<StaticObjectPrefab>().Count(p => p.m_Meshes.Length > 0)} of them new");
            }
            return add;
        }

        private static void Say(string name, Built b) => Mod.Log.Info($"{name}: " + string.Join(", ", b.Models.Select((m, l) => $"LOD{l} {m.Indices / 3} triangles {m.Vertices} vertices")) + $", size {b.Models[0].Max - b.Models[0].Min}, {b.Lamps.Count} lamps, {b.Belts.Count} escalators, {b.Things.Count} trees and the like, {(b.Kept ? "as last time" : $"made in {b.Milliseconds} ms")}");

        /// <summary>All models of a building in all levels of detail. bare: without the base the game puts under it; an empty entry means that.</summary>
        private static void MakeModels(string name, Built b, int glass, SurfaceAsset plate, bool bare, float3 at, quaternion turn, List<PrefabBase> add, List<ObjectMeshInfo> parts)
        {
            Dressed look = Dress(b.Look);
            if (!b.Kept) b.Files.Clear();
            int[][] models = GameMaterials.ModelsFor(b.Look?.Own ?? 0);
            for (int k = 0; k < models.Length; k++)
            {
                int[] groups = models[k];
                if (k == 4 && b.Models.All(m => groups.All(g => m.Parts.Single(p => p.Group == g).Corners <= 3))) continue;     // most buildings have no walls of this kind
                if ((groups.Length + 1) * Lods > GameMaterials.MaxPieces) throw new Exception($"model {k} has too many materials");
                var meshes = new RenderPrefab[Lods];
                for (int l = 0; l < Lods; l++) meshes[l] = MakeMesh(name + " Mesh" + (k + 1) + (l == 0 ? "" : "_LOD" + l), b, l, groups, glass, Variant.Glow, plate, look);
                if (bare) foreach (RenderPrefab m in meshes) m.AddComponent<BaseProperties>();
                meshes[0].AddComponent<LodProperties>().m_LodMeshes = new[] { meshes[1], meshes[2] };
                add.Add(meshes[2]); add.Add(meshes[1]); add.Add(meshes[0]);
                parts.Add(new ObjectMeshInfo { m_Mesh = meshes[0], m_Position = at, m_Rotation = turn });
            }
        }

        private static List<EffectSource.EffectSettings> Lights(Built b, float3 at, quaternion turn) => b.Lamps.Select(p => new EffectSource.EffectSettings
            {
                m_Effect = p.Room && math.abs(p.Power) >= MeshBuilder.FarLamp ? s_HallLight : p.Room ? s_RoomLight : s_PlatformLight,
                m_PositionOffset = at + math.rotate(turn, new float3(p.P.X, p.P.Y, p.P.Z)),
                m_Rotation = quaternion.RotateX(p.Power < 0f ? -math.PI / 2f : math.PI / 2f),     // straight down, or up
                m_Intensity = math.abs(p.Power) * Variant.Lux,
            }).ToList();

        /// <summary>The buildings of other mods, or of the game, that a station is made of.</summary>
        public static IEnumerable<string> BuildingsOf(StationShape shape)
        {
            if (shape.Guest != null) yield return shape.Guest.Asset;
            else if (shape.Ahead != null && Recipe.Get(shape.Template).House?.Asset is string house) yield return house;
        }

        private static void Register(PrefabSystem prefabs, List<PrefabBase> add)
        {
            foreach (PrefabBase p in add)
            {
                if (!prefabs.AddPrefab(p)) Mod.Log.Error("The game refused the prefab " + p.name);
            }
        }

        /// <summary>A station for a track the user just chose.</summary>
        public static StaticObjectPrefab AddShape(PrefabSystem prefabs, StationShape shape, Built built)
        {
            var clock = Stopwatch.StartNew();
            List<PrefabBase> add = MakeStation(shape.Name, built, Variant.ToolGlass, shape);
            Register(prefabs, add);
            Forget(built);
            Task.Run(() => Kept.Write(shape, built));
            Mod.Log.Info($"{shape.Name}: registered in {clock.ElapsedMilliseconds} ms");
            return (StaticObjectPrefab)add[add.Count - 1];
        }

        /// <summary>The stations of a city that is about to be loaded. What cannot be made is told of and left out.</summary>
        public static List<StaticObjectPrefab> AddShapes(PrefabSystem prefabs, List<StationShape> shapes)
        {
            var clock = Stopwatch.StartNew();
            var stations = new List<StaticObjectPrefab>();
            var add = new List<PrefabBase>();
            var made = new List<(StationShape Shape, Built Built)>();
            int kept = 0;
            // Beside each other, off the main thread; what follows needs the main thread. Only a few ahead of it: those that are made and not yet
            // taken need up to 50 MB each (up to 0.70.3 all of them lay there until the last one was done).
            var work = new Task<Built>[shapes.Count];
            var waiting = new Stopwatch();
            Workroom.Keep = true;
            for (int i = 0; i < work.Length; i++)
            {
                for (int k = i; k < Math.Min(work.Length, i + Abreast + 4); k++) if (work[k] == null) work[k] = Rebuild(shapes[k]);
                StationShape shape = shapes[i];
                try
                {
                    waiting.Start();
                    Built b;
                    try { b = work[i].Result; }
                    finally { waiting.Stop(); work[i] = s_Taken; }
                    List<PrefabBase> one;
                    try { one = MakeStation(shape.Name, b, Variant.ToolGlass, shape); if (b.Kept) kept++; }
                    catch (Exception e) when (b.Kept)
                    {
                        Mod.Log.Warn(e, $"{shape.Name}: its models of last time do not work and are made again");
                        one = MakeStation(shape.Name, b = Build(shape).Result, Variant.ToolGlass, shape);
                    }
                    if (!b.Kept) { Forget(b); made.Add((shape, b)); }
                    add.AddRange(one);
                    stations.Add((StaticObjectPrefab)one[one.Count - 1]);
                }
                catch (Exception e) { Mod.Log.Error(e, "Could not make " + shape.Name); }
            }
            Workroom.Keep = false;
            Register(prefabs, add);
            if (made.Count > 0) Task.Run(() => { foreach (var m in made) Kept.Write(m.Shape, m.Built); });
            Mod.Log.Info($"{stations.Count} of {shapes.Count} stations registered in {clock.ElapsedMilliseconds} ms, {waiting.ElapsedMilliseconds} of them waiting for models: {kept} with the models of last time, {made.Count} made again{Kept.Why()}");
            return stations;
        }
        private static readonly Task<Built> s_Taken = Task.FromResult<Built>(null);

        /// <summary>Makes all assets first; prefabs are handed to the game only when every one of them succeeded.</summary>
        public static List<StaticObjectPrefab> Create(PrefabSystem prefabs)
        {
            var clock = Stopwatch.StartNew();
            s_Surfaces = MakeSurfaces();
            s_PlatformLight = MakeLight("StationDisplay Platform Light", 11f, new Color(1f, .95f, .88f));
            s_RoomLight = MakeLight("StationDisplay Room Light", 8f, new Color(1f, .90f, .76f));
            s_HallLight = MakeLight("StationDisplay Hall Light", 30f, new Color(1f, .90f, .76f));
            var add = new List<PrefabBase> { s_PlatformLight, s_RoomLight, s_HallLight };
            if (Working.Apron != null) add.Add(Working.Apron);
            if (Working.Frontage != null) add.Add(Working.Frontage);
            var stations = new List<StaticObjectPrefab>();
            for (int i = 0; i < Variant.All.Length; i++)
            {
                Variant v = Variant.All[i];
                add.AddRange(MakeStation(v.Name, s_Models[i].Result, v.Glass));
                stations.Add((StaticObjectPrefab)add[add.Count - 1]);
                Mod.Log.Info("  sums " + s_Models[i].Result.Models[0].Fingerprint());
            }

            MakeAnnexes(add);
            Register(prefabs, add);
            s_Models = null;
            s_Pictures = null;
            Workroom.Keep = false;
            Mod.Log.Info($"{stations.Count} samples and what all stations share registered in {clock.ElapsedMilliseconds} ms");
            return stations;
        }
    }
}
