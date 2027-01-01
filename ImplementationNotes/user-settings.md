# User settings (2026-12-28)

What the player changes in the Settings window (options menu), as against a module's settings (`SettingKey`), which are fixed
when the game starts and may size a pool.

- **`UserSettingsStore`** (`Cadence/Engine/Settings`) knows nothing of the game. A `UserSetting<T>` is a group, a name, a
  default and a check; the store is opened with the ones it holds.
- **A setting is in one of three files** (`PlayerStartup`), each one object of text values named `Group.Name`:
  - The application's, `%LocalAppData%\DungeonCrawlerWorld\settings.json`: the General tab and the shared keybinds. It never
    moves, since it holds where everything else is kept ("Save location and moving files").
  - The character's `settings.json` ("Characters"): the Gameplay and Visual tabs, and the keybinds they override.
  - The character's `ui.json` (`UiLayoutSettings`): what they arrange by using the windows: whether each kind of grid shows
    icons or cards, and where they left each window ("Window placement"). It is apart so that deleting it resets the layout and nothing else, and it can be copied to another character.
- **Only keybinds are in two**, so there is never a question of where a change went. The character's store is opened over the
  application's: a keybind there is set by having an entry, even one equal to the shared key, which keeps it when the shared
  one changes.
- **Both `settings.json` files are also layers of the modules' settings** ("Module settings come in layers").
- **Only what differs from its default is written**, so changing a default later still reaches everyone who never chose. An
  entry no setting reads is kept: it may be a newer version's.
- **Nothing wrong with the file stops the game.**
  - An entry that can't be read uses its default and is reported.
  - A file that isn't a JSON object is renamed `settings.json.bad` (`.bad-2` when there is one), so the next save doesn't destroy it.
  - A file that couldn't be opened at the start (another program held it) is never written over that session, since what it
    holds isn't known.
  - A change that can't be saved still applies, and the tab says why it wasn't saved. The next save tries it again.
  - When the whole file can't be read, a notification says so (`UserSettingsStore.OpenProblem`), since, in the application's, the Save Location
    goes back to its default with the rest. Only the game renames the file; the Workshop leaves it for the game to report.
- **A save reads the file again and changes only what was set here**, because two games can be open at once. Each goes on with
  the values it started with.
- **A change applies at once and is saved on another thread** (`FileWriteQueue`, one for the settings, the window layout and the
  mods). A save took 2.4 ms at the median and 27 ms at worst, and up to 450 ms while another program held the file, all inside one frame.
  - Changes made while a save waits go in one write. Closing the game waits for the last, before it lets go of the files.
  - Whether a save worked is known only some frames later, so a tab reads `SaveProblem` each update rather than after `Set`.
  - A store opened without a queue saves before `Set` returns, as the Workshop's and most tests' do.
- There is no Apply button. A slider changes its setting when the player settles on a
  value (`ValueCommitted`), not at every step of a drag.
- **What a setting does is a tooltip on its name**, marked with the "*", not a line under its control. An action's key has none
  ("Input actions and keybinds").
- **The tab is dark with light text, and its accent is the Workshop's violet** (`GameWindowPalette.ControlAccent`): the chosen option, the
  slider's track and the focus border. The rest of the game keeps gold for focus.
- **Default Targeting Mode** switches the current mode when it changes. T switches the mode for the session and leaves the setting.
- **Default Item Mode** does the same for the details' mode ("Item Details: simple and advanced modes, values as used"), which
  their mode button switches for the session.
- **Settings of one subject are indented under its heading**, names and controls both: Files on the General tab, Floating Text on
  the Visual tab. Rows of one line (a checkbox, a slider, a number) sit close together; anything taller has more space around it.
- **The Visual tab's** settings that are on or off are checkboxes, shorter
  than a radio group. While Show Floating Text is off the rest are disabled and keep their values ("Floating Text"). In the
  file they are the group `FloatingText`, after the subject, not the tab.
- **A disabled setting's name is grey with its control** (`Label.NamedControl`, set as a row is added).
- **Hover delays** (`HoverDelays`, UIEngine): `Immediate` is 0.4 s and not a setting. `Delayed`, for Item Details, Action
  Details and the hotbar slot summary, is the player's, 1 s by default. A delay is at least one update: at 0 the popup opens on
  the first update of a hover, and an update held back by a drag, which counts as 0, still opens nothing. It is process-wide
  state, so a test that sets it runs alone (`SerialTestMember`).
