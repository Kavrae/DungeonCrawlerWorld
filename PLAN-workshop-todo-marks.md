# Workshop: notes, TODO marks, and sheet grid changes marking the sprites they re-cut

Plans three things:
- **Notes**, new and general: a written note with its date, and a dialog to write one. The Workshop's TODO marks use
  them first; other Workshop areas, and possibly the game, will later.
- **TODO marks**: any record in an editing tab can be marked TODO from its row's menu, after a note dialog. Complete
  clears the mark.
- **Grid changes checked at Save and Publish**: a sheet whose grid changed since it was last saved re-cuts the cells
  of the sprites drawing from it. Save and Publish list those sprites and ask first; OK marks them TODO and goes on.

Written 2026-12-13 from a read of the code. It follows `WORKSHOP-SPRITE-TOOL-COMPLAINTS.md`, where Godot's "changing
a TileSet's grid shifts the tiles already placed" applies here as it stands.

**Status:** complete 2026-12-13 (confirmed, built and checked the same day).
- Decision 1 (a checked-in file) and Decision 2 (marks behave like edits) as written.
- Decision 3 revised: every hand mark opens a note dialog.
- Decision 5 revised: the grid check runs at Save and Publish, not per edit.

**Built:**
- Phase 1 (notes and marks) built and checked 2026-12-13.
- Phase 2 (the save check) built and checked 2026-12-13: `SheetGridChanges` (an `IContentSaveCheck`),
  `ContentEditing.SaveChecked`/`PublishAllChecked`/`PublishChecked`/`SaveAsDraftChecked`, and `WorkshopQuestionDialog`.
  The unchecked `Save`/`PublishAll`/`Publish`/`SaveAsDraft` stay, asking nothing, for tests and for OK itself.

## What the code says today

### 1. Already in place

- **Row markers and Show only choices read one rule.**
  - `ContentEditingTable.StateOf` gives a record its `ContentRecordState` flags.
  - `ContentRecordMarkers` draws one coloured symbol per flag, each with a tooltip.
  - `ContentRecordFilters` offers a Show only choice per flag.
- **Row menus and the command bar share commands.**
  - A tab's `CommandsFor` appear above the inspector and on the row's menu.
  - `MenuOnlyCommandsFor` appear only on the menu.
- **One undo log.**
  - It keeps only JSON per change (`ContentEditChange`: table name, id, before, after).
  - The workspace puts each change back through the table it names.
- **Dialogs with a body of their own.** `ModalDialog.Show` with `ModalDialogRequest.FillBody`.
- **A multi-line text box.** `TextBox` with `TextOptions.Multiline`: Shift+Enter is a new line, Enter submits.
- **Saves start in one place per gesture.**
  - The shell's Ctrl+S, Ctrl+Shift+S and its quit and Play prompts reach the game through `IWorkshopEditing.Save` and
    `Publish`.
  - A tab's per-record Publish and Save as Draft reach it through `ContentEditing`.
- **A cell past its sheet's edge is an error** (`SpriteRecordProblems.OutsideProblemOf`). A grid change that shrinks the
  grid under a cell already keeps that sprite out of master. The save check covers the cells that still fit but now
  cut different art, which nothing catches.

### 2. What is missing

| Found | Consequence |
|---|---|
| Nothing but content is held per record, and editor state may never go in a content file (CLAUDE.md: SpriteFormat) | Marks need a file of their own (Decision 1) |
| Saving answers at once with a status line | A save that asks first needs the shell to wait on the answer (Decision 5) |
| No dialog lists many records, or takes text | A text entry dialog (Phase 1) and a list body (Phase 2) |

## Decisions

### Decision 1: marks live in the repository, beside the content, not in it (confirmed)

- File: `DungeonCrawlerWorld/Content/Workshop/TodoMarks.jsonl` (`RepositoryPaths.TodoMarksPath`).
- One line per marked record: its table, Guid, and notes. Lines are in table then Guid order, so diffs stay small.
- Checked in, so marks are shared through git.
- Never copied to the game's output and never a content layer.
- A Workshop not running from a source tree, and tests without a path, hold marks in memory only.

