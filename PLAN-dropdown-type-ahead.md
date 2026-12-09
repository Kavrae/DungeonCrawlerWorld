# UIEngine: type-ahead in dropdown lists, closed dropdown fields and list views

Plans TODO.md's "Dropdown type-ahead while open" (Engine, Low), and the type-ahead parts of two bullets of "UIEngine
controls: what standard toolkits have that ours don't" (Engine, High): `DropdownField`'s type-ahead while closed and
`ListView`'s type-ahead. One search, `TypeAheadSearch`, serves all three:
- **An open list** -- a `DropdownField`'s, a `MultiChoiceField`'s, a filter button's, a context menu or a submenu:
  typing moves the highlight.
- **A closed `DropdownField`** with focus: typing chooses the matching option, as Up/Down already do.
- **A `ListView`** with focus: typing selects the matching row, as Up/Down already do.

**Status:** written 2026-12-08 from a read of the code and of WPF's, Chromium's, Wine's, Qt's and AppKit's
implementations; extended the same day to the closed field and `ListView`. Decisions 1-18 confirmed 2026-12-08.
Phase 1 built 2026-12-08: `TypeAheadSearch` reads its items through `ITypeAheadItems` (count, text, can move to),
which the dropdown, the field and the list view implement in their phases; `IsSearchingAt(now)` takes the time; the
reset is `TypeAheadSearch.StandardResetMilliseconds`, read through the existing `OperatingSystemDoubleClickTime`.
Phase 2 built 2026-12-08: `UiInputController.IsTakingTypedText` (replacing `IsTextBoxFocused`) and `SyncTextInput`,
called when focus changes and at the end of every update; `DropdownController.TakesTypedText`/`HandleTypedText`;
`MapWindow.IsTextInputFocused` became `IsTakingTypedText`, so Space doesn't pause the game while a list takes typing;
tests in `Tests/UIEngine/DropdownTypeAheadTests.cs`. Checked in game. Phase 3 built 2026-12-08: `DropdownField`
takes typed text (enabled, with choices), chooses what its own `TypeAheadSearch` finds, and resets it on its list
opening, Up/Down, new choices and focus lost (its own `FocusChanged`); its tests are in `DropdownTypeAheadTests` beside
the open list's. A field focused after its list closes now holds letter hotkeys back, as a focused text box does.
Checked in game. Phase 4 built 2026-12-08: `ListView` takes typed text (enabled, with rows), selects what its own
`TypeAheadSearch` finds in the order shown by `TypeAheadColumnIndex`, takes Space during a search, and resets on
`Sort` (rows, columns, sort), the navigation keys and focus lost; the Debug tab's frame costs search Item
(`LiveReportViews.FrameCostItemColumn`); tests in `ListViewAndModalDialogTests`. Checked in the Workshop. Phase 5
done 2026-12-08 (IMPLEMENTATION-NOTES "Type-ahead", pointed to from "Context menu", "Keys for lists and the Workshop
browser" and "Keyboard and editing basics"; the CLAUDE.md UIEngine bullet; TODO.md). **Complete.**

## How standard toolkits do it

- **WPF `TextSearch`** (`dotnet/wpf`, `PresentationFramework/System/Windows/Controls/TextSearch.cs`), shared by
  `ComboBox` (open or closed) and `ListBox`/`ListView`: a prefix built from the typed characters, reset by a timer of
  **`GetDoubleClickTime() * 2`** (1 s at Windows' default 500 ms) that restarts on every key. Prefix match,
  case-insensitive in the element's culture, starting at the current item inclusive, wrapping. A repeated character
  first looks for the longer prefix ("aa"), then falls back to the next item after the current one starting with the
  old prefix (cycling). No match: the character isn't added, nothing moves. Backspace removes the last character and
  moves nothing. A closed `ComboBox` **changes its selection** as it matches. What text an item is searched by is the
  owner's (`TextSearch.TextPath`).
- **Chromium `<select>`** (`blink/.../forms/type_ahead.cc`), open or closed: a fixed **1 s** timeout. A repeated
  single character always cycles (search starts after the selected option); any other buffer is a prefix searched from
  the selected option, inclusive. Case- and accent-insensitive, leading whitespace ignored, wraps. No match keeps the
  buffer until the timeout. Only printable characters without Ctrl/Alt/Meta; no Backspace. Closed, it **changes the
  value** as it matches.
- **Win32**: a closed drop-down list combo box changes its selection as letters are typed. List views reset after
  450 ms (Wine's `comctl32/listview.c`, `KEY_DELAY`) and search the item text (the first column). Menus use access
  keys (`&File`): a letter that is one item's access key **chooses** it; several with it cycle without choosing.
- **Qt** `QAbstractItemView::keyboardSearch`: moves to and selects the best match; the reset is
  `QApplication::keyboardInputInterval`.
- **AppKit** `NSTableView` type select: which column is searched is the owner's (`typeSelectStringForTableColumn:row:`,
  Apple's example limiting it to a "name" column).
- **WAI-ARIA APG**: listbox -- type-ahead "recommended for all listboxes", a character moves focus to the next item
  starting with it, characters in rapid succession to the next item starting with the string; menu -- a printable
  character (optional) moves focus to the next item starting with it; select-only combobox -- closed, a character
  **opens** the list and moves the highlight, choosing nothing.

Common ground: prefix, case-insensitive, wraps, a reset of about a second, a repeated letter cycles, a menu only
highlights, a list's selection follows. The closed field is where they part: desktop toolkits and browsers choose,
the APG opens the list.

## What the code says today

- **Keys reach an open list first.** `UiInputController.RouteNavigationKeysToOpenDropdown` hands Up/Down/Home/End/
  Enter/Left/Right to `DropdownController.HandleNavigationKey`, which acts on the deepest open menu (`_openMenus[^1]`)
  and refuses Home/End to a list owned by a `TextBox`.
- **Typed characters reach only a focused `TextBox`.** They come from FNA's `TextInputEXT.TextInput`, buffered by
  `OnTextInput` and drained by `RouteTextInputToFocusedElement` into `_focusedElement.HandleTextInput` (a virtual on
  `Element`). SDL raises them only while text input is started, and `SetFocus` starts it on a `TextBox` gaining focus
  and stops it on one losing it. With a `DropdownField` or `ListView` focused, no character arrives at all.
- **Letters go to game hotkeys unless a `TextBox` has focus.** `RouteKeysToInputHandlers` passes `IsTextBoxFocused`
  to every `IUiInputHandler`. Pressing I with a field's list open toggles the inventory window. The Workshop's shell
  commands are `firesWhileTyping` (`WorkshopShell`), so they fire whatever has focus.
- **`Dropdown`** has `MoveHighlight`/`MoveHighlightToEnd` (both `SetHighlight` + `ScrollOptionIntoView`) over
  `IsChoosable` options (not a heading, enabled). Its options are `DropdownOption(FormattedText Label, ...)`; the
  hotkey column and counts are separate fields.
- **`DropdownField`, closed and focused:** Space/Enter open the list; Up/Down `Choose` the previous or next option
  without opening, raising `SelectionChanged` only for a different option. `FieldRow` commits each change
  (`FieldValue.OfChoice`), so in the Workshop's inspector and Admin Mode's Edit mode every change is a committed edit
  -- an undo step in the Workshop. With its list open, the field passes every key on.
- **`MultiChoiceField`** (several choices) opens on Space/Enter/Down; **`SearchableChoiceField`** is a `TextBox` that
  owns its list, whose typing already narrows it.
- **`ListView`**: `ListViewRow(Cells, ...)`, rows shown in `_order` (sorted by `SortColumnIndex`, or `SetRows`'s
  order). Focused, `ListKeyNavigation` keys `Select` a row (scrolled into view, `SelectionChanged`), Enter raises
  `RowActivated`, Ctrl+C copies. Never `RowClicked` from a key. Its users and their columns:
  - Workshop bottom panel: Error List (Description, Source), Changes (Field, ...), To Publish (Record, ...),
    Dependents (Name, ...).
  - Sprites tab entries (Name, Kind, Cells).
  - Debug tab: the reports browser (Kind, Date, Detail), comparisons (Item, ...), Live frame costs (Category, Group,
    Item, ...), memory (Component, ...), leaks (Subject, ...).
  - The control gallery.
- **The double-click time** is read from the OS (`OperatingSystemDoubleClickTime.ReadSecondsOr`), today only for
  `UiInputController.DoubleClickWindowFrames`.
- **Tests**: `Tests/UIEngine/DropdownTests.cs` and `ContextMenuTargetTests.cs` over `ControlTestHarness`, which has
  `Type(string)` (through `OnTextInput`) and stubs `StartTextInput`/`StopTextInput`.

## Decisions (confirmed)

### The search

1. **One search for all three.** A pure `TypeAheadSearch` in `Cadence/UIEngine/UI` (no element, no FNA):
   `Type(text, nowMilliseconds, itemCount, textOf, isSearchable, currentIndex)` returns the index to move to or -1;
   `Reset()`; `IsSearching` (the buffer isn't empty and hasn't timed out). Each user owns one instance -- the
   `DropdownController` (one list chain is open at a time), each `DropdownField`, each `ListView`.
2. **What is matched.** The item's text as shown (`FormattedText.Text`, so markup never matches), leading whitespace
   ignored, against the typed text as a prefix: case- and accent-insensitive in the current culture
   (`CompareInfo.IsPrefix` with `IgnoreCase | IgnoreNonSpace`), as Chromium does. Only items that can be moved to:
   an open list's choosable options (not headings, not disabled), as Up/Down.
3. **The rule** (Chromium's):
   - A single character, or a run of the same character ("bbb"), cycles: the next item after the current one starting
     with that character, wrapping.
   - Any other buffer ("gr") is a prefix, searched from the current item inclusive, so it stays where its first letter
     landed while it still matches, wrapping.
   - Nothing matches: nothing moves and the character stays in the buffer until the reset. No sound, no message.
   - With no current item, the search starts from the top.
   WPF's variant (a repeated letter first tries the longer prefix) was rejected: "a", "a" in Aardvark, Apple, Axe stays
   on Aardvark for the second press, which reads as the key not working.
4. **Reset** after **twice the OS double-click time** without a character (WPF's rule; 1 s at Windows' default; the
   0.3 s fallback doubled where it can't be read), measured in real milliseconds (`Environment.TickCount64` at the
   call; tests pass their own), since the OS setting is a time and the UI's update rate isn't one the player feels.
   Each user also resets its search when what it searches changes -- see decisions 10, 13 and 17.
5. **Space** is a search character only while a search is under way (`IsSearching`), so "Fire Bolt" can be typed
   through; otherwise Space keeps its meaning (opening a closed field, nothing in an open list or a `ListView`).
6. **No Backspace.** Chromium has none; WPF's moves nothing. Waiting a second does the same job.
7. **Nothing is shown** of what was typed.

### Typed text

8. **Characters, not keys.** The search reads typed text from `TextInputEXT`, so the keyboard layout, Shift and
   accented letters are the OS's to resolve. Mapping `Keys.A`-`Keys.Z` was rejected: wrong on non-QWERTY layouts and
   blind to anything outside A-Z.
9. **"Something takes typed text" is one rule.** `Element.TakesTypedText` (virtual, false by default): a `TextBox`
   (true, as today), an enabled `DropdownField` (decision 15) and an enabled `ListView` with rows. The controller's
   `IsTakingTypedText` is the focused element's answer, or an open type-ahead list (decision 10). It replaces
   `SetFocus`'s `TextBox` edge test: text input is started and stopped when it changes, checked once per update (focus
   and lists both change it). An IME may show its candidate window over a focused field or list; accepted (Windows'
   own controls have the same).
10. **Typed text goes to an open list before the focused element.** While a list not owned by a `TextBox` is open,
    `RouteTextInputToFocusedElement` hands what was typed to `DropdownController` instead -- including a context menu
    over a focused text box (Cut/Copy/Paste): as in Windows, typing goes to the menu, not into the box under it.
    Otherwise it goes to the focused element's `HandleTextInput`, as a `TextBox` gets it today.
11. **Typing never reaches a game hotkey while something takes it.** `IUiInputHandler.HandleKeys`'s
    `isTextBoxFocused` becomes `isTakingTypedText`, so every handler that holds printable keys back for a text box
    holds them back for a focused field or list and an open list too; a `firesWhileTyping` hotkey (F12, the Workshop's
    shell commands) still fires. A rename across the hook, its implementations and tests. In the game this matters
    only in Admin Mode's Edit mode (the one place a `DropdownField` is focused), which holds the game paused.

### The open list

12. **Which lists, and highlight only.** Every open list except one owned by a `TextBox` (`SearchableChoiceField`);
    the search acts on the deepest open menu, as the navigation keys do. A match highlights the option and scrolls it
    into view (`Dropdown.HighlightOption`, what `MoveHighlight` already does); Enter chooses, Right opens a submenu.
    Win32's access-key rule (a unique letter chooses) is rejected: an option running because a letter was typed is the
    unexpected action the design principles rule out.
13. **Reset** when the list opens or closes, when a submenu opens or closes (the search belongs to the deepest menu),
    and when Up/Down/Home/End move the highlight. The pointer moving the highlight doesn't reset it; the next character
    searches from wherever the highlight is.

### The closed field

14. **A match is chosen, as Up/Down choose.** Typed into a focused, closed `DropdownField`, a match becomes the value
    at once (`Choose`, `SelectionChanged`), as WPF, Win32 and Chromium do and as the field's own Up/Down already do.
    The APG's alternative (typing opens the list) was rejected: the closed field's keys would then mean two different
    things, Up/Down choosing and letters opening. Each change is committed where `FieldRow` commits it: typing "gr"
    makes at most as many edits (Workshop undo steps) as the value changed, the same as pressing Down twice.
15. **Which fields.** `DropdownField` only. A `MultiChoiceField` holds several choices, so a letter has no one choice
    to move to (and its TODO bullet about Down stays open); a `ListFilterButton` is a button; a `SearchableChoiceField`
    is typed into.
16. **The field and its list keep separate searches.** Typing while the field's list is open searches the list
    (decision 10); the field's own search resets when its list opens, when Up/Down choose, and when it loses focus.
    Space while the field's search is under way is a search character, not "open" (decision 5).

### The list view

17. **A match is selected**, as Up/Down select (`Select`: scrolled into view, `SelectionChanged`, never `RowActivated`
    or `RowClicked`). Searched in the order shown (the sort), from the selected row. Reset when the rows, the columns or
    the sort change, when a navigation key moves the selection, and when the list loses focus.
18. **Which column is the owner's**: `ListView.TypeAheadColumnIndex`, the first column by default (Win32's item text;
    WPF's `TextPath` and AppKit's delegate make it the owner's for the same reason). Every list above reads well by its
    first column except the Debug tab's frame costs, whose first is Category: it searches Item. Matching the sort
    column was rejected: a list sorted by a number column would be searched by digits.

## Phases

### Phase 1 -- The search

- `TypeAheadSearch` (decisions 1-7) with `Tests/UIEngine/TypeAheadSearchTests.cs`: first letter from the top and after
  the current item; a repeated letter cycles and wraps; "gr" stays on Green, then moves when it stops matching; case,
  accents, leading spaces and markup ignored; unsearchable items skipped; no match keeps the position and the buffer;
  reset after the timeout and not before; Space inside a search and alone.
- `OperatingSystemDoubleClickTime` gains the reset's reading (twice its value, in milliseconds).

Check: tests only (nothing is wired yet).

### Phase 2 -- Typed text, and the open list

- `Element.TakesTypedText` (`TextBox` true); `UiInputController.IsTakingTypedText`; text input started and stopped by
  it (decision 9); typed text to `DropdownController.HandleTypedText` while a type-ahead list is open (decision 10);
  `isTakingTypedText` passed to handlers (decision 11) -- `IUiInputHandler`, `KeyPressInputHandler`,
  `HotbarKeyInputHandler`, `AdminModeInputHandler`, the Workshop's handlers and `InputHookImplementationTests`.
- `Dropdown.HighlightOption(int)`; `DropdownController.HandleTypedText` on the deepest menu, refused for a `TextBox`
  owner, and its resets (decision 13).
- Harness tests in `DropdownTests`: typing in an open field's list highlights and Enter chooses; a submenu searches its
  own options; a `SearchableChoiceField` is unchanged; a `KeyPressInputHandler` for a letter doesn't fire while a list
  is open and does once it closes; typed text doesn't reach a focused text box under its context menu; text input is
  started while a list is open and stopped when it closes.

Check in the Workshop and the game:
- Workshop Items tab: open an enum field's list (Rarity) and type a value's first letter -- it is highlighted; type it
  again -- the next value with that letter; Enter chooses it.
- A filter button's menu: type two letters quickly ("ra"), then wait a second and type one -- the search starts fresh.
- Game, Admin Mode, map right-click: open "Spawn here >" and type letters -- the submenu's highlight moves, the root's
  doesn't, nothing is spawned until Enter.
- Game: with a list open, press I, U, Y -- no window opens and no hotbar or sidebar slot fires; close the list and they
  work again.
- A text box's right-click menu: type C -- Copy is highlighted and nothing is typed into the box.
- A Searchable field (a spell reference in the Workshop) still narrows as you type.

### Phase 3 -- The closed field

- `DropdownField.TakesTypedText`, `HandleTextInput` (decision 14), Space while searching (decision 16) and its resets.
- Tests in `DropdownTests`: typing a letter into a focused, closed field chooses the match and raises
  `SelectionChanged` once per change; a repeated letter cycles; Space mid-search doesn't open the list, alone it does;
  a `MultiChoiceField` takes no typed text; typing into the open list doesn't change the field's value until Enter.

Check in the Workshop and the game:
- Workshop Items tab: click a Rarity field (closed), type a value's first letter -- the value changes without opening;
  Undo steps back one change at a time.
- Tab onto a field and type: the same, with the field still focused; Tab on and keep typing in the next field.
- Game, Admin Mode, inspector Edit mode: focus an enum field and type -- the value changes; I and the hotbar keys do
  nothing while it has focus, and work again once you click the map.
- The Debug tab's dropdowns (`DebugLiveSection`) and the Sprites tab's take typing the same way.

### Phase 4 -- The list view

- `ListView.TakesTypedText`, `HandleTextInput` (decision 17), `TypeAheadColumnIndex` (decision 18) and its resets; the
  Debug tab's frame-cost list sets Item.
- Tests in `ListViewAndModalDialogTests`: typing selects the first matching row in display
  order and raises `SelectionChanged`, never `RowActivated`; a re-sort resets the search and searches the new order;
  `TypeAheadColumnIndex` picks the column; an empty list takes no typed text.

Check in the Workshop:
- Sprites tab: click the entries list and type a sprite's name -- it is selected and scrolled to; type its first letter
  again -- the next sprite with that letter.
- Error List: type the start of a message -- it is selected, and the record is not opened until a click or Enter.
- Debug tab, Live frame costs: type a system's name -- the row with that Item is selected.
- Sort a list by another column, type a letter -- the search follows the new order.
- With a list focused, Ctrl+S, F5 and the tabs' own hotkeys still work.

### Phase 5 -- Notes and TODO

- IMPLEMENTATION-NOTES: a "Type-ahead" section (decisions 1-11, and what each control does with a match: highlight,
  choose, select); "Context menu" and "Keys for lists and the Workshop browser" point to it.
- CLAUDE.md: the UIEngine bullet -- typed characters search the deepest open menu, a focused closed `DropdownField`
  and a `ListView`; `Element.TakesTypedText`; the hook's `isTakingTypedText`.
- TODO.md: remove "Dropdown type-ahead while open"; in "UIEngine controls", drop the `DropdownField` bullet and
  "type-ahead" from the `ListView` bullet.

## Not part of this

- Type-ahead in the Workshop's record browsers (Items, Actions, Auras, Map): they draw their own rows and have a
  search box beside them. The Sprites tab's entries are a `ListView`, so Phase 4 covers them.
- Type-ahead on a closed `MultiChoiceField`.
- Access keys (Alt+letter, underlined) on buttons or menu options.
- Showing what was typed.
- Space choosing the highlighted option in an open list.
