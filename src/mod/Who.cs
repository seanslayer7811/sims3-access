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
            return mine.Count > 0 ? mine[0] : null;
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
