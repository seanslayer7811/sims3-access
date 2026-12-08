// The map destination picker: "choose a lot on the map".
//
// MapTagPickerDialog (moving house, vacation homes, the harbour, buying real
// estate) shows its candidates only as icons on the 3D map, so there is nothing
// to read. The candidates are a private list on the dialog; choosing one is the
// dialog's private OnMapTagSelect, which fills in the name, address and price
// panel and enables Confirm - exactly what clicking an icon does. The dialog's
// own Confirm and Cancel buttons are kept as actions by the reader's merge.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;

namespace Sims3Access
{
    public class MapPickerScreen : IScreen
    {
        // What the picker is for, worked out from its choices: the houseboat's
        // Change Port lists harbour ports, which read as just "Choose a place".
        private static string sName = "Choose a place";

        public string Name { get { return sName; } }

        public bool Applies()
        {
            try { return MapTagPickerDialog.Instance != null; }
            catch { return false; }
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            MapTagPickerDialog dialog = null;
            try { dialog = MapTagPickerDialog.Instance; } catch { }
            if (dialog == null) return items;

            List<IMapTagPickerInfo> places = null;
            try
            {
                FieldInfo f = typeof(MapTagPickerDialog).GetField("mMapTagPickerInfos",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                places = f == null ? null : f.GetValue(dialog) as List<IMapTagPickerInfo>;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("map picker list unreadable: " + ex.Message);
            }
            if (places == null) return items;

            foreach (IMapTagPickerInfo place in places)
            {
                if (place == null) continue;
                string name = null, address = null;
                int cost = 0;
                try { name = Words.Clean(place.LotName); } catch { }
                try { address = Words.Clean(place.LotAddress); } catch { }
                try { cost = place.Cost; } catch { }
                if (string.IsNullOrEmpty(name)) name = address;
                if (string.IsNullOrEmpty(name)) name = "Unnamed place";

                // "Pretty Port, Pretty Port, Isla Paradiso": the address often
                // starts with the name already - say it once.
                string text = name;
                if (!string.IsNullOrEmpty(address) && address != name)
                {
                    if (address.StartsWith(name, StringComparison.OrdinalIgnoreCase)) text = address;
                    else text += ", " + address;
                }
                if (cost > 0) text += ", " + Words.Money(cost);
                try
                {
                    string type = place.TagType.ToString();
                    if (type.StartsWith("Unavailable")) text += ", unavailable";
                }
                catch
                {
                }

                Item item = new Item();
                item.Kind = "MapPick";
                item.MapPick = place;
                item.Group = "Places";
                item.Text = text;
                items.Add(item);
            }
            int ports = 0;
            foreach (Item it in items) if (it.Text.IndexOf("Port", StringComparison.Ordinal) >= 0) ports++;
            sName = items.Count > 0 && ports * 2 > items.Count
                ? "Choose a port for your houseboat. Cancel, among the actions at the end, keeps it where it is"
                : "Choose a place";
            Bootstrap.Log("map picker: " + items.Count + " places" + (ports * 2 > items.Count ? " (ports)" : ""));
            return items;
        }

        /// <summary>Choose a place, as clicking its map icon would.</summary>
        public static void Choose(Item item)
        {
            try
            {
                MapTagPickerDialog dialog = MapTagPickerDialog.Instance;
                if (dialog == null) return;
                MethodInfo select = typeof(MapTagPickerDialog).GetMethod("OnMapTagSelect",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (select == null)
                {
                    Bootstrap.Log("OnMapTagSelect not found");
                    Bootstrap.Say("Could not choose that place.");
                    return;
                }
                select.Invoke(dialog, new object[] { item.MapPick });
                Bootstrap.Log("map picker chose: " + item.Text);
                Bootstrap.Say(item.Text + ", chosen. Enter on Confirm, next, goes there.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("map picker choose failed: " + ex.Message);
                Bootstrap.Say("Could not choose that place.");
            }
        }
    }
}
