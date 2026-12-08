// The game's own notifications, spoken as they appear.
//
// These are the little panels in the corner - your Sim got a promotion, the
// pizza is here, a bill arrived, someone called. A sighted player reads them
// without thinking; without them you are guessing at what just happened.
//
// NotificationManager.Instance holds them, grouped by category, in a private
// dictionary. The text itself lives in the subclasses (StyledNotification and
// friends) in different fields, so rather than special-case each kind, the words
// are read out of the notification's own window - whatever built it.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;

namespace Sims3Access
{
    public static class Notices
    {
        private static readonly List<object> sSeen = new List<object>();
        private static readonly List<string> sRecent = new List<string>();
        private static string sLastSpoken;

        /// <summary>Called from the reader's tick: say anything new.</summary>
        public static void Tick()
        {
            List<object> live = Current();
            if (live == null) return;

            foreach (object notice in live)
            {
                if (Contains(sSeen, notice)) continue;
                sSeen.Add(notice);
                string words = Read(notice);
                if (string.IsNullOrEmpty(words)) continue;
                if (words == sLastSpoken) continue;      // the same thing twice running
                sLastSpoken = words;

                sRecent.Insert(0, words);
                if (sRecent.Count > 30) sRecent.RemoveAt(sRecent.Count - 1);
                Bootstrap.Log("notice: " + words);
                Bootstrap.Say(words);
            }

            // Forget notifications the game has dropped, so the list cannot grow
            // for a whole session - and so a repeat later is heard again.
            for (int i = sSeen.Count - 1; i >= 0; i--)
            {
                if (!Contains(live, sSeen[i])) sSeen.RemoveAt(i);
            }
        }

        /// <summary>The last few, for the repeat key.</summary>
        public static string Recent()
        {
            if (sRecent.Count == 0) return "Nothing has happened yet.";
            List<string> said = new List<string>();
            for (int i = 0; i < sRecent.Count && i < 5; i++) said.Add(sRecent[i]);
            return "Recent notices. " + string.Join(". ", said.ToArray()) + ".";
        }

        /// <summary>The last 30, newest first, for the accessibility menu's list.</summary>
        public static List<string> All()
        {
            return new List<string>(sRecent);
        }

        private static bool Contains(List<object> list, object item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], item)) return true;
            }
            return false;
        }

        /// <summary>Every notification the manager is holding right now.</summary>
        private static List<object> Current()
        {
            List<object> all = new List<object>();
            try
            {
                NotificationManager manager = NotificationManager.Instance;
                if (manager == null) return null;

                foreach (string field in new string[] { "mNotifications", "mNewPostNotifications" })
                {
                    FieldInfo f = typeof(NotificationManager).GetField(field,
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    object value = f == null ? null : f.GetValue(manager);
                    if (value == null) continue;

                    // One is a dictionary of lists by category, the other a plain
                    // list; both enumerate, so take whatever comes out.
                    foreach (object entry in (System.Collections.IEnumerable)value)
                    {
                        object inner = entry;
                        try
                        {
                            PropertyInfo valueProperty = entry.GetType().GetProperty("Value");
                            if (valueProperty != null) inner = valueProperty.GetValue(entry, null);
                        }
                        catch
                        {
                        }

                        Notification one = inner as Notification;
                        if (one != null) { all.Add(one); continue; }
                        System.Collections.IEnumerable many = inner as System.Collections.IEnumerable;
                        if (many == null) continue;
                        foreach (object n in many)
                        {
                            if (n is Notification) all.Add(n);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("notices unreadable: " + ex.Message);
                return null;
            }
            return all;
        }

        /// <summary>The words on a notification, taken from its own window.</summary>
        private static string Read(object notice)
        {
            try
            {
                FieldInfo f = typeof(Notification).GetField("mNotificationWindow",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                WindowBase win = f == null ? null : f.GetValue(notice) as WindowBase;
                if (win == null) return null;

                List<string> said = new List<string>();
                Words.Gather(win, said, 0);
                if (said.Count == 0) return null;
                return string.Join(". ", said.ToArray());
            }
            catch (Exception ex)
            {
                Bootstrap.Log("notice text unreadable: " + ex.Message);
                return null;
            }
        }
    }
}
