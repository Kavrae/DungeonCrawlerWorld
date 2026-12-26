# Type-ahead (2026-12-08)

Typing finds an item by the start of its text in an open list, a closed `DropdownField` and a `ListView`,
as WPF's `TextSearch`, Chromium's `<select>` and the WAI-ARIA listbox do.

- **One search, `TypeAheadSearch`** (UIEngine), owned once per user -- the `DropdownController`, each `DropdownField`,
  each `ListView` -- over its items through `ITypeAheadItems` (count, text, whether it may move there). A single
  character, or a run of the same one, cycles: the next item after the current one starting with it. Any other search
  is a prefix looked for from the current item inclusive, so "gr" stays on Green while it matches. Both wrap. No match
  moves nothing and keeps the character until the reset. Matching is a prefix of the item's text without markup
  (`FormattedText.Text`), leading whitespace ignored, case- and accent-insensitive in the current culture. A space is
  part of a search under way, otherwise ignored (so Space keeps its meaning). No Backspace; nothing typed is shown.
- **Reset**: after twice the OS double-click time with no character (`TypeAheadSearch.StandardResetMilliseconds`,
  WPF's rule; 1 s at Windows' default), in real milliseconds; and by each user when what it searches changes.
- **What a match does**: an open list highlights it (`Dropdown.HighlightOption`), never chooses or opens a submenu
  -- Win32's access-key rule (a unique letter chooses) was rejected as an unexpected action; a closed field chooses it
  at once, as its Up/Down do, raising `SelectionChanged` only for a different option (an edit, so an undo step, in the
  Workshop); a `ListView` selects it as Up/Down do, searching the order shown by `TypeAheadColumnIndex` (the first
  column by default; the Debug tab's frame costs search Item), never activating or clicking it.
- **Which**: every open list but one owned by a text box (`SearchableChoiceField`, whose typing narrows it), and the
  deepest menu of a chain; an enabled `DropdownField` with choices; an enabled `ListView` with rows. Not a
  `MultiChoiceField` (no one choice to move to) or a filter button.
- **Resets by user**: the open list on its opening or closing, a submenu opening or closing, replaced options and the
  navigation keys (the pointer moving the highlight doesn't; the next character searches from it); the field on its
  list opening, Up/Down, new choices and focus lost; the list view on new rows, columns or sort, the navigation keys
  and focus lost.
- **Typed text** comes from `TextInputEXT`, so layout, Shift and accents are the OS's. "Something takes typed text" is
  one rule, `UiInputController.IsTakingTypedText`: the focused element's `Element.TakesTypedText` (a `TextBox`, the
  field, the list view) or `DropdownController.TakesTypedText` (a type-ahead list is open). `SyncTextInput` starts and
  stops the OS's text input by it, on focus changes and at the end of every update. Typed text goes to an open
  type-ahead list before the focused element, so a context menu over a focused text box takes it, as in Windows.
- **Hotkeys**: `IUiInputHandler.HandleKeys`'s `isTakingTypedText` holds printable hotkeys back while anything takes
  typed text (a `firesWhileTyping` one still fires: F12, the Workshop's shell commands), and `MapWindow.IsTakingTypedText`
  keeps Space from pausing. A field or list view keeps focus after a click, so letters stay typing until focus moves.
- Tests: `TypeAheadSearchTests`, `DropdownTypeAheadTests`, and `ListViewAndModalDialogTests`' typing cases.
