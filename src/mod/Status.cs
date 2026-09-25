// The things a sighted player reads off the HUD without thinking about it:
// what time it is, what day it is, how the Sim feels and why.
//
// None of it is text on screen - the clock is a dial, the mood is a coloured
// bar and a face, the moodlets are a row of little pictures - so all of it is
// taken from the model instead.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.UI;

namespace Sims3Access
{
    public static class Status
    {
        /// <summary>"Tuesday, 8:15 in the morning".</summary>
        public static string Clock()
        {
            try
            {
                int h = SimClock.Hours24;
                int m = SimClock.Minutes60;
                string day = Words.Spaced(SimClock.CurrentDayOfWeek.ToString());
                return day + ", " + Words.Time(h, m);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("clock read failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>"Happy" - the game's own word for how the Sim feels.</summary>
        public static string Mood(Sim sim)
        {
            try
            {
                MoodManager mood = sim.MoodManager;
                if (mood == null) return null;
                return Words.Spaced(mood.MoodFlavor.ToString());
            }
            catch (Exception ex)
            {
                Bootstrap.Log("mood read failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// The moodlets, each with whether it is helping or hurting. The sign
        /// of the effect is the part that matters and the part a row of icons
        /// hides: "Singed, minus 40" tells you what to go and fix.
        /// </summary>
        public static List<string> Moodlets(Sim sim)
        {
            List<string> said = new List<string>();
            try
            {
                BuffManager buffs = sim.BuffManager;
                if (buffs == null) return said;
                foreach (BuffInstance buff in buffs.List)
                {
                    if (buff == null) continue;
                    string name = Localized(buff.mBuffName);
                    if (string.IsNullOrEmpty(name)) continue;
                    int effect = buff.mEffectValue;
                    if (effect > 0) said.Add(name + ", plus " + effect);
                    else if (effect < 0) said.Add(name + ", minus " + (-effect));
                    else said.Add(name);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("moodlet read failed: " + ex.Message);
            }
            return said;
        }

        /// <summary>
        /// Turn a localization key into the words the game would have shown.
        /// Keys that do not resolve come back unchanged, so anything that looks
        /// like a path is dropped rather than read aloud as one.
        /// </summary>
        private static string Localized(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string said = null;
            try { said = Responder.Instance.LocalizationModel.LocalizeString(key); }
            catch (Exception ex)
            {
                Bootstrap.Log("localize failed for " + key + ": " + ex.Message);
            }
            if (string.IsNullOrEmpty(said)) said = key;
            if (said.IndexOf('/') >= 0 || said.IndexOf(':') >= 0) return null;
            return Words.Clean(said);
        }

        /// <summary>
        /// One sentence covering everything the HUD shows at a glance, for the
        /// key that answers "where am I and how are things going?" without
        /// making anyone walk a menu to find out.
        /// </summary>
        public static string Summary()
        {
            Sim sim = null;
            try { sim = Sim.ActiveActor; } catch { }

            List<string> parts = new List<string>();
            string when = Clock();
            if (!string.IsNullOrEmpty(when)) parts.Add(when);

            if (sim != null)
            {
                try
                {
                    string who = Words.Clean(sim.Name);
                    if (!string.IsNullOrEmpty(who)) parts.Add(who);
                }
                catch
                {
                }

                string feel = Mood(sim);
                if (!string.IsNullOrEmpty(feel)) parts.Add(feel);

                try
                {
                    Household h = sim.Household;
                    if (h != null) parts.Add(Words.Money(h.FamilyFunds));
                }
                catch
                {
                }

                // Only what is actually wrong. A list of six needs that are all
                // fine is six things to sit through to learn nothing.
                string worst = Worst(sim);
                if (!string.IsNullOrEmpty(worst)) parts.Add(worst);
            }

            if (parts.Count == 0) return "Nothing to report.";
            return string.Join(". ", parts.ToArray()) + ".";
        }

        /// <summary>The need most worth doing something about, if any is.</summary>
        private static string Worst(Sim sim)
        {
            try
            {
                CommodityKind[] kinds = new CommodityKind[] {
                    CommodityKind.Hunger, CommodityKind.Energy,
                    CommodityKind.Bladder, CommodityKind.Hygiene,
                    CommodityKind.Social, CommodityKind.Fun };
                string worstName = null;
                float worstValue = 0f;
                for (int i = 0; i < kinds.Length; i++)
                {
                    float v;
                    try { v = sim.Motives.GetValue(kinds[i]); }
                    catch { continue; }
                    if (worstName == null || v < worstValue)
                    {
                        worstName = kinds[i].ToString();
                        worstValue = v;
                    }
                }
                if (worstName == null) return null;
                if (worstValue > 20f) return null;      // nothing pressing
                return Words.Need(worstName, worstValue);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("worst need failed: " + ex.Message);
                return null;
            }
        }
    }
}
