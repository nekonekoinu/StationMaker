using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Colossal.Mathematics;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Color = UnityEngine.Color;
using Transform = Game.Objects.Transform;

namespace StationDisplayProto
{
    /// <summary>
    /// Move It, if it is there, finds a building under the cursor by its lot. That of a station is only the small square before it, so it could be picked up nowhere else. After Move It has looked,
    /// the stations whose platforms, tracks or halls are under the cursor are added to what it has found, behind everything small it would prefer, as with any building.
    /// Nothing of Move It itself is changed. Harmony is the copy that came with some other mod; without one, or with a Move It that is made differently, it goes on as before.
    /// </summary>
    internal static class MoveItAim
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        private static FieldInfo s_Kind, s_Ray, s_Filters, s_Handles, s_Found, s_Results, s_Entity;
        private static MethodInfo s_Put;
        private static ConstructorInfo s_New;
        private static object s_Building;
        private static int s_RayKind, s_Buildings;
        private static bool s_Looked, s_Failed;

        /// <summary>Once, when a city is open: all mods are there then.</summary>
        public static void Start()
        {
            if (s_Looked) return;
            s_Looked = true;
            try
            {
                Assembly moveIt = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MoveIt" && a.GetType("MoveIt.Searcher.Searcher") != null);
                if (moveIt == null) return;
                Type searcher = moveIt.GetType("MoveIt.Searcher.Searcher"), result = moveIt.GetType("MoveIt.Searcher.Result"), kinds = moveIt.GetType("MoveIt.Searcher.SearchTypes"), filters = moveIt.GetType("MoveIt.Searcher.Filters"), identity = moveIt.GetType("MoveIt.Identity");
                MethodInfo execute = searcher.GetMethod("Execute", All, null, Type.EmptyTypes, null);
                FieldInfo Field(string name, Type type) => searcher.GetField(name, All) is FieldInfo f && f.FieldType == type ? f : null;
                s_Kind = Field("_Type", kinds); s_Ray = Field("_Ray", typeof(Line3.Segment)); s_Filters = Field("_Filters", filters); s_Handles = Field("_IsManipulating", typeof(bool));
                s_Found = Field("_Entities", typeof(NativeList<Entity>));
                s_Results = result == null ? null : Field("m_Results", typeof(NativeArray<>).MakeGenericType(result));
                s_Entity = result?.GetField("m_Entity", All);
                s_New = identity == null ? null : result?.GetConstructor(All, null, new[] { typeof(Entity), identity, typeof(float) }, null);
                bool same = searcher.IsClass && execute != null && s_Kind != null && s_Ray != null && s_Filters != null && s_Handles != null && s_Found != null && s_Results != null && s_Entity?.FieldType == typeof(Entity) && s_New != null
                    && Enum.IsDefined(kinds, "Ray") && Enum.IsDefined(filters, "Buildings") && Enum.IsDefined(identity, "Building") && typeof(IComparable<>).MakeGenericType(result).IsAssignableFrom(result);
                if (same)
                {
                    s_RayKind = Convert.ToInt32(Enum.Parse(kinds, "Ray"));
                    s_Buildings = Convert.ToInt32(Enum.Parse(filters, "Buildings"));
                    s_Building = Enum.Parse(identity, "Building");
                    s_Put = typeof(MoveItAim).GetMethod(nameof(Put), All).MakeGenericMethod(result);
                }
                string which = "Move It " + moveIt.GetName().Version;
                if (same && Hooks.After("StationMaker.MoveItAim", null, (execute, typeof(MoveItAim).GetMethod(nameof(AfterSearch), All)))) Mod.Log.Info(which + " finds the stations by all of their platforms and tracks");
                else Mod.Log.Info(which + (same ? ": there is no Harmony to work with" : " is made differently") + "; it finds the stations by the square before them only");
            }
            catch (Exception e) { s_Failed = true; Mod.Log.Warn(e, "Could not help Move It to find the stations; it finds them by the square before them only"); }
        }

        /// <summary>Move It has looked for something. Only what is under the cursor is our business.</summary>
        public static void AfterSearch(object __instance)
        {
            if (s_Failed) return;
            try
            {
                if (Convert.ToInt32(s_Kind.GetValue(__instance)) != s_RayKind || (Convert.ToInt32(s_Filters.GetValue(__instance)) & s_Buildings) == 0 || (bool)s_Handles.GetValue(__instance)) return;
                if (!(DisplaySystem.Current is DisplaySystem display)) return;
                List<(Entity Station, float Far)> hit = display.Aimed((Line3.Segment)s_Ray.GetValue(__instance));
                if (hit == null) return;
                var found = (NativeList<Entity>)s_Found.GetValue(__instance);
                if (!found.IsCreated) return;
                s_Put.Invoke(null, new[] { __instance, found, hit, display });
            }
            catch (Exception e) { s_Failed = true; Mod.Log.Error(e, "Could not help Move It to find a station"); }
        }

