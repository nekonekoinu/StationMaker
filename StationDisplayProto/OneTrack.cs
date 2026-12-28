using System;
using System.Globalization;
using System.Linq;
using Game.City;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using StationStudio;
using Unity.Entities;

namespace StationDisplayProto
{
    /// <summary>The page of tracks when several are laid as one net: what they are like is set in the menu, and the net for it is made when the player has stopped changing it.</summary>
    public partial class RailMenu
    {
        private const int Rest = 12;        // frames without a change until the net is made: every distance is a net of its own

        private TrackKinds m_Kinds;
        private CityConfigurationSystem m_City;
        private int m_Wait = -1;            // frames until the net in hand is changed; -1 = it is the right one
        private const int Patience = 300;
        private int m_Tried;                // frames in which it was not there yet
        private bool m_Broken;

        private TrackKinds Kinds => m_Kinds ??= m_World.GetOrCreateSystemManaged<DisplaySystem>().Kinds;

        /// <summary>The game turns such a net round where traffic keeps to the left.</summary>
        private bool Lefthand => (m_City ??= m_World.GetOrCreateSystemManaged<CityConfigurationSystem>()).leftHandTraffic;

        /// <summary>The tracks are laid as one net instead of side by side.</summary>
        public bool AsOne => Settings.AsOne && CanBeOne;

        private TrackKind Kind => Settings.TrackKind.As(Metro);

        /// <summary>Once the player may lay the game's own double track.</summary>
        private bool CanBeOne => m_World.GetOrCreateSystemManaged<DisplaySystem>().Usable && FindUsual() is Item t && !t.Locked;

        private Item m_Usual;
        private Item FindUsual()
        {
            if (m_Usual != null && m_Usual.Prefab.name == UsualTrack && Entities.Exists(m_Usual.Entity)) { m_Usual.Locked = Entities.HasComponent<Locked>(m_Usual.Entity) && Entities.IsComponentEnabled<Locked>(m_Usual.Entity); return m_Usual; }
            return m_Usual = m_Prefabs.TryGetPrefab(new PrefabID(nameof(TrackPrefab), UsualTrack), out PrefabBase p) && m_Prefabs.TryGetEntity(p, out Entity e) ? Describe(e) : null;
        }

        public void SetAsOne(bool one)
        {
            if (one && AsOne && !Crossing && Open && Page == Tracks && m_Wait < 0 && m_Tools.activeTool != m_Net) { m_Wait = m_Tried = 0; return; }       // laid down with the Escape key, for one
            if (!Open || Page != Tracks || one == AsOne && !Crossing || one && !CanBeOne) return;
            if (one && CanAbreast) { m_LastCount = Count; m_LastGap = Gap; }
            Settings.SetAsOne(one);
            m_Stale = true;
            if (AsOne) { if (IsTrainTrack(m_Net.prefab)) m_Net.parallelCount = 0; m_Wait = m_Tried = 0; return; }
            m_Wait = -1;
            Item t = FindTracks().Find(x => !x.Locked && x.Entity == m_LastTrack) ?? FindUsual();
            if (t == null || t.Locked) { m_Tools.activeTool = m_Default; return; }
            Take(t);
            Abreast(m_LastCount, m_LastGap);
        }

        /// <summary>What the menu sends: "count 4", "gap 1 105" (which one, -1 = all; tenths of a metre), "widen -10" (every one by so much), "ways 2" (a pattern), "turn 0" (one track) or "kind" with the name of one; "save" keeps what is set now; "remove" and "forget" with a name take one out of those kept or those laid before, "place 2" with a name puts a kept one there, "ready" brings back those that were there from the start; "joint 2" is how long joints are made, see Settings.Joints. Places are counted as they are seen.</summary>
        public void Change(string what)
        {
            if (!Open || Page != Tracks || !AsOne) return;
            string[] w = (what ?? "").Split(new[] { ' ' }, 2);
            if (w[0] == "ready") { Settings.KeepReady(); return; }
            if (w[0] == "save") { Settings.Keep(Kind); return; }
            if ((w[0] == "remove" || w[0] == "forget") && w.Length == 2) { if (TrackKind.Read(w[1]) is TrackKind gone) { if (w[0] == "remove") Settings.Discard(gone); else Settings.Forget(gone); } return; }
            if (w[0] == "place" && w.Length == 2)
            {
                string[] to = w[1].Split(new[] { ' ' }, 2);
                if (to.Length == 2 && int.TryParse(to[0], NumberStyles.None, CultureInfo.InvariantCulture, out int at) && TrackKind.Read(to[1]) is TrackKind moved) Settings.Place(moved, at);
                return;
            }
            int[] n = w.Length < 2 ? Array.Empty<int>() : w[1].Split(' ').Select(s => int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int i) ? i : 0).ToArray();
            if (w[0] == "joint" && n.Length == 1) { Settings.SetJoints(n[0]); return; }
            TrackKind k = Kind, was = k;
            if (w[0] == "count" && n.Length == 1) k = k.WithCount(n[0]);
            else if (w[0] == "gap" && n.Length == 2) k = k.WithGap(n[0] < 0 || !Lefthand ? n[0] : k.Gaps.Length - 1 - n[0], n[1]);
            else if (w[0] == "widen" && n.Length == 1) for (int i = 0; i < k.Gaps.Length; i++) k = k.WithGap(i, k.Gaps[i] + n[0]);
            else if (w[0] == "ways" && n.Length == 1 && n[0] >= 0 && n[0] <= TrackKind.Same) k = k.WithWays(n[0]);
            else if (w[0] == "turn" && n.Length == 1) k = k.Turn(Lefthand ? k.Count - 1 - n[0] : n[0]);
            else if (w[0] == "kind" && w.Length == 2 && TrackKind.Read(w[1]) is TrackKind given) k = given.As(Metro);
            // the same one again: taken up once more when it was laid down meanwhile, with the Escape key for one
            if (k.Equals(was)) { if (m_Wait < 0 && m_Tools.activeTool != m_Net && !m_Switches.InUse) m_Wait = m_Tried = 0; return; }
            Settings.SetTrackKind(k);
            m_Wait = Rest;
            m_Tried = 0;
        }

