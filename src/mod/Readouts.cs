// One key, one question: "how is my Sim doing on X?"
//
// These used to be sections of the live-mode menu. They are readouts, not
// things you act on, so they each get a key and speak straight away instead of
// sitting between the player and the objects they came to use.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;

namespace Sims3Access
{
    public static class Readouts
    {
        // The lines of the readout just made, for the accessibility menu's
        // panels, which list them one per item instead of one long sentence.
        private static List<string> sLastParts = new List<string>();
        private static int sRelationshipCap = 12;

        private static string Join(string heading, List<string> parts, string empty)
        {
            sLastParts = parts.Count == 0 ? new List<string>(new string[] { empty }) : new List<string>(parts);
            if (parts.Count == 0) return heading + ". " + empty + ".";
            return heading + ". " + string.Join(". ", parts.ToArray()) + ".";
        }

        /// <summary>A panel's lines: the same facts as the readout key, one per line, nothing capped.</summary>
        public static List<string> Lines(string which, Sim sim)
        {
            sLastParts = new List<string>();
            switch (which)
            {
                case "needs": Needs(sim); break;
                case "mood": Mood(sim); break;
                case "skills": Skills(sim); break;
                case "traits": Traits(sim); break;
                case "wishes": WishLines(sim); break;
                case "info": Info(sim); break;
                case "career": return Career(sim);
                case "relationships":
                    sRelationshipCap = int.MaxValue;
                    try { Relationships(sim); } finally { sRelationshipCap = 12; }
                    break;
            }
            return sLastParts;
        }

