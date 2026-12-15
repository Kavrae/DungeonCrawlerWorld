# Multi-select in lists and the Workshop

Plans the TODO item "Multi-select in lists and the Workshop" (Engine, High):
- **One selection model in UIEngine** (`ListSelection<TItem>`): the selected items, the anchor and the focused item,
  moved by the standard gestures. It names no IDE or game concept, as `ListFilter` doesn't.
- **`ListView` opts in first**, then the Workshop's record browsers (`RecordBrowserTab`).
- **The Workshop acts on a selection:** Delete and Restore, Copy and Paste, then Publish, Save as Draft, Disable,
  Enable, TODO and Complete -- each one undo step for every selected record.

Written 2026-12-13 from a read of the code.

**Status:** confirmed 2026-12-13 (Decisions 1-11 as written, the five open questions answered yes). Decision 11's
controls are TODO items of their own: "ListEditor: select several rows", "MultiChoiceField: range and toggle gestures
in its list" and "Inventory, loot and shop grids: select several cells".

**Built:**
- Phase 1 built 2026-12-13, awaiting the Workshop check: `ListSelection<TItem>` and `SelectionMode`
  (`Cadence/UIEngine/UI/Selection`), `Element.InputModifiers` (Decision 3, revised), `ListView` on the model, the
  control gallery's list view `Multiple`; `ListSelectionTests`, `ListViewMultiSelectTests`. Checked 2026-12-14.
- Phase 2 built 2026-12-14, awaiting the Workshop check: `RecordBrowserTab` on a `ListSelection<TRecord>`
  (`SelectedRecords`, `HiddenSelectedCount`, `SelectRecords`, `CommandsFor(IReadOnlyList<TRecord>)`, `SelectsOneRecord`
  -- `ContentEditingTab` answers it from a waiting pick); the title's " -- 4 selected, 1 hidden"; `RecordRow.SetSelected`
  takes the focus apart from the selection -- the bar at the row's left marks the focused row, the fill the selected
  ones (in place of Decision 2's outline, so a single selection looks as it did); undo and redo of a step that changed
  several records of the open tab's table select them all (`IContentTableView.ShowRecords`). A step whose tab must be
  opened by the navigator still selects its origin only. Tests in `RecordBrowserKeysTests` and `ItemsEditingTests`.
  From the check: while several are selected an editing tab offers Complete (bar and menu) and TODO... (menu) for
  every selected record, one step and one note, and Compare disabled; undoing a mark step selects its records.
- Phase 3 and Phase 5 built 2026-12-14 (asked for together at the Phase 2 check), awaiting the Workshop check: with several
  selected, every command acts on all of them or is disabled -- Publish and Save as Draft (one checked save over the
  set's keys), Revert All, Disable (no replacement: Cascade or No Replacement, the dependents counted outside the set,
  `PlanDisable(table, ids)`), Enable, Duplicate (the copies selected), Delete (dependents outside the set,
  `DeleteRefusals`) and Restore (`RestoreRefusal(table, count)`, the limit counted after the set), each one step and
  refused as a whole naming which (`ContentRefusal`, `RefusalsText`). A record's command the set has none of the same
  label for is shown disabled (`RecordBrowserTab.ForSet`): Compare, the Sheets tab's Open Location (Copy Location copies
  every path). Labels keep their words, counts in the tooltips, in place of Decision 5's "Delete 4". Tests in
  `SetEditingTests`.
