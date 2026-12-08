// Which Sim we are talking about.
//
// Sim.ActiveActor is not "your Sim" - it is PlumbBob.SelectedActor, the Sim the
// player has CLICKED. At the start of a new game nobody has clicked anything,
// so it is null, and every screen that keyed off it quietly decided it did not
// apply. The whole of live mode went missing that way: the game was running,
// the household was there, and the mod reported nothing at all.
//
// So: ask who is selected, and if the answer is nobody, fall back to whoever
// the player is entitled to control. Selecting a Sim then becomes a thing the
// player can DO rather than a precondition they cannot meet.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;

namespace Sims3Access
{
    public static class Who
    {
        /// <summary>The Sim to report on: the selected one, or the first playable.</summary>
        public static Sim Active()
        {
            try
            {
                Sim chosen = Sim.ActiveActor;
                if (chosen != null) return chosen;
            }
            catch
            {
            }

            List<Sim> mine = Household();
            if (mine.Count > 0) return mine[0];

            // Nobody selectable. Right after a new household moves in, the
            // game can be running with nobody marked selectable yet (Buy and
            // Build Mode greyed out too), and the whole scanner went missing.
            // The active household's Sims are still ours.
            try
            {
                Sims3.Gameplay.CAS.Household active = Sims3.Gameplay.CAS.Household.ActiveHousehold;
                if (active != null && active.AllActors != null)
                {
                    foreach (Sim s in active.AllActors) if (s != null) return s;
                }
            }
            catch
            {
            }
            // No active household either: the household that lives on the
            // lot being played.
            try
            {
                Lot lot = LotManager.ActiveLot;
                if (lot != null && !lot.IsWorldLot)
                {
                    foreach (Sims3.Gameplay.CAS.Household h in Sims3.Gameplay.CAS.Household.sHouseholdList)
                    {
                        if (h == null || h.LotHome == null || h.LotHome.LotId != lot.LotId) continue;
                        if (h.AllActors == null) continue;
                        foreach (Sim s in h.AllActors) if (s != null) return s;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool sDiagnosed;

        /// <summary>
        /// In live mode with no Sim found: write what the game has, once, so the
        /// next log says why, and tell the player.
        /// </summary>
        public static void DiagnoseMissing()
        {
            if (sDiagnosed) return;
            bool live = false;
            try { live = Sims3.Gameplay.GameStates.IsLiveState && Sims3.Gameplay.GameStates.IsInWorld(); } catch { }
            if (!live || Active() != null) return;
            sDiagnosed = true;
            try
            {
                Bootstrap.Log("=== no Sim found in live mode ===");
                Sim selected = null;
                try { selected = PlumbBob.SelectedActor; } catch { }
                Bootstrap.Log("selected actor: " + (selected == null ? "none" : Words.Clean(selected.Name)));
                Sims3.Gameplay.CAS.Household active = null;
                try { active = Sims3.Gameplay.CAS.Household.ActiveHousehold; } catch { }
                Bootstrap.Log("active household: " + (active == null ? "none" : Words.Clean(active.Name) +
                              ", actors " + (active.AllActors == null ? 0 : active.AllActors.Count)));
                Lot lot = null;
                try { lot = LotManager.ActiveLot; } catch { }
                Bootstrap.Log("active lot: " + (lot == null ? "none" : lot.LotId + " " + Words.Clean(lot.Address)));
                Sim[] all = null;
                try { all = Sims3.Gameplay.Queries.GetObjects<Sim>(); } catch { }
                Bootstrap.Log("sims in world: " + (all == null ? 0 : all.Length));
                if (all != null)
                {
                    int n = 0;
                    foreach (Sim s in all)
                    {
                        if (s == null || n++ >= 12) continue;
                        string hh = "?";
                        try { hh = s.Household == null ? "no household" : Words.Clean(s.Household.Name); } catch { }
                        bool sel = false;
                        try { sel = s.IsSelectable; } catch { }
                        Bootstrap.Log("  " + Words.Clean(s.Name) + ", " + hh + (sel ? ", selectable" : ""));
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("no-sim diagnosis failed: " + ex.Message);
            }
            Bootstrap.Say("The mod cannot find your Sim yet, so the scanner is not available. " +
                          "If this lasts, press F6 and send the log.");
        }

        /// <summary>Every Sim the player is allowed to control.</summary>
        public static List<Sim> Household()
        {
            List<Sim> mine = new List<Sim>();
            try
            {
                Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
                if (all == null) return mine;
                for (int i = 0; i < all.Length; i++)
                {
                    Sim sim = all[i];
                    if (sim == null) continue;
                    bool playable = false;
                    try { playable = sim.IsSelectable; } catch { }
                    if (playable) mine.Add(sim);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("household scan failed: " + ex.Message);
            }
            return mine;
        }

        /// <summary>Hand control to a Sim, the way clicking their portrait does.</summary>
        public static void Select(Sim sim)
        {
            if (sim == null) return;
            string name = "that Sim";
            try { name = Words.Clean(sim.Name); } catch { }
            try
            {
                if (PlumbBob.SelectActor(sim))
                {
                    Bootstrap.Log("selected " + name);
                    Bootstrap.Say("Now playing " + name + ".");
                }
                else
                {
                    Bootstrap.Log("could not select " + name);
                    Bootstrap.Say("Could not switch to " + name + ".");
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("select failed: " + ex.Message);
                Bootstrap.Say("Could not switch Sims.");
            }
        }
    }
}
