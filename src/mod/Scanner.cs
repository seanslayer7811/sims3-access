// Live mode: a scanner, not a menu.
//
// Left and right choose a category, up and down move through it, Enter opens
// what you can do with the thing under the cursor. Every category is always
// present - empty ones say so - so the order of Left/Right never shifts under
// the player: Yourself, Sims, Objects, Inventory, then whatever the game's own
// screen is showing (lesson prompts, HUD buttons).
//
// Readouts - needs, skills, mood and so on - are not in here any more. They are
// things you ask about, not things you act on, and each has its own key.
using System;
using System.Collections.Generic;
using Sims3.SimIFace;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;

namespace Sims3Access
{
    public class ScanScreen : IScreen
    {
        public const string Yourself = "Yourself";
        public const string Sims = "Sims";
        public const string Objects = "Objects";
        public const string Inventory = "Inventory";
        public const string Places = "Places";
        public const string Homes = "Homes";

        // Off a lot there is no lot to list, so fall back to a radius. Sims in
        // the street are worth hearing about from further away than furniture.
        private const float kObjectRadius = 15f;
        private const float kSimRadius = 30f;
        private const int kMostObjects = 60;

        public string Name { get { return "Scanner"; } }

        // ------------------------------------------------------ scanner range
        // Sims 4 Access's Ctrl+Alt+comma / period: 6, 12, 24 and 40 metres, the
        // whole lot, this floor, this room. Metre ranges keep every Sim; lot,
        // floor and room limit Sims and objects alike.
        private static readonly string[] kRangeNames = { "6 metres", "12 metres", "24 metres", "40 metres", "the whole lot", "this floor", "this room" };
        private static readonly float[] kRangeMetres = { 6f, 12f, 24f, 40f };
        private const int kRangeLot = 4, kRangeFloor = 5, kRangeRoom = 6;
        private static int sRange = kRangeLot;      // the usual: everything on the lot

        public static string StepRange(int delta)
        {
            sRange = Math.Max(0, Math.Min(kRangeNames.Length - 1, sRange + delta));
            return "Scanner range " + kRangeNames[sRange] + ".";
        }

        /// <summary>", broken", ", dirty" or "" - Sims 4 Access says dirty objects; in Sims 3 broken matters as much.</summary>
        public static string StateWords(GameObject o)
        {
            if (!Alerts.ObjectStates || o == null) return "";
            string s = "";
            try
            {
                if (o.Repairable != null && o.Repairable.Broken) s += ", broken";
            }
            catch
            {
            }
            try
            {
                if (o.Cleanable != null)
                {
                    Sims3.Gameplay.ObjectComponents.CleanableComponent.DirtyState d = o.Cleanable.VisualDirtyState;
                    if (d == Sims3.Gameplay.ObjectComponents.CleanableComponent.DirtyState.VeryDirty) s += ", very dirty";
                    else if (d == Sims3.Gameplay.ObjectComponents.CleanableComponent.DirtyState.Dirty) s += ", dirty";
                }
            }
            catch
            {
            }
            return s;
        }

        private static int LevelOf(GameObject o)
        {
            try
            {
                LotLocation l = LotLocation.Invalid;
                World.GetLotLocation(o.Position, ref l);
                return l.mLevel;
            }
            catch
            {
                return 0;
            }
        }

        private static int RoomOf(GameObject o)
        {
            try { return o.RoomId; } catch { return 0; }
        }

        /// <summary>Whether something this far away is inside the scanner range.</summary>
        private static bool InRange(GameObject o, Sim me, float away, bool isSim)
        {
            if (sRange < kRangeLot) return isSim || away <= kRangeMetres[sRange];
            if (sRange == kRangeFloor) return LevelOf(o) == LevelOf(me);
            if (sRange == kRangeRoom) return RoomOf(o) == RoomOf(me) && LevelOf(o) == LevelOf(me);
            return true;
        }

        /// <summary>In the game with a Sim to control, whether or not one is selected.</summary>
        public bool Applies()
        {
            try { return Who.Active() != null; }
            catch { return false; }
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null) return items;

            Vector3 here = Vector3.Zero;
            try { here = sim.Position; } catch { }

            AddYourself(items, sim);
            AddSims(items, sim, here);
            AddObjects(items, sim, here);
            AddInventory(items, sim);
            AddPlacesAndHomes(items, sim);
            return items;
        }

