using System;
using System.Reflection;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    /// <summary>
    /// The game offers to relocate whatever stands on the map. A station whose tracks are parts of it takes them along (Moving.cs); those whose tracks
    /// are on their own stay where they are: their platforms would be elsewhere than the trains. What was added to a station can be relocated as ever.
    /// </summary>
    public partial class DisplaySystem
    {
        private ToolSystem m_ToolInHand;
        private ObjectToolSystem m_ObjectTool;
        private DefaultToolSystem m_NoTool;

        private static readonly MethodInfo s_Reset = typeof(ToolBaseSystem).GetMethod("ResetActions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly Func<ToolBaseSystem, Game.Input.IProxyAction>[] s_Buttons = { RailMenu.Getter("applyAction"), RailMenu.Getter("secondaryApplyAction"), RailMenu.Getter("cancelAction") };
        private int m_LookAtButtons;
        private bool m_ButtonsFailed;

        /// <summary>
        /// The mouse buttons are to belong to the tool in hand only. When a tool is taken out of the player's hand before it has run even once, as below, the game's UI may have turned its buttons on by
        /// then (toggleToolOptions), and the game turns them off only when a tool stops that has run. Then a button went on belonging to a tool that is not in use, and tools of other mods with a
        /// binding of their own for it (Move It) got no more clicks until the game was closed.
        /// </summary>
        private void FreeButtons()
        {
            if (m_ButtonsFailed || s_Reset == null || Array.IndexOf(s_Buttons, null) >= 0 || m_LookAtButtons-- > 0) return;
            m_LookAtButtons = 10;
            try
            {
                foreach (ToolBaseSystem tool in m_ToolInHand.tools)
                {
                    // one that is about to run, or to stop, is seen to by the game; tools of other mods are none of our business
                    if (tool == null || tool == m_ToolInHand.activeTool || tool.Enabled || tool.GetType().Assembly != typeof(ToolBaseSystem).Assembly && tool.GetType().Assembly != typeof(DisplaySystem).Assembly || !Array.Exists(s_Buttons, of => of(tool)?.shouldBeEnabled == true)) continue;
                    s_Reset.Invoke(tool, null);
                    Mod.Log.Info($"A mouse button still belonged to {tool.GetType().Name}, which is not in use; it is free again");
                }
            }
            catch (Exception e) { m_ButtonsFailed = true; Mod.Log.Error(e, "Could not look at the buttons of the game's tools"); }
        }

        /// <summary>Once a frame: has the game's tool taken up one of the stations to move it? It is put down again when that cannot be moved.</summary>
        private void KeepInPlace()
        {
            m_ToolInHand ??= World.GetOrCreateSystemManaged<ToolSystem>();
            m_ObjectTool ??= World.GetOrCreateSystemManaged<ObjectToolSystem>();
            m_NoTool ??= World.GetOrCreateSystemManaged<DefaultToolSystem>();
            FreeButtons();
            if (m_LetGoFor > 0) m_LetGoFor--;
            bool moves = m_ToolInHand.activeTool == m_ObjectTool && m_ObjectTool.mode == ObjectToolSystem.Mode.Move;
            Entity hand = moves ? InHand() : Entity.Null;
            if (m_Moving != null && (hand != m_Moving.Station || !Stands(hand))) LetGo();
            LookForLeftovers();
            if (!moves) return;
            if (m_ObjectTool.prefab is BuildingPrefab way && m_Prefabs.TryGetEntity(way, out Entity kind) && WaySet().Contains(kind))
            {
                m_ToolInHand.activeTool = m_NoTool;
                m_LookAtButtons = 0;
                BugReport.Say(Mod.Japanese
                    ? "連絡通路は再配置できません。2 つの駅の位置に合わせた形になっているためです。\n\n不要になったときは、通路だけを撤去できます。"
                    : En("Covered walkways cannot be relocated, because each one is shaped to fit the positions of two stations.\n\nIf you no longer need a walkway, you can demolish it on its own."));
                return;
            }
            if (!(m_ObjectTool.prefab is StaticObjectPrefab p) || !m_Shapes.TryGetValue(p.name, out StaticObjectPrefab own) || own != p) return;
            bool later;
            if (m_Moving != null && !m_FollowFailed && !m_MovingFailed && !m_OwnFailed && !m_AsideFailed && IsStation(hand, out bool whole) && whole) return;       // it is under way
            if (m_Moving != null) LetGo();      // its tracks were parted from it meanwhile, or nothing goes along any more
            string why;
            try { why = WhyNot(hand, out later); if (why == null) { PickUp(hand); return; } }
            catch (Exception e) { m_MovingFailed = true; LetGo(); Mod.Log.Error(e, "Could not get a station ready to be relocated; it stays where it is"); why = WhyNot(hand, out later); }
            m_ToolInHand.activeTool = m_NoTool;
            m_LookAtButtons = 0;
            Mod.Log.Info($"The station {p.name} was to be relocated; that is not possible: {why}");
            if (later) BugReport.Say(Mod.Japanese ? $"いまは、この駅を再配置できません。{why}" : En($"This station cannot be relocated right now. {why}"));
            else BugReport.Say(Mod.Japanese
                ? $"この駅は再配置できません。{why}\n\n場所を変えるときは、この駅を撤去して、新しい場所に作り直してください。"
                : En($"This station cannot be relocated. {why}\n\nTo move it, demolish it and build a new one at the new location."));
        }
    }
}
