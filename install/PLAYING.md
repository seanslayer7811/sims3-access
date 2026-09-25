# Playing with Sims 3 Access

The short version is in the main [README](../README.md). This is the detail for
the parts that are more than a list of keys.

## The scanner

Live mode is one scanner rather than a menu tree. Left and Right choose a
category, Up and Down move through the items in it, Enter opens what you can do
with the thing under the cursor.

Every category is always present, and empty ones say so, so the order never
shifts under you: Yourself, Sims, Objects, Inventory, Places, Homes, then
anything the game itself is showing, such as lesson prompts and the time
controls.

Enter gives you the same choices as the mouse pie menu, including submenus and
any list of Sims or objects to pick from. Backspace goes back a level; at the
top it closes the menu and returns you to the scanner.

## Phone

Shift+P opens the phone. Calling Sims, inviting them over, going out, and
services all work from here.

Ordering a service (pizza, repairman, maid, and the rest) charges the household
and sends someone to the lot, exactly as the mouse does. Some services need
something to act on - a repairman needs a broken object - and the game will say
so rather than silently doing nothing.

## Travel

Pick a lot under Places or Homes and press Enter. The choices are the game's
own: going alone, taking Sims with you, asking someone out. Arriving reads the
new lot, and the scanner repopulates with what is there.

## Shops

In a shop such as the grocery store, Left and Right choose how many of an item
you want and Enter puts that many in the cart. Nothing is bought until you
finish the purchase, so the quantity keys are safe to explore with.

## Buy mode

Shift+B opens the catalog: category, then the game's own subcategory, then the
item, then which room to put it in. The mod places the object in a free spot in
that room and charges the game's price. Wall items and ceiling lights are
included: they are placed by asking the game which spot and facing it accepts,
rather than by searching the floor.

Purchases go through the game's own buy-mode bookkeeping, so wishes and
opportunities that listen for "bought an object" still fire.

Straight after a purchase, the first entry in buy mode is **Undo last
purchase**, which removes the object and refunds you.

## If it goes quiet

- Make sure you started the game from the Sims 3 Access desktop shortcut.
- Press F7, in case the mod was paused.
- `Documents\Sims3Access\companion.log` says what the companion is doing,
  including whether it reached your screen reader.
- Quit and restart from the shortcut. The launcher clears out any companion
  left behind by a crash.
- If a particular screen does not read, press F6 while it is open. That writes
  the screen's structure to the game's `ScriptError_*.xml` log in
  `Documents\Electronic Arts\The Sims 3`, which is the single most useful thing
  to attach to a bug report.
