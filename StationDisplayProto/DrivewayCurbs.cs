using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Entities;
using Unity.Mathematics;

namespace StationDisplayProto
{
    /// <summary>Optional integration with Driveway Entries 0.4.21. Ask its
    /// renderer for a temporary cut under the station's own drive edge. Never
    /// overwrite a street's manual cuts or the automatic group for the road.</summary>
    internal sealed class DrivewayCurbs
    {
        private readonly World world;
        private readonly HashSet<Entity> placed = new HashSet<Entity>(), used = new HashSet<Entity>();
        private readonly Dictionary<Entity, int> attempts = new Dictionary<Entity, int>();
        private object renderer, style, lot;
        private Type cutType, pair;
        private MethodInfo target, side, drop, corners, assign, set;
        private bool tried, failed;

        public DrivewayCurbs(World world) { this.world = world; }

        private void Find()
        {
            tried = true;
            foreach (var system in world.Systems)
            {
                Type type = system.GetType();
                if (type.FullName != "DrivewayEntries.Systems.CurbRenderSystem") continue;
                MethodInfo Method(string name, int count) =>
                    type.GetMethods().Single(m => m.Name == name && m.GetParameters().Length == count);
                target = Method("TryTarget", 9);
                side = Method("EdgeSide", 2);
                drop = Method("SetLotDrop", 4);
                corners = Method("FitCorners", 2);
                assign = Method("Assign", 4);
                set = Method("SetAutomatic", 2);
                pair = set.GetParameters()[1].ParameterType.GetElementType();
                cutType = assign.GetParameters()[2].ParameterType;
                style = Enum.Parse(target.GetParameters()[8].ParameterType, "Commercial");
                lot = Activator.CreateInstance(drop.GetParameters()[3].ParameterType);
                renderer = system;
                Mod.Log.Info("Forecourt curb fitting available through Driveway Entries");
                break;
            }
        }

        public bool Fit(Entity key, Entity road, float3 mouth, float width, float2 normal, out float3 position, out bool wait)
        {
            position = default;
            wait = false;
            if (failed) return false;
            try
            {
                if (!tried) Find();
                if (renderer == null) return false;
                object[] args = { road, mouth, width, 14f, null, null, false, true, style };
                if (!(bool)target.Invoke(renderer, args))
                {
                    attempts.TryGetValue(key, out int n);
                    if (args[5] is string reason && reason.StartsWith("Waiting", StringComparison.Ordinal) && n < 5)
                    {
                        attempts[key] = n + 1;
                        wait = true;
                    }
                    return false;
                }
                object fit = args[4];
                Type type = fit.GetType();
                position = (float3)type.GetProperty("Position").GetValue(fit);
                float2 delta = mouth.xz - position.xz;
                // A junction search can also return a curb on a side street.
                if (math.dot(delta, normal) < .1f || math.length(delta) > 14f ||
                    math.abs(delta.x * normal.y - delta.y * normal.x) > 2f || math.abs(position.y - mouth.y) > 2f) return false;
                Entity primary = (Entity)type.GetField("Edge").GetValue(fit);
                object cut = Activator.CreateInstance(cutType);
                void Put(string field, object value) => cutType.GetField(field).SetValue(cut, value);
                Put("Position", position);
                Put("Side", side.Invoke(renderer, new object[] { primary, position }));
                Put("Width", width);
                Put("Depth", type.GetField("Depth").GetValue(fit));
                Put("Style", style);
                object[] levels = { cut, fit, width, lot };
                drop.Invoke(renderer, levels);
                object[] rounded = { levels[0], fit };
                corners.Invoke(renderer, rounded);
                var edges = (IList)assign.Invoke(renderer, new object[] { road, primary, rounded[0], false });
                if (edges.Count == 0) return false;
                var array = Array.CreateInstance(pair, edges.Count);
                edges.CopyTo(array, 0);
                set.Invoke(renderer, new object[] { key, array });
                placed.Add(key);
                used.Add(key);
                attempts.Remove(key);
                return true;
            }
            catch (Exception e)
            {
                failed = true;
                Mod.Log.Warn("Driveway Entries integration unavailable, keeping the asphalt: " + e.GetBaseException().Message);
                return false;
            }
        }

        public void Prune(HashSet<Entity> live)
        {
            foreach (Entity key in placed.Where(k => !live.Contains(k) || !used.Contains(k)).ToArray())
            {
                try { set.Invoke(renderer, new object[] { key, Array.CreateInstance(pair, 0) }); }
                catch (Exception e) { Mod.Log.Warn("Could not release forecourt curb: " + e.GetBaseException().Message); }
                placed.Remove(key);
            }
            used.Clear();
            foreach (Entity key in attempts.Keys.Where(k => !world.EntityManager.Exists(k)).ToArray()) attempts.Remove(key);
        }

        public void Forget()
        {
            Prune(new HashSet<Entity>());
            attempts.Clear();
            renderer = null;
            tried = failed = false;
        }
    }
}
