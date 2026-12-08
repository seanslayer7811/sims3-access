// Game Setup, after loading a town with no household being played: which
// family to play, or a new one.
//
// The game shows this as three picture buttons (Create a Household, Play with
// a household in town, Move in from the library) and then a map of the town
// to click a family's house on. Read raw it was eighty HUD controls and a
// lesson prompt, and Escape dropped the player into Edit Town.
//
// Here it is one list: every family living in town - name, who is in it,
// money, address - then Create a new household, Move in from your library,
// and Edit Town. Enter on a family plays it with the game's own
// PlayFlowModel.PlayExisting(lot), exactly what its Play button does after a
// house is clicked; Create calls PlayFlowModel.GotoCAS, as its button does.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Sims3Access
{
    public class HouseholdChoiceScreen : IScreen
    {
        public string Name { get { return "Choose a household"; } }

        private static PlayFlowMenuPanel Panel()
        {
            try
            {
                FieldInfo f = typeof(PlayFlowMenuPanel).GetField("gSingleton", BindingFlags.NonPublic | BindingFlags.Static);
                return f == null ? null : f.GetValue(null) as PlayFlowMenuPanel;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Only while the game's Game Setup menu is showing.</summary>
        public static bool IsOpen()
        {
            PlayFlowMenuPanel p = Panel();
            if (p == null) return false;
            try { return p.Visible; } catch { return false; }
        }

        public bool Applies()
        {
            // Just chosen a family: the panel lingers while the game loads it,
            // and reading the list out again then was only noise.
            if ((DateTime.Now - sPressedAt).TotalSeconds < 10) return false;
            return IsOpen();
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            List<Household> families = Families();
            if (families.Count == 0)
            {
                items.Add(Info("Play a household", "No families live in this town yet. Create a new household below"));
            }
            // Your own households first - ones with a Sim you made in Create a
            // Sim, and the one last played - then the town's other families.
            List<Household> mine = new List<Household>(), others = new List<Household>();
            foreach (Household h in families) (IsMine(h) ? mine : others).Add(h);
            foreach (Household h in mine) AddFamily(items, h, "Your households");
            foreach (Household h in others) AddFamily(items, h, "Other families in town");
            string o = "Or";
            items.Add(Action(o, "Create a new household, in Create a Sim", "cas"));
            items.Add(Action(o, "Move in a household from your library", "import"));
            items.Add(Action(o, "Edit Town", "edittown"));
            return items;
        }

        private static void AddFamily(List<Item> items, Household h, string group)
        {
            Item item = new Item();
            item.Kind = "PlayHousehold";
            item.Group = group;
            item.Text = Describe(h);
            try { item.Command = h.LotHome.LotId.ToString(); } catch { return; }
            items.Add(item);
        }

        private static readonly List<Household> sLogged = new List<Household>();

        /// <summary>
        /// A household the player made or has played. WasCasCreated said yes
        /// for the town's premade families too, so two other signs instead:
        /// lifetime happiness, which only builds while a family is played, and
        /// when the household was exported - EA's families were made years
        /// before any player's (the last pack is from 2014).
        /// </summary>
        private static bool IsMine(Household h)
        {
            try { if (ReferenceEquals(h, Household.ActiveHousehold)) return true; } catch { }
            bool mine = false;
            ulong happiness = 0;
            DateTime exported = DateTime.MinValue;
            try { exported = h.ExportTime; } catch { }
            try
            {
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    if (sd == null) continue;
                    try { happiness += sd.LifetimeHappiness; } catch { }
                }
            }
            catch
            {
            }
            if (happiness > 0 || exported.Year >= 2015) mine = true;
            if (!sLogged.Contains(h))
            {
                sLogged.Add(h);
                Bootstrap.Log("household " + Words.Clean(h.Name) + ": lifetime happiness " + happiness +
                              ", exported " + exported.ToString("yyyy-MM-dd") + (mine ? ", yours" : ""));
            }
            return mine;
        }

        /// <summary>Every family with a home in town, the player's kind first: no service, tourist or other special households.</summary>
        private static List<Household> Families()
        {
            List<Household> found = new List<Household>();
            try
            {
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    try
                    {
                        if (h.LotHome == null || h.LotHome.IsWorldLot || !h.LotHome.IsResidentialLot) continue;
                        if (h.IsServiceNpcHousehold || h.IsTouristHousehold || h.IsSpecialHousehold ||
                            h.IsPreviousTravelerHousehold || h.IsAlienHousehold || h.IsMermaidHousehold) continue;
                        if (h.AllSimDescriptions == null || h.AllSimDescriptions.Count == 0) continue;
                    }
                    catch
                    {
                        continue;
                    }
                    found.Add(h);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("household list failed: " + ex.Message);
            }
            found.Sort(delegate(Household a, Household b)
            {
                return string.Compare(Words.Clean(a.Name), Words.Clean(b.Name), StringComparison.OrdinalIgnoreCase);
            });
            return found;
        }

        /// <summary>"Goth household, 4 Sims: Gunther Goth, adult; ... 12,000 simoleons, 1 Ridgeview Ave."</summary>
        private static string Describe(Household h)
        {
            string name = Words.Clean(h.Name);
            if (string.IsNullOrEmpty(name)) name = "Unnamed";
            List<string> who = new List<string>();
            try
            {
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    if (sd == null) continue;
                    string n = Words.Clean(sd.FirstName);
                    string age = null;
                    try { age = Words.Clean(sd.AgeLocalizedText); } catch { }
                    if (!string.IsNullOrEmpty(n)) who.Add(string.IsNullOrEmpty(age) ? n : n + " " + age.ToLower());
                }
            }
            catch
            {
            }
            string text = name + " household, " + who.Count + (who.Count == 1 ? " Sim" : " Sims");
            if (who.Count > 0) text += ": " + string.Join(", ", who.ToArray());
            try { text += ". " + Words.Money(h.FamilyFunds); } catch { }
            try
            {
                string address = Words.Clean(h.LotHome.Address);
                if (!string.IsNullOrEmpty(address)) text += ", " + address;
            }
            catch
            {
            }
            return text;
        }

        private static Item Info(string group, string text)
        {
            Item item = new Item();
            item.Kind = "Info";
            item.Group = group;
            item.Text = text;
            return item;
        }

        private static Item Action(string group, string text, string command)
        {
            Item item = new Item();
            item.Kind = "PlayFlowAction";
            item.Group = group;
            item.Text = text;
            item.Command = command;
            return item;
        }

        private static DateTime sPressedAt = DateTime.MinValue;

        /// <summary>Enter on a family: play it, as the game's Play button does after its house is clicked.</summary>
        public static void Play(Item item)
        {
            ulong lot;
            try { lot = ulong.Parse(item.Command); } catch { Bootstrap.Say("Could not find that family's home."); return; }
            if ((DateTime.Now - sPressedAt).TotalSeconds < 5) { Bootstrap.Say("Already starting. Please wait."); return; }
            sPressedAt = DateTime.Now;
            string name = item.Text;
            int comma = name.IndexOf(", ");
            if (comma > 0) name = name.Substring(0, comma);
            Bootstrap.Log("game setup: play " + name + " on lot " + lot);
            Bootstrap.Say("Playing the " + name + ". Please wait.");
            Sims3.SimIFace.Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try
                {
                    IPlayFlowModel model = Responder.Instance.PlayFlowModel;
                    model.SelectedLotId = lot;
                    model.ActiveLotId = lot;
                    model.PlayExisting(lot);
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("play household failed: " + ex);
                    Bootstrap.Say("Could not start that household.");
                }
            }));
        }

        /// <summary>Create a household, Move in from the library, Edit Town.</summary>
        public static void Run(Item item)
        {
            string c = item.Command ?? "";
            Bootstrap.Log("game setup: " + c);
            try
            {
                switch (c)
                {
                    case "cas":
                        Bootstrap.Say("Opening Create a Sim.");
                        Responder.Instance.PlayFlowModel.GotoCAS();
                        return;
                    case "import":
                        {
                            // The game's own button: its flow lists the library.
                            Button b = null;
                            PlayFlowMenuPanel p = Panel();
                            FieldInfo f = typeof(PlayFlowMenuPanel).GetField("mImportButton", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (p != null && f != null) b = f.GetValue(p) as Button;
                            if (b == null || !MenuReader.ClickGameButton(b)) Bootstrap.Say("Could not open the library.");
                            else Bootstrap.Say("Your library of saved households.");
                            return;
                        }
                    case "edittown":
                        Bootstrap.Say("Edit Town.");
                        Responder.Instance.OptionsModel.EditTown();
                        return;
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("game setup action failed: " + ex);
                Bootstrap.Say("Could not do that.");
            }
        }
    }
}
