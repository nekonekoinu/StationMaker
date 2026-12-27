using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Game.Prefabs;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using Transform = Game.Objects.Transform;

namespace StationDisplayProto
{
    /// <summary>
    /// Works out what ground the stations really take up (ZoneRoomSystem uses it too), and tells Placemaker, if it is there. Placemaker takes a building to be as large as the box around its model;
    /// around two tracks that cross, or a long curve, most of that box is empty land, and nothing could be painted there. It has a way of its own
    /// for buildings of any shape, and gets the outline of the station through that. Nothing of this is kept in the save, and nothing in the game
    /// itself is changed. Harmony is the copy that came with Placemaker; without either of them nothing happens.
    /// </summary>
    internal static class Footprints
    {
        private sealed class Known
        {
            /// <summary>The outline as seen from the building, by its prefab. Null = a part of a station, which lies inside the outline of that.</summary>
            public readonly Dictionary<Entity, float2[]> Rings = new Dictionary<Entity, float2[]>();
        }
        private static volatile Known s_Known = new Known();
        /// <summary>By the station's name; null where it could not be worked out. Low: of all that stands on the ground, null for one that is raised.</summary>
        private static readonly Dictionary<string, (float2[] Ring, float2[] Low)> s_Made = new Dictionary<string, (float2[], float2[])>();
        private static Task<(string Name, float2[] Ring, float2[] Low, string Error)> s_Work;

        /// <summary>The outline of a station as seen from the building. False: not worked out yet, or it cannot be.</summary>
        public static bool Outlined(string name, out float2[] ring, out float2[] low)
        {
            bool known = s_Made.TryGetValue(name, out var made) && made.Ring != null;
            ring = made.Ring; low = made.Low;
            return known;
        }
        private static bool s_Looked, s_Active, s_Failed;
        private static int s_Wait;

        /// <summary>Another city comes: the numbers of prefabs may be others then.</summary>
        public static void Forget() { s_Known = new Known(); s_Wait = 0; }

        /// <summary>Every frame. The outlines are worked out one after the other beside the game.</summary>
        public static void Update(DisplaySystem display, PrefabSystem prefabs)
        {
            if (s_Work != null && s_Work.IsCompleted)
            {
                var (name, ring, low, error) = s_Work.Result;
                s_Work = null;
                s_Wait = 0;
                s_Made[name] = (ring, low);
                if (error != null) Mod.Log.Warn($"{name}: its outline could not be worked out, the box around it counts instead: {error}");
            }
            if (s_Wait > 0) { s_Wait--; return; }
            s_Wait = 60;
            if (!s_Looked) { s_Looked = true; s_Active = Join(); }
            var known = new Known();
            StationShape next = null;
            var standing = new HashSet<string>(display.Standing().Select(s => s.Name));
            foreach (var (prefab, info) in display.WithOutlines())
            {
                if (!s_Made.TryGetValue(info.Shape.Name, out var made)) { if (next == null && standing.Contains(info.Shape.Name)) next = info.Shape; continue; }
                if (!s_Active || made.Ring == null) continue;
                known.Rings[prefab] = made.Ring;
                foreach (BuildingPrefab row in info.Rows) known.Rings[prefabs.GetEntity(row)] = null;
            }
            s_Known = known;
            if (next != null && s_Work == null) s_Work = Task.Run(() => Make(next));
        }

        private static (string, float2[], float2[], string) Make(StationShape shape)
        {
            try
            {
                System.Numerics.Vector2[] ring = Outline.Of(shape);
                if (ring == null || ring.Length < 3) return (shape.Name, null, null, "nothing there");
                var ways = new Walkways(shape);
                float c = math.cos(ways.Heading), n = math.sin(ways.Heading);
                float2[] Own(System.Numerics.Vector2[] r) => r == null || r.Length < 3 ? null : Array.ConvertAll(r, p => { float x = p.X - ways.Origin.X, z = p.Y - ways.Origin.Z; return new float2(x * c - z * n, x * n + z * c); });
                float2[] all = Own(ring);
                return (shape.Name, all, shape.Cross != null ? Own(Outline.Of(shape.Cross.Lower)) : shape.AnyElevated || shape.Over != null ? null : all, null);
            }
            catch (Exception e) { return (shape.Name, null, null, e.GetType().Name + ": " + e.Message); }
        }

