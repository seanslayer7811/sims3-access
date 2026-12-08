// Automatic messages, after Sims 4 Access Plus: low needs, work and school in
// the next hour, new bills, game speed changes, build / live mode, and an
// action given while the game is paused. Each can be switched off in the
// accessibility menu (Settings). Checked about twice a second from the
// reader's tick; every message is said once per change, not repeated.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.UI;

namespace Sims3Access
{
    public static class Alerts
    {
        public static bool LowNeeds = true;
        public static bool WorkSoon = true;
        public static bool Bills = true;
        public static bool Speed = true;
        public static bool Modes = true;
        public static bool PausedAction = true;
        public static bool ObjectStates = true;   // dirty / broken in the scanner and cursor
        public static bool Doing = true;          // what your Sim is doing, as it changes (Watch)

        private static DateTime sNext = DateTime.MinValue;
        private static Sim sSim;
        private static readonly Dictionary<CommodityKind, bool> sLow = new Dictionary<CommodityKind, bool>();
        private static bool sWorkWarned, sSchoolWarned;
        private static int sBillCount = -1;
        private static int sSpeed = -1;
        private static string sMode;
        private static int sQueue = -1;

        private static readonly CommodityKind[] kNeeds = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder,
                                                           CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Fun };
        private static readonly string[] kNeedNames = { "Hunger", "Energy", "Bladder", "Hygiene", "Social", "Fun" };

