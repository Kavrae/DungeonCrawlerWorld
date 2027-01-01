# Keyboard and editing basics for UIEngine controls (2026-11-17)

From a comparison with standard toolkits; what is still open is the TODO "UIEngine controls: what standard
toolkits have that ours don't". `Cadence/Tests/UIEngine/KeyboardControlTests` covers each.

- **TextBox**: Ctrl+Z undo, Ctrl+Y and Ctrl+Shift+Z redo, and Undo/Redo in its context menu, unless
  they are its owner's (`LeavesUndoToOwner`, the Workshop inspector's fields). An edit is kept as
  the text, caret and selection before it (`TextEditSnapshot`, 100 steps); typing, or deleting, again where the
  last edit of that kind left the caret continues the same step, so a word undoes at once. Every edit goes
  through `BeginEdit`/`EndEdit`; an edit that changed nothing keeps nothing. `SetText` clears the history (a
  value from outside). Page Up/Page Down move a page of lines in a multiline box and to the start or end of a
  single line, repeating while held; Ctrl+Home/End were already there. `MaximumLength` limits typing, Shift+Enter
  and pasting (a paste is cut short), never `SetText`. `MaskCharacter` draws and measures `ShownText` -- the mask
  repeated, index for index with `OriginalText`, so caret, selection and wrapping need nothing else; word rules
  read it too, so a masked box is one word, and it never copies or cuts. `TrailingReservedWidth` keeps a strip at
  the right free of text for a derived box (the number field's spinner).
- **Button**: a tab stop while enabled (`TakesTabFocus`, which the inspector's row and section buttons turn off so
  Tab keeps going field to field); a click still never focuses it. Focused, Enter or Space presses it (`Press`,
  through `Element.RaiseClicked`) and it draws the focus mark. `Label` and `IconElement` no longer take focus, so
  focusing a control lands on the control, not its label.
- **ModalDialog**: `ModalDialogRequest.DefaultButtonIndex`, drawn bold, chosen by Enter. A key goes to the topmost
  menu window first while focus is outside every menu window ("One route for every key press"),
  so Enter reaches a dialog nothing in has focus yet; a focused text box keeps Enter (it submits).
  A dialog with a `Message` is only as large as its message, title and buttons need, and `BodySize` is the most the
  message takes; with `FillBody`, `BodySize` is the size. It opens in the middle of the screen, or under the
  request's `Anchor` (over it where there is no room), as the Keybinds tab's "is in use" question does at the cursor.
- **Toggle**: `IsIndeterminate` (`SetIndeterminate`, a bar in the checkbox); a click on it turns it on, `SetIsOn`
  ends it. `ToggleList`'s All is on when every item is, off when none is, indeterminate otherwise.
- **DropdownField**: closed, Space or Enter opens it and Up/Down choose the previous or next option (clamped,
  raising `SelectionChanged`); Down no longer opens it. In any open list Home/End highlight the first or last
  choosable option (`Dropdown.MoveHighlightToEnd`), except under a text box owner, which keeps them for its caret.
  Typing, closed or open, is "Type-ahead".
- **NumericField**: focused, Up/Down step (repeating), Home sets the minimum and End the maximum (with Shift they
  select text); optional spinner buttons (`Configure(..., showsSpinnerButtons: true)`) step from their top and
  bottom halves. A step reads what is typed first, wheel included.
- **Tooltips on keyboard focus**: the element Tab moved focus to shows its `TooltipText` under itself after the
  hover delay, until the pointer is used: over a control with no tooltip nothing shows (`UiInputController.UpdateElementTooltip`).
- The Controls tab shows each: a limited and a password text box, a number field with spinners, the button's
  tooltip by Tab, ToggleList's indeterminate All, and the dialog's bold Replace.