- Phase 4 built 2026-12-15, awaiting the Workshop check: `IClipboard` (UIEngine: `SystemClipboard` over SDL, which
  `TextBox`, `ListView` and the Sheets tab use; `MemoryClipboard` for tests; a browser's `Clipboard`),
  `ContentEditingTable.CopyText`, `ContentWorkspace.Paste`, Copy (Ctrl+C) and Paste (Ctrl+V) in the editing tabs' bar
  and row menu after Duplicate (`RecordCommand.KeyModifiers`). Paste stays enabled, the clipboard read only when it
  runs, so its state is never stale; it needs a record selected, as every command does. Tests in
  `CopyPasteEditingTests`; a pasted line failing its checks is made as Duplicate makes one, untested on its own.

## What the code says today

### 1. Already in place

- **`ListView` selects one row** (`SelectedRow`, `Select`, `SelectionChanged`, `RowActivated`).
  - Its keys are `ListKeyNavigation.TryMove` over the rows in display order, and type-ahead selects the row found.
  - Ctrl+C puts the selected row on the clipboard, tab-separated (`ListView.ClipboardTextOf`).
  - Used by the bottom panel's Error List, the Debug tab's reports and live views, and the control gallery.
- **The record browsers are not `ListView`s.**
  - Each row is a `RecordRow` window in `RecordBrowserTab._listWindow`, selected by its `Clicked`.
  - `_selectedRecord` drives everything: the preview, the details, the inspector, Used By/Uses, the titles and the
    command bar (`Select`).
  - Keys come through `OnBrowserKeyPressed`: Insert is New, a command's `RecordCommand.Key` runs it (Delete), and
    `TryMoveSelection` moves over the listed rows through `ListKeyNavigation`.
  - A selected record the filters hide is pinned above the list with a 📌 (`_pinnedRecord`).
- **Commands are per record.** `CommandsFor(record)` and `MenuOnlyCommandsFor(record)` build the command bar and the
  row menu; `ContentEditingTab` decides each one's enabled state from the workspace's refusals
  (`DeleteRefusal`, `DisableRefusal`, `EnableRefusal`, `RestoreRefusal`, `NewRefusal`).
- **A step can hold many changes.** `ContentEditStep` holds a list of `ContentEditChange`s across tables; Undo and
  Redo put each back. `RecordCreations`, cascade disable and the grid check's marks already record several records
  as one step.
- **Saving takes a set.** `ContentWorkspace.Save(only, publishes)` takes a set of `ContentRecordKey`s, and the save
  checks (`IContentSaveCheck`) are asked for whatever a save would write.
- **Several new records in one step:** `ContentEditingTable.CreateNew(jsons, description)`, used by the Sheets tab's
  New. It skips a line that doesn't decode.
- **Duplicate** copies a record's line under a new Guid and an unused " copy" name, dropping `off` and `rep`.
- **The modifiers held** are one call: `KeyboardState.HeldModifiers()` (`KeyModifiers`).
- **A table file starts with a header line** naming its table (`{"fmt":1,"table":"Auras","ver":{...}}`).

### 2. What is missing

| Found | Consequence |
|---|---|
| A click (`Element.Clicked`) carries no modifiers, and elements read the keyboard themselves | Ctrl+click and Shift+click need the modifiers held at the press, from one place (Decision 3) |
| `ListKeyNavigation` moves one selected index | Shift and Ctrl with the keys need the anchor and the focus (Decision 2) |
| The browser keeps one `_selectedRecord`, used as both "what is shown" and "what commands act on" | The two split: the focused record is shown, the selection is acted on (Decision 5) |
| Every refusal is asked of one record, and a record's dependents count even when they are deleted with it | Refusals for a set count only what is outside it (Decision 7) |
| `ContentWorkspace.Delete` records one step per record | A set's deletion is one step (Phase 3) |
| No clipboard reading outside `TextBox` | Paste reads it through one seam a test can replace (Phase 4) |
| `CreateNew` drops a line that doesn't decode | Decision 9 says what Paste does with one |

## Decisions

### Decision 1: one model, `ListSelection<TItem>`, and controls opt in

- `ListSelection<TItem>` (UIEngine, `Cadence/UIEngine/UI/Selection`) holds:
  - the selected items (a set, read in the owner's display order);
  - the **anchor**: the last item clicked without Shift, where a range starts;
  - the **focused** item: the one the last gesture landed on, which keys move from;
  - `SelectionChanged`, raised once per gesture, never per item.
- It doesn't hold the list. Each gesture is given the items in display order, so filters, search and sorting never
  leave it out of date. An item that leaves the list stays selected (Decision 6).
- `SelectionMode` on the control: `Single` (the default, today's behaviour, every gesture selects one item) or
  `Multiple`. A control that never opts in changes nothing.
- `ListView` keeps `SelectedRow`, meaning the focused row, so its current users need no change. It adds `SelectedRows`
  and `SelectionMode`.

### Decision 2: the gestures

As Windows Explorer and the WPF and WinForms list controls do them:

| Gesture | Effect |
|---|---|
| Click | Select only that item; it becomes the anchor and the focus |
| Ctrl+click | Toggle that item, keeping the rest; it becomes the anchor and the focus |
| Shift+click | Select the range from the anchor to it, replacing the selection; the anchor stays |
| Ctrl+Shift+click | Add the range from the anchor to it; the anchor stays |
| Up/Down/Page Up/Page Down/Home/End | Move as today (`ListKeyNavigation`), selecting only the item reached |
| Shift + those keys | Select the range from the anchor to the item reached |
| Ctrl + those keys | Move the focus only; the selection stays |
| Ctrl+Space | Toggle the focused item |
| Ctrl+A | Select every listed item; anchor and focus stay |
| Escape | Select only the focused item; with one selected, nothing (it goes on to the parent, as today) |
| Right-click | On a selected item, keep the selection; on any other item, select only it. Then open the menu |
| Type-ahead | Select only the item found, as a plain click does |

- The focus is drawn as a thin outline on its row, distinct from the selected fill, only while the selection holds
  more than one item. Otherwise it looks as it does today.
- **No rectangle selection** (dragging over empty space). The browser's rows fill its list, so there is little empty
  space to start one from, and a press-drag on a row is kept for "Drag-and-drop reorder" (Medium). Most list
  controls don't offer it either.
- `ListKeyNavigation.TryMove` stays the rule for where a key goes. The model asks it, then applies the modifiers.

### Decision 3: modifiers come with the press

- (Revised while building Phase 1: `PointerState` isn't reachable from a pooled control such as `ListView`.)
  `UiInputController` records the modifiers held when a press starts and hands them to the click at its release,
  `Element.HandleClick(position, modifiers)`; each key press carries the modifiers held with it,
  `Element.HandleKeyPress(key, modifiers)`. Both set `Element.InputModifiers`, which `OnContentClickAction`,
  `OnKeyPressAction` and a `Clicked` handler read -- what was held at the press, not at release, and no element reads
  the keyboard for it.
- A test drives both through a real `UiInputController` (`ControlTestHarness.Click(position, heldKeys)`).

### Decision 4: `ListView` with several rows

- Ctrl+C copies every selected row, one line each, in display order.
- Enter and a double-click still activate the focused row (`RowActivated`).
- The other controls the TODO names (`ListEditor`, `MultiChoiceField`'s list, the game's inventory grids) are left
  for later (Decision 11).

### Decision 5: the browser shows the focused record and acts on the selection

- The inspector, preview, details, Used By and Uses show the **focused** record. Editing in the inspector edits only
  that one; setting a field on all of them is "Workshop bulk editing" (Medium).
- The browser's title says how many are selected when there is more than one: "Items (2,315) -- 4 selected".
- **The command bar and the row menu act on the selection** when it holds more than one record. Each tab offers
  commands for a set through a new `CommandsFor(IReadOnlyList<TRecord>)`. Its default offers nothing, so a tab
  without it keeps single-record behaviour, and its row menu then acts on the focused record only.
- A command for a set says how many in its label and tooltip ("Delete 4", "Publish 4").
- **Pick mode stays single** (a reference field's Select...): while a pick waits, the browser's selection mode is
  `Single`.

### Decision 6: a selected record the list hides

- It stays selected and counted; the title says how many are hidden: "4 selected, 1 hidden".
- Only the focused record is pinned above the list when hidden, as today. Pinning every hidden one would push the
  list down by an unbounded number of rows.
- A command acts on every selected record, listed or not, and its tooltip says when some are hidden ("Delete 4 --
  1 isn't in the filtered list").
- Ctrl+A selects the listed records only. Escape keeps only the focused one, hidden or not.

### Decision 7: refusals for a set are asked of the set

- A command on a set is **refused as a whole** when any record refuses it. The tooltip and the status line name
  each one and why, up to five, then "and N more".
- What is being acted on together doesn't block itself:
  - Delete counts only dependents **outside** the selection. Deleting a spell and every scroll that casts it is
    allowed; deleting the spell alone is not.
  - The same holds for a sheet and every sprite that draws from it.
  - A table's limit is counted after the whole set: enabling or pasting 3 records into a table 2 short of its
    limit is refused.
- `ContentWorkspace` takes this as its own rule: `DeleteRefusal(table, ids)` and the like, returning each record's
  refusal. The tabs never work it out.

### Decision 8: Copy and Paste carry a table excerpt

- **Ctrl+C** in a browser puts a table excerpt on the clipboard: the table's header line, then the selected records'
  lines as held (edits included), in file order. Pasted into a `.jsonl` file or a text editor, it reads as the
  format does.
- **Ctrl+V** in a browser pastes as new records, one step ("Paste 3 items"):
  - each gets a new Guid and an unused " copy" name, with `off` and `rep` dropped, as Duplicate does;
  - references keep pointing where they pointed. A pasted scroll still casts the original spell, not a pasted copy
    of it -- as Duplicate does;
  - the pasted records become the selection, the first one focused.
- **Which table:**
  - With a header, the header must name this tab's table, or the paste is refused ("These are Auras records: paste
    them in the Auras tab").
  - Without one, each line must decode through this table's codec.
- A tab that offers no copies (`OffersDuplicate` false, the Sheets tab) offers neither Copy nor Paste.
- Copy and Paste are also on the row menu and the command bar's set commands, with their keys shown.
- Ctrl+C and Ctrl+V go to a focused text box first, as every key does. The browser takes them only while the browser
  (its list, not its search box) has focus.

### Decision 9: a pasted line that fails

- A line that **decodes but fails its checks** (a missing reference, a rule of `ContentChecks`) is pasted. It becomes a
  record with its problems, which Ctrl+S keeps in Drafts, as an edited record is.
- A line that **doesn't decode** (not JSON, an unknown key, a field of the wrong type) refuses the whole paste,
  naming its line and why. The TODO asked for it to be pasted as a draft with its problem. But a record that never
  decoded has no last good definition, which every tab's preview and inspector need. Holding one is a larger change,
  left out of this plan.

### Decision 10: undo selects what the step changed

- Undoing or redoing a step that changed several records of one table selects all of them in that tab, focusing the
  step's origin record. Today it selects the origin only (`TabNavigator`).
- A step across tables (a cascade disable) selects only its origin, as today.

### Decision 11: not in this plan

- `ListEditor`, `MultiChoiceField`'s list, and the game's inventory, loot and shop grids. Each opts in when a use asks
  for it: dropping or selling several inventory cells is a game rule to decide with the drop rule (`ItemDrops`), not
  a list feature.
- Setting a field on every selected record ("Workshop bulk editing").
- Rectangle selection (Decision 2) and dragging a selection ("Drag-and-drop reorder").
- Pasting a line that doesn't decode as a draft (Decision 9).
- Selecting across tabs.

## Phases

Each phase ends with a check in the Workshop before the next one starts.

### Phase 1: the model and `ListView`

1. Add `ListSelection<TItem>` and `SelectionMode` (`Cadence/UIEngine/UI/Selection`):
   - `Click(item, modifiers, displayOrder)`, `MoveByKey(key, modifiers, displayOrder, rowsPerPage)`, `SelectAll`,
     `ToggleFocused`, `CollapseToFocused`, `Replace(items, focused)`;
   - `IsSelected`, `Count`, `Focused`, `Anchor`, `SelectedInOrder(displayOrder)`;
   - `SelectionChanged`, once per gesture.
2. Add `Element.InputModifiers`, set by `UiInputController` with each click (the modifiers held at its press) and key press.
3. `ListView` on the model:
   - `SelectionMode` (default `Single`), `SelectedRows`, `SelectedRow` as the focused row;
   - the selected fill on every selected row, and the focus outline while more than one is selected;
   - Ctrl+C copies every selected row.
4. The control gallery's list view switches to `Multiple`, so the gestures can be tried outside the Workshop.
5. Tests (`Tests/UIEngine`):
   - every row of Decision 2's table, through the model;
   - the same gestures through a real `UiInputController` on a `ListView`;
   - a `Single` list behaves as today, every existing `ListView` test unchanged;
   - one `SelectionChanged` per gesture;
   - an item filtered out stays selected.

**Check (Workshop, Control gallery tab):**
- Shift+click then Ctrl+click in the list view: exactly the expected rows are selected.
- Shift+Down extends the selection; Ctrl+Down moves the outline only; Ctrl+Space toggles the outlined row.
- Ctrl+A, then Escape, leaves only the focused row selected.
- Ctrl+C, then paste into a text editor: one line per selected row.
- The Error List still selects one row at a time.

### Phase 2: the browsers select several records

1. `RecordBrowserTab` holds a `ListSelection<TRecord>` in place of `_selectedRecord`:
   - row clicks, the keys and type-ahead go through it, with the modifiers from `Element.InputModifiers`;
   - `SelectedRecord` (the focused one) still drives the preview, details, inspector and Used By/Uses;
   - `RecordRow` draws selected and focused;
   - the title says how many are selected, and how many are hidden (Decision 6);
   - the pinned row is the focused record, when hidden;
   - pick mode forces `Single`.
2. Add `CommandsFor(IReadOnlyList<TRecord>)` (default none) and build the command bar and row menu from it while
   more than one record is selected; a right-click on a selected row keeps the selection.
3. Undo and Redo of a multi-record step select its records (Decision 10).
4. Tests (`Workshop.Tests/Browsing`):
   - the gestures over a browser's rows, through a real `UiInputController`;
   - a filter hiding a selected record keeps it and counts it hidden;
   - the inspector follows the focus;
   - a tab with no set commands shows none while several are selected.

**Check (Workshop):**
- In Items, Shift+click then Ctrl+click: the rows are as expected, the title reads "N selected".
- Type in the search so one selected item hides: the title says 1 hidden, and the focused one is pinned if it hides.
- Shift+Down and Ctrl+Down move as in the gallery; the inspector shows the outlined record.
- From a reference field's Select..., Ctrl+click selects only one record.

### Phase 3: Delete and Restore several

1. `ContentWorkspace.DeleteRefusals(table, ids)` and `Delete(table, ids)`:
   - dependents counted outside the set (Decision 7);
   - one step ("Delete 5 items"), every record's removal in it.
2. `RestoreRefusal` and `Restore` for a set, counting the table's limit after the whole set.
3. `ContentEditingTab` offers Delete (with the Delete key) and Restore for a set, each enabled only when the whole
   set allows it.
4. Tests (`Workshop.Tests/Editing`):
   - five drafts deleted in one step, undone in one;
   - a spell with every scroll that casts it deletes together; the spell alone is refused, naming a scroll;
   - a sheet with every sprite on it deletes together;
   - restoring past a table's limit is refused as a whole.

**Check (Workshop):**
- Delete five drafts with the Delete key: one step; Ctrl+Z brings back all five, selected.
- Select a published record something names, with others: Delete is disabled and its tooltip names the record and
  what names it.
- Select an aura and every item granting it, and Delete: allowed.

### Phase 4: Copy and Paste

1. A clipboard seam (`IClipboard`, UIEngine, over SDL's), shared with `TextBox`'s, which a test replaces.
2. `ContentEditingTable.CopyText(ids)`: the header line, then each record's held line in file order.
3. `ContentWorkspace.Paste(table, text, out made)`:
   - header or codec check (Decision 8);
   - new Guids and " copy" names;
   - refused as a whole for a line that doesn't decode, and at the table's limit;
   - one step.
4. Ctrl+C and Ctrl+V in the browser; Copy and Paste on the row menu and command bar; none in a tab that offers no
   copies.
5. Tests:
   - copy three actions and paste: three new records with new Guids and names, in one step;
   - the pasted text read back as a table excerpt;
   - an Auras excerpt pasted in Items is refused;
   - a line without a header that decodes is pasted, one that doesn't is refused naming its line;
   - a pasted line failing its checks is a record with its problems, saved to Drafts.

**Check (Workshop):**
- Copy three actions, paste: three new drafts, selected; Publish puts them in master.
- Paste the clipboard into a text editor: a header line and three record lines.
- Paste it in the Items tab: refused, naming the Actions tab.
- Ctrl+V inside the inspector's text field pastes text there, not records.

### Phase 5: the other commands for a set

1. **Publish and Save as Draft** for a set, through `ContentEditing`'s checked saves with the set's keys, so the save
   checks (the sheet grid check) ask once for all of them.
2. **Disable** for a set:
   - at once when nothing outside the set names any of it;
   - otherwise one dialog listing what names each, offering Confirm With Cascade (where the table offers it) or
     Cancel;
   - no replacement choice for a set: a replacement is chosen per record.
3. **Enable** for a set, counting the table's limit after the whole set.
4. **TODO...** for a set: one note dialog, the note added to every record's mark, one step. **Complete** for a set
   clears every mark, one step. (This ends `PLAN-workshop-todo-marks.md` Decision 6's "Marking several records at
   once".)
5. Tests for each: one step, undone in one; refused as a whole, naming which; the save check asks once.

**Check (Workshop):**
- Select four changed items and Publish: one save, a status line counting them.
- Change a sheet's grid, select it with another sheet and Publish: the grid question asks once.
- Disable three published auras, one of which an item names: the dialog lists the item; Cascade disables all four
  as one step.
- Mark three sprites TODO with one note; each row shows the marker; Complete clears all three.

## Confirmed answers (2026-12-13)

1. No rectangle selection (Decision 2).
2. Dependents inside the selection don't block it (Decision 7).
3. A pasted line that doesn't decode refuses the paste (Decision 9).
4. Only the focused hidden record is pinned (Decision 6).
5. Pasted references keep pointing at the originals (Decision 8).
