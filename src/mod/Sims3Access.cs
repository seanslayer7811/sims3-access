// Sims 3 Access - increment 2: navigate and activate the main menu by keyboard.
//
// SETTLED, all measured rather than assumed:
//   - A [Tunable] static field plus a tuning XML resource runs our static
//     constructor inside StartupState, BEFORE the main menu exists.
//   - Tasks must do a little work and RETURN. Simulator.Sleep parks a task until
//     the SIMULATOR ticks, and with no world loaded it never does.
//   - The UI window tree walks by index and its captions are real text.
//   - A mod assembly CANNOT P/Invoke. Every DllImport fails with
//     EntryPointNotFoundException, even Sims3Common, which the game imports
//     1,638 times itself. Speech therefore leaves by file: we write SAY lines,
//     a companion outside the process speaks them. The log is flushed live -
//     confirmed by reading it mid-session - so it carries speech in real time.
//   - AppendToScriptErrorFile takes a char[] the native side reads as
//     NULL-TERMINATED, and captions can contain embedded nulls of their own.
//
// KEYBOARD, learned by probing every unused window-event id:
//   Subscribing to TriggerDown does nothing without UIManager.AddTriggerHook,
//   and triggers are pre-mapped named actions - the whole game defines only
//   "mainmenu" and "gameEntry" - so they can never carry arrow keys. The raw key
//   events are unnamed ids on the ROOT window, and arg2 is a plain Windows
//   virtual key code:
//
//       type 3 -> 1 -> 4 -> 2 fire in that order for one press
//       type 5 carries the CHARACTER instead (97 for 'a')
//       arg2 = VK code (38 up, 40 down, 13 enter, 27 escape, 65 'A')
//       arg3 = modifier state (Alt arrived as arg2=18 arg3=4)
//
//   We take type 3 as key-down, and hook ONE window: registering on both
//   MainMenu and the root delivered every press twice.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.GameEntry;

