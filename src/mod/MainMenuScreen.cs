// The main menu, built from the game's own lists of saves and towns.
//
// Read as a window tree the main menu was barely usable: the saved games are a
// grid of thumbnails with no text, the town picker is a drop-down whose rows
// and arrows are unlabelled, and the Play button is an icon ("unlabelled button
// 2"). Choosing a town and starting it took guesswork.
//
// MainMenu keeps everything a sighted player sees as data in private fields:
// mSaveGameList (save name, household, date, whether it can load) and
// mWorldFileList (town name, description, lot count). This provider lists both,
// and Enter does exactly what the game does: select the save or town the way
// its own click handlers do (mSaveItem / UpdateActiveWorld, then
// RefreshInfoPane), then press the real Play button, so the login prompt, disc
// checks and loading all run through the game's own code.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Sims3Access
{
    public class MainMenuScreen : IScreen
    {
        private const BindingFlags kPrivate = BindingFlags.NonPublic | BindingFlags.Instance;

        public string Name
        {
            get { return sOptionsFor != null ? "Main menu" : "Main menu. Enter on a save to play, copy or delete it"; }
        }

        // The MainMenu the last Build found, for KeepAction during the merge.
        private static MainMenu sBuilt;

        // When Play was last pressed: a second Enter before the game reacts
        // must not start a second load (the new-game Play has no guard).
        private static DateTime sPressedAt = DateTime.MinValue;

        private static MainMenu Menu()
        {
            return MenuReader.FindWindow("MainMenu") as MainMenu;
        }

        public bool Applies()
        {
            return Menu() != null;
        }

        // ------------------------------------------------------ save options
        // Enter on a save opens what you can do with it - Play, Copy, Delete,
        // Back - instead of loading at once. Sims 3's main menu has no edit for
        // a save; the town is edited in game with Edit Town.
        private static Item sOptionsFor;

        public static bool ChoosingOption { get { return sOptionsFor != null; } }

        public static void OpenOptions(Item save)
        {
            if (save == null || save.Save == null) return;
            sOptionsFor = save;
            MainMenu menu = Menu();
            if (menu != null && save.Save.mErrorFlags == 0) SelectSave(menu, save.Save);
        }

        /// <summary>Escape on the options: back to the saves. True if they were open.</summary>
        public static bool CloseOptions()
        {
            sConfirmDelete = false;
            if (sOptionsFor == null) return false;
            sOptionsFor = null;
            return true;
        }

        public static Item OptionsSave { get { return sOptionsFor; } }

        private static bool sConfirmDelete;

        /// <summary>Delete chosen: ask first, with No as the first answer.</summary>
        public static void AskDelete() { sConfirmDelete = true; }
        public static void CancelDelete() { sConfirmDelete = false; }
        public static bool ConfirmingDelete { get { return sConfirmDelete && sOptionsFor != null; } }

        private static List<Item> OptionItems(Item save)
        {
            List<Item> items = new List<Item>();
            string name = FirstPart(save.Text);
            string g = name;
            if (sConfirmDelete)
            {
                items.Add(Option(g, "No, keep " + name, "deleteno", save));
                items.Add(Option(g, "Yes, delete " + name + " for good. This cannot be undone", "deleteyes", save));
                return items;
            }
            bool loadable = save.Save.mErrorFlags == 0;
            items.Add(Option(g, loadable ? "Play " + name : "Play, not possible: " + WhyNot(save.Save), "play", save));
            items.Add(Option(g, "Copy " + name + " as a new save. You type its name", "copy", save));
            items.Add(Option(g, "Delete " + name, "delete", save));
            items.Add(Option(g, "Back to the saved games", "back", save));
            Item about = new Item();
            about.Kind = "Info";
            about.Group = g;
            about.Text = save.Text;
            items.Add(about);
            return items;
        }

        private static Item Option(string group, string text, string command, Item save)
        {
            Item item = new Item();
            item.Kind = "MainMenuSaveOption";
            item.Group = group;
            item.Text = text;
            item.Command = command;
            item.Save = save.Save;
            return item;
        }

        /// <summary>The game's Copy or Delete button, with this save selected in the game.</summary>
        public static Button SaveButton(Item option, string which)
        {
            MainMenu menu = Menu();
            if (menu == null || option.Save == null) return null;
            if (!SelectSave(menu, option.Save)) return null;
            return Get(menu, which == "copy" ? "mCopyTownButton" : "mDeleteTownButton") as Button;
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            MainMenu menu = Menu();
            sBuilt = menu;
            if (menu == null) { sOptionsFor = null; return items; }
            if (sOptionsFor != null) return OptionItems(sOptionsFor);

            List<SaveGameMetadata> saves = Get(menu, "mSaveGameList") as List<SaveGameMetadata>;
            if (saves != null)
            {
                foreach (SaveGameMetadata save in saves)
                {
                    if (save == null) continue;
                    Item item = new Item();
                    item.Kind = "MainMenuSave";
                    item.Save = save;
                    item.Group = "Saved games";
                    item.Text = DescribeSave(save);
                    items.Add(item);
                }
            }

            List<WorldFileMetadata> worlds = Get(menu, "mWorldFileList") as List<WorldFileMetadata>;
            if (worlds != null)
            {
                foreach (WorldFileMetadata world in worlds)
                {
                    if (world == null) continue;
                    // Main-menu "sets" are store banners, not towns; the game
                    // leaves them out of its own town list too.
                    if (!string.IsNullOrEmpty(world.mMainMenuSetURL)) continue;
                    Item item = new Item();
                    item.Kind = "MainMenuWorld";
                    item.World = world;
                    item.Group = "New game";
                    item.Text = DescribeWorld(world);
                    items.Add(item);
                }
            }

            Bootstrap.Log("main menu: " + (saves == null ? 0 : saves.Count) + " saves, " +
                          (worlds == null ? 0 : worlds.Count) + " towns");
            return items;
        }

        /// <summary>
        /// Window controls the data items replace. The play buttons, town
        /// drop-downs, New Game toggle and description boxes only make sense
        /// with a mouse; leaving them in would put "unlabelled button 2" and a
        /// paragraph-long edit field back among the actions.
        /// </summary>
        public static bool KeepAction(Item ui)
        {
            if (ui == null) return false;
            if (ui.Grid != null) return false;
            if (sOptionsFor != null) return false;     // the options list stands alone
            // The menu Build just found: called once per item, a fresh tree
            // walk each time was wasted work.
            MainMenu menu = sBuilt ?? Menu();
            if (menu == null) return true;
            string[] replaced = {
                "mSavedGamesPlayButton", "mNewGameOnlyPlayButton", "mNewGameButton",
                "mSavedGamesNewGameTownButton", "mNewGameOnlyNewGameTownButton",
                "mSavedGamesNewGameTownDescription", "mNewGameOnlyTownDescription",
                "mSavedGamesSavedGameHouseholdDescription"
            };
            foreach (string field in replaced)
            {
                if (Same(Get(menu, field) as WindowBase, ui)) return false;
            }
            // Copy and Delete are in each save's own options (Enter on it);
            // as loose buttons at the end they acted on whichever save the
            // cursor had last passed.
            if (Same(Get(menu, "mDeleteTownButton") as WindowBase, ui) ||
                Same(Get(menu, "mCopyTownButton") as WindowBase, ui)) return false;
            // "New Game" is the caption of the town drop-down's own panel
            // header in some layouts; the town list says it better.
            if (ui.Text == "New Game") return false;
            Relabel(menu, ui);
            return true;
        }

        /// <summary>
        /// Same window? Compared by handle and by id, not by reference: the
        /// window found by walking is not always the same wrapper object as the
        /// one in MainMenu's field, which is how "Start a New Game" survived.
        /// </summary>
        private static bool Same(WindowBase w, Item ui)
        {
            if (w == null || ui == null) return false;
            if (ReferenceEquals(w, ui.Window) || ReferenceEquals(w, ui.Target)) return true;
            uint h = MenuReader.Handle(w);
            if (h != 0 && (h == MenuReader.Handle(ui.Window) || h == MenuReader.Handle(ui.Target))) return true;
            try { return ui.Id != 0 && w.ID == ui.Id; } catch { return false; }
        }

        /// <summary>
        /// Delete Town and Copy Town act on whichever save the game has
        /// selected, which a sighted player sees highlighted. Say which one.
        /// </summary>
        private static void Relabel(MainMenu menu, Item ui)
        {
            // From mSaveItem alone, whatever the mode: that is exactly what the
            // game's Delete and Copy act on, even after a town was picked.
            SaveGameMetadata save = Get(menu, "mSaveItem") as SaveGameMetadata;
            string name = save != null ? FirstPart(DescribeSave(save)) : null;
            if (Same(Get(menu, "mDeleteTownButton") as WindowBase, ui))
            {
                ui.Text = name == null ? "Delete saved game, choose a save first"
                                       : "Delete saved game " + name;
            }
            else if (Same(Get(menu, "mCopyTownButton") as WindowBase, ui))
            {
                ui.Text = name == null ? "Copy saved game, choose a save first"
                                       : "Copy saved game " + name;
            }
        }

        /// <summary>
        /// The cursor landed on a save: select it in the game, as a single
        /// click on its thumbnail would, so Delete and Copy act on it.
        /// </summary>
        public static void Focus(Item item, List<Item> items)
        {
            if (item == null || item.Save == null || item.Save.mErrorFlags != 0) return;
            MainMenu menu = Menu();
            if (menu == null) return;
            try
            {
                if (!ReferenceEquals(Get(menu, "mSaveItem"), item.Save) ||
                    !true.Equals(Get(menu, "mbSavedGameMode")))
                {
                    SelectSave(menu, item.Save);
                }
                if (items == null) return;
                foreach (Item other in items)
                {
                    if (other.Kind == "Button") Relabel(menu, other);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("main menu focus failed: " + ex.Message);
            }
        }

        /// <summary>
        /// What OnSaveItemSelect does for a click on a save. False, changing
        /// nothing, if the save is no longer in the game's list (it was rebuilt
        /// after a failed load): RefreshInfoPane would index the grid with -1
        /// and throw halfway, leaving the menu's own state inconsistent.
        /// </summary>
        private static bool SelectSave(MainMenu menu, SaveGameMetadata save)
        {
            List<SaveGameMetadata> saves = Get(menu, "mSaveGameList") as List<SaveGameMetadata>;
            int index = saves == null ? -1 : saves.IndexOf(save);
            if (index < 0)
            {
                Bootstrap.Log("main menu: save no longer listed");
                return false;
            }
            ItemGrid saveGrid = Get(menu, "mSaveGrid") as ItemGrid;
            Button newGame = Get(menu, "mNewGameButton") as Button;
            Set(menu, "mbSavedGameMode", true);
            Set(menu, "mSaveItem", save);
            if (saveGrid != null && index >= 0) saveGrid.SelectedItem = index;
            if (newGame != null) newGame.Enabled = true;
            Call(menu, "RefreshInfoPane");
            return true;
        }

        private static string DescribeSave(SaveGameMetadata save)
        {
            string name = Words.Clean(save.mCaption);
            if (string.IsNullOrEmpty(name)) name = Words.Clean(save.mSaveFile);
            if (string.IsNullOrEmpty(name)) name = "Unnamed save";
            string text = name;
            string household = Words.Clean(save.mHouseholdName);
            if (!string.IsNullOrEmpty(household)) text += ", " + household + " household";
            string date = Words.Clean(save.mDateStamp);
            if (!string.IsNullOrEmpty(date)) text += ", saved " + date;
            if (save.mErrorFlags != 0) text += ", cannot be loaded, " + WhyNot(save);
            return text;
        }

        /// <summary>
        /// Why the game refuses a save, from its SaveGameErrorFlags - the same
        /// flags that grey the save out and set its tooltip.
        /// </summary>
        private static string WhyNot(SaveGameMetadata save)
        {
            uint f = save.mErrorFlags;
            if ((f & 2u) != 0) return "the save file is damaged or incomplete";
            if ((f & 4u) != 0) return "it was damaged by an old World Adventures saving bug";
            if ((f & 1u) != 0) return "it was made with a different game version or with packs or content not installed now";
            return "the game marked it as not loadable";
        }

        // A load the player asked for, watched until loading actually starts.
        private static string sPendingLoad;
        private static DateTime sPendingSince = DateTime.MinValue;

        /// <summary>
        /// Called every frame by the reader: if a requested load has neither
        /// shown a dialog nor started loading after ten seconds, say so - the
        /// game's own LoadAndTransitionToSaveGame fails silently and just
        /// rebuilds the save list.
        /// </summary>
        public static void WatchPendingLoad(bool loading, bool dialogUp)
        {
            if (sPendingLoad == null) return;
            if (loading)
            {
                Bootstrap.Log("main menu: load of " + sPendingLoad + " started");
                sPendingLoad = null;
                return;
            }
            if (dialogUp) { sPendingSince = DateTime.Now; return; }   // the login prompt, say
            if ((DateTime.Now - sPendingSince).TotalSeconds < 10) return;
            if (Menu() == null) { sPendingLoad = null; return; }      // left the menu some other way
            Bootstrap.Log("main menu: load of " + sPendingLoad + " never started");
            Bootstrap.Say(sPendingLoad + " did not start loading. The game gave no reason. " +
                          "It may need a pack or custom content that is not installed.");
            sPendingLoad = null;
        }

        private static string DescribeWorld(WorldFileMetadata world)
        {
            string name = Words.Clean(world.mCaption);
            if (string.IsNullOrEmpty(name)) name = Words.Clean(world.mWorldFile);
            if (string.IsNullOrEmpty(name)) name = "Unnamed town";
            string text = name;
            if (world.mLotCount > 0) text += ", " + world.mLotCount + " lots";
            // StorePrice is only ever set on featured store towns, which are
            // advertised in the list but not installed.
            if (!string.IsNullOrEmpty(world.StorePrice)) text += ", from the store, not installed";
            string description = Words.Clean(world.mDescription);
            if (!string.IsNullOrEmpty(description)) text += ". " + description;
            return text;
        }

        /// <summary>Load a save or start a town, through the game's own Play button.</summary>
        public static void Choose(Item item)
        {
            MainMenu menu = Menu();
            if (menu == null)
            {
                Bootstrap.Say("The main menu is not open.");
                return;
            }
            try
            {
                if (true.Equals(Get(menu, "mDiskChecking")))
                {
                    Bootstrap.Say("The game is still checking the disc. Try again in a moment.");
                    return;
                }
                bool hasSaves = true.Equals(Get(menu, "mbHasSavedGames"));
                // Which layout is really showing: after deleting every save
                // the flag can lag behind the list, and the wrong Play button
                // (greyed, hidden) was checked - "Play is unavailable".
                List<SaveGameMetadata> saveList = Get(menu, "mSaveGameList") as List<SaveGameMetadata>;
                if (saveList != null && saveList.Count == 0) hasSaves = false;
                WindowBase onlyBG = Get(menu, "mNewGameOnlyBGWin") as WindowBase;
                try { if (onlyBG != null && onlyBG.Visible) hasSaves = false; } catch { }
                ItemGrid saveGrid = Get(menu, "mSaveGrid") as ItemGrid;
                Button newGame = Get(menu, "mNewGameButton") as Button;

                if (item.Save != null)
                {
                    LoadSave(menu, item);
                    return;
                }

                if (item.World != null)
                {
                    if (!string.IsNullOrEmpty(item.World.StorePrice))
                    {
                        Bootstrap.Say("That town is not installed. It is sold in the Sims 3 store.");
                        return;
                    }
                    Button townButton = Get(menu, hasSaves ? "mSavedGamesNewGameTownButton"
                                                           : "mNewGameOnlyNewGameTownButton") as Button;
                    Set(menu, "mbSavedGameMode", false);
                    if (saveGrid != null && hasSaves) saveGrid.SelectedItem = -1;
                    if (newGame != null) newGame.Enabled = false;
                    MethodInfo update = typeof(MainMenu).GetMethod("UpdateActiveWorld", kPrivate);
                    if (update == null || townButton == null)
                    {
                        Bootstrap.Log("main menu: UpdateActiveWorld or town button missing");
                        Bootstrap.Say("Could not choose that town.");
                        return;
                    }
                    update.Invoke(menu, new object[] { item.World, townButton });
                    try { Call(menu, "RefreshInfoPane"); }
                    catch (Exception ex) { Bootstrap.Log("main menu: info pane refresh failed: " + (ex.InnerException ?? ex).Message); }
                    // Store towns that are advertised but not owned were turned
                    // away above (StorePrice); the game greys Play for those.
                    Button play = Get(menu, hasSaves ? "mSavedGamesPlayButton"
                                                     : "mNewGameOnlyPlayButton") as Button;
                    if (!ReadyToPress(play)) return;
                    Bootstrap.Log("main menu: new game in " + item.World.mWorldFile + (hasSaves ? "" : " (no saves layout)"));
                    Bootstrap.Say("Starting a new game in " + FirstPart(item.Text) + ".");
                    // Its own click handler, which does not care whether the
                    // button looks enabled; a native click on a greyed one is lost.
                    if (!MenuReader.ClickGameButton(play)) MenuReader.PressButton(play);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("main menu choose failed: " + ex);
                Bootstrap.Say("Could not start that.");
            }
        }

        /// <summary>
        /// Load a save the way double-clicking its picture does
        /// (OnSaveSelectAndPlay) - not through the Play button, which the game
        /// can leave disabled after a delete although the save is fine. Every
        /// way it can fail is said out loud, with the reason.
        /// </summary>
        private static void LoadSave(MainMenu menu, Item item)
        {
            SaveGameMetadata save = item.Save;
            string name = FirstPart(item.Text);
            if (save.mErrorFlags != 0)
            {
                Bootstrap.Log("main menu: refused " + save.mSaveFile + ", flags " + save.mErrorFlags);
                Bootstrap.Say(name + " cannot be loaded: " + WhyNot(save) + ".");
                return;
            }
            if (sPendingLoad != null && (DateTime.Now - sPendingSince).TotalSeconds < 10)
            {
                Bootstrap.Say("Already loading " + sPendingLoad + ". Please wait.");
                return;
            }
            ItemGrid grid = Get(menu, "mSaveGrid") as ItemGrid;
            int index = -1;
            ItemGridCellItem cell = new ItemGridCellItem();
            if (grid != null)
            {
                for (int i = 0; i < grid.Items.Count; i++)
                {
                    if (ReferenceEquals(grid.Items[i].mTag, save)) { index = i; cell = grid.Items[i]; break; }
                }
            }
            if (index < 0 || cell.mWin == null)
            {
                Bootstrap.Log("main menu: " + save.mSaveFile + " not in the save grid");
                Bootstrap.Say("The list of saves has changed. It is being read again.");
                MenuReader.RefreshSoon();
                return;
            }
            bool tileEnabled = true;
            try { tileEnabled = cell.mWin.Enabled; } catch { }
            if (!tileEnabled)
            {
                string tip = null;
                try { tip = Words.Clean(cell.mWin.TooltipText); } catch { }
                Bootstrap.Say(name + " cannot be loaded" + (string.IsNullOrEmpty(tip) ? "." : ": " + tip));
                return;
            }
            try
            {
                SelectSave(menu, save);
                grid.SelectedItem = index;
                MethodInfo load = typeof(MainMenu).GetMethod("OnSaveSelectAndPlay", kPrivate);
                if (load == null) throw new MissingMethodException("MainMenu.OnSaveSelectAndPlay");
                ItemGridCellClickEvent click = new ItemGridCellClickEvent(cell.mWin, save,
                    MouseKeys.kMouseLeft, Modifiers.kModifierMaskNone, true);
                sPendingLoad = name;
                sPendingSince = DateTime.Now;
                Bootstrap.Log("main menu: loading save " + save.mSaveFile);
                Bootstrap.Say("Loading " + name + ".");
                load.Invoke(menu, new object[] { grid, click });
            }
            catch (Exception ex)
            {
                sPendingLoad = null;
                Bootstrap.Log("main menu: load failed: " + (ex.InnerException ?? ex));
                Bootstrap.Say("Could not load " + name + ". " + (ex.InnerException ?? ex).Message);
            }
        }

        /// <summary>The Play button exists, is enabled, and was not just pressed.</summary>
        private static bool ReadyToPress(Button play)
        {
            if (play == null)
            {
                Bootstrap.Say("Could not find the Play button.");
                return false;
            }
            bool enabled = false;
            try { enabled = play.Enabled; } catch { }
            // Logged, not refused: the store-town case is checked before, and
            // otherwise the game greys Play only through lagging state.
            if (!enabled) Bootstrap.Log("main menu: Play looks greyed; pressing it anyway");
            if ((DateTime.Now - sPressedAt).TotalSeconds < 3)
            {
                Bootstrap.Say("Already starting. Please wait.");
                return false;
            }
            sPressedAt = DateTime.Now;
            return true;
        }

        private static string FirstPart(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int comma = text.IndexOf(", ");
            int stop = text.IndexOf(". ");
            int cut = comma;
            if (cut < 0 || (stop >= 0 && stop < cut)) cut = stop;
            return cut < 0 ? text : text.Substring(0, cut);
        }

        private static object Get(MainMenu menu, string field)
        {
            try
            {
                FieldInfo f = typeof(MainMenu).GetField(field, kPrivate);
                return f == null ? null : f.GetValue(menu);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("main menu field " + field + " unreadable: " + ex.Message);
                return null;
            }
        }

        private static void Set(MainMenu menu, string field, object value)
        {
            FieldInfo f = typeof(MainMenu).GetField(field, kPrivate);
            if (f == null)
            {
                Bootstrap.Log("main menu field " + field + " not found");
                return;
            }
            f.SetValue(menu, value);
        }

        private static void Call(MainMenu menu, string method)
        {
            MethodInfo m = typeof(MainMenu).GetMethod(method, kPrivate, null, Type.EmptyTypes, null);
            if (m == null)
            {
                Bootstrap.Log("main menu method " + method + " not found");
                return;
            }
            m.Invoke(menu, null);
        }
    }
}
