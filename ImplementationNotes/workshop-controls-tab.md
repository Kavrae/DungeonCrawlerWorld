# The Workshop Controls tab (2026-11-17)

`ControlGalleryTab` (`Cadence/Workshop`) holds one of each UIEngine control, each wired to the status line, for trying a
control before an editor uses it. A control added to UIEngine gets a row here.

- **Groups**, each opened by a `TextDivider` heading: Text entry (text boxes, numbers, colour, free-text choice), Choice
  (buttons, dropdowns, searchable and multi-choice, toggles, `ToggleList`, `RadioGroup`, `Slider`), Lists (`ListView`, `ListEditor`), Layout
  (`SplitPane`, a tiled row showing `ChildGap`/`ChildCrossAlignment`/`FillsRemaining`, a line `TextDivider`, `Folder`,
  `FieldSectionHeader`, `FieldRow`s), Feedback (a hover `TooltipText`, the context menu with headings, a disabled row, a
  checkbox row and a submenu, `FractionBarElement` with -/+ buttons, `ModalDialog`), Filtering (`ListFilterButton` over a
  basket of fruit with `ListFilterChips` under it, `GridControl`).
- **Look**: the panel is `WindowPalette.PanelBackgroundColor`, as an editor's inspector is, because `FieldRow` and
  `FieldSectionHeader` draw their labels in `ControlLabelTextColor` (white), which vanished on the old light panel;
  captions are that colour too, and an editable control is `EditableControlBackground` under `BodyTextColor`, as
  `FieldRow` creates its own. A `TextWindow`'s default content colour is the dark panel's, so a text box created without
  one draws black text on near-black.
- **Sizes**: one row is `FieldRow.RowHeight` and the caption column `FieldRow.LabelColumnWidth`, so the field rows line up
  with the captions; a taller control is a whole number of rows. A `Folder` opens downward over nothing: the rows under
  its icon are kept free for its entries.
- `Cadence/Tests/WorkshopTests/Shell/ControlGalleryTabTests` opens the tab through a real `UiInputController` and clicks a few rows.
- **Control fixes found here** (UIEngine, so every user has them):
  - A field's text starts `WindowChrome.ControlTextInset` (3) in from its content edge on both sides: `TextWindow`'s
    `LinePadding`, `DropdownField` and `MultiChoiceField`. The two choice fields hold no children, so they build with
    `CanContainChildren` false: a caller asking for a container no longer adds `ContentPadding` before their text.
  - A `Toggle`'s label is drawn from its left edge, never centred in the space after the checkbox (a `ToggleList`'s labels
    started wherever their width put them).
  - `ListView`: Ctrl+C, focused, copies the selected row, its cells joined by tabs (`ListView.ClipboardTextOf`).
  - `ListEditor`: the rows scroll in a host of their own and the add button sits below it, always shown; a text box
    focused in a row is submitted (`TextBox.Submit`, Enter's event) before a button's request is raised, so the rebuild
    never loses what was typed -- the owner keeps it from `TextSubmitted`.
  - `SplitPane`: a 1-pixel black line down the splitter's middle, so it reads as the edge to drag.