        // Places and Homes walk every lot and rabbit hole in town, which
        // hardly ever changes: kept for a minute (or until the Sim's home
        // changes) so the scanner's own refresh stays quick.
        private static List<Item> sTownCache;
        private static DateTime sTownCacheAt = DateTime.MinValue;
        private static Lot sTownCacheHome;

        private static void AddPlacesAndHomes(List<Item> items, Sim sim)
        {
            Lot home = null;
            try { home = sim.LotHome; } catch { }
            if (sTownCache == null || !ReferenceEquals(home, sTownCacheHome) || (DateTime.Now - sTownCacheAt).TotalSeconds > 60)
            {
                List<Item> fresh = new List<Item>();
                AddPlaces(fresh, sim);
                AddHomes(fresh, sim);
                sTownCache = fresh;
                sTownCacheAt = DateTime.Now;
                sTownCacheHome = home;
            }
            items.AddRange(sTownCache);
        }

        private static void AddYourself(List<Item> items, Sim sim)
        {
            string name = null;
            try { name = Words.Clean(sim.Name); } catch { }
            Item self = new Item();
            self.Kind = "ScanTarget";
            self.Obj = sim;
            self.Group = Yourself;
            self.Text = string.IsNullOrEmpty(name) ? "Yourself" : name;
            items.Add(self);
        }

        private static void AddSims(List<Item> items, Sim me, Vector3 here)
        {
            List<Item> found = new List<Item>();
            Lot myLot = null;
            try { myLot = me.LotCurrent; } catch { }

            Sim[] all = null;
            try { all = Sims3.Gameplay.Queries.GetObjects<Sim>(); } catch { }
            if (all != null)
            {
                foreach (Sim other in all)
                {
                    if (other == null || other == me) continue;
                    float away = 9999f;
                    try { away = (other.Position - here).Length(); } catch { }
                    bool sameLot = false;
                    try { sameLot = myLot != null && other.LotCurrent == myLot; } catch { }
                    if (!sameLot && away > kSimRadius) continue;
                    if (!InRange(other, me, away, true)) continue;

                    string name = null;
                    try { name = Words.Clean(other.Name); } catch { }
                    if (string.IsNullOrEmpty(name)) continue;

                    bool mine = false;
                    try { mine = other.IsSelectable; } catch { }

                    Item item = new Item();
                    item.Kind = "ScanTarget";
                    item.Obj = other;
                    item.Group = Sims;
                    item.Distance = mine ? away - 100000f : away;   // household first
                    item.Text = name + (mine ? ", your household" : "") + ", " + Words.Steps(away);
                    found.Add(item);
                }
            }
            SortByDistance(found);
            if (found.Count == 0) found.Add(Info("No other Sims nearby", Sims));
            items.AddRange(found);
        }

        private static void AddObjects(List<Item> items, Sim me, Vector3 here)
        {
            GameObject[] found = null;
            try
            {
                Lot lot = me.LotCurrent;
                if (lot != null) found = lot.GetObjects<GameObject>();
            }
            catch (Exception ex)
            {
                Bootstrap.Log("lot object query failed: " + ex.Message);
            }
            if (found == null || found.Length == 0)
            {
                try { found = Sims3.Gameplay.Queries.GetObjects<GameObject>(here, kObjectRadius); }
                catch (Exception ex) { Bootstrap.Log("nearby query failed: " + ex.Message); }
            }

            List<Item> list = new List<Item>();
            Dictionary<string, int> seen = new Dictionary<string, int>();
            if (found != null)
            {
                foreach (GameObject obj in found)
                {
                    if (obj == null || obj is Sim) continue;
                    string name = null;
                    try { name = Words.Clean(obj.GetLocalizedName()); } catch { }
                    // Nameless things are scenery; the game names its own props
                    // (the Plumb Bob over the active Sim) with a star prefix.
                    if (string.IsNullOrEmpty(name) || name.StartsWith("*")) continue;
                    // The game's invisible helpers - "SocialJigTwoPerson" marks
                    // where two Sims stand to talk - are not things to use.
                    if (name.IndexOf("Jig", StringComparison.Ordinal) >= 0 && name.IndexOf(' ') < 0) continue;
                    try { if (obj.GetType().Name.IndexOf("Jig", StringComparison.Ordinal) >= 0) continue; } catch { }

                    float away = 0f;
                    try { away = (obj.Position - here).Length(); } catch { }
                    if (!InRange(obj, me, away, false)) continue;

                    Item item = new Item();
                    item.Kind = "ScanTarget";
                    item.Obj = obj;
                    item.Group = Objects;
                    item.Subgroup = TypeOf(obj);
                    item.Distance = away;
                    item.Text = name;
                    list.Add(item);
                }
            }
            SortByDistance(list);
            if (list.Count > kMostObjects) list.RemoveRange(kMostObjects, list.Count - kMostObjects);

            // Number repeats AFTER sorting, so "Dining Chair 2" is the second
            // nearest - a number that means something as you walk around.
            foreach (Item item in list)
            {
                int n;
                seen[item.Text] = n = (seen.ContainsKey(item.Text) ? seen[item.Text] + 1 : 1);
                if (n > 1) item.Text = item.Text + " " + n;
                item.Text = item.Text + StateWords(item.Obj as GameObject) + ", " + Words.Steps(item.Distance);
            }

            if (list.Count == 0) list.Add(Info("No objects here", Objects));
            items.AddRange(list);
        }