        public static void Tick()
        {
            DateTime now = DateTime.Now;
            if (now < sNext) return;
            sNext = now.AddMilliseconds(500);

            Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null) { sSim = null; return; }
            if (!ReferenceEquals(sim, sSim))
            {
                // A new Sim (or a fresh load): start from how things are, silently.
                sSim = sim;
                sLow.Clear();
                foreach (CommodityKind k in kNeeds) sLow[k] = Percent(sim, k) < 25;
                sBillCount = BillCount(sim);
                sSpeed = SpeedNow();
                sMode = ModeNow();
                sQueue = QueueCount(sim);
                return;
            }
            try { CheckNeeds(sim); } catch (Exception ex) { Bootstrap.Log("alerts needs: " + ex.Message); }
            try { CheckWork(sim); } catch (Exception ex) { Bootstrap.Log("alerts work: " + ex.Message); }
            try { CheckBills(sim); } catch (Exception ex) { Bootstrap.Log("alerts bills: " + ex.Message); }
            try { CheckMode(); } catch (Exception ex) { Bootstrap.Log("alerts mode: " + ex.Message); }
            try { CheckPausedAction(sim); } catch (Exception ex) { Bootstrap.Log("alerts queue: " + ex.Message); }
        }

        private static int Percent(Sim sim, CommodityKind k)
        {
            try { return (int)((sim.Motives.GetValue(k) + 100f) / 2f); }
            catch { return 100; }
        }

        private static void CheckNeeds(Sim sim)
        {
            for (int i = 0; i < kNeeds.Length; i++)
            {
                int pct = Percent(sim, kNeeds[i]);
                bool wasLow;
                sLow.TryGetValue(kNeeds[i], out wasLow);
                // Low below 25 percent; it must recover past 40 to be said again.
                if (!wasLow && pct < 25)
                {
                    sLow[kNeeds[i]] = true;
                    if (LowNeeds) Bootstrap.Say(Words.Clean(sim.FirstName) + "'s " + kNeedNames[i].ToLower() + " is low, " + pct + " percent.");
                }
                else if (wasLow && pct > 40)
                {
                    sLow[kNeeds[i]] = false;
                }
            }
        }

        private static void CheckWork(Sim sim)
        {
            if (sim.CareerManager == null) return;
            Warn(sim.CareerManager.Occupation, "work", ref sWorkWarned, sim);
            Warn(sim.CareerManager.School, "school", ref sSchoolWarned, sim);
        }

        /// <summary>Once when work is under an hour away; again only after it was over two hours away.</summary>
        private static void Warn(Occupation job, string what, ref bool warned, Sim sim)
        {
            if (job == null) return;
            bool workDay = false;
            float hours = 99f;
            try { workDay = job.IsWorkDay; hours = job.HoursUntilWork; } catch { return; }
            if (hours > 2f) { warned = false; return; }
            if (warned || !workDay || hours <= 0f || hours > 1f) return;
            warned = true;
            if (!WorkSoon) return;
            int minutes = (int)Math.Round(hours * 60f);
            Bootstrap.Say(Words.Clean(sim.FirstName) + " has " + what + " in " + (minutes <= 1 ? "a minute" : minutes + " minutes") + ".");
        }

        private static int BillCount(Sim sim)
        {
            try
            {
                Lot home = sim.LotHome;
                if (home == null) return 0;
                List<Bill> bills = Bill.GetAllBillsInMailbox(home);
                return bills == null ? 0 : bills.Count;
            }
            catch
            {
                return 0;
            }
        }

        public static string BillWords(Sim sim)
        {
            try
            {
                Lot home = sim.LotHome;
                if (home == null) return null;
                List<Bill> bills = Bill.GetAllBillsInMailbox(home);
                if (bills == null || bills.Count == 0) return "No bills in the mailbox";
                uint total = 0;
                foreach (Bill b in bills) total += b.Amount;
                return bills.Count + (bills.Count == 1 ? " bill" : " bills") + " in the mailbox, " + Words.Money((int)total);
            }
            catch
            {
                return null;
            }
        }

        private static void CheckBills(Sim sim)
        {
            int n = BillCount(sim);
            if (n > sBillCount && sBillCount >= 0 && Bills)
            {
                string words = BillWords(sim);
                Bootstrap.Say("A bill arrived. " + (words ?? "") + ". Pay it at the mailbox.");
            }
            sBillCount = n;
        }

        private static int SpeedNow()
        {
            try { return (int)Sims3.Gameplay.Gameflow.CurrentGameSpeed; } catch { return -1; }
        }

        /// <summary>The game is paused (by the player, or by build and buy mode).</summary>
        public static bool Paused
        {
            get { return SpeedNow() == (int)Gameflow.GameSpeed.Pause; }
        }

        public static string SpeedWords()
        {
            switch (SpeedNow())
            {
                case (int)Gameflow.GameSpeed.Pause: return "paused";
                case (int)Gameflow.GameSpeed.Normal: return "normal speed";
                case (int)Gameflow.GameSpeed.Double: return "fast";
                case (int)Gameflow.GameSpeed.Triple: return "faster";
                case (int)Gameflow.GameSpeed.Skip: return "skipping ahead";
            }
            return null;
        }

        private static void CheckSpeed()
        {
            int s = SpeedNow();
            if (s == sSpeed || s < 0) return;
            sSpeed = s;
            string w = SpeedWords();
            if (Speed && w != null) Bootstrap.Say("Game " + w + ".");
        }

        private static string ModeNow()
        {
            try
            {
                if (Responder.Instance.InBuildMode) return "build";
                if (Responder.Instance.InBuyMode) return "buy";
            }
            catch
            {
            }
            return "live";
        }

        private static void CheckMode()
        {
            string m = ModeNow();
            if (m == sMode) return;
            sMode = m;
            if (!Modes) return;
            // Buy mode announces itself with the catalogue.
            if (m == "build") Bootstrap.Say("Build mode. Ctrl+Alt+B for the build cursor, Ctrl+Alt+H for build tools.");
            else if (m == "live") Bootstrap.Say("Live mode.");
        }

        private static int QueueCount(Sim sim)
        {
            try { return sim.InteractionQueue.Count; } catch { return 0; }
        }

        private static void CheckPausedAction(Sim sim)
        {
            int n = QueueCount(sim);
            bool paused = SpeedNow() == (int)Gameflow.GameSpeed.Pause;
            if (n > sQueue && sQueue >= 0 && paused && PausedAction)
            {
                Bootstrap.Say("The game is paused. The action will start when you unpause.");
            }
            sQueue = n;
        }
    }
}
