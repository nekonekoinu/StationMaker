using Colossal.UI.Binding;
using Game.UI.InGame;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>In the game's panel of a selected station: are its tracks parts of it, and a button that changes that. And that trains cannot turn back there, when a line needs it.</summary>
    public partial class StationTracksSection : InfoSectionBase
    {
        private DisplaySystem m_Display;
        private StationToolSystem m_Tool;
        private bool m_Whole, m_Stuck;
        private int m_Frame;

        protected override string group => nameof(StationTracksSection);

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Display = World.GetOrCreateSystemManaged<DisplaySystem>();
            m_Tool = World.GetOrCreateSystemManaged<StationToolSystem>();
            m_InfoUISystem.AddMiddleSection(this);
            AddBinding(new TriggerBinding("StationDisplayProto", "changeTracks", Change));
        }

        /// <summary>The tracks become parts of the station some frames after the button.</summary>
        protected override void OnPreUpdate()
        {
            if (!visible || !m_Display.IsStation(selectedEntity, out bool whole)) return;
            // the game looks for the ways of lines some time after a change
            if (whole != m_Whole || ++m_Frame % 30 == 0 && m_Display.TrainsAreStuck(selectedEntity) != m_Stuck) m_InfoUISystem.SetDirty();
        }

        protected override void Reset() { m_Whole = m_Stuck = false; }

        protected override void OnUpdate()
        {
            visible = m_Display.Usable && m_Display.IsStation(selectedEntity, out m_Whole);
            m_Stuck = visible && m_Display.TrainsAreStuck(selectedEntity);
        }

        protected override void OnProcess() { }

        public override void OnWriteProperties(IJsonWriter writer)
        {
            writer.PropertyName("whole");
            writer.Write(m_Whole);
            writer.PropertyName("stuck");
            writer.Write(m_Stuck);
        }

        private void Change()
        {
            Entity station = selectedEntity;
            if (!m_Display.IsStation(station, out bool whole)) return;
            if (whole) m_Display.Part(station); else m_Tool.Join(station);
            m_InfoUISystem.SetDirty();
        }
    }
}
