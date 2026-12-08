// The trait picker (TraitsPickerDialog), built from its own data.
//
// Read as windows it offered only the half-dozen trait rows that happened to be
// scrolled into view - the game has dozens - in reverse order, with no word
// about which were chosen or which the game would refuse. The dialog keeps all
// of it: mAvailableTraitsItemGrid holds a row for EVERY trait in the current
// category (not just the visible ones), each tagged with its ITraitEntryInfo,
// its name already localised and gendered on the row's text (id 34), and that
// text greyed (kTraitUnavailableTextColor) when the game will not allow it -
// wrong age, conflicting with a chosen trait, or no slots left. mAddedTraits
// is what has been chosen. Enter adds or removes through the dialog's own
// private AddTrait / RemoveTrait, exactly what a double-click does.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;

namespace Sims3Access
{
    public class TraitPickerScreen : IScreen
    {
        private const BindingFlags kPrivate = BindingFlags.NonPublic | BindingFlags.Instance;
        private const uint kRowText = 34u;

        public string Name { get { return "Choose traits"; } }

        public static TraitsPickerDialog Dialog()
        {
            try
            {
                FieldInfo f = typeof(TraitsPickerDialog).GetField("sDialog",
                    BindingFlags.NonPublic | BindingFlags.Static);
                return f == null ? null : f.GetValue(null) as TraitsPickerDialog;
            }
            catch
            {
                return null;
            }
        }

        public static bool IsOpen()
        {
            return Dialog() != null;
        }

        public bool Applies()
        {
            return IsOpen();
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            TraitsPickerDialog dialog = Dialog();
            if (dialog == null) return items;
            try
            {
                List<ITraitEntryInfo> added = Get(dialog, "mAddedTraits") as List<ITraitEntryInfo>;
                ItemGrid grid = Get(dialog, "mAvailableTraitsItemGrid") as ItemGrid;
                object grey = Get(dialog, "kTraitUnavailableTextColor");
                int max = 5;
                try { max = (int)Get(dialog, "mMaxTraits"); } catch { }
                int count = Chosen(dialog);

                bool full = count >= max;
                Item summary = new Item();
                summary.Kind = "Info";
                summary.Group = "Your traits";
                summary.Text = count + " of " + max + " traits chosen. " +
                    (full ? "All slots are full: remove one to add another."
                          : (max - count) + (max - count == 1 ? " slot" : " slots") + " free. Down for your traits, then traits to add.") +
                    " Tab when done keeps them and goes back to the steps.";
                items.Add(summary);

                // Chosen first, each with its Remove right after it (Right
                // arrow on the trait goes to it); then what can be added; what
                // the game refuses last, so it never buries the real choices.
                List<Item> mine = new List<Item>(), addable = new List<Item>(), refusedList = new List<Item>();
                if (grid != null)
                {
                    foreach (ItemGridCellItem row in grid.Items)
                    {
                        ITraitEntryInfo trait = row.mTag as ITraitEntryInfo;
                        if (trait == null) continue;
                        Text text = null;
                        try { text = row.mWin.GetChildByID(kRowText, true) as Text; } catch { }
                        string name = text == null ? null : Words.Clean(text.Caption);
                        if (string.IsNullOrEmpty(name)) continue;
                        bool chosen = added != null && added.Contains(trait);
                        bool refused = false;
                        try { refused = text != null && grey != null && grey.Equals(text.TextColor); } catch { }

                        Item item = new Item();
                        item.Kind = "PickTrait";
                        item.Trait = trait;
                        if (chosen)
                        {
                            item.Group = "Your traits";
                            item.Text = name + ", chosen. Right or Down: remove it. Space describes it";
                            mine.Add(item);
                            Item remove = new Item();
                            remove.Kind = "PickTraitRemove";
                            remove.Trait = trait;
                            remove.Group = "Your traits";
                            remove.Text = "Remove " + name + ", button";
                            mine.Add(remove);
                        }
                        else if (refused)
                        {
                            item.Group = full ? "Other traits, remove one of yours first" : "Not available, they clash with your traits";
                            item.Text = name + ", not available";
                            refusedList.Add(item);
                        }
                        else
                        {
                            item.Group = "Add a trait";
                            item.Text = name + ". Enter adds it, Space describes it";
                            addable.Add(item);
                        }
                    }
                }
                if (mine.Count == 0)
                {
                    Item none = new Item();
                    none.Kind = "Info";
                    none.Group = "Your traits";
                    none.Text = "No traits chosen yet";
                    mine.Add(none);
                }
                items.AddRange(mine);
                if (addable.Count > 0)
                {
                    Item random = new Item();
                    random.Kind = "PickTraitRandom";
                    random.Group = "Add a trait";
                    random.Text = "Add a random trait, button";
                    items.Add(random);
                }
                items.AddRange(addable);
                items.AddRange(refusedList);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trait picker read failed: " + ex.Message);
            }
            return items;
        }

