# Checking several choices of an open list (2026-12-26)

Replaced TODO.md "MultiChoiceField: range and toggle gestures in its list".

- **The gestures of a `MultiChoiceField`'s open list.** Each raises `ChoicesChanged` once, and not at all when it changes nothing.
  - Space flips the highlighted choice, as a click or Enter does. During a type-ahead search it is a character of the search.
  - Shift+click sets every choice from the last one flipped to the clicked one's new state. With none flipped since the list opened
    it is a plain click. The clicked choice is where the next range starts; Shift+arrows and typing don't move that.
  - Shift+Up/Down/Home/End check what the highlight passes, never uncheck, and stop at the ends instead of wrapping.
  - Ctrl+A checks every choice, or unchecks them all when all are checked.
- **Not `ListSelection`.** There a plain click or a Shift range replaces the selection; here every gesture leaves the other choices
  alone.
- **The open list holds the checks.** `DropdownController.OpenBelow`'s `checksChanged` gives a list these gestures and is given every
  checked index after each. The field takes that set as its own, where the list and the field used to flip a copy each.
- **A list opened without it has Space only**: the filter menus (each check there changes the other rows' counts and can disable
  them) and any menu with a checkbox option.
- **A resting pointer leaves the highlight alone**, in every dropdown, menu and submenu. A highlight given by a key, typing or a
  field's current value stays until the pointer is used: moved, a button, the wheel (`DropdownController.HandlePointerUsed`).
  Before, the hovered row took it back on the next update, so the arrow keys did nothing with the mouse over the list. Comparing
  hovered rows isn't enough: a key that scrolls the list puts another row under a still pointer.
- Tests: `MultiChoiceFieldTests`, and the resting-pointer cases in `DropdownTests`.