        /// <summary>Once a frame on this page.</summary>
        private void HoldOne()
        {
            if (!Open || Page != Tracks) { m_Wait = -1; return; }
            if (!AsOne) { m_Wait = -1; m_Tried = 0; return; }       // not in this city, say, where the underground is not to be had yet
            if (m_Tools.activeTool == m_Net && m_Net.applyMode == ApplyMode.Apply && m_Net.prefab is TrackPrefab laid && TrackKind.Read(laid.name) is TrackKind k) Settings.Lay(k);
            if (m_Wait < 0 || m_Wait-- > 0) return;
            m_Wait = 0;                     // until it is there
            TrackPrefab net = Kinds.Get(Kind);
            Entity e = Entity.Null;
            if (net != null && m_Prefabs.TryGetEntity(net, out e)) m_Tried = 0;
            else
            {
                if (!Kinds.Failed(Kind) && ++m_Tried < Patience) return;
                if (m_Tried >= Patience) Mod.Log.Error("The game did not set this track up: " + Kind.Name);
                m_Tried = 0;
                m_Wait = -1;
                m_Broken = true;
                Settings.SetAsOne(false);
                Settings.SetTrackKind(TrackKind.Usual(false));
                m_Stale = true;
                m_Tools.activeTool = m_Default;
                return;
            }
            if (m_Tools.activeTool is BulldozeToolSystem) return;      // after that
            m_Wait = -1;
            m_Broken = false;
            if (IsTrainTrack(m_Net.prefab)) m_Net.parallelCount = 0;       // a road has a number of its own
            if (m_Net.mode == NetToolSystem.Mode.Grid) m_Net.mode = NetToolSystem.Mode.Straight;
            Take(new Item { Entity = e, Prefab = net });
            if (IsTrainTrack(m_Net.prefab)) m_Net.parallelCount = 0;
        }

        /// <summary>
        /// For the menu, parts by ";": 1 = laid as one; 1 = that can be chosen; the ways of the tracks as they are seen (a along, b against, t both ways); the distances in tenths of a metre;
        /// which pattern the ways follow; 1 = the net is being made, 2 = it could not be made; its name; 1 = traffic keeps to the left; how many are kept; how long joints are made; then those and the ones laid before: name, ways and distances with ":" between.
        /// </summary>
        public string One
        {
            get
            {
                if (!Open || Page != Tracks) return "";
                bool can = CanBeOne;
                TrackKind k = Kind;
                return string.Join(";", new[] { Settings.AsOne && can ? "1" : "0", can ? "1" : "0", Seen(k), k.Pattern.ToString(CultureInfo.InvariantCulture), m_Wait >= 0 ? "1" : m_Broken ? "2" : "0", k.As(false).Name, Lefthand ? "1" : "0", Settings.Saved.Count.ToString(CultureInfo.InvariantCulture), Settings.Joints.ToString(CultureInfo.InvariantCulture) }
                    .Concat(Settings.Saved.Concat(Settings.Laid).Select(l => l.As(false).Name + ":" + Seen(l).Replace(';', ':'))));
            }
        }

        private string Seen(TrackKind k)
        {
            (TrackWay[] ways, int[] gaps) = k.Seen(Lefthand);
            return new string(ways.Select(w => "abt"[(int)w]).ToArray()) + ";" + string.Join(",", gaps);
        }
    }
}
