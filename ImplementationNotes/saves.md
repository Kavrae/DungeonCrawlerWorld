# Saves are finished copies (2026-12-31)

A save (`<character>\Saves\<name>`, `CharacterSaves`) is never written to once it is made, so going back to one always finds it as it
was. It holds the seed, the definitions the game created and the drafts; the world itself isn't saved yet (`TODO.md`, "Data storage").

- **Play writes only to `Current`** (`PlayedGame.Folder`, a `SaveFolder`).
  - A game that closes normally writes `save.json` and renames `Current` to an auto-save, with nothing copied. Content layers open a
    file for each read, so nothing holds the folder once the writer has stopped. The window closes first, so nobody waits on the
    hashing. Every file is flushed to the disk before the `save.json` that lists it.
  - One that didn't close is still in `Current` at the next start, which makes it an auto-save marked recovered, and tells the
    player. The game then starts a new one: going on from the recovered save is the player's choice. The time played is written to
    `Current`'s `save.json` every 30 seconds, on the writer's thread, so a recovered save lacks at most that much of it.
  - A `save.json` that can't be opened, as while a virus scanner has it, leaves `Current` for the next start, and this game isn't
    saved. Only one that opens and can't be read, or isn't there, is moved to `Damaged`; another version's goes among the saves.
  - **A game played under 30 seconds that holds only what it began with is dropped, not saved** (`ShortestGameKept`). Otherwise ten
    failed starts would push out ten real saves. Anything written keeps it, however short it was.
  - Task Manager's End task seemed to close the game normally when tried, leaving nothing to recover. To test a crash, use
    `Stop-Process -Force`.
- **Loading copies the save into `Current`**, checking every file's size and hash against `save.json`. The copies aren't flushed one by one, which took 1.0 s instead of 0.28 s for 1,000 files:
  the save they came from is still there. They are flushed on the writer's thread 30 seconds in.
- **A damaged newest save is told, kept apart, and the next newest is played** (`CharacterSaves.Load`), and so on back.
  - Damaged is a file missing or not as it was saved, or a `save.json` gone or broken. The save is moved whole to the character's `Damaged` folder,
    with what was wrong in `damage.txt`, so nothing loads or deletes it and the cause can be looked for. Moving it back into `Saves`
    undoes that.
  - A save that only can't be opened now, or is another version's, isn't damaged: it stays where it is and the start is refused.
    Going back past it would lose play for nothing.
  - A damaged save that wasn't the newest was asked for by name, so it is moved but no other is guessed at. The start is refused.
  - A save whose `save.json` can't be read has no `sequence`, so `List` places it by the time in its name. Otherwise a damaged newest save
    would look like the oldest, and be passed over untold.
  - A benchmark is refused rather than measure another save, and a headless run moves nothing.
- **A save is made under a temporary name and renamed when whole.** A manual save opens every file in the writer's queue
  (`OpenedSaveFiles`) and copies them on another thread: it holds everything asked for before it and nothing after, and neither a frame nor
  a later write waits for the copy. Definitions only grow at their end, so each is read up to the length it had. It isn't made
  while an earlier write is still failing.
- **A write that never succeeded is said.** The appender keeps trying until the game closes. What is still not written then is
  listed in the save's `unwritten`, and the next start tells the player.
- **`save.json`** (`SaveHeader`) alone says what a load menu needs: whose, when, the kind, the label, time played, seed, master's hash,
  module content versions, mods, module settings that weren't defaults, and each file's size and hash. How a loaded save's game
  differs from this one is logged. Only other mods, and what the save made that this game left out, are told to the player
  (`LoadedSaveNotice`): master's hash and versions change with every build, and say nothing the player can act on.
- **A save that fails as the game closes is told in a message box**, since the window is gone and the exe has no terminal.
- **The newest 10 auto-saves are kept**, and an older one is deleted only once a new one is whole. Newest is by `sequence`, one more than
  the highest there when the save is made, not by date: with the clock set back, the save just made would be the oldest and go
  first. The save a start is about to load is never the one its recovery deletes. A manual save, one that can't be read,
  another character's, and one holding a file it doesn't list are never deleted. Replacing a manual save writes the new one first.
- **`--save=<name>` goes on from a save, with its seed** unless `--seed=` is given. A character or save that can't be played refuses the
  start (`GameStartRefusedException`), in a message box: a new game instead would look like a lost one, and the exe has no terminal
  to say it in. A benchmark only prints it.
- **Benchmarks save nothing** unless `--save=` is given, and leave a crashed game's `Current` alone. A headless run plays a copy in the
  temporary files, so it never touches a game being played.
- **Manual saves are built and tested, but nothing in the game makes one** until there is a menu.

Tests: `CharacterSavesTests`, `PlayerStartupTests`, `SaveFolderTests`.
