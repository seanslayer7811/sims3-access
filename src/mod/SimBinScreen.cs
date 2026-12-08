// Create-a-Sim's "Pre-made Sims" bin (CASLoadSim), built from its own data.
//
// The bin is a grid of portrait thumbnails: read as windows it offered the
// filters (Males, Teens, Thin...) and Accept, but not one Sim - Accept stayed
// unavailable because nothing could be chosen. Each grid cell's tag is the
// SimDescriptionKeyPair behind the portrait, with a real ISimDescription: name,
// age, gender. Choosing one is the panel's own OnSimGridClicked, which loads the
// Sim into Create-a-Sim and enables Accept, exactly as clicking the portrait.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Sims3Access
{
    public class SimBinScreen : IScreen
    {
        private const BindingFlags kPrivate = BindingFlags.NonPublic | BindingFlags.Instance;
        // CASLoadSim.ControlIDs.FilterInputBlocker: shown while the grid fills.
        private const uint kFilling = 98211847u;

        public string Name { get { return "Pre-made Sims"; } }

        private static CASLoadSim Panel()
        {
            try
            {
                FieldInfo f = typeof(CASLoadSim).GetField("gSingleton",
                    BindingFlags.NonPublic | BindingFlags.Static);
                CASLoadSim panel = f == null ? null : f.GetValue(null) as CASLoadSim;
                if (panel == null || panel.Disposed || !panel.Visible) return null;
                return panel;
            }
            catch
            {
                return null;
            }
        }

        public bool Applies()
        {
            return Panel() != null;
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            CASLoadSim panel = Panel();
            if (panel == null) return items;
            ItemGrid grid = Get(panel, "mSimGrid") as ItemGrid;
            if (grid == null) return items;

            bool filling = false;
            try
            {
                WindowBase blocker = panel.GetChildByID(kFilling, true);
                filling = blocker != null && blocker.Visible;
            }
            catch
            {
            }

            int selected = -1;
            try { selected = grid.SelectedItem; } catch { }
            int index = 0;
            foreach (ItemGridCellItem cell in grid.Items)
            {
                ISimDescription sim = SimOf(cell.mTag);
                if (sim != null)
                {
                    Item item = new Item();
                    item.Kind = "BinSim";
                    item.Group = "Sims";
                    item.BinCell = cell;
                    item.Text = Describe(sim) + (index == selected ? ", selected" : "");
                    items.Add(item);
                }
                index++;
            }
            if (filling || items.Count == 0)
            {
                Item info = new Item();
                info.Kind = "Info";
                info.Group = "Sims";
                info.Text = filling ? "Still loading Sims, the list will fill in"
                                    : "No Sims match these filters";
                items.Add(info);
            }
            // The grid fills over several frames; read it again until done.
            if (filling) MenuReader.RefreshSoon();
            return items;
        }

        /// <summary>Choose a Sim, as clicking its portrait does.</summary>
        public static void Choose(Item item)
        {
            CASLoadSim panel = Panel();
            if (panel == null || item.BinCell.mWin == null) return;   // a struct: check its window
            try
            {
                if (true.Equals(Get(panel, "mLoading")))
                {
                    Bootstrap.Say("Still loading the last Sim. Please wait.");
                    return;
                }
                ItemGrid grid = Get(panel, "mSimGrid") as ItemGrid;
                int index = grid == null ? -1 : grid.Items.IndexOf(item.BinCell);
                if (index < 0)
                {
                    Bootstrap.Say("That Sim is no longer listed. The list is being read again.");
                    MenuReader.RefreshSoon();
                    return;
                }
                grid.SelectedItem = index;
                MethodInfo click = typeof(CASLoadSim).GetMethod("OnSimGridClicked", kPrivate);
                if (click == null) throw new MissingMethodException("CASLoadSim.OnSimGridClicked");
                ItemGridCellClickEvent args = new ItemGridCellClickEvent(item.BinCell.mWin,
                    item.BinCell.mTag, MouseKeys.kMouseLeft, Modifiers.kModifierMaskNone, false);
                click.Invoke(panel, new object[] { grid, args });
                string name = item.Text;
                int comma = name.IndexOf(", ");
                if (comma > 0) name = name.Substring(0, comma);
                Bootstrap.Log("sim bin chose " + name);
                Bootstrap.Say(name + " chosen. Accept, under Actions, puts them in your household.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("sim bin choose failed: " + ex.Message);
                Bootstrap.Say("Could not choose that Sim.");
            }
        }

        private static ISimDescription SimOf(object tag)
        {
            if (tag == null) return null;
            try
            {
                FieldInfo f = tag.GetType().GetField("mSimDesc", BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.Instance);
                return f == null ? null : f.GetValue(tag) as ISimDescription;
            }
            catch
            {
                return null;
            }
        }

        private static string Describe(ISimDescription sim)
        {
            string name = null, age = null;
            try { name = Words.Clean(sim.FullName); } catch { }
            try { age = Words.Clean(sim.AgeLocalizedText); } catch { }
            if (string.IsNullOrEmpty(name)) name = "Unnamed Sim";
            string text = name;
            if (!string.IsNullOrEmpty(age)) text += ", " + age;
            try { text += sim.IsFemale ? ", female" : ", male"; } catch { }
            return text;
        }

        private static object Get(object target, string field)
        {
            FieldInfo f = typeof(CASLoadSim).GetField(field, kPrivate);
            return f == null ? null : f.GetValue(target);
        }
    }
}
