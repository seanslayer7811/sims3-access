# Sims 3 Access

A screen-reader and keyboard mod for The Sims 3. Menus, Create-a-Sim, choosing
a lot, live mode, the phone, travel, shopping, buy mode and services are spoken
and driven from the keyboard, through whatever screen reader you use.

The base game is playable start to finish without sight: make a Sim, move into
a lot, and run a household. Build mode is the big piece still missing.

## Install

1. Quit The Sims 3 if it is running.
2. Download this repository (green **Code** button, then **Download ZIP**) and
   unzip it, or clone it.
3. Double-click **Setup.cmd**. It says what it did and waits for a key press.

Setup copies the mod into `Documents\Electronic Arts\The Sims 3\Mods\Packages`,
adds `Resource.cfg` if you do not already have one, copies the speech companion
into `Documents\Sims3Access`, and puts a **Sims 3 Access** shortcut on your
desktop. It refuses to run while the game is open, and never touches your saves
or your other mods.

Always start the game from that desktop shortcut. A Sims 3 mod cannot talk to a
screen reader directly (see [DEVELOPERS.md](DEVELOPERS.md)), so a small
companion process runs alongside the game and speaks for it. The shortcut
starts both and cleans up afterwards. Started any other way, the mod loads but
says nothing.

### What you need

- The Sims 3 for Windows, patched to the final version (1.67 for disc and EA
  App, 1.69 for Steam). Developed and tested on the Steam version.
- A screen reader: NVDA, JAWS, Narrator or anything else Prism supports. If
  Prism itself cannot start, the Windows voice speaks instead.
- Windows PowerShell, which is part of Windows.

## Keys

Everywhere:

- Up and Down: move through the list.
- Left and Right: change a slider or setting; in live mode, change category.
- Home and End: first and last item (in live mode, of the current category).
- Enter: activate. Space: toggle a checkbox.
- Backspace: back one step, or close the current menu.
- Escape: close an expanded list, or re-read the screen.
- F7: pause the mod (again to resume). F6: dump the screen's structure to the
  log, for reporting a screen that does not read properly.

The game's own keys still work, such as F5 to save.

Live mode is one scanner: Left and Right choose a category, Up and Down move
through it, Enter opens what you can do with the thing under the cursor. The
categories are always Yourself, Sims, Objects, Inventory, Places (community
lots, home first), Homes (other households), then whatever else the game is
showing.

Readouts, each Shift plus a letter, all chosen from the game's own key bindings
so none of them collides:

- Shift+M mood and moodlets, Shift+N needs, Shift+I day, time and money
- Shift+K skills, Shift+T traits, Shift+H wishes, Shift+R relationships,
  Shift+J job
- Shift+U repeat the last few notifications
- Shift+P phone, Shift+B buy mode
- F8 camera follows your Sim

The mod says what your Sim is doing as they start each action, and reads the
game's notifications as they appear.

Phone, travel, shops and buy mode are covered in
[install/PLAYING.md](install/PLAYING.md).

## Known limitations

- Build mode (walls, floors, doors, windows, roofs) is not implemented.
- Households with more than one Sim are untested.
- Expansion packs are untested: base-game features work, but screens added by
  packs may not read.
- Tested in English. The lot screen and most menus do not depend on language,
  but a few screens are still recognised by their English text.
- Tested on the Steam version; disc and EA App installs should work but have
  not been tried.
- "Undo last purchase" in buy mode has not been exercised in a real game.

## Saving and OneDrive

If Documents is on OneDrive, OneDrive can mark the save folders read-only, and
the game then fails every save after the first with **Error Code 16**. The
launcher clears that flag each time it starts the game. Only the flag changes;
no save is moved or deleted.

## Contributing

Bug reports from players are as useful as code - especially "this screen does
not read", with the F6 log attached. See [CONTRIBUTING.md](CONTRIBUTING.md) for
that, and [DEVELOPERS.md](DEVELOPERS.md) for how the mod works and how to build
it.

## Credits and licence

By Leo Cantos, under the MIT licence (see [LICENSE](LICENSE)).

`install/prism.dll` is a separate project under the Mozilla Public License 2.0;
see [PRISM-NOTICE.md](PRISM-NOTICE.md).

The Sims 3 is a trademark of Electronic Arts. This mod is not made or endorsed
by EA, and contains none of EA's code.
