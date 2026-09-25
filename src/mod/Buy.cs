// Buy mode, without the mouse.
//
// The catalog: UserToolUtils.GetProductList(Object) is every buy-mode product,
// with its real catalog name, price and category flags - browsed here as
// category, then the game's own subcategory, then items.
//
// Placement copies the game's own sequence rather than inventing one:
//   GlobalFunctions.CreateObject(product.ProductResourceKey, Vector3.OutOfWorld,..)
//   GlobalFunctions.PlaceAtGoodLocation(obj, fgl, deleteOnFailure: true)
// which is exactly GlobalFunctions.CreateAtGoodLocation. The search is told
// which room to stay in (World.GetInsideRoomsAtLevel gives the rooms).
//
// Purchase bookkeeping copies buy mode itself: the JustPurchased flag, the
// GameObject.sNewPurchases list, the household charge, and
// GameObject.DepreciateNewPurchasesAndSendBoughtEvent - so wishes and
// opportunities that listen for "bought an object" still fire.
//
// Wall objects and ceiling items do not stand on a floor tile, so they are
// placed by searching the lot grid and asking World.TestObjectPlacement which
// spot and facing the game accepts. Spawners, roof decorations and pets are
// left out (see the skip list below).
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.UI;

namespace Sims3Access
{
    /// <summary>Where the player is in the buy catalog.</summary>
    public class BuyState
    {
        public uint Category;            // 0 = at the category list
        public string CategoryName;
        public ulong Sub;                // 0 = at the subcategory list
        public string SubName;
        public BuildBuyProduct Product;  // non-null = choosing a room
    }

    public static class Buy
    {
        private static List<BuildBuyProduct> sCatalog;
        private static GameObject sLastBought;
        private static int sLastPrice;
        private static string sLastName;

        // Roof decorations need a roof; spawners, tomb objects and the animal
        // entries are not furniture. Everything else is offered.
        private static readonly string[] kSkipSubcategories = new string[] {
            "RoofDecorations", "Debug", "TombObjects", "FishSpawners", "PlantsAndSeedSpawners",
            "RockGemMetalSpawners", "InsectSpawners", "Horses", "Dogs", "Cats" };

        // Only debug items are left out by category. Pets, vehicles, stage and
        // resort items are ordinary floor objects and belong in the catalog.
        private static readonly uint[] kSkipCategories = new uint[] {
            (uint)BuildBuyProduct.eBuyCategory.kBuyCategoryDebug };

        private const ulong kOtherSub = ulong.MaxValue;
        private const uint kOtherCategory = uint.MaxValue;

        // ------------------------------------------------------------ catalog

