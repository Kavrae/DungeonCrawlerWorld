# The Sprites tab

Landed read-only 2026-10-22; an editing tab since 2026-12-11
("Sprites as an editing tab"). The drawing pieces stay in
`Cadence/Workshop/Sprites`, engine-side, on SpriteFormat and UIEngine only; the tab is `Builders/Sprites`.

- **Layout.** Entries in a `ListView` (name, kind, cells; the worst problem's glyph), the sheet (`SpriteSheetView`: the
  selected entry's grid and cells marked, a wall's face gold and top cyan; the wheel zooms 1x-16x about the centre, a
  right-drag pans; a choice of sheet when an entry draws from several), and details (`SpriteEntrySummary`, the placement
  preview with a 1x1-3x3 footprint, the link preview). Both previews draw through the sprite effect, so a tint, turn or
  placement looks exactly as on the map.
- **Problems.** `SpriteEntryView.Problems`: what the game refuses at load (`SpriteManifestValidation`) is an Error, a cell
  that doesn't fit its part's span or a missing sheet a Warning. As an editing tab these are the record's own problems
  (`SpriteRecordProblems`), at its fields, in the Error List as every table's are.
- **Shared with the WinForms tool, not copied.** `SpriteLinkLayout` (was the tool's `LinkLayout`) and `SpriteEntryRules`
  (spans and misfits) moved into SpriteFormat. The WinForms tool itself was deleted
  2026-12-12, before the sheet's editing gestures moved to the tab.
- **Editing on the sheet (Phase 2).** Every gesture is a pure function in `SpritePartEdits` (engine-side, beside
  `SlotFiller`, which moved from the tool). Each takes the sprite and returns the sprite it makes, a description and
  the cell to select, or a refusal with its reason (`SpriteEditResult`). `SpritesTab.ApplyEdit` decodes the record as
  it stands, runs the edit, writes the result through the codec with the disabled envelope kept, and restores the
  record to that line as one undo step. A refusal goes to the status line and changes nothing.
  - **The sheet.** The whole image is a pointer drag. `Element.OnPointerDragStartedAction` gives the press position,
    and a pointer drag never also clicks. A press-and-release on a marked cell selects that cell. Anywhere else, with
    Shift held or after a drag, it places `SpritePartEdits.CellBetween` (a click: the toolbar's span from the cell,
    refused off the sheet; a drag: exactly the cells covered) into the selected part:
    - an options part gains an option, and the same picture twice is refused;
    - a linked part fills its selected slot, in the set's tint.

    An empty slot is selectable for this (`SpriteCellSelection.IsSlotIn`).
  - **Kind.** A property row above Linking, though no field holds it: the source offers it through `IContentInspectorSource.ChoiceFor` (`ContentInspectorChoice`: its label, choices, the one read from the object, and what choosing does), and the inspector builds it as a field row. Changing it reshapes the cells: options become one Cardinal set each, with the option in its default
    slot; a linked part's distinct pieces become options; a Cardinal set becomes a wall's top.
  - **The picker's own controls.** Each filled tile has a close button (X) at its top right: an option is removed, a slot emptied. The picked cell's heading has no Move or Delete (`ContentInspector.BuildElement`'s `offersMoveAndDelete`, false for a picked element), and nothing reorders cells until drag and drop does (TODO). There are no turn or mirror buttons: they only set the cell's own Turn and Flip fields.
- **Picking a sprite (Phase 3).** A reference row may carry several actions (`FieldEditorDescription.Actions`, a
  `FieldRowAction` each, `FieldRow.ActionRequested` with its index), so a sprite field on an item, action or terrain
  shows New... and then Select... (`IContentInspectorSource.SelectRecordOffer`, offered by `GameInspectorSource` for
  references to the Sprites table, and for a scroll's or wand's spell).
  - Select... raises `ContentInspector.SelectReferenceRequested`. The editing tab records the pick on
    `ContentEditing.PendingPick` (`ContentReferencePick`) and opens the referenced table's tab: on the record named, or
    as it was left (`TabNavigator.RequestOpenTab`).
  - While a pick waits for a table's record, that tab's command bar leads with Select and Cancel, on a row of their own
    (`RecordCommand.EndsRow`), so the mode shows. The rest of the tab
    works as always, so a sprite can be made or changed first. This is generic: any `ContentEditingTab` shows them.
  - Select is `ContentWorkspace.SelectReferenced`: one step whose origin is the record that asked, so one Ctrl+Z takes
    the reference back and leaves the sprite. It is refused, with its reason, on a deleted or disabled record
    (`SelectRefusal`), or when the record that asked is gone. Select then returns to that record with the field
    focused.
  - Cancel returns with nothing changed. Starting another pick replaces a waiting one.
  - **Sheet offsets.** A sheet's grid may start in from its top-left (`SpriteSheetRecord.OffsetX`/`OffsetY`, "ox"/"oy"),
    for art drawn off the sheet's own grid. Every column-to-pixel conversion goes through the record (`LeftOf`, `TopOf`,
    `ColumnsAcross`, `RowsDown`). "Player - Idle" is 16x16 cells from 8 pixels in.
  - **Integer choices.** An Integer field may list the only values an editor offers (`ContentField.IntegerChoices`): a
    dropdown written as the number. A cell's Turn is 0, 90, 180 or 270.
  - **The sheet pane is pooled.** The element pool hands the same `SpriteSheetWindow` out again when the tab reopens, for example after a publish replaces the session. Its rows were closed with it, so its `Build` override forgets every control it built; otherwise it kept references to closed rows and showed an empty pane.
  - **Quarter turns.** A quarter turn is refused for a cell that isn't square on its sheet. Copy to... offers only the
    turns the layout and the piece allow.
