using System;
using System.Collections.Generic;
using System.Numerics;

namespace StationStudio
{
    /// <summary>
    /// The lists a model is made in, used for one model after the other. A large station filled 560 MB of them, new for each level of detail and
    /// each time grown from nothing (up to 0.70.3); with what the game itself has in memory, every clearing up of such leftovers takes about a second,
    /// in which all threads stand still. Nothing of what comes out of here may point back into it.
    /// </summary>
    public sealed class Workroom
    {
        internal readonly List<Vtx> V = new List<Vtx>();
        internal readonly List<Mat> M = new List<Mat>();
        internal readonly GameModel.Scratch Parts = new GameModel.Scratch();

        [ThreadStatic] static Workroom _next;
        /// <summary>For the model that is made next on this thread; its Mesh is good until the next call.</summary>
        public void Open() { V.Clear(); M.Clear(); _next = this; }
        /// <summary>For the first Mesh after Open, which is that of the whole building; null for all others.</summary>
        internal static Workroom Take() { Workroom r = _next; _next = null; return r; }
        /// <summary>When the model is made, whether it used the room or not.</summary>
        public void Close() => _next = null;

        static readonly Stack<Workroom> s_Free = new Stack<Workroom>(); static bool s_Keep;
        /// <summary>While many stations are made the rooms wait for the next one; at other times nothing of them stays.</summary>
        public static bool Keep { set { lock (s_Free) { s_Keep = value; if (!value) s_Free.Clear(); } } }
        public static Workroom Borrow() { lock (s_Free) return s_Free.Count > 0 ? s_Free.Pop() : new Workroom(); }
        public static void Return(Workroom r) { r.Close(); lock (s_Free) if (s_Keep) s_Free.Push(r); }
    }
}