### Decision 2: marking and completing are edits (confirmed)

- Mark and Complete are each one undo step. The log's change names the mark, not a record: table name
  `TODO:<table>`, the record's Guid, the mark's line before and after.
- Marks are written on Save (Ctrl+S) and on every Publish: everything held, as one file.
- An unsaved mark is an unsaved change: the quit prompt asks. Rows show no Unsaved marker for a mark: the marks are
  saved as one file, never one record at a time.
- The status line says "Saved the TODO marks." when a save wrote only marks, and an unreadable line of the file is
  listed in the Error List (source "TODO marks") and dropped at the next save.

### Decision 3: notes, and the note dialog (revised)

- **A note** (`WorkshopNote`, Cadence/Workshop) is its text and the day it was written.
  - It is general: TODO marks are its first holder.
  - It moves to Engine if the game comes to hold notes.
- **The note dialog** (`TextEntryDialog`, UIEngine):
  - It has a title, a line saying what the text is for, a multi-line text box, and Save and Cancel.
  - It knows nothing of notes or marks, so any tool can use it.
- **TODO... opens the dialog** (titled "Mark {name} as TODO", prompt "Notes (optional)"), two lines tall and growing
  with its text.
  - Save marks the record, adding the text as a note.
  - Save with the box empty (or only spaces) marks it with no note.
  - Cancel marks nothing.
- **A mark's tooltip** has the title "TODO", then each note on a line of its own, newest last, after its date in bold
  ("No notes." when it has none). Complete's tooltip is "Complete the TODO task :" over the same lines.
- **Marking a record already marked** isn't offered. The menu offers Complete there; adding a note to an existing mark
  waits for a later change.
- **An automatic mark** (Phase 2) adds its own note, written by the Workshop.

### Decision 4: where marks show and how they are cleared

- **Marker.**
  - It goes in the row's symbols (`ContentRecordState.Todo`, `ContentRecordMarker.Todo`), after errors and warnings,
    never in place of either.
  - Glyph "📌", in `BuildersPalette.TodoMarker` (`WorkshopColors.Success`, green -- the pinned row's 📌 is red, `BuildersPalette.PinnedMarker`); its tooltip has the title "TODO" over each note, date in bold.
- **Show only TODO** in the browser filter.
- **TODO...** is on the row's menu only (`MenuOnlyCommandsFor` in `ContentEditingTab`, so every editing tab has
  it), and only on an unmarked record.
- **Complete** is in the command bar and on the menu, only on a marked record, and clears the mark as one step.
- **Deleted and disabled records** keep their marks. A mark goes with its record once the record's deletion is
  published (a draft's: saved), outside the undo log, as the record goes.
- **Tabs covered:** every `ContentEditingTab`: Items, Actions, Auras, Terrain, Sprites and Sheets.

### Decision 5: grid changes are checked at Save and Publish (revised)

- **Which sheets.** A save looks at every sheet it would write whose grid -- cell size, margin or spacing -- differs from
  the sheet's saved line (its draft, else master's).
  - A sheet saved as a draft was checked by that save, so publishing it later doesn't ask again.
  - A grid changed and changed back asks nothing.
  - Editing several values one after another asks once, at the save.
- **Which sprites.** A held sprite is affected when any of its cells on the sheet cuts a different rectangle under the
  new grid than under the saved one. That includes a cell whose size changes while its origin stays put, and both
  parts of a wall.
- **No affected sprite:** the save goes ahead without asking.
- **The question**, one dialog for every sheet in the save:
  - Title: "Save grid changes?" (or "Publish grid changes?").
  - Message: "Changed grids re-cut the cells of 12 sprites: each draws different pixels from its sheet. OK marks them
    TODO and saves."
  - Body: a scrolling list, one row per sprite, with its name and which sheet's change catches it.
  - Buttons: OK (default) and Cancel.
- **OK**:
  1. records one step, "Mark 12 sprites TODO: sheet grids changed", each sprite getting a note such as
     "terrain.png's grid changed from 16 x 16 to 16 x 24 (margin 0 x 0, spacing 1 x 1)";
  2. then saves or publishes, as asked, the marks included.
