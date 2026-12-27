using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Mathematics;
using Game.Prefabs;
using StationStudio;
using Unity.Mathematics;
using UnityEngine;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// Buildings of the game, or of other mods, that stand before the gates of a station in place of its own house (see Ahead and HouseModel). They are
    /// not bent, so the station shows the very models of the building; nothing is copied or kept in a file but the name.
    /// </summary>
    public static class Houses
    {
        /// <summary>How the building is measured: its front looks to +z, seen from the street its right side is -x.</summary>
        private sealed class Measured { public Bounds3 Box; public string Trouble; }
        private static readonly Dictionary<(string, int, string, float?), Measured> s_Measured = new Dictionary<(string, int, string, float?), Measured>();

        /// <summary>What a station has to know of the building of this look. Null: it has none of its own, or with a reason it cannot be used.</summary>
        public static Ahead Of(Recipe look, out (string Ja, string En) trouble)
        {
            trouble = default;
            HouseModel h = look.House;
            if (h == null)
            {
                if (look.Building.HasHouse) trouble = ("このパターンには建物がありません", En("this variant has no building"));
                return null;
            }
            if (h.Asset == null) return h.Measures;
            Measured m = Measure(h);
            if (m == null)
            {
                trouble = ($"この駅のデザインの元になる建物「{h.Asset}」が、ゲームに読み込まれていません。その MOD をプレイセットに入れて有効にしてください", En($"the building \"{h.Asset}\" this station design is based on is not loaded; add its mod to your playset and enable it"));
                return null;
            }
            if (m.Trouble != null) { trouble = ($"建物「{h.Asset}」は駅舎として使えません（{m.Trouble}）", En($"the building \"{h.Asset}\" cannot be used as a station hall ({m.Trouble})")); return null; }
            float half = (m.Box.max.x - m.Box.min.x) / 2f;
            if (math.abs(h.Door) > half - 0.5f)
            {
                trouble = ($"「door」が {h.Door:0.0} m ですが、建物の幅は {half * 2f:0.0} m です", En($"\"door\" is {h.Door:0.0} m from the middle, but the building is only {half * 2f:0.0} m wide"));
                return null;
            }
            return new Ahead(DeepOf(h, m), half, h.Door);
        }

        /// <summary>From its front to the wall that stands before the platform.</summary>
        private static float DeepOf(HouseModel h, Measured m) => h.Back ?? m.Box.max.z - m.Box.min.z;

        /// <summary>The parts of the building's model that are wanted.</summary>
        private static IEnumerable<(RenderPrefab Mesh, float3 At, quaternion Turn)> Parts(HouseModel h, BuildingPrefab b) => Guests.Meshes(b).Where(m => h.Parts == null || Array.IndexOf(h.Parts, m.Mesh.name) >= 0);

        private static quaternion Turned(int quarters) => quaternion.RotateY(-math.PI / 2f * quarters);

        /// <summary>Null when the building is not there (yet).</summary>
        private static Measured Measure(HouseModel h)
        {
            var key = (h.Asset, h.Turn, h.Parts == null ? null : string.Join("|", h.Parts), h.Back);
            if (s_Measured.TryGetValue(key, out Measured m)) return m;
            BuildingPrefab b = Guests.Find(h.Asset);
            if (b == null) return null;
            m = new Measured { Box = new Bounds3(float.MaxValue, float.MinValue) };
            quaternion turned = Turned(h.Turn);
            foreach (var (mesh, at, turn) in Parts(h, b)) foreach (float3 c in Guests.Corners(mesh.bounds)) m.Box |= math.rotate(turned, at + math.rotate(turn, c));
            float3 size = m.Box.max - m.Box.min;
            List<string> all = Guests.Meshes(b).Select(p => p.Mesh.name).Distinct().ToList(), none = h.Parts?.Where(p => !all.Contains(p)).ToList();
            float deep = DeepOf(h, m);
            if (none != null && none.Count > 0) m.Trouble = $"it has no part \"{none[0]}\"; its parts are {string.Join(", ", all.Select(n => "\"" + n + "\""))}";
            else if (size.x < 0f) m.Trouble = "it has no model";
            else if (deep > size.z + 0.05f) m.Trouble = FormattableString.Invariant($"\"back\" is {deep:0.#} m from the front, but it is only {size.z:0.#} m deep");
            else if (size.x < Ahead.LeastHalf * 2f || size.x > Ahead.MostHalf * 2f || deep < Ahead.LeastDeep || deep > Ahead.MostDeep || size.y > 100f)
                m.Trouble = FormattableString.Invariant($"it is {size.x:0.#} m wide, {size.z:0.#} m deep and {size.y:0.#} m high; it may be from {Ahead.LeastHalf * 2f:0} to {Ahead.MostHalf * 2f:0} m wide, from {Ahead.LeastDeep:0} to {Ahead.MostDeep:0} m deep and up to 100 m high");
            Mod.Log.Info(FormattableString.Invariant($"The building \"{h.Asset}\" before a station: {size.x:0.0} m wide, {size.z:0.0} m deep, {size.y:0.0} m high, from {m.Box.min.y:0.0} m up, of {all.Count} parts ({string.Join(", ", all)}){(m.Trouble == null ? "" : "; it cannot be used: " + m.Trouble)}"));
            return s_Measured[key] = m;
        }

        /// <summary>
        /// Puts the building where the model of the station says (a Stand of the name ModernStation.AheadMark). at, turn: where that model is in the
        /// station. Its models, what stands in and on it, and its lights go to the station.
        /// </summary>
        public static void Put(string name, HouseModel h, IEnumerable<Stand> marks, float3 at, quaternion turn, List<ObjectMeshInfo> parts, List<ObjectSubObjectInfo> things, List<EffectSource.EffectSettings> lights)
        {
            if (h?.Asset == null) return;
            Stand[] places = marks.Where(m => m.Name == ModernStation.AheadMark).ToArray();
            if (places.Length == 0) return;
            BuildingPrefab b = Guests.Find(h.Asset);
            Measured size = Measure(h);
            if (b == null || size == null || size.Trouble != null)
            {
                Mod.Log.Warn($"{name}: the building \"{h.Asset}\" that stands before it {(b == null ? "is not there; the place stays empty until its mod is back" : "cannot be used")}");
                return;
            }
            int left = 0, put = 0;
            foreach (Stand s in places)
            {
                float3 p = at + math.rotate(turn, Working.F(s.P)), d = math.rotate(turn, Working.F(s.D));
                quaternion to = quaternion.RotateY(math.atan2(d.x, d.z)), all = math.mul(to, Turned(h.Turn));
                float3 origin = p - math.rotate(to, new float3((size.Box.min.x + size.Box.max.x) / 2f - h.Door, -h.Up, size.Box.max.z - DeepOf(h, size)));
                bool Within(float3 place, float more) { float3 there = math.rotate(Turned(h.Turn), place); return there.x > size.Box.min.x - more && there.x < size.Box.max.x + more && there.z > size.Box.min.z - 0.1f && there.z < size.Box.max.z + more; }
                foreach (var (mesh, place, facing) in Parts(h, b)) parts.Add(new ObjectMeshInfo { m_Mesh = mesh, m_Position = origin + math.rotate(all, place), m_Rotation = math.mul(all, facing) });
                if (b.TryGet(out ObjectSubObjects objects) && objects.m_SubObjects != null)
                    foreach (ObjectSubObjectInfo o in objects.m_SubObjects)
                    {
                        if (o.m_Object == null) continue;
                        // what makes it a stop, and what belongs to its yard and not to the building, is not for a station
                        if (!Within(o.m_Position, 0.3f) || o.m_Probability < 50 || o.m_GroupIndex != 0 || Guests.Moves(o.m_Object)) { left++; continue; }
                        things.Add(new ObjectSubObjectInfo { m_Object = o.m_Object, m_Position = origin + math.rotate(all, o.m_Position), m_Rotation = math.mul(all, o.m_Rotation), m_ParentMesh = o.m_ParentMesh < 0 ? -1 : 0, m_GroupIndex = 0, m_Probability = o.m_Probability, m_Age = o.m_Age, m_PreserveAge = o.m_PreserveAge, m_ColorVariation = o.m_ColorVariation });
                        put++;
                    }
                if (b.TryGet(out EffectSource effects) && effects.m_Effects != null)
                    foreach (EffectSource.EffectSettings e in effects.m_Effects)
                        if (e.m_Effect != null && e.m_AnimationIndex < 0 && (h.Parts == null || Within(e.m_PositionOffset, 1f))) lights.Add(new EffectSource.EffectSettings { m_Effect = e.m_Effect, m_PositionOffset = origin + math.rotate(all, e.m_PositionOffset), m_Rotation = math.mul(all, e.m_Rotation), m_Scale = e.m_Scale, m_Intensity = e.m_Intensity });
            }
            Mod.Log.Info($"{name}: \"{h.Asset}\" stands before it, with {put} things ({left} left out)");
        }
    }
}
