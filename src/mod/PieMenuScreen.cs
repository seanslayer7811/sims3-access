// The pie menu: telling a Sim to do something.
//
// This is the one screen where reading the UI is RIGHT, and it is worth saying
// why, because the rule elsewhere is the opposite.
//
// A pie menu entry is generated per situation by the interaction system: "Talk
// to Mortimer", "Make Breakfast", "Go Here". The game has already turned the
// interaction into the exact sentence it wants the player to read, localised
// and with the target's name filled in. Rebuilding that from interaction
// definitions would mean reimplementing the game's own phrasing and getting it
// subtly wrong - worse text, more work.
//
// So: where the game has done the writing, read it. Where the game only has
// pictures - catalogues, lots, needs - build it ourselves from the data.
//
// What this provider adds beyond the raw walk is ORDER and CONTEXT: the entries
// are announced as a numbered list with what they will act on, instead of a
// flat run of captions with no indication that a menu even opened.
using System;
using System.Collections.Generic;
using Sims3.UI;

namespace Sims3Access
{
    public class PieMenuScreen : IScreen
    {
        public string Name { get { return "Actions"; } }

        /// <summary>
        /// The pie-menu WINDOW is permanent - it sits in the tree from startup
        /// and reads as visible even with nothing in it. So its presence proves
        /// nothing; only having entries does.
        /// </summary>
        public bool Applies()
        {
            WindowBase menu = MenuReader.FindWindow("PieMenu");
            if (menu == null) return false;
            try { return menu.GetChildByIndex(0u) != null; }
            catch { return false; }
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            try
            {
                WindowBase menu = MenuReader.FindWindow("PieMenu");
                if (menu == null) return items;
                Harvest(menu, 0, items);
                // Only real menus: the pie window is always there, so an empty
                // one was logged several times a second.
                if (items.Count > 0) Bootstrap.Log("pie menu: " + items.Count + " actions");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("pie menu read failed: " + ex.Message);
            }
            return items;
        }

        /// <summary>
        /// Every labelled control in the menu, targeting the row rather than
        /// the label - a pie slice is drawn as text inside a button, the same
        /// shape as every other list in this game.
        /// </summary>
        private static void Harvest(WindowBase win, int depth, List<Item> items)
        {
            if (win == null || depth > 10 || items.Count > 60) return;
            try { if (!win.Visible) return; }
            catch { return; }

            string label = null;
            try { label = Words.Clean(win.Caption); } catch { }
            if (string.IsNullOrEmpty(label))
            {
                try { label = Words.Clean(win.TooltipText); } catch { }
            }

            if (!string.IsNullOrEmpty(label) && label.Length <= 80)
            {
                bool already = false;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Text == label) { already = true; break; }
                }
                if (!already)
                {
                    WindowBase target = win;
                    try
                    {
                        // The clickable thing is usually the button the label
                        // lives inside, not the label itself.
                        if (!(win is Button) && win.Parent != null)
                        {
                            target = win.Parent;
                        }
                    }
                    catch
                    {
                    }

                    Item item = new Item();
                    item.Window = win;
                    item.Target = target;
                    item.Text = label;
                    item.Kind = "Button";
                    item.Group = "Actions";
                    try { item.Id = win.ID; } catch { }
                    items.Add(item);
                }
            }

            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                Harvest(child, depth + 1, items);
            }
        }
    }
}
