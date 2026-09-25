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

        /// <summary>A row of the Telephone Services list.</summary>
        public Sims3.UI.ServiceInfo Service;

        /// <summary>A shop item, and how many the player wants in the cart.</summary>
        public IShopItem ShopItem;
        public int ShopPending;

        /// <summary>Buy mode: a category, subcategory, product, or room to place in.</summary>
        public uint BuyFlag;
        public ulong BuySubFlag;
        public Sims3.SimIFace.BuildBuy.BuildBuyProduct Product;
        public int RoomId;
        public int RoomLevel;

        /// <summary>Something this Sim can do, straight from the game.</summary>
        public Sims3.Gameplay.Autonomy.InteractionObjectPair Pair;

        public bool Clickable
        {
            get { return Target != null; }
        }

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

        public override void Simulate()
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
                Screens.Register(new LotScreen());
                Screens.Register(new CatalogScreen());
                Screens.Register(new CasScreen());
                // Before the scanner: the map picker opens during play, and
                // the scanner would otherwise claim the screen first.
                Screens.Register(new MapPickerScreen());
                Screens.Register(new ShopScreen());
                Screens.Register(new ScanScreen());
                Bootstrap.Log("screen providers registered");
            }
            mAttempts++;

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
                if (handle == mSurfaceHandle) return;

                mMenu = surface;
                mIndex = 0;
                mSpokenGroup = null;
                mScreenName = null;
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
                if (mScanner) Bootstrap.Say(name + ". " + Current());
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
                        if (key >= 32 && key <= 0xFFFF) mCasBuffer += (char)key;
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
                            mCasBuffer = mCasBuffer.Substring(
                                0, mCasBuffer.Length - 1);
                            Bootstrap.Say("deleted");
                        }
                        return;
                    }
                    if (key == kVkEscape || key == kVkReturn) { StopTyping(); return; }
                    if (key == kVkBack) { Backspace(); return; }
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
                if (mItems.Count == 0 &&
                    (key == kVkUp || key == kVkDown || key == kVkLeft || key == kVkRight ||
                     key == kVkHome || key == kVkEnd || key == kVkReturn || key == kVkBack ||
                     key == kVkEscape) &&
                    RecoverScanner())
                {
                    MarkHandled(args);
                    return;
                }

                if (LiveKey(key, args)) return;

                if (key == kVkUp || key == kVkDown || key == kVkHome ||
                    key == kVkEnd || key == kVkReturn || key == kVkEscape ||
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
                        Activate();
                        break;
                    case kVkSpace:
                        // Space toggles, enter activates - the convention every
                        // screen reader user already has in their fingers, and
                        // it keeps a checkbox away from the dialog's Enter-means-
                        // the-default-button mapping entirely.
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
                    case kVkEscape:
                        if (mExpanded != null)
                        {
                            string was = mExpandedName;
                            Collapse();
                            Bootstrap.Say((was ?? "List") + " closed.");
                            break;
                        }
                        // Re-read on demand. The surface is now tracked
                        // automatically, but a panel can repopulate in place
                        // without the window itself changing.
                        mSurfaceHandle = 0u;
                        Bootstrap.Say("Re-reading.");
                        break;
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
                key != kVkU)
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
            if (mods < 0 || (mods & 7) != 1) return false;

            if (mIsModal && mItems.Count > 0) return false;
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
                Bootstrap.Say("Nothing here.");
                return;
            }
            if (mScanner)
            {
                // Up and down stay inside the category, wrapping at its ends.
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
            Rescan();
        }

        private void RestoreScannerPlace()
        {
            if (mRestoreGroup == null) return;
            int fallback = -1;
            for (int i = 0; i < mItems.Count; i++)
            {
                if ((mItems[i].Group ?? "") != mRestoreGroup) continue;
                if (fallback < 0) fallback = i;
                if (mItems[i].Text == mRestoreText) { fallback = i; break; }
            }
            if (fallback >= 0) mIndex = fallback;
            mRestoreGroup = null;
            mRestoreText = null;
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
                return prefix + item.Spoken + ". " +
                       (mIndex - first + 1) + " of " + (last - first + 1) + ".";
            }
            return prefix + item.Spoken + ". " +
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
            if (mPie != null)
            {
                Bootstrap.Say("Backspace goes back to the scanner.");
                return;
            }
            if (mScanner && item.Slider == null)
            {
                RefreshScanner();
                mSpokenGroup = null;
                JumpGroup(direction);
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
                Bootstrap.Say(pct + " percent");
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
            mItems = new List<Item>();
            mGrid = null;

            // Read the UI first: a provider may need the screen text to know
            // whether it applies, and dialogs are always handled this way.
            if (mMenu != null) Collect(mMenu, 0, null);

            // An open pie menu owns the list until the player backs out of it:
            // it is a deliberate choice they made, and outranks whatever the
            // screen providers would say.
            mScanner = false;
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

            // Providers normally stand aside for dialogs, which are read as
            // they are. The shop is the exception: read raw, its store and cart
            // are two tables of rows with no way to say "three of these".
            if (!mIsModal || ShopScreen.IsOpen())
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
                        // In the scanner, whole sentences on screen are kept too:
                        // lesson prompts ("Would you like to learn more about
                        // Time Control?") are not dialogs, and their Yes and
                        // Never buttons mean nothing without the question.
                        bool sentence = scanner && ui.Text.Length > 40;
                        if (!ui.Clickable && !sentence) continue;
                        ui.Group = scanner ? "Game screen" : "Actions";
                        merged.Add(ui);
                    }
                    mItems = merged;
                    mScreenName = screen.Name;
                    mScanner = scanner;
                    if (scanner) RestoreScannerPlace();
                    Bootstrap.Log("screen provider: " + screen.Name + ", " +
                                  built.Count + " from data, " +
                                  (merged.Count - built.Count) + " actions kept");
                }
            }

            if (mIndex >= mItems.Count) mIndex = 0;
            if (mItems.Count == 0) return;
            Bootstrap.Log("=== menu: " + mItems.Count + " items ===");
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
            if (isButton)
            {
                self = win;
                uint id = 0;
                try { id = win.ID; } catch { }
                string label = Label(win, id);
                if (inGrid && label.StartsWith("unlabelled"))
                {
                    mSwatch++;
                    label = (string.IsNullOrEmpty(heading) ? "Option" : heading)
                            + " " + mSwatch;
                }
                if (!AlreadyHave(label, self))
                {
                    Item b = new Item();
                    b.Window = win;
                    b.Target = win;
                    b.Text = label;
                    b.Kind = "Button";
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
                mSurfaceHandle = 0u;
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
        private void GoBack()
        {
            if (mTyping) { StopTyping(); return; }
            if (mBuy != null)
            {
                if (mBuy.Product != null) { mBuy.Product = null; ShowBuyLevel(mBuyCursor[2]); return; }
                if (mBuy.Sub != 0) { mBuy.Sub = 0; ShowBuyLevel(mBuyCursor[1]); return; }
                if (mBuy.Category != 0) { mBuy.Category = 0; ShowBuyLevel(mBuyCursor[0]); return; }
                mBuy = null;
                mSurfaceHandle = 0u;
                Bootstrap.Say("Left buy mode.");
                return;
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
                    return;
                }
                ShowPieLevel();
                return;
            }
            if (mExpanded != null)
            {
                string was = mExpandedName;
                Collapse();
                Bootstrap.Say((was ?? "List") + " closed.");
                return;
            }

            // A dialog's Cancel is control id 3 in every dialog the game has.
            for (int i = 0; i < mItems.Count; i++)
            {
                if (mIsModal && mItems[i].Id == kCancelButtonId)
                {
                    mIndex = i;
                    Activate();
                    return;
                }
            }
            // Otherwise the usual words for a way out.
            for (int i = 0; i < mItems.Count; i++)
            {
                if (!mItems[i].Clickable) continue;
                string t = (mItems[i].Text ?? "").ToLower();
                if (t == "cancel" || t == "close" || t == "back" ||
                    t.StartsWith("cancel and"))
                {
                    mIndex = i;
                    Bootstrap.Say(mItems[i].Text + ".");
                    Activate();
                    return;
                }
            }
            Bootstrap.Say("No way back from here.");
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

        /// <summary>Open buy mode at the category list.</summary>
        private void OpenBuy()
        {
            mPie = null;
            mBuy = new BuyState();
            mBuyCursor = new int[4];
            Bootstrap.Say("Buy mode.");
            ShowBuyLevel(0);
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
                OpenPie(item);
                return;
            }
            if (item.Kind == "BuyUndo")
            {
                Buy.UndoLast();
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
            if (item.Kind == "BuyProduct" && mBuy != null)
            {
                mBuyCursor[2] = mIndex;
                mBuy.Product = item.Product;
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
                CycleCasChoice(item);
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

                Send(handle, kButtonClickEvent, "click", item.Id);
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

        /// <summary>Space flips a checkbox; on anything else it presses.</summary>
        private void Toggle()
        {
            if (mItems.Count == 0) return;
            Item item = mItems[mIndex];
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
            try
            {
                string now = Clean(mEditing.Caption) ?? "";
                // The game seeds these fields with prompt text; the first
                // keystroke should replace it, not append to it.
                if (!mTypedAnything)
                {
                    mTypedAnything = true;
                    if (now == "Click Here to Edit") now = "";
                }
                mEditing.Caption = now + (char)code;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("typing failed: " + ex.Message);
            }
        }

        private void Backspace()
        {
            if (mEditing == null) return;
            try
            {
                string now = Clean(mEditing.Caption) ?? "";
                if (!mTypedAnything)
                {
                    mTypedAnything = true;
                    if (now == "Click Here to Edit") now = "";
                }
                if (now.Length > 0)
                {
                    mEditing.Caption = now.Substring(0, now.Length - 1);
                    Bootstrap.Say("deleted");
                }
                else
                {
                    Bootstrap.Say("empty");
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("backspace failed: " + ex.Message);
            }
        }

        private bool mTypedAnything;

        private void StopTyping()
        {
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
                default: return null;
            }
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

            try { text = Clean(win.TooltipText); } catch { }
            if (!string.IsNullOrEmpty(text)) return text;

            text = FirstCaption(win, 0);
            if (!string.IsNullOrEmpty(text)) return text;

            text = FirstTooltip(win, 0);
            if (!string.IsNullOrEmpty(text) && text.Length <= 60) return text;

            text = NameFor(id);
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