        /// <summary>Job and school in full: title, level, performance, hours, days.</summary>
        public static List<string> Career(Sim sim)
        {
            List<string> lines = new List<string>();
            try
            {
                CareerManager cm = sim.CareerManager;
                if (cm != null)
                {
                    AddJob(lines, cm.Occupation, "Job");
                    AddJob(lines, cm.School, "School");
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("career panel failed: " + ex.Message);
            }
            if (lines.Count == 0) lines.Add("No job and no school");
            return lines;
        }

        private static void AddJob(List<string> lines, Occupation job, string what)
        {
            if (job == null) return;
            string title = null, career = null;
            try { title = Words.Clean(job.CurLevelJobTitle); } catch { }
            try { career = Words.Clean(job.CareerName); } catch { }
            string head = what + ": " + (string.IsNullOrEmpty(title) ? career : title);
            if (!string.IsNullOrEmpty(career) && career != title) head += ", " + career;
            lines.Add(head);
            try
            {
                int level = job.CareerLevel, top = job.HighestLevel;
                if (level > 0) lines.Add(what + " level " + level + (top > 0 ? " of " + top : ""));
            }
            catch
            {
            }
            try { lines.Add(what + " performance " + (int)Math.Round(job.Performance) + " percent"); } catch { }
            try
            {
                float pay = job.PayPerHourOrStipend;
                if (pay > 0f) lines.Add("Pays " + Words.Money((int)Math.Round(pay)) + " an hour");
            }
            catch
            {
            }
            try
            {
                string start = Words.Clean(job.StartTimeText), days = Words.Clean(job.DaysToWork);
                if (!string.IsNullOrEmpty(start)) lines.Add("Starts at " + start + (string.IsNullOrEmpty(days) ? "" : ", " + days));
            }
            catch
            {
            }
            string soon = StartsIn(job, what);
            if (soon != null) lines.Add(soon);
        }

        /// <summary>The wishes panel: lifetime wish, then each promised and offered wish on its own line.</summary>
        private static void WishLines(Sim sim)
        {
            Wishes(sim);
            List<string> lines = new List<string>();
            foreach (string part in sLastParts)
            {
                // "Promised: a, b" becomes "Promised: a" and "Promised: b".
                int colon = part.IndexOf(": ");
                if (colon > 0 && (part.StartsWith("Promised") || part.StartsWith("Offered")))
                {
                    string kind = part.Substring(0, colon);
                    foreach (string w in part.Substring(colon + 2).Split(new string[] { ", " }, StringSplitOptions.None))
                    {
                        if (w.EndsWith(" points") && lines.Count > 0 && lines[lines.Count - 1].StartsWith(kind))
                            lines[lines.Count - 1] += ", " + w;
                        else lines.Add(kind + ": " + w);
                    }
                }
                else lines.Add(part);
            }
            sLastParts = lines;
        }

        /// <summary>Mood first, then every moodlet and which way it pushes.</summary>
        public static string Mood(Sim sim)
        {
            List<string> parts = new List<string>();
            string feel = Status.Mood(sim);
            if (!string.IsNullOrEmpty(feel)) parts.Add(feel);
            parts.AddRange(Status.Moodlets(sim));
            return Join("Mood", parts, "Nothing to report");
        }

        /// <summary>Day, time and money - the top corner of the HUD.</summary>
        public static string Info(Sim sim)
        {
            List<string> parts = new List<string>();
            string when = Status.Clock();
            if (!string.IsNullOrEmpty(when)) parts.Add(when);
            // Sims 4 Access Plus's Alt+T: speed, when work or school starts, money, bills.
            string speed = Alerts.SpeedWords();
            if (speed != null) parts.Add("Game " + speed);
            try
            {
                CareerManager cm = sim.CareerManager;
                if (cm != null)
                {
                    string w = StartsIn(cm.Occupation, "Work");
                    if (w != null) parts.Add(w);
                    string s = StartsIn(cm.School, "School");
                    if (s != null) parts.Add(s);
                }
            }
            catch
            {
            }
            try
            {
                Household h = sim.Household;
                if (h != null) parts.Add(Words.Money(h.FamilyFunds));
            }
            catch
            {
            }
            string bills = Alerts.BillWords(sim);
            if (bills != null) parts.Add(bills);
            return Join("Now", parts, "Nothing to report");
        }

        private static string StartsIn(Occupation job, string what)
        {
            if (job == null) return null;
            try
            {
                if (!job.IsWorkDay) return what + ": day off today";
                float h = job.HoursUntilWork;
                if (h <= 0f) return null;
                int hours = (int)h, minutes = (int)Math.Round((h - hours) * 60f);
                if (minutes == 60) { hours++; minutes = 0; }
                string when = hours == 0 ? minutes + " minutes"
                            : hours + (hours == 1 ? " hour" : " hours") + (minutes > 0 ? " " + minutes + " minutes" : "");
                return what + " starts in " + when;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Every need with its percentage, lowest first (Sims 4 Access Plus's Alt+N).</summary>
        public static string Needs(Sim sim)
        {
            List<KeyValuePair<float, string>> found = new List<KeyValuePair<float, string>>();
            AddNeed(found, sim, CommodityKind.Hunger, "Hunger");
            AddNeed(found, sim, CommodityKind.Energy, "Energy");
            AddNeed(found, sim, CommodityKind.Bladder, "Bladder");
            AddNeed(found, sim, CommodityKind.Hygiene, "Hygiene");
            AddNeed(found, sim, CommodityKind.Social, "Social");
            AddNeed(found, sim, CommodityKind.Fun, "Fun");
            found.Sort(delegate(KeyValuePair<float, string> a, KeyValuePair<float, string> b) { return a.Key.CompareTo(b.Key); });
            List<string> parts = new List<string>();
            foreach (KeyValuePair<float, string> p in found) parts.Add(p.Value);
            return Join("Needs, lowest first", parts, "Could not read needs");
        }

        private static void AddNeed(List<KeyValuePair<float, string>> parts, Sim sim, CommodityKind kind, string label)
        {
            try
            {
                float v = sim.Motives.GetValue(kind);
                parts.Add(new KeyValuePair<float, string>(v, Words.Need(label, v)));
            }
            catch (Exception ex) { Bootstrap.Log("could not read " + label + ": " + ex.Message); }
        }

        /// <summary>Only skills with a level; thirty zeros would be noise.</summary>
        public static string Skills(Sim sim)
        {
            List<string> parts = new List<string>();
            try
            {
                SkillManager skills = sim.SkillManager;
                if (skills != null)
                {
                    foreach (Skill skill in skills.List)
                    {
                        if (skill == null) continue;
                        int level = 0;
                        try { level = skill.SkillLevel; } catch { }
                        if (level <= 0) continue;
                        string name = null;
                        try { name = Words.Clean(skill.Name); } catch { }
                        if (!string.IsNullOrEmpty(name)) parts.Add(name + ", level " + level);
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("skills read failed: " + ex.Message);
            }
            return Join("Skills", parts, "No skills learned yet");
        }

        /// <summary>Personality traits. Hidden ones are internal flags, not traits.</summary>
        public static string Traits(Sim sim)
        {
            List<string> parts = new List<string>();
            try
            {
                bool female = false;
                try { female = sim.IsFemale; } catch { }
                TraitManager traits = sim.TraitManager;
                if (traits != null)
                {
                    foreach (Trait trait in traits.List)
                    {
                        if (trait == null) continue;
                        bool hidden = false;
                        try { hidden = trait.IsHidden; } catch { }
                        if (hidden) continue;
                        string name = null;
                        try { name = Words.Clean(trait.TraitName(female)); } catch { }
                        if (!string.IsNullOrEmpty(name)) parts.Add(name);
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("traits read failed: " + ex.Message);
            }
            return Join("Traits", parts, "No traits");
        }

        /// <summary>
        /// Wishes. Promised ones first - those are being worked on and pay out -
        /// then the ones currently on offer. The game keeps both lists private,
        /// so they are read by field name.
        /// </summary>
        public static string Wishes(Sim sim)
        {
            List<string> lifetime = new List<string>();
            List<string> promised = new List<string>();
            List<string> offered = new List<string>();
            try
            {
                DreamsAndPromisesManager dnp = sim.DreamsAndPromisesManager;
                if (dnp != null)
                {
                    // Slot 0 of the promise slots is the LIFETIME wish
                    // (DreamsAndPromisesManager.kMajorWishIndex); 1 to 4 are the
                    // everyday wishes the Sim has promised. Reading them as one
                    // list reported the lifetime wish as a promised one.
                    AddWish(lifetime, dnp.LifetimeWishNode);
                    ActiveDreamNode[] slots = Private(dnp, "mPromiseNodes") as ActiveDreamNode[];
                    if (slots != null)
                    {
                        for (int i = 0; i < slots.Length; i++)
                        {
                            if (i == 0 || ReferenceEquals(slots[i], dnp.LifetimeWishNode))
                            {
                                if (lifetime.Count == 0) AddWish(lifetime, slots[i]);
                                continue;
                            }
                            AddWish(promised, slots[i]);
                        }
                    }
                    List<ActiveDreamNode> shown = Private(dnp, "mDisplayedDreamNodes") as List<ActiveDreamNode>;
                    if (shown != null)
                    {
                        foreach (ActiveDreamNode node in shown) AddWish(offered, node);
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("wishes read failed: " + ex.Message);
            }

            List<string> parts = new List<string>();
            if (promised.Count > 0) parts.Add("Promised: " + string.Join(", ", promised.ToArray()));
            else parts.Add("No wishes promised");
            if (offered.Count > 0) parts.Add("Offered: " + string.Join(", ", offered.ToArray()));
            if (lifetime.Count > 0) parts.Add("Lifetime wish: " + lifetime[0]);
            return Join("Wishes", parts, "No wishes right now");
        }

        private static void AddWish(List<string> into, ActiveDreamNode node)
        {
            if (node == null) return;
            string name = null;
            try { name = Words.Clean(node.Name); } catch { }
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                int points = (int)node.AchievementPoints;
                if (points > 0) name += ", " + points + " points";
            }
            catch
            {
            }
            into.Add(name);
        }

        private static object Private(object owner, string field)
        {
            try
            {
                FieldInfo f = owner.GetType().GetField(field,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                return f == null ? null : f.GetValue(owner);
            }
            catch
            {
                return null;
            }
        }

        public static string Job(Sim sim)
        {
            try
            {
                Occupation job = sim.Occupation;
                if (job == null) return "Job. Unemployed.";
                string title = null;
                try { title = Words.Clean(job.CurLevelJobTitle); } catch { }
                string career = null;
                try { career = Words.Clean(job.CareerName); } catch { }
                if (string.IsNullOrEmpty(title)) title = career;
                if (string.IsNullOrEmpty(title)) return "Job. Could not read it.";
                string said = "Job. " + title;
                if (!string.IsNullOrEmpty(career) && career != title) said += ", " + career;
                return said + ".";
            }
            catch (Exception ex)
            {
                Bootstrap.Log("job read failed: " + ex.Message);
                return "Job. Could not read it.";
            }
        }

        /// <summary>Strongest bond first, capped so one press stays listenable.</summary>
        public static string Relationships(Sim sim)
        {
            List<string> parts = new List<string>();
            int total = 0;
            try
            {
                Relationship[] found = Relationship.GetRelationships(sim.SimDescription);
                List<Relationship> rels = found == null ? new List<Relationship>() : new List<Relationship>(found);
                rels.Sort(delegate(Relationship a, Relationship b)
                {
                    float la = 0f, lb = 0f;
                    try { la = a.LTR.Liking; } catch { }
                    try { lb = b.LTR.Liking; } catch { }
                    return lb.CompareTo(la);
                });
                foreach (Relationship rel in rels)
                {
                    string other = OtherName(rel, sim);
                    if (string.IsNullOrEmpty(other)) continue;
                    total++;
                    if (parts.Count >= sRelationshipCap) continue;
                    string kind = null;
                    float liking = 0f;
                    try { kind = rel.LTR.CurrentLTR.ToString(); } catch { }
                    try { liking = rel.LTR.Liking; } catch { }
                    string said = other;
                    if (!string.IsNullOrEmpty(kind)) said += ", " + Words.Spaced(kind);
                    said += ", liking " + (int)liking;
                    parts.Add(said);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("relationships read failed: " + ex.Message);
            }
            if (total > parts.Count) parts.Add("and " + (total - parts.Count) + " more");
            return Join("Relationships", parts, "Nobody known yet");
        }

        private static string OtherName(Relationship rel, Sim me)
        {
            try
            {
                SimDescription them = rel.SimDescriptionA == me.SimDescription
                    ? rel.SimDescriptionB : rel.SimDescriptionA;
                return them == null ? null : Words.Clean(them.FullName);
            }
            catch
            {
                return null;
            }
        }
    }
}
