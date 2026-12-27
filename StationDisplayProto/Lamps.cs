using System;
using System.Collections.Generic;
using Colossal.Collections;
using Game.Prefabs;
using Game.Rendering;
using StationStudio;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace StationDisplayProto
{
    /// <summary>
    /// How strong everything that shines on our buildings is by day. The game shows such faces equally bright at noon and at midnight, and
    /// dims by the sun what should not outshine it: windows of its buildings, the light inside trains. Ours are lamps to the game, which burn
    /// all day (0.31.0: white boards in the morning sun). So each shining model has an animation of a single value, which this sets by the sun
    /// for all of them at once.
    /// </summary>
    public sealed class Lamps
    {
        /// <summary>What is left in full daylight: of boards and windows, of the lines of light under a ceiling.</summary>
        private const float SoftByDay = 0.25f, LineByDay = 0.012f;
        /// <summary>From here on it is day; the game puts out its street lamps between 0.2 and 0.3.</summary>
        private const float Day = 0.3f;

        private static readonly List<(RenderPrefab Model, bool Soft)> s_Shining = new List<(RenderPrefab, bool)>();

        private readonly EntityManager m_Entities;
        private readonly PrefabSystem m_Prefabs;
        private readonly LightingSystem m_Sun;
        private float m_Sunlight = -1f;
        private int m_Set, m_Said, m_Wait;

        public Lamps(World world)
        {
            m_Entities = world.EntityManager;
            m_Prefabs = world.GetOrCreateSystemManaged<PrefabSystem>();
            m_Sun = world.GetOrCreateSystemManaged<LightingSystem>();
        }

        /// <summary>Gives a model its light, so that it can be dimmed.</summary>
        public static void Add(RenderPrefab model, bool soft, UnityEngine.Color color, float intensity)
        {
            var light = model.AddComponent<EmissiveProperties>();
            light.m_AnimationCurves = new List<EmissiveProperties.AnimationProperties> { new EmissiveProperties.AnimationProperties { m_Duration = 1f, m_Curve = AnimationCurve.Constant(0f, 1f, 1f) } };
            light.m_SingleLights = new List<EmissiveProperties.SingleLightMapping>
            {
                new EmissiveProperties.SingleLightMapping { materialId = 0, purpose = EmissiveProperties.Purpose.DecorativeLight, color = color, intensity = intensity, animationIndex = 0 },
            };
            lock (s_Shining) s_Shining.Add((model, soft));
        }

        /// <summary>1 at night, much less by day; in even steps for the eye.</summary>
        private static float Strength(float sun, bool soft) => math.pow(soft ? SoftByDay : LineByDay, math.smoothstep(0f, Day, sun));

        public void Update()
        {
            int count = s_Shining.Count;
            float sun = math.saturate(m_Sun.dayLightBrightness);
            bool turned = math.abs(sun - m_Sunlight) > 0.004f && (sun < Day || m_Sunlight < Day);
            // also once in a while, as the game sets a model back to what its prefab says when it sets it up again
            if (!turned && count == m_Set && --m_Wait > 0) return;
            m_Wait = 60;
            if (!turned) sun = m_Sunlight;
            float soft = Strength(sun, true), line = Strength(sun, false);
            LightAnimation Of(float value) => new LightAnimation { m_DurationFrames = 60, m_AnimationCurve = new AnimationCurve1(AnimationCurve.Constant(0f, 1f, value)) };
            LightAnimation forSoft = Of(soft), forLine = Of(line);
            int set = 0, changed = 0;
            for (int i = 0; i < count; i++)
            {
                (RenderPrefab model, bool isSoft) = s_Shining[i];
                if (model == null) { set++; continue; }
                if (!m_Prefabs.TryGetEntity(model, out Entity e) || !m_Entities.HasBuffer<LightAnimation>(e)) continue;
                DynamicBuffer<LightAnimation> now = m_Entities.GetBuffer<LightAnimation>(e, true);
                if (now.Length == 0) continue;
                set++;
                if (math.abs(now[0].m_AnimationCurve.Evaluate(0.5f) - (isSoft ? soft : line)) < 0.0005f) continue;
                now = m_Entities.GetBuffer<LightAnimation>(e);
                now[0] = isSoft ? forSoft : forLine;
                changed++;
            }
            m_Sunlight = sun;
            m_Set = set == count ? count : -1;       // some are not set up yet: look again soon
            if (m_Set < 0) m_Wait = 5;
            if (changed > 0 && m_Said++ < 12) Mod.Log.Info($"Light: sun {sun:0.00}, boards and windows {soft:0.000}, lines {line:0.000}, in {changed} of {count} models");
        }
    }
}
