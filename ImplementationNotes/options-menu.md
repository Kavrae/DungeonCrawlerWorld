# Options menu (2026-12-28)

Escape opens a centred column: Settings, every menu command under a "Menu" heading with its key, and Exit Game. It is
FINAL FANTASY XIV's list (icon, name, key) in the shape of World of Warcraft's game menu. A player who unbinds the key of
a window can always open it from here.

- **Escape opens it only when there was nothing to cancel or close** (`IUiInputHandler.OnEscapeUnused`), as in both games.
  Otherwise cancelling a spell would open a menu too. A menu window that can't be closed, such as a blocking notification,
  counts as something, so the menu never opens over it. The press is then spent, or holding Escape would close the menu again.
- **The list is `MenuCommandCatalog`**, in its registered order, so a command added later appears by itself. One that can't
  run is grey.
- **One window beside the menu, whatever opened it.** An entry, a hotkey and the sidebar all run
  `MenuCommandCatalog.TryRun`, which tells the menu (`CommandRan`). Another window replaces the one there, and the same entry
  again closes it. "Switch targeting mode" has no window and leaves the others alone.
- **The window goes at the menu's right and never covers it or the hotbar**, so an action can be dragged onto a slot. The menu
  moves left only as far as the window needs, then stays there until it closes, so the list doesn't shift under the cursor
  (`OptionsMenuLayout`).
- **Escape closes the window beside the menu first**, even after a click on the menu brought it to the front
  (`OptionsMenuInputHandler`). Closing the menu closes that window too.
- **Neither the menu nor a Settings tab ever scrolls.** Tests fail when one outgrows its space; the answer is another tab or a
  submenu.
- **Exit Game closes the game at once**, through the one `exitGame` action `GameLoop` gives `ShellBootstrapper`. A prompt to
  save goes there.

The Settings window is in "User settings", its General tab in "Save location and moving files", its Keybinds tab in "The
map's mouse buttons".