- **Cancel** saves nothing. Edits and marks stay as they were.
- **Every save path asks:**
  - the shell's Save, Publish, the quit prompt's Save and Play's Publish and Play;
  - a tab's per-record Publish and Save as Draft.
  The shell's paths wait on the answer: `IWorkshopEditing.Save`/`Publish` return either a status or a question
  (`WorkshopSaveOutcome`, `WorkshopQuestion`). The shell shows the question (`WorkshopQuestionDialog`) and, on OK, runs
  its continuation -- the quit and Play prompts quit or play only once that save is done.

### Decision 6: not in this plan

- Editing or removing one note of a mark, and adding a note to a mark.
- A TODO list window gathering every mark across tabs. The Show only filter on each tab covers it.
- Marks on records the Workshop can't edit (mod records).
- Marking several records at once, which waits on multi-select.
- Other automatic marks: a sheet's PNG changing size on disk, users of a disabled record, a refused publish. Each is
  decided when it is built.

## Phases

### Phase 1: notes and marks

1. Add `WorkshopNote` (Cadence/Workshop/Notes) and `TextEntryDialog` (UIEngine).
2. Add `TodoMarks` (Cadence/Workshop/Editing):
   - the held marks by (table, Guid);
   - the JSON Lines file read and written, through a temporary file and a replace;
   - unsaved when the held marks differ from what was last read or written.
3. Add workspace operations:
   - `ContentWorkspace.Marks`, `Mark` and `Complete`, each one step;
   - Undo and Redo route `TODO:` changes to the marks;
   - Save writes the file;
   - `HasUnsavedChanges` counts marks;
   - a published deletion drops its record's mark;
   - `ContentSaving.TodoMarksPath`.
4. Show marks: `ContentRecordState.Todo` in `StateOf`, the marker with the notes as its tooltip, and Show only TODO.
5. Add the commands: TODO... (menu, through the dialog) and Complete (bar and menu) in `ContentEditingTab`.
6. Tests:
   - mark with a note, mark with none, complete;
   - undo and redo of each;
   - save writes the file and a new `TodoMarks` reads it back;
   - unsaved until saved;
   - a published deletion drops its mark;
   - the state flag, marker tooltip and filter.

**Check (Workshop):**
- Mark an item, an aura and a sprite from their row menus: the dialog opens.
- Save with a note, Save blank, and Cancel each do as Decision 3 says.
- Hover the marker: TODO and its notes.
- Show only TODO lists the marked records.
- Ctrl+S, quit and reopen: the marks are there, and `TodoMarks.jsonl` holds one line each.
- Complete one; Undo brings it back with its note.

### Phase 2: grid changes asked at Save and Publish

1. Add `WorkshopQuestion` and `WorkshopSaveOutcome` (Cadence/Workshop), and `WorkshopQuestionDialog` (a message over a
   scrolling list).
   - `IWorkshopEditing.Save`/`Publish` return an outcome.
   - The shell's Ctrl+S, Ctrl+Shift+S, quit and Play paths run through one helper that asks and then continues.
2. Add `ContentEditing` save checks (`IContentSaveCheck`). Save, PublishAll, Publish and SaveAsDraft ask them for the
   records the save would write, and return a question whose OK records the marks step and then saves.
3. Add `SheetGridChanges` (Builders/Sprites): the sheets in a save whose grid differs from their saved line, and the
   sprites each re-cuts, with the note for each.
4. Tests:
   - only re-cut cells count;
   - a sheet nothing draws from asks nothing;
   - a grid changed and changed back asks nothing;
   - a sheet saved as a draft doesn't ask again at publish;
   - OK records one step of marks and saves them with the sheet;
   - Cancel leaves the records, the marks and the log as they were.

**Check (Workshop):**
- Change Spacing X and Cell width of a sheet sprites draw from, then Ctrl+S. One dialog lists every affected sprite,
  scrolling past about ten.
- OK: the sheet saves, the sprites show TODO with the note.
- Change another grid and Cancel: nothing saves.
- Quit with the change unsaved, choose Save, then OK: the Workshop quits once saved.
- A tab's Publish on the sheet asks the same.
