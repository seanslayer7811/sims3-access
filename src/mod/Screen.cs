// Screens: where the menus come from.
//
// THE RULE, and the reason this file exists.
//
// Read the game's DATA, not its screen, for anything that is content - lots,
// traits, skills, careers, relationships, needs, catalogue items. Data carries
// real names, real numbers and real relationships between things, so the menu we
// build from it can say "Bookworm, mental trait" or "320 Sim Lane, empty, 16,500
// simoleons". The screen carries pictures, icon buttons with no text, and
// tooltips that are missing more often than not - which is how we ended up
// offering the player "unlabelled button 0" and "Hairstyles can be set per
// individual outfit category or for all categories" as things to press.
//
// A menu that is technically navigable but says nothing a person understands is
// not accessible. It only looks accessible from the outside.
//
// THE ONE EXCEPTION: dialogs. "Do you wish to save your town before exiting?"
// exists only as a window with three buttons; there is no data model behind it
// to read, and there never will be. Chrome stays UI-driven, and it works well.
//
// So each screen the player can be on gets a provider that knows how to build a
// good menu for it, and the generic UI reader remains the fallback for dialogs
// and for anything nobody has written a provider for yet.
using System;
using System.Collections.Generic;

namespace Sims3Access
{
    /// <summary>One screen's worth of menu, built however suits that screen.</summary>
    public interface IScreen
    {
        /// <summary>What to call this screen out loud.</summary>
        string Name { get; }

        /// <summary>Is the player on this screen right now?</summary>
        bool Applies();

        /// <summary>The menu, in the order it should be read.</summary>
        List<Item> Build();
    }

    /// <summary>
    /// Picks the provider for whatever is on screen. Order matters: the first
    /// one that claims the screen wins, so specific providers are registered
    /// ahead of the generic reader.
    /// </summary>
    public static class Screens
    {
        private static List<IScreen> sProviders;
        private static string sLastEmpty;

        public static void Register(IScreen screen)
        {
            if (sProviders == null) sProviders = new List<IScreen>();
            sProviders.Add(screen);
        }

        /// <summary>
        /// The first provider that claims the screen AND produces something.
        ///
        /// Claiming alone is not enough, and that distinction cost a whole
        /// screen: the pie-menu window exists permanently and is visible even
        /// when empty, so the pie menu provider claimed every screen in the
        /// game, built nothing, and the lot list never got a turn. A provider
        /// that returns no items has not really recognised the screen, whatever
        /// its Applies said.
        /// </summary>
        public static IScreen Build(out List<Item> items)
        {
            items = null;
            if (sProviders == null) return null;
            for (int i = 0; i < sProviders.Count; i++)
            {
                IScreen screen = sProviders[i];
                try
                {
                    if (!screen.Applies()) continue;
                    List<Item> built = screen.Build();
                    if (built == null || built.Count == 0)
                    {
                        // Once per change, not per re-read: the pie menu claims
                        // every screen, so this line used to fill the log.
                        if (sLastEmpty != screen.Name)
                        {
                            sLastEmpty = screen.Name;
                            Bootstrap.Log("screen " + screen.Name +
                                          " claimed but built nothing; trying next");
                        }
                        continue;
                    }
                    items = built;
                    return screen;
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("screen " + screen.Name + " failed: " + ex.Message);
                }
            }
            return null;
        }
    }
}