        private static List<BuildBuyProduct> Catalog()
        {
            if (sCatalog != null) return sCatalog;
            sCatalog = new List<BuildBuyProduct>();
            List<object> all = null;
            try { all = UserToolUtils.GetProductList(UserToolUtils.BuildBuyProductType.Object); }
            catch (Exception ex) { Bootstrap.Log("catalog read failed: " + ex.Message); }
            if (all == null) return sCatalog;

            int hidden = 0, wall = 0, showFlag = 0, productionFlag = 0, both = 0;
            foreach (object o in all)
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null) continue;
                try
                {
                    uint status = p.StatusFlag;
                    if ((status & 1) != 0) showFlag++;
                    if ((status & 32) != 0) productionFlag++;
                    if ((status & 33) == 33) both++;
                    // The buy catalog's own test with the catalog's own mask:
                    // 32 is eStatusFlag.kFlagProductionProduct. It also admits
                    // challenge-unlocked items not flagged ShowInCatalog.
                    // Passing category flags here, as this first did, compared
                    // the wrong bits and hid 1,397 of 1,597 products.
                    if (!Responder.Instance.BuyModel.GetShowBuyProduct(p, 32u)) { hidden++; continue; }
                    if (p.IsWallObject) wall++;
                    if (string.IsNullOrEmpty(Words.Clean(p.CatalogName))) continue;
                    sCatalog.Add(p);
                }
                catch
                {
                }
            }
            Bootstrap.Log("catalog: " + sCatalog.Count + " buyable of " + all.Count +
                          " (" + hidden + " hidden, " + wall + " of them wall objects); status flags: " +
                          showFlag + " show-in-catalog, " + productionFlag + " production, " + both + " both");
            return sCatalog;
        }

        private static string CategoryWords(string enumName, string prefix)
        {
            string s = enumName.StartsWith(prefix) ? enumName.Substring(prefix.Length) : enumName;
            if (s == "TVs") return "TVs";
            return Words.Spaced(s);
        }

        private static bool SkipSub(string enumName)
        {
            string s = enumName.Replace("kBuySubCategory", "");
            foreach (string skip in kSkipSubcategories) if (s == skip) return true;
            return false;
        }

        private static bool SkipCategory(uint flag)
        {
            foreach (uint skip in kSkipCategories) if (flag == skip) return true;
            return false;
        }

        // -------------------------------------------------------------- levels

        public static List<Item> Items(BuyState state)
        {
            if (state.Product != null) return Rooms(state);
            if (state.Category == 0) return Categories();
            if (state.Sub == 0) return Subcategories(state);
            return Products(state);
        }

        private static List<Item> Categories()
        {
            List<Item> items = new List<Item>();
            if (sLastBought != null && !sLastBought.HasBeenDestroyed)
            {
                Item undo = new Item();
                undo.Kind = "BuyUndo";
                undo.Group = "Buy";
                undo.Text = "Undo last purchase, " + sLastName + ", refund " + Words.Money(sLastPrice);
                items.Add(undo);
            }
            List<BuildBuyProduct> catalog = Catalog();
            foreach (BuildBuyProduct.eBuyCategory cat in Enum.GetValues(typeof(BuildBuyProduct.eBuyCategory)))
            {
                uint flag = (uint)cat;
                if (flag == 0 || (flag & (flag - 1)) != 0) continue;       // single bits only
                if (SkipCategory(flag) || cat == BuildBuyProduct.eBuyCategory.kBuyCategoryDefault) continue;
                int n = 0;
                foreach (BuildBuyProduct p in catalog) if ((p.BuyCategoryFlags & flag) != 0) n++;
                if (n == 0) continue;
                Item item = new Item();
                item.Kind = "BuyCategory";
                item.Group = "Buy";
                item.BuyFlag = flag;
                item.Text = CategoryWords(cat.ToString(), "kBuyCategory") + ", " + n + " items";
                items.Add(item);
            }
            int others = 0;
            foreach (BuildBuyProduct p in catalog) if (InOtherCategory(p)) others++;
            if (others > 0)
            {
                Item other = new Item();
                other.Kind = "BuyCategory";
                other.Group = "Buy";
                other.BuyFlag = kOtherCategory;
                other.Text = "Other, " + others + " items";
                items.Add(other);
            }
            return items;
        }

        private static bool InListedCategory(BuildBuyProduct p, uint flag)
        {
            if (flag == kOtherCategory) return InOtherCategory(p);
            return (p.BuyCategoryFlags & flag) != 0;
        }

        /// <summary>In none of the categories the menu names.</summary>
        private static bool InOtherCategory(BuildBuyProduct p)
        {
            foreach (BuildBuyProduct.eBuyCategory cat in Enum.GetValues(typeof(BuildBuyProduct.eBuyCategory)))
            {
                uint flag = (uint)cat;
                if (flag == 0 || (flag & (flag - 1)) != 0) continue;
                if (SkipCategory(flag) || cat == BuildBuyProduct.eBuyCategory.kBuyCategoryDefault) continue;
                if ((p.BuyCategoryFlags & flag) != 0) return false;
            }
            return true;
        }

        /// <summary>Shown under at least one subcategory the menu names.</summary>
        private static bool InListedSub(BuildBuyProduct p)
        {
            foreach (BuildBuyProduct.eBuySubCategory sub in Enum.GetValues(typeof(BuildBuyProduct.eBuySubCategory)))
            {
                ulong flag = (ulong)sub;
                if (flag == 0 || (flag & (flag - 1)) != 0) continue;
                string name = sub.ToString();
                if (SkipSub(name) || name == "kBuySubCategoryDefault") continue;
                if ((p.BuySubCategoryFlags & flag) != 0) return true;
            }
            return false;
        }

        private static List<Item> Subcategories(BuyState state)
        {
            List<Item> items = new List<Item>();
            List<BuildBuyProduct> catalog = Catalog();
            foreach (BuildBuyProduct.eBuySubCategory sub in Enum.GetValues(typeof(BuildBuyProduct.eBuySubCategory)))
            {
                ulong flag = (ulong)sub;
                if (flag == 0 || (flag & (flag - 1)) != 0) continue;
                string name = sub.ToString();
                if (SkipSub(name) || name == "kBuySubCategoryDefault") continue;
                int n = 0;
                foreach (BuildBuyProduct p in catalog)
                {
                    if (InListedCategory(p, state.Category) && (p.BuySubCategoryFlags & flag) != 0) n++;
                }
                if (n == 0) continue;
                Item item = new Item();
                item.Kind = "BuySub";
                item.Group = state.CategoryName;
                item.BuySubFlag = flag;
                item.Text = CategoryWords(name, "kBuySubCategory") + ", " + n + " items";
                items.Add(item);
            }
            // Anything in this category that no listed subcategory would show.
            int loose = 0;
            foreach (BuildBuyProduct p in catalog)
            {
                if (InListedCategory(p, state.Category) && !InListedSub(p)) loose++;
            }
            if (loose > 0)
            {
                Item other = new Item();
                other.Kind = "BuySub";
                other.Group = state.CategoryName;
                other.BuySubFlag = kOtherSub;
                other.Text = "Other, " + loose + " items";
                items.Add(other);
            }
            return items;
        }

        private static List<Item> Products(BuyState state)
        {
            List<Item> items = new List<Item>();
            foreach (BuildBuyProduct p in Catalog())
            {
                if (!InListedCategory(p, state.Category)) continue;
                if (state.Sub == kOtherSub ? InListedSub(p) : (p.BuySubCategoryFlags & state.Sub) == 0) continue;
                Item item = new Item();
                item.Kind = "BuyProduct";
                item.Group = state.SubName;
                item.Product = p;
                item.Text = Words.Clean(p.CatalogName) + ", " + Words.Money((int)p.Price);
                item.Distance = p.Price;
                items.Add(item);
            }
            items.Sort(delegate(Item a, Item b)
            {
                if (a.Distance != b.Distance) return a.Distance < b.Distance ? -1 : 1;
                return string.Compare(a.Text, b.Text);
            });
            return items;
        }

        /// <summary>The product's catalog description, for Space.</summary>
        public static string Describe(BuildBuyProduct p)
        {
            string d = null;
            try { d = Words.Clean(p.Description); } catch { }
            return string.IsNullOrEmpty(d) ? "No description." : d;
        }

        // --------------------------------------------------------------- rooms

        private static Lot Home()
        {
            Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null) return null;
            try { return sim.LotHome; } catch { return null; }
        }

        private static List<Item> Rooms(BuyState state)
        {
            List<Item> items = new List<Item>();
            Lot lot = Home();
            string what = Words.Clean(state.Product.CatalogName);
            if (lot == null)
            {
                items.Add(Info("Your household has no home lot to place things on", what));
                return items;
            }

            LotDisplayLevelInfo levels = World.LotGetDisplayLevelInfo(lot.LotId);
            bool multi = levels.mMax > levels.mMin;
            for (int level = levels.mMin; level <= levels.mMax; level++)
            {
                int[] rooms = null;
                try { rooms = World.GetInsideRoomsAtLevel(lot.LotId, level, eRoomDefinition.PlacementBlocking); } catch { }
                if (rooms == null) continue;
                foreach (int room in rooms)
                {
                    int tiles = 0;
                    try { tiles = (int)(World.GetInformationAboutRoom(lot.LotId, room).roomData.sizeInTileQuadrants / 4); } catch { }
                    Item item = new Item();
                    item.Kind = "BuyRoom";
                    item.Group = what;
                    item.Product = state.Product;
                    item.RoomId = room;
                    item.RoomLevel = level;
                    item.Text = RoomWords(lot, room) + (tiles > 0 ? ", " + tiles + " tiles" : "") +
                                (multi ? ", " + LevelWords(level) : "");
                    items.Add(item);
                }
            }

            Item outside = new Item();
            outside.Kind = "BuyRoom";
            outside.Group = what;
            outside.Product = state.Product;
            outside.RoomId = -1;
            outside.Text = "Outside, anywhere on the lot";
            items.Add(outside);
            return items;
        }

        /// <summary>
        /// A room has no name in Sims 3, so say what is in it - the two most
        /// valuable named things - which is how a person would point at it.
        /// </summary>
        private static string RoomWords(Lot lot, int room)
        {
            List<GameObject> inside = null;
            try { inside = lot.GetObjectsInRoom<GameObject>(room); } catch { }
            List<GameObject> named = new List<GameObject>();
            if (inside != null)
            {
                foreach (GameObject o in inside)
                {
                    if (o == null || o is Sim) continue;
                    string n = null;
                    try { n = Words.Clean(o.GetLocalizedName()); } catch { }
                    if (!string.IsNullOrEmpty(n) && !n.StartsWith("*")) named.Add(o);
                }
            }
            if (named.Count == 0) return "Empty room";
            named.Sort(delegate(GameObject a, GameObject b)
            {
                int ca = 0, cb = 0;
                try { ca = a.Cost; } catch { }
                try { cb = b.Cost; } catch { }
                return cb.CompareTo(ca);
            });
            List<string> words = new List<string>();
            foreach (GameObject o in named)
            {
                string n = Words.Clean(o.GetLocalizedName());
                if (!words.Contains(n)) words.Add(n);
                if (words.Count == 2) break;
            }
            return "Room with " + string.Join(" and ", words.ToArray());
        }

        private static string LevelWords(int level)
        {
            if (level == 0) return "ground floor";
            if (level == 1) return "upstairs";
            if (level < 0) return "basement";
            return "floor " + (level + 1);
        }

        /// <summary>A point inside the room for the placement search to start from.</summary>
        private static bool StartInRoom(Lot lot, int room, out Vector3 start)
        {
            start = Vector3.Zero;
            List<GameObject> inside = null;
            try { inside = lot.GetObjectsInRoom<GameObject>(room); } catch { }
            int n = 0;
            float x = 0, y = 0, z = 0;
            if (inside != null)
            {
                foreach (GameObject o in inside)
                {
                    try
                    {
                        Vector3 p = o.Position;
                        if (World.GetRoomId(p) != room) continue;   // doors sit on the boundary
                        x += p.x; y += p.y; z += p.z; n++;
                    }
                    catch
                    {
                    }
                }
            }
            if (n > 0)
            {
                start = new Vector3(x / n, y / n, z / n);
                return true;
            }
            // An empty room: start from a door that opens into it.
            try
            {
                foreach (GameObject o in lot.GetObjects<GameObject>())
                {
                    int[] rooms = null;
                    try { rooms = World.GetDoorRooms(o.ObjectId, eRoomDefinition.PlacementBlocking); } catch { }
                    if (rooms == null) continue;
                    foreach (int r in rooms)
                    {
                        if (r == room) { start = o.Position; return true; }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        // ----------------------------------------------------------- placement

        /// <summary>
        /// Put an out-of-world object somewhere the game accepts. Returns how it
        /// was placed, or null if nowhere in the room is valid.
        /// </summary>
        private static string Place(GameObject obj, Lot lot, int room, Vector3 start, bool onWall)
        {
            if (!onWall)
            {
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(start,
                    FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable |
                    (room >= 0 ? FindGoodLocationBooleans.StayInRoom : FindGoodLocationBooleans.None));
                if (room >= 0) fgl.RequiredRoomID = room;
                Vector3 pos, fwd;
                if (GlobalFunctions.FindGoodLocation(obj, fgl, out pos, out fwd) &&
                    World.TestObjectPlacement(obj.ObjectId, TestObjectPlacementBooleans.None, pos, fwd))
                {
                    obj.SetPosition(pos);
                    obj.SetForward(fwd);
                    return "floor search";
                }
            }
            return GridSearch(obj, lot, room < 0 ? 0 : room, start) ? "grid search" : null;
        }

        /// <summary>
        /// Walk the lot grid around the room's middle and take the first spot and
        /// facing the game's own TestObjectPlacement accepts. Works on rotated
        /// lots: the axes come from the grid itself, not from world X and Z.
        /// </summary>
        private static bool GridSearch(GameObject obj, Lot lot, int room, Vector3 start)
        {
            LotLocation origin = LotLocation.Invalid;
            try { World.GetLotLocation(start, ref origin); } catch { return false; }
            if (origin == LotLocation.Invalid) return false;

            Vector3 p0 = Vector3.Zero, px = Vector3.Zero, pz = Vector3.Zero;
            World.GetWorldPosition(lot.LotId, origin, ref p0);
            World.GetWorldPosition(lot.LotId, new LotLocation(origin.mX + 1, origin.mZ, origin.mLevel, origin.mRoom), ref px);
            World.GetWorldPosition(lot.LotId, new LotLocation(origin.mX, origin.mZ + 1, origin.mLevel, origin.mRoom), ref pz);
            Vector3 ax = px - p0, az = pz - p0;
            float step = ax.Length();
            if (step < 0.01f || az.Length() < 0.01f) return false;
            ax = new Vector3(ax.x / step, ax.y / step, ax.z / step);
            float stepZ = az.Length();
            az = new Vector3(az.x / stepZ, az.y / stepZ, az.z / stepZ);
            Vector3[] facings = new Vector3[] { ax, az, new Vector3(-ax.x, -ax.y, -ax.z), new Vector3(-az.x, -az.y, -az.z) };

            // Candidates within about 12 metres, in this room, nearest first.
            int reach = (int)(12f / step) + 1;
            List<Vector3> candidates = new List<Vector3>();
            for (int dx = -reach; dx <= reach; dx++)
            {
                for (int dz = -reach; dz <= reach; dz++)
                {
                    Vector3 corner = Vector3.Zero;
                    World.GetWorldPosition(lot.LotId,
                        new LotLocation(origin.mX + dx, origin.mZ + dz, origin.mLevel, origin.mRoom), ref corner);
                    Vector3 centre = corner + new Vector3((ax.x + az.x) * step * 0.5f, 0f, (ax.z + az.z) * step * 0.5f);
                    foreach (Vector3 c in new Vector3[] { centre, corner })
                    {
                        int r;
                        try { r = World.GetRoomId(c); } catch { continue; }
                        if (r == room) candidates.Add(c);
                    }
                }
            }
            candidates.Sort(delegate(Vector3 a, Vector3 b)
            {
                return (a - start).Length().CompareTo((b - start).Length());
            });

            int tests = 0;
            foreach (Vector3 c in candidates)
            {
                foreach (Vector3 f in facings)
                {
                    if (++tests > 4000) return false;
                    bool ok = false;
                    try { ok = World.TestObjectPlacement(obj.ObjectId, TestObjectPlacementBooleans.None, c, f); } catch { }
                    if (!ok) continue;
                    obj.SetPosition(c);
                    obj.SetForward(f);
                    Bootstrap.Log("grid search: valid after " + tests + " tests of " + (candidates.Count * 4));
                    return true;
                }
            }
            Bootstrap.Log("grid search: nothing valid in " + tests + " tests");
            return false;
        }

        // ------------------------------------------------------------ purchase

        /// <summary>
        /// Buy and place. Runs as a simulator task: creating and moving objects
        /// belongs on the simulation, not inside a key press.
        /// </summary>
        public static void Purchase(BuildBuyProduct product, int room, int level)
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                DoPurchase(product, room, level);
            }));
        }

        private static void DoPurchase(BuildBuyProduct product, int room, int level)
        {
            string name = Words.Clean(product.CatalogName);
            try
            {
                Sim sim = Who.Active();
                Lot lot = Home();
                Household household = sim == null ? null : sim.Household;
                if (lot == null || household == null)
                {
                    Bootstrap.Say("There is no home lot to place that on.");
                    return;
                }

                int price = (int)product.Price;
                bool free = false;
                try { free = Responder.Instance.BuyModel.NoCharge(); } catch { }
                if (!free && household.FamilyFunds < price)
                {
                    Bootstrap.Say("Not enough money for " + name + ". It costs " + Words.Money(price) +
                                  " and you have " + Words.Money(household.FamilyFunds) + ".");
                    return;
                }

                bool onWall = false;
                try { onWall = product.IsWallObject; } catch { }

                Vector3 start;
                string where;
                if (room >= 0)
                {
                    if (!StartInRoom(lot, room, out start))
                    {
                        Bootstrap.Say("Could not find a way into that room.");
                        return;
                    }
                    where = (onWall ? "on a wall in the " : "in the ") + RoomWords(lot, room).ToLower();
                }
                else
                {
                    start = lot.Position;
                    where = onWall ? "on an outside wall" : "outside";
                }

                GameObject obj = GlobalFunctions.CreateObject(product.ProductResourceKey,
                    Vector3.OutOfWorld, 0, Vector3.UnitZ) as GameObject;
                if (obj == null)
                {
                    Bootstrap.Log("buy: could not create " + name);
                    Bootstrap.Say("Could not create " + name + ".");
                    return;
                }

                string how = Place(obj, lot, room, start, onWall);
                if (how == null)
                {
                    try { obj.Destroy(); } catch { }
                    Bootstrap.Log("buy: no valid spot for " + name + " in room " + room + (onWall ? " (wall item)" : ""));
                    Bootstrap.Say("No space for " + name + " there. Nothing was charged.");
                    return;
                }
                Bootstrap.Log("buy: " + name + " placed by " + how);

                // Buy mode's own bookkeeping, in buy mode's own order.
                obj.SetFlags(GameObject.FlagField.JustPurchased, true);
                try
                {
                    FieldInfo f = typeof(GameObject).GetField("sNewPurchases",
                        BindingFlags.NonPublic | BindingFlags.Static);
                    if (f != null)
                    {
                        List<GameObject> list = f.GetValue(null) as List<GameObject>;
                        if (list == null) { list = new List<GameObject>(); f.SetValue(null, list); }
                        list.Add(obj);
                    }
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("new purchase list unavailable: " + ex.Message);
                }
                if (!free) household.ModifyFamilyFunds(-price);
                try { GameObject.DepreciateNewPurchasesAndSendBoughtEvent(); }
                catch (Exception ex) { Bootstrap.Log("bought event failed: " + ex.Message); }

                sLastBought = obj;
                sLastPrice = free ? 0 : price;
                sLastName = name;

                Vector3 at = obj.Position;
                Bootstrap.Log("buy: placed " + name + " at " + at.x + "," + at.y + "," + at.z +
                              " room " + World.GetRoomId(at) + " (wanted " + room + "), charged " + sLastPrice);
                Bootstrap.Say(name + " placed " + where + ". " +
                              (free ? "" : Words.Money(price) + " spent, " + Words.Money(household.FamilyFunds) + " left."));
            }
            catch (Exception ex)
            {
                Bootstrap.Log("buy failed: " + ex);
                Bootstrap.Say("Could not buy " + name + ".");
            }
        }

        /// <summary>Take back the last purchase and refund it in full.</summary>
        public static void UndoLast()
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try
                {
                    if (sLastBought == null || sLastBought.HasBeenDestroyed)
                    {
                        Bootstrap.Say("Nothing to undo.");
                        return;
                    }
                    Sim sim = Who.Active();
                    string name = sLastName;
                    sLastBought.Destroy();
                    if (sim != null && sim.Household != null && sLastPrice > 0)
                    {
                        sim.Household.ModifyFamilyFunds(sLastPrice);
                    }
                    Bootstrap.Log("buy: undid " + name + ", refunded " + sLastPrice);
                    Bootstrap.Say(name + " removed. " + Words.Money(sLastPrice) + " refunded.");
                    sLastBought = null;
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("undo failed: " + ex.Message);
                    Bootstrap.Say("Could not undo that.");
                }
            }));
        }

        private static Item Info(string text, string group)
        {
            Item item = new Item();
            item.Kind = "Info";
            item.Text = text;
            item.Group = group;
            return item;
        }
    }
}
