# Sims 3 Access

A screen-reader and keyboard mod for The Sims 3. Menus, Create-a-Sim, choosing
a lot, live mode, the phone, travel, shopping, buy mode and services are spoken
and driven from the keyboard, through whatever screen reader you use.

The base game is playable start to finish without sight: make a Sim, move into
a lot, and run a household. Objects can be placed tile by tile, and walls,
rooms, floors, doors, windows and roofs built.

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

The keys follow [Sims 4 Access](https://github.com/LeonianUniverse478/Sims4Access)
wherever the two games allow it.

Scanner (live mode):

- Up and Down: move through the list.
- Right or Enter: go into a category. Enter on a Sim or object opens what you
  can do with it; Right on an item repeats it.
- Left or Backspace: go back to the categories.
- Space: repeat speech. Home and End: first and last.
- The categories are Yourself, Sims, Objects, Inventory, Places (community
  lots, home first), Homes (other households), then whatever else the game is
  showing.

Menus (the catalogue, the accessibility menu, interaction menus):

- Up and Down move. Enter or Right opens or chooses. Escape or Left goes back
  one level. Space toggles a checkbox or describes an item.
- Backspace does not go back in menus; while typing, it deletes a letter.
- Tab and Shift+Tab: the next and previous control in menus and dialogs. From
  the world (scanner on or off), Tab enters the game's own controls - speed,
  modes, panels, phone - Tab, Shift+Tab, Up and Down move through them, Enter
  uses one, Escape goes back. In a text field Tab finishes typing.
- In a dialog, Ctrl+Alt+H says what it is and how to move in it.
- Outside the mod's menus, Escape is the game's own key: it closes dialogs and
  leaves buy mode. While typing, it stops typing.

Shortcuts:

- Ctrl+Alt+H, then Enter on Panels (the first item): the Sim's panels as
  lists - Needs (lowest first, with percentages), Mood and moodlets, Skills,
  Career and school (title, level, performance, pay, hours, days), every
  Relationship, Traits, Wishes and the lifetime wish, Inventory (Enter on an
  item opens what you can do with it) and Day, time, money and bills. Up and
  Down read one line at a time; Escape goes back a level.
- Ctrl+Alt+H: the accessibility menu - panels, readouts, the action queue (Enter
  cancels an action), the household (Enter switches Sim), phone, catalogue,
  search, the scanner switch, and a spoken list of every key.
- Ctrl+Alt+E mood, Ctrl+Alt+C day, time and money, Ctrl+Alt+G wishes,
  Ctrl+Alt+K skills.
- Ctrl+Shift+N reads needs at once, as Sims 4 Access. Ctrl+Alt+N opens the
  Needs panel (one need a line) and Ctrl+Alt+M the Mood and moodlets panel.
- Sims 4 Access Plus's Alt keys: Alt+A the accessibility menu, Alt+N needs
  lowest first, Alt+T time, money and bills, Alt+Q the action queue, Alt+R
  rooms and what is in them, Alt+W where your Sim is, Alt+L recent
  notifications, Alt+B build tools.
- Ctrl+Alt+Q the action queue. Ctrl+Alt+1 to 8 switch household Sim.
- Ctrl+Alt+P phone. Ctrl+Alt+O the buy catalogue (F2, the game's buy mode,
  opens it too): Search the catalogue, By room, By function.
- Ctrl+Alt+I search the catalogue: type a word such as bed or fridge (each
  letter is spoken), press Enter, then choose from the results.
- Ctrl+Alt+R read the current item. Ctrl+Alt+S refresh the scanner.
  Ctrl+Alt+W where your Sim is.
- Ctrl+Space (or Ctrl+Alt+Space): turn the scanner off or on. While it is
  off, the arrow keys, Enter and the rest are the game's own in live mode.
- The older Shift keys still work: Shift+M mood, Shift+N needs, Shift+I time
  and money, Shift+K skills, Shift+T traits, Shift+H wishes, Shift+R
  relationships, Shift+J job, Shift+U recent notifications, Shift+P phone,
  Shift+B catalogue, Shift+L search.
- Ctrl+Alt+B: the build cursor (below). Ctrl+Alt+Z undoes the last
  placement and refunds it. Ctrl+Alt+X sells at the cursor; Ctrl+Alt+[ and
  Ctrl+Alt+] turn the object placed last. The build cursor works only in buy
  mode (F2) and build mode (F3), and turns off on going back to live mode.
  Ctrl+Alt+T is the lot grid, which works in live mode too and only reads the
  lot.
- Ctrl+Alt+comma and Ctrl+Alt+period: scanner range - 6, 12, 24 or 40
  metres (Sims always stay in), the whole lot (the usual), this floor, this
  room.
- In the scanner, Page Up and Page Down jump to the previous or next
  subcategory, and your place in each group is remembered. With the scanner
  off, Ctrl+Alt with the arrows, Enter and Page Up/Down still browse it.
- Ctrl+Alt+J names the room at the build cursor (for this session; a script
  mod cannot save files). Named rooms are announced by name.
- Numpad, NumLock on, in menus and dialogs: 4 previous, 6 next, 5 activate,
  8 read, decimal back.
- Ctrl+Alt+L turns the per-key log lines off or on.
- In the accessibility menu: Rooms of the house (every room by floor and what
  is in it; Enter on a thing opens its actions), Build tools, Notifications
  (the last 30, newest first) and Settings.
- Ctrl+Alt+C also says the game speed, when work or school starts, and the
  bills in the mailbox. Ctrl+Alt+N reads needs lowest first. Ctrl+Alt+W says
  the room and floor too.

Automatic messages, after Sims 4 Access Plus (each can be switched off in
Ctrl+Alt+H, Settings, for the session): a need getting low, work or school in
the next hour, a bill arriving, game speed changes, build and live mode, and
an action given while the game is paused. The scanner, the build cursor and
the room list also say when an object is dirty or broken.
- F8 camera follows your Sim. F7 pauses the mod. F6 writes the screen's
  structure to the log, for reporting a screen that does not read properly.
- Needs are Ctrl+Alt+N rather than Sims 4 Access's Ctrl+Shift+N, because The
  Sims 3 uses Ctrl+Shift+N for a debug window.

The game's own keys still work, such as F5 to save.

### Placing objects (as Sims 4 Access's Build cursor)

1. Choose an object: F2 or Ctrl+Alt+O for the catalogue, or Ctrl+Alt+I to
   search, then Enter on the object. That picks it up.
2. Either choose a room from the list that follows (the mod finds a spot in
   it), or choose "Place with the build cursor" - or press Ctrl+Alt+B.
3. The cursor starts where your Sim stands, or at the front door. Arrows move
   one tile (Up is north). Each tile says what stands on it, when you enter
   another room or go outside, walls and doors around it, and whether the
   object fits there at its facing.
4. R turns the object, Shift+R the other way.
5. Enter buys it and places it on this tile. If it does not fit, you hear why
   and the nearest spot where it does, for example "It fits 2 east, facing
   north"; Enter again places it there, any move cancels.

While the cursor is on: Space reads the tile again. 1 what stands here,
2 the floor, 3 walls and doors on all four sides, 4 objects within 3 tiles
with directions, 5 the chosen object and whether it fits, 6 your position,
the front door and the street side. Home jumps to the last placed object.
Delete sells the object here (press twice). M picks up the object here to
move it: go to the new tile, R turns it, M puts it down; Escape cancels the
move. Page Up and Page Down change floor. Tab goes to the catalogue, and
Escape at its top comes back to the cursor. Escape or Backspace turns the
cursor off; so does leaving buy mode. Ctrl+Alt+Z undoes the last placement
with a refund. Tiles say walls, doors and windows on each side ("wall or
fence" where both sides are outdoors).

### Walls and rooms (build mode, F3)

Switching from buy mode to build mode turns the cursor off, so press
Ctrl+Alt+B again once in build mode. With the build cursor on in build mode: S marks the start corner at this
tile. Move to the other end, then D draws a straight wall from the mark to
here, or Shift+D builds a room covering every tile from the mark to here.
The game's own wall tool does the building and charges for it, exactly as if
the mouse had dragged it; you hear what it cost, or that nothing was built.

Floors, doors, windows and roofs are in Ctrl+Alt+H, Build tools (build mode):

- Floors: choose a kind (Wood, Tile, Carpet...) and a floor. The build cursor
  turns on with it: S marks a corner, move to the opposite corner, F paints
  every tile between. F without a mark paints the tile you are on.
- Doors and windows: choose one. The build cursor turns on with it: stand
  beside a wall, R turns to face it ("a wall" or "no wall"), Enter puts it in.
- Put a roof on every room (the game's Auto Roof), or remove all roofs.

The floor, door and window tools are driven through the game's own tools as
walls are; they are new and still need testing in a real game.

### Main menu

Enter on a saved game opens its options: Play, Copy (as a new save; you type
its name straight away), Delete and Back. Delete asks first - "No, keep it" is
the first answer, "Yes, delete it for good" the second - and Yes deletes it
with no further questions. Escape goes back to the saves. A save that cannot
load says why on Play. Enter on a town under New game starts a new game there.

The scanner remembers its place when a dialog or message covers it, and keeps
its lists current by itself every few seconds.

### Look mode (Ctrl+Shift+Space, live mode)

A pointer in the world, moved with the arrow keys (Up goes away from the
camera, as a mouse moves up the screen; Shift with an arrow moves four times
as far). The camera glides so the pointer is always the middle of the screen,
and the mouse is put there too. Each move says what is under it: an object
("Counter", "Dining Chair, dirty"), a Sim, the floor ("Wood floor"), the
ground ("Grass"), a wall, the street, water, and when it moves onto or off a
lot. Enter does what a left click there does: on a Sim or an object it opens
its actions, on the ground or a floor it sends your Sim there (Go Here); on
water it says your Sim cannot go there. Shift+Enter does what a right click
does in live mode: the camera centres there. (Left and right bracket do the
same, where the game passes them on to the mod.) Space reads again,
Home goes back to your Sim, Escape or Ctrl+Shift+Space turns it off.

### Choosing a household (Game Setup)

Loading a town where no family is being played opens the family list by
itself (from Edit Town, Change Active Household opens it too). Your households
come first - any family with a Sim you made, and the one last played - then
the town's other families, each with who is in it and their ages, money and
address. After them: Create a new household, Move in a household from your
library, and Edit Town. Enter on a family plays it. Escape stays on the list.

In live mode the household portraits on the left read as each Sim's name;
Enter on one switches to that Sim.

### Your Sim's actions

As your Sim starts each action you hear it ("Sit, Dining Chair"), and after a
few seconds with nothing to do, that they are free. Only the Sim you control
is followed; switching Sims follows the new one. Switch it off in Ctrl+Alt+H,
Settings.

### Create a Sim

The screen reads as six steps, top to bottom: 1 name, 2 gender and age,
3 traits, 4 lifetime wish, 5 voice, 6 finish (Accept first, then Add a Sim,
Pre-made Sims, Cancel). Left and Right jump a whole step. The game's looks and
clothes buttons come after, and its camera buttons and the gender and age
buttons that repeat step 2 are left out.

In the trait picker your chosen traits come first, each followed by its
Remove button (Right arrow on a trait goes to it, Left comes back). Then the
traits you can add, with "Add a random trait", and last the ones the game will
not allow. Accept keeps the traits.

### Quick create

In Create-a-Sim, the first item is Quick create: a random name, five random
traits and a lifetime wish they allow, in one press. Change anything after,
then Accept.

The mod says what your Sim is doing as they start each action, and reads the
game's notifications as they appear.

Phone, travel, shops and buy mode are covered in
[install/PLAYING.md](install/PLAYING.md).

## Known limitations

- Build mode: the build cursor places objects (tested). Walls, rooms, floors,
  doors, windows, roofs and moving objects with M are new and have had
  little testing in a real game. Stairs, wall hangings at a chosen height,
  terrain and wallpaper are not done.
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
