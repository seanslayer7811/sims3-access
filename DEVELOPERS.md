# How Sims 3 Access works, and how to build it

Everything here was measured against the game, usually the hard way. Where a
finding cost real time, the reason is written down so nobody pays for it twice.

## The two constraints that shape everything

**1. A Sims 3 script mod cannot P/Invoke at all.** Every `DllImport` raises
`EntryPointNotFoundException` - kernel32 spelled four ways, `prism.dll` by name
and by absolute path, and even `Sims3Common`, which the game's own assemblies
import over a thousand times successfully. The libraries resolve; the symbols
never do. This is almost certainly tied to the S3SA "signed assembly" format:
EA's assemblies carry a real checksum, mods carry a placeholder. NRaas
ErrorTrap contains not one `DllImport`, which reads as knowledge rather than
coincidence.

So the mod cannot speak. A companion process outside the game does that.

**2. The channel between them is the game's own log writer.** The mod calls
`Simulator.CreateScriptErrorFile` / `AppendToScriptErrorFile`, which appends to
`ScriptError_*.xml` in the Sims 3 user folder and flushes live. Lines meant to
be spoken are tagged `SAY `. `install/speak.ps1` tails those files and speaks
through Prism.

Details that matter in that channel:

- The `char[]` is read as **null-terminated**: omit the `\0` and it splices
  adjacent memory into your line.
- Log text is forced to ASCII (`Bootstrap.Ascii`, with the simoleon sign spelled
  out). The writer counts characters but writes bytes, so one non-ASCII
  character shifts everything after it - which is why the companion looks for
  `SAY ` *near* the start of a line, not only at it.
- The companion tails **every** `ScriptError_*.xml`, not the newest one: NRaas
  ErrorTrap writes files matching the same pattern while the game runs, and
  following "the newest" meant total silence mid-session. The mod stamps
  `=== Sims 3 Access ===` as its first line, so each file identifies itself.

## Getting into the game at all

- The package is one S3SA resource (`0x073FAA07`) plus one tuning XML
  (`0x0333406C`), group 0. The S3SA instance is an arbitrary unique FNV64; the
  tuning XML instance is FNV-1 64 of the **lowercased full type name**
  (verified: `nraas.errortrap` gives `0xBE1049C3FD50BDA3`).
- Bootstrap is `[assembly: Tunable]`, one `[Tunable]` static field, and a static
  constructor. It runs in `StartupState` (state 0), before the main menu.
- The game finds the assembly by hashing its **file name**, and `csc /out:` is
  what sets an assembly's identity. Compiling to one name and copying the file
  to another does not rename it.
- Changing the DLL invalidates the tuning cache signature, so cache-based
  channels need two launches. The ScriptError log needs only one.

## Reading and driving the UI

The UI is managed code (`Sims3.UI`), so the window tree can be walked:
`GetChildByIndex` returns null past the end, and `Caption` returns real text.
Window wrappers are cached per handle, so a window you find by walking **is**
the game's live object and its private fields are the real ones.

**Do not synthesise input.** A synthetic mouse-up can arrive at the right
window, at the right position, with the right button, with the grid's own
hit-test agreeing on the cell - and nothing happens. Synthetic events reach the
managed layer but do not drive the game's real input path. Instead, complete
the operation the way the game's own handler would, by reflection:

- **Button**: `UIManager.ProcessEvent(handle, 678582774u, ...)`, the id
  `Button.Click` registers on. The returned "handled" flag is not a success
  signal.
- **Modal dialog**: click to select, then send trigger `69926912` (OK) or
  `69926913` (Cancel) through event id 24.
- **PopupMenu**: `Show()` is blocked inside `StartModal()`. Reflect
  `PopupMenu.sDialog`, set the private `mResult`, call `StopModal()`.
- **Pie menu**: mirror `PieMenu.TestAndBringUpPieMenu` - `Test` plus the private
  `InitInteractionMenuItems` - and run the chosen item the way
  `OnMenuItemSelect` does. A picker is open whenever `mListObjs != null`;
  `mNumSelectableRows == 1` means pick one, otherwise many.
- **Services**: go through `IServicesModel.CanRequestServiceFromPhone` and
  `MakeServiceRequest`, mirroring `ToggleService`. Driving the services grid by
  clicking selected nothing and charged nobody.
- **Lot selection**: `PlayFlowController`'s current flow, then
  `MaptagSelected(lotId, AvailableEmptyLot, pos)`, and Play through
  `OnNavigation(NavigationType.Play)` - not a click on the world.

## Keyboard input

There is no key-code enum, and subscribing to `WindowBase.TriggerDown` does
nothing on its own: triggers are pre-mapped named actions, and the whole game
defines only two groups.

Raw key events are **unnamed event ids on the root window**
(`UIManager.GetMainWindow()`), reached through the internal generic
`UIManager.RegisterEvent<UIEventArgs>` by reflection. Per key press the ids fire
3, 1, 4, 2; id 5 carries the character instead. Use 3 as key-down.
`UIEventArgs.mArg2` is a Windows virtual key code and `mArg3` is the modifier
state, both protected. Hook exactly one window: registering on two delivers
every press twice.