        /// <summary>Add or remove a trait, as double-clicking its row does.</summary>
        public static void Toggle(Item item)
        {
            TraitsPickerDialog dialog = Dialog();
            if (dialog == null || item.Trait == null) return;
            try
            {
                List<ITraitEntryInfo> added = Get(dialog, "mAddedTraits") as List<ITraitEntryInfo>;
                string name = FirstPart(item.Text);
                if (added != null && added.Contains(item.Trait))
                {
                    Invoke(dialog, "RemoveTrait", new Type[] { typeof(ITraitEntryInfo) },
                           new object[] { item.Trait });
                    Bootstrap.Say(name + " removed. " + Chosen(dialog) + " chosen.");
                    return;
                }
                if (item.Text.EndsWith(", not available"))
                {
                    Bootstrap.Say(name + " is not available: it conflicts with a chosen trait, or every slot is full.");
                    return;
                }
                Invoke(dialog, "AddTrait", new Type[] { typeof(ITraitEntryInfo), typeof(int) },
                       new object[] { item.Trait, -1 });
                bool now = added != null && added.Contains(item.Trait);
                Bootstrap.Say(now ? name + " added. " + Chosen(dialog) + " chosen."
                                  : "Could not add " + name + ".");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trait toggle failed: " + ex.Message);
                Bootstrap.Say("Could not change that trait.");
            }
        }

        /// <summary>The "Remove X" item after a chosen trait.</summary>
        public static void Remove(Item item)
        {
            TraitsPickerDialog dialog = Dialog();
            if (dialog == null || item.Trait == null) return;
            try
            {
                string name = item.Text.StartsWith("Remove ") ? FirstPart(item.Text.Substring(7)) : FirstPart(item.Text);
                Invoke(dialog, "RemoveTrait", new Type[] { typeof(ITraitEntryInfo) }, new object[] { item.Trait });
                Bootstrap.Say(name + " removed. " + Chosen(dialog) + " chosen.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trait remove failed: " + ex.Message);
                Bootstrap.Say("Could not remove that trait.");
            }
        }

        /// <summary>"Add a random trait": one the game would accept, picked at random.</summary>
        public static void AddRandom(List<Item> items)
        {
            List<Item> addable = new List<Item>();
            foreach (Item it in items)
            {
                if (it.Kind == "PickTrait" && it.Group == "Add a trait") addable.Add(it);
            }
            if (addable.Count == 0) { Bootstrap.Say("No trait can be added right now."); return; }
            Toggle(addable[new Random().Next(addable.Count)]);
        }

        /// <summary>The trait's own description, for Space.</summary>
        public static void Describe(Item item)
        {
            try
            {
                string key = item.Trait.TraitDescriptionInfoForCAS;
                string text = Words.Clean(Responder.Instance.LocalizationModel.LocalizeString(key));
                Bootstrap.Say(string.IsNullOrEmpty(text) ? FirstPart(item.Text) + ", no description." : text);
            }
            catch
            {
                Bootstrap.Say(FirstPart(item.Text) + ", no description.");
            }
        }

        private static int Chosen(TraitsPickerDialog dialog)
        {
            try
            {
                MethodInfo m = typeof(TraitsPickerDialog).GetMethod("GetCurrentTraitsCount", kPrivate);
                List<ITraitEntryInfo> added = Get(dialog, "mAddedTraits") as List<ITraitEntryInfo>;
                int current = m == null ? 0 : (int)m.Invoke(dialog, null);
                return current + (added == null ? 0 : added.Count);
            }
            catch
            {
                return 0;
            }
        }

        private static string ChosenNames(TraitsPickerDialog dialog, List<ITraitEntryInfo> added)
        {
            if (added == null || added.Count == 0) return ". Enter on a trait adds it, Space describes it";
            List<string> names = new List<string>();
            foreach (ITraitEntryInfo t in added)
            {
                try
                {
                    string n = Words.Clean(Responder.Instance.LocalizationModel.LocalizeString(t.TraitNameInfo));
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
                catch
                {
                }
            }
            return names.Count == 0 ? "" : ": " + string.Join(", ", names.ToArray());
        }

        private static string FirstPart(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int cut = text.IndexOf(", ");
            int dot = text.IndexOf(". ");
            if (dot >= 0 && (cut < 0 || dot < cut)) cut = dot;
            return cut < 0 ? text : text.Substring(0, cut);
        }

        private static object Get(object target, string field)
        {
            FieldInfo f = typeof(TraitsPickerDialog).GetField(field, kPrivate);
            return f == null ? null : f.GetValue(target);
        }

        private static void Invoke(object target, string method, Type[] types, object[] args)
        {
            MethodInfo m = typeof(TraitsPickerDialog).GetMethod(method, kPrivate, null, types, null);
            if (m == null) throw new MissingMethodException("TraitsPickerDialog." + method);
            m.Invoke(target, args);
        }
    }
}
