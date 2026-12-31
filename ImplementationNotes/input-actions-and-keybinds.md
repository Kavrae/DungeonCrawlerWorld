# Input actions and keybinds (2026-12-30)

The game's code asks for a named action ("Pause", "Quickslot 1"), never a key. Which key or mouse button that is comes from
`GameInputActions`' defaults and the player's own choices, made in Settings, Keybinds.

## The parts

| Part | What it is |
|---|---|
| `InputAction` (UIEngine) | A name, a group, its `UserSetting<InputBinding>`, the modifiers it tolerates, `WorksWhileTyping`, `IsFixed` |
| `InputActionMap` (UIEngine) | Every action's binding now, its short and long key name, and a `Version` for what caches them |
| `FrameKeys` (UIEngine) | `TryTake`, `CanTake` and `IsHeld` for an action |
| `InputBindingText` (UIEngine) | The one place a key or button gets a name: short for a slot ("⬆1", "M4"), long for a sentence ("Shift+1", "Side Button 1") |
| `KeybindField` (UIEngine) | The control that waits for a key |
| `GameInputActions` (Presentation) | The one table of the game's actions and default keys (`GameKeysArchitectureTests`) |

- **Keys press slots, not what they hold.** Dodge is on F because the Utility slot is F and holds Dodge, so there is no Dodge action.
- **A control's own keys aren't actions**: arrows in a list, Ctrl+C in a text box, Enter in a dialog.

## Which action a press is

- Its key matches, every modifier of its binding is held, and any other held modifier is one it tolerates: movement Shift and Alt,
  slots Ctrl and Alt, the rest any. Alt with a slot's key is Force Move, which "exactly these modifiers" would break.
- Of several that fit, the binding with the most modifiers wins: Shift+1 is Unlockable Slot 11, never also Slot 1.
- A hold is judged by the modifiers its key was pressed with, so Ctrl+A never walks once Ctrl is let go.
- `WorksWhileTyping` counts only while the key types nothing (a function key, or one with Ctrl): Admin Mode moved to K doesn't toggle
  from a search box.
- Two actions with one binding in the settings file: a fixed action keeps it, then the character's own choice, then the shared choice, then a default, the first
  listed among equals. The others have no key, which is reported to the error log, and the file is left alone. So a default added later
  never takes a key from the player.

## Mouse buttons

- The middle and side buttons are pressed and held as keys are, and type nothing, so they work while a text box has focus.
- Left and right belong to the UI and to `MapMouseButtons`, and no action can have them.
- `Element.OnActionButtonPressAction` offers them to the focused element and its ancestors. Only the map, for its own actions, and a
  waiting `KeybindField` use it.

## The Keybinds tab

- **Keys are shared by every character, and a character can override any of them.** Change Keys For opens on All Characters, which
  changes the shared keys and says beside a row what the played character has instead. This Character changes only theirs, with the
  shared keys in grey.
  - A key chosen for a character is kept even when it is the shared one, so changing the shared one later doesn't move it.
  - Reset takes the character's key away, back to the shared one. Reset All does only what is shown.

- **What can be bound:** movement takes no modifiers, since Shift and Alt are held while walking. The rest may have Ctrl or Shift, never
  Alt. Escape, Tab and a modifier alone are refused. Ctrl+A is a fixed action, listed so that choosing it elsewhere says what it does.
- **One binding per action, which may be none.** A second each would double the tab, and can be added without changing the file.
- **A key in use is taken only after asking**, and both changes are one save (`UserSettingsStore.Set` of a list), so a failed save can't
  leave half. A row's Reset asks too when something else has its default.
- **The press that cancels a wait does nothing else**: the field is an `ILightDismissable`.
- **Actions have no tooltips**: their names say enough. The two mouse settings keep theirs.
- Locked slots are listed, or their keys would look free.
- FNA reports a key by its letter, not its position (unless `FNA_KEYBOARD_USE_SCANCODES` is set), so a label is what the key says.

## Not built, and why

- **No context stack.** What a key means in each situation is decided by the key route from what is really focused or open ("One route
  for every key press"). A stack would be a second copy of that, and a missed pop leaves keys dead.
- **No triggers** (hold, tap, double-tap). A double-tap is timed per slot, since a click on the slot counts too; a hold gets built with
  its first user.
- **Buffering stays in `PlayerCommands`**, which knows cooldowns and the action lock, and ages with the simulation clock.
- **Movement is four actions**, not one 2D value, which only an analogue stick needs.

Tests: `InputActionMapTests`, `FrameKeysActionTests`, `KeybindFieldTests`, `GameInputActionsTests`, `KeybindsSettingsTests`,
`ShownKeysTests`, `BoundMouseButtonTests`. `TestInputActions.With` gives a map with keys a player chose.
