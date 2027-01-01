# Characters (2026-12-31)

Every character has one folder, `<Save Location>\Characters\Test-3f9a1c7e` (`CharacterFolder`, `Game/Characters`), holding
everything of theirs and nothing of anyone else's, so it can be copied, moved or deleted whole.

| In the folder | What it is |
|---|---|
| `character.json` | ID, name, created, last played (`CharacterIdentity`) |
| `in-use.lock` | Held while a game plays them |
| `settings.json` | Their settings, and the keybinds they override ("User settings") |
| `ui.json` | How they left the windows ("Window placement") |
| `mods.json` | Which mods are on ("Mods per character") |
| `Current`, `Saves`, `Damaged` | The game being played, the finished saves, and those found damaged ("Saves are finished copies") |

- **`character.json` says whose a folder is, never the folder's name**, so a folder the player renames still works. One without a
  readable `character.json` is reported and never played, written to or cleaned up.
- **A `character.json` that can't be opened may be readable next time**, so with no other character there, none is made: the game is
  played without saving and says so. A new Test made then would be the most recently played from that start on.
- **The ID is eight hex digits**, checked against the characters already there: short, so the whole ID fits in the folder's name
  and long paths stay under Explorer's limit. In the folder's name, what a file name can't hold becomes `_`, cut at 40 characters.
- **A start plays the most recently played character**, or the one `--character=<ID>` names. Last played is in the character's own
  folder, so it stays right when the Save Location changes. With none there, the game makes one named Test.
- **A character is exactly one game** (decided 2026-12-31, not built yet: `TODO.md`, "Game flow"). A game is one playthrough: one
  dungeon and its seed, through every save made of it, whichever of them is gone back to. A character's level, class and gear belong to
  that run, the ten auto-saves kept per character are then the ten of one game, and no save needs a game's ID. The other way, a
  character as a player's profile over many games, would need that ID, a limit for each game and a load menu grouped by game.
  - Today every start without `--save=` still begins a new game for the same character, since a save holds no world to go on with.
- **Two running programs can't save one character.** The second plays without saving and says so.
- **Settings, mods and layout belong to the character, not to a save**, so going back to an older save brings back none of them.
- Choosing, making, renaming and deleting characters waits for a menu (`TODO.md`, "Game flow").

`Game.Characters` never names `Game.Bootstrap`, which builds on it (`CharactersArchitectureTests`).

Tests: `CharacterFolderTests`, `PlayerStartupTests`.
