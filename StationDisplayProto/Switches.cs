using System;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Node = Game.Net.Node;

namespace StationDisplayProto
{
    /// <summary>A stretch where trains change tracks, around a node in the middle of a track; see Crossover for what the words mean.</summary>
    public sealed class Switch
    {
        public Entity Node;
        /// <summary>From the start to the end.</summary>
        public float2 Way;
        /// <summary>Metres from the start to the node and from there to the end.</summary>
        public float Before, After;
        public int Shape;
        public readonly List<(int A, int B)> Pairs = new List<(int A, int B)>();
    }

    /// <summary>
    /// The crossovers of a city, kept in its save. The node itself carries the game's own mark for a junction (Upgraded), which has the game make rails from every track to every
    /// other one there; RailLaneSystem takes away those that were not asked for, and JointShapeSystem makes the place as long as it should be. Without the mod all these rails are there,
    /// close together.
    /// </summary>
    public class SwitchRecords : GameSystemBase, IDefaultSerializable
    {
        private const int Version = 1, Most = 100000;

        private readonly Dictionary<Entity, Switch> m_All = new Dictionary<Entity, Switch>();
        private bool m_Broken;

        public IEnumerable<Switch> All => m_All.Values;
        public int Count => m_All.Count;

        protected override void OnUpdate() { }

        /// <summary>What there is at a node; for one of a preview at the one it stands for.</summary>
        public Switch At(Entity node)
        {
            if (m_All.Count == 0) return null;
            if (m_All.TryGetValue(node, out Switch s)) return s;
            return EntityManager.HasComponent<Temp>(node) && m_All.TryGetValue(EntityManager.GetComponentData<Temp>(node).m_Original, out s) ? s : null;
        }

        /// <summary>Also marks the node. The caller has the place made anew.</summary>
        public void Set(Switch s) { m_All[s.Node] = s; Mark(s.Node, true); }

        public void Remove(Entity node) { if (m_All.Remove(node)) Mark(node, false); }

        /// <summary>The node is gone.</summary>
        public void Drop(Entity node) => m_All.Remove(node);

        private void Mark(Entity node, bool on)
        {
            if (!EntityManager.Exists(node) || EntityManager.HasComponent<Deleted>(node)) return;
            Upgraded u = EntityManager.HasComponent<Upgraded>(node) ? EntityManager.GetComponentData<Upgraded>(node) : default;
            if (on) u.m_Flags.m_General |= CompositionFlags.General.Intersection; else u.m_Flags.m_General &= ~CompositionFlags.General.Intersection;
            if (u.m_Flags == default(CompositionFlags)) EntityManager.RemoveComponent<Upgraded>(node);
            else if (EntityManager.HasComponent<Upgraded>(node)) EntityManager.SetComponentData(node, u);
            else EntityManager.AddComponentData(node, u);
        }

        private bool Stands(Entity node) => EntityManager.Exists(node) && EntityManager.HasComponent<Node>(node) && !EntityManager.HasComponent<Deleted>(node) && !EntityManager.HasComponent<Temp>(node);

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            var all = new List<Switch>();
            foreach (Switch s in m_All.Values) if (Stands(s.Node)) all.Add(s);
            writer.Write(Version);
            writer.Write(all.Count);
            foreach (Switch s in all)
            {
                writer.Write(s.Node);
                writer.Write(s.Way);
                writer.Write(s.Before);
                writer.Write(s.After);
                writer.Write(s.Shape);
                writer.Write(s.Pairs.Count);
                foreach ((int a, int b) in s.Pairs) { writer.Write(a); writer.Write(b); }
            }
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            m_All.Clear();
            m_Broken = false;
            reader.Read(out int version);
            reader.Read(out int count);
            if (version != Version || count < 0 || count > Most) { m_Broken = true; Mod.Log.Warn($"The crossovers of this city are of another version ({version}, {count}); they are left out"); return; }
            for (int i = 0; i < count; i++)
            {
                var s = new Switch();
                reader.Read(out s.Node);
                reader.Read(out s.Way);
                reader.Read(out s.Before);
                reader.Read(out s.After);
                reader.Read(out s.Shape);
                reader.Read(out int pairs);
                if (pairs < 0 || pairs > 64) { m_Broken = true; Mod.Log.Error("The crossovers of this city are damaged; those after the first " + m_All.Count + " are left out"); return; }
                for (int j = 0; j < pairs; j++) { reader.Read(out int a); reader.Read(out int b); if (a >= 0 && b > a && !s.Pairs.Contains((a, b))) s.Pairs.Add((a, b)); }
                if (s.Node != Entity.Null) m_All[s.Node] = s;
            }
        }

        public void SetDefaults(Context context) { m_All.Clear(); m_Broken = false; }

        protected override void OnGameLoaded(Context context)
        {
            base.OnGameLoaded(context);
            foreach (Entity n in new List<Entity>(m_All.Keys)) if (!Stands(n)) m_All.Remove(n);
            foreach (Switch s in m_All.Values) Mark(s.Node, true);
            if (m_All.Count > 0 || m_Broken) Mod.Log.Info($"Crossovers in this city: {m_All.Count}");
        }
    }

    /// <summary>
    /// The game makes one track of two that lie in a line whenever the node between them is touched by what is being built. Those with a crossover stay: it leaves out nodes
    /// of nets with fixed pieces, so they look like such to it (NodeReductionSystem) and to nothing else. All nodes stay while those at the ends of a station are made: with one end done the
    /// game would move that node, or take it away, when it comes to the other.
    /// </summary>
    public partial class SwitchGuardSystem : GameSystemBase
    {
        private SwitchRecords m_Switches;
        private StationToolSystem m_Tool;
        private EntityQuery m_Nodes;
        internal readonly List<Entity> Held = new List<Entity>();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Switches = World.GetOrCreateSystemManaged<SwitchRecords>();
            m_Tool = World.GetOrCreateSystemManaged<StationToolSystem>();
            m_Nodes = GetEntityQuery(ComponentType.ReadOnly<Node>(), ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Updated>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Fixed>());
        }

        protected override void OnUpdate()
        {
            bool all = m_Tool.Ordering;
            if (!all && m_Switches.Count == 0 || m_Nodes.IsEmptyIgnoreFilter) return;
            using NativeArray<Entity> nodes = m_Nodes.ToEntityArray(Allocator.Temp);
            foreach (Entity n in nodes) if (all || m_Switches.At(n) != null) Held.Add(n);
            foreach (Entity n in Held) EntityManager.AddComponent<Fixed>(n);
        }

        /// <summary>Right after the game has looked.</summary>
        internal void Release()
        {
            foreach (Entity n in Held) if (EntityManager.Exists(n)) EntityManager.RemoveComponent<Fixed>(n);
            Held.Clear();
        }
    }

    public partial class SwitchReleaseSystem : GameSystemBase
    {
        private SwitchGuardSystem m_Guard;

        protected override void OnCreate() { base.OnCreate(); m_Guard = World.GetOrCreateSystemManaged<SwitchGuardSystem>(); }

        protected override void OnUpdate() { if (m_Guard.Held.Count > 0) m_Guard.Release(); }
    }
}
