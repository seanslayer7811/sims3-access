// The game's own pie menu, built the game's own way, read as a list.
//
// A flat list of GetAllInteractionsForActor was the first attempt and it was
// wrong in three ways the pie menu is not:
//   - it never TESTED anything, so options the game would grey out were offered
//     and then refused;
//   - it ignored menu PATHS, so "Call... > Gabi > Chat" and "Call... > Milo >
//     Chat" collapsed into one "Chat";
//   - it dropped PICKERS, the lists of people or things some options open.
//
// So this mirrors Sims3.Gameplay.UI.PieMenu.TestAndBringUpPieMenu exactly: the
// same parameters, the same Test, and the game's own private
// InitInteractionMenuItems to build the same MenuTree the pie menu draws.
// Running an item mirrors PieMenu.OnMenuItemSelect.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Sims3Access
{
    /// <summary>One opened pie menu: its tree, and how it was opened.</summary>
    public class PieMenuState
    {
        public MenuTree Tree;
        public GameObjectHit Hit;
        public bool Inventory;
        public string Title;
        public Sim Actor;
        public Sim SwitchTo;                     // a playable Sim offered as "Switch to"
        public List<MenuItem> Path = new List<MenuItem>();
        public MenuItem Picking;                 // non-null while choosing picker rows
        public List<ObjectPicker.RowInfo> Chosen = new List<ObjectPicker.RowInfo>();
    }

    public static class PieTree
    {
        private static MethodInfo sInit;

        /// <summary>
        /// Build the pie menu for a target. Returns null when the game would
        /// have shown nothing at all.
        /// </summary>
        public static PieMenuState Open(Sim actor, IGameObject target, bool fromInventory, string title)
        {
            if (actor == null || target == null) return null;

            // The game's builder reads Sim.ActiveActor internally (for gendered
            // wording and posture icons), so the Sim acting must be the Sim
            // selected. Selecting quietly is what clicking them would do.
            try
            {
                if (Sim.ActiveActor != actor) PlumbBob.SelectActor(actor);
            }
            catch
            {
            }

            List<InteractionObjectPair> source = null;
            try
            {
                source = fromInventory ? target.GetAllInventoryInteractionsForActor(actor)
                                       : target.GetAllInteractionsForActor(actor);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("interaction source failed for " + title + ": " + ex.Message);
                return null;
            }
            if (source == null) return null;

            GameObjectHit hit = new GameObjectHit(GameObjectHitType.Object);
            try { hit.mId = target.ObjectId.Value; } catch { }

            // A lot is picked on its terrain, and the pie menu code looks the
            // lot up from the hit id - LotManager.GetLot(gameObjectHit.mId) - so
            // for lots the id is the LOT id and the point is the lot itself.
            Lot lot = target as Lot;
            if (lot != null)
            {
                hit = new GameObjectHit(GameObjectHitType.LotTerrain);
                try { hit.mId = lot.LotId; } catch { }
                try { hit.mPoint = lot.Position; } catch { }
            }

            MenuTree tree = new MenuTree();
            int added = 0, failed = 0;
            foreach (InteractionObjectPair iop in source)
            {
                if (iop == null || iop.InteractionDefinition == null) continue;
                try
                {
                    InteractionInstanceParameters p = new InteractionInstanceParameters(
                        iop, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                        AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);
                    GreyedOutTooltipCallback why = null;
                    InteractionTestResult result = iop.InteractionDefinition.Test(ref p, ref why);
                    bool pass = IUtil.IsPass(result);
                    // Same rule as the game: shown if it passes, or if it fails
                    // with a reason worth greying out. Silent failures stay hidden.
                    if (!pass && why == null) continue;
                    if (AddToTree(tree, p, why, pass)) added++;
                }
                catch (Exception ex)
                {
                    failed++;
                    if (failed <= 3) Bootstrap.Log("menu item skipped: " + ex.Message);
                }
            }
            Bootstrap.Log("pie menu for " + title + ": " + added + " of " + source.Count +
                          (failed > 0 ? ", " + failed + " failed" : ""));
            if (added == 0) return null;

            PieMenuState state = new PieMenuState();
            state.Tree = tree;
            state.Hit = hit;
            state.Inventory = fromInventory;
            state.Title = title;
            state.Actor = actor;
            return state;
        }

        private static bool AddToTree(MenuTree tree, InteractionInstanceParameters p,
                                      GreyedOutTooltipCallback why, bool pass)
        {
            if (sInit == null)
            {
                Type pie = typeof(Sim).Assembly.GetType("Sims3.Gameplay.UI.PieMenu");
                if (pie != null)
                {
                    sInit = pie.GetMethod("InitInteractionMenuItems",
                        BindingFlags.NonPublic | BindingFlags.Static);
                }
                if (sInit == null)
                {
                    Bootstrap.Log("PieMenu.InitInteractionMenuItems not found");
                    return false;
                }
            }
            sInit.Invoke(null, new object[] { tree, p, why, pass });
            return true;
        }

        /// <summary>The level the player is currently looking at.</summary>
        public static MenuItem Level(PieMenuState state)
        {
            return state.Path.Count == 0 ? state.Tree.mRoot : state.Path[state.Path.Count - 1];
        }

        /// <summary>Items for the current level, or for a picker's rows.</summary>
        public static List<Item> Items(PieMenuState state)
        {
            List<Item> items = new List<Item>();
            string group = state.Title;

            if (state.Picking != null)
            {
                group = state.Picking.mName;
                foreach (ObjectPicker.RowInfo row in Rows(state.Picking))
                {
                    Item item = new Item();
                    item.Kind = "PickRow";
                    item.Menu = state.Picking;
                    item.Row = row;
                    item.Group = group;
                    item.Text = RowText(row) + (state.Chosen.Contains(row) ? ", chosen" : "");
                    items.Add(item);
                }
                if (state.Picking.mNumSelectableRows != 1)
                {
                    Item go = new Item();
                    go.Kind = "PickDone";
                    go.Menu = state.Picking;
                    go.Group = group;
                    go.Text = "Done choosing, " + state.Chosen.Count + " chosen";
                    items.Add(go);
                }
                return items;
            }

            MenuItem level = Level(state);
            if (state.Path.Count > 0) group = level.mName;

            if (state.Path.Count == 0 && state.SwitchTo != null)
            {
                Item sw = new Item();
                sw.Kind = "SelectSim";
                sw.Sim = state.SwitchTo;
                sw.Group = group;
                string n = "this Sim";
                try { n = Words.Clean(state.SwitchTo.Name); } catch { }
                sw.Text = "Switch to " + n;
                items.Add(sw);
            }

            // A "split" entry is both a submenu and an action in its own right.
            if (state.Path.Count > 0 && level.mTag is InteractionObjectPair)
            {
                items.Add(ActionItem(level, group, Words.Clean(level.mName)));
            }

            foreach (MenuItem child in level.mChildren)
            {
                string name = Words.Clean(child.mName);
                if (string.IsNullOrEmpty(name)) continue;
                // A split entry that carries a pick list opens the list, as the
                // game's pie menu does, rather than its submenu.
                if (child.mChildren.Count > 0 &&
                    !(child.mTag is InteractionObjectPair && child.mListObjs != null))
                {
                    Item sub = new Item();
                    sub.Kind = "Submenu";
                    sub.Menu = child;
                    sub.Group = group;
                    sub.Text = name + ", " + child.mChildren.Count + " choices";
                    items.Add(sub);
                }
                else if (child.mTag is InteractionObjectPair)
                {
                    items.Add(ActionItem(child, group, name));
                }
            }
            return items;
        }

        private static Item ActionItem(MenuItem node, string group, string name)
        {
            Item item = new Item();
            item.Menu = node;
            item.Group = group;
            if (node.mStyle == MenuItem.Style.Disabled)
            {
                item.Kind = "PieDisabled";
                string why = Words.Clean(node.mToolTip);
                item.Text = name + ", unavailable" + (string.IsNullOrEmpty(why) ? "" : ": " + why);
            }
            else if (node.mListObjs != null)
            {
                int n = Rows(node).Count;
                if (n == 0)
                {
                    item.Kind = "PieDisabled";
                    item.Text = name + ", nobody or nothing to choose from";
                }
                else
                {
                    item.Kind = "PiePicker";
                    item.Text = name + ", choose from " + n +
                                (node.mNumSelectableRows == 1 ? "" : ", pick as many as you like");
                }
            }
            else
            {
                item.Kind = "PieAction";
                item.Text = name;
            }
            return item;
        }

        public static List<ObjectPicker.RowInfo> Rows(MenuItem node)
        {
            List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
            if (node == null || node.mListObjs == null) return rows;
            foreach (ObjectPicker.TabInfo tab in node.mListObjs)
            {
                if (tab == null || tab.RowInfo == null) continue;
                foreach (ObjectPicker.RowInfo row in tab.RowInfo)
                {
                    if (row != null) rows.Add(row);
                }
            }
            return rows;
        }

        /// <summary>
        /// A picker row's words: the text columns the game draws, falling back to
        /// the thing the row stands for.
        /// </summary>
        public static string RowText(ObjectPicker.RowInfo row)
        {
            List<string> said = new List<string>();
            if (row.ColumnInfo != null)
            {
                foreach (ObjectPicker.ColumnInfo col in row.ColumnInfo)
                {
                    string t = null;
                    ObjectPicker.TextColumn tc = col as ObjectPicker.TextColumn;
                    ObjectPicker.ThumbAndTextColumn ttc = col as ObjectPicker.ThumbAndTextColumn;
                    ObjectPicker.ImageAndTextColumn itc = col as ObjectPicker.ImageAndTextColumn;
                    if (tc != null) t = tc.BodyText;
                    else if (ttc != null) t = ttc.BodyText;
                    else if (itc != null) t = itc.BodyText;
                    t = Words.Clean(t);
                    if (!string.IsNullOrEmpty(t) && !said.Contains(t)) said.Add(t);
                }
            }
            if (said.Count > 0) return string.Join(", ", said.ToArray());

            try
            {
                Sims3.Gameplay.CAS.SimDescription sd = row.Item as Sims3.Gameplay.CAS.SimDescription;
                if (sd != null) return Words.Clean(sd.FullName);
                GameObject obj = row.Item as GameObject;
                if (obj != null) return Words.Clean(obj.GetLocalizedName());
                if (row.Item != null) return Words.Clean(row.Item.ToString());
            }
            catch
            {
            }
            return "Unnamed choice";
        }

        /// <summary>
        /// Run a menu entry the way PieMenu.OnMenuItemSelect does, including the
        /// picker test and immediate interactions that never enter the queue.
        /// </summary>
        public static bool Run(PieMenuState state, MenuItem node, List<ObjectPicker.RowInfo> picked)
        {
            InteractionObjectPair iop = node.mTag as InteractionObjectPair;
            Sim actor = state.Actor;
            if (iop == null || actor == null) return false;

            string name = Words.Clean(node.mName);
            try
            {
                if (!actor.InteractionQueue.CanPlayerQueue())
                {
                    Bootstrap.Say("Too many actions queued already.");
                    return false;
                }

                List<object> chosen = null;
                if (picked != null && picked.Count > 0)
                {
                    chosen = new List<object>();
                    foreach (ObjectPicker.RowInfo row in picked) chosen.Add(row.Item);
                    node.mPickedObjects = picked;
                    if (node.mPickerTestDelegate != null)
                    {
                        GreyedOutTooltipCallback why = null;
                        if (!node.mPickerTestDelegate(chosen, ref why))
                        {
                            string reason = why == null ? null : Words.Clean(why());
                            Bootstrap.Say(string.IsNullOrEmpty(reason) ? "That choice is not allowed." : reason);
                            return false;
                        }
                    }
                }

                InteractionInstanceParameters p = new InteractionInstanceParameters(
                    iop, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected),
                    AutonomySearchType.None, InteractionFlags.UserDirected, state.Hit, chosen, false);
                InteractionInstance instance = iop.InteractionDefinition.CreateInstanceFromParameters(ref p);
                if (instance == null)
                {
                    Bootstrap.Say("Cannot do that right now.");
                    return false;
                }
                if (instance is IImmediateInteraction)
                {
                    Simulator.AddObject(new ImmediateInteractionTask(actor, instance));
                }
                else if (!actor.InteractionQueue.Add(instance))
                {
                    Bootstrap.Say("Cannot do that right now.");
                    return false;
                }
                Bootstrap.Log("ran " + name + (chosen == null ? "" : " with " + chosen.Count + " chosen"));
                Bootstrap.Say(name + ".");
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("run " + name + " failed: " + ex.Message);
                Bootstrap.Say("Could not do that.");
                return false;
            }
        }

        /// <summary>The phone's menu, exactly what the phone button on the HUD opens.</summary>
        public static PieMenuState OpenPhone(Sim actor)
        {
            IGameObject phone = null;
            try { phone = actor.Inventory.Find<Sims3.Gameplay.Controllers.IPhoneCell>(); } catch { }
            if (phone == null) return null;
            return Open(actor, phone, true, "Phone");
        }
    }
}
