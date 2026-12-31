# Mods per character (2026-12-31)

Mods are installed once, in the Save Location's `Mods`, and switched on or off per character, so one player can have a character with
none and another with many. `CharacterMods` holds the choice, in the character's `mods.json`.

- **A mod that is off isn't loaded at all**: none of its code runs, and its content and settings aren't read. The game gives
  `ModsToLoad` to `ModValidation.Validate`, and `ModuleLoader.InstalledMods` names mods without opening one.
- **A mod is named by its folder in `Mods`**, or by its file for a DLL on its own.
- **A newly installed mod is off for a character that already has a `mods.json`**, and a notice says so. Otherwise installing one for the
  modded character would change the clean one. A character with no file yet starts with every installed mod on.
- **One that is on but missing** is reported and stays on in the file, so putting it back is enough.
- **A `mods.json` that can't be read** is set aside, and no mod loads, since nothing says which should.
- **A change is for the next start**, and is saved on the settings' writer thread ("User settings"). The Mods tab in Settings lists the installed mods for the character being played, and says so.
- The Workshop loads every installed mod; a headless run loads none.
- Installing from the game, load order and choosing as a character is made wait for `TODO.md`, "Main Menu and Mod menu".

Tests: `CharacterModsTests`, `ModSettingsTests`.
