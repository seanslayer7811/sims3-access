// The accessibility menu (Ctrl+Alt+H), after Sims 4 Access's hub: one key
// that reaches everything - readouts, the action queue, the household, the
// phone, the catalogue and its search, the scanner switch and the list of
// keys. Each entry is an Item with a Command; MenuReader runs the commands
// that need it (opening the phone, switching the scanner), this file builds
// the lists and runs the rest.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Sims3Access
{
    public static class Hub
    {
        public const string Root = "root";
        public const string ReadoutsLevel = "readouts";
        public const string QueueLevel = "queue";
        public const string HouseholdLevel = "household";
        public const string KeysLevel = "keys";

        public const string BuildLevel = "build";
        public const string DoorsLevel = "doors";
        public const string WindowsLevel = "windows";
        public const string FloorsLevel = "floors";      // then "floors:<subsort>"
        public const string RoomsLevel = "rooms";        // then "rooms:<id>"
        public const string NoticesLevel = "notices";
        public const string SettingsLevel = "settings";

        private static List<Item> NoticeItems()
        {
            List<Item> items = new List<Item>();
            List<string> all = Notices.All();
            for (int i = 0; i < all.Count; i++) items.Add(Make("Notifications", all[i], "none"));
            if (items.Count == 0) items.Add(Make("Notifications", "Nothing has happened yet", "none"));
            return items;
        }

        // Settings: switches for the automatic messages. They last for this
        // session (a script mod cannot write files).
        private static readonly string[] kSettings = { "doing", "needs", "work", "bills", "speed", "modes", "paused", "states" };
        private static readonly string[] kSettingNames = {
            "Say what your Sim is doing, as it changes",
            "Say when a need gets low", "Say when work or school is in the next hour", "Say when a bill arrives",
            "Say game speed changes", "Say build, buy and live mode", "Say when an action is given while paused",
            "Say dirty and broken objects in the scanner and build cursor" };

        public static bool Setting(string which)
        {
            switch (which)
            {
                case "doing": return Alerts.Doing;
                case "needs": return Alerts.LowNeeds;
                case "work": return Alerts.WorkSoon;
                case "bills": return Alerts.Bills;
                case "speed": return Alerts.Speed;
                case "modes": return Alerts.Modes;
                case "paused": return Alerts.PausedAction;
                case "states": return Alerts.ObjectStates;
            }
            return false;
        }

        public static bool ToggleSetting(string which)
        {
            bool now = !Setting(which);
            switch (which)
            {
                case "doing": Alerts.Doing = now; break;
                case "needs": Alerts.LowNeeds = now; break;
                case "work": Alerts.WorkSoon = now; break;
                case "bills": Alerts.Bills = now; break;
                case "speed": Alerts.Speed = now; break;
                case "modes": Alerts.Modes = now; break;
                case "paused": Alerts.PausedAction = now; break;
                case "states": Alerts.ObjectStates = now; break;
            }
            return now;
        }

        private static List<Item> SettingItems()
        {
            List<Item> items = new List<Item>();
            for (int i = 0; i < kSettings.Length; i++)
            {
                items.Add(Make("Settings", kSettingNames[i] + ", " + (Setting(kSettings[i]) ? "on" : "off") + ". Enter switches it",
                    "toggle:" + kSettings[i]));
            }
            items.Add(Make("Settings", "Scanner range: Ctrl+Alt+comma and Ctrl+Alt+period", "none"));
            items.Add(Make("Settings", "These last until you quit the game", "none"));
            return items;
        }

        public static List<Item> Items(string level, bool scannerOff)
        {
            switch (level)
            {
                case ReadoutsLevel: return ReadoutItems();
                case QueueLevel: return QueueItems();
                case HouseholdLevel: return HouseholdItems();
                case KeysLevel: return KeyItems();
                case BuildLevel: return BuildItems();
                case DoorsLevel: return WallItems(true);
                case WindowsLevel: return WallItems(false);
                case FloorsLevel: return FloorKinds();
                case RoomsLevel: return HouseRooms.Rooms();
                case NoticesLevel: return NoticeItems();
                case SettingsLevel: return SettingItems();
                case PanelsLevel: return PanelList();
            }
            if (level != null && level.StartsWith(PanelLevel)) return PanelItems(level.Substring(PanelLevel.Length));
            if (level != null && level.StartsWith(FloorsLevel + ":"))
            {
                uint sub = 0;
                try { sub = uint.Parse(level.Substring(FloorsLevel.Length + 1)); } catch { }
                return FloorItems(sub);
            }
            if (level != null && level.StartsWith(RoomsLevel + ":"))
            {
                int room = 0;
                try { room = int.Parse(level.Substring(RoomsLevel.Length + 1)); } catch { }
                return HouseRooms.Contents(room);
            }
            return RootItems(scannerOff);
        }

        // ------------------------------------------------------------ panels
        // Sims 4 Access's accessibility menu opens the game's panels (needs,
        // skills, career, relationships, inventory...). Here each panel is a
        // list: one line per need, skill, moodlet, relationship or wish, read
        // with Up and Down; inventory items open their actions with Enter.
        public const string PanelsLevel = "panels";
        public const string PanelLevel = "panel:";

        private static readonly string[] kPanels = { "needs", "mood", "skills", "career", "relationships", "traits", "wishes", "inventory", "info" };
        private static readonly string[] kPanelNames = {
            "Needs, lowest first", "Mood and moodlets", "Skills", "Career and school", "Relationships",
            "Traits", "Wishes and lifetime wish", "Inventory", "Day, time, money and bills" };

        private static List<Item> PanelList()
        {
            List<Item> items = new List<Item>();
            for (int i = 0; i < kPanels.Length; i++) items.Add(Make("Panels", kPanelNames[i], "open:" + PanelLevel + kPanels[i]));
            return items;
        }

        private static string PanelName(string which)
        {
            int i = Array.IndexOf(kPanels, which);
            return i < 0 ? "Panel" : kPanelNames[i];
        }

        private static List<Item> PanelItems(string which)
        {
            List<Item> items = new List<Item>();
            string g = PanelName(which);
            Sim sim = Who.Active();
            if (sim == null) { items.Add(Make(g, "No Sim is being played right now", "none")); return items; }
            if (which == "inventory")
            {
                foreach (Item it in ScanScreen.InventoryItems(sim)) { it.Group = g; items.Add(it); }
                if (items.Count == 0) items.Add(Make(g, "The inventory is empty", "none"));
                return items;
            }
            foreach (string line in Readouts.Lines(which, sim))
            {
                if (!string.IsNullOrEmpty(line)) items.Add(Make(g, line, "none"));
            }
            if (items.Count == 0) items.Add(Make(g, "Nothing to show", "none"));
            return items;
        }

        /// <summary>What a level is called, said when it opens.</summary>
        public static string Title(string level)
        {
            if (level == null || level == Root) return "Accessibility menu";
            if (level.StartsWith(PanelLevel)) return PanelName(level.Substring(PanelLevel.Length));
            if (level.StartsWith(FloorsLevel + ":")) return "Floors";
            if (level.StartsWith(RoomsLevel + ":")) return "Room";
            switch (level)
            {
                case PanelsLevel: return "Panels";
                case ReadoutsLevel: return "Readouts";
                case QueueLevel: return "Action queue";
                case HouseholdLevel: return "Household";
                case KeysLevel: return "Keyboard shortcuts";
                case BuildLevel: return "Build tools";
                case DoorsLevel: return "Doors";
                case WindowsLevel: return "Windows";
                case FloorsLevel: return "Floors";
                case RoomsLevel: return "Rooms of the house";
                case NoticesLevel: return "Notifications";
                case SettingsLevel: return "Settings";
            }
            return "Accessibility menu";
        }

        /// <summary>The level Escape goes back to.</summary>
        public static string Parent(string level)
        {
            if (level == null || level == Root) return null;
            if (level.StartsWith(PanelLevel)) return PanelsLevel;
            if (level.StartsWith(FloorsLevel + ":")) return FloorsLevel;
            if (level.StartsWith(RoomsLevel + ":")) return RoomsLevel;
            if (level == DoorsLevel || level == WindowsLevel || level == FloorsLevel) return BuildLevel;
            return Root;
        }

        // ------------------------------------------------------------- build

        private static List<Item> BuildItems()
        {
            List<Item> items = new List<Item>();
            string g = "Build tools";
            bool build = BuildTools.InBuildMode();
            if (!build) items.Add(Make(g, "These work in build mode. Press F3 first", "none"));
            items.Add(Make(g, "Walls and rooms: with the build cursor, S marks a corner, D draws a wall, Shift+D builds a room", "none"));
            items.Add(Make(g, "Floors: choose a floor, then paint it with the build cursor", "open:" + FloorsLevel));
            items.Add(Make(g, "Doors: choose one, then put it in a wall with the build cursor", "open:" + DoorsLevel));
            items.Add(Make(g, "Windows: choose one, then put it in a wall with the build cursor", "open:" + WindowsLevel));
            items.Add(Make(g, "Put a roof on every room", "roof"));
            items.Add(Make(g, "Remove all roofs", "roofoff"));
            items.Add(Make(g, "Name the room at the build cursor, also Ctrl+Alt+J", "label"));
            return items;
        }

        private static List<Item> WallItems(bool doors)
        {
            string g = doors ? "Doors" : "Windows";
            List<Item> items = new List<Item>();
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in BuildTools.WallProducts(doors))
            {
                string name = null;
                try { name = Words.Clean(p.CatalogName); } catch { }
                if (string.IsNullOrEmpty(name)) continue;
                Item item = Make(g, name + ", " + Words.Money((int)p.Price), "pickwall");
                item.Product = p;
                items.Add(item);
            }
            if (items.Count == 0) items.Add(Make(g, "None found in the catalogue", "none"));
            return items;
        }

        private static readonly uint[] kFloorKinds = { 256u, 128u, 4u, 8u, 16u, 64u, 32u, 2u };
        private static readonly string[] kFloorKindNames = { "Wood", "Tile", "Carpet", "Linoleum", "Masonry", "Stone", "Metal", "Other" };

        private static List<Item> FloorKinds()
        {
            List<Item> items = new List<Item>();
            for (int i = 0; i < kFloorKinds.Length; i++)
            {
                items.Add(Make("Floors", kFloorKindNames[i], "open:" + FloorsLevel + ":" + kFloorKinds[i]));
            }
            return items;
        }

        private static List<Item> FloorItems(uint sub)
        {
            List<Item> items = new List<Item>();
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyPreset p in BuildTools.FloorPresets(sub))
            {
                Item item = Make("Floors", Words.Clean(p.Product.CatalogName) + ", " + Words.Money((int)p.Product.Price) + " a tile", "pickfloor");
                item.Preset = p;
                items.Add(item);
            }
            if (items.Count == 0) items.Add(Make("Floors", "None of this kind", "none"));
            return items;
        }

        private static Item Make(string group, string text, string command)
        {
            Item item = new Item();
            item.Kind = "Hub";
            item.Group = group;
            item.Text = text;
            item.Command = command;
            return item;
        }

        private static List<Item> RootItems(bool scannerOff)
        {
            List<Item> items = new List<Item>();
            Sim sim = Who.Active();
            int queued = 0, household = 0;
            if (sim != null)
            {
                try { queued = sim.InteractionQueue.Count; } catch { }
                try { household = sim.Household.AllActors.Count; } catch { }
            }
            items.Add(Make("Accessibility menu", "Panels: needs, mood, skills, career, relationships, traits, wishes, inventory", "open:" + PanelsLevel));
            items.Add(Make("Accessibility menu", "Readouts: each read aloud at once, with its shortcut key", "open:" + ReadoutsLevel));
            items.Add(Make("Accessibility menu", "Your Sim's own actions, such as Call, Use phone or Change outfit", "self"));
            items.Add(Make("Accessibility menu", "Action queue, " + Plural(queued, "action") + ". Also Ctrl+Alt+Q", "open:" + QueueLevel));
            items.Add(Make("Accessibility menu", "Household, " + Plural(household, "Sim") + ". Ctrl+Alt+1 to 8 switch", "open:" + HouseholdLevel));
            items.Add(Make("Accessibility menu", "Rooms of the house and what is in them", "open:" + RoomsLevel));
            items.Add(Make("Accessibility menu", "Build tools: floors, doors, windows, roofs", "open:" + BuildLevel));
            items.Add(Make("Accessibility menu", "Phone. Also Ctrl+Alt+P", "phone"));
            items.Add(Make("Accessibility menu", "Buy catalogue. Also Ctrl+Alt+O, or F2", "catalogue"));
            items.Add(Make("Accessibility menu", "Search the catalogue. Also Ctrl+Alt+I", "search"));
            items.Add(Make("Accessibility menu", "Scanner, " + (scannerOff ? "off" : "on") + ". Also Ctrl+Space", "scanner"));
            items.Add(Make("Accessibility menu", "Notifications, the last 30, newest first", "open:" + NoticesLevel));
            items.Add(Make("Accessibility menu", "Settings: which messages the mod says by itself", "open:" + SettingsLevel));
            items.Add(Make("Accessibility menu", "Keyboard shortcuts", "open:" + KeysLevel));
            return items;
        }

        private static List<Item> ReadoutItems()
        {
            List<Item> items = new List<Item>();
            items.Add(Make("Readouts", "Mood and moodlets, Ctrl+Alt+E", "read:mood"));
            items.Add(Make("Readouts", "Needs, Ctrl+Alt+N", "read:needs"));
            items.Add(Make("Readouts", "Day, time and money, Ctrl+Alt+C", "read:info"));
            items.Add(Make("Readouts", "Skills, Ctrl+Alt+K", "read:skills"));
            items.Add(Make("Readouts", "Traits, Shift+T", "read:traits"));
            items.Add(Make("Readouts", "Wishes, Ctrl+Alt+G", "read:wishes"));
            items.Add(Make("Readouts", "Relationships, Shift+R", "read:relationships"));
            items.Add(Make("Readouts", "Job, Shift+J", "read:job"));
            items.Add(Make("Readouts", "Recent notifications, Shift+U", "read:notices"));
            return items;
        }

        /// <summary>Run a readout; null if there is no Sim to read about.</summary>
        public static string Readout(string which)
        {
            if (which == "notices") return Notices.Recent();
            Sim sim = Who.Active();
            if (sim == null) return "No Sim is being played right now.";
            switch (which)
            {
                case "mood": return Readouts.Mood(sim);
                case "needs": return Readouts.Needs(sim);
                case "info": return Readouts.Info(sim);
                case "skills": return Readouts.Skills(sim);
                case "traits": return Readouts.Traits(sim);
                case "wishes": return Readouts.Wishes(sim);
                case "relationships": return Readouts.Relationships(sim);
                case "job": return Readouts.Job(sim);
            }
            return "";
        }

        // ------------------------------------------------------- action queue

        private static List<Item> QueueItems()
        {
            List<Item> items = new List<Item>();
            Sim sim = Who.Active();
            if (sim == null)
            {
                items.Add(Make("Action queue", "No Sim is being played right now", "none"));
                return items;
            }
            int n = 0;
            try
            {
                foreach (InteractionInstance ii in sim.InteractionQueue.InteractionList)
                {
                    if (ii == null) continue;
                    string name = null;
                    try { name = Words.Clean(ii.GetInteractionName()); } catch { }
                    if (string.IsNullOrEmpty(name)) name = "Unnamed action";
                    bool canCancel = false;
                    try { canCancel = sim.InteractionQueue.IsInteractionCancellableByPlayer(ii.Id); } catch { }
                    Item item = Make("Action queue",
                        name + (n == 0 ? ", doing now" : ", waiting") +
                        (canCancel ? ". Enter cancels it" : ", cannot be cancelled"),
                        canCancel ? "cancel" : "none");
                    item.Interaction = ii;
                    items.Add(item);
                    n++;
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("action queue read failed: " + ex.Message);
            }
            if (items.Count == 0) items.Add(Make("Action queue", Words.Clean(sim.FirstName) + " is not doing anything", "none"));
            return items;
        }

        public static void CancelAction(Item item)
        {
            Sim sim = Who.Active();
            if (sim == null || item.Interaction == null) return;
            try
            {
                string name = item.Text;
                int comma = name.IndexOf(", ");
                if (comma > 0) name = name.Substring(0, comma);
                bool done = sim.InteractionQueue.CancelInteraction(item.Interaction.Id);
                Bootstrap.Log("action queue: cancel " + name + " -> " + done);
                Bootstrap.Say(done ? name + " cancelled." : name + " could not be cancelled.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("action cancel failed: " + ex.Message);
                Bootstrap.Say("Could not cancel that.");
            }
        }

        // ---------------------------------------------------------- household

        private static List<Item> HouseholdItems()
        {
            List<Item> items = new List<Item>();
            Sim active = Who.Active();
            List<Sim> sims = null;
            try { sims = active == null ? null : active.Household.AllActors; } catch { }
            if (sims == null || sims.Count == 0)
            {
                items.Add(Make("Household", "No household is being played right now", "none"));
                return items;
            }
            foreach (Sim s in sims)
            {
                if (s == null) continue;
                string name = null, age = null;
                try { name = Words.Clean(s.FullName); } catch { }
                try { age = Words.Clean(s.SimDescription.AgeLocalizedText); } catch { }
                Item item = Make("Household",
                    (name ?? "Unnamed Sim") + (string.IsNullOrEmpty(age) ? "" : ", " + age) +
                    (ReferenceEquals(s, active) ? ", playing now" : ". Enter switches to them"),
                    ReferenceEquals(s, active) ? "none" : "switch");
                item.Sim = s;
                items.Add(item);
            }
            return items;
        }

        // ---------------------------------------------------------------- keys

        private static List<Item> KeyItems()
        {
            string[] lines = {
                "Scanner: Up and Down move. Right or Enter goes into a category. Left or Backspace goes back. Enter on a Sim or object opens what you can do. Right on an item repeats it. Space repeats speech",
                "Menus and the catalogue: Up and Down move. Enter or Right opens or chooses. Escape or Left goes back one level. Space toggles or describes",
                "Ctrl+Space or Ctrl+Alt+Space: scanner on or off",
                "Ctrl+Alt+H: this accessibility menu. Panels, its first item, lists needs, mood, skills, career, relationships, traits, wishes and inventory one line at a time",
                "Ctrl+Alt+E mood. Ctrl+Alt+C day, time and money. Ctrl+Alt+G wishes. Ctrl+Alt+K skills",
                "Ctrl+Shift+N reads needs, as Sims 4 Access. Ctrl+Alt+N opens the Needs panel, one need a line. Ctrl+Alt+M opens Mood and moodlets",
                "Sims 4 Access Plus keys, Alt with a letter: Alt+A this menu, Alt+N needs lowest first, Alt+T time, money and bills, Alt+Q action queue, Alt+R rooms and what is in them, Alt+W where your Sim is, Alt+L recent notifications, Alt+B build tools. Any other letter or number with Alt does what it does with Ctrl+Alt",
                "Ctrl+Shift+Space: look mode, in live mode. Arrows move a pointer in the world and say what is under it, Shift goes further; the camera and mouse follow it. Enter opens a Sim's or object's actions there, or on the ground sends your Sim there; Shift+Enter centres the camera. Space reads again, Home goes back to your Sim, Escape turns it off",
                "Ctrl+Space turns the scanner off and on. Every town starts with it on, and while it is off the arrow keys remind you now and then",
                "Ctrl+Alt+Q action queue: Enter cancels an action",
                "Ctrl+Alt+1 to 8: switch household Sim",
                "Ctrl+Alt+P phone. Ctrl+Alt+O buy catalogue. Ctrl+Alt+I search the catalogue",
                "Ctrl+Alt+R read the current item. Ctrl+Alt+S refresh the scanner. Ctrl+Alt+W where your Sim is",
                "F2: buy mode, which opens the catalogue",
                "Ctrl+Alt+B: build cursor for the object picked in the catalogue. Arrows move a tile, R turns, Enter places, M moves an object, Delete sells, 1 to 6 read details, Home goes to the last placed object, Page Up and Page Down change floor, Tab goes to the catalogue, Escape turns it off",
                "Ctrl+Alt+T: the lot grid, in live mode too: it only reads the lot. The build cursor itself works only in buy mode, F2, and build mode, F3",
                "Tab and Shift+Tab: in menus and dialogs the next and previous control; from the world, the game's own controls, Enter uses one, Escape goes back. In a text field, Tab finishes typing",
                "In a dialog, Ctrl+Alt+H says what it is and how to move in it",
                "Ctrl+Alt+Z: undo the last placement and get the money back. Ctrl+Alt+X sells at the cursor. Ctrl+Alt+left and right bracket turn the object placed last",
                "Build mode, F3, with the build cursor on: S marks a start corner, D draws a wall from it to here, Shift+D builds a room from it to here",
                "Build tools in this menu: choose a floor, then S and F paint it; choose a door or window, then face a wall with R and press Enter; put on or remove roofs",
                "Ctrl+Alt+J: name the room at the build cursor. Rooms of the house in this menu lists every room and what is in it",
                "Ctrl+Alt+comma and Ctrl+Alt+period: scanner range, 6 to 40 metres, the whole lot, this floor, this room",
                "Scanner: Page Up and Page Down jump to the previous or next subcategory. Ctrl+Alt with the arrows and Enter browse the scanner even while it is off",
                "Numpad with NumLock on, in menus: 4 previous, 6 next, 5 activate, 8 read, decimal back. Ctrl+Alt+L turns key logging off or on",
                "The mod speaks by itself when a need gets low, work or school is near, a bill arrives, the game speed or mode changes, or an action is given while paused. Switch each in Settings in this menu",
                "Create a Sim: the first item, Quick create, gives a random name, traits and lifetime wish",
                "Shift+M mood, Shift+N needs, Shift+I time and money, Shift+K skills, Shift+T traits, Shift+H wishes, Shift+R relationships, Shift+J job, Shift+U recent notifications, Shift+P phone, Shift+B catalogue, Shift+L search",
                "F8 camera follows your Sim. F6 writes the screen to the log for a bug report. F7 pauses the mod",
                "Escape outside the mod's menus is the game's own key: it closes dialogs and leaves buy mode"
            };
            List<Item> items = new List<Item>();
            foreach (string l in lines) items.Add(Make("Keyboard shortcuts", l, "none"));
            return items;
        }

        private static string Plural(int n, string word)
        {
            return n + " " + word + (n == 1 ? "" : "s");
        }
    }
}
