// Create-a-Sim's "Edit Relationships" screen (CASFamilyScreen), from its data.
//
// The screen is a family tree of portraits: relationships are made by DRAGGING
// one Sim's portrait onto another, which opens a small box of choices
// (Housemates, Parent/Child or Sibling, Spouse, Fiance, Partner). None of that
// is reachable from a keyboard. The screen keeps every household Sim in
// mFamilySims (with its portrait, a CAFThumb), knows the relationship between
// any two (private GetRelationship), opens the choice box for a pair with
// ShowAddRelationshipDialog - exactly what a drop does - and applies the choice
// in OnAddRelationshipAcceptButtonClick. So: list the pairs, Enter on a pair
// opens its box, Enter on a choice applies it.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Sims3Access
{
    public class FamilyScreen : IScreen
    {
        private const BindingFlags kPrivate = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly string[] kChoiceButtons = {
            "mAddRelationshipHousematesButton", "mAddRelationshipOther1Button",
            "mAddRelationshipOther2Button", "mAddRelationshipOther3Button",
            "mAddRelationshipOther4Button"
        };

        public string Name { get { return BoxOpen(Screen()) ? "Choose a relationship" : "Edit relationships"; } }

        private static CASFamilyScreen Screen()
        {
            try
            {
                FieldInfo f = typeof(CASFamilyScreen).GetField("gSingleton",
                    BindingFlags.NonPublic | BindingFlags.Static);
                CASFamilyScreen s = f == null ? null : f.GetValue(null) as CASFamilyScreen;
                if (s == null || s.Disposed || !s.Visible) return null;
                return s;
            }
            catch
            {
                return null;
            }
        }

        private static bool BoxOpen(CASFamilyScreen screen)
        {
            if (screen == null) return false;
            WindowBase box = Get(screen, "mAddRelationshipDialogWin") as WindowBase;
            try { return box != null && box.Visible; } catch { return false; }
        }

        public bool Applies()
        {
            return Screen() != null;
        }

        /// <summary>The relationship choice box is open (its raw buttons are not merged).</summary>
        public static bool IsChoosing()
        {
            return BoxOpen(Screen());
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            CASFamilyScreen screen = Screen();
            if (screen == null) return items;
            try
            {
                if (BoxOpen(screen)) BuildChoices(screen, items);
                else BuildPairs(screen, items);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("family screen read failed: " + ex.Message);
            }
            return items;
        }

        private static void BuildPairs(CASFamilyScreen screen, List<Item> items)
        {
            List<CAFThumb> thumbs = Thumbs(screen);
            MethodInfo same = typeof(CASFamilyScreen).GetMethod("IsSameSpecies", kPrivate);
            for (int i = 0; i < thumbs.Count; i++)
            {
                for (int j = i + 1; j < thumbs.Count; j++)
                {
                    bool ok = true;
                    try { if (same != null) ok = (bool)same.Invoke(screen, new object[] { thumbs[i], thumbs[j] }); } catch { }
                    if (!ok) continue;
                    Item item = new Item();
                    item.Kind = "FamilyPair";
                    item.Group = "Relationships";
                    item.Thumb1 = thumbs[i];
                    item.Thumb2 = thumbs[j];
                    item.Text = Describe(screen, thumbs[i].SimDescription, thumbs[j].SimDescription);
                    items.Add(item);
                }
            }
            if (items.Count == 0)
            {
                Item none = new Item();
                none.Kind = "Info";
                none.Group = "Relationships";
                none.Text = thumbs.Count < 2 ? "Only one Sim in this household, so there are no relationships to set"
                                             : "No two Sims here can be related";
                items.Add(none);
            }
        }

        private static void BuildChoices(CASFamilyScreen screen, List<Item> items)
        {
            CAFThumb a = Get(screen, "mAddRelationshipSimThumb1") as CAFThumb;
            CAFThumb b = Get(screen, "mAddRelationshipSimThumb2") as CAFThumb;
            string who = (a == null || b == null) ? "" :
                NameOf(a.SimDescription) + " to " + NameOf(b.SimDescription) + ": ";
            foreach (string field in kChoiceButtons)
            {
                Button button = Get(screen, field) as Button;
                if (button == null) continue;
                bool visible = false;
                try { visible = button.Visible; } catch { }
                if (!visible) continue;
                string label = null;
                try
                {
                    WindowBase text = button.GetChildByID(1u, false);
                    if (text != null) label = Words.Clean(text.Caption);
                }
                catch
                {
                }
                if (string.IsNullOrEmpty(label)) { try { label = Words.Clean(button.Caption); } catch { } }
                if (string.IsNullOrEmpty(label)) { try { label = Words.Clean(button.TooltipText); } catch { } }
                if (string.IsNullOrEmpty(label) && field == kChoiceButtons[0]) label = "Housemates";
                if (string.IsNullOrEmpty(label)) continue;
                bool chosen = false;
                try { chosen = button.Selected; } catch { }
                Item item = new Item();
                item.Kind = "FamilyChoice";
                item.Group = "Relationship";
                item.ChoiceButton = button;
                item.Text = (items.Count == 0 ? who : "") + label + (chosen ? ", current" : "");
                items.Add(item);
            }
        }

        /// <summary>Open the choice box for a pair, as dropping one portrait on the other does.</summary>
        public static void OpenPair(Item item)
        {
            CASFamilyScreen screen = Screen();
            if (screen == null || item.Thumb1 == null || item.Thumb2 == null) return;
            try
            {
                MethodInfo show = typeof(CASFamilyScreen).GetMethod("ShowAddRelationshipDialog", kPrivate);
                if (show == null) throw new MissingMethodException("CASFamilyScreen.ShowAddRelationshipDialog");
                show.Invoke(screen, new object[] { item.Thumb1, item.Thumb2 });
                Bootstrap.Log("family: choosing for " + item.Text);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("family open failed: " + (ex.InnerException ?? ex).Message);
                Bootstrap.Say("Could not open that relationship.");
            }
        }

        /// <summary>Pick a relationship and apply it, as its button plus Accept do.</summary>
        public static void Choose(Item item)
        {
            CASFamilyScreen screen = Screen();
            if (screen == null || item.ChoiceButton == null) return;
            try
            {
                foreach (string field in kChoiceButtons)
                {
                    Button b = Get(screen, field) as Button;
                    if (b != null) b.Selected = ReferenceEquals(b, item.ChoiceButton);
                }
                MethodInfo accept = typeof(CASFamilyScreen).GetMethod("OnAddRelationshipAcceptButtonClick", kPrivate);
                if (accept == null) throw new MissingMethodException("CASFamilyScreen.OnAddRelationshipAcceptButtonClick");
                accept.Invoke(screen, new object[] { Get(screen, "mAddRelationshipAcceptButton"), null });
                string label = item.Text;
                int colon = label.LastIndexOf(": ");
                if (colon >= 0) label = label.Substring(colon + 2);
                if (label.EndsWith(", current")) label = label.Substring(0, label.Length - 9);
                Bootstrap.Log("family: set " + label);
                Bootstrap.Say(label + ", set.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("family choose failed: " + (ex.InnerException ?? ex).Message);
                Bootstrap.Say("Could not set that relationship.");
            }
        }

        /// <summary>Close the choice box without changing anything (Backspace).</summary>
        public static bool CloseBox()
        {
            CASFamilyScreen screen = Screen();
            if (!BoxOpen(screen)) return false;
            try
            {
                MethodInfo hide = typeof(CASFamilyScreen).GetMethod("HideAddRelationshipDialog", kPrivate);
                if (hide != null) hide.Invoke(screen, null);
                Bootstrap.Say("Unchanged.");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static List<CAFThumb> Thumbs(CASFamilyScreen screen)
        {
            List<CAFThumb> thumbs = new List<CAFThumb>();
            System.Collections.IEnumerable sims = Get(screen, "mFamilySims") as System.Collections.IEnumerable;
            if (sims == null) return thumbs;
            foreach (object info in sims)
            {
                if (info == null) continue;
                FieldInfo f = info.GetType().GetField("mWin", BindingFlags.Public | BindingFlags.Instance);
                CAFThumb thumb = f == null ? null : f.GetValue(info) as CAFThumb;
                if (thumb != null && thumb.SimDescription != null) thumbs.Add(thumb);
            }
            return thumbs;
        }

        private static string Describe(CASFamilyScreen screen, ISimDescription a, ISimDescription b)
        {
            string an = NameOf(a), bn = NameOf(b);
            string rel = "housemates";
            try
            {
                MethodInfo get = typeof(CASFamilyScreen).GetMethod("GetRelationship", kPrivate);
                object r = get == null ? null : get.Invoke(screen, new object[] { a, b });
                switch (r == null ? "" : r.ToString())
                {
                    case "Spouse": rel = "married"; break;
                    case "Fiancee": rel = "engaged"; break;
                    case "BGFriend": rel = "partners"; break;
                    case "Sibling": rel = "siblings"; break;
                    case "Parent": return an + " is " + bn + "'s parent";
                    case "Child": return an + " is " + bn + "'s child";
                }
            }
            catch
            {
            }
            return an + " and " + bn + ", " + rel;
        }

        private static string NameOf(ISimDescription sim)
        {
            string n = null;
            try { n = Words.Clean(sim.FullName); } catch { }
            return string.IsNullOrEmpty(n) ? "Unnamed Sim" : n;
        }

        private static object Get(object target, string field)
        {
            FieldInfo f = typeof(CASFamilyScreen).GetField(field, kPrivate);
            return f == null ? null : f.GetValue(target);
        }
    }
}
