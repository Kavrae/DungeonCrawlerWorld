# Selecting several rows of an editable list (2026-12-26)

Replaced TODO.md "ListEditor: select several rows". It covers `ListEditor` and the Workshop
inspector's lists of objects (effect entries), which `ContentInspector` draws itself.

- **A row is selected by a handle at its start** (`RowSelectionHandle`). A click on its content still goes to its fields, and one on an
  inspector heading still opens or closes it.
- **Every selected row shows by its handle, filled with the accent, and an inspector heading turns violet as well**
  (`WindowPalette.SelectedRowHandleColor`, `SelectedRowHeadingColor`). `HighlightColor` can't mark a heading: in the Workshop it is almost
  the navy headings are filled with. The row keys move from has a light outline on its handle (`WorkshopPaletteTests`).
- **One model for both** (`EditableRowSelection`, UIEngine `UI/Selection`): `ListSelection`'s gestures and keys over row indexes, with two
  changes. Delete removes the selected rows, and Ctrl+Up/Down move them instead of moving only the focus. Both are taken even with
  nothing selected, so a second Delete never reaches the record browser and deletes the record.
- **A selected row's buttons act on every selected row, any other row's on itself alone.** The tooltip counts the rows when there are
  several (`EditableRowButtons`).
- **Rows move as a block** (`ListRowMoves`): they keep their order and gaps, and when one has no room none moves.
- **One gesture is one change**: one `RemoveRequested`/`MoveRequested` from a `ListEditor`, one `ContentInspectorEdit`, so one undo step.
- **The selection follows only an edit made through it.** Rows are indexes, so a list changed any other way (undo, a revert, a `SetRows`
  nobody asked for) selects nothing: other rows may stand at the same places. In the inspector, one list has a selection at a time, and
  an element "Changes only" hides is never selected.
- **Focus.** A `ListEditor` is a tab stop and holds the focus itself. The inspector isn't a control, so its handles take the focus, and a
  rebuild hands it to the focused element's new handle, or to the inspector window when there is none.
- **Not covered:** lists of plain values (they have no move or remove buttons either) and a sprite's cells, which are picked from drawn
  tiles (`SpriteCellPicker`). Copying and pasting entries is left to TODO.md "Workshop bulk editing".
- Tests: `ListEditorSelectionTests`, and the selection cases in `ContentInspectorTests`.
