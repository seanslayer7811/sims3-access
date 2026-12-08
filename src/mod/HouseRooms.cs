// "Rooms of the house and what is in them" (Sims 4 Access Plus's Alt+R), in
// the accessibility menu: each room of the home lot by floor, named by its
// label (Ctrl+Alt+J) or by what is in it; Enter on a room lists its things,
// and Enter on a thing opens what you can do with it, as in the scanner.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Sims3Access
{
    public static class HouseRooms
    {
        private static Lot TheLot()
        {
            Sim sim = Who.Active();
            Lot lot = null;
            try { lot = sim == null ? null : sim.LotCurrent; } catch { }
            if (lot == null || lot.IsWorldLot) { try { lot = sim == null ? null : sim.LotHome; } catch { } }
            return lot;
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

        public static List<Item> Rooms()
        {
            List<Item> items = new List<Item>();
            Lot lot = TheLot();
            if (lot == null) { items.Add(Make("Rooms", "No lot here", "none")); return items; }
            LotDisplayLevelInfo levels;
            try { levels = World.LotGetDisplayLevelInfo(lot.LotId); }
            catch { items.Add(Make("Rooms", "Could not read the rooms", "none")); return items; }
            for (int level = levels.mMin; level <= levels.mMax; level++)
            {
                int[] rooms = null;
                try { rooms = World.GetInsideRoomsAtLevel(lot.LotId, level, eRoomDefinition.PlacementBlocking); } catch { }
                if (rooms == null) continue;
                foreach (int room in rooms)
                {
                    int count = Things(lot, room).Count;
                    items.Add(Make(Buy.FloorName(lot, level),
                        Buy.DescribeRoom(lot, room) + ", " + Buy.FloorName(lot, level).ToLower() + ", " +
                        count + (count == 1 ? " thing" : " things"),
                        "open:" + Hub.RoomsLevel + ":" + room));
                }
            }
            items.Add(Make("Outside", "Outside, on the lot", "open:" + Hub.RoomsLevel + ":0"));
            return items;
        }

        public static List<Item> Contents(int room)
        {
            List<Item> items = new List<Item>();
            Lot lot = TheLot();
            if (lot == null) { items.Add(Make("Room", "No lot here", "none")); return items; }
            string group = room == 0 ? "Outside" : Buy.DescribeRoom(lot, room);
            Dictionary<string, int> seen = new Dictionary<string, int>();
            foreach (GameObject o in Things(lot, room))
            {
                string name = Words.Clean(o.GetLocalizedName());
                int n;
                seen[name] = n = seen.ContainsKey(name) ? seen[name] + 1 : 1;
                Item item = new Item();
                item.Kind = "ScanTarget";      // Enter opens its actions, as in the scanner
                item.Obj = o;
                item.Group = group;
                item.Text = (n > 1 ? name + " " + n : name) + ScanScreen.StateWords(o);
                items.Add(item);
            }
            if (items.Count == 0) items.Add(Make(group, "Nothing here", "none"));
            return items;
        }

        private static List<GameObject> Things(Lot lot, int room)
        {
            List<GameObject> found = new List<GameObject>();
            GameObject[] all = null;
            try { all = lot.GetObjects<GameObject>(); } catch { }
            if (all == null) return found;
            foreach (GameObject o in all)
            {
                if (o == null || o is Sim || o is Door) continue;
                int r = 0;
                try { r = o.RoomId; } catch { continue; }
                if (r != room) continue;
                string name = null;
                try { name = Words.Clean(o.GetLocalizedName()); } catch { }
                if (string.IsNullOrEmpty(name) || name.StartsWith("*")) continue;
                try { if (o.GetType().Name.Contains("Window")) continue; } catch { }
                found.Add(o);
            }
            found.Sort(delegate(GameObject a, GameObject b)
            {
                return string.Compare(Words.Clean(a.GetLocalizedName()), Words.Clean(b.GetLocalizedName()));
            });
            return found;
        }
    }
}
