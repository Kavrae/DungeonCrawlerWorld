# The map's mouse buttons (2026-12-28)

The player chooses which mouse button moves and which confirms, each on its own (Settings, Keybinds). Left for both is the
default; Right to move and Left to confirm is League of Legends.

| | The chosen button | The other button |
|---|---|---|
| Nothing armed | Move With: walk, attack, open; hold to keep walking | Cancel a pending use, else the context menu |
| Something armed | Confirm With: use it | Cancel |

- **`MapMouseButtons` is the only place a button is turned into an action.** `MapWindow`'s left and right hooks both lead to one
  `BeginPress`, `HoldPress`, `ReleasePress` and `Click`, so the buttons can't drift apart. Shift, Alt and Ctrl go with the action.
- **The settings hold an `InputBinding`** (UIEngine: a key or a mouse button, with modifiers), written `Mouse.Left` or
  `Control+Shift+Key.Q`, so later keybinds use the same type and format. The map takes only a plain left or right button.
- **Only the map changes.** Windows, the hotbar and drags always use the left button.
- **A right press that acts is taken** (`Element.TakesRightPress`): the map is raised and focused, or its keys would go on
  going to a text box the player had just left. One that cancels or opens the menu stays UIEngine's right tap.
- **A button that acted as it went down never cancels or opens the menu as it comes up, nor the other way around.** Arming or
  disarming while it is held changes what it does: a player holding the right button to walk who presses a spell's key would
  otherwise cancel the spell on letting go. When the same button moves and confirms, letting go uses the spell, as it always has.
- **A drag of the cancel button does nothing** outside Admin Mode, on either button.
- **In Admin Mode the button that doesn't move drags the camera.** With one button to move and the other to confirm, that is also
  the confirm button while something is armed: a drag moves the camera, and only a click confirms.
- **The press that closes the context menu only closes it.** With the left button opening the menu, a second left click elsewhere
  closes it rather than opening another, since a left press outside a menu always only closes it.
