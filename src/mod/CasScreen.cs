// Create-a-Sim, built from the game's own model instead of its screen.
//
// WHY THIS EXISTS. Read as a window tree, CAS offers the player things like:
//
//     unlabelled button 0
//     Hairstyles can be set per individual outfit category or for all categories.
//     Freckles 3
//
// which is navigable and meaningless. The screen is thumbnails and icon
// buttons: the words simply are not in it.
//
// The game keeps the whole of CAS as a model - Responder.Instance.CASModel -
// with FirstName, LastName, Gender, Age, Zodiac, favourites and the lifetime
// wish all readable AND settable. So we read the model, say it in plain
// language, and write back to it when the player chooses something. No clicking,
// no hit-testing, no guessing what a picture means.
using System;
using System.Collections.Generic;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Sims3Access
{
    public class CasScreen : IScreen
    {
        public string Name { get { return "Create a Sim"; } }

        private static ICASModel Model()
        {
            try { return Responder.Instance.CASModel; }
            catch { return null; }
        }

        /// <summary>
        /// Only while Create-a-Sim is genuinely on screen.
        ///
        /// This first asked whether CurrentSimDescription was non-null, which
        /// stays true long after CAS closes - so this screen kept claiming the
        /// lot chooser and the lots could not be selected at all. The CAS
        /// windows being present is the thing that is actually true.
        /// </summary>
        public bool Applies()
        {
            if (Model() == null) return false;
            return MenuReader.ScreenHasWindow("CASCharacterSheet") ||
                   MenuReader.ScreenHasWindow("CASPuck") ||
                   MenuReader.ScreenHasWindow("CASBasics");
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            ICASModel m = Model();
            if (m == null) return items;

            // Identity, in the order a person would fill it in.
            Field(items, "First name", Safe(m.FirstName), "Name",
                  CasField.FirstName);
            Field(items, "Last name", Safe(m.LastName), "Name",
                  CasField.LastName);
            Field(items, "Household name", Safe(m.HouseholdName), "Name",
                  CasField.HouseholdName);

            Choice(items, "Gender", GenderWord(m), "Basics", CasField.Gender);
            Choice(items, "Age", AgeWord(m), "Basics", CasField.Age);

            // Traits: the thing that actually defines a Sim, and the thing the
            // picture-based UI made hardest to get right.
            AddTraits(items, m);

            Info(items, "Lifetime wish, " + WishWord(m), "Personality");

            return items;
        }

        private static void AddTraits(List<Item> items, ICASModel m)
        {
            int max = 5;
            try { max = m.MaxTraits; } catch { }

            List<string> chosen = new List<string>();
            try
            {
                ISimDescription sim = m.CurrentSimDescription;
                if (sim != null)
                {
                    foreach (object t in TraitNamesOf(sim)) chosen.Add((string)t);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("could not read traits: " + ex.Message);
            }

            if (chosen.Count == 0)
            {
                Info(items, "No traits chosen yet. You may pick " + max + ".",
                     "Traits");
            }
            else
            {
                for (int i = 0; i < chosen.Count; i++)
                {
                    Info(items, chosen[i] + ", trait " + (i + 1) + " of " + max,
                         "Traits");
                }
                if (chosen.Count < max)
                {
                    Info(items, "You may still pick " +
                         (max - chosen.Count) + " more.", "Traits");
                }
            }
        }

        /// <summary>The Sim's traits, by name, however the build exposes them.</summary>
        private static List<object> TraitNamesOf(ISimDescription sim)
        {
            List<object> names = new List<object>();
            try
            {
                object tm = sim.GetType()
                    .GetProperty("TraitManager").GetValue(sim, null);
                if (tm == null) return names;
                System.Collections.IEnumerable list =
                    tm.GetType().GetProperty("List") != null
                        ? tm.GetType().GetProperty("List")
                            .GetValue(tm, null) as System.Collections.IEnumerable
                        : null;
                if (list == null) return names;
                foreach (object trait in list)
                {
                    if (trait == null) continue;
                    System.Reflection.FieldInfo f = trait.GetType().GetField(
                        "mTraitName",
                        System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance);
                    string n = (f == null)
                        ? null : Words.Clean(Convert.ToString(f.GetValue(trait)));
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trait list failed: " + ex.Message);
            }
            return names;
        }

        private static string Safe(string s)
        {
            s = Words.Clean(s);
            return string.IsNullOrEmpty(s) ? "not set" : s;
        }

        private static string GenderWord(ICASModel m)
        {
            try
            {
                return (m.Gender == CASAgeGenderFlags.Male) ? "Male" : "Female";
            }
            catch { return "unknown"; }
        }

        private static string AgeWord(ICASModel m)
        {
            try
            {
                switch (m.Age)
                {
                    case CASAgeGenderFlags.Baby: return "Baby";
                    case CASAgeGenderFlags.Toddler: return "Toddler";
                    case CASAgeGenderFlags.Child: return "Child";
                    case CASAgeGenderFlags.Teen: return "Teen";
                    case CASAgeGenderFlags.YoungAdult: return "Young adult";
                    case CASAgeGenderFlags.Adult: return "Adult";
                    case CASAgeGenderFlags.Elder: return "Elder";
                }
            }
            catch
            {
            }
            return "unknown";
        }

        private static string WishWord(ICASModel m)
        {
            try
            {
                uint wish = m.LifetimeWish;
                if (wish == 0) return "not chosen";
                return "chosen";
            }
            catch { return "not chosen"; }
        }

        private static void Field(List<Item> items, string label, string value,
                                 string group, CasField field)
        {
            Item item = new Item();
            item.Text = label + ", " + value;
            item.Kind = "CasField";
            item.Group = group;
            item.CasField = field;
            items.Add(item);
        }

        private static void Choice(List<Item> items, string label, string value,
                                   string group, CasField field)
        {
            Item item = new Item();
            item.Text = label + ", " + value;
            item.Kind = "CasChoice";
            item.Group = group;
            item.CasField = field;
            items.Add(item);
        }

        private static void Info(List<Item> items, string text, string group)
        {
            Item item = new Item();
            item.Text = text;
            item.Kind = "Info";
            item.Group = group;
            items.Add(item);
        }
    }

    /// <summary>Which part of the CAS model an item edits.</summary>
    public enum CasField
    {
        None = 0,
        FirstName,
        LastName,
        HouseholdName,
        Gender,
        Age
    }
}