[assembly: Tunable]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace Sims3Access
{
    public class Bootstrap
    {
        [Tunable]
        private static bool kInstantiator;

        private static uint sHandle;
        private static bool sOpen;

        static Bootstrap()
        {
            // Opening the log is the ONLY thing that decides whether we can
            // speak, and it gets a try block of its own.
            //
            // It used to share one with the announcement and a probe, under a
            // catch that set sOpen = false. When the probe failed, that catch
            // fired and turned logging off for the rest of the session - so the
            // mod loaded, hooked the keys and read the screen exactly as it
            // should, while every word it produced was dropped on the floor.
            // Silence is the worst possible failure here, because it is
            // indistinguishable from the mod not being installed, so nothing
            // downstream of the open is allowed to cause it.
            string path = null;
            try
            {
                path = Simulator.CreateScriptErrorFile(ref sHandle);
                sOpen = true;
            }
            catch (Exception)
            {
                sOpen = false;
            }

            try
            {
                Log("=== Sims 3 Access ===");
                Log("log: " + path);
                // Speak the moment we exist, not when the main menu appears.
                // This runs in StartupState - before the menu, before any world -
                // and loading takes long enough that silence until then reads as
                // "the mod did not load". It is the first thing anyone hears, so
                // it has to be the thing that proves we are alive.
                Say("Sims 3 Access loaded. The game is still starting up.");
            }
            catch (Exception)
            {
            }
            try
            {
                Simulator.AddObject(new MenuReader());
                Log("menu reader submitted");
            }
            catch (Exception ex)
            {
                Log("could not submit menu reader: " + ex);
            }
        }

        public static void Log(string message)
        {
            if (!sOpen) return;
            // Every line but speech gets a timestamp, so a log reads as a
            // timeline (which key, which screen, how long a load took). SAY
            // lines stay bare: the companion only speaks a line whose "SAY "
            // is within its first few characters.
            if (message != null && !message.StartsWith("SAY "))
            {
                try { message = DateTime.Now.ToString("HH:mm:ss.fff") + " " + message; }
                catch { }
            }
            string safe;
            try { safe = Ascii(message); }
            catch { safe = message; }
            try
            {
                // The trailing null is load-bearing - see the header.
                Simulator.AppendToScriptErrorFile(sHandle,
                    (safe + "\r\n\0").ToCharArray());
            }
            catch
            {
            }
        }

        /// <summary>
        /// Plain ASCII, readable aloud. The log writer counts characters but
        /// writes UTF-8 bytes, so any non-ASCII character corrupts the start of
        /// the following line - which is how "\u00a730" silenced the services
        /// list. Money is turned into words ("30 simoleons", "125 simoleons per
        /// day"), which is also simply better speech; accented letters lose the
        /// accent; anything else non-ASCII is dropped.
        /// </summary>
        public static string Ascii(string text)
        {
            if (text == null) return null;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length + 16);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '\u00a7')
                {
                    // The simoleon sign, usually in front of an amount.
                    int j = i + 1;
                    while (j < text.Length && (char.IsDigit(text[j]) || text[j] == ',' || text[j] == '.'))
                    {
                        j++;
                    }
                    string amount = text.Substring(i + 1, j - i - 1).TrimEnd('.', ',');
                    j = i + 1 + amount.Length;
                    if (amount.Length > 0) sb.Append(amount).Append(" simoleons");
                    else sb.Append("simoleons");
                    if (j + 3 < text.Length + 1 && string.CompareOrdinal(text, j, "/day", 0, 4) == 0)
                    {
                        sb.Append(" per day");
                        j += 4;
                    }
                    i = j;
                    continue;
                }
                if (c < 127)
                {
                    sb.Append(c);
                }
                else
                {
                    string plain = Plain(c);
                    if (plain != null) sb.Append(plain);
                }
                i++;
            }
            return sb.ToString();
        }

        private static string Plain(char c)
        {
            switch (c)
            {
                case '\u2018': case '\u2019': case '\u201b': return "'";
                case '\u201c': case '\u201d': return "\"";
                case '\u2013': case '\u2014': return "-";
                case '\u2026': return "...";
                case '\u00a0': return " ";
                case '\u00df': return "ss";
                case '\u00e6': return "ae";
                case '\u00c6': return "AE";
                case '\u0153': return "oe";
                case '\u0152': return "OE";
                case '\u00f8': return "o";
                case '\u00d8': return "O";
            }
            const string from = "\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5\u00c7\u00c8\u00c9\u00ca\u00cb\u00cc\u00cd\u00ce\u00cf\u00d1\u00d2\u00d3\u00d4\u00d5\u00d6\u00d9\u00da\u00db\u00dc\u00dd" +
                                "\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u00e7\u00e8\u00e9\u00ea\u00eb\u00ec\u00ed\u00ee\u00ef\u00f1\u00f2\u00f3\u00f4\u00f5\u00f6\u00f9\u00fa\u00fb\u00fc\u00fd\u00ff";
            const string to = "AAAAAACEEEEIIIINOOOOOUUUUY" +
                              "aaaaaaceeeeiiiinooooouuuuyy";
            int at = from.IndexOf(c);
            return at >= 0 ? to[at].ToString() : null;
        }

        /// <summary>A line for the player to hear. The companion speaks these.</summary>
        public static void Say(string text)
        {
            if (text == null) return;
            // Strip control characters the same way captions are stripped. A
            // dialog came through the log as "2 of 4??q" because the native
            // writer renders them as rubbish and eats the rest of the line.
            System.Text.StringBuilder sb =
                new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c >= ' ') sb.Append(c);
                else sb.Append(' ');
            }
            text = sb.ToString();
            Log("SAY " + text.Replace("\0", "").Replace("\r", " ")
                             .Replace("\n", " ").Trim());
        }
    }

    /// <summary>One place in the menu the player can land on.</summary>
    public class Item
    {
        /// <summary>The window the caption came from.</summary>
        public WindowBase Window;

        /// <summary>What Enter should click - often NOT the window above.</summary>
        public WindowBase Target;

        public string Text;
        public string Kind;

        /// <summary>Window id - stable across launches, so worth logging.</summary>
        public uint Id;

        /// <summary>The ItemGrid this row lives in, if it is a list row.</summary>
        public ItemGrid Grid;

        /// <summary>The heading this sits under, e.g. "Age" or "Body Modifiers".</summary>
        public string Group;

        /// <summary>Scanner Objects: the object's type ("Plumbing", "Seating").</summary>
        public string Subgroup;

        /// <summary>True for the heading itself, so it can be jumped between.</summary>
        public bool IsHeading;

        /// <summary>Sliders read and adjust instead of activating.</summary>
        public Slider Slider;

        /// <summary>A lot from game data, with no window behind it at all.</summary>
        public Lot Lot;

        /// <summary>Which part of the Create-a-Sim model this item edits.</summary>
        public CasField CasField;

        /// <summary>A hairstyle, top or other CAS part, chosen from data.</summary>
        public Sims3.SimIFace.CAS.CASPart Part;
        public bool HasPart;

        /// <summary>A thing in the world, and how far away it is.</summary>
        public Sims3.Gameplay.Abstracts.GameObject Obj;
        public float Distance;

        /// <summary>A Sim the player can take control of.</summary>
        public Sims3.Gameplay.Actors.Sim Sim;

        /// <summary>An entry in an opened pie menu, and a row of a picker.</summary>
        public Sims3.UI.Hud.MenuItem Menu;
        public Sims3.UI.ObjectPicker.RowInfo Row;

        /// <summary>A row of a table control, read and selected as one thing.</summary>
        public TableContainer Table;
        public int TableIndex;

        /// <summary>A candidate in the map destination picker.</summary>
        public IMapTagPickerInfo MapPick;

        /// <summary>Main menu: a saved game to load, or a town to start in.</summary>
        public Sims3.UI.GameEntry.SaveGameMetadata Save;
        public Sims3.UI.GameEntry.WorldFileMetadata World;

        /// <summary>A trait row in the trait picker.</summary>
        public ITraitEntryInfo Trait;

        /// <summary>A lifetime wish in Create-a-Sim's wish list.</summary>
        public Sims3.UI.Hud.IInitialMajorWish Wish;

        /// <summary>Accessibility menu: what Enter does, and the action it is about.</summary>
        public string Command;
        public Sims3.Gameplay.Interactions.InteractionInstance Interaction;

        /// <summary>A portrait in Create-a-Sim's pre-made Sims bin.</summary>
        public ItemGridCellItem BinCell;

        /// <summary>Edit Relationships: a pair of Sims, or one relationship choice.</summary>
        public Sims3.UI.CAS.CAFThumb Thumb1;
        public Sims3.UI.CAS.CAFThumb Thumb2;
        public Button ChoiceButton;

        /// <summary>Create-a-Sim: which household member (by index) this is.</summary>
        public int HouseholdIndex = -1;

        /// <summary>A row of the Telephone Services list.</summary>
        public Sims3.UI.ServiceInfo Service;

        /// <summary>A shop item, and how many the player wants in the cart.</summary>
        public IShopItem ShopItem;
        public int ShopPending;

        /// <summary>Buy mode: a category, subcategory, product, or room to place in.</summary>
        public uint BuyFlag;
        public ulong BuySubFlag;
        public Sims3.SimIFace.BuildBuy.BuildBuyProduct Product;
        // Build menu: a floor pattern (BuildBuyPreset), a door or window product.
        public Sims3.SimIFace.BuildBuy.BuildBuyPreset Preset;
        public int RoomId;
        public int RoomLevel;

        /// <summary>Something this Sim can do, straight from the game.</summary>
        public Sims3.Gameplay.Autonomy.InteractionObjectPair Pair;

        public bool Clickable
        {
            get { return Target != null; }
        }

        // An Options slider's setting text ("Off", "Low"), read after a change.
        public WindowBase ValueText;

        /// <summary>How it should be read aloud.</summary>
        /// <summary>
        /// How it should be read aloud. A screen reader user needs three things
        /// from a control: what it is, what state it is in, and where it sits.
        /// A bare label gives none of that.
        /// </summary>
        public string Spoken
        {
            get
            {
                if (IsHeading) return Text + ", heading";
                if (Lot != null) return Text;

                if (Slider != null)
                {
                    string range = "";
                    try
                    {
                        int lo = Slider.MinValue, hi = Slider.MaxValue;
                        int v = Slider.Value;
                        int pct = (hi > lo) ? ((v - lo) * 100 / (hi - lo)) : 0;
                        range = ", " + pct + " percent";
                    }
                    catch
                    {
                    }
                    return Text + ", slider" + range +
                           ". Left and right to adjust.";
                }

                string state = "";
                if (Selected) state = ", selected";
                else if (Disabled) state = ", unavailable";

                if (Kind == "TextEdit")
                    return Text + ", edit field" + state;
                if (Kind == "Checkbox")
                    return Text + ", checkbox, " + (Selected ? "checked" : "not checked");
                if (Clickable) return Text + ", button" + state;
                return Text;
            }
        }

        /// <summary>Radio-like buttons (Male/Female, Age) report their state.</summary>
        public bool Selected
        {
            get
            {
                Button b = Target as Button;
                if (b == null) return false;
                try { return b.Selected; } catch { return false; }
            }
        }

        public bool Disabled
        {
            get
            {
                Button b = Target as Button;
                if (b == null) return false;
                try { return !b.Enabled; } catch { return false; }
            }
        }
    }

    public class MenuReader : Task
    {
        private const int kMaxDepth = 14;

        // ~3 checks a second at 60fps: fast enough that a new screen is read
        // before the player can react to it, cheap enough to disappear into the
        // noise.
        private const int kCheckEveryFrames = 20;

        // Windows virtual key codes, which is what arg2 turned out to be.
        private const int kVkReturn = 13;
        private const int kVkEscape = 27;
        private const int kVkEnd = 35;
        private const int kVkHome = 36;
        private const int kVkUp = 38;
        private const int kVkDown = 40;
        private const int kVkBack = 8;
        private const int kVkSpace = 32;
        private const int kVkPageUp = 33;
        private const int kVkPageDown = 34;
        private const int kVkLeft = 37;
        private const int kVkRight = 39;
        private const int kVkF6 = 117;
        private const int kVkF7 = 118;
        // F8: camera follow. Not bound by the game, which uses F1-F3 and F5.
        private const int kVkF8 = 119;

        // Live-mode keys: SHIFT + letter, chosen from the game's own trigger
        // maps (see bindings/all_bindings.txt), not from memory. Each of these
        // letters is bound by the game only WITHOUT Shift, so with Shift held
        // the game does nothing. Shift+W and Shift+A/S/D/Z/X/C are NOT free -
        // the camera and the photo key take them with or without Shift.
        private const int kVkH = 72;
        private const int kVkB = 66;   // game: plain B is the basement tool; Shift+B is free
        private const int kVkU = 85;   // game binds nothing to U at all
        private const int kVkM = 77;
        private const int kVkI = 73;
        private const int kVkJ = 74;
        private const int kVkK = 75;
        private const int kVkN = 78;
        private const int kVkP = 80;
        // Shift+L: catalogue search. Checked against the game's trigger maps
        // (UI.package): L alone is day/night and Ctrl/Alt+L are debug keys,
        // but nothing is bound to Shift+L. (Shift+F is camera-down, Ctrl+F
        // build mode's quarter-tile toggle.)
        private const int kVkL = 76;
        private const int kVkR = 82;
        private const int kVkT = 84;

        // Backtick, the key next to 1. Sims 3 binds F1 to F5 to its own
        // panels - F3 was taken - and puts cheats behind ctrl+shift+C, leaving
        // this one unused. It is also not a screen-reader modifier, which rules
        // out insert, and needs no chord, which rules out anything with ctrl in
        // it: ctrl stops speech in most readers, so a ctrl shortcut would
        // silence the very thing it asked for.
        private const int kVkBacktick = 192;   // game: pause. Never ours again.

        // Key-down. See the header for why this one and not 1, 2, 4 or 5.
        private const uint kKeyDownEvent = 3u;

        // Event id 5 carries the CHARACTER rather than the virtual key: 'a'
        // arrives as 97 here and as 65 on id 3. Giving the field keyboard focus
        // was not enough - the text never reached it - so we collect the
        // characters and write the caption ourselves.
        private const uint kCharEvent = 5u;

        // Button.Click registers on this id, so dispatching it is a click.
        private const uint kButtonClickEvent = 678582774u;

        // MouseDown and MouseUp, from the same table that gave us Tick=12.
        private const uint kMouseDownEvent = 6u;
        private const uint kMouseUpEvent = 7u;

        // Modal dialogs do NOT respond to clicks. ModalDialog.AddTriggerEvents
        // hooks TriggerDown on the dialog window and acts on the SELECTED
        // control, so Accept and Cancel read perfectly and did nothing when
        // pressed. The fix is to select by clicking, then fire the trigger.
        private const uint kTriggerDownEvent = 24u;
        private const int kOkTrigger = 69926912;
        private const int kCancelTrigger = 69926913;

        // ModalDialog.ControlID, shared by every dialog in the game.
        private const uint kOkButtonId = 2u;
        private const uint kCancelButtonId = 3u;
        private const uint kNoShowAgainId = 4u;

        private bool mArmed;
        private bool mAnnounced;
        private int mAttempts;
        private int mIndex;
        private List<Item> mItems = new List<Item>();

        /// <summary>The ItemGrid currently being walked, for row items.</summary>
        private ItemGrid mGrid;
        private int mSwatch;
        private WindowBase mMenu;

        /// <summary>Handle of whatever is in front, to spot a change cheaply.</summary>
        private uint mSurfaceHandle;

        /// <summary>Set when a data provider built this menu.</summary>
        private string mScreenName;

        /// <summary>
        /// Does the screen's own text contain this? Providers use it to decide
        /// whether they apply - the words on screen are a fact, where a guess
        /// about game state is not.
        /// </summary>
        public static bool ScreenSays(string fragment)
        {
            if (sInstance == null || fragment == null) return false;
            List<Item> items = sInstance.mItems;
            for (int i = 0; i < items.Count; i++)
            {
                string t = items[i].Text;
                if (!string.IsNullOrEmpty(t) &&
                    t.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Is a window of this class visible on the current screen? Providers
        /// use it to know whether they apply.
        ///
        /// CASMode cannot answer this - it is always SOME value, even long
        /// after Create-a-Sim has closed - which is exactly how the CAS screen
        /// went on claiming the lot chooser and made the lots unselectable. A
        /// visible window is a fact; a mode enum is not.
        /// </summary>
        public static bool ScreenHasWindow(string typeName)
        {
            if (sInstance == null) return false;
            try
            {
                Window main = UIManager.GetMainWindow();
                if (main == null) return false;
                return sInstance.FindByType(main, typeName, 0) != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>The visible window of this class, or null.</summary>
        public static WindowBase FindWindow(string typeName)
        {
            if (sInstance == null) return null;
            try
            {
                Window main = UIManager.GetMainWindow();
                if (main == null) return null;
                return sInstance.FindByType(main, typeName, 0);
            }
            catch
            {
                return null;
            }
        }

        private static MenuReader sInstance;

        // Attempt count at which to re-read the current screen quietly; 0 = none.
        private int mRefreshAt;

        /// <summary>
        /// Re-read this screen in about a second, keeping the cursor: for lists
        /// the game fills in over several frames (the pre-made Sims bin), which
        /// used to need Escape.
        /// </summary>
        public static void RefreshSoon()
        {
            if (sInstance == null) return;
            if (sInstance.mRefreshAt == 0) sInstance.mRefreshAt = sInstance.mAttempts + 60;
        }

        /// <summary>True while the loading screen is up and has been announced.</summary>
        private bool mLoadingSaid;

        /// <summary>Set once any menu has been read; ends the startup heartbeat.</summary>
        private bool mHeardFirstMenu;

        /// <summary>Between the loading screen closing and the first screen.</summary>
        private bool mAwaitingWorld;

        /// <summary>When the current loading phase began, for the debug log.</summary>
        private DateTime mLoadingSince = DateTime.MinValue;
        private DateTime mRescanStart = DateTime.MinValue;

        /// <summary>Ctrl+Alt+Space: the live-mode scanner is switched off.</summary>
        private bool mScannerOff;

        // Main menu Delete Town button id (MainMenu.Init), and the flag that
        // makes its confirmation open on Cancel.
        private const uint kDeleteTownButtonId = 3604647192u;
        private bool mConfirmDestructive;

        // When Shift, Ctrl and Alt were last pressed, and when any other key
        // was. A modifier counts as held for a key if it was pressed after the
        // previous ordinary key and within the last few seconds.
        private DateTime mShiftAt = DateTime.MinValue;
        private DateTime mCtrlAt = DateTime.MinValue;
        private DateTime mAltAt = DateTime.MinValue;
        private DateTime mOtherKeyAt = DateTime.MinValue;
        private const double kModifierSeconds = 5;
        private bool mShiftOnlyForKey;

        /// <summary>Record a modifier press. True if the key was a modifier.</summary>
        private bool mQuietKeys;      // Ctrl+Alt+L: stop logging every key
        private DateTime mOffReminderAt = DateTime.MinValue;
        private string mReturnToKind; // the Create-a-Sim item to land on when a sub-screen closes
        private bool mCollectCut;     // this screen read hit its time limit
        private DateTime mAutoSetupUntil = DateTime.MinValue;
        private const uint kChangeActiveHouseholdId = 1404022082u;

        /// <summary>
        /// A town loaded with no family being played lands in Edit Town. Open
        /// the family list straight away - press Change Active Household, as
        /// the player would - so the first thing heard is who to play.
        /// </summary>
        private void AutoOpenHouseholdChoice()
        {
            if (mAutoSetupUntil == DateTime.MinValue) return;
            if (DateTime.Now > mAutoSetupUntil || HouseholdChoiceScreen.IsOpen()) { mAutoSetupUntil = DateTime.MinValue; return; }
            if (mIsModal) return;      // a lesson or message first; wait for it
            bool nobody = true;
            try { nobody = Sims3.Gameplay.CAS.Household.ActiveHousehold == null; } catch { }
            if (!nobody) { mAutoSetupUntil = DateTime.MinValue; return; }
            foreach (Item it in mItems)
            {
                Button b = it.Target as Button;
                if (b == null || it.Id != kChangeActiveHouseholdId) continue;
                mAutoSetupUntil = DateTime.MinValue;
                Bootstrap.Log("no household in play: opening the household list");
                Bootstrap.Say("No family is being played. Choose one.");
                PressButton(b);
                mSurfaceHandle = 0u;
                return;
            }
        }

        private bool NoteModifier(int key)
        {
            DateTime now = DateTime.Now;
            switch (key)
            {
                case 16: case 160: case 161: mShiftAt = now; return true;
                case 17: case 162: case 163: mCtrlAt = now; return true;
                case 18: case 164: case 165: mAltAt = now; return true;
            }
            return false;
        }

        private bool Held(DateTime at)
        {
            return at > mOtherKeyAt && (DateTime.Now - at).TotalSeconds < kModifierSeconds;
        }

        /// <summary>Exactly this combination of modifiers is held, by the press record.</summary>
        private bool ModifiersHeld(bool ctrl, bool alt, bool shift)
        {
            return Held(mCtrlAt) == ctrl && Held(mAltAt) == alt && Held(mShiftAt) == shift;
        }

        /// <summary>True when the surface is a modal dialog, which activates differently.</summary>
        private bool mIsModal;

        /// <summary>
        /// Windows we have already hooked for keys. A modal dialog takes the
        /// keyboard for itself, so a hook on the root window stops hearing
        /// anything the moment one appears - which is why every dialog read
        /// perfectly and then ignored Enter. Each dialog needs its own hook, and
        /// hooking the same window twice would deliver every press twice.
        /// </summary>
        private List<uint> mHooked = new List<uint>();

        // A key that reaches us through two hooked windows in the same frame is
        // one press, not two.
        private int mLastKey = -1;
        private int mLastKeyFrame = -1;
        private int mLastChar = -1;
        private int mLastCharFrame = -1;

        /// <summary>
        /// True while the player is typing into an edit field. Navigation keys
        /// have to stand down: up and down belong to the text cursor then, not
        /// to our item list, and stealing them would make the field unusable.
        /// </summary>
        /// <summary>When true we touch nothing: no walking, no reading.</summary>
        private bool mPaused;

        private bool mToldControls;
        private bool mTyping;
        private WindowBase mEditing;

        /// <summary>An open dropdown panel, which must collapse when we are done.</summary>
        private WindowBase mExpanded;
        private string mExpandedName;

        /// <summary>
        /// Debug wrapper round each frame's work: logs any frame where the mod
        /// itself took long enough to cause a visible hitch (the game runs its
        /// scripts on one thread, so time spent here is time the game waits),
        /// and an "alive" line every ~30 s so a stall in the log can be told
        /// apart from a mod that stopped.
        /// </summary>
        private DateTime mLastFrameAt = DateTime.MinValue;
        private double mLastFrameMs;
        private string mLastFrameWhere;

        public override void Simulate()
        {
            DateTime began = DateTime.Now;
            // A freeze shows as a gap between frames. Say how long the game did
            // not run the mod, and what the mod's last frame was doing and how
            // long it took - so a stall can be told apart from the mod's own
            // work (a slow last frame) and from the game's (a quick one).
            if (mLastFrameAt != DateTime.MinValue && mHeardFirstMenu && !mLoadingSaid)
            {
                double gap = (began - mLastFrameAt).TotalSeconds;
                if (gap > 3)
                {
                    Bootstrap.Log("STALL: the game did not run the mod for " + gap.ToString("0.0") + " s. " +
                                  "The mod's last frame took " + (int)mLastFrameMs + " ms on " + (mLastFrameWhere ?? "?") +
                                  ", game " + (Alerts.SpeedWords() ?? "speed unknown"));
                }
            }
            try
            {
                SimulateBody();
            }
            catch (Exception ex)
            {
                Bootstrap.Log("frame failed: " + ex);
            }
            double ms = (DateTime.Now - began).TotalMilliseconds;
            mLastFrameAt = DateTime.Now;
            mLastFrameMs = ms;
            mLastFrameWhere = mScreenName;
            if (ms >= 50)
            {
                Bootstrap.Log("SLOW frame " + (int)ms + " ms on " + (mScreenName ?? "?") +
                              " (" + mItems.Count + " items, loading " + mLoadingSaid + ")");
            }
            if (mAttempts % 1800 == 0 && mHeardFirstMenu)
            {
                Bootstrap.Log("alive tick " + mAttempts + " on " + (mScreenName ?? (mIsModal ? "dialog" : "screen")) +
                              ", " + mItems.Count + " items, modal " + mIsModal +
                              ", loading " + mLoadingSaid + ", awaiting town " + mAwaitingWorld);
            }
        }

        private void SimulateBody()
        {
            // Do a little work, then RETURN. Never Simulator.Sleep here.
            //
            // This no longer stops once the menu is read. The game puts modal
            // dialogs in front of everything - the store login pitch is only the
            // first - and a reader that has latched onto the main menu is
            // reading a screen the player can no longer touch. So every frame
            // asks one cheap question: what is in front right now?
            if (!mAnnounced)
            {
                mAnnounced = true;
                Bootstrap.Log("menu reader running");
            }
            if (sInstance == null)
            {
                sInstance = this;
                // Order matters: the first provider that claims the screen
                // wins, so specific ones come before general ones.
                // Most specific claim first. LotScreen matches exact words on
                // the screen; CasScreen matches the presence of CAS windows;
                // ScanScreen (live mode) is the broadest and goes last.
                // Most specific claim first. The catalogue is a sub-screen of
                // CAS, so it must be offered the screen before CAS is.
                // Most specific claim first, and most transient first of all:
                // a pie menu appears over whatever else is on screen and is the
                // only thing the player can act on while it is up.
                Screens.Register(new PieMenuScreen());
                // A modal over Create-a-Sim: must be offered the screen first.
                Screens.Register(new TraitPickerScreen());
                // Only while the MainMenu window is visible, so it never
                // competes with anything in a running game.
                Screens.Register(new MainMenuScreen());
                Screens.Register(new LotScreen());
                // Panels inside Create-a-Sim: before CAS itself.
                Screens.Register(new SimBinScreen());
                Screens.Register(new FamilyScreen());
                Screens.Register(new CatalogScreen());
                Screens.Register(new HouseholdChoiceScreen());
                Screens.Register(new CasScreen());
                // Before the scanner: the map picker opens during play, and
                // the scanner would otherwise claim the screen first.
                Screens.Register(new MapPickerScreen());
                Screens.Register(new ShopScreen());
                Screens.Register(new ScanScreen());
                Bootstrap.Log("screen providers registered");
            }
            mAttempts++;

            // Steps waiting a moment (look mode, the build tools), in real
            // time so a paused game cannot hold them up.
            try { Later.Tick(); }
            catch (Exception ex) { Bootstrap.Log("later tick failed: " + ex.Message); }

            // Letters typed last frame: echo them, and put them in the box
            // if the game did not.
            try { ProcessPendingEdits(); }
            catch (Exception ex) { Bootstrap.Log("typing failed: " + ex.Message); }

            // A catalogue search whose box has just closed.
            try { FinishCatalogSearch(); }
            catch (Exception ex) { Bootstrap.Log("search failed: " + ex); }
            try { FinishRoomLabel(); }
            catch (Exception ex) { Bootstrap.Log("room label failed: " + ex); }
            try { AutoOpenHouseholdChoice(); }
            catch (Exception ex) { Bootstrap.Log("auto game setup failed: " + ex.Message); }
            try { WatchCursorMode(); }
            catch (Exception ex) { Bootstrap.Log("cursor mode watch failed: " + ex.Message); }

            // F2: entering the game's buy mode opens the catalogue.
            if (mAttempts % kCheckEveryFrames == 0 && mHeardFirstMenu)
            {
                try { WatchGameBuyMode(); }
                catch (Exception ex) { Bootstrap.Log("buy mode watch failed: " + ex.Message); }
            }

            // A save the player asked to load: did loading actually start?
            if (mAttempts % kCheckEveryFrames == 0)
            {
                try
                {
                    WindowBase modal = UIManager.GetModalWindow();
                    bool dialogUp = modal != null && modal.Visible;
                    MainMenuScreen.WatchPendingLoad(Loading.Active(), dialogUp);
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("load watch failed: " + ex.Message);
                }
            }

            // Heartbeat until the first menu is read: if the game ever hangs
            // during startup again, this says whether the mod was still
            // ticking (the game is stuck) or not (the mod is). ~every 5 s.
            if (!mHeardFirstMenu && mAttempts % 300 == 0)
            {
                Bootstrap.Log("startup heartbeat " + DateTime.Now.ToString("HH:mm:ss") + " tick " + mAttempts +
                              ", surface " + mSurfaceHandle +
                              ", items " + (mItems == null ? -1 : mItems.Count) +
                              ", loading " + Loading.Active());
            }

            // Look for a change a few times a second, NOT every frame.
            //
            // Finding the current screen means walking the whole window tree,
            // fourteen levels deep, and when the main menu is not found we then
            // walk it twice more to identify the screen. Doing that at frame
            // rate is a lot of work to discover "nothing changed", and during a
            // world load - when the tree is at its largest and the game needs
            // every cycle - it is exactly the wrong moment to be doing it.
            // Sunset Valley crawling was almost certainly this.
            //
            // Key handling is unaffected: it is event driven, so input stays
            // instant no matter what this interval is.
            if (mPaused) return;
            if (mAttempts % kCheckEveryFrames != 0) return;
            // Gentler still during start-up: nothing to read until the first
            // dialog or the main menu, and the game is busiest then.
            if (!mHeardFirstMenu && mAttempts % (kCheckEveryFrames * 3) != 0) return;

            // Its own try: a failure narrating the Sim must never stop the
            // screen from being read.
            try { Watch.Tick(); }
            catch (Exception ex) { Bootstrap.Log("watch failed: " + ex.Message); }

            try
            {
                Window main = UIManager.GetMainWindow();
                if (main == null) return;

                if (!mArmed)
                {
                    // ONE window only: hooking both the menu and the root
                    // delivered every key press twice.
                    if (!HookKeysOnce(main))
                    {
                        Bootstrap.Log("no key hook, so navigation is impossible");
                        return;
                    }
                    mArmed = true;
                }

                // Loading outranks everything, even a modal: the dialog that
                // started the load lingers with its buttons disabled, and the
                // loading screen is an object-finding mini-game of unlabelled
                // image buttons. Say what is loading, once, and wait.
                // ...unless a dialog that can still be answered is up: a failed
                // load or travel reports its error while the screen is there.
                if (Loading.Active() && !LiveModalUp())
                {
                    if (!mLoadingSaid)
                    {
                        mLoadingSaid = true;
                        mItems = Loading.Items();
                        mIndex = 0;
                        mMenu = null;
                        // Whatever was open in the world before travelling is
                        // gone with it.
                        mPie = null;
                        mBuy = null;
                        mScanner = false;
                        mIsModal = false;
                        mScreenName = "Loading";
                        mSurfaceHandle = 0u;
                        mLoadingSince = DateTime.Now;
                        Bootstrap.Log("loading screen up: " + mItems[0].Text);
                        Bootstrap.Say(mItems[0].Text + ".");
                    }
                    else if (mAttempts % 200 == 0)
                    {
                        // The tip changes every ten seconds; keep it current
                        // for whoever presses Down.
                        List<Item> fresh = Loading.Items();
                        if (fresh.Count >= mItems.Count) mItems = fresh;
                        if (mIndex >= mItems.Count) mIndex = 0;
                    }
                    return;
                }
                if (mLoadingSaid)
                {
                    mLoadingSaid = false;
                    mSurfaceHandle = 0u;
                    // The town still takes ~25 s to set up after the loading
                    // screen closes, with nothing on screen; that silence was
                    // heard as a hang. Keep saying so until a screen appears.
                    mAwaitingWorld = true;
                    Bootstrap.Log("loading screen gone after " +
                                  (int)(DateTime.Now - mLoadingSince).TotalSeconds + " s");
                    mLoadingSince = DateTime.Now;
                    Bootstrap.Say("Setting up the town, please wait.");
                }

                // A modal wins: while one is up it is the only thing that can be
                // interacted with, so it is the only thing worth reading.
                WindowBase surface = null;
                string what = null;
                try
                {
                    surface = UIManager.GetModalWindow();
                    // A dialog that has just been dismissed can still be handed
                    // back for a frame or two. Treating it as the live surface
                    // is how we ended up reading an empty screen and staying
                    // there, so drop it and fall through to the menu.
                    if (surface != null)
                    {
                        bool dead = false;
                        bool hidden = false;
                        try
                        {
                            hidden = !surface.Visible;
                            dead = surface.Disposed || hidden;
                        }
                        catch
                        {
                            dead = true;
                        }
                        if (hidden) WatchHiddenModal(surface);
                        else mHiddenModal = 0u;
                        // A dismissed dialog lingers: not disposed, not drawn,
                        // and empty. GetModalWindow keeps returning it, and
                        // re-reading it forever is what made the scanner vanish
                        // after the phone's service list and the skill journal.
                        // One that has read as empty several times running is
                        // treated as gone until something else takes its place.
                        if (!dead && HandleOf(surface) == mEmptyModal && mEmptyModalCount >= 5)
                        {
                            dead = true;
                        }
                        if (dead) surface = null;
                    }
                    if (surface != null && AnsweredDialogLingering(surface))
                    {
                        if (!mSpentSaid)
                        {
                            mSpentSaid = true;
                            mSpentItems = new List<Item>();
                            Item wait = new Item();
                            wait.Kind = "Info";
                            wait.Text = "Please wait";
                            mItems = new List<Item>();
                            mItems.Add(wait);
                            mIndex = 0;
                            mMenu = surface;
                            mIsModal = false;
                            Bootstrap.Log("answered dialog still drawn; waiting");
                            Bootstrap.Say("Please wait.");
                        }
                        return;
                    }
                    if (surface != null) what = "dialog";
                    mIsModal = surface != null;
                }
                catch
                {
                }
                if (surface == null)
                {
                    // Deliberately NOT a list of known screen classes. Create-a-
                    // Sim alone spreads across dozens of them, and the goal is
                    // every menu in the game, so anything that needs a class
                    // name per screen is the wrong shape. The UI top window is
                    // the layer everything visible hangs from, whatever mode the
                    // game is in, so read that and let the tree say what it is.
                    surface = FindByType(main, "MainMenu", 0);
                    what = "Main menu";
                    // During start-up, before the first dialog or the main
                    // menu, there is nothing to read - and walking the whole
                    // window tree three times a second on the game's own thread
                    // was the one heavy thing the mod did while start-up
                    // stalled (the heartbeat showed the mod alive through those
                    // stalls). Until something real appears, only dialogs and
                    // the main menu are looked for.
                    if (surface == null && !mHeardFirstMenu) return;
                    if (surface == null)
                    {
                        try { surface = UIManager.GetUITopWindow(); }
                        catch { }
                        what = "Screen";
                        // Say which screen, when the tree makes it obvious.
                        if (surface != null)
                        {
                            if (FindByType(surface, "CASController", 0) != null ||
                                FindByType(surface, "CASBasicWindow", 0) != null)
                            {
                                what = "Create a Sim";
                            }
                        }
                    }
                }
                if (surface == null)
                {
                    if (mAttempts % 2000 == 0)
                    {
                        Bootstrap.Log("nothing readable on screen (" +
                                      mAttempts + ")");
                    }
                    return;
                }

                // Comparing handles is cheap; rescanning is not. Only re-read
                // when the thing in front has actually changed.
                uint handle = HandleOf(surface);
                if (handle == mSurfaceHandle)
                {
                    // A provider asked for a quiet re-read (a list still
                    // filling in): same screen, same place, nothing announced.
                    if (mRefreshAt > 0 && mAttempts >= mRefreshAt && !mTyping)
                    {
                        mRefreshAt = 0;
                        int at = mIndex;
                        Rescan();
                        if (at < mItems.Count) mIndex = at;
                    }
                    // The scanner keeps itself current: Sims come and go and
                    // the list made at load said "Sims, empty" until something
                    // forced a re-read. Quietly, every few seconds, when no key
                    // has been pressed for a moment, staying on the same thing.
                    // Only the scanner's own list, not the whole screen (that
                    // walk made a 70-100 ms hitch every few seconds), and never
                    // while paused, when nothing can have moved.
                    else if (mScanner && InScannerProper() && !mTyping && !mScannerOff && !mHudBrowse &&
                             !Alerts.Paused &&
                             (DateTime.Now - mLastScanRefresh).TotalSeconds > 6 &&
                             (DateTime.Now - mOtherKeyAt).TotalSeconds > 1.5)
                    {
                        mLastScanRefresh = DateTime.Now;
                        QuietScannerRefresh();
                    }
                    if (mSpentSaid)
                    {
                        // Re-enabled after all (the trait picker greys out its
                        // parent dialog while it opens): read it again.
                        List<Item> held = mItems;
                        mItems = mSpentItems;
                        bool still = ModalSpent();
                        mItems = held;
                        if (!still)
                        {
                            mSpentSaid = false;
                            mSurfaceHandle = 0u;
                        }
                    }
                    else if (ModalSpent())
                    {
                        {
                            mSpentSaid = true;
                            mSpentItems = mItems;
                            Item wait = new Item();
                            wait.Kind = "Info";
                            wait.Text = "Please wait";
                            mItems = new List<Item>();
                            mItems.Add(wait);
                            mIndex = 0;
                            Bootstrap.Log("dialog answered, waiting for what it started");
                            Bootstrap.Say("Please wait.");
                        }
                    }
                    return;
                }
                mSpentSaid = false;

                // Leaving the scanner for a dialog (a phone message, a
                // notification): remember where it was, to come back there
                // instead of the top of the category list.
                if (mScanner && mIndex >= 0 && mIndex < mItems.Count)
                {
                    mScanMemObj = (object)mItems[mIndex].Obj ?? mItems[mIndex].Text;
                    mScanMemGroup = mItems[mIndex].Group;
                    mScanMemDepth = mScanDepth;
                    mScanMemType = mScanType;
                    mScanMemAt = DateTime.Now;
                }

                mMenu = surface;
                mIndex = 0;
                mSpokenGroup = null;
                mScreenName = null;
                // A new screen or dialog ends moving through the game's
                // controls: Tab then belongs to the dialog, not the HUD behind it.
                mHudBrowse = false;
                // Hook the new surface before reading it, so the very first key
                // press on a dialog already works.
                HookKeysOnce(surface);
                Rescan();

                // An EMPTY scan is a screen caught mid-change, not a screen with
                // nothing on it. Dismissing a dialog leaves a gap where the
                // dialog has gone and the menu has not yet come back, and
                // latching onto that gap is what produced "Nothing here" and
                // then never recovered - because we only re-read when the handle
                // changes, and it never changed again. So do not commit to a
                // surface we found nothing on: stay silent and look again next
                // frame.
                if (mItems.Count == 0)
                {
                    if (mIsModal)
                    {
                        if (handle == mEmptyModal) mEmptyModalCount++;
                        else { mEmptyModal = handle; mEmptyModalCount = 1; }
                    }
                    mSurfaceHandle = 0u;
                    return;
                }
                if (mIsModal && handle == mEmptyModal)
                {
                    mEmptyModal = 0u;
                    mEmptyModalCount = 0;
                }
                mSurfaceHandle = handle;

                string name = mScreenName ?? what;
                if (mScreenName == null && what == "dialog")
                {
                    string title = FirstCaption(surface, 0);
                    if (title != null && DoNotShowText().Length > 0 &&
                        Squash(title) == DoNotShowText()) title = null;
                    // When the message is also the first item it would be read
                    // twice in a row; say it once, as the item.
                    if (title != null && mItems.Count > 0 && mItems[mIndex].Text != null &&
                        Squash(mItems[mIndex].Text).StartsWith(Squash(title))) title = null;
                    if (!string.IsNullOrEmpty(title)) name = "Dialog. " + title;
                }
                // The controls, once, on the first screen only. Repeating them at
                // every dialog would be unbearable.
                if (!mToldControls)
                {
                    mToldControls = true;
                    name = name + ". Up and down to move, enter to choose, " +
                           "backspace to go back";
                }
                if (mAwaitingWorld)
                {
                    mAwaitingWorld = false;
                    mAutoSetupUntil = DateTime.Now.AddSeconds(20);
                    // Every town starts with the scanner on. Switched off in an
                    // earlier town it stayed off - silently - and every arrow
                    // press after that seemed to do nothing.
                    if (mScannerOff)
                    {
                        mScannerOff = false;
                        Bootstrap.Log("scanner back on for the new town");
                    }
                    name = "Town ready. " + name;
                    Bootstrap.Log("town ready after " +
                                  (int)(DateTime.Now - mLoadingSince).TotalSeconds + " s more");
                }
                // Scanner switched off: live mode is the game's, so stay quiet
                // about it (dialogs and pie menus are still read).
                // The confirmation after "Delete saved game": open on Cancel,
                // never on Accept. A quick second Enter deleted a save.
                // The game's "really delete this save?" after the player said
                // Yes on the mod's own question: answer it, quietly.
                bool aboutDeleting = false;
                if (mIsModal && DateTime.Now < mAutoConfirmUntil)
                {
                    // Only the delete question itself, never some other dialog
                    // that happened to open in those few seconds.
                    foreach (Item it in mItems)
                    {
                        if ((it.Text ?? "").IndexOf("elete", StringComparison.OrdinalIgnoreCase) >= 0) { aboutDeleting = true; break; }
                    }
                    if (!aboutDeleting) { mAutoConfirmUntil = DateTime.MinValue; Bootstrap.Log("main menu: dialog is not the delete question; not answering it"); }
                }
                if (aboutDeleting)
                {
                    mAutoConfirmUntil = DateTime.MinValue;
                    Bootstrap.Log("main menu: confirming the game's delete question");
                    PressDialogOk();
                    Bootstrap.Say((mDeletingName ?? "The save") + " deleted.");
                    mSurfaceHandle = 0u;
                    return;
                }
                if (mConfirmDestructive && mIsModal)
                {
                    mConfirmDestructive = false;
                    for (int i = 0; i < mItems.Count; i++)
                    {
                        if (mItems[i].Target is Button && (mItems[i].Id == kCancelButtonId || IsCancel(mItems[i].Text)))
                        {
                            mIndex = i;
                            break;
                        }
                    }
                    Bootstrap.Log("destructive confirmation: cursor on Cancel");
                }
                // Back on Create-a-Sim from the trait picker (Accept, Tab or
                // Escape): the cursor goes back to the traits step, not the top.
                if (mReturnToKind != null && !mIsModal && mScreenName == "Create a Sim")
                {
                    for (int i = 0; i < mItems.Count; i++)
                    {
                        if (mItems[i].Kind == mReturnToKind) { mIndex = i; break; }
                    }
                    mReturnToKind = null;
                }
                if (mScanner && mScannerOff) { }
                else if (CursorActive()) { }     // the cursor speaks for itself
                else if (mSearchAuto && mIsModal && StartSearchTyping()) { }
                else if (mScanner) Bootstrap.Say(name + ". " + ScanSay());
                else Bootstrap.Say(name + ", " + mItems.Count + " items. " + Current());
            }
            catch (Exception ex)
            {
                Bootstrap.Log("menu reader failed: " + ex);
            }
        }

        /// <summary>Hook a window for keys, at most once per window.</summary>
        private bool HookKeysOnce(WindowBase win)
        {
            if (win == null) return false;
            uint handle = HandleOf(win);
            if (handle == 0) return false;
            if (mHooked.Contains(handle)) return true;
            if (!HookKeys(win)) return false;
            mHooked.Add(handle);
            // Dialogs come and go constantly; without a cap this list would grow
            // for the life of the session.
            if (mHooked.Count > 64) mHooked.RemoveAt(0);
            return true;
        }

        private bool HookKeys(WindowBase win)
        {
            try
            {
                MethodInfo generic = typeof(UIManager).GetMethod("RegisterEvent",
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (generic == null)
                {
                    Bootstrap.Log("RegisterEvent not found by reflection");
                    return false;
                }
                MethodInfo bound = generic.MakeGenericMethod(typeof(UIEventArgs));
                UIEventHandler<UIEventArgs> handler = OnKeyDown;
                bound.Invoke(null, new object[] { win, kKeyDownEvent, handler });
                bound.Invoke(null, new object[] { win, kCharEvent, handler });
                uint hooked = HandleOf(win);
                string what = "?";
                try { what = win.GetType().Name; } catch { }
                Bootstrap.Log("key hook installed on " + what + " " + hooked);
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("key hook failed: " + ex.Message);
                return false;
            }
        }

        private void OnKeyDown(WindowBase sender, UIEventArgs args)
        {
            try
            {
                int type = Field(args, "mType");
                int key = Field(args, "mArg2");

                // Characters only matter while an edit field is open.
                if (type == (int)kCharEvent)
                {
                    if (!mTyping) return;
                    // Characters come through every hooked window, exactly as
                    // key-downs do - which typed "jackson" as "jjaacckkssoonn".
                    // The key-down path already deduplicated by frame; this one
                    // was missed.
                    if (key == mLastChar && mAttempts == mLastCharFrame) return;
                    mLastChar = key;
                    mLastCharFrame = mAttempts;
                    if (mCasEditing != CasField.None)
                    {
                        if (key >= 32 && key <= 0xFFFF)
                        {
                            mCasBuffer += (char)key;
                            Bootstrap.Say(CharWord((char)key));
                        }
                        return;
                    }
                    TypeCharacter(key);
                    return;
                }

                // One press can arrive through more than one hooked window,
                // because the event passes through both. Same key, same frame,
                // one action.
                if (key == mLastKey && mAttempts == mLastKeyFrame) return;
                mLastKey = key;
                mLastKeyFrame = mAttempts;

                // Debug: every key, with where the cursor was. Not while typing
                // (that would put names and text into the log keystroke by
                // keystroke).
                if (!mTyping && !mQuietKeys)
                {
                    Bootstrap.Log("key " + KeyName(key) + " mods " + Field(args, "mArg3") +
                                  " on " + (mScreenName ?? (mIsModal ? "dialog" : "screen")) +
                                  " at " + (mIndex + 1) + "/" + mItems.Count +
                                  (mItems.Count > mIndex && mIndex >= 0 ? " [" + mItems[mIndex].Kind + "]" : ""));
                }

                // While an edit field has focus the game needs every key, so
                // only Escape is ours - it is the way back out.
                if (mTyping)
                {
                    if (mCasEditing != CasField.None)
                    {
                        if (key == kVkReturn) { CommitCasEdit(); return; }
                        if (key == kVkEscape)
                        {
                            mTyping = false;
                            mCasEditing = CasField.None;
                            Bootstrap.Say("Cancelled.");
                            return;
                        }
                        if (key == kVkBack && mCasBuffer.Length > 0)
                        {
                            char gone = mCasBuffer[mCasBuffer.Length - 1];
                            mCasBuffer = mCasBuffer.Substring(
                                0, mCasBuffer.Length - 1);
                            Bootstrap.Say("Deleted " + CharWord(gone) +
                                          (mCasBuffer.Length == 0 ? ", empty" : ", " + mCasBuffer));
                        }
                        else if (key == kVkBack) Bootstrap.Say("Empty");
                        return;
                    }
                    if (key == kVkReturn && mSearchTyping)
                    {
                        // The search box: Enter finishes typing AND searches.
                        // Ours alone: the dialog's own Enter would press OK
                        // a second time.
                        MarkHandled(args);
                        StopTyping();
                        mSearchTyping = false;
                        PressDialogOk();
                        return;
                    }
                    if (key == kVkEscape || key == kVkReturn) { StopTyping(); mSearchTyping = false; return; }
                    // Tab or Shift+Tab leaves the field, as Sims 4 Access.
                    if (key == 9)
                    {
                        MarkHandled(args);
                        StopTyping();
                        mSearchTyping = false;
                        bool backTab = (Field(args, "mArg3") & 1) != 0 || Held(mShiftAt);
                        Move(backTab ? -1 : 1);
                        return;
                    }
                    if (key == kVkBack) { Backspace(); return; }
                    return;
                }

                // Ctrl+Alt+Space: the live-mode scanner on or off. Off, the
                // game has its arrow keys, Enter, Space and the rest back in
                // live mode; dialogs, pie menus and readouts still work.
                int mods = Field(args, "mArg3");
                // Modifier keys arrive as presses of their own (Alt repeats
                // while held), but the following key's arg3 does NOT carry
                // them: a real Ctrl+Alt+Space came through as plain Space and
                // opened the pie menu. So remember when each was last pressed.
                if (NoteModifier(key)) return;
                // Ctrl+Alt+Space, but forgiving: Windows does not always deliver
                // both modifiers (one try sent Ctrl alone before the Space; the
                // Alt key-down never came), so Ctrl or Alt with Space counts.
                bool ctrlAlt = (mods >= 0 && (mods & 6) != 0) || Held(mCtrlAt) || Held(mAltAt);
                bool toggle = key == kVkSpace && ctrlAlt;
                // Ctrl+Alt + a letter or digit: Sims 4 Access's shortcuts. Both
                // modifiers are required here (by arg3 or by the press record):
                // Ctrl alone with these letters is the game's (Ctrl+Z undo,
                // Ctrl+F quarter tiles, Ctrl+G slots...).
                bool ctrlHeld = (mods >= 0 && (mods & 2) != 0) || Held(mCtrlAt);
                bool altHeld = (mods >= 0 && (mods & 4) != 0) || Held(mAltAt);
                if (ctrlHeld && altHeld && key != kVkSpace && CtrlAltKey(key))
                {
                    MarkHandled(args);
                    mOtherKeyAt = DateTime.Now;
                    return;
                }
                // For these two only the modifiers the key itself carries count:
                // a stray Alt (Alt+Tab, say) a moment before an ordinary R must
                // not turn it into Alt+R. Alt+N arrives as "mods 4".
                bool argCtrl = mods >= 0 && (mods & 2) != 0;
                bool argAlt = mods >= 0 && (mods & 4) != 0;
                bool argShift = mods >= 0 && (mods & 1) != 0;
                // Ctrl+Shift+N: Sims 4 Access's needs key, read at once.
                if (argCtrl && argShift && !argAlt && key == kVkN && !mTyping && !mIsModal)
                {
                    MarkHandled(args);
                    mOtherKeyAt = DateTime.Now;
                    Bootstrap.Say(Hub.Readout("needs"));
                    return;
                }
                // Ctrl+Shift+Space: look mode on or off (a key the game leaves free).
                if (key == kVkSpace && (argCtrl || Held(mCtrlAt)) && (argShift || Held(mShiftAt)) && !argAlt && !mTyping && !mIsModal)
                {
                    MarkHandled(args);
                    mOtherKeyAt = DateTime.Now;
                    if (!LookMode.Active && InBuildOrBuyMode()) Bootstrap.Say("Look mode is for live mode. The build cursor, Ctrl+Alt+B, does this in buy and build mode.");
                    else LookMode.Toggle();
                    return;
                }
                // Alt + a letter: Sims 4 Access Plus's keys.
                if (argAlt && !argCtrl && !argShift && !ctrlHeld && !mTyping && AltKey(key))
                {
                    MarkHandled(args);
                    mOtherKeyAt = DateTime.Now;
                    return;
                }
                // Read before this key becomes "the last ordinary key".
                mShiftOnlyForKey = ModifiersHeld(false, false, true);
                if (ctrlAlt || mShiftOnlyForKey)
                {
                    Bootstrap.Log("modifiers for " + KeyName(key) + ": arg3 " + mods +
                                  (ctrlAlt ? ", ctrl+alt" : "") + (mShiftOnlyForKey ? ", shift" : ""));
                }
                mOtherKeyAt = DateTime.Now;
                if (toggle)
                {
                    MarkHandled(args);
                    mScannerOff = !mScannerOff;
                    Bootstrap.Log("scanner " + (mScannerOff ? "off" : "on"));
                    Bootstrap.Say(mScannerOff ? "Scanner off. The game has the arrow keys. Ctrl+Space turns it back on." : "Scanner on.");
                    if (!mScannerOff) mSurfaceHandle = 0u;   // read where we are
                    return;
                }
                // Look mode owns the arrows, Space, Home, [ and ] while it is on,
                // unless a menu or the game's pie menu is open over the world.
                if (LookMode.Active && !mIsModal && mHub == null && mPie == null && mBuy == null && !mTyping)
                {
                    bool pieUp = false;
                    try { pieUp = Sims3.UI.Hud.PieMenu.IsVisible; } catch { }
                    if (InBuildOrBuyMode() || Who.Active() == null) LookMode.Stop();
                    else if (!pieUp && LookMode.Key(key, (mods >= 0 && (mods & 1) != 0) || mShiftOnlyForKey))
                    {
                        MarkHandled(args);
                        return;
                    }
                }
                // The build cursor owns its keys while it is on.
                if (CursorActive() && CursorKey(key, mods))
                {
                    MarkHandled(args);
                    return;
                }
                // Tab in the trait picker: finish - accept these traits, close
                // the picker, back to the Create-a-Sim steps (on step 3).
                if (key == 9 && TraitPickerScreen.IsOpen())
                {
                    MarkHandled(args);
                    Bootstrap.Log("trait picker: Tab accepts");
                    Bootstrap.Say("Traits done.");
                    PressDialogOk();
                    return;
                }
                // Tab and Shift+Tab, as Sims 4 Access: in menus and dialogs the
                // next and previous control; from the world (scanner on or
                // off) into the game's own controls - speed, modes, panels,
                // phone - and through them.
                if (key == 9 && !mTyping)
                {
                    bool back = (mods >= 0 && (mods & 1) != 0) || mShiftOnlyForKey;
                    MarkHandled(args);
                    if (mHudBrowse) HudStep(back ? -1 : 1);
                    else if (InModMenu() || mIsModal || (!mScanner && mItems.Count > 0)) Move(back ? -1 : 1);
                    else if (mScanner) StartHudBrowse(back);
                    return;
                }
                if (mHudBrowse && HudKey(key, args)) return;
                // Numpad (Sims 4 Access's optional numpad, NumLock on) in menus
                // and dialogs: 4 previous, 6 next, 5 activate, 8 read, decimal back.
                if ((key == 100 || key == 101 || key == 102 || key == 104 || key == 110) &&
                    (InModMenu() || mIsModal || (!mScanner && mItems.Count > 0)))
                {
                    MarkHandled(args);
                    switch (key)
                    {
                        case 100: Move(-1); break;
                        case 102: Move(1); break;
                        case 101: Activate(); break;
                        case 104: Bootstrap.Say(mItems.Count > 0 ? Current() : "Nothing here."); break;
                        case 110: if (!MenuBack(false)) Bootstrap.Say("Nothing to go back to."); break;
                    }
                    return;
                }
                if (mScannerOff && mScanner && mPie == null && mBuy == null && !mIsModal &&
                    (key == kVkUp || key == kVkDown || key == kVkLeft || key == kVkRight ||
                     key == kVkHome || key == kVkEnd || key == kVkReturn || key == kVkSpace ||
                     key == kVkBack || key == kVkPageUp || key == kVkPageDown))
                {
                    // Not handled: the game acts on it as normal. But say why
                    // nothing is read, now and then - switched off by accident
                    // the scanner just seemed broken.
                    if ((key == kVkUp || key == kVkDown || key == kVkLeft || key == kVkRight) &&
                        (DateTime.Now - mOffReminderAt).TotalSeconds > 20)
                    {
                        mOffReminderAt = DateTime.Now;
                        Bootstrap.Say("Scanner is off. Ctrl+Space turns it on.");
                    }
                    return;
                }

                // Escape: back one level in the mod's own menus (Sims 4
                // Access's catalog tree); anywhere else it is the game's key -
                // dialogs close, buy mode ends - and the mod stays out of it.
                if (key == kVkEscape)
                {
                    if (InModMenu() && MenuBack(true)) MarkHandled(args);
                    return;
                }

                // Consume the key so the GAME does not act on it as well.
                // Modal dialogs map Enter to their OK trigger, so every Enter
                // was doing two things: what we asked, and the dialog's default
                // button. On the login prompt that default is "Return to Menu",
                // which is why the checkbox toggled correctly and the dialog
                // vanished anyway, and why "Continue Without Log In" could never
                // work. UIEventArgs keeps the flag in a protected mHandled.
                // The scanner must never be gone while there is a Sim to
                // play. If the list is empty when a navigation key arrives -
                // whatever left it that way - rebuild it now rather than say
                // "Nothing here" and wait for a screen change that may not come.
                if (mItems.Count == 0 && !mScannerOff &&
                    (key == kVkUp || key == kVkDown || key == kVkLeft || key == kVkRight ||
                     key == kVkHome || key == kVkEnd || key == kVkReturn || key == kVkBack) &&
                    RecoverScanner())
                {
                    MarkHandled(args);
                    return;
                }

                if (LiveKey(key, args)) return;

                if (key == kVkUp || key == kVkDown || key == kVkHome ||
                    key == kVkEnd || key == kVkReturn ||
                    key == kVkSpace || key == kVkF6 || key == kVkF7 ||
                    key == kVkF8 ||
                    key == kVkLeft || key == kVkRight || key == kVkBack)
                {
                    MarkHandled(args);
                }

                switch (key)
                {
                    case kVkUp:
                        Move(-1);
                        break;
                    case kVkDown:
                        Move(1);
                        break;
                    case kVkLeft:
                        Adjust(-1);
                        break;
                    case kVkRight:
                        Adjust(1);
                        break;
                    case kVkHome:
                    case kVkEnd:
                        if (mItems.Count == 0) break;
                        if (InScannerProper() && !mScanInCategory)
                        {
                            // First or last category.
                            List<string> cats = ScanGroups();
                            string want = key == kVkHome ? cats[0] : cats[cats.Count - 1];
                            for (int i = 0; i < mItems.Count; i++)
                            {
                                if ((mItems[i].Group ?? "") == want) { mIndex = i; break; }
                            }
                            Bootstrap.Say(ScanCategoryWords());
                            break;
                        }
                        if (InScannerProper())
                        {
                            // First or last type (Objects), or first or last item.
                            string g = mItems[mIndex].Group ?? "";
                            if (mScanDepth == 1 && HasTypes(g))
                            {
                                List<string> types = TypesIn(g);
                                mScanType = key == kVkHome ? types[0] : types[types.Count - 1];
                                for (int i = 0; i < mItems.Count; i++)
                                {
                                    if ((mItems[i].Group ?? "") == g && mItems[i].Subgroup == mScanType) { mIndex = i; break; }
                                }
                            }
                            else
                            {
                                List<int> at = ScanIndices();
                                mIndex = key == kVkHome ? at[0] : at[at.Count - 1];
                            }
                            Bootstrap.Say(ScanSay());
                            break;
                        }
                        if (mScanner)
                        {
                            int first, last;
                            GroupBounds(mIndex, out first, out last);
                            mIndex = key == kVkHome ? first : last;
                        }
                        else
                        {
                            mIndex = key == kVkHome ? 0 : mItems.Count - 1;
                        }
                        Bootstrap.Say(Current());
                        break;
                    case kVkReturn:
                        // In the scanner's category list, Enter goes into the
                        // category; on an item it opens its interactions.
                        if (InScannerProper() && mItems.Count > 0 &&
                            (mScanDepth == 0 || (mScanDepth == 1 && HasTypes(mItems[mIndex].Group ?? ""))))
                            ScannerEnterCategory();
                        else Activate();
                        break;
                    case kVkSpace:
                        // In the scanner Space repeats speech (Sims 4 Access);
                        // elsewhere it toggles, Enter activates - the convention
                        // every screen reader user already has in their fingers.
                        if (InScannerProper() && mItems.Count > 0)
                        {
                            Bootstrap.Say(ScanSay());
                            break;
                        }
                        Toggle();
                        break;
                    case kVkF7:
                        // Pause everything this mod does to the game, without
                        // unloading it - so speech can guide you right up to the
                        // moment of the test and then get out of the way.
                        //
                        // This exists because "does the world load without the
                        // mod?" has been unanswerable: removing the mod removes
                        // the speech needed to reach the button. Suspicion falls
                        // on our tree walk, because GetChildByIndex goes through
                        // WrapperFromHandle, which DESTROYS any window whose
                        // class it does not recognise - harmless on the stock
                        // main menu, potentially fatal on a loading screen full
                        // of custom controls.
                        mPaused = !mPaused;
                        Bootstrap.Log(mPaused ? "PAUSED by F7" : "resumed by F7");
                        Bootstrap.Say(mPaused
                            ? "Sims 3 Access paused. Press F7 again to resume."
                            : "Sims 3 Access resumed.");
                        break;
                    case kVkF8:
                        Watch.ToggleFollow();
                        break;
                    case kVkF6:
                        // Dump the whole tree of whatever is on screen. Guessing
                        // class names from the decompiled source does not scale
                        // to every screen in the game; looking at the actual
                        // tree does, and this is how each new screen gets read
                        // the first time.
                        DumpTree();
                        LogItems();
                        Bootstrap.Say("Screen structure written to the log.");
                        break;
                    case kVkBack:
                        GoBack();
                        break;
                    case kVkPageUp:
                    case kVkPageDown:
                        // Sims 4 Access: jump to the previous or next subcategory.
                        if (InScannerProper())
                        {
                            MarkHandled(args);
                            ScannerJump(key == kVkPageDown ? 1 : -1);
                        }
                        break;
                    // Escape is not handled here at all: it is the GAME's key
                    // again (close panels, the options menu). Lists that change
                    // in place refresh themselves (RefreshSoon) instead.
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("key handling failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Rebuild the scanner from the live screen right now, without waiting
        /// for the next tick. Only when playing - on menus there is no scanner
        /// to fall back to, and a genuine empty dialog is handled by the tick.
        /// </summary>
        private bool RecoverScanner()
        {
            Sims3.Gameplay.Actors.Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null) return false;

            WindowBase top = null;
            try { top = UIManager.GetUITopWindow(); } catch { }
            if (top == null) return false;

            if (mIsModal && mMenu != null)
            {
                mEmptyModal = HandleOf(mMenu);
                mEmptyModalCount = 5;
            }
            mPie = null;
            mBuy = null;
            mIsModal = false;
            mMenu = top;
            mIndex = 0;
            mSpokenGroup = null;
            HookKeysOnce(top);
            Rescan();
            if (mItems.Count == 0) return false;
            mSurfaceHandle = HandleOf(top);
            Bootstrap.Log("scanner recovered after an empty screen");
            Bootstrap.Say("Scanner. " + Current());
            return true;
        }

        private uint mEmptyModal;
        private int mEmptyModalCount;

        private uint mHiddenModal;
        private DateTime mHiddenSince;
        private uint mHiddenLogged;
        private uint mHiddenReleased;

        /// <summary>
        /// A modal window that is not being drawn. Log it once; release it with
        /// UIManager.EndModal if it is still there after 30 seconds and is not a
        /// progress dialog or part of a save.
        /// </summary>
        private void WatchHiddenModal(WindowBase win)
        {
            uint handle = HandleOf(win);
            if (handle == 0u || handle == mHiddenReleased) return;
            if (handle != mHiddenModal)
            {
                mHiddenModal = handle;
                mHiddenSince = DateTime.Now;
            }

            if (mHiddenLogged != handle)
            {
                mHiddenLogged = handle;
                Bootstrap.Log("=== hidden modal window " + handle + " ===");
                Bootstrap.Log("  is progress dialog: " + IsProgressDialog(win));
                DumpHidden(win, 1);
            }

            if ((DateTime.Now - mHiddenSince).TotalSeconds < 30) return;
            if (IsProgressDialog(win))
            {
                Bootstrap.Log("hidden modal " + handle + " is the progress dialog; leaving it");
                mHiddenReleased = handle;
                return;
            }
            try
            {
                if (Responder.Instance.OptionsModel.IsInSaveGameState())
                {
                    return;
                }
            }
            catch
            {
            }

            mHiddenReleased = handle;
            try
            {
                bool ended = UIManager.EndModal(win);
                Bootstrap.Log("released hidden modal " + handle + " with EndModal: " + ended +
                              "; modal now " + HandleOf(UIManager.GetModalWindow()));
            }
            catch (Exception ex)
            {
                Bootstrap.Log("EndModal on hidden modal failed: " + ex.Message);
            }
        }

        /// <summary>Is this window the one ProgressDialog.sDialog is showing?</summary>
        private static bool IsProgressDialog(WindowBase win)
        {
            try
            {
                FieldInfo f = typeof(ProgressDialog).GetField("sDialog",
                    BindingFlags.NonPublic | BindingFlags.Static);
                object dialog = f == null ? null : f.GetValue(null);
                if (dialog == null) return false;
                FieldInfo w = typeof(ModalDialog).GetField("mModalDialogWindow",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                WindowBase shown = w == null ? null : w.GetValue(dialog) as WindowBase;
                return shown != null && HandleOf(shown) == HandleOf(win);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Everything in a window, visible or not, for the log.</summary>
        private void DumpHidden(WindowBase win, int depth)
        {
            if (win == null || depth > 8) return;
            for (uint i = 0; i < 60; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                string kind = "?", caption = "";
                uint id = 0;
                bool shown = false;
                try { kind = child.GetType().Name; } catch { }
                try { caption = Words.Clean(child.Caption); } catch { }
                try { id = child.ID; } catch { }
                try { shown = child.Visible; } catch { }
                Bootstrap.Log(new string(' ', depth * 2) + kind + " id=" + id +
                              (shown ? "" : " hidden") +
                              (string.IsNullOrEmpty(caption) ? "" : ": " + caption));
                DumpHidden(child, depth + 1);
            }
        }

        /// <summary>
        /// The live-mode readout keys, all Shift + letter. Returns true when the
        /// key was ours. Plain letters are never touched: every one of them
        /// already does something in the game.
        /// </summary>
        private bool LiveKey(int key, UIEventArgs args)
        {
            if (key != kVkP && key != kVkM && key != kVkI && key != kVkN && key != kVkK &&
                key != kVkT && key != kVkH && key != kVkR && key != kVkJ && key != kVkB &&
                key != kVkU && key != kVkL)
            {
                return false;
            }

            // Modifier flags sit in mArg3, the same layout the game's own
            // UIMouseEventArgs.Modifiers reads (Shift 1, Control 2, Alt 4).
            // Exactly Shift: Ctrl or Alt with these letters are game debug keys.
            int mods = Field(args, "mArg3");
            if (mLoggedMods < 6)
            {
                mLoggedMods++;
                Bootstrap.Log("readout key " + key + " modifiers " + mods);
            }
            // arg3 first; the press record when arg3 does not carry it (old
            // logs show Shift+J arriving as "modifiers 0").
            bool shiftOnly = (mods >= 0 && (mods & 7) == 1) || mShiftOnlyForKey;
            if (!shiftOnly) return false;

            if (mIsModal && mItems.Count > 0) return false;
            // Shift+L searches the catalogue from live mode AND from the game's
            // buy mode (it is free in both per the trigger maps).
            if (key == kVkL)
            {
                MarkHandled(args);
                StartCatalogSearch();
                return true;
            }
            // Live mode only. Buy and Build use their own tools on these
            // letters (and Shift+M moves objects between slots there).
            try
            {
                if (Responder.Instance.InBuyMode || Responder.Instance.InBuildMode) return false;
            }
            catch
            {
            }

            Sims3.Gameplay.Actors.Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null) return false;

            MarkHandled(args);
            switch (key)
            {
                case kVkL: StartCatalogSearch(); break;
                case kVkP: OpenPhone(); break;
                case kVkB: OpenBuy(); break;
                case kVkU: Bootstrap.Say(Notices.Recent()); break;
                case kVkM: Bootstrap.Say(Readouts.Mood(sim)); break;
                case kVkI: Bootstrap.Say(Readouts.Info(sim)); break;
                case kVkN: Bootstrap.Say(Readouts.Needs(sim)); break;
                case kVkK: Bootstrap.Say(Readouts.Skills(sim)); break;
                case kVkT: Bootstrap.Say(Readouts.Traits(sim)); break;
                case kVkH: Bootstrap.Say(Readouts.Wishes(sim)); break;
                case kVkR: Bootstrap.Say(Readouts.Relationships(sim)); break;
                case kVkJ: Bootstrap.Say(Readouts.Job(sim)); break;
            }
            return true;
        }

        private int mLoggedMods;

        /// <summary>
        /// Move to the start of the next or previous section, saying which
        /// section it is. Wraps, so a section is always reachable in one
        /// direction or the other without counting.
        /// </summary>
        private void JumpGroup(int direction)
        {
            if (mItems.Count == 0) return;

            string here = mItems[mIndex].Group ?? "";
            int at = mIndex;

            // Step off the current section first, then to the start of the one
            // we land in - otherwise going back would stop at the item above,
            // which is the end of the previous section rather than its start.
            for (int steps = 0; steps < mItems.Count; steps++)
            {
                at += direction;
                if (at < 0) at = mItems.Count - 1;
                if (at >= mItems.Count) at = 0;
                string group = mItems[at].Group ?? "";
                if (group == here) continue;

                if (direction < 0)
                {
                    while (at > 0 && (mItems[at - 1].Group ?? "") == group) at--;
                }
                mIndex = at;
                Bootstrap.Say(Current());
                return;
            }

            Bootstrap.Say("Only one section here.");
        }

        private void Move(int delta)
        {
            if (mItems.Count == 0)
            {
                // Mostly heard in the gap after a loading screen, while the
                // town finishes setting up and nothing is drawn yet.
                Bootstrap.Say(mAwaitingWorld ? "Still setting up the town, please wait."
                                             : "Nothing to read yet. If the game is loading, please wait.");
                return;
            }
            if (mScanner && !mScanInCategory && InScannerProper())
            {
                // At the category list, Up and Down move between categories.
                ScannerMoveCategory(delta);
                return;
            }
            if (mScanner && InScannerProper())
            {
                // Inside a category: between its types (Objects), or its items,
                // wrapping at the ends.
                ScannerMoveInside(delta);
                return;
            }
            if (mScanner)
            {
                int first, last;
                GroupBounds(mIndex, out first, out last);
                mIndex += delta;
                if (mIndex < first) mIndex = last;
                if (mIndex > last) mIndex = first;
                Bootstrap.Say(Current());
                return;
            }
            mIndex += delta;
            if (mIndex < 0) mIndex = mItems.Count - 1;
            if (mIndex >= mItems.Count) mIndex = 0;
            // Landing on a save selects it in the game, so Delete and Copy
            // know which one is meant - and say so.
            if (mItems[mIndex].Kind == "MainMenuSave") MainMenuScreen.Focus(mItems[mIndex], mItems);
            Bootstrap.Say(Current());
        }

        /// <summary>The first and last index of the category holding this item.</summary>
        private void GroupBounds(int at, out int first, out int last)
        {
            string group = mItems[at].Group ?? "";
            first = at;
            last = at;
            while (first > 0 && (mItems[first - 1].Group ?? "") == group) first--;
            while (last < mItems.Count - 1 && (mItems[last + 1].Group ?? "") == group) last++;
        }

        /// <summary>
        /// Rebuild the scanner and put the cursor back on what it was on. Things
        /// move while you play - Sims walk, food gets eaten - so every category
        /// change starts from a fresh look rather than a stale one.
        /// </summary>
        private void RefreshScanner()
        {
            if (mItems.Count == 0) return;
            mRestoreGroup = mItems[mIndex].Group;
            mRestoreText = mItems[mIndex].Text;
            mRestoreObj = mItems[mIndex].Obj;
            Rescan();
        }

        /// <summary>
        /// After a re-read, back on the same thing. By the object itself
        /// first: the words carry the distance ("a step away", "further
        /// off"), so matching on them lost the place whenever anyone moved.
        /// </summary>
        private void RestoreScannerPlace()
        {
            if (mRestoreGroup == null) return;
            int fallback = -1;
            for (int i = 0; i < mItems.Count; i++)
            {
                if ((mItems[i].Group ?? "") != mRestoreGroup) continue;
                if (fallback < 0) fallback = i;
                if (mRestoreObj != null && ReferenceEquals(mItems[i].Obj, mRestoreObj)) { fallback = i; break; }
                if (mRestoreObj == null && mItems[i].Text == mRestoreText) { fallback = i; break; }
            }
            if (fallback >= 0) mIndex = fallback;
            mRestoreGroup = null;
            mRestoreText = null;
            mRestoreObj = null;
        }

        private object mRestoreObj;
        private object mScanMemObj;
        private string mScanMemGroup, mScanMemType;
        private int mScanMemDepth;
        private DateTime mScanMemAt = DateTime.MinValue;
        private DateTime mLastScanRefresh = DateTime.MinValue;
        private bool mQuietRescan;    // the scanner's own refresh: not logged

        private ScanScreen mScanData;

        /// <summary>
        /// The scanner's lists again - Sims who came and went, things moved -
        /// keeping the screen's own controls as they were and the cursor on
        /// the same thing. No walk of the window tree.
        /// </summary>
        private void QuietScannerRefresh()
        {
            if (mItems.Count == 0) return;
            DateTime began = DateTime.Now;
            if (mScanData == null) mScanData = new ScanScreen();
            List<Item> built;
            try { built = mScanData.Build(); }
            catch (Exception ex) { Bootstrap.Log("scanner refresh failed: " + ex.Message); return; }
            if (built == null || built.Count == 0) return;
            mRestoreGroup = mItems[mIndex].Group;
            mRestoreText = mItems[mIndex].Text;
            mRestoreObj = mItems[mIndex].Obj;
            foreach (Item it in mItems) if (it.Group == "Game screen") built.Add(it);
            mItems = built;
            RestoreScannerPlace();
            if (mIndex >= mItems.Count) mIndex = 0;
            double ms = (DateTime.Now - began).TotalMilliseconds;
            if (ms > 40) Bootstrap.Log("scanner refresh took " + (int)ms + " ms");
        }

        /// <summary>Back in the scanner after a dialog: the same category, type and item as before.</summary>
        private void RestoreScanMemory()
        {
            if (mScanMemGroup == null || (DateTime.Now - mScanMemAt).TotalMinutes > 10) return;
            int found = -1, first = -1;
            for (int i = 0; i < mItems.Count; i++)
            {
                if ((mItems[i].Group ?? "") != mScanMemGroup) continue;
                if (first < 0) first = i;
                object here = (object)mItems[i].Obj ?? mItems[i].Text;
                if (mScanMemObj != null && (ReferenceEquals(here, mScanMemObj) || Equals(here, mScanMemObj))) { found = i; break; }
            }
            if (first < 0) { mScanMemGroup = null; return; }     // that category has gone
            mIndex = found >= 0 ? found : first;
            mScanDepth = found >= 0 ? mScanMemDepth : Math.Min(mScanMemDepth, 1);
            mScanType = mScanMemType;
            if (mScanDepth == 2 && mItems[mIndex].Subgroup != mScanType) mScanDepth = 1;
            mSpokenGroup = mItems[mIndex].Group;
            mScanMemGroup = null;
        }

        private bool mScanner;
        private string mRestoreGroup;
        private string mRestoreText;
        private PieMenuState mPie;
        private BuyState mBuy;
        private int[] mBuyCursor = new int[4];

        private string Current()
        {
            if (mItems.Count == 0) return "Nothing here.";
            if (mIndex < 0 || mIndex >= mItems.Count) mIndex = 0;
            Item item = mItems[mIndex];
            if (mIsModal) SyncDialogSelection(item);

            // Say the section only when it changes. Prefixing every single
            // control with "Body Modifiers" is the kind of thing that makes a
            // screen reader exhausting to listen to.
            string prefix = "";
            if (!string.IsNullOrEmpty(item.Group) && item.Group != mSpokenGroup)
            {
                prefix = item.Group + ". ";
            }
            mSpokenGroup = item.Group;

            if (mScanner)
            {
                int first, last;
                GroupBounds(mIndex, out first, out last);
                return prefix + Sentence(item.Spoken) + " " +
                       (mIndex - first + 1) + " of " + (last - first + 1) + ".";
            }
            return prefix + Sentence(item.Spoken) + " " +
                   (mIndex + 1) + " of " + mItems.Count + ".";
        }

        private string mSpokenGroup;

        /// <summary>Left and right change a value; on anything else they move.</summary>
        private void Adjust(int direction)
        {
            if (mItems.Count == 0) return;
            Item item = mItems[mIndex];
            if (item.Kind == "ShopItem")
            {
                ShopScreen.Adjust(item, direction);
                return;
            }
            if (item.Kind == "CasVoice")
            {
                CasScreen.StepVoice(direction);
                RefreshInPlace();
                return;
            }
            if (item.Kind == "CasPitch")
            {
                CasScreen.StepPitch(direction);
                RefreshInPlace();
                return;
            }
            // The mod's own menus (catalogue, accessibility menu, interaction
            // menus, wish list, relationship box): Left goes back a level,
            // Right opens what can be opened and repeats anything else.
            if (InModMenu())
            {
                if (direction < 0) { if (!MenuBack(false)) Bootstrap.Say(Current()); }
                else if (IsOpener(item)) Activate();
                else Bootstrap.Say(Current());
                return;
            }
            // The scanner: Right goes into a category (or repeats an item),
            // Left goes back to the categories.
            if (mScanner && item.Slider == null)
            {
                if (direction < 0) { ScannerBack(); return; }
                if (mScanDepth == 0) { RefreshScanner(); ScannerEnterCategory(); }
                else if (mScanDepth == 1 && HasTypes(item.Group ?? "")) ScannerEnterCategory();
                else Bootstrap.Say(ScanSay());     // Right on an item repeats it
                return;
            }
            // The trait picker: Remove sits to the right of each chosen trait.
            if (item.Kind == "PickTrait" && direction > 0 && mIndex + 1 < mItems.Count &&
                mItems[mIndex + 1].Kind == "PickTraitRemove" && ReferenceEquals(mItems[mIndex + 1].Trait, item.Trait))
            {
                mIndex++;
                Bootstrap.Say(Current());
                return;
            }
            if (item.Kind == "PickTraitRemove" && direction < 0 && mIndex > 0 && mItems[mIndex - 1].Kind == "PickTrait")
            {
                mIndex--;
                Bootstrap.Say(Current());
                return;
            }
            if (item.Slider == null)
            {
                // Left and right used to be a second pair of up and down keys,
                // which wasted them. Jumping between sections is the standard
                // screen-reader move, and it is what makes a long screen
                // usable: the things worth acting on are one press away instead
                // of thirteen.
                JumpGroup(direction);
                return;
            }
            try
            {
                int lo = item.Slider.MinValue, hi = item.Slider.MaxValue;
                int span = hi - lo;
                int step = (span >= 20) ? span / 20 : 1;   // ~5% per press
                if (step < 1) step = 1;
                int now = item.Slider.Value + direction * step;
                if (now < lo) now = lo;
                if (now > hi) now = hi;
                item.Slider.Value = now;
                int pct = (span > 0) ? ((now - lo) * 100 / span) : 0;
                string setting = null;
                try { if (item.ValueText != null) setting = Words.Clean(item.ValueText.Caption); } catch { }
                Bootstrap.Say(string.IsNullOrEmpty(setting) ? pct + " percent" : setting + ", " + pct + " percent");
                Bootstrap.Log("slider " + item.Text + " -> " + now +
                              " (" + lo + ".." + hi + ")");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("slider adjust failed: " + ex.Message);
                Bootstrap.Say("Could not adjust that.");
            }
        }

        /// <summary>Re-read the current screen into the item list.</summary>
        private void Rescan()
        {
            mRescanStart = DateTime.Now;
            mCollectCut = false;
            mItems = new List<Item>();
            mGrid = null;

            // Read the UI first: a provider may need the screen text to know
            // whether it applies, and dialogs are always handled this way.
            if (mMenu != null) Collect(mMenu, 0, null);
            FixSliderLabels();

            // A "Don't Show this Message Again" box sits first in the tree, so
            // the login prompt opened on it and the question itself was never
            // heard. Read the message and the real choices first.
            if (mIsModal)
            {
                List<Item> boxes = mItems.FindAll(IsDoNotShowAgain);
                foreach (Item box in boxes) box.Kind = "Checkbox";
                if (boxes.Count > 0 && boxes.Count < mItems.Count)
                {
                    mItems.RemoveAll(IsDoNotShowAgain);
                    mItems.AddRange(boxes);
                }
            }

            // An open pie menu owns the list until the player backs out of it:
            // it is a deliberate choice they made, and outranks whatever the
            // screen providers would say.
            mScanner = false;
            // The accessibility menu outranks everything but a dialog.
            if (mHub != null && !mIsModal)
            {
                mItems = Hub.Items(mHub, mScannerOff);
                mScreenName = "Accessibility menu";
                if (mIndex >= mItems.Count) mIndex = 0;
                return;
            }
            if (mBuy != null && !mIsModal)
            {
                List<Item> buying = Buy.Items(mBuy);
                if (buying.Count > 0)
                {
                    mItems = buying;
                    mScreenName = "Buy";
                    if (mIndex >= mItems.Count) mIndex = 0;
                    return;
                }
            }
            if (mPie != null && !mIsModal)
            {
                List<Item> doable = PieTree.Items(mPie);
                if (doable.Count > 0)
                {
                    mItems = doable;
                    mScreenName = mPie.Title;
                    if (mIndex >= mItems.Count) mIndex = 0;
                    return;
                }
                mPie = null;
            }
            // The build cursor: nothing else is read while it is on, unless a
            // menu the player opened over it (above) is showing.
            if (CursorActive())
            {
                Item c = new Item();
                c.Kind = "Info";
                c.Text = "Build cursor on. Escape turns it off";
                mItems = new List<Item>();
                mItems.Add(c);
                mIndex = 0;
                mScreenName = "Build cursor";
                return;
            }

            // Providers normally stand aside for dialogs, which are read as
            // they are. The shop is the exception: read raw, its store and cart
            // are two tables of rows with no way to say "three of these".
            if (!mIsModal || ShopScreen.IsOpen() || TraitPickerScreen.IsOpen())
            {
                List<Item> built;
                IScreen screen = Screens.Build(out built);
                if (screen != null && built != null && built.Count > 0)
                {
                    // MERGE, never replace. A provider supplies the CONTENT of
                    // a screen; the screen's own buttons are its ACTIONS and
                    // must survive - replacing outright once threw away the
                    // Play button and left no way to start the game.
                    bool scanner = screen is ScanScreen;
                    List<Item> merged = new List<Item>(built);
                    for (int i = 0; i < mItems.Count; i++)
                    {
                        Item ui = mItems[i];
                        if (string.IsNullOrEmpty(ui.Text)) continue;
                        if (ui.Text.StartsWith("unlabelled")) continue;
                        // The shop rebuilds its tables itself; the raw rows would
                        // only repeat them without quantities.
                        if (screen is ShopScreen && ui.Kind == "TableRow") continue;
                        // The save and town lists replace the main menu's
                        // thumbnail grid, town drop-down and icon Play button.
                        if (screen is MainMenuScreen && !MainMenuScreen.KeepAction(ui)) continue;
                        // The trait list replaces the picker's two scrolling
                        // grids, which only ever showed the rows in view.
                        if (screen is TraitPickerScreen && ui.Grid != null) continue;
                        // Game Setup: the family list replaces the picture
                        // buttons, the map and the HUD behind them.
                        if (screen is HouseholdChoiceScreen) continue;
                        if (screen is SimBinScreen && ui.Grid != null) continue;
                        // Create-a-Sim: only its own controls. The live-mode
                        // HUD behind it leaked in ("Toggle Visibility", which
                        // hides the interface, Lessons, Chatty, Store...).
                        if (screen is CasScreen && !InsideCas(ui.Target ?? ui.Window)) continue;
                        // The relationship choices replace the box's own radio
                        // buttons, which only make sense with a mouse.
                        if (screen is FamilyScreen && FamilyScreen.IsChoosing()) continue;
                        // In the scanner, whole sentences on screen are kept too:
                        // lesson prompts ("Would you like to learn more about
                        // Time Control?") are not dialogs, and their Yes and
                        // Never buttons mean nothing without the question.
                        bool sentence = scanner && ui.Text.Length > 40;
                        if (!ui.Clickable && !sentence) continue;
                        // Keep the screen's own section heading ("Body
                        // Modifiers", "Skin Tone") where it has one: one flat
                        // "Actions" list of 37 mixed controls had no shape.
                        if (scanner) ui.Group = "Game screen";
                        else if (screen is CasScreen && CasScreen.Picking)
                        {
                            // A sub-list is open: only its choices. Still read
                            // each button, so the gender and age buttons are known.
                            CasScreen.RawGroup(ui);
                            continue;
                        }
                        else if (screen is CasScreen)
                        {
                            // Into the step it belongs to, or left out.
                            string step = CasScreen.RawGroup(ui);
                            if (step == null) continue;
                            ui.Group = step;
                        }
                        else if (string.IsNullOrEmpty(ui.Group)) ui.Group = "Actions";
                        merged.Add(ui);
                    }
                    if (screen is CasScreen && !CasScreen.Picking) merged = CasScreen.Order(merged);
                    if (screen is TraitPickerScreen)
                    {
                        // When the picker closes, Create-a-Sim reopens on step 3.
                        mReturnToKind = "CasTraits";
                        // The picker's Accept and Cancel are its finish step.
                        foreach (Item ui in merged) if (ui.Group == "Actions") ui.Group = "Finish: Accept keeps these traits";
                    }
                    mItems = merged;
                    mScreenName = screen.Name;
                    // Arriving in the scanner from another screen starts at its
                    // category list, as Sims 4 Access does - unless it was only
                    // covered by a dialog a moment ago: then back where it was.
                    bool returning = scanner && !mWasScanner;
                    if (scanner && !mScanner && !mWasScanner) mScanInCategory = false;
                    mWasScanner = scanner;
                    mScanner = scanner;
                    if (scanner) RestoreScannerPlace();
                    if (returning) RestoreScanMemory();
                    if (!mQuietRescan) Bootstrap.Log("screen provider: " + screen.Name + ", " +
                                  built.Count + " from data, " +
                                  (merged.Count - built.Count) + " actions kept");
                }
            }

            if (mIndex >= mItems.Count) mIndex = 0;
            if (mItems.Count == 0) return;
            if (!mQuietRescan) Bootstrap.Log("=== menu: " + mItems.Count + " items === " + (mScreenName ?? (mIsModal ? "dialog" : "screen")) +
                          (mMenu == null ? "" : " [" + mMenu.GetType().Name + " " + HandleOf(mMenu) + "]") +
                          " read in " + (int)(DateTime.Now - mRescanStart).TotalMilliseconds + " ms");
            mHeardFirstMenu = true;
            // The full item list only when asked for (F6). Written on every
            // re-read it was nine lines in ten of the log - megabytes a day that
            // the game never deletes.
            if (!mDumpNextMenu) return;
            mDumpNextMenu = false;
            LogItems();
        }

        private bool mDumpNextMenu;

        /// <summary>Every item on the current screen, into the log.</summary>
        private void LogItems()
        {
            Bootstrap.Log("=== items: " + mItems.Count + " ===");
            for (int i = 0; i < mItems.Count; i++)
            {
                Bootstrap.Log("  [" + i + "] " +
                              (mItems[i].Clickable ? "clickable " : "text ") +
                              mItems[i].Kind + " id=" + mItems[i].Id +
                              (string.IsNullOrEmpty(mItems[i].Group)
                                  ? "" : " <" + mItems[i].Group + ">") +
                              ": " + mItems[i].Text);
            }
        }

        /// <summary>
        /// Find a VISIBLE window of this class. Visibility is the whole point:
        /// the MainMenu window still exists after Create-a-Sim loads, merely
        /// hidden, and searching by class alone kept finding it - so the mod
        /// announced "Main menu" while CAS was on screen.
        /// </summary>
        private WindowBase FindByType(WindowBase win, string typeName, int depth)
        {
            if (win == null || depth > kMaxDepth) return null;
            try { if (!win.Visible) return null; }
            catch { return null; }
            try { if (win.GetType().Name == typeName) return win; }
            catch { }
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                WindowBase hit = FindByType(child, typeName, depth + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>
        /// Arrows and thumbs of scrollbars and sliders: unnamed Buttons that
        /// only nudge the control they belong to. A slider is read and moved
        /// as one item with Left and Right, so its arrows are just noise
        /// ("unlabelled button 4, 5" beside every Create-a-Sim slider).
        /// </summary>
        private static bool InsideScrollbar(WindowBase win)
        {
            WindowBase w = win;
            for (int i = 0; i < 3 && w != null; i++)
            {
                try
                {
                    if (w is Scrollbar || w is Slider) return true;
                    w = w.Parent;
                }
                catch
                {
                    return false;
                }
            }
            return false;
        }

        // Each unlabelled button's place in the tree, once per session: what
        // it sits in says what it is, and that is what a label table needs.
        private readonly List<string> mAncestryLogged = new List<string>();

        private void LogAncestry(WindowBase win, string label)
        {
            if (mAncestryLogged.Count > 200) return;   // before the walk, not after
            try
            {
                string chain = label;
                WindowBase w = win;
                for (int i = 0; i < 5 && w != null; i++)
                {
                    string cap = null;
                    try { cap = Words.Clean(w.Caption); } catch { }
                    chain += " < " + w.GetType().Name + "#" + w.ID +
                             (string.IsNullOrEmpty(cap) || cap.Length > 30 ? "" : " '" + cap + "'");
                    w = w.Parent;
                }
                if (mAncestryLogged.Contains(chain) || mAncestryLogged.Count > 200) return;
                mAncestryLogged.Add(chain);
                Bootstrap.Log("unlabelled: " + chain);
            }
            catch
            {
            }
        }

        private void Collect(WindowBase win, int depth, WindowBase button)
        {
            Collect(win, depth, button, false, null);
        }

        /// <summary>
        /// Everything visible the player can act on, in tree order, each tied
        /// to the thing that should actually be pressed and to the section it
        /// sits under.
        /// </summary>
        private void Collect(WindowBase win, int depth, WindowBase button,
                             bool inGrid, string group)
        {
            if (win == null || depth > kMaxDepth || mItems.Count > 300) return;

            bool visible = true;
            try { visible = win.Visible; } catch { }
            if (!visible) return;

            // The town map's lot markers: hundreds of icon windows, read from
            // the game's data by the lot screens instead. Walking them froze
            // the game for six seconds after a town loaded.
            try { if (win.GetType().Name == "MapTagWin") return; } catch { }
            // And never more than half a second on one screen, whatever it holds.
            if ((DateTime.Now - mRescanStart).TotalMilliseconds > 500)
            {
                if (!mCollectCut) { mCollectCut = true; Bootstrap.Log("screen read cut short after 500 ms"); }
                return;
            }

            // A table is read by ROWS, never by cells, and its column headers
            // (sort buttons) are skipped - so nothing below it is walked.
            TableContainer table = win as TableContainer;
            if (table != null)
            {
                AddTableRows(table, group);
                return;
            }

            try
            {
                ItemGrid asItemGrid = win as ItemGrid;
                if (asItemGrid != null) { mGrid = asItemGrid; mSwatch = 0; }
                if (win is Grid || asItemGrid != null) inGrid = true;
            }
            catch
            {
            }

            // A Text that CONTAINS controls is a section heading. Kept as
            // context only, never as a stop: it is not something you can do
            // anything with, so landing on it is just another press.
            string heading = group;
            bool isHeading = false;
            try
            {
                if (win is Text)
                {
                    string h = Words.Clean(win.Caption);
                    if (!string.IsNullOrEmpty(h) && HasChildren(win))
                    {
                        heading = h;
                        isHeading = true;
                    }
                }
            }
            catch
            {
            }

            try
            {
                Slider slider = win as Slider;
                if (slider != null)
                {
                    string label = Words.Clean(win.TooltipText);
                    if (string.IsNullOrEmpty(label)) label = heading ?? "Slider";
                    Item s = new Item();
                    s.Window = win;
                    s.Target = win;
                    s.Slider = slider;
                    s.Text = label;
                    s.Kind = "Slider";
                    s.Group = heading;
                    try { s.Id = win.ID; } catch { }
                    mItems.Add(s);
                }
            }
            catch
            {
            }

            WindowBase self = button;
            bool isButton = false;
            try { isButton = win is Button; } catch { }
            // A scrollbar's arrows and thumb are Buttons with no text. They read
            // as "unlabelled button 2, 3, 4, 5" on every dialog with a long
            // message, and the text they scroll is read whole anyway.
            if (isButton && InsideScrollbar(win)) isButton = false;
            if (isButton)
            {
                self = win;
                uint id = 0;
                try { id = win.ID; } catch { }
                string label = Label(win, id);
                if (label.StartsWith("unlabelled")) LogAncestry(win, label);
                if (inGrid && label.StartsWith("unlabelled"))
                {
                    mSwatch++;
                    label = (string.IsNullOrEmpty(heading) ? "Option" : heading)
                            + " " + mSwatch;
                }
                // A household portrait: switch to that Sim with the mod's own
                // selection (the portrait reacts to a mouse-down, not a click).
                bool goHome;
                string portrait = SkewerName(win, out goHome);
                Sims3.Gameplay.Actors.Sim portraitSim = null;
                if (portrait != null)
                {
                    portraitSim = goHome ? null : SimNamed(portrait);
                    label = goHome ? "Send " + portrait + " home" : portrait + ", household portrait. Enter switches to them";
                }
                if (!AlreadyHave(label, self))
                {
                    Item b = new Item();
                    b.Window = win;
                    b.Target = win;
                    b.Text = label;
                    b.Kind = portraitSim != null ? "SelectSim" : "Button";
                    b.Sim = portraitSim;
                    b.Id = id;
                    b.Group = heading;
                    if (inGrid) b.Grid = mGrid;
                    mItems.Add(b);
                }
            }

            string kind = "?";
            try { kind = win.GetType().Name; } catch { }
            string text = null;
            try { text = win.Caption; } catch { }
            // An empty edit box has no caption, so the rule below skipped it -
            // and a fresh search box is exactly that. Every edit box is listed.
            bool isEdit = false;
            try { isEdit = win is TextEdit; } catch { }
            if (isEdit && string.IsNullOrEmpty(Words.Clean(text)))
            {
                if (!AlreadyHave("Empty", win))
                {
                    Item e = new Item();
                    e.Window = win;
                    e.Target = win;
                    e.Text = string.IsNullOrEmpty(heading) ? "Empty" : heading + ", empty";
                    e.Kind = "TextEdit";
                    e.Group = heading;
                    mItems.Add(e);
                }
                text = null;
            }
            if (!string.IsNullOrEmpty(text))
            {
                text = Words.Clean(text);
                if (isHeading) text = null;

                WindowBase target = self;
                if (target == null && inGrid)
                {
                    try { target = win.Parent; } catch { }
                    if (target == null) target = win;
                }
                if (!string.IsNullOrEmpty(text) && !AlreadyHave(text, target))
                {
                    Item item = new Item();
                    item.Window = win;
                    item.Target = target;
                    item.Text = text;
                    item.Kind = kind;
                    item.Group = heading;
                    if (inGrid) item.Grid = mGrid;
                    mItems.Add(item);
                }
            }

            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                Collect(child, depth + 1, self, inGrid, heading);
            }
        }

        /// <summary>
        /// Choose a lot, in two steps: aim, then click.
        ///
        /// WHY IT WORKS THIS WAY, because three simpler ideas were wrong.
        ///
        /// Lot.MoveIn cannot work here at all: at "choose a place to live" the
        /// player household DOES NOT EXIST yet. The household dump proved it -
        /// thirty-one households in town, every one a townie, and the Sim just
        /// created nowhere among them. The game only builds the household when
        /// the lot is committed, so there was never anything to move.
        ///
        /// Nor is there a lot to click in the UI: lots have no window and no
        /// map tag on this screen. Selection genuinely happens by picking a
        /// point in the 3D world, which is not a control a tree-walker can find.
        ///
        /// So: aim the camera at the lot, which puts it in the middle of the
        /// screen, and then click the middle of the screen. No projection maths
        /// is needed because we chose the one screen position we can always
        /// compute. The click itself is a REAL mouse click, performed by the
        /// companion - the one place in this design where synthesising input is
        /// right, because the target really is a place in the world rather than
        /// a widget.
        ///
        /// Two presses, not one: the first aims and says what is now centred,
        /// the second commits. That gives the camera time to arrive and gives
        /// the player a moment to change their mind.
        /// </summary>
        private void MoveInto(Item item)
        {
            Lot lot = item.Lot;
            if (lot == null) return;

            Household existing = null;
            try { existing = lot.Household; } catch { }
            if (existing != null)
            {
                Bootstrap.Say("That lot is already lived in. Choose an empty one.");
                return;
            }

            try
            {
                PlayFlowController controller = PlayFlowController.Singleton;
                if (controller == null)
                {
                    Bootstrap.Log("move in: no PlayFlowController");
                    Bootstrap.Say("Cannot choose a lot from here.");
                    return;
                }

                PlayFlowController.IFlow flow = CurrentFlow(controller);
                if (flow == null)
                {
                    Bootstrap.Log("move in: no current flow");
                    Bootstrap.Say("Cannot choose a lot from here.");
                    return;
                }

                // maptagType only changes the houseboat branch, and
                // mouseClickScreen only positions the zoom animation, so an
                // ordinary empty lot and the middle of the screen are right
                // for every case this screen offers.
                flow.MaptagSelected(lot.LotId,
                                    MaptagTypes.AvailableEmptyLot,
                                    new Vector2(0.5f, 0.5f));

                Bootstrap.Log("chose lot " + lot.LotId + ": " + item.Text);
                Bootstrap.Say("Chose " + item.Text + ".");

                // A purchase confirmation is about to open, so the screen is
                // about to change under us.
                mSurfaceHandle = 0u;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("choose lot failed: " + ex.Message);
                Bootstrap.Say("Could not choose that lot.");
            }
        }

        /// <summary>
        /// The flow that is actually running. ActivateFlow parks it in a
        /// private field; the public CASFlow property is only the right answer
        /// while Create-a-Sim is the flow in progress, so read the real one and
        /// keep the property as a fallback.
        /// </summary>
        private PlayFlowController.IFlow CurrentFlow(PlayFlowController controller)
        {
            try
            {
                FieldInfo f = typeof(PlayFlowController).GetField(
                    "mCurrentFlow",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null)
                {
                    PlayFlowController.IFlow flow =
                        f.GetValue(controller) as PlayFlowController.IFlow;
                    if (flow != null) return flow;
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("current flow lookup failed: " + ex.Message);
            }
            try { return controller.CASFlow; } catch { }
            return null;
        }

        /// <summary>
        /// Start the game on the lot just chosen. This is the same call the
        /// Play button makes - the button itself only appears once a lot is
        /// settled, and it is drawn rather than labelled, so offering the
        /// navigation directly is both simpler and more reliable than hunting
        /// for it in the tree.
        /// </summary>
        private void StartPlaying()
        {
            try
            {
                PlayFlowController controller = PlayFlowController.Singleton;
                if (controller == null)
                {
                    Bootstrap.Say("Cannot start the game from here.");
                    return;
                }

                ulong chosen = ulong.MaxValue;
                try { chosen = Responder.Instance.PlayFlowModel.SelectedLotId; }
                catch { }
                if (chosen == ulong.MaxValue)
                {
                    Bootstrap.Say("Choose a lot to live on first.");
                    return;
                }

                Bootstrap.Log("starting the game on lot " + chosen);
                Bootstrap.Say("Starting the game.");
                controller.OnNavigation(PlayFlowController.NavigationType.Play);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("start game failed: " + ex.Message);
                Bootstrap.Say("Could not start the game.");
            }
        }

        /// <summary>
        /// Dump every household with enough detail to identify the player's.
        /// Written once, when identification fails, rather than every frame.
        /// </summary>
        private void DescribeHouseholds()
        {
            if (mDescribedHouseholds) return;
            mDescribedHouseholds = true;
            try
            {
                Bootstrap.Log("");
                Bootstrap.Log("=== households present ===");
                int n = 0;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    n++;
                    string name = "?";
                    try { name = Words.Clean(h.Name); } catch { }
                    string home = "no home";
                    try { if (h.LotHome != null) home = "has a home"; } catch { }
                    int funds = -1;
                    try { funds = h.FamilyFunds; } catch { }

                    System.Text.StringBuilder who = new System.Text.StringBuilder();
                    int members = 0;
                    try
                    {
                        foreach (SimDescription sd in h.AllSimDescriptions)
                        {
                            if (sd == null) continue;
                            members++;
                            if (who.Length > 0) who.Append("; ");
                            string sn = "?";
                            try { sn = Words.Clean(sd.FullName); } catch { }
                            // IsSelectable lives on Sim, not SimDescription;
                            // IsNeverSelectable is the description-level flag.
                            bool npc = false;
                            try { npc = sd.IsNeverSelectable; } catch { }
                            bool hasSim = false;
                            try { hasSim = sd.CreatedSim != null; } catch { }
                            who.Append(sn);
                            who.Append(npc ? " (never selectable)" : " (playable)");
                            if (hasSim) who.Append(" [in world]");
                        }
                    }
                    catch (Exception ex)
                    {
                        who.Append("members unreadable: " + ex.Message);
                    }

                    Bootstrap.Log("  " + name + " | " + home + " | funds " +
                                  funds + " | " + members + " members | " + who);
                    if (n > 60) { Bootstrap.Log("  ...more"); break; }
                }
                Bootstrap.Log("=== " + n + " households ===");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("household dump failed: " + ex.Message);
            }
        }

        private bool mDescribedHouseholds;

        /// <summary>
        /// Put a chosen hairstyle or garment on the Sim.
        ///
        /// The list came from data, but DRESSING the Sim goes back through the
        /// catalogue grid, because the grid's own click handler does the real
        /// work - swapping the part, refreshing the model, firing the events
        /// the rest of CAS listens for. Reimplementing that would be guessing
        /// at a sequence the game already knows how to perform. The grid takes
        /// the CASPart as its cell tag, so we hand it the part the player
        /// picked and let it do its job.
        /// </summary>
        private void WearPart(Item item)
        {
            try
            {
                ItemGrid grid = FindPartsGrid(mMenu, 0);
                if (grid == null)
                {
                    Bootstrap.Log("wear: no catalogue grid on screen");
                    Bootstrap.Say("Could not apply that here.");
                    return;
                }

                // Find the cell whose tag is this part, so the grid receives
                // exactly what it would have received from a real click.
                WindowBase cell = null;
                object tag = null;
                foreach (ItemGridCellItem entry in grid.Items)
                {
                    if (entry.mTag == null) continue;
                    if (!(entry.mTag is Sims3.SimIFace.CAS.CASPart)) continue;
                    Sims3.SimIFace.CAS.CASPart p =
                        (Sims3.SimIFace.CAS.CASPart)entry.mTag;
                    try
                    {
                        if (p.Key != item.Part.Key) continue;
                    }
                    catch
                    {
                        continue;
                    }
                    cell = entry.mWin;
                    tag = entry.mTag;
                    break;
                }

                if (cell == null)
                {
                    Bootstrap.Log("wear: " + item.Text + " is not in the open grid");
                    Bootstrap.Say(item.Text +
                                  " is not in the list on screen right now.");
                    return;
                }

                RaiseItemEvent(grid, "ItemClicked", cell, tag);
                RaiseItemEvent(grid, "ItemDoubleClicked", cell, tag);
                Bootstrap.Log("wearing " + item.Text);
                Bootstrap.Say(item.Text + ", put on.");
                mSurfaceHandle = 0u;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("wear failed: " + ex.Message);
                Bootstrap.Say("Could not put that on.");
            }
        }

        /// <summary>The catalogue grid, wherever it is nested.</summary>
        private ItemGrid FindPartsGrid(WindowBase win, int depth)
        {
            if (win == null || depth > kMaxDepth) return null;
            try { if (!win.Visible) return null; }
            catch { return null; }
            ItemGrid grid = win as ItemGrid;
            if (grid != null)
            {
                try
                {
                    foreach (ItemGridCellItem entry in grid.Items)
                    {
                        if (entry.mTag is Sims3.SimIFace.CAS.CASPart) return grid;
                    }
                }
                catch
                {
                }
            }
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                ItemGrid hit = FindPartsGrid(child, depth + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>
        /// Type into a Create-a-Sim field. The text goes to the MODEL, not to a
        /// text box: CASModel.FirstName has a setter, so there is no window to
        /// focus and no keystroke routing to fight.
        /// </summary>
        private void StartCasEdit(Item item)
        {
            mCasEditing = item.CasField;
            mCasBuffer = "";
            mTyping = true;
            mEditing = null;
            Bootstrap.Say("Type the new value, then press enter.");
        }

        private void CommitCasEdit()
        {
            string value = mCasBuffer;
            mTyping = false;
            CasField field = mCasEditing;
            mCasEditing = CasField.None;
            if (string.IsNullOrEmpty(value))
            {
                Bootstrap.Say("Nothing typed; left unchanged.");
                return;
            }
            try
            {
                ICASModel m = Responder.Instance.CASModel;
                switch (field)
                {
                    case CasField.FirstName: m.FirstName = value; break;
                    case CasField.LastName: m.LastName = value; break;
                    case CasField.HouseholdName: m.HouseholdName = value; break;
                }
                Bootstrap.Log("CAS " + field + " set to " + value);
                Bootstrap.Say(value + ", set.");
                // Re-read in place, cursor still on this field - not a new
                // screen announced from the top.
                Rescan();
                for (int i = 0; i < mItems.Count; i++)
                {
                    if (mItems[i].Kind == "CasField" && mItems[i].CasField == field) { mIndex = i; break; }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("CAS set failed: " + ex.Message);
                Bootstrap.Say("Could not set that.");
            }
        }

        /// <summary>
        /// Step a fixed choice - gender, age - through its options. A list of
        /// two or seven things does not need a dialog: enter moves to the next
        /// and says what it is now.
        /// </summary>
        private void CycleCasChoice(Item item)
        {
            try
            {
                ICASModel m = Responder.Instance.CASModel;
                if (item.CasField == CasField.Gender)
                {
                    bool male = m.Gender == CASAgeGenderFlags.Male;
                    m.Gender = male ? CASAgeGenderFlags.Female
                                    : CASAgeGenderFlags.Male;
                    Bootstrap.Say(male ? "Female" : "Male");
                }
                else if (item.CasField == CasField.Age)
                {
                    CASAgeGenderFlags[] ages = new CASAgeGenderFlags[] {
                        CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Child,
                        CASAgeGenderFlags.Teen, CASAgeGenderFlags.YoungAdult,
                        CASAgeGenderFlags.Adult, CASAgeGenderFlags.Elder };
                    int at = 0;
                    for (int i = 0; i < ages.Length; i++)
                    {
                        if (m.Age == ages[i]) { at = i; break; }
                    }
                    CASAgeGenderFlags next = ages[(at + 1) % ages.Length];
                    m.Age = next;
                    Bootstrap.Say(next.ToString());
                }
                mSurfaceHandle = 0u;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("CAS choice failed: " + ex.Message);
                Bootstrap.Say("Could not change that.");
            }
        }

        private CasField mCasEditing;
        private string mCasBuffer;

        /// <summary>
        /// Back out of wherever we are: close an open list, leave an edit
        /// field, or press whatever this screen uses for Cancel. One key that
        /// always means "undo this step" is worth more than knowing which
        /// control happens to be the way out of each screen.
        /// </summary>
        /// <summary>
        /// Backspace, as in Sims 4 Access: in the scanner it goes back a level;
        /// in menus it does NOT (Escape does) - so it never cancels a dialog
        /// or presses "Cancel and Exit" by accident.
        /// </summary>
        private void GoBack()
        {
            if (mTyping) { StopTyping(); return; }
            if (InScannerProper()) { ScannerBack(); return; }
        }

        /// <summary>The live-mode scanner is what the keys are on (no menu over it).</summary>
        private bool InScannerProper()
        {
            return mScanner && mHub == null && mBuy == null && mPie == null && !mIsModal;
        }

        /// <summary>A menu the mod owns is open (Escape and Left go back in it).</summary>
        private bool InModMenu()
        {
            return mHub != null || mBuy != null || mPie != null || mExpanded != null ||
                   FamilyScreen.IsChoosing() || CasScreen.Picking || MainMenuScreen.ChoosingOption ||
                   HouseholdChoiceScreen.IsOpen();
        }

        /// <summary>
        /// Escape (and Left) in the mod's menus: back one level, closing the
        /// menu from its top level - Sims 4 Access's catalog tree and menus.
        /// False when there is nothing of ours to go back in, so the key goes
        /// to the game: at the top of the F2 catalogue Escape leaves buy mode,
        /// and in dialogs it closes or cancels them, as the game always does.
        /// </summary>
        private bool MenuBack(bool fromEscape)
        {
            if (mHub != null)
            {
                if (mHub != Hub.Root)
                {
                    string up = Hub.Parent(mHub) ?? Hub.Root;
                    mHub = up;
                    ShowHub(up == Hub.Root ? mHubCursor : 0, true);
                    return true;
                }
                mHub = null;
                mSurfaceHandle = 0u;     // read what is underneath again
                Bootstrap.Say("Accessibility menu closed.");
                return true;
            }
            if (mBuy != null)
            {
                if (mBuy.Product != null) { mBuy.Product = null; ShowBuyLevel(mBuyCursor[2]); return true; }
                // Search results: back to the catalogue's top level.
                if (mBuy.Query != null) { mBuy.Query = null; mBuy.View = 0; ShowBuyLevel(mBuyCursor[3]); return true; }
                if (mBuy.View == 2)
                {
                    if (mBuy.RoomSub != 0) { mBuy.RoomSub = 0; ShowBuyLevel(mBuyCursor[1]); return true; }
                    if (mBuy.Room != 0) { mBuy.Room = 0; ShowBuyLevel(mBuyCursor[0]); return true; }
                    mBuy.View = 0; ShowBuyLevel(mBuyCursor[3]); return true;
                }
                if (mBuy.Sub != 0) { mBuy.Sub = 0; ShowBuyLevel(mBuyCursor[1]); return true; }
                if (mBuy.Category != 0) { mBuy.Category = 0; ShowBuyLevel(mBuyCursor[0]); return true; }
                if (mBuy.View == 1) { mBuy.View = 0; ShowBuyLevel(mBuyCursor[3]); return true; }
                if (mCursor != null)
                {
                    // Opened over the build cursor (Tab): back to it.
                    mBuy = null;
                    Bootstrap.Say("Build cursor. " + mCursor.Describe(false));
                    return true;
                }
                if (InGameBuyMode())
                {
                    // Top of the F2 catalogue: Escape is the game's (it leaves
                    // buy mode); Left just says where we are.
                    if (fromEscape) return false;
                    Bootstrap.Say("Top of the catalogue. Escape or F1 leaves buy mode.");
                    return true;
                }
                mBuy = null;
                mSurfaceHandle = 0u;
                Bootstrap.Say("Catalogue closed.");
                return true;
            }
            if (mPie != null)
            {
                if (mPie.Picking != null)
                {
                    mPie.Picking = null;
                    mPie.Chosen.Clear();
                }
                else if (mPie.Path.Count > 0)
                {
                    mPie.Path.RemoveAt(mPie.Path.Count - 1);
                }
                else
                {
                    ClosePie();
                    return true;
                }
                ShowPieLevel();
                return true;
            }
            if (mExpanded != null)
            {
                string was = mExpandedName;
                Collapse();
                Bootstrap.Say((was ?? "List") + " closed.");
                return true;
            }
            // The relationship choice box: close it, back to the pairs.
            if (FamilyScreen.CloseBox())
            {
                mSurfaceHandle = 0u;
                return true;
            }
            // Create-a-Sim's lifetime-wish list: back to the wish item.
            if (CasScreen.CloseWishList())
            {
                ReturnToCasItem("CasWish");
                return true;
            }
            // Game Setup: Escape stays here. The game's own Escape on this
            // screen led into Edit Town, which is no way back out.
            if (HouseholdChoiceScreen.IsOpen())
            {
                Bootstrap.Say("Choose a household to play, or Create a new household at the end of the list.");
                return true;
            }
            // The main menu's options for a save: back to the saves.
            if (MainMenuScreen.ChoosingOption)
            {
                CloseSaveOptions();
                return true;
            }
            // Create-a-Sim's gender or age list: back to that item.
            CasField choosing = CasScreen.Choosing;
            if (CasScreen.CloseChoiceList())
            {
                ReturnToCasChoice(choosing);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------ scanner
        // Sims 4 Access's scanner: a list of categories first (Yourself, Sims,
        // Objects ...); Right or Enter goes into one, Up and Down move through
        // its items, Enter opens an item's interactions, Right on an item
        // repeats it, Left or Backspace goes back to the categories, Space
        // repeats what was said.
        // Depth in the scanner: 0 the category list, 1 inside a category (its
        // items - or, for Objects, its types), 2 inside an object type.
        private int mScanDepth;
        private string mScanType;     // the object type at depth 1 or 2
        private bool mScanInCategory
        {
            get { return mScanDepth > 0; }
            set { mScanDepth = value ? 1 : 0; }
        }
        private bool mWasScanner;     // the last screen read was the scanner

        /// <summary>Does this category browse by type (Objects)?</summary>
        private bool HasTypes(string group)
        {
            foreach (Item it in mItems)
            {
                if ((it.Group ?? "") == group && it.Subgroup != null) return true;
            }
            return false;
        }

        private List<string> TypesIn(string group)
        {
            List<string> types = new List<string>();
            foreach (Item it in mItems)
            {
                if ((it.Group ?? "") != group || it.Subgroup == null) continue;
                if (!types.Contains(it.Subgroup)) types.Add(it.Subgroup);
            }
            types.Sort(StringComparer.OrdinalIgnoreCase);
            return types;
        }

        /// <summary>The items the cursor moves through at depth 1 (no types) or 2 (one type).</summary>
        private List<int> ScanIndices()
        {
            List<int> found = new List<int>();
            string g = mItems[mIndex].Group ?? "";
            for (int i = 0; i < mItems.Count; i++)
            {
                if ((mItems[i].Group ?? "") != g) continue;
                if (mScanDepth == 2 && mItems[i].Subgroup != mScanType) continue;
                found.Add(i);
            }
            return found;
        }

        private string TypeWords()
        {
            string g = mItems[mIndex].Group ?? "";
            List<string> types = TypesIn(g);
            // The scanner refreshes as things move; if the type in hand has
            // gone, take the one the cursor's item has.
            if (types.Count == 0) return ScanCategoryWords();
            if (!types.Contains(mScanType)) mScanType = mItems[mIndex].Subgroup ?? types[0];
            int n = 0;
            foreach (Item it in mItems) if ((it.Group ?? "") == g && it.Subgroup == mScanType) n++;
            return mScanType + ", " + n + (n == 1 ? " item" : " items") + ". " +
                   (types.IndexOf(mScanType) + 1) + " of " + types.Count + " types.";
        }

        /// <summary>What the scanner should say for where its cursor is now.</summary>
        private string ScanSay()
        {
            if (mItems.Count == 0) return "Nothing to scan.";
            if (mScanDepth == 0) return ScanCategoryWords();
            if (mScanDepth == 1 && HasTypes(mItems[mIndex].Group ?? "")) return TypeWords();
            List<int> at = ScanIndices();
            if (at.Count == 0) { mScanDepth = 1; return TypeWords(); }   // that type emptied
            if (!at.Contains(mIndex)) mIndex = at[0];
            int pos = at.IndexOf(mIndex);
            string spoken = Sentence(mItems[mIndex].Spoken);
            return spoken + " " + (pos + 1) + " of " + at.Count + ".";
        }

        /// <summary>Up and Down inside a category: between types, or between items.</summary>
        private void ScannerMoveInside(int delta)
        {
            string g = mItems[mIndex].Group ?? "";
            if (mScanDepth == 1 && HasTypes(g))
            {
                List<string> types = TypesIn(g);
                int t = types.IndexOf(mScanType);
                t = ((t + delta) % types.Count + types.Count) % types.Count;
                mScanType = types[t];
                for (int i = 0; i < mItems.Count; i++)
                {
                    if ((mItems[i].Group ?? "") == g && mItems[i].Subgroup == mScanType) { mIndex = i; break; }
                }
                Bootstrap.Say(TypeWords());
                return;
            }
            List<int> at = ScanIndices();
            if (at.Count == 0) { mScanDepth = 1; Bootstrap.Say(TypeWords()); return; }
            int p = at.IndexOf(mIndex);
            if (p < 0) p = 0;
            else p = ((p + delta) % at.Count + at.Count) % at.Count;
            mIndex = at[p];
            Bootstrap.Say(ScanSay());
        }

        private List<string> ScanGroups()
        {
            List<string> groups = new List<string>();
            foreach (Item it in mItems)
            {
                string g = it.Group ?? "";
                if (!groups.Contains(g)) groups.Add(g);
            }
            return groups;
        }

        private string ScanCategoryWords()
        {
            if (mItems.Count == 0) return "Nothing to scan.";
            List<string> groups = ScanGroups();
            string g = mItems[mIndex].Group ?? "";
            int first, last;
            GroupBounds(mIndex, out first, out last);
            int n = last - first + 1;
            // A category whose only entry says it is empty ("No other Sims nearby").
            bool empty = n == 1 && mItems[first].Kind == "Info";
            return g + (empty ? ", empty" : ", " + n + (n == 1 ? " item" : " items")) +
                   ". " + (groups.IndexOf(g) + 1) + " of " + groups.Count + " categories.";
        }

        private void ScannerMoveCategory(int delta)
        {
            List<string> groups = ScanGroups();
            if (groups.Count == 0) { Bootstrap.Say("Nothing to scan."); return; }
            int at = groups.IndexOf(mItems[mIndex].Group ?? "");
            at = ((at + delta) % groups.Count + groups.Count) % groups.Count;
            for (int i = 0; i < mItems.Count; i++)
            {
                if ((mItems[i].Group ?? "") == groups[at]) { mIndex = i; break; }
            }
            mSpokenGroup = mItems[mIndex].Group;
            Bootstrap.Say(ScanCategoryWords());
        }

        /// <summary>Right or Enter: one level deeper (category, then type for Objects).</summary>
        private void ScannerEnterCategory()
        {
            string g = mItems[mIndex].Group ?? "";
            mSpokenGroup = g;
            if (mScanDepth == 0)
            {
                mScanDepth = 1;
                if (HasTypes(g))
                {
                    List<string> kinds = TypesIn(g);
                    object lastType;
                    mScanType = mScanPlace.TryGetValue(g + "/types", out lastType) && kinds.Contains(lastType as string)
                        ? (string)lastType : kinds[0];
                    for (int i = 0; i < mItems.Count; i++)
                    {
                        if ((mItems[i].Group ?? "") == g && mItems[i].Subgroup == mScanType) { mIndex = i; break; }
                    }
                    Bootstrap.Say(TypeWords());
                    return;
                }
                int first, last;
                GroupBounds(mIndex, out first, out last);
                mIndex = first;
                RestoreScanPlace();
                Bootstrap.Say(ScanSay());
                return;
            }
            if (mScanDepth == 1 && HasTypes(g))
            {
                mScanDepth = 2;
                mIndex = ScanIndices()[0];
                RestoreScanPlace();
                Bootstrap.Say(ScanSay());
            }
        }

        /// <summary>Left or Backspace: one level up.</summary>
        private void ScannerBack()
        {
            if (mScanDepth == 0)
            {
                Bootstrap.Say("Categories. " + ScanCategoryWords());
                return;
            }
            RememberScanPlace();
            if (mScanDepth == 2)
            {
                mScanDepth = 1;
                Bootstrap.Say(TypeWords());
                return;
            }
            mScanDepth = 0;
            Bootstrap.Say(ScanCategoryWords());
        }

        // Your place in each group, kept for when you come back (Sims 4 Access).
        private readonly Dictionary<string, object> mScanPlace = new Dictionary<string, object>();

        private string ScanPlaceKey()
        {
            string g = mItems[mIndex].Group ?? "";
            return mScanDepth == 2 ? g + "/" + mScanType : g;
        }

        private void RememberScanPlace()
        {
            if (mItems.Count == 0 || mScanDepth == 0) return;
            if (mScanDepth == 1 && HasTypes(mItems[mIndex].Group ?? "")) { mScanPlace[(mItems[mIndex].Group ?? "") + "/types"] = mScanType; return; }
            object here = (object)mItems[mIndex].Obj ?? mItems[mIndex].Text;
            if (here != null) mScanPlace[ScanPlaceKey()] = here;
        }

        /// <summary>After entering a group: back to where the player was in it last, if that is still there.</summary>
        private void RestoreScanPlace()
        {
            object was;
            if (!mScanPlace.TryGetValue(ScanPlaceKey(), out was) || was == null) return;
            foreach (int i in ScanIndices())
            {
                Item it = mItems[i];
                if ((it.Obj != null && ReferenceEquals(it.Obj, was)) || (it.Obj == null && it.Text == was as string)) { mIndex = i; return; }
            }
        }

        /// <summary>Page Up / Page Down: the previous or next subcategory (type, or category).</summary>
        private void ScannerJump(int delta)
        {
            if (mItems.Count == 0) { Bootstrap.Say("Nothing to scan."); return; }
            string g = mItems[mIndex].Group ?? "";
            if (mScanDepth >= 1 && HasTypes(g))
            {
                int depth = mScanDepth;
                mScanDepth = 1;
                ScannerMoveInside(delta);              // says the type
                if (depth == 2)
                {
                    mScanDepth = 2;
                    List<int> at = ScanIndices();
                    if (at.Count > 0) mIndex = at[0];
                }
                return;
            }
            bool inside = mScanDepth >= 1;
            RememberScanPlace();
            mScanDepth = 0;
            ScannerMoveCategory(delta);
            if (inside) ScannerEnterCategory();
        }

        /// <summary>
        /// Open the pie menu for whatever is under the scanner cursor.
        /// </summary>
        private void OpenPie(Item item)
        {
            Sims3.Gameplay.Actors.Sim actor = null;
            try { actor = Who.Active(); } catch { }
            if (actor == null || item.Obj == null) return;

            string title = item.Text;
            int comma = title.IndexOf(',');
            if (comma > 0) title = title.Substring(0, comma);

            PieMenuState pie = PieTree.Open(actor, item.Obj, item.Kind == "ScanInventory", title);
            if (pie == null)
            {
                Bootstrap.Say("Nothing you can do with " + title + " right now.");
                return;
            }

            // Another playable Sim: switching to them belongs at the top of
            // their menu, where clicking their portrait would have been.
            Sims3.Gameplay.Actors.Sim other = item.Obj as Sims3.Gameplay.Actors.Sim;
            if (other != null && other != actor)
            {
                bool mine = false;
                try { mine = other.IsSelectable; } catch { }
                if (mine) pie.SwitchTo = other;
            }
            ShowPie(pie);
        }

        private void ShowPie(PieMenuState pie)
        {
            if (mItems.Count > 0 && mPie == null)
            {
                mRestoreGroup = mItems[mIndex].Group;
                mRestoreText = mItems[mIndex].Text;
            }
            mPie = pie;
            ShowPieLevel();
        }

        /// <summary>Show the pie menu level or picker the player is now in.</summary>
        private void ShowPieLevel()
        {
            mItems = PieTree.Items(mPie);
            mIndex = 0;
            mScanner = false;
            mSpokenGroup = null;
            if (mItems.Count == 0)
            {
                Bootstrap.Say("Nothing here.");
                return;
            }
            Bootstrap.Say(mItems.Count + " choices. " + Current());
        }

        /// <summary>Leave the pie menu and put the scanner back where it was.</summary>
        private void ClosePie()
        {
            mPie = null;
            mSurfaceHandle = 0u;
        }

        private void ToggleRow(Item item)
        {
            if (mPie.Chosen.Contains(item.Row))
            {
                mPie.Chosen.Remove(item.Row);
                Bootstrap.Say("Unchosen.");
            }
            else
            {
                mPie.Chosen.Add(item.Row);
                Bootstrap.Say("Chosen.");
            }
            int at = mIndex;
            mItems = PieTree.Items(mPie);
            mIndex = Math.Min(at, mItems.Count - 1);
        }

        // ------------------------------------------------- catalogue search
        // Shift+L. The words are typed into the game's own text box
        // (StringInputDialog) rather than caught key by key: in live mode
        // plain letters are game keys (C takes a photo, V starts recording, L
        // flips day and night), and a modal dialog keeps them from firing.
        private bool mSearchAuto;        // start typing when the box appears
        private bool mSearchTyping;      // Enter in the box searches
        private static string sSearchQuery;
        private static bool sSearchDone;

        private void StartCatalogSearch()
        {
            if (sSearchDone || mSearchAuto) return;
            mPie = null;
            mSearchAuto = true;
            Bootstrap.Log("catalogue search opened");
            Bootstrap.Say("Catalogue search.");
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(SearchDialogTask));
        }

        private static void SearchDialogTask()
        {
            string text = null;
            try
            {
                text = StringInputDialog.Show("Search the catalogue",
                    "Type part of an item's name, then press Enter.", "",
                    StringInputDialog.Validation.None);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("search dialog failed: " + ex.Message);
            }
            sSearchQuery = text;
            sSearchDone = true;
        }

        /// <summary>Run the typed search once its box has closed (called every frame).</summary>
        private void FinishCatalogSearch()
        {
            if (!sSearchDone) return;
            sSearchDone = false;
            mSearchAuto = false;
            mSearchTyping = false;
            string q = sSearchQuery == null ? "" : sSearchQuery.Trim();
            sSearchQuery = null;
            bool hadCatalogue = mBuy != null;
            if (q.Length == 0 || q == "Click Here to Edit")
            {
                Bootstrap.Say("Search cancelled.");
                if (hadCatalogue) ShowBuyLevel(mIndex);   // still in the catalogue
                else mSurfaceHandle = 0u;
                return;
            }
            mPie = null;
            if (!hadCatalogue)
            {
                mBuy = new BuyState();
                mBuyCursor = new int[4];
            }
            mBuy.Product = null;
            mBuy.Query = q;
            mItems = Buy.Items(mBuy);
            if (mItems.Count == 0)
            {
                Bootstrap.Say("Nothing in the catalogue matches " + q + ".");
                if (hadCatalogue)
                {
                    mBuy.Query = null;
                    mBuy.View = 0;
                    ShowBuyLevel(mBuyCursor[3]);
                }
                else
                {
                    mBuy = null;
                    mSurfaceHandle = 0u;
                }
                return;
            }
            mScanner = false;
            mSpokenGroup = null;
            mIndex = 0;
            Bootstrap.Say(mItems.Count + (mItems.Count == 1 ? " result" : " results") + " for " + q +
                          ". Enter chooses where to put it, Space describes it, Escape goes back. " + Current());
        }

        /// <summary>The search box is up: go straight into typing in it.</summary>
        private bool StartSearchTyping()
        {
            for (int i = 0; i < mItems.Count; i++)
            {
                if (mItems[i].Kind != "TextEdit") continue;
                mIndex = i;
                mSearchAuto = false;
                StartTyping(mItems[i]);
                if (!mTyping) return false;
                mSearchTyping = true;
                Bootstrap.Say("Type now; each letter is spoken. Enter finishes, Escape stops typing.");
                return true;
            }
            return false;
        }

        /// <summary>Press the open dialog's OK, whatever its id.</summary>
        private void PressDialogOk()
        {
            ModalDialog dialog = DialogFor(mMenu);
            uint ok = dialog == null ? 1u : dialog.OkayID;
            for (int i = 0; i < mItems.Count; i++)
            {
                Button b = mItems[i].Target as Button;
                if (b == null) continue;
                string t = (mItems[i].Text ?? "").ToLower();
                bool isOk = false;
                try { isOk = b.ID == ok; } catch { }
                if (isOk || t == "ok" || t == "accept" || t == "done")
                {
                    mIndex = i;
                    Activate();
                    return;
                }
            }
            Bootstrap.Say("Now press Accept.");
        }

        /// <summary>
        /// Sims 4 Access's Ctrl+Alt shortcuts, mapped to their Sims 3
        /// equivalents. True if the key was one of them. (Needs are Ctrl+Alt+N
        /// here, not Sims 4 Access's Ctrl+Shift+N: Sims 3 binds that to a
        /// debug window.)
        /// </summary>
        private bool CtrlAltKey(int key)
        {
            if (mIsModal && key != kVkH) return false;
            switch (key)
            {
                case kVkH:
                    Bootstrap.Log("Ctrl+Alt+H");
                    if (mIsModal)
                    {
                        // In a dialog Sims 4 Access reads help; the menu cannot
                        // open over a dialog anyway.
                        string about = mItems.Count > 0 ? Sentence(mItems[0].Spoken) + " " : "";
                        Bootstrap.Say("Dialog, " + mItems.Count + " items. " + about +
                                      "Up and Down or Tab move, Enter chooses, Space ticks a box, Escape closes it.");
                        return true;
                    }
                    OpenHub();
                    return true;
                case 69 /* E */: Bootstrap.Say(Hub.Readout("mood")); return true;
                case 67 /* C */: Bootstrap.Say(Hub.Readout("info")); return true;
                case kVkN: OpenHubAt(Hub.PanelLevel + "needs"); return true;      // the Needs panel; Ctrl+Shift+N reads them at once
                case 77 /* M */: OpenHubAt(Hub.PanelLevel + "mood"); return true;   // Sims 4's milestones key: here mood and moodlets
                case 71 /* G */: Bootstrap.Say(Hub.Readout("wishes")); return true;
                case kVkK: Bootstrap.Say(Hub.Readout("skills")); return true;
                case 81 /* Q */: OpenHubAt(Hub.QueueLevel); return true;
                case kVkP: mHub = null; OpenPhone(); return true;
                case 79 /* O */: mHub = null; OpenBuy(); return true;
                case 73 /* I */: mHub = null; StartCatalogSearch(); return true;
                case kVkR: Bootstrap.Say(mItems.Count > 0 ? Current() : "Nothing here."); return true;
                case 83 /* S */:
                    if (mScanner)
                    {
                        RefreshScanner();
                        Bootstrap.Say("Scanner refreshed. " + ScanSay());
                    }
                    else Bootstrap.Say("The scanner is not open.");
                    return true;
                case 87 /* W */: Bootstrap.Say(WhereAmI()); return true;
                case 66 /* B */:
                    // On and in charge: off. Off, or under a menu: (re)start it
                    // with the object picked last.
                    if (CursorActive()) StopCursor();
                    else StartCursor(Buy.Chosen);
                    return true;
                case 90 /* Z */: Buy.UndoLast(); return true;
                case 188 /* comma */:
                case 190 /* period */:
                    Bootstrap.Say(ScanScreen.StepRange(key == 190 ? 1 : -1));
                    if (mScanner) RefreshScanner();
                    return true;
                case 74 /* J */: StartRoomLabel(); return true;
                case 88 /* X */:
                    if (mCursor != null) mCursor.Sell();
                    else Bootstrap.Say("Turn on the build cursor with Ctrl+Alt+B, then go to the object.");
                    return true;
                case 219 /* [ */: BuildCursor.TurnLastPlaced(-1); return true;
                case 221 /* ] */: BuildCursor.TurnLastPlaced(1); return true;
                case 84 /* T */:
                    // Sims 4 Access's lot grid: the cursor, reading only - the
                    // one form of it allowed in live mode.
                    if (CursorActive()) StopCursor();
                    else
                    {
                        mStartingGrid = true;
                        try { StartCursor(null); } finally { mStartingGrid = false; }
                    }
                    return true;
                case 76 /* L */:
                    mQuietKeys = !mQuietKeys;
                    Bootstrap.Log("key logging " + (mQuietKeys ? "off" : "on"));
                    Bootstrap.Say(mQuietKeys ? "Key logging off. Everything else is still logged." : "Key logging on.");
                    return true;
                case kVkUp: case kVkDown: case kVkLeft: case kVkRight:
                case kVkReturn: case kVkPageUp: case kVkPageDown: case kVkBack:
                    // Ctrl+Alt with the scanner keys: the cursor if it is on,
                    // else the scanner even while it is switched off.
                    if (CursorActive()) return CursorKey(key, 0);
                    if (!mScanner || !InScannerProper()) return false;
                    switch (key)
                    {
                        case kVkUp: Move(-1); break;
                        case kVkDown: Move(1); break;
                        case kVkLeft: case kVkBack: ScannerBack(); break;
                        case kVkRight: Adjust(1); break;
                        case kVkPageUp: ScannerJump(-1); break;
                        case kVkPageDown: ScannerJump(1); break;
                        case kVkReturn:
                            if (mItems.Count > 0 && (mScanDepth == 0 || (mScanDepth == 1 && HasTypes(mItems[mIndex].Group ?? ""))))
                                ScannerEnterCategory();
                            else Activate();
                            break;
                    }
                    return true;
            }
            // Ctrl+Alt+1 to 8: switch to that household Sim.
            if (key >= 49 && key <= 56)
            {
                SwitchToHouseholdSim(key - 49);
                return true;
            }
            return false;
        }

        /// <summary>Straight to a level of the accessibility menu (a panel, the queue...).</summary>
        private void OpenHubAt(string level)
        {
            if (mIsModal) { Bootstrap.Say("Close the dialog first."); return; }
            if (Who.Active() == null && level != Hub.Root) { Bootstrap.Say("No Sim is being played right now."); return; }
            mPie = null;
            mHub = level;
            mHubCursor = 0;
            Bootstrap.Log("accessibility menu opened at " + level);
            ShowHub(0, true);
        }

        /// <summary>
        /// Sims 4 Access Plus's Alt keys (TS4 Access Plus, merged into Sims 4
        /// Access): Alt+A its menu, Alt+N needs lowest first, Alt+T time,
        /// money and bills, Alt+Q the queue, Alt+R rooms and what is in them,
        /// Alt+W which room and floor, Alt+L the last notifications, Alt+B the
        /// build helper. True if the key was one of them.
        /// </summary>
        private bool AltKey(int key)
        {
            if (mIsModal) return false;
            switch (key)
            {
                case 65 /* A */: OpenHub(); return true;
                case kVkN: Bootstrap.Say(Hub.Readout("needs")); return true;
                case kVkT: Bootstrap.Say(Hub.Readout("info")); return true;
                case 81 /* Q */: OpenHubAt(Hub.QueueLevel); return true;
                case kVkR: OpenHubAt(Hub.RoomsLevel); return true;
                case 87 /* W */: Bootstrap.Say(WhereAmI()); return true;
                case kVkL: OpenHubAt(Hub.NoticesLevel); return true;
                case kVkB: OpenHubAt(Hub.BuildLevel); return true;
            }
            // Any other letter or number: the Ctrl+Alt key of the same letter
            // (Alt+O the catalogue, Alt+G wishes, Alt+E mood...). Logs showed
            // these pressed with Alt alone and doing nothing.
            if ((key >= 65 && key <= 90) || (key >= 48 && key <= 57)) return CtrlAltKey(key);
            return false;
        }

        private void SwitchToHouseholdSim(int index)
        {
            Sims3.Gameplay.Actors.Sim active = Who.Active();
            List<Sims3.Gameplay.Actors.Sim> sims = null;
            try { sims = active == null ? null : active.Household.AllActors; } catch { }
            if (sims == null || index >= sims.Count)
            {
                Bootstrap.Say("No household Sim " + (index + 1) + ".");
                return;
            }
            Sims3.Gameplay.Actors.Sim s = sims[index];
            if (ReferenceEquals(s, active))
            {
                Bootstrap.Say("Already playing " + Words.Clean(s.FullName) + ".");
                return;
            }
            mHub = null;
            Who.Select(s);
            mSurfaceHandle = 0u;
        }

        /// <summary>Ctrl+Alt+W: where the played Sim is - lot, address, and the room's contents.</summary>
        private static string WhereAmI()
        {
            Sims3.Gameplay.Actors.Sim sim = Who.Active();
            if (sim == null) return "No Sim is being played right now.";
            try
            {
                Lot lot = sim.LotCurrent;
                string name = Words.Clean(sim.FirstName);
                if (lot == null || lot.IsWorldLot) return name + " is out in the town, not on a lot.";
                string lotName = Words.Clean(lot.Name), address = Words.Clean(lot.Address);
                string where = string.IsNullOrEmpty(lotName) ? address :
                               string.IsNullOrEmpty(address) || address == lotName ? lotName : lotName + ", " + address;
                bool home = false;
                try { home = sim.LotHome != null && sim.LotHome.LotId == lot.LotId; } catch { }
                int room = 0;
                try { room = sim.RoomId; } catch { }
                // Which room and which floor (Sims 4 Access Plus's Alt+W).
                int level = 0;
                try
                {
                    Sims3.SimIFace.LotLocation l = Sims3.SimIFace.LotLocation.Invalid;
                    Sims3.SimIFace.World.GetLotLocation(sim.Position, ref l);
                    level = l.mLevel;
                }
                catch
                {
                }
                string inside = room == 0 ? "outside" : "in the " + Buy.DescribeRoom(lot, room).ToLower() + ", " + Buy.FloorName(lot, level).ToLower() + ",";
                return name + " is " + inside + " at " + (home ? "home, " : "") + where + ".";
            }
            catch (Exception ex)
            {
                Bootstrap.Log("where am I failed: " + ex.Message);
                return "Could not tell where your Sim is.";
            }
        }

        // ------------------------------------------------- the build cursor
        private BuildCursor mCursor;

        private void StartCursor(Sims3.SimIFace.BuildBuy.BuildBuyProduct product)
        {
            StartCursor(product, null, null);
        }

        private void StartCursor(Sims3.SimIFace.BuildBuy.BuildBuyProduct product,
            Sims3.SimIFace.BuildBuy.BuildBuyProduct wallItem, Sims3.SimIFace.BuildBuy.BuildBuyPreset floor)
        {
            // Placing, building and selling happen in buy and build mode only,
            // as in Sims 4 Access. Live mode has the read-only lot grid.
            if (!mStartingGrid && !InBuildOrBuyMode())
            {
                Bootstrap.Say("The build cursor works in buy and build mode. Press F2 for buy mode or F3 for build mode first. " +
                              "Ctrl+Alt+T explores the lot in live mode.");
                return;
            }
            if (mCursor != null) mCursor.Stop();
            mCursor = BuildCursor.Start(product);
            if (mCursor == null) return;
            mCursorGrid = mStartingGrid;
            mCursor.WallItem = wallItem;
            mCursor.FloorPreset = floor;
            if (mCursorGrid)
            {
                mHub = null; mPie = null; mBuy = null;
                Bootstrap.Log("lot grid on");
                Bootstrap.Say("Lot grid on. It only reads the lot. Arrows move, Page Up and Down change floor, Space reads the tile, " +
                              "1 to 6 read details, Escape turns it off. " + mCursor.Describe(true));
                return;
            }
            // The cursor takes over from whatever menu started it; menus
            // opened over it later (hub, catalogue, pie) take the keys back
            // until they close.
            mHub = null;
            mPie = null;
            mBuy = null;
            Bootstrap.Log("build cursor on" + (product == null ? "" : ": " + Words.Clean(product.CatalogName)));
            Bootstrap.Say(mCursor.Intro());
        }

        private Sims3.Gameplay.Core.Lot CursorOrHomeLot()
        {
            if (mCursor != null) return mCursor.Lot;
            Sims3.Gameplay.Core.Lot lot = null;
            try { lot = Sims3.Gameplay.Core.LotManager.ActiveLot; } catch { }
            if (lot == null || lot.IsWorldLot)
            {
                try { Sims3.Gameplay.Actors.Sim s = Who.Active(); lot = s == null ? null : s.LotHome; } catch { }
            }
            return lot;
        }

        // ------------------------------------------- room labels (Ctrl+Alt+J)
        private static string sLabelText;
        private static bool sLabelDone;
        private Sims3.Gameplay.Core.Lot mLabelLot;
        private int mLabelRoom;

        private void StartRoomLabel()
        {
            if (mCursor == null) { Bootstrap.Say("Turn on the build cursor with Ctrl+Alt+B and go into the room first."); return; }
            int room = mCursor.CurrentRoom;
            if (room <= 0) { Bootstrap.Say("This tile is outside. Go into a room first."); return; }
            mLabelLot = mCursor.Lot;
            mLabelRoom = room;
            string now = Buy.RoomLabel(mLabelLot, room) ?? "";
            mSearchAuto = true;      // go straight into typing in the box
            Bootstrap.Say("Name this room.");
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(delegate
            {
                string text = null;
                try
                {
                    text = StringInputDialog.Show("Name this room",
                        "For example kitchen or bedroom. Leave it empty to remove the name.", now,
                        StringInputDialog.Validation.None);
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("room label dialog failed: " + ex.Message);
                }
                sLabelText = text;
                sLabelDone = true;
            }));
        }

        /// <summary>Called every frame: store the room name once its box has closed.</summary>
        private void FinishRoomLabel()
        {
            if (!sLabelDone) return;
            sLabelDone = false;
            mSearchAuto = false;
            mSearchTyping = false;
            string t = sLabelText == null ? null : sLabelText.Trim();
            sLabelText = null;
            if (t == null) { Bootstrap.Say("Room name unchanged."); return; }
            if (t == "Click Here to Edit") t = "";
            Buy.SetRoomLabel(mLabelLot, mLabelRoom, t);
            Bootstrap.Log("room " + mLabelRoom + " labelled '" + t + "'");
            Bootstrap.Say(t.Length == 0 ? "Room name removed." : "Room named " + t + ". Only for this session.");
            mSurfaceHandle = 0u;
        }

        // ------------------------------------- Tab through the game's controls
        private bool mHudBrowse;
        private List<Item> mHudItems = new List<Item>();
        private int mHudAt;

        private void StartHudBrowse(bool fromEnd)
        {
            mHudItems = new List<Item>();
            foreach (Item it in mItems)
            {
                if (it.Group == "Game screen" && it.Clickable && !string.IsNullOrEmpty(it.Text)) mHudItems.Add(it);
            }
            if (mHudItems.Count == 0) { Bootstrap.Say("No game controls to move through here."); return; }
            mHudBrowse = true;
            mHudAt = fromEnd ? mHudItems.Count - 1 : 0;
            Bootstrap.Log("game controls: " + mHudItems.Count);
            Bootstrap.Say("Game controls, " + mHudItems.Count + ". Tab and Shift+Tab or Up and Down move, Enter uses one, Escape goes back. " + HudWords());
        }

        private string HudWords()
        {
            Item it = mHudItems[mHudAt];
            return Sentence(it.Spoken) + " " + (mHudAt + 1) + " of " + mHudItems.Count + ".";
        }

        private void HudStep(int delta)
        {
            if (mHudItems.Count == 0) { EndHudBrowse(); return; }
            mHudAt = ((mHudAt + delta) % mHudItems.Count + mHudItems.Count) % mHudItems.Count;
            Bootstrap.Say(HudWords());
        }

        private void EndHudBrowse()
        {
            mHudBrowse = false;
            mHudItems = new List<Item>();
            Bootstrap.Say(mScannerOff ? "Back to the game." : "Scanner. " + ScanSay());
        }

        /// <summary>Keys while moving through the game's controls. True if used.</summary>
        private bool HudKey(int key, UIEventArgs args)
        {
            switch (key)
            {
                case kVkUp: MarkHandled(args); HudStep(-1); return true;
                case kVkDown: MarkHandled(args); HudStep(1); return true;
                case kVkHome: MarkHandled(args); mHudAt = 0; Bootstrap.Say(HudWords()); return true;
                case kVkEnd: MarkHandled(args); mHudAt = mHudItems.Count - 1; Bootstrap.Say(HudWords()); return true;
                case kVkEscape: case kVkBack: case kVkLeft:
                    MarkHandled(args); EndHudBrowse(); return true;
                case kVkReturn: case kVkSpace:
                    {
                        MarkHandled(args);
                        Item chosen = mHudItems[mHudAt];
                        mHudBrowse = false;
                        mHudItems = new List<Item>();
                        // Use it the way the list would: find it in the current
                        // list (a refresh makes new items for the same buttons).
                        int at = -1;
                        for (int i = 0; i < mItems.Count; i++)
                        {
                            if (ReferenceEquals(mItems[i], chosen) || (chosen.Target != null && ReferenceEquals(mItems[i].Target, chosen.Target))) { at = i; break; }
                        }
                        if (at < 0) { mItems.Add(chosen); at = mItems.Count - 1; }
                        mIndex = at;
                        Activate();
                        return true;
                    }
            }
            // Any other key: back to the world with it.
            mHudBrowse = false;
            mHudItems = new List<Item>();
            return false;
        }

        private bool mStartingGrid;   // StartCursor called for the live-mode lot grid
        private bool mCursorGrid;     // the cursor is the read-only lot grid
        private DateTime mOutOfBuildSince = DateTime.MaxValue;

        private static bool InBuildOrBuyMode()
        {
            if (InGameBuyMode() || BuildTools.InBuildMode()) return true;
            try { return Responder.Instance.InBuildMode; } catch { return false; }
        }

        /// <summary>
        /// Every frame: back in live mode (from build mode too, not just buy),
        /// the build cursor turns off. A second's grace covers the step
        /// between buy and build mode, when the game is briefly in neither.
        /// </summary>
        private void WatchCursorMode()
        {
            if (mCursor == null || mCursorGrid) { mOutOfBuildSince = DateTime.MaxValue; return; }
            if (InBuildOrBuyMode()) { mOutOfBuildSince = DateTime.MaxValue; return; }
            if (mOutOfBuildSince == DateTime.MaxValue) { mOutOfBuildSince = DateTime.Now; return; }
            if ((DateTime.Now - mOutOfBuildSince).TotalSeconds < 1) return;
            mOutOfBuildSince = DateTime.MaxValue;
            Bootstrap.Log("live mode: build cursor off");
            StopCursor();
        }

        /// <summary>The lot grid only reads: these keys belong to the build cursor.</summary>
        private bool GridRefuses(int key)
        {
            if (!mCursorGrid) return false;
            switch (key)
            {
                case kVkReturn: case 46 /* Delete */: case 77 /* M */: case 83 /* S */:
                case 68 /* D */: case 70 /* F */: case 9 /* Tab */: case kVkR:
                    Bootstrap.Say("The lot grid only reads the lot. For placing and building, press F2 or F3, then Ctrl+Alt+B.");
                    return true;
            }
            return false;
        }

        /// <summary>The cursor is on and nothing (dialog or mod menu) sits over it.</summary>
        private bool CursorActive()
        {
            return mCursor != null && !mIsModal && mHub == null && mBuy == null && mPie == null;
        }

        private void StopCursor()
        {
            if (mCursor == null) return;
            mCursor.Stop();
            mCursor = null;
            mSurfaceHandle = 0u;
            if (mCursorGrid)
            {
                mCursorGrid = false;
                Bootstrap.Log("lot grid off");
                Bootstrap.Say("Lot grid off.");
                return;
            }
            Bootstrap.Log("build cursor off");
            if (InGameBuyMode() && mBuy == null)
            {
                // Still in buy mode: back to the catalogue, as Sims 4 Access.
                mPie = null;
                mBuy = new BuyState();
                mBuyCursor = new int[4];
                Bootstrap.Say("Build cursor off. Catalogue.");
                ShowBuyLevel(0);
                return;
            }
            Bootstrap.Say("Build cursor off.");
        }

        /// <summary>The build cursor's keys. True if the key was one of them.</summary>
        private bool CursorKey(int key, int mods)
        {
            if (GridRefuses(key)) return true;
            bool shift = (mods >= 0 && (mods & 1) != 0) || mShiftOnlyForKey;
            switch (key)
            {
                case kVkUp: mCursor.Move(0); return true;
                case kVkRight: mCursor.Move(1); return true;
                case kVkDown: mCursor.Move(2); return true;
                case kVkLeft: mCursor.Move(3); return true;
                case kVkPageUp: mCursor.ChangeFloor(1); return true;
                case kVkPageDown: mCursor.ChangeFloor(-1); return true;
                case kVkR: mCursor.Rotate(shift ? -1 : 1); return true;
                case kVkReturn: mCursor.Place(); return true;
                case kVkSpace: Bootstrap.Say(mCursor.Describe(false)); return true;
                case kVkHome: mCursor.JumpToLast(); return true;
                case 46 /* Delete */: mCursor.Sell(); return true;
                case 83 /* S */: mCursor.MarkStart(); return true;
                case 68 /* D */:
                    if (shift) mCursor.DrawRoom();
                    else mCursor.DrawWall();
                    return true;
                case 70 /* F */: mCursor.PaintFloor(); return true;
                case 77 /* M */: mCursor.MoveKey(); return true;
                case 9 /* Tab */:
                    // Back to the catalogue; Escape at its top comes back here.
                    mPie = null;
                    mBuy = new BuyState();
                    mBuyCursor = new int[4];
                    Bootstrap.Say("Catalogue. Escape at the top returns to the build cursor.");
                    ShowBuyLevel(0);
                    return true;
                case kVkEscape:
                case kVkBack:
                    if (mCursor.CancelMove()) return true;   // first Escape cancels a move
                    StopCursor();
                    return true;
            }
            if (key >= 49 && key <= 54) { mCursor.Detail(key - 48); return true; }
            return false;
        }

        // ------------------------------------------- the accessibility menu
        private string mHub;          // null = closed; else Hub.Root or a sub-level
        private int mHubCursor;       // where the cursor was on the top level

        private void OpenHub()
        {
            mPie = null;
            mHub = Hub.Root;
            mHubCursor = 0;
            Bootstrap.Log("accessibility menu opened");
            ShowHub(0, true);
        }

        private void ShowHub(int cursor, bool announce)
        {
            mItems = Hub.Items(mHub, mScannerOff);
            mScanner = false;
            mSpokenGroup = null;
            mScreenName = "Accessibility menu";
            mIndex = (cursor >= 0 && cursor < mItems.Count) ? cursor : 0;
            if (announce)
            {
                // The level's name, so you always know where you are.
                mSpokenGroup = mItems.Count > mIndex ? mItems[mIndex].Group : null;
                Bootstrap.Say(Hub.Title(mHub) + ", " + mItems.Count + (mItems.Count == 1 ? " item. " : " items. ") + Current());
            }
        }

        private void RunHubCommand(Item item)
        {
            string c = item.Command ?? "none";
            Bootstrap.Log("accessibility menu: " + c);
            if (c.StartsWith("open:"))
            {
                mHubCursor = mIndex;
                mHub = c.Substring(5);
                ShowHub(0, true);
                return;
            }
            if (c.StartsWith("read:"))
            {
                Bootstrap.Say(Hub.Readout(c.Substring(5)));
                return;
            }
            if (c.StartsWith("toggle:"))
            {
                bool on = Hub.ToggleSetting(c.Substring(7));
                Bootstrap.Log("setting " + c.Substring(7) + " -> " + on);
                Bootstrap.Say(on ? "On." : "Off.");
                ShowHub(mIndex, false);
                return;
            }
            switch (c)
            {
                case "cancel":
                    Hub.CancelAction(item);
                    ShowHub(mIndex, false);
                    return;
                case "switch":
                    mHub = null;
                    Who.Select(item.Sim);
                    mSurfaceHandle = 0u;
                    return;
                case "phone":
                    mHub = null;
                    OpenPhone();
                    return;
                case "catalogue":
                    mHub = null;
                    OpenBuy();
                    return;
                case "self":
                    {
                        // The pie menu on your own Sim, as clicking them does.
                        Sims3.Gameplay.Actors.Sim me = Who.Active();
                        if (me == null) { Bootstrap.Say("No Sim is being played right now."); return; }
                        Item self = new Item();
                        self.Kind = "ScanTarget";
                        self.Obj = me;
                        self.Text = Words.Clean(me.Name);
                        mHub = null;
                        OpenPie(self);
                        return;
                    }
                case "roof":
                    BuildTools.Roof(CursorOrHomeLot());
                    return;
                case "roofoff":
                    BuildTools.RemoveRoofs(CursorOrHomeLot());
                    return;
                case "label":
                    mHub = null;
                    StartRoomLabel();
                    return;
                case "pickwall":
                case "pickfloor":
                    if (!BuildTools.InBuildMode())
                    {
                        Bootstrap.Say("These go in in build mode. Press F3, then choose again.");
                        return;
                    }
                    mHub = null;
                    Buy.Chosen = null;
                    if (c == "pickwall") StartCursor(null, item.Product, null);
                    else StartCursor(null, null, item.Preset);
                    return;
                case "search":
                    mHub = null;
                    StartCatalogSearch();
                    return;
                case "scanner":
                    mScannerOff = !mScannerOff;
                    Bootstrap.Log("scanner " + (mScannerOff ? "off" : "on") + " (menu)");
                    Bootstrap.Say(mScannerOff ? "Scanner off." : "Scanner on.");
                    ShowHub(mIndex, false);
                    return;
            }
            Bootstrap.Say(item.Text + ".");
        }

        /// <summary>Open the catalogue at its top level: Search, By room, By function.</summary>
        private void OpenBuy()
        {
            mPie = null;
            mBuy = new BuyState();
            mBuyCursor = new int[4];
            Bootstrap.Say("Catalogue.");
            ShowBuyLevel(0);
        }

        private static bool InGameBuyMode()
        {
            try { return Responder.Instance.InBuyMode; }
            catch { return false; }
        }

        // The game's buy mode (F2), as last seen, so entering it can be noticed.
        private bool mWasInBuyMode;
        // The catalogue was opened by entering the game's buy mode (closes with it).
        private bool mBuyFromGame;

        /// <summary>
        /// F2: the moment the game enters buy mode, put the player on the
        /// catalogue (Sims 4 Access does the same with Tab into its catalog).
        /// Leaving buy mode (F1, F3, Escape) closes it again.
        /// </summary>
        private void WatchGameBuyMode()
        {
            bool now = InGameBuyMode();
            if (now == mWasInBuyMode) return;
            mWasInBuyMode = now;
            if (now)
            {
                Bootstrap.Log("game entered buy mode; opening the catalogue");
                mBuyFromGame = true;
                mPie = null;
                mBuy = new BuyState();
                mBuyCursor = new int[4];
                mItems = Buy.Items(mBuy);
                mScanner = false;
                mSpokenGroup = null;
                mIndex = 0;
                Bootstrap.Say("Buy mode. Catalogue, " + mItems.Count + " choices. Escape goes back a level, " +
                              "Ctrl+Alt+I or Shift+L searches. " + Current());
            }
            else
            {
                Bootstrap.Log("game left buy mode");
                if (mCursor != null) StopCursor();     // F1 turns placement off, as in Sims 4 Access
                if (mBuyFromGame)
                {
                    mBuyFromGame = false;
                    mBuy = null;
                    mSurfaceHandle = 0u;
                }
            }
        }

        /// <summary>Show the buy level the player is now on, cursor at the given row.</summary>
        private void ShowBuyLevel(int cursor)
        {
            mItems = Buy.Items(mBuy);
            mScanner = false;
            mSpokenGroup = null;
            mIndex = (cursor >= 0 && cursor < mItems.Count) ? cursor : 0;
            if (mItems.Count == 0)
            {
                Bootstrap.Say("Nothing here.");
                return;
            }
            string lead = mBuy.Product != null ? "Choose where to put it. " : "";
            Bootstrap.Say(lead + mItems.Count + " choices. " + Current());
        }

        private static string FirstPart(string text)
        {
            int comma = text.IndexOf(',');
            return comma > 0 ? text.Substring(0, comma) : text;
        }

        /// <summary>The phone's own menu, as the phone button would open it.</summary>
        private void OpenPhone()
        {
            Sims3.Gameplay.Actors.Sim actor = null;
            try { actor = Who.Active(); } catch { }
            if (actor == null) return;
            PieMenuState pie = PieTree.OpenPhone(actor);
            if (pie == null)
            {
                Bootstrap.Say("No phone to use right now.");
                return;
            }
            ShowPie(pie);
        }

        /// <summary>One item per table row, its cells read left to right.</summary>
        private void AddTableRows(TableContainer table, string group)
        {
            int rows = 0;
            try { rows = table.NumberRows; } catch { }
            for (int r = 0; r < rows && mItems.Count < 300; r++)
            {
                TableRow row = null;
                try { row = table.GetRow(r); } catch { }
                if (row == null) continue;

                List<string> said = new List<string>();
                try
                {
                    foreach (WindowBase cell in row.CellWindows) CellWords(cell, said, 0);
                }
                catch
                {
                }
                if (said.Count == 0) continue;

                Item item = new Item();
                item.Kind = "TableRow";
                item.Table = table;
                item.TableIndex = r;
                item.Window = table;
                item.Target = table;
                item.Group = group;
                item.Text = string.Join(", ", said.ToArray());
                // A services row hides its own state behind a name and a price.
                item.Service = Services.Info(row);
                if (item.Service != null) item.Text += Services.State(item.Service);
                try
                {
                    if (table.NumSelectableRows > 1 && table.IsRowSelected(r)) item.Text += ", chosen";
                }
                catch
                {
                }
                mItems.Add(item);
            }
            Bootstrap.Log("table read: " + rows + " rows");
        }

        private static void CellWords(WindowBase win, List<string> said, int depth)
        {
            if (win == null || depth > 6) return;
            try
            {
                string text = Words.Clean(win.Caption);
                if (!string.IsNullOrEmpty(text) && !said.Contains(text)) said.Add(text);
            }
            catch
            {
            }
            for (uint i = 0; i < 20; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                CellWords(child, said, depth + 1);
            }
        }

        /// <summary>
        /// Select a table row exactly as a mouse click does: the selection, then
        /// the grid's own SingleClick event, which is what dialogs listen to.
        /// </summary>
        private void SelectTableRow(Item item)
        {
            try
            {
                Grid grid = item.Table.InternalGrid;
                int r = item.TableIndex;
                bool multi = false;
                // 1 = pick one; anything else (0 or less = any number) = pick several.
                try { multi = item.Table.NumSelectableRows != 1; } catch { }
                ObjectPicker picker = OwningPicker(item.Table);

                // Tell a non-picker dialog first. Its grid handles the click
                // natively - including toggling the row - so the selection is
                // applied AFTER, never before, or it is undone.
                if (picker == null)
                {
                    uint handle = HandleOf(grid);
                    bool result = false;
                    UIManager.ProcessEvent(handle, kGridSingleClickEvent, handle, handle,
                        0, r, 0,
                        (float)MouseKeys.kMouseLeft, 0f, 0f, 0f, ref result, null);
                }

                string said;
                bool wanted;
                if (multi)
                {
                    // Several may be chosen (who comes along, who to invite):
                    // this row toggles and the others are left alone.
                    bool on = false;
                    try { on = item.Table.IsRowSelected(r); } catch { }
                    wanted = !on;
                    said = on ? ", not chosen." : ", chosen.";
                }
                else
                {
                    wanted = true;
                    said = ", selected.";
                }

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    bool now = false;
                    try { now = item.Table.IsRowSelected(r); } catch { }
                    if (now == wanted) break;
                    try
                    {
                        if (!wanted) grid.RemoveFromSelection(0, r);
                        else if (multi) grid.AddToSelection(0, r);
                        else { grid.ClearSelection(); item.Table.SelectedItem = r; }
                    }
                    catch
                    {
                    }
                }

                if (picker != null)
                {
                    // A Sim picker: call its own mouse-up handler directly. A
                    // synthetic click would reach the native grid first, and in a
                    // pick-several list that toggles the row straight back off.
                    try
                    {
                        MethodInfo up = typeof(ObjectPicker).GetMethod("OnMouseUp",
                            BindingFlags.NonPublic | BindingFlags.Instance);
                        if (up != null) up.Invoke(picker, new object[] { grid, new UIMouseEventArgs() });
                        else Bootstrap.Log("ObjectPicker.OnMouseUp not found");
                    }
                    catch (Exception ex)
                    {
                        Bootstrap.Log("picker selection notify failed: " + ex.Message);
                    }
                }

                bool nowSelected = false;
                try { nowSelected = item.Table.IsRowSelected(r); } catch { }
                Bootstrap.Log("table row " + r + " selected afterwards: " + nowSelected +
                              (picker != null ? " (sim picker)" : ""));

                string text = item.Text;
                if (text.EndsWith(", chosen")) text = text.Substring(0, text.Length - 8);
                Bootstrap.Log("table row " + r + (multi ? " toggled" : " selected") + ": " + text);

                // A service is ordered outright. The grid refuses to hold a
                // selection in this table, so the dialog's own OnEnd would find
                // nothing chosen; the selection is cleared deliberately so that
                // when Enter closes the dialog it cannot undo what we just did.
                if (item.Service != null)
                {
                    try { grid.ClearSelection(); } catch { }
                    string done = Services.Request(item.Service);
                    if (!string.IsNullOrEmpty(done))
                    {
                        Bootstrap.Say(done);
                    }
                }
                else
                {
                    Bootstrap.Say(text + said);
                }
                // Update the row where it is. A full re-read would put the
                // cursor back at the top after every toggle.
                if (multi) item.Text = said == ", chosen." ? text + ", chosen" : text;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("table row select failed: " + ex.Message);
                Bootstrap.Say("Could not select that.");
            }
        }

        /// <summary>The ObjectPicker a table belongs to, if any.</summary>
        private static ObjectPicker OwningPicker(WindowBase table)
        {
            WindowBase w = table;
            for (int i = 0; i < 6 && w != null; i++)
            {
                ObjectPicker p = w as ObjectPicker;
                if (p != null) return p;
                try { w = w.Parent; } catch { return null; }
            }
            return null;
        }

        // Grid.SingleClick registers for this event id (UI.dll, Grid class).
        private const uint kGridSingleClickEvent = 2585088723u;

        /// <summary>Press the thing under the cursor.</summary>
        private void Activate()
        {
            if (mItems.Count == 0) return;
            Item item = mItems[mIndex];

            if (mIsModal && IsDoNotShowAgain(item))
            {
                // Flipped here, not through Toggle(): Toggle falls back to
                // Activate() on failure, and Activate would send it straight
                // back - an uncatchable stack overflow if the box is disposed
                // as the dialog closes.
                ToggleCheckbox(item);
                return;
            }
            // Main menu "Delete saved game" (MainMenu.mDeleteTownButton): its
            // confirmation will open on Cancel.
            if (item.Id == kDeleteTownButtonId) mConfirmDestructive = true;
            if (mIsModal)
            {
                mActivatedModal = HandleOf(mMenu);
                mActivatedButton = item.Target as Button;
                mActivatedHadDialog = DialogFor(mMenu) != null;
            }

            if (item.Kind == "StartGame")
            {
                StartPlaying();
                return;
            }

            if (item.Kind == "SelectSim")
            {
                Who.Select(item.Sim);
                if (mPie != null) ClosePie();
                else mSurfaceHandle = 0u;
                return;
            }

            if (item.Kind == "ScanTarget" || item.Kind == "ScanInventory" || item.Kind == "ScanLot")
            {
                mHub = null;     // a thing from the accessibility menu's room list
                OpenPie(item);
                return;
            }
            if (item.Kind == "BuyUndo")
            {
                Buy.UndoLast();
                return;
            }
            if (item.Kind == "Hub")
            {
                RunHubCommand(item);
                return;
            }
            if (item.Kind == "BuySearch")
            {
                if (mBuy != null) mBuyCursor[3] = mIndex;
                StartCatalogSearch();
                return;
            }
            if (item.Kind == "BuyView" && mBuy != null)
            {
                mBuyCursor[3] = mIndex;
                mBuy.View = (int)item.BuyFlag;
                ShowBuyLevel(0);
                return;
            }
            if (item.Kind == "BuyRoomType" && mBuy != null)
            {
                mBuyCursor[0] = mIndex;
                mBuy.Room = item.BuyFlag;
                mBuy.RoomName = FirstPart(item.Text);
                ShowBuyLevel(0);
                return;
            }
            if (item.Kind == "BuyRoomSub" && mBuy != null)
            {
                mBuyCursor[1] = mIndex;
                mBuy.RoomSub = item.BuySubFlag;
                mBuy.RoomSubName = FirstPart(item.Text);
                ShowBuyLevel(0);
                return;
            }
            if (item.Kind == "BuyCategory" && mBuy != null)
            {
                mBuyCursor[0] = mIndex;
                mBuy.Category = item.BuyFlag;
                mBuy.CategoryName = FirstPart(item.Text);
                ShowBuyLevel(0);
                return;
            }
            if (item.Kind == "BuySub" && mBuy != null)
            {
                mBuyCursor[1] = mIndex;
                mBuy.Sub = item.BuySubFlag;
                mBuy.SubName = FirstPart(item.Text);
                ShowBuyLevel(0);
                return;
            }
            if (item.Kind == "BuyCursor")
            {
                StartCursor(item.Product);
                return;
            }
            if (item.Kind == "BuyProduct" && mBuy != null)
            {
                mBuyCursor[2] = mIndex;
                mBuy.Product = item.Product;
                Buy.Chosen = item.Product;      // picked up, as Sims 4 Access: Ctrl+Alt+B places it
                ShowBuyLevel(0);
                return;
            }
            if (item.Kind == "BuyRoom" && mBuy != null)
            {
                Buy.Purchase(item.Product, item.RoomId, item.RoomLevel);
                // Back to the item list, on the same item, ready to buy another.
                mBuy.Product = null;
                ShowBuyLevel(mBuyCursor[2]);
                return;
            }
            if (item.Kind == "ShopItem")
            {
                ShopScreen.Commit(item);
                // Re-read in place so the cart and counts are current, keeping
                // the cursor on the same row.
                int at = mIndex;
                string group = item.Group;
                Rescan();
                if (at < mItems.Count) mIndex = at;
                return;
            }
            if (item.Kind == "MapPick")
            {
                MapPickerScreen.Choose(item);
                // Straight on to Confirm, so the next Enter goes there.
                for (int i = 0; i < mItems.Count; i++)
                {
                    string t = mItems[i].Text ?? "";
                    if (mItems[i].Target is Button && (t.StartsWith("Confirm") || t.StartsWith("Accept") || t.StartsWith("OK")))
                    {
                        mIndex = i;
                        break;
                    }
                }
                return;
            }
            if (item.Kind == "BinSim")
            {
                SimBinScreen.Choose(item);
                return;
            }
            if (item.Kind == "FamilyPair")
            {
                FamilyScreen.OpenPair(item);
                mSurfaceHandle = 0u;      // read the choices as a new screen
                return;
            }
            if (item.Kind == "FamilyChoice")
            {
                FamilyScreen.Choose(item);
                mSurfaceHandle = 0u;      // back to the list of pairs
                return;
            }
            if (item.Kind == "HouseholdSim")
            {
                CasScreen.EditHouseholdSim(item);
                mSurfaceHandle = 0u;
                return;
            }
            if (item.Kind == "PickTrait" || item.Kind == "PickTraitRemove" || item.Kind == "PickTraitRandom")
            {
                if (item.Kind == "PickTraitRemove") TraitPickerScreen.Remove(item);
                else if (item.Kind == "PickTraitRandom") TraitPickerScreen.AddRandom(mItems);
                else TraitPickerScreen.Toggle(item);
                // Re-read in place: states change, the cursor stays put.
                int at = mIndex;
                Rescan();
                if (at < mItems.Count) mIndex = at;
                return;
            }
            if (item.Kind == "CasTraits")
            {
                CasScreen.OpenTraitPicker();
                // The picker is a new dialog; read it when it appears.
                mSurfaceHandle = 0u;
                return;
            }
            if (item.Kind == "CasWish")
            {
                CasScreen.OpenWishList();
                if (CasScreen.PickingWish)
                {
                    Rescan();
                    mIndex = 0;
                    mSpokenGroup = null;
                    Bootstrap.Say("Lifetime wishes, " + mItems.Count + ". Enter picks, Space describes, Escape goes back. " + Current());
                }
                return;
            }
            if (item.Kind == "CasQuick")
            {
                CasScreen.QuickCreate();
                return;
            }
            if (item.Kind == "CasWishPick")
            {
                CasScreen.PickWish(item);
                ReturnToCasItem("CasWish");
                return;
            }
            if (item.Kind == "CasVoice")
            {
                CasScreen.StepVoice(1);
                RefreshInPlace();
                return;
            }
            if (item.Kind == "CasPitch")
            {
                Bootstrap.Say("Left and right change the pitch.");
                return;
            }
            if (item.Kind == "MainMenuSave")
            {
                // What to do with this save: Play, Copy, Delete, Back.
                MainMenuScreen.OpenOptions(item);
                mSaveCursor = mIndex;
                Rescan();
                mIndex = 0;
                mSpokenGroup = null;
                Bootstrap.Say(FirstPartOf(item.Text) + ". " + (mItems.Count - 1) + " options. Up and Down move, Enter chooses, Escape goes back. " + Current());
                return;
            }
            if (item.Kind == "MainMenuSaveOption")
            {
                RunSaveOption(item);
                return;
            }
            if (item.Kind == "PlayHousehold")
            {
                HouseholdChoiceScreen.Play(item);
                mSurfaceHandle = 0u;     // the loading screen comes next
                return;
            }
            if (item.Kind == "PlayFlowAction")
            {
                HouseholdChoiceScreen.Run(item);
                mSurfaceHandle = 0u;
                return;
            }
            if (item.Kind == "MainMenuWorld")
            {
                MainMenuScreen.Choose(item);
                // Whatever comes next - the login prompt or the loading
                // screen - is a new surface and should be read as one.
                mSurfaceHandle = 0u;
                return;
            }
            if (item.Kind == "TableRow")
            {
                SelectTableRow(item);
                return;
            }
            if (item.Kind == "Info")
            {
                Bootstrap.Say(item.Text + ".");
                return;
            }
            if (item.Kind == "Submenu" && mPie != null)
            {
                mPie.Path.Add(item.Menu);
                ShowPieLevel();
                return;
            }
            if (item.Kind == "PiePicker" && mPie != null)
            {
                mPie.Picking = item.Menu;
                mPie.Chosen.Clear();
                ShowPieLevel();
                return;
            }
            if (item.Kind == "PickRow" && mPie != null)
            {
                if (item.Menu.mNumSelectableRows != 1)
                {
                    // Several may be chosen: Enter adds this one and goes on;
                    // "Done choosing" runs it.
                    ToggleRow(item);
                    return;
                }
                List<Sims3.UI.ObjectPicker.RowInfo> one = new List<Sims3.UI.ObjectPicker.RowInfo>();
                one.Add(item.Row);
                if (PieTree.Run(mPie, item.Menu, one)) ClosePie();
                return;
            }
            if (item.Kind == "PickDone" && mPie != null)
            {
                if (mPie.Chosen.Count == 0)
                {
                    Bootstrap.Say("Nothing chosen yet. Enter or space chooses a row.");
                    return;
                }
                if (PieTree.Run(mPie, item.Menu, new List<Sims3.UI.ObjectPicker.RowInfo>(mPie.Chosen))) ClosePie();
                return;
            }
            if (item.Kind == "PieAction" && mPie != null)
            {
                if (PieTree.Run(mPie, item.Menu, null)) ClosePie();
                return;
            }
            if (item.Kind == "PieDisabled")
            {
                Bootstrap.Say(item.Text + ".");
                return;
            }

            if (item.Lot != null)
            {
                MoveInto(item);
                return;
            }

            if (item.Kind == "CasPart")
            {
                WearPart(item);
                return;
            }

            if (item.Kind == "CasField")
            {
                StartCasEdit(item);
                return;
            }
            if (item.Kind == "CasChoice")
            {
                // A short list to choose from, Up and Down, as the wish list.
                CasField field = item.CasField;
                CasScreen.OpenChoiceList(field);
                if (CasScreen.Choosing == CasField.None) { CycleCasChoice(item); return; }
                Rescan();
                mIndex = 0;
                for (int i = 0; i < mItems.Count; i++)
                {
                    if ((mItems[i].Text ?? "").EndsWith(", current")) { mIndex = i; break; }
                }
                mSpokenGroup = null;
                Bootstrap.Say((field == CasField.Gender ? "Gender" : "Age") + ", " + mItems.Count +
                              " choices. Up and Down move, Enter picks, Escape goes back. " + Current());
                return;
            }
            if (item.Kind == "CasChoicePick")
            {
                CasField field = item.CasField;
                CasScreen.PickChoice(item);
                ReturnToCasChoice(field);
                return;
            }

            if (item.Kind == "TextEdit")
            {
                StartTyping(item);
                return;
            }
            if (item.Slider != null)
            {
                Bootstrap.Say(item.Spoken);
                return;
            }

            // A dropdown is a button with a hidden panel inside holding the
            // list; reveal it rather than pretending to click.
            if (Expand(item)) return;

            if (item.Grid != null && ClickGridRow(item))
            {
                if (mExpanded != null)
                {
                    Collapse();
                    Bootstrap.Say(item.Text + " selected.");
                }
                else
                {
                    Bootstrap.Say(item.Text + " chosen.");
                }
                return;
            }

            if (!item.Clickable)
            {
                Bootstrap.Say(item.Text);
                return;
            }

            // A greyed-out button does nothing for a mouse either; pressing
            // one threw inside the game ("Nullable object must have a value").
            if (item.Disabled)
            {
                Bootstrap.Say(item.Text + " is unavailable right now.");
                return;
            }

            try
            {
                uint handle = HandleOf(item.Target);
                if (handle == 0)
                {
                    Bootstrap.Say("Could not reach " + item.Text + ".");
                    return;
                }

                // If we are clicking a real Button inside a dialog, the click
                // IS the whole operation - its handler runs and usually closes
                // the dialog. Sending a trigger afterwards ends the dialog a
                // SECOND time and crashes the game.
                //
                // I first wrote this as "id 2 or id 3", the standard OK/Cancel
                // ids, which was too narrow: the traits dialog's Accept is id
                // 13 and crashed exactly the same way. The rule is about the
                // control being a button, not about which id it happens to use.
                bool buttonInDialog = mIsModal && (item.Target is Button);

                // In a dialog, run the button's own Click handlers directly:
                // the native click never reached Create-a-Sim's "Name" dialog
                // Accept (id 32), so it could not be closed once the game's
                // Enter stopped accepting it by accident.
                if (!buttonInDialog || !InvokeClickHandlers((Button)item.Target))
                {
                    Send(handle, kButtonClickEvent, "click", item.Id);
                }
                if (!buttonInDialog)
                {
                    Send(handle, kMouseDownEvent, "mousedown", item.Id);
                    Send(handle, kMouseUpEvent, "mouseup", item.Id);
                }

                // Triggers are a fallback for dialog controls that are NOT
                // buttons and so have no click handler of their own.
                if (mIsModal && !buttonInDialog)
                {
                    uint dialog = HandleOf(mMenu);
                    if (dialog != 0)
                    {
                        int code = IsCancel(item.Text) ? kCancelTrigger : kOkTrigger;
                        if (code == kOkTrigger) RestoreDialogSelection();
                        SendTrigger(dialog, code);
                    }
                }
                Bootstrap.Log("activated " + item.Text + " (id " + item.Id + ")");
                Bootstrap.Say(item.Text + " chosen.");
                mSurfaceHandle = 0u;      // pressing things reveals things
            }
            catch (Exception ex)
            {
                Bootstrap.Log("activate failed on " + item.Text + ": " + ex.Message);
                Bootstrap.Say("Could not activate " + item.Text + ".");
            }
        }

        /// <summary>
        /// A visible modal, not the one the player just answered, with at least
        /// one enabled button. The answered login prompt lingers through the
        /// start of a load with "Return to Menu" still enabled; it is not live.
        /// </summary>
        private bool LiveModalUp()
        {
            try
            {
                WindowBase modal = UIManager.GetModalWindow();
                if (modal == null || modal.Disposed || !modal.Visible) return false;
                if (mActivatedModal != 0u && HandleOf(modal) == mActivatedModal) return false;
                return HasEnabledButton(modal, 0);
            }
            catch
            {
                return false;
            }
        }

        private static bool HasEnabledButton(WindowBase win, int depth)
        {
            if (win == null || depth > 8) return false;
            try
            {
                if (!win.Visible) return false;
                Button b = win as Button;
                if (b != null && b.Enabled && !InsideScrollbar(b)) return true;
            }
            catch
            {
                return false;
            }
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                if (HasEnabledButton(child, depth + 1)) return true;
            }
            return false;
        }

        /// <summary>An item that opens a further list (Right opens it, as Enter does).</summary>
        private static bool IsOpener(Item item)
        {
            switch (item.Kind)
            {
                case "BuyView": case "BuyRoomType": case "BuyRoomSub": case "BuyCategory": case "BuySub":
                case "Submenu": case "PiePicker": case "FamilyPair": case "CasWish": case "CasTraits":
                    return true;
                case "Hub":
                    return item.Command != null && item.Command.StartsWith("open:");
            }
            return false;
        }

        /// <summary>Is this window part of a Create-a-Sim panel (a CAS* class above it)?</summary>
        private static bool InsideCas(WindowBase win)
        {
            WindowBase w = win;
            for (int i = 0; i < 20 && w != null; i++)
            {
                try
                {
                    if (w.GetType().Name.StartsWith("CAS")) return true;
                    w = w.Parent;
                }
                catch
                {
                    return false;
                }
            }
            return false;
        }

        /// <summary>Re-read the screen and keep the cursor where it is.</summary>
        private void RefreshInPlace()
        {
            int at = mIndex;
            Rescan();
            if (at < mItems.Count) mIndex = at;
        }

        /// <summary>Re-read Create-a-Sim and put the cursor on the item of this kind.</summary>
        // ------------------------------------------- main menu save options
        private int mSaveCursor;

        private static string FirstPartOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int comma = text.IndexOf(", ");
            return comma < 0 ? text : text.Substring(0, comma);
        }

        private void RunSaveOption(Item option)
        {
            Item save = MainMenuScreen.OptionsSave;
            string c = option.Command ?? "back";
            Bootstrap.Log("main menu save option: " + c);
            if (c == "back" || save == null)
            {
                CloseSaveOptions();
                return;
            }
            if (c == "play")
            {
                MainMenuScreen.CloseOptions();
                MainMenuScreen.Choose(save);
                mSurfaceHandle = 0u;     // the login prompt or loading screen comes next
                return;
            }
            string saveName = FirstPartOf(save.Text);
            if (c == "delete")
            {
                // The mod's own question first, No on top.
                MainMenuScreen.AskDelete();
                Rescan();
                mIndex = 0;
                mSpokenGroup = mItems.Count > 0 ? mItems[0].Group : null;
                Bootstrap.Say("Delete " + saveName + "? " + Current());
                return;
            }
            if (c == "deleteno")
            {
                MainMenuScreen.CancelDelete();
                Rescan();
                mIndex = 0;
                mSpokenGroup = mItems.Count > 0 ? mItems[0].Group : null;
                Bootstrap.Say(saveName + " kept. " + Current());
                return;
            }
            if (c == "deleteyes") c = "delete";
            Button b = MainMenuScreen.SaveButton(option, c);
            if (b == null)
            {
                Bootstrap.Say("Could not find the game's " + (c == "copy" ? "Copy" : "Delete") + " button.");
                return;
            }
            // Not refused when greyed out: after one delete the game leaves
            // Copy and Delete greyed until a save picture is clicked again,
            // yet both only need a save selected (SaveButton selects it), so
            // "not available" was wrong for every save after the first.
            MainMenuScreen.CloseOptions();
            if (c == "delete")
            {
                // Already confirmed on our own question: answer the game's
                // "are you sure" for the player when it opens.
                mAutoConfirmUntil = DateTime.Now.AddSeconds(6);
                mDeletingName = saveName;
                Bootstrap.Log("main menu: deleting " + saveName);
                Bootstrap.Say("Deleting " + saveName + ".");
            }
            else
            {
                // Copy asks for a name: go straight into typing it.
                mSearchAuto = true;
            }
            // The button's own handlers, which do not care that it is greyed;
            // a native click on a greyed button is ignored.
            if (!InvokeClickHandlers(b)) PressButton(b);
            mSurfaceHandle = 0u;
        }

        private DateTime mAutoConfirmUntil = DateTime.MinValue;
        private string mDeletingName;

        private void CloseSaveOptions()
        {
            MainMenuScreen.CloseOptions();
            Rescan();
            mIndex = (mSaveCursor >= 0 && mSaveCursor < mItems.Count) ? mSaveCursor : 0;
            mSpokenGroup = null;
            Bootstrap.Say("Saved games. " + Current());
        }

        /// <summary>Re-read Create-a-Sim with the cursor on the Gender or Age item.</summary>
        private void ReturnToCasChoice(CasField field)
        {
            Rescan();
            mIndex = 0;
            for (int i = 0; i < mItems.Count; i++)
            {
                if (mItems[i].Kind == "CasChoice" && mItems[i].CasField == field) { mIndex = i; break; }
            }
            mSpokenGroup = null;
        }

        /// <summary>The mod's own action menu for an object or Sim, as Enter in the scanner opens it (look mode's click falls back to this).</summary>
        public static void OpenActionsFor(Sims3.Gameplay.Abstracts.GameObject o)
        {
            MenuReader reader = sInstance;
            if (reader == null || o == null) return;
            Item it = new Item();
            it.Kind = "ScanTarget";
            it.Obj = o;
            try { it.Text = Words.Clean(o is Sims3.Gameplay.Actors.Sim ? ((Sims3.Gameplay.Actors.Sim)o).Name : o.GetLocalizedName()); } catch { it.Text = "That"; }
            reader.mHub = null;
            reader.OpenPie(it);
        }

        /// <summary>Press a game button through its own click handlers (for screens that press buttons for the player).</summary>
        public static bool ClickGameButton(Button button)
        {
            return button != null && InvokeClickHandlers(button);
        }

        private void ReturnToCasItem(string kind)
        {
            Rescan();
            mIndex = 0;
            for (int i = 0; i < mItems.Count; i++)
            {
                if (mItems[i].Kind == kind) { mIndex = i; break; }
            }
            mSpokenGroup = null;
        }

        private static string KeyName(int key)
        {
            switch (key)
            {
                case kVkReturn: return "Enter";
                case kVkEscape: return "Escape";
                case kVkUp: return "Up";
                case kVkDown: return "Down";
                case kVkLeft: return "Left";
                case kVkRight: return "Right";
                case kVkHome: return "Home";
                case kVkEnd: return "End";
                case kVkBack: return "Backspace";
                case kVkSpace: return "Space";
                case kVkPageUp: return "PageUp";
                case kVkPageDown: return "PageDown";
                case kVkF6: return "F6";
                case kVkF7: return "F7";
                case kVkF8: return "F8";
            }
            if (key >= 65 && key <= 90) return ((char)key).ToString();
            return "vk" + key;
        }

        /// <summary>Flip a checkbox and tell its owner; never falls back to pressing.</summary>
        private void ToggleCheckbox(Item item)
        {
            try
            {
                Button box = item.Target as Button;
                if (box == null) return;
                bool now = !box.Selected;
                box.Selected = now;
                uint handle = HandleOf(box);
                if (handle != 0) Send(handle, kButtonClickEvent, "click", item.Id);
                Bootstrap.Log("toggled " + item.Text + " -> " + now);
                Bootstrap.Say(item.Text + ", " + (now ? "checked" : "not checked"));
            }
            catch (Exception ex)
            {
                Bootstrap.Log("checkbox toggle failed: " + ex.Message);
                Bootstrap.Say("Could not change " + item.Text + ".");
            }
        }

        /// <summary>Space flips a checkbox; on anything else it presses.</summary>
        private void Toggle()
        {
            if (mItems.Count == 0) return;
            Item item = mItems[mIndex];
            if (mIsModal && IsDoNotShowAgain(item))
            {
                ToggleCheckbox(item);
                return;
            }
            if (item.Kind == "PickTrait" && item.Trait != null)
            {
                TraitPickerScreen.Describe(item);
                return;
            }
            if (item.Kind == "CasWishPick" && item.Wish != null)
            {
                CasScreen.DescribeWish(item);
                return;
            }
            if (item.Kind == "BuyProduct" && item.Product != null)
            {
                Bootstrap.Say(Buy.Describe(item.Product));
                return;
            }
            if (item.Kind == "PickRow" && mPie != null && mPie.Picking != null &&
                mPie.Picking.mNumSelectableRows != 1)
            {
                ToggleRow(item);
                return;
            }
            Button box = item.Target as Button;
            if (box == null || item.Grid != null)
            {
                Activate();
                return;
            }
            try
            {
                bool now = !box.Selected;
                box.Selected = now;
                uint handle = HandleOf(item.Target);
                if (handle != 0) Send(handle, kButtonClickEvent, "click", item.Id);
                Bootstrap.Log("toggled " + item.Text + " -> " + now);
                Bootstrap.Say(item.Text + ", " + (now ? "checked" : "unchecked"));
                mSurfaceHandle = 0u;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("toggle failed: " + ex.Message);
                Activate();
            }
        }

        /// <summary>Hand the keyboard to an edit field and get out of the way.</summary>
        private void StartTyping(Item item)
        {
            try
            {
                TextEdit edit = item.Window as TextEdit;
                bool readOnly = false;
                if (edit != null) { try { readOnly = edit.ReadOnly; } catch { } }
                if (readOnly)
                {
                    Bootstrap.Say(item.Text);
                    return;
                }
                UIManager.SetFocus(InputContext.kICKeyboard, item.Window);
                mEditing = item.Window;
                mTyping = true;
                mTypedAnything = false;
                mPendingEdits.Clear();
                mEditKnown = RawCaption(mEditing);
                string current = null;
                try { current = Clean(item.Window.Caption); } catch { }
                Bootstrap.Say("Editing. " +
                    (string.IsNullOrEmpty(current) ? "Empty." : current + ".") +
                    " Type now, then press escape.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("could not focus edit field: " + ex.Message);
                Bootstrap.Say("Could not edit that field.");
            }
        }

        /// <summary>
        /// Put one character into the field. Focus alone did not work - the
        /// game never routed the keystrokes - so the caption is written
        /// directly, which is the same "finish the job yourself" approach that
        /// every other control here needed.
        /// </summary>
        private void TypeCharacter(int code)
        {
            if (mEditing == null || code < 32 || code > 0xFFFF) return;
            QueueEdit(code);
        }

        // Some boxes (the search box, StringInputDialog) type for themselves
        // once focused; others never see the keys. Writing every letter
        // ourselves doubled them in the first kind; writing none left the
        // second kind empty. So each keystroke waits one frame: if the box
        // changed by then the game typed it, otherwise the mod does. Either
        // way the letter is spoken.
        private readonly List<int> mPendingEdits = new List<int>();   // char codes; 8 = backspace
        private int mPendingFrame;
        private string mEditKnown;      // the box's text as we last saw it

        private void QueueEdit(int code)
        {
            if (mEditKnown == null) mEditKnown = RawCaption(mEditing);
            mPendingEdits.Add(code);
            mPendingFrame = mAttempts;
        }

        private static string RawCaption(WindowBase w)
        {
            try { return w == null ? "" : (w.Caption ?? ""); }
            catch { return ""; }
        }

        /// <summary>
        /// What changed between two versions of a box's text, as a screen
        /// reader says it: the letters added, or "Deleted x" and what is left.
        /// </summary>
        private static string EditDiff(string was, string now)
        {
            was = was ?? ""; now = now ?? "";
            if (Words.Clean(was) == "Click Here to Edit") was = "";
            if (now.Length > was.Length && now.StartsWith(was))
            {
                List<string> added = new List<string>();
                foreach (char ch in now.Substring(was.Length)) added.Add(CharWord(ch));
                return string.Join(", ", added.ToArray());
            }
            if (now.Length < was.Length && was.StartsWith(now))
            {
                string gone = was.Substring(now.Length);
                string left = Words.Clean(now) ?? "";
                return "Deleted " + (gone.Length == 1 ? CharWord(gone[0]) : Words.Clean(gone)) +
                       (left.Length == 0 ? ", empty" : left.Length <= 20 ? ", " + left : "");
            }
            string whole = Words.Clean(now);
            return string.IsNullOrEmpty(whole) ? "Empty" : whole;
        }

        private void ProcessPendingEdits()
        {
            if (mEditing == null) { mPendingEdits.Clear(); return; }
            if (mPendingEdits.Count == 0)
            {
                // Boxes that type for themselves (the search box) never pass
                // their letters on to the mod - only the result shows. So
                // watch the text and say whatever changed.
                if (!mTyping) return;
                string seen = RawCaption(mEditing);
                if (mEditKnown == null) { mEditKnown = seen; return; }
                if (seen != mEditKnown)
                {
                    string change = EditDiff(mEditKnown, seen);
                    mEditKnown = seen;
                    mTypedAnything = true;
                    Bootstrap.Say(change);
                }
                return;
            }
            if (mAttempts <= mPendingFrame) return;     // give the game its frame
            string now = RawCaption(mEditing);
            bool gameTyped = now != mEditKnown;
            if (gameTyped)
            {
                // The game did it: say what actually changed, not what we
                // guessed the keys would do.
                mPendingEdits.Clear();
                string typed = EditDiff(mEditKnown, now);
                mEditKnown = now;
                mTypedAnything = true;
                Bootstrap.Say(typed);
                return;
            }
            string text = mEditKnown ?? "";
            List<string> said = new List<string>();
            foreach (int code in mPendingEdits)
            {
                // The game seeds some boxes with prompt text; the first
                // keystroke replaces it.
                if (!mTypedAnything)
                {
                    mTypedAnything = true;
                    if (Words.Clean(text) == "Click Here to Edit") text = "";
                }
                if (code == 8)
                {
                    if (text.Length == 0) { said.Add("Empty"); continue; }
                    char gone = text[text.Length - 1];
                    text = text.Substring(0, text.Length - 1);
                    string left = Words.Clean(text) ?? "";
                    said.Add("Deleted " + CharWord(gone) +
                             (left.Length == 0 ? ", empty" : left.Length <= 20 ? ", " + left : ""));
                }
                else
                {
                    text += (char)code;
                    said.Add(CharWord((char)code));
                }
            }
            mPendingEdits.Clear();
            if (gameTyped)
            {
                text = now;
            }
            else
            {
                try { mEditing.Caption = text; }
                catch (Exception ex) { Bootstrap.Log("typing failed: " + ex.Message); }
            }
            mEditKnown = text;
            Bootstrap.Say(string.Join(", ", said.ToArray()));
        }

        /// <summary>A typed character as a screen reader would say it.</summary>
        private static string CharWord(char c)
        {
            switch (c)
            {
                case ' ': return "space";
                case '.': return "dot";
                case ',': return "comma";
                case '-': return "dash";
                case '\'': return "apostrophe";
                case '&': return "and";
            }
            return c.ToString();
        }

        private void Backspace()
        {
            if (mEditing == null) return;
            QueueEdit(8);
        }

        private bool mTypedAnything;

        private void StopTyping()
        {
            // Letters still waiting for their frame go in first.
            if (mPendingEdits.Count > 0)
            {
                mPendingFrame = int.MinValue;
                try { ProcessPendingEdits(); } catch { }
            }
            mEditKnown = null;
            string text = null;
            try { if (mEditing != null) text = Clean(mEditing.Caption); }
            catch { }
            mTyping = false;
            mEditing = null;
            mSurfaceHandle = 0u;
            Bootstrap.Say("Done. " + (string.IsNullOrEmpty(text) ? "Empty." : text));
        }

        /// <summary>Close an open dropdown and re-read what is left.</summary>
        private void Collapse()
        {
            if (mExpanded == null) return;
            try { mExpanded.Visible = false; }
            catch (Exception ex) { Bootstrap.Log("collapse failed: " + ex.Message); }
            mExpanded = null;
            mExpandedName = null;
            mIndex = 0;
            mSurfaceHandle = 0u;
        }

        private int mDumpCount;

        /// <summary>Everything on screen, with structure, written to the log.</summary>
        private void DumpTree()
        {
            try
            {
                Bootstrap.Log("");
                Bootstrap.Log("=== screen structure ===");
                mDumpCount = 0;
                DumpNode(mMenu, 0);
                Bootstrap.Log("=== " + mDumpCount + " windows ===");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("dump failed: " + ex.Message);
            }
        }

        private void DumpNode(WindowBase win, int depth)
        {
            if (win == null || depth > kMaxDepth || mDumpCount > 2500) return;

            // VISIBLE ONLY. A dump full of hidden store panels burned its whole
            // budget before reaching anything the player could touch.
            try { if (!win.Visible) return; }
            catch { return; }

            mDumpCount++;
            string pad = new string(' ', depth * 2);
            string kind = "?";
            try { kind = win.GetType().Name; } catch { }
            uint id = 0;
            try { id = win.ID; } catch { }
            string caption = null;
            try { caption = Clean(win.Caption); } catch { }
            string tip = null;
            try { tip = Clean(win.TooltipText); } catch { }

            string line = pad + kind + " id=" + id;
            if (!string.IsNullOrEmpty(caption)) line += "  \"" + caption + "\"";
            if (!string.IsNullOrEmpty(tip)) line += "  tip=\"" + tip + "\"";
            try { if (win is ItemGrid) line += "  [LIST]"; }
            catch { }
            Bootstrap.Log(line);

            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                DumpNode(child, depth + 1);
            }
        }

        /// <summary>Reveal a collapsed dropdown panel, if this is one.</summary>
        private bool Expand(Item item)
        {
            if (item.Target == null) return false;
            try
            {
                for (uint i = 0; ; i++)
                {
                    WindowBase child;
                    try { child = item.Target.GetChildByIndex(i); }
                    catch { break; }
                    if (child == null) break;

                    bool hidden = false;
                    try { hidden = !child.Visible; } catch { continue; }
                    if (!hidden) continue;
                    if (FindGrid(child, 0) == null) continue;

                    child.Visible = true;
                    mExpanded = child;
                    mExpandedName = item.Text;
                    mSurfaceHandle = 0u;         // force a re-read
                    Bootstrap.Log("expanded dropdown under " + item.Text);
                    Bootstrap.Say(item.Text + ", expanded. Up and down to " +
                                  "choose, enter to select, escape to cancel.");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("expand failed for " + item.Text + ": " + ex.Message);
            }
            return false;
        }

        /// <summary>Any ItemGrid beneath this window, however it is nested.</summary>
        private ItemGrid FindGrid(WindowBase win, int depth)
        {
            if (win == null || depth > 6) return null;
            ItemGrid grid = win as ItemGrid;
            if (grid != null) return grid;
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                grid = FindGrid(child, depth + 1);
                if (grid != null) return grid;
            }
            return null;
        }

        /// <summary>
        /// Activate a list row the way a real click does - WITH A POSITION.
        ///
        /// Two wrong guesses preceded this one. Grid rows are not buttons, so
        /// clicking them did nothing; and ItemGrid.ItemClicked, which looked
        /// like the answer, is not what the main menu listens for. The popup
        /// menu wires itself up like this:
        ///
        ///     mMenuGrid.InternalGrid.MouseUp += OnMouseUp;
        ///
        /// and the handler does GetItemAtPosition(eventArgs.MousePosition),
        /// hit-testing an actual cursor location. That is why every synthetic
        /// event failed: they all carried position (0,0), which is outside every
        /// cell but the first.
        ///
        /// UIMouseEventArgs.MousePosition is just (mF1, mF2), and ProcessEvent
        /// takes f1 and f2 - so we can aim the click at the middle of the cell
        /// we mean. Position is in ITEMGRID coordinates, hence the round trip
        /// through screen space.
        /// </summary>
        private bool ClickGridRow(Item item)
        {
            try
            {
                ItemGrid grid = item.Grid;
                WindowBase cell = null;
                foreach (ItemGridCellItem entry in grid.Items)
                {
                    if (entry.mWin == null) continue;
                    if (Contains(entry.mWin, item.Window)) { cell = entry.mWin; break; }
                }
                if (cell == null)
                {
                    Bootstrap.Log("grid row " + item.Text + ": no cell matched");
                    return false;
                }

                Rect area = cell.Area;
                Vector2 middle = new Vector2(
                    (area.TopLeft.x + area.BottomRight.x) * 0.5f,
                    (area.TopLeft.y + area.BottomRight.y) * 0.5f);
                // area is relative to the cell's PARENT, so convert from there.
                WindowBase parent = cell.Parent;
                Vector2 screen = (parent != null)
                    ? parent.WindowToScreen(middle) : cell.WindowToScreen(middle);
                Vector2 inGrid = grid.ScreenToWindow(screen);

                uint inner = 0;
                try
                {
                    PropertyInfo ig = typeof(ItemGrid).GetProperty("InternalGrid",
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    Grid g = (ig != null) ? ig.GetValue(grid, null) as Grid : null;
                    if (g == null)
                    {
                        FieldInfo gf = typeof(ItemGrid).GetField("mGrid",
                            BindingFlags.NonPublic | BindingFlags.Instance);
                        if (gf != null) g = gf.GetValue(grid) as Grid;
                    }
                    inner = HandleOf(g);
                }
                catch
                {
                }
                if (inner == 0)
                {
                    Bootstrap.Log("grid row " + item.Text + ": no inner grid");
                    return false;
                }

                // Ask the grid the same question its own handler will ask. If
                // this says no, our coordinates are wrong; if it says yes and
                // the click still does nothing, the event is not being
                // delivered. Those are different bugs and worth separating
                // before guessing again.
                ItemGridCellItem probe = default(ItemGridCellItem);
                bool hit = false;
                try { hit = grid.GetItemAtPosition(inGrid, ref probe); }
                catch (Exception ex) { Bootstrap.Log("hit test threw: " + ex.Message); }
                bool sameCell = hit && probe.mWin != null &&
                                HandleOf(probe.mWin) == HandleOf(cell);
                Bootstrap.Log("grid row " + item.Text + " at " + inGrid.x + "," +
                              inGrid.y + " hitTest=" + hit + " sameCell=" + sameCell);

                // Synthetic mouse events are a dead end here, and this was
                // measured rather than assumed: the event ARRIVED at the grid
                // (our own probe handler saw it, right position, right button)
                // and the grid's own hit test agreed the point was this very
                // cell - and the popup still did nothing. Managed events reach
                // the managed layer but do not drive the game's real input path.
                //
                // So stop imitating a click and finish the job the click would
                // have done. PopupMenu.Show is sitting inside StartModal waiting
                // for exactly two things to happen:
                //
                //     mResult = menuItem.mIndex;
                //     StopModal();
                //
                // Both are reachable by reflection, and doing them directly is
                // more honest than pretending a mouse moved.
                // Most grids DO use ItemClicked - the town list is wired
                // exactly that way. Only the Options popup listens for a raw
                // MouseUp instead, so try the common case first and fall back.
                // Select first, then commit. A single click on a trait only
                // enables the Add Trait button - OnAvailableTraitsGridItemClicked
                // does nothing else - while the DOUBLE click is what calls
                // AddTrait. Enter should mean "choose this", so it has to do
                // both, in that order.
                bool selected = RaiseItemClicked(item.Grid, cell, probe.mTag);
                bool committed = RaiseItemEvent(item.Grid, "ItemDoubleClicked",
                                                cell, probe.mTag);
                if (selected || committed) return true;
                if (FinishPopupMenu(probe)) return true;

                Bootstrap.Log("grid row " + item.Text +
                              ": no way to activate this list");
                return false;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("grid click failed for " + item.Text + ": " +
                              ex.Message);
                return false;
            }
        }

        private bool mWatchingGrid;

        /// <summary>Did our synthetic mouse event reach this window at all?</summary>
        private void OnGridMouseProbe(WindowBase sender, UIMouseEventArgs args)
        {
            try
            {
                Bootstrap.Log("PROBE mouseup arrived at the grid, position " +
                              args.MousePosition.x + "," + args.MousePosition.y +
                              " key=" + args.MouseKey);
            }
            catch
            {
                Bootstrap.Log("PROBE mouseup arrived at the grid");
            }
        }

        /// <summary>
        /// Complete an open PopupMenu selection the way its own handler would.
        /// Returns false when the front-most thing is not a PopupMenu, so other
        /// kinds of list fall through to whatever else we can try.
        /// </summary>
        private bool FinishPopupMenu(ItemGridCellItem cellItem)
        {
            try
            {
                if (cellItem.mTag == null) return false;

                Type popup = typeof(PopupMenu);
                FieldInfo dialogField = popup.GetField("sDialog",
                    BindingFlags.NonPublic | BindingFlags.Static);
                object dialog = (dialogField == null)
                    ? null : dialogField.GetValue(null);
                if (dialog == null) return false;

                // MenuItem is a private struct of (mTitle, mIndex).
                FieldInfo indexField = cellItem.mTag.GetType().GetField("mIndex",
                    BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance);
                if (indexField == null)
                {
                    Bootstrap.Log("popup: tag is a " +
                                  cellItem.mTag.GetType().Name +
                                  ", not a menu item");
                    return false;
                }
                int index = Convert.ToInt32(indexField.GetValue(cellItem.mTag));

                FieldInfo resultField = popup.GetField("mResult",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (resultField == null) return false;
                resultField.SetValue(dialog, index);

                MethodInfo stop = null;
                for (Type t = popup; t != null && stop == null; t = t.BaseType)
                {
                    stop = t.GetMethod("StopModal",
                        BindingFlags.NonPublic | BindingFlags.Public |
                        BindingFlags.Instance, null, Type.EmptyTypes, null);
                }
                if (stop == null)
                {
                    Bootstrap.Log("popup: no StopModal found");
                    return false;
                }
                stop.Invoke(dialog, null);
                Bootstrap.Log("popup: selected index " + index + " and closed");
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("popup finish failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Raise ItemGrid.ItemClicked, which is what most lists listen for.
        /// The event is public but only its owner may raise it, so the backing
        /// delegate is fetched by reflection.
        /// </summary>
        private bool RaiseItemClicked(ItemGrid grid, WindowBase cell, object tag)
        {
            return RaiseItemEvent(grid, "ItemClicked", cell, tag);
        }

        /// <summary>
        /// Raise one of ItemGrid's field-like events. Public to read, but only
        /// its owner may raise it, so the backing delegate comes by reflection.
        /// </summary>
        private bool RaiseItemEvent(ItemGrid grid, string eventName,
                                    WindowBase cell, object tag)
        {
            try
            {
                FieldInfo f = typeof(ItemGrid).GetField(eventName,
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Delegate handler = (f == null) ? null : f.GetValue(grid) as Delegate;
                if (handler == null) return false;
                bool isDouble = eventName == "ItemDoubleClicked";
                ItemGridCellClickEvent click = new ItemGridCellClickEvent(
                    cell, tag, MouseKeys.kMouseLeft, Modifiers.kModifierMaskNone,
                    isDouble);
                handler.DynamicInvoke(grid, click);
                Bootstrap.Log("raised " + eventName + " on the grid");
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log(eventName + " raise failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>A mouse event that actually lands somewhere.</summary>
        private static void SendMouse(uint handle, uint eventType, Vector2 at)
        {
            try
            {
                bool result = false;
                int arg2 = 0;
                UIManager.ProcessEvent(handle, eventType, handle, handle,
                    (int)MouseKeys.kMouseLeft, arg2, 0,
                    at.x, at.y, 0f, 0f, ref result, null);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("mouse event failed: " + ex.Message);
            }
        }

        /// <summary>Is `needle` this window or one of its descendants?</summary>
        private bool Contains(WindowBase win, WindowBase needle)
        {
            if (win == null || needle == null) return false;
            if (ReferenceEquals(win, needle)) return true;
            uint a = HandleOf(win), b = HandleOf(needle);
            if (a != 0 && a == b) return true;
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                if (Contains(child, needle)) return true;
            }
            return false;
        }

        /// <summary>A dialog trigger, whose code rides in arg2.</summary>
        private static void SendTrigger(uint handle, int triggerCode)
        {
            try
            {
                bool result = false;
                int arg2 = triggerCode;      // UITriggerEventArgs.TriggerCode
                UIManager.ProcessEvent(handle, kTriggerDownEvent, handle, handle,
                    0, arg2, 0, 0f, 0f, 0f, 0f, ref result, null);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trigger failed: " + ex.Message);
            }
        }

        /// <summary>Does this button mean "no"? Cancel gets a different trigger.</summary>
        private static bool IsCancel(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string t = text.ToLower();
            return t == "cancel" || t == "no" || t.StartsWith("cancel");
        }

        /// <summary>
        /// Dispatch one event at a window. `buttonId` matters more than it
        /// looks: UIButtonClickEventArgs.ButtonID is just mArg1, and dialog
        /// handlers switch on it -
        ///
        ///     if (eventArgs.ButtonID == 2) { ... EndDialog(2); }
        ///     else if (eventArgs.ButtonID == 3) { ... EndDialog(3); }
        ///
        /// - so a click sent with everything zeroed arrives as button 0 and is
        /// quietly ignored. Every click we sent to a dialog fell through both
        /// branches and did nothing at all.
        /// </summary>
        /// <summary>
        /// Press a real Button the way its Click handler expects, for
        /// providers that know exactly which button they mean.
        /// </summary>
        public static bool PressButton(Button button)
        {
            if (button == null)
            {
                Bootstrap.Log("press: no button");
                return false;
            }
            uint handle = HandleOf(button);
            if (handle == 0) return false;
            uint id = 0;
            try { id = button.ID; } catch { }
            Send(handle, kButtonClickEvent, "press", id);
            return true;
        }

        private static bool Send(uint handle, uint eventType, string label,
                                 uint buttonId)
        {
            try
            {
                bool result = false;
                int arg2 = 0;
                UIManager.ProcessEvent(handle, eventType, handle, handle,
                    (int)buttonId, arg2, 0, 0f, 0f, 0f, 0f, ref result, null);
                return result;
            }
            catch (Exception ex)
            {
                Bootstrap.Log(label + " threw: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Names we supply ourselves, by window id, for controls the game leaves
        /// nameless. These ids are stable across launches - they come from the
        /// UI layout resources, not from allocation - so a table like this is
        /// sound, and it is the only way an icon-only button ever gets a word.
        /// Anything listed here has been confirmed by pressing it.
        /// </summary>
        private static string NameFor(uint id)
        {
            switch (id)
            {
                case 3604647425u: return "Start playing this town";
                case 3604647169u: return "New game panel";
                // BorderTreatmentsController: the frame round the screen.
                case 114544657u: return "Recording video. Stop recording";
                case 114544658u: return "Paused. Unpause";
                case 114544659u: return "Map view. Leave map view";
                default: return null;
            }
        }

        /// <summary>
        /// A household portrait in the HUD's Skewer (the column of faces):
        /// slot containers 4143817985-92 (Sims) and 4143818017-24 (pets), the
        /// portrait itself is child 3, its "go home" button child 4. The game
        /// keeps who is in each slot in Skewer.mHouseholdItems[i].mSimInfo.
        /// Null if this is not a portrait button.
        /// </summary>
        private static string SkewerName(WindowBase win, out bool goHome)
        {
            goHome = false;
            try
            {
                uint id = win.ID;
                if (id != 3u && id != 4u) return null;
                WindowBase slot = win.Parent;
                if (slot == null) return null;
                uint sid = slot.ID;
                bool pet = sid >= 4143818017u && sid <= 4143818024u;
                if (!pet && (sid < 4143817985u || sid > 4143817992u)) return null;
                int index = (int)(sid - (pet ? 4143818017u : 4143817985u));
                goHome = id == 4u;
                Type skewer = typeof(Sims3.UI.Hud.SimInfo).Assembly.GetType("Sims3.UI.Hud.Skewer");
                if (skewer == null) return null;
                object instance = skewer.GetField("sInstance", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                Array slots = skewer.GetField(pet ? "mPetItems" : "mHouseholdItems", BindingFlags.NonPublic | BindingFlags.Instance)
                                    .GetValue(instance) as Array;
                if (slots == null || index >= slots.Length) return null;
                object entry = slots.GetValue(index);
                Sims3.UI.Hud.SimInfo info = entry.GetType().GetField("mSimInfo").GetValue(entry) as Sims3.UI.Hud.SimInfo;
                return info == null ? null : Words.Clean(info.mName);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The household Sim with this name, for the portrait buttons.</summary>
        private static Sims3.Gameplay.Actors.Sim SimNamed(string name)
        {
            foreach (Sims3.Gameplay.Actors.Sim s in Who.Household())
            {
                try { if (Words.Clean(s.FullName) == name || Words.Clean(s.FirstName) == name) return s; } catch { }
            }
            return null;
        }

        /// <summary>The nearest ancestor (up to 7 levels) whose class name contains this, or null.</summary>
        private static WindowBase AncestorOfType(WindowBase win, string type)
        {
            WindowBase w = win;
            for (int i = 0; i < 7 && w != null; i++)
            {
                try { w = w.Parent; } catch { return null; }
                if (w == null) return null;
                string n = null;
                try { n = w.GetType().Name; } catch { }
                if (n != null && n.Contains(type)) return w;
            }
            return null;
        }

        /// <summary>
        /// Icon buttons the game never names, recognised by where they sit:
        /// a notification's close and picture buttons (StyledNotification ids
        /// 20, 5 and 7, inside the notification tray's slide window
        /// 160758027), the action queue's cancel buttons, the Sim portrait.
        /// </summary>
        private static string NameByPlace(WindowBase win, uint id)
        {
            bool inTray = false;
            try
            {
                WindowBase w = win;
                for (int i = 0; i < 5 && w != null; i++)
                {
                    w = w.Parent;
                    if (w != null && w.ID == 160758027u) { inTray = true; break; }
                }
            }
            catch
            {
            }
            if (inTray || AncestorOfType(win, "Notification") != null)
            {
                if (id == 20u) return "Close this notification";
                if (id == 5u || id == 7u) return "Look at who this notification is about";
                if (id == 11u) return "Notification, previous choice";
                if (id == 12u) return "Notification, next choice";
            }
            WindowBase queued = AncestorOfType(win, "InteractionQueueItem");
            if (queued != null)
            {
                string action = null;
                try
                {
                    Sims3.Gameplay.Actors.Sim sim = Who.Active();
                    uint at = queued.ID;
                    if (sim != null)
                    {
                        List<Sims3.Gameplay.Interactions.InteractionInstance> list =
                            new List<Sims3.Gameplay.Interactions.InteractionInstance>(sim.InteractionQueue.InteractionList);
                        if (at < list.Count) action = Words.Clean(list[(int)at].GetInteractionName());
                    }
                }
                catch
                {
                }
                return string.IsNullOrEmpty(action) ? "Cancel this queued action" : "Cancel " + action;
            }
            if (AncestorOfType(win, "SimDisplay") != null) return "Your Sim's portrait";
            bool goHome;
            string portrait = SkewerName(win, out goHome);
            if (portrait != null) return goHome ? "Send " + portrait + " home" : portrait + ", household portrait";
            return null;
        }

        /// <summary>
        /// The best words available for a control, in order of trustworthiness.
        ///
        /// TooltipText is the find here: the game sets it from its own localised
        /// strings, so an icon-only button that carries no caption anywhere
        /// still knows what it is - and it will be right in every language,
        /// which a table of ours never would be.
        /// </summary>
        private string Label(WindowBase win, uint id)
        {
            string text = null;
            try { text = Clean(win.Caption); } catch { }
            if (!string.IsNullOrEmpty(text)) return text;

            // Before the tooltip: slots whose tooltip is an instruction ("Add
            // Traits" on every trait icon) but whose Tag holds the real thing.
            text = SlotLabel(win, id);
            if (!string.IsNullOrEmpty(text)) return text;

            try { text = Clean(win.TooltipText); } catch { }
            if (!string.IsNullOrEmpty(text)) return text;

            text = FirstCaption(win, 0);
            if (!string.IsNullOrEmpty(text)) return text;

            text = FirstTooltip(win, 0);
            if (!string.IsNullOrEmpty(text) && text.Length <= 60) return text;

            text = NameFor(id);
            if (!string.IsNullOrEmpty(text)) return text;

            text = NameByPlace(win, id);
            if (!string.IsNullOrEmpty(text)) return text;

            // A catalogue thumbnail carries no words at all - hairstyles,
            // freckles, clothing are pictures. But the grid cell's TAG is the
            // data object behind the picture, and the game names those itself
            // with CASUtils.PartDataGetName. Ask it the same question.
            text = NameFromTag(win);
            if (!string.IsNullOrEmpty(text)) return text;


            // Ask the IMMEDIATE parent only, and only for a tooltip.
            //
            // This used to climb three levels and take any caption it found,
            // which produced confidently wrong labels: three buttons on the
            // lot-selection screen were announced as "Hairstyles can be set per
            // individual outfit category or for all categories" - a hint from a
            // completely unrelated panel. A wrong name is worse than no name,
            // because it cannot be questioned by someone who cannot see the
            // screen. A label must also be short: a sentence is help text, not
            // the name of a button.
            try
            {
                WindowBase parent = win.Parent;
                if (parent != null)
                {
                    string near = Clean(parent.TooltipText);
                    if (!string.IsNullOrEmpty(near) && near.Length <= 40)
                        return near;
                }
            }
            catch
            {
            }

            return "unlabelled button " + id;
        }

        /// <summary>Does this window contain anything? Headings do.</summary>
        private bool HasChildren(WindowBase win)
        {
            try { return win.GetChildByIndex(0u) != null; }
            catch { return false; }
        }

        /// <summary>Captions carry stray control characters; strip them.</summary>
        private static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                // Below space is noise - the Player Profile caption reads back
                // with control bytes on the end that the log then renders as
                // rubbish. Keep printable characters only.
                if (c >= ' ') sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>The first tooltip anywhere beneath a window.</summary>
        private string FirstTooltip(WindowBase win, int depth)
        {
            if (win == null || depth > 4) return null;
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                string tip = null;
                try { tip = Clean(child.TooltipText); } catch { }
                if (!string.IsNullOrEmpty(tip)) return tip;
                string deeper = FirstTooltip(child, depth + 1);
                if (!string.IsNullOrEmpty(deeper)) return deeper;
            }
            return null;
        }

        /// <summary>
        /// Name a catalogue thumbnail from the data behind it. The game does
        /// exactly this for the cells it bothers to label:
        ///
        ///     windowByExportID.TooltipText = GetPartName(preset.mPart);
        ///     ... which is CASUtils.PartDataGetName(part.Key)
        ///
        /// so the names exist; most cells just never get one attached.
        /// </summary>
        // Trait icons in Create-a-Sim (CASCharacter, CASRequiredItemsDialog):
        // ids 83890177 + slot, the trait on the button's Tag.
        private const uint kTraitSlot0 = 83890177u;
        // Lifetime wish choices: ids 117440528 + slot. Named by tooltip once
        // the Sim has traits; blank and disabled until then.
        private const uint kWishSlot0 = 117440528u;
        private const int kSlots = 5;
        // Their containers (CASRequiredItemsDialog.InitTraits / InitLifetimeWish).
        private const uint kTraitsPanel = 83886080u;
        private const uint kWishPanel = 117440512u;

        private static bool HasAncestor(WindowBase win, uint id)
        {
            WindowBase w = win;
            for (int i = 0; i < 8 && w != null; i++)
            {
                try
                {
                    w = w.Parent;
                    if (w != null && w.ID == id) return true;
                }
                catch
                {
                    return false;
                }
            }
            return false;
        }

        /// <summary>
        /// Only typed, known data: the Tag is read for the trait and wish
        /// slots and nothing else. Probing arbitrary Tag objects for a "Name"
        /// property ran unknown game code from inside the reader's tick, and
        /// the build that did it froze at the startup loading screen.
        /// </summary>
        private string SlotLabel(WindowBase win, uint id)
        {
            bool traitSlot = id >= kTraitSlot0 && id < kTraitSlot0 + kSlots;
            bool wishSlot = id >= kWishSlot0 && id < kWishSlot0 + kSlots;
            if (!traitSlot && !wishSlot) return null;
            object tag = null;
            try { tag = win.Tag; } catch { }
            // Layout ids repeat across screens, so the id alone proves nothing:
            // only inside Create-a-Sim's traits panel or lifetime-wish panel.
            if (traitSlot && !(tag is ITraitEntryInfo) && !HasAncestor(win, kTraitsPanel)) return null;
            if (wishSlot && !HasAncestor(win, kWishPanel)) return null;
            if (id >= kTraitSlot0 && id < kTraitSlot0 + kSlots)
            {
                int n = (int)(id - kTraitSlot0) + 1;
                ITraitEntryInfo trait = tag as ITraitEntryInfo;
                string name = null;
                // TraitNameInfo is a string KEY; the game localises it to show it.
                if (trait != null)
                {
                    try { name = Clean(Responder.Instance.LocalizationModel.LocalizeString(trait.TraitNameInfo)); }
                    catch { }
                }
                return string.IsNullOrEmpty(name) ? "Trait " + n + ", empty"
                                                  : "Trait " + n + ", " + name;
            }
            if (id >= kWishSlot0 && id < kWishSlot0 + kSlots)
            {
                if (tag is Sims3.UI.Hud.IInitialMajorWish) return null;   // tooltip has the name
                string tip = null;
                try { tip = Clean(win.TooltipText); } catch { }
                if (!string.IsNullOrEmpty(tip)) return null;
                return "Lifetime wish " + ((int)(id - kWishSlot0) + 1) + ", choose traits first";
            }
            return null;
        }

        private string NameFromTag(WindowBase win)
        {
            if (mGrid == null) return null;
            try
            {
                foreach (ItemGridCellItem entry in mGrid.Items)
                {
                    if (entry.mWin == null || entry.mTag == null) continue;
                    if (!Contains(entry.mWin, win)) continue;
                    return DescribeTag(entry.mTag);
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>Coax a human name out of whatever object a cell carries.</summary>
        private string DescribeTag(object tag)
        {
            try
            {
                Type t = tag.GetType();

                // A CASPart, or something holding one, can be named outright.
                object part = tag;
                FieldInfo pf = t.GetField("mPart", BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (pf != null) part = pf.GetValue(tag);
                if (part is CASPart)
                {
                    CASPart cp = (CASPart)part;
                    string name = Clean(CASUtils.PartDataGetName(cp.Key));
                    if (!string.IsNullOrEmpty(name)) return name;
                }

                // Otherwise anything that looks like a name.
                string[] names = new string[] { "mName", "Name", "mTitle",
                                                "Title", "mCaption", "Caption" };
                for (int i = 0; i < names.Length; i++)
                {
                    FieldInfo f = t.GetField(names[i], BindingFlags.Public |
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    if (f != null)
                    {
                        string v = Clean(Convert.ToString(f.GetValue(tag)));
                        if (!string.IsNullOrEmpty(v)) return v;
                    }
                    PropertyInfo pr = t.GetProperty(names[i], BindingFlags.Public |
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    if (pr != null && pr.CanRead)
                    {
                        string v = Clean(Convert.ToString(pr.GetValue(tag, null)));
                        if (!string.IsNullOrEmpty(v)) return v;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>The first caption anywhere beneath a window, for icon buttons.</summary>
        private string FirstCaption(WindowBase win, int depth)
        {
            if (win == null || depth > 4) return null;
            for (uint i = 0; ; i++)
            {
                WindowBase child;
                try { child = win.GetChildByIndex(i); }
                catch { break; }
                if (child == null) break;
                bool visible = true;
                try { visible = child.Visible; } catch { }
                if (!visible) continue;
                // A button's caption is a choice, not a title: the save-on-exit
                // prompt was announced as "Dialog. Cancel".
                bool isButton = false;
                try { isButton = child is Button; } catch { }
                if (isButton) continue;
                string text = null;
                try { text = Clean(child.Caption); } catch { }
                if (!string.IsNullOrEmpty(text)) return text;
                string deeper = FirstCaption(child, depth + 1);
                if (!string.IsNullOrEmpty(deeper)) return deeper;
            }
            return null;
        }

        /// <summary>
        /// A button that has both its own caption and a label child reports the
        /// same text twice - "Sunset Valley" appeared at [3] and [4]. One entry
        /// per clickable thing.
        /// </summary>
        /// <summary>
        /// The Options dialog's sliders carry a sentence as their tooltip
        /// ("Controls the quality of reflections on water...") with the real
        /// name and the setting as two texts after them ("Reflection Quality",
        /// "Off"), read as three stops. Make them one: "Reflection Quality,
        /// Off, slider". Sliders named by a short tooltip (Create-a-Sim's
        /// "Adjust body weight") are left as they are.
        /// </summary>
        private void FixSliderLabels()
        {
            for (int i = 0; i < mItems.Count; i++)
            {
                Item s = mItems[i];
                if (s.Slider == null || (s.Text ?? "").Length < 50) continue;
                if (i + 1 >= mItems.Count) continue;
                Item label = mItems[i + 1];
                if (label.Slider != null || label.Clickable || (label.Text ?? "").Length > 40 || string.IsNullOrEmpty(label.Text)) continue;
                string name = label.Text;
                int remove = 1;
                if (i + 2 < mItems.Count)
                {
                    Item value = mItems[i + 2];
                    if (value.Slider == null && !value.Clickable && !string.IsNullOrEmpty(value.Text) && value.Text.Length <= 20)
                    {
                        name += ", " + value.Text;
                        s.ValueText = value.Window;
                        remove = 2;
                    }
                }
                s.Text = name;
                mItems.RemoveRange(i + 1, remove);
            }
        }

        private bool AlreadyHave(string text, WindowBase target)
        {
            if (target == null) return false;
            for (int i = mItems.Count - 1; i >= 0; i--)
            {
                Item other = mItems[i];
                if (other.Target == null) continue;
                if (!ReferenceEquals(other.Target, target)) continue;
                if (other.Text == text) return true;
            }
            return false;
        }

        /// <summary>The native window handle, which the wrappers keep to themselves.</summary>
        /// <summary>
        /// End a phrase with exactly one full stop: "adjust." + ". 41 of 44"
        /// was read as "adjust.. 41 of 44".
        /// </summary>
        private static string Sentence(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.TrimEnd();
            if (text.Length == 0) return "";
            char last = text[text.Length - 1];
            if (last == '.' || last == '?' || last == '!') return text;
            return text + ".";
        }

        /// <summary>
        /// Text with all whitespace removed, for "is this the same sentence":
        /// a caption read two ways differs only in how its line breaks became
        /// spaces ("logged in!  It is" against "logged in!It is").
        /// </summary>
        private static string Squash(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text) if (!char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>
        /// A dialog that has been answered can stay on screen, every button
        /// greyed out, until whatever it started takes over - the login prompt
        /// sits there for seconds while a town begins to load. Nothing on it
        /// can be pressed, so reading its buttons only invites pressing them.
        /// </summary>
        private bool ModalSpent()
        {
            // Only after the player pressed something in THIS dialog: a dialog
            // waiting for input can have every button off too (a name box with
            // OK greyed until something is typed, and no Cancel at all).
            if (!mIsModal || mItems.Count == 0) return false;
            if (mActivatedModal == 0u || mActivatedModal != HandleOf(mMenu)) return false;
            foreach (Item it in mItems)
            {
                if (it.Kind == "TextEdit" || it.Grid != null) return false;
            }
            // The button just pressed has gone grey: the game took the answer
            // and is busy with it ("Continue Without Log In" while a town
            // starts loading), even though other buttons still look live.
            // Only the dialog's own OK or Cancel: those end it. Other buttons
            // can grey themselves out while the dialog carries on.
            try
            {
                if (mActivatedButton != null && !mActivatedButton.Disposed &&
                    !mActivatedButton.Enabled)
                {
                    ModalDialog dialog = DialogFor(mMenu);
                    uint id = mActivatedButton.ID;
                    if (dialog != null && (id == dialog.OkayID || id == dialog.CancelID)) return true;
                }
            }
            catch
            {
            }
            int buttons = 0;
            foreach (Item it in mItems)
            {
                if (it.Kind == "TextEdit" || it.Grid != null) return false;
                Button b = it.Target as Button;
                if (b == null || it.Kind == "Checkbox") continue;
                buttons++;
                try { if (b.Enabled) return false; } catch { return false; }
            }
            return buttons > 0;
        }

        private bool mSpentSaid;
        private List<Item> mSpentItems;

        /// <summary>
        /// The dialog (by handle) the player last pressed something in. By
        /// handle, because pressing forces a re-read of the same dialog.
        /// </summary>
        private uint mActivatedModal;
        private Button mActivatedButton;
        private bool mActivatedHadDialog;

        /// <summary>
        /// The dialog the player just answered is still drawn, but its
        /// ModalDialog has ended: its handlers are gone from the game's event
        /// registry (EndDialog disposed it). The login prompt lingers like this
        /// for ~15 s while a town starts loading, and reading it then sounded
        /// like the game had hung.
        /// </summary>
        private bool AnsweredDialogLingering(WindowBase surface)
        {
            if (!mActivatedHadDialog || mActivatedModal == 0u) return false;
            if (HandleOf(surface) != mActivatedModal) return false;
            return DialogFor(surface) == null;
        }

        // A dialog selection that matches no control (see SyncDialogSelection).
        private const uint kNoControl = 0xFFFFFF00u;

        /// <summary>
        /// The ModalDialog object behind a dialog window: the owner of the
        /// TriggerDown handler the dialog registered on itself. There is no
        /// public way from a window back to its dialog, but UIManager keeps
        /// every handler in mEventRegistry by window handle.
        /// </summary>
        private static ModalDialog DialogFor(WindowBase window)
        {
            try
            {
                uint handle = HandleOf(window);
                if (handle == 0) return null;
                FieldInfo reg = typeof(UIManager).GetField("mEventRegistry",
                    BindingFlags.NonPublic | BindingFlags.Static);
                System.Collections.IDictionary registry = reg == null ? null
                    : reg.GetValue(null) as System.Collections.IDictionary;
                if (registry == null || !registry.Contains(handle)) return null;
                object data = registry[handle];
                object byType = Member(data, "EventTypesAndCallbacks");
                System.Collections.IDictionary types = byType as System.Collections.IDictionary;
                if (types == null || !types.Contains(kTriggerDownEvent)) return null;
                object glue = types[kTriggerDownEvent];
                System.Collections.IList handlers = Member(glue, "mEventHandlers") as System.Collections.IList;
                if (handlers == null) return null;
                foreach (object h in handlers)
                {
                    Delegate d = h as Delegate;
                    ModalDialog owner = d == null ? null : d.Target as ModalDialog;
                    if (owner != null) return owner;
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("dialog lookup failed: " + ex.Message);
            }
            return null;
        }

        /// <summary>
        /// Run the C# handlers registered on a button's Click, exactly as the
        /// game's own event dispatch would, with a proper UIButtonClickEventArgs
        /// carrying the button's id. False if the button has none registered,
        /// so the caller can fall back to a native click.
        /// </summary>
        private static bool InvokeClickHandlers(Button button)
        {
            try
            {
                uint handle = HandleOf(button);
                if (handle == 0) return false;
                FieldInfo reg = typeof(UIManager).GetField("mEventRegistry",
                    BindingFlags.NonPublic | BindingFlags.Static);
                System.Collections.IDictionary registry = reg == null ? null
                    : reg.GetValue(null) as System.Collections.IDictionary;
                if (registry == null || !registry.Contains(handle)) return false;
                System.Collections.IDictionary types =
                    Member(registry[handle], "EventTypesAndCallbacks") as System.Collections.IDictionary;
                if (types == null || !types.Contains(kButtonClickEvent)) return false;
                object glue = types[kButtonClickEvent];
                MethodInfo invoke = glue.GetType().GetMethod("Invoke",
                    BindingFlags.Public | BindingFlags.Instance, null,
                    new Type[] { typeof(WindowBase), typeof(UIEventArgs) }, null);
                if (invoke == null) return false;
                UIEventArgs args = UIButtonClickEventArgs.Create();
                FieldInfo arg1 = typeof(UIEventArgs).GetField("mArg1",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                // unchecked: ids above 2^31 (most of the game's) wrap, as the
                // game's own (uint)mArg1 read expects.
                if (arg1 != null) arg1.SetValue(args, unchecked((int)button.ID));
                invoke.Invoke(glue, new object[] { button, args });
                Bootstrap.Log("ran click handlers on " + button.ID);
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("click handlers failed: " + (ex.InnerException ?? ex).Message);
                return false;
            }
        }

        private static object Member(object target, string name)
        {
            if (target == null) return null;
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, all);
                if (f != null) return f.GetValue(target);
                PropertyInfo p = t.GetProperty(name, all);
                if (p != null) return p.GetValue(target, null);
            }
            return null;
        }

        /// <summary>
        /// Keep the dialog's own selection on whatever the mod's cursor is on.
        ///
        /// Enter reaches the game as well as the mod, and in a ModalDialog
        /// Enter means "activate the SELECTED control" - which is OK unless
        /// something moved it. So with the cursor on the "Don't Show this
        /// Message Again" box, Enter ticked the box for the mod and, for the
        /// game, pressed "Return to Menu and Log In", abandoning the load. With
        /// the selection following the cursor, the game's Enter lands on the
        /// same control; on text it lands on nothing (uint.MaxValue).
        /// </summary>
        private void SyncDialogSelection(Item item)
        {
            try
            {
                ModalDialog dialog = DialogFor(mMenu);
                if (dialog == null) return;
                // NOT uint.MaxValue: that is ModalDialog's "no cancel id", so
                // OnTriggerControl(MaxValue) matched mCancelID and Enter on
                // "Randomize Traits" CANCELLED the Create-a-Sim name dialog,
                // reverting the name and traits. An id no control uses lands
                // on nothing.
                //
                // And on buttons too, not the button's own id: the mod's
                // Enter already clicks the button, so the game's Enter acting
                // on it as well would end the dialog twice. The game's Enter is
                // simply parked; the mod does the pressing.
                uint id = kNoControl;
                if (id == dialog.OkayID || id == dialog.CancelID) id = kNoControl - 1;
                SetDialogSelection(dialog, id);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("dialog selection sync failed: " + ex.Message);
            }
        }

        private static void SetDialogSelection(ModalDialog dialog, uint id)
        {
            FieldInfo f = typeof(ModalDialog).GetField("mSelectedID",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) f.SetValue(dialog, id);
        }

        /// <summary>
        /// Before the mod sends the dialog an OK trigger of its own, give the
        /// selection back to OK - parked on no control, the trigger would do
        /// nothing.
        /// </summary>
        private void RestoreDialogSelection()
        {
            try
            {
                ModalDialog dialog = DialogFor(mMenu);
                if (dialog == null) return;
                uint now = dialog.SelectedID;
                if (now == kNoControl || now == kNoControl - 1) SetDialogSelection(dialog, dialog.OkayID);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("dialog selection restore failed: " + ex.Message);
            }
        }

        /// <summary>A window's native handle, for providers comparing windows.</summary>
        public static uint Handle(WindowBase win)
        {
            return HandleOf(win);
        }

        // "Don't Show this Message Again", in whatever language the game is in.
        private static string sDoNotShow;

        private static string DoNotShowText()
        {
            // Not cached when the lookup fails or comes back empty: at startup
            // the localisation model may not be ready yet.
            if (string.IsNullOrEmpty(sDoNotShow))
            {
                try
                {
                    sDoNotShow = Squash(Words.Clean(Responder.Instance.LocalizationModel.LocalizeString(
                        "Ui/Caption/Global:DoNotShowDialogAgain")));
                }
                catch
                {
                    sDoNotShow = null;
                }
            }
            return sDoNotShow ?? "";
        }

        /// <summary>
        /// The "Don't Show this Message Again" checkbox some dialogs carry. It
        /// is a CHECKBOX: clicking it as if it were a button ended the login
        /// prompt as "Return to Menu" and silently cancelled loading the game.
        /// </summary>
        private static bool IsDoNotShowAgain(Item item)
        {
            if (item == null || !(item.Target is Button) || string.IsNullOrEmpty(item.Text)) return false;
            // Compared without whitespace: the label and the localised string
            // are cleaned by different routines.
            string text = DoNotShowText();
            return text.Length > 0 && Squash(item.Text) == text;
        }

        private static uint HandleOf(WindowBase win)
        {
            if (win == null) return 0u;
            try
            {
                PropertyInfo p = typeof(WindowBase).GetProperty("WinHandle",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (p != null) return Convert.ToUInt32(p.GetValue(win, null));
                FieldInfo f = typeof(WindowBase).GetField("mWinHandle",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) return Convert.ToUInt32(f.GetValue(win));
            }
            catch (Exception ex)
            {
                Bootstrap.Log("could not read window handle: " + ex.Message);
            }
            return 0u;
        }

        /// <summary>Tell the game we dealt with this key, so it does not too.</summary>
        private static void MarkHandled(UIEventArgs args)
        {
            try
            {
                FieldInfo f = typeof(UIEventArgs).GetField("mHandled",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) f.SetValue(args, true);
            }
            catch
            {
            }
        }

        /// <summary>UIEventArgs keeps its payload in protected fields.</summary>
        private static int Field(UIEventArgs args, string name)
        {
            try
            {
                FieldInfo f = typeof(UIEventArgs).GetField(name,
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (f == null) return -1;
                object v = f.GetValue(args);
                return v == null ? -1 : Convert.ToInt32(v);
            }
            catch
            {
                return -1;
            }
        }

        public override void Stop()
        {
        }
    }
}
