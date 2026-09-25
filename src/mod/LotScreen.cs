// Choosing somewhere to live, built from game data.
//
// This screen is the clearest case for the whole data-first rule. It has NO
// list in it: the instructions say "choose a lot in the town" and the game
// expects a click on the 3D world. There is nothing for a tree-walker to find,
// so no amount of reading the UI would ever have produced a usable menu.
//
// LotManager.AllLots has every lot as an object carrying a name, an address, an
// owner and a price - strictly more than the screen was ever going to tell us,
// and in words a person understands.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.UI;
using Sims3.SimIFace;

namespace Sims3Access
{
    public class LotScreen : IScreen
    {
        public string Name { get { return "Choose a place to live"; } }

        /// <summary>
        /// Detected from the instruction text the screen itself shows, rather
        /// than from a guess about game state. The text is the thing that is
        /// actually true.
        /// </summary>
        public bool Applies()
        {
            // The game's own state first: the lot-choosing step of the play
            // flow, which does not depend on the language the game is in. The
            // English wording stays only as a fallback.
            return InChooseLotFlow() ||
                   MenuReader.ScreenSays("Choose a place to live") ||
                   MenuReader.ScreenSays("choose a lot in the town");
        }

        /// <summary>
        /// True while PlayFlowController is running a flow that ends in picking
        /// a lot - after Create-a-Sim, after importing a household, or the
        /// tutorial's version - and no Sim is being played yet.
        /// </summary>
        private static bool InChooseLotFlow()
        {
            try
            {
                if (Who.Active() != null) return false;
                // Never while Create-a-Sim itself is on screen - the lot list once
                // hijacked CAS exactly this way.
                if (MenuReader.ScreenHasWindow("CASCharacterSheet") ||
                    MenuReader.ScreenHasWindow("CASPuck") ||
                    MenuReader.ScreenHasWindow("CASBasics")) return false;
                Sims3.UI.GameEntry.PlayFlowController c = Sims3.UI.GameEntry.PlayFlowController.Singleton;
                if (c == null) return false;
                System.Reflection.FieldInfo f = typeof(Sims3.UI.GameEntry.PlayFlowController).GetField(
                    "mCurrentFlow", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                object flow = f == null ? null : f.GetValue(c);
                if (flow == null) return false;
                string kind = flow.GetType().Name;
                return kind == "PlayFlowCASFlow" || kind == "PlayFlowImportFlow" ||
                       kind == "PlayFlowTutorialChooseLotFlow";
            }
            catch
            {
                return false;
            }
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            int skipped = 0;
            try
            {
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null) continue;
                    bool residential = false;
                    try { residential = lot.IsResidentialLot; } catch { }
                    if (!residential) { skipped++; continue; }

                    Item item = new Item();
                    item.Lot = lot;
                    item.Text = Describe(lot);
                    item.Kind = "Lot";
                    item.Group = "Places to live";
                    items.Add(item);
                    if (items.Count > 120) break;       // a town, not a database
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("lot listing failed: " + ex.Message);
            }

            // Empty ones first: that is what the player is here for.
            items.Sort(delegate(Item a, Item b)
            {
                bool ea = a.Lot != null && Owner(a.Lot) == null;
                bool eb = b.Lot != null && Owner(b.Lot) == null;
                if (ea != eb) return ea ? -1 : 1;
                return string.Compare(a.Text, b.Text);
            });

            // Once a lot is settled, starting the game is the ONLY thing the
            // player still wants, so it goes first rather than last. The game
            // puts its Play button on the puck, drawn rather than labelled;
            // this is the same navigation by a name that can be read aloud.
            try
            {
                ulong chosen = Responder.Instance.PlayFlowModel.SelectedLotId;
                if (chosen != ulong.MaxValue)
                {
                    Item play = new Item();
                    play.Kind = "StartGame";
                    play.Text = "Start playing";
                    play.Group = "Places to live";
                    items.Insert(0, play);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("play-button check failed: " + ex.Message);
            }

            Bootstrap.Log("lots: " + items.Count + " residential, " +
                          skipped + " other");
            return items;
        }

        /// <summary>
        /// Nothing built here at all - the same test the game uses to decide
        /// whether to draw the "empty lot" map tag rather than the "empty
        /// house" one.
        /// </summary>
        private static bool BareGround(Lot lot)
        {
            try
            {
                return World.LotIsEmpty(lot.LotId) && lot.IsLotEmptyFromObjects();
            }
            catch (Exception ex)
            {
                Bootstrap.Log("bare-ground test failed: " + ex.Message);
                return false;
            }
        }

        private static Household Owner(Lot lot)
        {
            try { return lot.Household; } catch { return null; }
        }

        /// <summary>
        /// Word it the way the game words it to someone who can see the map -
        /// its own tooltip is built from (household, name, address) - plus the
        /// things you cannot tell by looking: whether it is free, and the price.
        /// </summary>
        private static string Describe(Lot lot)
        {
            string name = null, address = null, owner = null;
            try { name = Words.Clean(lot.Name); } catch { }
            try { address = Words.Clean(lot.Address); } catch { }
            Household h = Owner(lot);
            if (h != null) { try { owner = Words.Clean(h.Name); } catch { } }

            int cost = -1;
            try { cost = lot.Cost; } catch { }

            string said = string.IsNullOrEmpty(address) ? "" : address;
            if (!string.IsNullOrEmpty(name) && name != address)
            {
                said = string.IsNullOrEmpty(said) ? name : name + ", " + said;
            }
            if (string.IsNullOrEmpty(said)) said = "Unnamed lot";

            if (!string.IsNullOrEmpty(owner))
            {
                said += ", home of the " + owner;
            }
            else
            {
                said += BareGround(lot) ? ", bare land, nothing built on it"
                                        : ", empty house";
                if (cost > 0) said += ", " + Words.Money(cost);
            }
            return said;
        }
    }
}
