// Shops with a cart: grocery store, bookstore, anything built on
// ShoppingController.
//
// Left and right set how many of an item you want; Enter makes the cart match
// that number; the dialog's own Buy Items button (kept as an action) finalises
// the order. Changing the cart goes through the controller's own code: its
// private AddItem(item, quantity) - which merges into an existing cart row or
// creates one, and enforces the store's limits - and its private
// OnCartItemDoubleClicked, which is how the game removes one of something and
// deletes the row at zero.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;

namespace Sims3Access
{
    public class ShopScreen : IScreen
    {
        public string Name { get { return "Shop"; } }

        private const BindingFlags kPrivate = BindingFlags.NonPublic | BindingFlags.Instance;

        public static ShoppingController Controller()
        {
            try
            {
                PropertyInfo p = typeof(ShoppingController).GetProperty("Instance",
                    BindingFlags.NonPublic | BindingFlags.Static);
                return p == null ? null : p.GetValue(null, null) as ShoppingController;
            }
            catch
            {
                return null;
            }
        }

        public static bool IsOpen()
        {
            ShoppingController c = Controller();
            if (c == null) return false;
            try { return c.Visible; } catch { return false; }
        }

        public bool Applies() { return IsOpen(); }

        private static TableContainer Table(ShoppingController c, string field)
        {
            try
            {
                FieldInfo f = typeof(ShoppingController).GetField(field, kPrivate);
                return f == null ? null : f.GetValue(c) as TableContainer;
            }
            catch
            {
                return null;
            }
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            ShoppingController c = Controller();
            if (c == null) return items;
            TableContainer store = Table(c, "mStoreTable");
            TableContainer cart = Table(c, "mShoppingCartTable");

            int cartTotal = 0;
            List<Item> inCart = new List<Item>();
            if (cart != null)
            {
                for (int r = 0; r < cart.NumberRows; r++)
                {
                    TableRow row = cart.GetRow(r);
                    ShoppingRowController line = row == null ? null : row.RowController as ShoppingRowController;
                    if (line == null || line.ShopItem == null) continue;
                    int qty = 0, total = 0;
                    try { qty = line.Quantity; } catch { }
                    try { total = line.Total; } catch { }
                    cartTotal += total;
                    Item item = ShopItem(line.ShopItem, "Cart", qty);
                    item.Text = ItemName(line.ShopItem) + ", " + qty + ", " + Words.Money(total);
                    inCart.Add(item);
                }
            }

            if (store != null)
            {
                for (int r = 0; r < store.NumberRows; r++)
                {
                    TableRow row = store.GetRow(r);
                    ShopInventoryRowController line = row == null ? null : row.RowController as ShopInventoryRowController;
                    if (line == null || line.ShopItem == null) continue;
                    int have = InCart(c, line.ShopItem);
                    Item item = ShopItem(line.ShopItem, "Store", have);
                    item.Text = ItemName(line.ShopItem) + ", " + Words.Money(line.ShopItem.ActualPrice) +
                                (have > 0 ? ", " + have + " in cart" : "");
                    bool disabled = false;
                    try { disabled = line.Disabled; } catch { }
                    if (disabled) item.Text += ", unavailable";
                    items.Add(item);
                }
            }

            Item summary = new Item();
            summary.Kind = "Info";
            summary.Group = "Cart";
            summary.Text = inCart.Count == 0 ? "Cart is empty"
                         : "Cart total, " + Words.Money(cartTotal) + ". Buy Items is in the actions";
            items.Add(summary);
            items.AddRange(inCart);
            Bootstrap.Log("shop: " + (store == null ? 0 : store.NumberRows) + " store rows, " + inCart.Count + " in cart");
            return items;
        }

        private static Item ShopItem(IShopItem shopItem, string group, int inCart)
        {
            Item item = new Item();
            item.Kind = "ShopItem";
            item.ShopItem = shopItem;
            item.ShopPending = inCart;
            item.Group = group;
            return item;
        }

        private static string ItemName(IShopItem item)
        {
            string name = null;
            try { name = Words.Clean(item.DisplayName); } catch { }
            return string.IsNullOrEmpty(name) ? "Item" : name;
        }

        private static bool Same(IShopItem a, IShopItem b)
        {
            try
            {
                return a.StoreUIItemID + a.ActualPrice == b.StoreUIItemID + b.ActualPrice;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>How many of this item are in the cart - matched the way AddItem matches.</summary>
        private static int InCart(ShoppingController c, IShopItem item)
        {
            TableRow row = CartRow(c, item);
            ShoppingRowController line = row == null ? null : row.RowController as ShoppingRowController;
            if (line == null) return 0;
            try { return line.Quantity; } catch { return 0; }
        }

        private static TableRow CartRow(ShoppingController c, IShopItem item)
        {
            TableContainer cart = Table(c, "mShoppingCartTable");
            if (cart == null) return null;
            for (int r = 0; r < cart.NumberRows; r++)
            {
                TableRow row = cart.GetRow(r);
                ShoppingRowController line = row == null ? null : row.RowController as ShoppingRowController;
                if (line != null && line.ShopItem != null && Same(line.ShopItem, item)) return row;
            }
            return null;
        }

        /// <summary>Left and right: change how many you want, without touching the cart yet.</summary>
        public static void Adjust(Item item, int direction)
        {
            ShoppingController c = Controller();
            int max = 99;
            try { if (ShoppingController.kMaxIndividualBuyCount > 0) max = ShoppingController.kMaxIndividualBuyCount; } catch { }
            int now = item.ShopPending + direction;
            if (now < 0) now = 0;
            if (now > max) now = max;
            item.ShopPending = now;
            int have = c == null ? 0 : InCart(c, item.ShopItem);
            string said = ItemName(item.ShopItem) + ", " + now;
            if (now == have) said += have > 0 ? ", same as the cart" : "";
            else said += ". Enter to put " + now + " in the cart";
            Bootstrap.Say(said);
        }

        /// <summary>Enter: make the cart hold exactly the chosen number.</summary>
        public static void Commit(Item item)
        {
            ShoppingController c = Controller();
            if (c == null) return;
            int have = InCart(c, item.ShopItem);
            int want = item.ShopPending;
            try
            {
                if (want > have)
                {
                    MethodInfo add = typeof(ShoppingController).GetMethod("AddItem", kPrivate, null,
                        new Type[] { typeof(IShopItem), typeof(int) }, null);
                    add.Invoke(c, new object[] { item.ShopItem, want - have });
                }
                else if (want < have)
                {
                    MethodInfo remove = typeof(ShoppingController).GetMethod("OnCartItemDoubleClicked", kPrivate);
                    TableContainer cart = Table(c, "mShoppingCartTable");
                    for (int i = have; i > want; i--)
                    {
                        TableRow row = CartRow(c, item.ShopItem);
                        if (row == null) break;
                        remove.Invoke(c, new object[] { cart, row });
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("cart change failed: " + ex);
                Bootstrap.Say("Could not change the cart.");
                return;
            }

            int now = InCart(c, item.ShopItem);
            item.ShopPending = now;
            Bootstrap.Log("cart: " + ItemName(item.ShopItem) + " " + have + " -> " + now + " (wanted " + want + ")");
            if (now != want && want > have)
                Bootstrap.Say(ItemName(item.ShopItem) + ", " + now + " in the cart. The store would not take more.");
            else
                Bootstrap.Say(ItemName(item.ShopItem) + ", " + now + " in the cart.");
        }
    }
}
