// A do-nothing probe mod for diagnosing start-up stalls.
//
// It loads exactly the way Sims 3 Access does (a [Tunable] Bootstrap whose
// static constructor opens a ScriptError log and submits a Task), but its
// task only writes a timestamped heartbeat about once a second and notes
// when the game's first modal dialog appears. No key hooks, no window-tree
// walking, none of the mod's code. Installed INSTEAD of Sims3Access.package,
// it tells apart "the game stalls on its own" from "something the mod does
// makes it stall".
using System;
using Sims3.SimIFace;
using Sims3.UI;

[assembly: Tunable]

namespace Sims3AccessProbe
{
    public class Bootstrap
    {
        [Tunable]
        private static bool kInstantiator;

        private static uint sHandle;
        private static bool sOpen;

        static Bootstrap()
        {
            try { Simulator.CreateScriptErrorFile(ref sHandle); sOpen = true; } catch { sOpen = false; }
            Log("=== Sims 3 Access probe ===");
            try { Simulator.AddObject(new ProbeTask()); Log("probe task submitted"); }
            catch (Exception ex) { Log("probe submit failed: " + ex.Message); }
        }

        public static void Log(string message)
        {
            if (!sOpen) return;
            try
            {
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n\0";
                Simulator.AppendToScriptErrorFile(sHandle, line.ToCharArray());
            }
            catch
            {
            }
        }
    }

    public class ProbeTask : Task
    {
        private int mFrames;
        private bool mSawModal;

        public override void Simulate()
        {
            mFrames++;
            if (mFrames % 60 != 0) return;
            bool modal = false;
            try { modal = UIManager.GetModalWindow() != null; } catch { }
            if (modal && !mSawModal)
            {
                mSawModal = true;
                Bootstrap.Log("FIRST DIALOG at frame " + mFrames);
            }
            Bootstrap.Log("probe alive frame " + mFrames + (modal ? " (dialog up)" : ""));
        }
    }
}