        private static void Put<T>(object searcher, NativeList<Entity> found, List<(Entity Station, float Far)> hit, DisplaySystem display) where T : unmanaged, IComparable<T>
        {
            var old = (NativeArray<T>)s_Results.GetValue(searcher);
            var all = new List<(T What, Entity Of)>();
            if (old.IsCreated) foreach (T r in old)
            {
                Entity e = (Entity)s_Entity.GetValue(r);
                if (!display.IsPartOf(e, hit)) all.Add((r, e));         // its own tracks are parts of it, and not to be taken out of it by mistake
            }
            foreach ((Entity station, float far) in hit)
            {
                if (all.Exists(r => r.Of == station)) continue;
                all.Add(((T)s_New.Invoke(new[] { station, s_Building, far }), station));
            }
            List<(T What, Entity Of)> sorted = all.Select((r, i) => (r, i)).OrderBy(x => x, Comparer<((T What, Entity Of) r, int i)>.Create((a, b) => a.r.What.CompareTo(b.r.What) is int c && c != 0 ? c : a.i.CompareTo(b.i))).Select(x => x.r).ToList();
            var now = new NativeArray<T>(sorted.Count, Allocator.TempJob);
            found.Clear();
            for (int i = 0; i < sorted.Count; i++) { now[i] = sorted[i].What; Entity e = sorted[i].Of; found.Add(in e); }
            s_Results.SetValue(searcher, now);
            if (old.IsCreated) old.Dispose();
            if (sorted.Count > 0 && hit.Exists(h => h.Station == sorted[0].Of)) display.AimedAt(sorted[0].Of);
        }
    }

    /// <summary>Has something of ours called after a method of another mod. Harmony is the one that is there already: the one the other mod uses, or else the newest.</summary>
    internal static class Hooks
    {
        public static bool After(string id, Assembly of, params (MethodInfo Theirs, MethodInfo Ours)[] pairs)
        {
            AssemblyName wanted = of?.GetReferencedAssemblies().FirstOrDefault(a => a.Name == "0Harmony");
            Assembly harmony = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "0Harmony").OrderByDescending(a => a.GetName().Version == wanted?.Version).ThenByDescending(a => a.GetName().Version).FirstOrDefault();
            if (harmony == null) return false;
            Type patcher = harmony.GetType("HarmonyLib.Harmony", true), method = harmony.GetType("HarmonyLib.HarmonyMethod", true);
            object mine = Activator.CreateInstance(patcher, id);
            MethodInfo patch = patcher.GetMethods().First(m => m.Name == "Patch" && m.GetParameters().Any(p => p.Name == "postfix"));
            foreach ((MethodInfo theirs, MethodInfo ours) in pairs)
            {
                object own = Activator.CreateInstance(method, ours);
                patch.Invoke(mine, patch.GetParameters().Select(p => p.Name == "original" ? theirs : p.Name == "postfix" ? own : null).ToArray());
            }
            return true;
        }
    }

    public partial class DisplaySystem
    {
        internal static DisplaySystem Current => s_This;

        private Entity m_AimedAt;
        private int m_AimedIn = -1;
        private bool m_AimFailed;
        internal void AimedAt(Entity station) { m_AimedAt = station; m_AimedIn = UnityEngine.Time.frameCount; }

        /// <summary>From below the ground at its square, or its tracks, up to so far above the tracks a station is taken to be, metres.</summary>
        private const float AimLow = 0.5f, AimHigh = 4f, AimUnder = 2.5f;

        /// <summary>The stations this line goes through, and how far from the line their own places are, as Move It reckons; null: none.</summary>
        internal List<(Entity Station, float Far)> Aimed(Line3.Segment ray)
        {
            List<(Entity, float)> r = null;
            Dictionary<Entity, StationShape> ours = WorkingStations();
            foreach (Entity e in m_Stood.Keys)
            {
                if (!Stands(e) || !EntityManager.HasComponent<PrefabRef>(e)) continue;
                Entity prefab = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                if (!ours.TryGetValue(prefab, out StationShape s) || !Footprints.Outlined(s.Name, out float2[] ring, out _)) continue;
                Transform t = PlaceOf(e);
                (float low, float high, float rails, float reach) = Size(s, ring);
                if (MathUtils.Distance(ray.xz, t.m_Position.xz, out _) > reach) continue;
                Transform back = Game.Objects.ObjectUtils.InverseTransform(t);
                float3 p = Game.Objects.ObjectUtils.WorldToLocal(back, ray.a), q = Game.Objects.ObjectUtils.WorldToLocal(back, ray.b);
                bool hit = false;
                if (s.AnyElevated && EntityManager.HasComponent<BuildingTerraformData>(prefab))
                {
                    // what is below its tracks can be seen and picked between the columns, but not through its hall and square
                    float4 lot = EntityManager.GetComponentData<BuildingTerraformData>(prefab).m_Smooth;
                    hit = Through(p, q, new[] { lot.xy, new float2(lot.z, lot.y), lot.zw, new float2(lot.x, lot.w) }, low - AimLow, high + AimHigh);
                    low = math.max(low, rails - AimUnder);
                }
                if (hit || Through(p, q, ring, low - AimLow, high + AimHigh)) (r ??= new List<(Entity, float)>()).Add((e, MathUtils.Distance(ray, t.m_Position, out _)));
            }
            return r;
        }

        /// <summary>Does a line go through what stands on this outline between two heights?</summary>
        private static bool Through(float3 p, float3 q, float2[] ring, float low, float high)
        {
            if (!Within(ref p, ref q, low, high)) return false;
            bool hit = Room.Inside(ring, p.xz) || Room.Inside(ring, q.xz);
            for (int i = 0, j = ring.Length - 1; i < ring.Length && !hit; j = i++) hit = Room.Cross(p.xz, q.xz, ring[j], ring[i]);
            return hit;
        }

        /// <summary>The lowest and the highest place of its square and its tracks, the lowest of the tracks alone, and how far its outline reaches, as seen from its square. The same for ever for one name.</summary>
        private static (float Low, float High, float Rails, float Reach) Size(StationShape s, float2[] ring)
        {
            if (s_Sizes.TryGetValue(s.Name, out var known)) return known;
            float y0 = new StationStudio.Walkways(s).Origin.Y, low = 0f, high = 0f, rails = float.MaxValue;
            foreach (StationShape o in s.Cross == null ? new[] { s } : new[] { s, s.Cross.Lower })
                foreach (float z in new[] { o.Line.Z0, o.Line.Mid, o.Line.Z1 })
                {
                    float y = StationShape.ToMap(o.Line, o.Line.Map(new System.Numerics.Vector3(0f, 0f, z))).Y - y0;
                    low = math.min(low, y); high = math.max(high, y); rails = math.min(rails, y);
                }
            return s_Sizes[s.Name] = (low, high, rails, ring.Max(p => math.length(p)));
        }
        private static readonly Dictionary<string, (float Low, float High, float Rails, float Reach)> s_Sizes = new Dictionary<string, (float, float, float, float)>();

        /// <summary>Cuts a line down to what of it is between two heights. False: nothing.</summary>
        private static bool Within(ref float3 a, ref float3 b, float low, float high)
        {
            float d = b.y - a.y, s = 0f, t = 1f;
            if (math.abs(d) < 1e-4f) return a.y >= low && a.y <= high;
            float u = (low - a.y) / d, v = (high - a.y) / d;
            s = math.max(s, math.min(u, v)); t = math.min(t, math.max(u, v));
            if (s > t) return false;
            float3 from = a, to = b;
            a = math.lerp(from, to, s); b = math.lerp(from, to, t);
            return true;
        }

        /// <summary>Is this one of the tracks or nodes of these stations?</summary>
        internal bool IsPartOf(Entity e, List<(Entity Station, float Far)> stations)
            => EntityManager.Exists(e) && (EntityManager.HasComponent<Edge>(e) || EntityManager.HasComponent<Node>(e)) && EntityManager.HasComponent<Owner>(e) && EntityManager.GetComponentData<Owner>(e).m_Owner is Entity owner && stations.Exists(s => s.Station == owner) && IsRail(e);

        /// <summary>Move It marks the square of what is under the cursor; that may be out of sight.</summary>
        private void DrawAimed()
        {
            if (m_AimedIn < 0 || UnityEngine.Time.frameCount - m_AimedIn > 1 || !Stands(m_AimedAt) || !WorkingStations().TryGetValue(EntityManager.GetComponentData<PrefabRef>(m_AimedAt).m_Prefab, out StationShape s) || !Footprints.Outlined(s.Name, out float2[] ring, out _)) return;
            bool ground = !s.AnyElevated;
            DrawRing(Lines(), ring, PlaceOf(m_AimedAt), ground ? 0f : Size(s, ring).High + 0.6f, ground, new Color(107f / 255f, 138f / 255f, 94f / 255f, 0.9f), 1f);
        }
    }
}
