// Hair, clothing and the rest of the picture catalogues, read as words.
//
// These are the screens that defeated every UI-reading approach, and it is
// worth being clear about why. A catalogue cell is a thumbnail: a Button with
// an image drawable and nothing else. Walking the tree produced this -
//
//     Button id=35
//     Button id=35
//
// - so the best the reader could do was number them, "Freckles 1, Freckles 2",
// which is navigable and tells you nothing about what you are choosing.
//
// The parts themselves are data. Responder.Instance.CASModel.GetVisibleCASParts
// returns the CASParts available for a body type, and CASUtils.PartDataGetName
// turns a part into the name the game itself would show. So the catalogue can
// be a plain named list, and the player hears "Long Wavy" instead of "Hair 7".
//
// Applying a part still goes through the catalogue grid: the grid's own click
// handler does the work of dressing the Sim, and it takes the CASPart as its
// tag - so we hand it the part the player picked. Reusing the game's own path
// is safer than reimplementing what it does to a Sim.
using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Sims3Access
{
    public class CatalogScreen : IScreen
    {
        public string Name { get { return "Choose"; } }

        /// <summary>The body part this catalogue is showing, None if no catalogue is.</summary>
        private static BodyTypes sShowing = BodyTypes.None;

        private static ICASModel Model()
        {
            try { return Responder.Instance.CASModel; }
            catch { return null; }
        }

        /// <summary>
        /// A catalogue is open when CAS is up and one of the part panels is on
        /// screen. Checked by window class, because those are facts about what
        /// the player can see.
        /// </summary>
        public bool Applies()
        {
            if (Model() == null) return false;
            if (!MenuReader.ScreenHasWindow("CASPuck")) return false;
            return Which() != BodyTypes.None;
        }

        /// <summary>Which catalogue, judged by the panel that is showing.</summary>
        private static BodyTypes Which()
        {
            if (MenuReader.ScreenHasWindow("CASHair")) return BodyTypes.Hair;
            if (MenuReader.ScreenHasWindow("CASClothing")) return BodyTypes.UpperBody;
            if (MenuReader.ScreenHasWindow("CASFullBody")) return BodyTypes.FullBody;
            return BodyTypes.None;
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            ICASModel m = Model();
            if (m == null) return items;

            BodyTypes body = Which();
            sShowing = body;
            if (body == BodyTypes.None) return items;

            // What is being worn now, so the player knows where they stand
            // before hearing a hundred alternatives.
            CASPart worn = default(CASPart);
            bool haveWorn = false;
            try
            {
                List<CASPart> wornParts = m.GetWornParts(body);
                if (wornParts != null && wornParts.Count > 0)
                {
                    worn = wornParts[0];
                    haveWorn = true;
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("worn part lookup failed: " + ex.Message);
            }

            if (haveWorn)
            {
                string now = PartName(worn);
                Info(items, "Currently wearing " +
                     (string.IsNullOrEmpty(now) ? "something unnamed" : now),
                     "Now");
            }

            try
            {
                ArrayList parts = m.GetVisibleCASParts(body);
                if (parts == null) return items;

                int unnamed = 0;
                foreach (object o in parts)
                {
                    if (!(o is CASPart)) continue;
                    CASPart part = (CASPart)o;

                    string name = PartName(part);
                    if (string.IsNullOrEmpty(name))
                    {
                        // Still better than "Button id=35": number it within
                        // this catalogue so it can be found again.
                        unnamed++;
                        name = "Unnamed style " + unnamed;
                    }
                    if (haveWorn && SameKey(part, worn)) name += ", currently worn";

                    Item item = new Item();
                    item.Text = name;
                    item.Kind = "CasPart";
                    item.Group = GroupName(body);
                    item.Part = part;
                    items.Add(item);
                    if (items.Count > 250) break;
                }
                Bootstrap.Log("catalogue " + body + ": " + items.Count +
                              " entries, " + unnamed + " unnamed");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("catalogue listing failed: " + ex.Message);
            }
            return items;
        }

        private static bool SameKey(CASPart a, CASPart b)
        {
            try { return a.Key == b.Key; }
            catch { return false; }
        }

        /// <summary>The name the game itself would show for this part.</summary>
        public static string PartName(CASPart part)
        {
            try
            {
                if (part.Key == ResourceKey.kInvalidResourceKey) return null;
                return Words.Clean(CASUtils.PartDataGetName(part.Key));
            }
            catch
            {
                return null;
            }
        }

        private static string GroupName(BodyTypes body)
        {
            switch (body)
            {
                case BodyTypes.Hair: return "Hairstyles";
                case BodyTypes.UpperBody: return "Tops";
                case BodyTypes.LowerBody: return "Bottoms";
                case BodyTypes.Shoes: return "Shoes";
                case BodyTypes.FullBody: return "Outfits";
                default: return "Styles";
            }
        }

        private static void Info(List<Item> items, string text, string group)
        {
            Item item = new Item();
            item.Text = text;
            item.Kind = "Info";
            item.Group = group;
            items.Add(item);
        }
    }
}
