# One route for every key press (2026-12-30)

Each newly pressed key goes down one ordered list of steps in `UiInputController.Update`. The first that uses it takes it, and none
after sees it.

## The route

1. A content drag: Escape cancels it.
2. The open list: its navigation keys, and Escape for the deepest menu.
3. The topmost menu window, while focus is outside every menu window (a dialog's Enter).
4. The focused element, then its ancestors, only where menu mode lets the keyboard reach (`TryGetKeyboardElement`).
5. Tab.
6. Escape: `TryConsumeEscape`, the layer broadcast, closing the topmost window, then `OnEscapeUnused`.
7. Held keys: the focused element's `OnKeysHeldAction`.
8. Input handlers, in registration order (`IUiInputHandler.HandleKeys`).

Typed characters follow. An element that got focus during the update is offered nothing: the key that moved focus was already used.
Held keys stay ahead of the handlers because the map must read the movement keys before a hotbar key can start a dodge along them
(`DirectionsOfThisFramesDodge`).

The middle and side mouse buttons join at step 4 and are otherwise only an action's ("Input actions and keybinds").

## What a key can be

- **Three states, not two** (`FrameKeys`): Free, Typing (nobody used it, but it goes with text being typed) and Taken. With two, a
  focused text box would either stop F5, Ctrl+S and F12 or let I open the inventory. A handler asks with `TryTake`: an ordinary hotkey
  needs Free, one marked `whileTyping` accepts Typing. `CanTake` is for one that uses the key only when it finds something to act on
  (Ctrl+A over an item grid).
- **One key, one handler**: when two want the same key, the first registered gets it.
- **A used or typed key isn't held for anything else until it is released** (`FrameKeys.IsHeld`): W typed into a context menu doesn't
  walk the player once the menu closes, nor aim a dodge. A movement key already held when a menu opens keeps walking.

## An element's two hooks

- **`OnKeyPressAction`** handles every press. Keys named by `RepeatsWhileHeld` are pressed again on `KeyRepeat`'s timing, only for the
  focused element that took the press. The repeat ends for good on release, when focus leaves, when the keyboard no longer reaches the
  element, or when a list opens that takes the typing, so a key held while focus moves never acts on the new element. Lists don't repeat.
- **`OnKeysHeldAction`** is for which keys are down together or for how long: walking (`MapWindow`), and a `Slider` saving its value
  once its keys are up.
- **`KeepsKeysFromAncestors`** (`TextBox`) stops bubbling without taking the key, so Delete in a search box never reaches the browser
  but F5 still reaches its hotkey.

## Decisions

- **The focused element comes before Escape's window closing**: with several rows selected, the first Escape keeps only the focused row
  and the second closes the window.
- **Holding Escape still closes everything**, whatever its press did first, unless that press cancelled a drag or found nothing to do.
- **Undo in an inspector field is the Workshop's alone** (`TextBox.LeavesUndoToOwner`): it puts back uncommitted text, else undoes the
  last edit. The box's context menu then has no Undo or Redo, since they would do something other than their keys. The cost is no
  word-by-word undo there, and no Ctrl+Shift+Z: the Workshop's redo is Ctrl+Y only. Other text boxes keep their own.
- `ContentInspector` sets that flag after `AddChild`, because a `FieldRow` makes its editor in `Initialize`.

## Faults it fixed

- With a Workshop question open, Delete, Insert and the arrows still acted on the list focused behind it.
- Space on a focused button also fired a Space hotkey; on the Debug tab's Freeze the two cancelled out.
- Ctrl+Z in an inspector field undid twice, the second time an unrelated edit.
- Escape in a list with several rows selected also closed a window.
- Typing W, A, S or D into a context menu over the map walked the player.

Tests: `KeyRouteTests`, `KeyPressInputHandlerTests`, `WorkshopCommandInputHandlerTests`, and `ContentInspectorTests`' undo case. A handler
alone is tested with `TestFrameKeys`.
