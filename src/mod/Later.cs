// Do something a moment from now, measured in real time and run from the
// reader's per-frame tick.
//
// Simulator.Sleep inside a OneShotFunctionTask counts simulation time, which
// stands still while the game is paused - and build mode pauses it, as does
// the player pressing P. Look mode waited for a camera move that way and never
// spoke again; the wall, floor and door tools would have hung the same way.
// The reader's tick runs every frame whatever the game speed.
using System;
using System.Collections.Generic;

namespace Sims3Access
{
    public static class Later
    {
        public delegate void Step();

        private class Pending
        {
            public DateTime At;
            public Step Do;
        }

        private static readonly List<Pending> sQueue = new List<Pending>();

        /// <summary>Run this in about this many milliseconds.</summary>
        public static void After(int ms, Step step)
        {
            Pending p = new Pending();
            p.At = DateTime.Now.AddMilliseconds(ms);
            p.Do = step;
            sQueue.Add(p);
        }

        /// <summary>Called every frame by the reader.</summary>
        public static void Tick()
        {
            if (sQueue.Count == 0) return;
            DateTime now = DateTime.Now;
            // Take the due ones out first: a step may queue the next.
            List<Pending> due = null;
            for (int i = sQueue.Count - 1; i >= 0; i--)
            {
                if (sQueue[i].At > now) continue;
                if (due == null) due = new List<Pending>();
                due.Insert(0, sQueue[i]);
                sQueue.RemoveAt(i);
            }
            if (due == null) return;
            foreach (Pending p in due)
            {
                try { p.Do(); }
                catch (Exception ex) { Bootstrap.Log("later step failed: " + ex); }
            }
        }
    }
}
