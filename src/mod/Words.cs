// Turning game values into words a person understands.
//
// Named Words, not Text: Sims3.UI.Text is the game's label window
// type and we test for it with `win is Text`. A helper that shadows a
// game type turns that test into a silent lie.
//
// This file is small and is the point of the whole exercise. The game stores a
// need as a float from -100 to 100 and money as a bare integer; a menu that
// reads those out loud is technically correct and useless. "Energy, 12 percent,
// getting tired" is what someone can act on.
using System;
using Sims3.UI;

namespace Sims3Access
{
    public static class Words
    {
        /// <summary>Strip control characters; captions arrive full of them.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            System.Text.StringBuilder sb =
                new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c >= ' ') sb.Append(c);
                else sb.Append(' ');
            }
            return sb.ToString().Trim();
        }

        /// <summary>Simoleons, with separators, because 16500 is hard to hear.</summary>
        public static string Money(int amount)
        {
            string digits = Math.Abs(amount).ToString();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int lead = digits.Length % 3;
            if (lead == 0) lead = 3;
            sb.Append(digits.Substring(0, lead));
            for (int i = lead; i < digits.Length; i += 3)
            {
                sb.Append(",");
                sb.Append(digits.Substring(i, 3));
            }
            string s = sb.ToString();
            if (amount < 0) s = "minus " + s;
            return s + " simoleons";
        }

        /// <summary>
        /// A need, as a percentage AND as the thing it means. The number alone
        /// tells you nothing unless you already know the scale runs from -100 to
        /// 100 - which no player should have to know.
        /// </summary>
        public static string Need(string name, float value)
        {
            int pct = (int)((value + 100f) / 2f);
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;

            string state;
            if (pct >= 85) state = "fine";
            else if (pct >= 60) state = "all right";
            else if (pct >= 40) state = "getting low";
            else if (pct >= 20) state = "low";
            else state = "desperate";

            return name + ", " + pct + " percent, " + state;
        }

        /// <summary>Plain-language ordering for a list position.</summary>
        /// <summary>
        /// Every piece of text inside a window, in the order it is laid out.
        /// Used for things with no single text field to read - a notification
        /// panel, a table cell - where the words are spread over child windows.
        /// </summary>
        public static void Gather(WindowBase win, System.Collections.Generic.List<string> into, int depth)
        {
            if (win == null || depth > 8 || into.Count > 40) return;
            try
            {
                string text = Clean(win.Caption);
                if (!string.IsNullOrEmpty(text) && !into.Contains(text)) into.Add(text);
            }
            catch
            {
            }
            for (uint i = 0; i < 30; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                Gather(child, into, depth + 1);
            }
        }

        /// <summary>
        /// A distance in words. Metres mean nothing to someone who cannot see
        /// the room; "right here" and "across the room" are the distinctions
        /// that actually change what you do next.
        /// </summary>
        public static string Steps(float metres)
        {
            if (metres < 1.5f) return "right here";
            if (metres < 4f) return "a step away";
            if (metres < 8f) return "across the room";
            return "further off";
        }

        /// <summary>
        /// The time as a person says it. The game keeps a 24-hour clock, but
        /// "twenty past eight in the morning" is what a person hears without
        /// having to convert anything.
        /// </summary>
        public static string Time(int hours24, int minutes)
        {
            string part;
            if (hours24 < 5) part = "at night";
            else if (hours24 < 12) part = "in the morning";
            else if (hours24 < 17) part = "in the afternoon";
            else if (hours24 < 21) part = "in the evening";
            else part = "at night";

            int h = hours24 % 12;
            if (h == 0) h = 12;
            return h + ":" + minutes.ToString("00") + " " + part;
        }

        /// <summary>
        /// Split a run-together enum name into words. The game names things
        /// LikesOutdoors and MoodFlavor.VeryHappy; a screen reader says those
        /// as one long mangled word unless the spaces are put back.
        /// </summary>
        public static string Spaced(string enumName)
        {
            if (string.IsNullOrEmpty(enumName)) return enumName;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < enumName.Length; i++)
            {
                char c = enumName[i];
                if (i > 0 && char.IsUpper(c)) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }

        public static string Position(int index, int count)
        {
            return (index + 1) + " of " + count;
        }
    }
}
