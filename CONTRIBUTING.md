# Contributing

This mod exists so blind players can play The Sims 3. Bug reports from players
are worth as much as code.

## Reporting a screen that does not read

The most useful report names the screen and brings its structure with it:

1. Get to the screen.
2. Press **F6**. That writes the whole window tree to the game's log.
3. Quit the game.
4. Attach the newest `ScriptError_*.xml` from
   `Documents\Electronic Arts\The Sims 3` (the one containing
   `=== Sims 3 Access ===`), and say what you expected to hear.

If speech stopped entirely, attach `Documents\Sims3Access\companion.log` too.
Silence in the game with a log that is still filling means the speech side
failed, not the mod.

Say which version of the game you have (Steam, EA App or disc), which screen
reader, and which expansion packs are installed. Expansions are the least
tested part of this mod.

## Code

Read [DEVELOPERS.md](DEVELOPERS.md) first. It records what has already been
measured, including several approaches that look obvious and do not work.

Three things carry most of the weight:

- **Read the game's data, not its screen**, for anything that is content. A menu
  that is technically navigable but reads out "unlabelled button 0" is not
  accessible; it only looks accessible from the outside.
- **Do not synthesise input.** Complete the operation the way the game's own
  handler does. There is a section on this in DEVELOPERS.md.
- **Do not guess at key bindings.** The game's real bindings are extractable
  from `UI.package`; keys the game already handles still fire even when it
  looks like nothing happened.

Style: the existing code is plain C# 2.0 (the compiler the game's assemblies
need), four-space indents, and comments that say *why* rather than what. Where
something is surprising, the comment explains the failure that made it
necessary - please keep that habit, it is most of this file's value.

Every new key must be checked against the game's bindings, and every new screen
should degrade to saying something rather than nothing.

## Testing

There is no automated test suite; the game is the test. Before opening a pull
request, please run the game and exercise at least the part you changed, plus
the scanner in live mode, since nearly everything routes through it.

Say in the pull request what you actually tried, and what you did not.