        /// <summary>Puts the two answers below behind those of Placemaker.</summary>
        private static bool Join()
        {
            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                Assembly placemaker = all.FirstOrDefault(a => a.GetName().Name == "Placemaker");
                if (placemaker == null) return false;
                const BindingFlags open = BindingFlags.Public | BindingFlags.Static;
                Type footprints = placemaker.GetType("Placemaker.Game.Selection.BuildingFootprints");
                MethodInfo claimed = footprints?.GetMethod("Claimed", open, null, new[] { typeof(EntityManager), typeof(Entity) }, null);
                MethodInfo of = footprints?.GetMethod("Of", open, null, new[] { typeof(EntityManager), typeof(Entity), typeof(float2[]).MakeByRefType(), typeof(float2[]).MakeByRefType() }, null);
                AssemblyName wanted = placemaker.GetReferencedAssemblies().FirstOrDefault(a => a.Name == "0Harmony");
                Assembly harmony = all.Where(a => a.GetName().Name == "0Harmony").OrderByDescending(a => a.GetName().Version == wanted?.Version).ThenByDescending(a => a.GetName().Version).FirstOrDefault();
                if (claimed == null || claimed.ReturnType != typeof(float2[]) || of == null || harmony == null)
                {
                    Mod.Log.Info($"Placemaker {placemaker.GetName().Version} is made differently: it goes on with the boxes around the stations");
                    return false;
                }
                Type patcher = harmony.GetType("HarmonyLib.Harmony", true), method = harmony.GetType("HarmonyLib.HarmonyMethod", true);
                object mine = Activator.CreateInstance(patcher, "StationMaker.Footprints");
                MethodInfo patch = patcher.GetMethods().First(m => m.Name == "Patch" && m.GetParameters().Any(p => p.Name == "postfix"));
                void After(MethodInfo theirs, string ours)
                {
                    object own = Activator.CreateInstance(method, typeof(Footprints).GetMethod(ours, open));
                    patch.Invoke(mine, patch.GetParameters().Select(p => p.Name == "original" ? theirs : p.Name == "postfix" ? own : null).ToArray());
                }
                After(claimed, nameof(AfterClaimed));       // first: with this one alone nothing is lost
                After(of, nameof(AfterOf));
                Mod.Log.Info($"Placemaker {placemaker.GetName().Version} is told the outlines of the stations");
                return true;
            }
            catch (Exception e)
            {
                Mod.Log.Warn(e, "Could not tell Placemaker the outlines of the stations; it goes on with the boxes around them");
                return false;
            }
        }

        /// <summary>The shape a building has claimed for itself.</summary>
        public static void AfterClaimed(EntityManager em, Entity e, ref float2[] __result)
        {
            try
            {
                if (__result != null || !Find(em, e, out float2[] ring) || ring == null) return;
                Transform t = em.GetComponentData<Transform>(e);
                var r = new float2[ring.Length];
                for (int i = 0; i < r.Length; i++) r[i] = t.m_Position.xz + math.mul(t.m_Rotation, new float3(ring[i].x, 0f, ring[i].y)).xz;
                __result = r;
            }
            catch (Exception x) { Fail(x); }
        }

        /// <summary>The box around its model: not for those whose outline is known.</summary>
        public static void AfterOf(EntityManager em, Entity e, ref float2[] footprintQuad)
        {
            try { if (footprintQuad != null && Find(em, e, out _)) footprintQuad = null; }
            catch (Exception x) { Fail(x); }
        }

        private static bool Find(EntityManager em, Entity e, out float2[] ring)
        {
            ring = null;
            Known known = s_Known;
            return known.Rings.Count > 0 && em.HasComponent<PrefabRef>(e) && known.Rings.TryGetValue(em.GetComponentData<PrefabRef>(e).m_Prefab, out ring);
        }

        private static void Fail(Exception x)
        {
            s_Known = new Known();
            if (s_Failed) return;
            s_Failed = true;
            Mod.Log.Error(x, "The outline of a station could not be given to Placemaker");
        }
    }
}
