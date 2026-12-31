# Module settings come in layers (2026-12-30)

A module's setting (`SettingDefinition`) takes the value of the highest layer that sets it (`SettingsLayer`), whatever order the
sources are listed in:

1. Its default in code.
2. The game's file, `Content/Settings/settings.json`.
3. Each mod's `settings.json`, beside its DLLs, in load order, for the mods that are on.
4. The application's `settings.json`.
5. The character's `settings.json` (`SettingsLayer.Profile`: the engine knows of no characters).
6. The command line, `--setting=`.

- **One format everywhere**: an object of `"Group.Name": "value"`, as `UserSettingsStore` writes.
- **A mod's file sets modules' settings only**, so a mod can't change someone's keybinds.
- **A malformed file is reported and skipped.** A mod with one keeps its modules and content; a mod that is dropped sets nothing.
- **A mod's trial build uses its own file and what the game will use besides**, never another mod's.
- **A name nothing declares** is reported in the game's file, a mod's and the command line. In the player's files it is kept quietly: it may
  be a newer version's, or a mod's that is off.
- **Each value remembers its layer** (`AppliedSettingOverride`), and the start prints each one that was set.
- **A headless run leaves the player's files out**, so a benchmark never depends on whose machine it runs on. So does the Workshop.
- Unreal's `+` and `-` list edits are left out: every setting is a single value.

Tests: `FileSettingsSourceTests`, `SettingsCatalogTests`, `ModSettingsTests`.
