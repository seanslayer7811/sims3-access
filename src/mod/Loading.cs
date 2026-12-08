// The loading screen: say it is loading, and get out of the way.
//
// Two things went wrong while a town loaded. The login prompt the player had
// just answered lingered as the modal window with its buttons disabled, so the
// mod kept offering "Return to Menu and Log In" - pressing it did nothing, and
// the player could not tell the game was loading at all. Then the loading
// screen itself read as forty "unlabelled button, unavailable": it is a
// find-the-hidden-object mini-game whose objects are image buttons, a sighted
// pastime with nothing to do with getting into the game.
//
// LoadingScreenController knows when it is up, and its own captions name the
// town ("Welcome to Appaloosa Plains") or the household being loaded, and carry
// the game tips. That is the whole menu while it lasts.
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;

namespace Sims3Access
{
    public static class Loading
    {
        // Window id from LoadingScreenController.Init.
        private const uint kWelcomeText = 116085280u;

        /// <summary>
        /// Up for as long as its layout exists - NOT IsActiveAndNotShuttingDown,
        /// which turns false the moment the game asks it to go and leaves the
        /// screen (and its 33 mini-game buttons) up for seconds more.
        /// </summary>
        public static bool Active()
        {
            try { return LoadingScreenController.IsLayoutLoaded(); }
            catch { return false; }
        }

        /// <summary>
        /// What is loading, from the controller's own record of it: the town
        /// for a new game, the save for a saved game, the destination when
        /// travelling. (The on-screen welcome caption is not set on every
        /// layout, so it is only the fallback.) No percentage: the game's bar
        /// is a timer that creeps towards full, not real progress.
        /// </summary>
        public static string Describe()
        {
            string what = null;
            try
            {
                string travel = Static("sTravelWorldName") as string;
                bool home = true.Equals(Static("sbTravellingHome"));
                Sims3.UI.GameEntry.WorldFileMetadata world =
                    Static("sWorldFileMetadata") as Sims3.UI.GameEntry.WorldFileMetadata;
                Sims3.UI.GameEntry.SaveGameMetadata save =
                    Static("sSaveGameMetadata") as Sims3.UI.GameEntry.SaveGameMetadata;
                if (home) what = "Travelling home";
                else if (!string.IsNullOrEmpty(travel)) what = "Travelling to " + Words.Clean(travel);
                else if (true.Equals(Static("sbLoadingSaveGame")) && save != null)
                {
                    what = "Loading " + Words.Clean(save.mCaption);
                    string household = Words.Clean(save.mHouseholdName);
                    if (!string.IsNullOrEmpty(household)) what += ", " + household + " household";
                }
                else if (world != null) what = "Starting a new game in " + Words.Clean(world.mCaption);
            }
            catch
            {
            }
            if (string.IsNullOrEmpty(what))
            {
                LoadingScreenController screen = Instance();
                if (screen != null) what = Caption(screen, kWelcomeText);
            }
            if (string.IsNullOrEmpty(what)) what = "Loading";
            return what + ", please wait";
        }

        private static object Static(string field)
        {
            FieldInfo f = typeof(LoadingScreenController).GetField(field,
                BindingFlags.NonPublic | BindingFlags.Static);
            return f == null ? null : f.GetValue(null);
        }

        /// <summary>The current game tip, if the screen is showing one.</summary>
        public static string Tip()
        {
            LoadingScreenController screen = Instance();
            if (screen == null) return null;
            try
            {
                FieldInfo f = typeof(LoadingScreenController).GetField("mTipText",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Text tip = f == null ? null : f.GetValue(screen) as Text;
                return tip == null ? null : Words.Clean(tip.Caption);
            }
            catch
            {
                return null;
            }
        }

        public static List<Item> Items()
        {
            List<Item> items = new List<Item>();
            Item status = new Item();
            status.Kind = "Info";
            status.Text = Describe();
            items.Add(status);
            string tip = Tip();
            if (!string.IsNullOrEmpty(tip))
            {
                Item t = new Item();
                t.Kind = "Info";
                t.Text = "Tip: " + tip;
                items.Add(t);
            }
            return items;
        }

        private static LoadingScreenController Instance()
        {
            try { return LoadingScreenController.Instance; }
            catch { return null; }
        }

        private static string Caption(WindowBase root, uint id)
        {
            try
            {
                WindowBase w = root.GetChildByID(id, true);
                if (w == null || !w.Visible) return null;
                return Words.Clean(w.Caption);
            }
            catch
            {
                return null;
            }
        }
    }
}