**Never guess which keys are free.** The game's real bindings are trigger maps
in `Game\Bin\UI\UI.package`, resource type `0xF0FF5598`, with names in the name
map `0x0166038C`. Extract them and look. Keys the game handles still fire their
triggers, which is why the mod uses Shift+letter: those letters are bound
without Shift only. Shift+W and Shift+A/S/D/Z/X/C are *not* free - the camera
and the photo key take them either way.

## Sandbox limits

No P/Invoke, and no `System.IO` either - a probe that touched it killed logging
outright. Open the log inside its own `try`, because a type-load failure
surfaces in the caller, not where the type is used.

## Architecture

- `src/mod/Sims3Access.cs` - `Bootstrap` (logging, speech, ASCII), and
  `MenuReader`, the `Task` that owns the key hook, the item list, navigation,
  activation, typing, tables and pickers.
- `src/mod/Screen.cs` - the `IScreen` interface and the `Screens` registry. A
  provider wins only if it claims the screen **and** produces items: the pie
  menu window exists permanently and reads as visible even when empty, so
  claiming alone once let it swallow every screen in the game.
- Screen providers: `Scanner.cs` (live mode), `LotScreen.cs`, `CasScreen.cs`,
  `CatalogScreen.cs`, `ShopScreen.cs`, `MapPickerScreen.cs`,
  `PieMenuScreen.cs`.
- Data and words: `Readouts.cs`, `Status.cs`, `Words.cs`, `Who.cs`, `Buy.cs`,
  `Services.cs`, `Notices.cs`, `Watch.cs`, `PieTree.cs`.

The rule the providers follow: **read the game's data, not its screen**, for
anything that is content. Data carries real names and numbers, so a menu built
from it can say "320 Sim Lane, empty, 16,500 simoleons" instead of "unlabelled
button 0". The exception is chrome - a dialog with three buttons has no data
model behind it, and reading the window is correct there.

`Who.Active()` exists because `Sim.ActiveActor` is the Sim the player has
*clicked*. At the start of a game that is null, so every screen keyed off it
decided it did not apply, and live mode silently went missing.

## Building

You need Windows, the .NET Framework 2.0 compiler (part of Windows), Python 3,
and a copy of The Sims 3.

1. **Extract the game's assemblies.** They are not DLLs on disk: they live
   inside `gameplay.package`, `scripts.package` and `simcore.package` as
   encrypted S3SA resources.

   ```
   python tools/extract_assemblies.py tools/asm
   ```

   `tools/asm/` is gitignored. Those are EA's assemblies and must never be
   committed.

2. **Compile:**

   ```
   sh tools/build.sh
   ```

3. **Package.** The DBPF writing is handed to s3pi, the library S3PE itself is
   built on, rather than hand-rolled - a hand-rolled writer produced bytes that
   round-tripped correctly, matched every documented field, and still would not
   load.

   S3PE is a separate download (GPL, not redistributed here). Get
   `s3pe_17-0520-1821.exe` from
   <https://sourceforge.net/projects/sims3tools/files/s3pe/>, which is the build
   this was developed against, and unpack it into `tools/s3pe/` - the installer
   is an NSIS archive, so 7-Zip can extract it without running it. Only three
   files are actually used: `s3pi.Interfaces.dll`, `s3pi.Package.dll` and
   `s3pi.ScriptResource.dll`. If you already have S3PE elsewhere, pass
   `-S3peDir <path>` instead.

   ```
   powershell -ExecutionPolicy Bypass -File tools/build_with_s3pe.ps1 \
       -Dll build/Sims3Access.dll -Out install/Sims3Access.package \
       -TypeName Sims3Access.Bootstrap -ScriptName Sims3Access
   ```

   The build is reproducible to within 19 bytes: a fresh compile and repackage
   of the 1.0 source differs from the released package only in the PE timestamp
   and the module GUID, both of which csc stamps afresh every time.

4. **Install and run:** `Setup.cmd`, then the desktop shortcut. **The game holds
   the package open**, so it can only be replaced while the game is closed.

To check a build against a known-good one, decompile both (for example with
`ilspycmd`) and diff the output; that is how the current source was verified
against the shipped 1.0 package, class for class.

## Debugging

- The mod's own log is the `ScriptError_*.xml` carrying the banner, in
  `Documents\Electronic Arts\The Sims 3`. The game never deletes these.
- **F6** dumps the whole window tree of whatever is on screen. Guessing class
  names from decompiled source does not scale; looking at the tree does.
- **F7** pauses the mod without unloading it, which is how you find out whether
  a problem is the mod's or the game's.
- `Documents\Sims3Access\companion.log` covers the speech side.
- If the user reports silence, check whether the mod is still *logging*. If it
  is, the bug is on the companion side.