        /// <summary>
        /// What the Sim is carrying. Repeated items are one entry with a count -
        /// that is how the game's inventory stacks them too.
        /// </summary>
        /// <summary>The Sim's inventory as items (Enter opens each one's actions), for the panels.</summary>
        public static List<Item> InventoryItems(Sim me)
        {
            List<Item> items = new List<Item>();
            AddInventory(items, me);
            return items;
        }

        private static void AddInventory(List<Item> items, Sim me)
        {
            List<Item> list = new List<Item>();
            Dictionary<string, Item> byName = new Dictionary<string, Item>();
            Dictionary<string, int> counts = new Dictionary<string, int>();
            try
            {
                List<IGameObject> carried = me.Inventory.FindAll<IGameObject>(false);
                if (carried != null)
                {
                    foreach (IGameObject thing in carried)
                    {
                        GameObject obj = thing as GameObject;
                        if (obj == null) continue;
                        string name = null;
                        try { name = Words.Clean(obj.GetLocalizedName()); } catch { }
                        if (string.IsNullOrEmpty(name)) continue;
                        if (byName.ContainsKey(name))
                        {
                            counts[name]++;
                            continue;
                        }
                        Item item = new Item();
                        item.Kind = "ScanInventory";
                        item.Obj = obj;
                        item.Group = Inventory;
                        item.Text = name;
                        byName[name] = item;
                        counts[name] = 1;
                        list.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("inventory read failed: " + ex.Message);
            }
            foreach (Item item in list)
            {
                if (counts[item.Text] > 1) item.Text = item.Text + ", " + counts[item.Text];
            }
            list.Sort(delegate(Item a, Item b) { return string.Compare(a.Text, b.Text); });
            if (list.Count == 0) list.Add(Info("Nothing carried", Inventory));
            items.AddRange(list);
        }

        /// <summary>
        /// Where a Sim can go: home first, then every community lot and rabbit
        /// hole in town. Opening one gives that lot's own menu - Go Here, Visit,
        /// Go Here With - exactly what clicking its icon in map view gives.
        /// </summary>
        private static void AddPlaces(List<Item> items, Sim me)
        {
            List<Item> list = new List<Item>();
            Lot home = null;
            try { home = me.LotHome; } catch { }

            try
            {
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null) continue;
                    bool community = false;
                    try { community = lot.IsCommunityLot; } catch { }
                    if (!community) continue;
                    string name = LotName(lot);
                    if (string.IsNullOrEmpty(name)) continue;
                    string kind = VenueKind(lot);
                    list.Add(LotItem(lot, Places,
                        name + (string.IsNullOrEmpty(kind) || name.IndexOf(kind, StringComparison.OrdinalIgnoreCase) >= 0 ? "" : ", " + kind) +
                        AddressAfter(lot, name)));
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("community lot listing failed: " + ex.Message);
            }

            // Rabbit holes are buildings Sims go INTO - work, school, shops,
            // City Hall. Their own menu carries Go to Work, Buy Groceries and
            // the like, which the lot they stand on does not.
            try
            {
                RabbitHole[] holes = Sims3.Gameplay.Queries.GetObjects<RabbitHole>();
                if (holes != null)
                {
                    foreach (RabbitHole hole in holes)
                    {
                        if (hole == null) continue;
                        string name = null;
                        try { name = Words.Clean(hole.GetLocalizedName()); } catch { }
                        if (string.IsNullOrEmpty(name)) continue;
                        Item item = new Item();
                        item.Kind = "ScanTarget";
                        item.Obj = hole;
                        item.Group = Places;
                        item.Text = name;
                        list.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("rabbit hole listing failed: " + ex.Message);
            }

            list.Sort(delegate(Item a, Item b) { return string.Compare(a.Text, b.Text); });
            if (home != null) list.Insert(0, LotItem(home, Places, "Home" + AddressAfter(home, "Home")));
            if (list.Count == 0) list.Add(Info("No places found", Places));
            items.AddRange(list);
        }

        /// <summary>Other households' homes, for visiting.</summary>
        private static void AddHomes(List<Item> items, Sim me)
        {
            List<Item> list = new List<Item>();
            Lot mine = null;
            try { mine = me.LotHome; } catch { }
            try
            {
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot == mine) continue;
                    bool residential = false;
                    try { residential = lot.IsResidentialLot; } catch { }
                    if (!residential) continue;
                    Household h = null;
                    try { h = lot.Household; } catch { }
                    if (h == null) continue;
                    string family = null;
                    try { family = Words.Clean(h.Name); } catch { }
                    if (string.IsNullOrEmpty(family)) continue;
                    list.Add(LotItem(lot, Homes, "Home of the " + family + AddressAfter(lot, family)));
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("home listing failed: " + ex.Message);
            }
            list.Sort(delegate(Item a, Item b) { return string.Compare(a.Text, b.Text); });
            if (list.Count == 0) list.Add(Info("No other households", Homes));
            items.AddRange(list);
        }

        private static Item LotItem(Lot lot, string group, string text)
        {
            Item item = new Item();
            item.Kind = "ScanLot";
            item.Obj = lot;
            item.Group = group;
            item.Text = text;
            return item;
        }

        private static string LotName(Lot lot)
        {
            string name = null;
            try { name = Words.Clean(lot.Name); } catch { }
            if (string.IsNullOrEmpty(name)) try { name = Words.Clean(lot.Address); } catch { }
            return name;
        }

        private static string AddressAfter(Lot lot, string already)
        {
            string address = null;
            try { address = Words.Clean(lot.Address); } catch { }
            if (string.IsNullOrEmpty(address) || address == already) return "";
            return ", " + address;
        }

        /// <summary>"kEP1_ChineseGarden" -> "Chinese Garden"; undefined -> nothing.</summary>
        private static string VenueKind(Lot lot)
        {
            string raw = null;
            try { raw = lot.CommercialLotSubType.ToString(); } catch { }
            if (string.IsNullOrEmpty(raw) || raw.IndexOf("Undefined") >= 0) return null;
            if (raw.StartsWith("k")) raw = raw.Substring(1);
            int underscore = raw.IndexOf('_');
            if (raw.StartsWith("EP") && underscore > 0) raw = raw.Substring(underscore + 1);
            return Words.Spaced(raw.Replace("_", " "));
        }

        private static void SortByDistance(List<Item> list)
        {
            list.Sort(delegate(Item a, Item b)
            {
                if (a.Distance < b.Distance) return -1;
                if (a.Distance > b.Distance) return 1;
                return string.Compare(a.Text, b.Text);
            });
        }

        private static Item Info(string text, string group)
        {
            Item item = new Item();
            item.Kind = "Info";
            item.Text = text;
            item.Group = group;
            return item;
        }

        /// <summary>
        /// An object's type for browsing Objects by type (as Sims 4 Access
        /// does): the game files every object class under a namespace that
        /// names its kind - Sims3.Gameplay.Objects.Plumbing.Toilet,
        /// .Seating.Sofa, .Electronics.Computer - so that word is the type.
        /// </summary>
        public static string TypeOf(GameObject obj)
        {
            string ns = null;
            try { ns = obj.GetType().Namespace; } catch { }
            if (string.IsNullOrEmpty(ns)) return "Other";
            int at = ns.IndexOf(".Objects.");
            if (at < 0) return "Other";
            string rest = ns.Substring(at + 9);
            int dot = rest.IndexOf('.');
            if (dot >= 0) rest = rest.Substring(0, dot);
            switch (rest)
            {
                case "Misc": case "Miscellaneous": return "Miscellaneous";
                case "HobbiesSkills": return "Hobbies and skills";
                case "FoodObjects": return "Food";
                case "RabbitHoles": return "Buildings";
                case "CookingObjects": return "Cooking";
            }
            return Words.Spaced(rest);
        }
    }
}
