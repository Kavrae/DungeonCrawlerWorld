# Workshop content editing (2026-11-14)

The Items tab edits, saves and disables; everything under it is built for
any table with a codec. Its users are the Items, Actions, Auras, Terrain, Sheets and Sprites tabs; Sheets and Sprites are the first tables
outside the game build.

- **Where it lives.** Engine (`Engine.Content`): `ContentField.Default`, `ContentTableLines` (a table file by Guid,
  every other line kept byte for byte, new lines at their Guid's place). UIEngine (`UIEngine.UI.Fields`): a row control
  per value kind behind `FieldEditorDescription`, which names no content type. `Cadence/Workshop/Editing`: the record as
  JSON (`EditableContentRecord`), schema validation, the generated `ContentInspector`, the undo log, the reference walk,
  `ContentTableFiles`, `ContentEditingTable<T>` (one table's documents), `ContentSaver` (routing and writing a save) and
  `ContentReplacements` (following a disabled record to what replaces it). The game's Workshop (`Builders/Editing`):
  `ContentWorkspace` (the model: the session, the log, the tables, what may be done to a record and doing it, the
  rebuild), `ContentEditing` (the side the tabs and the shell talk to: status text, the open tab's typed text, undo
  navigation, the session swap), `ContentEditingTab<T, TPreview>` (the tab) and `SessionContentTables` (each table a
  record can name, read from the session -- the one place a table name meets its catalog).
- **The table and the saver know no game** (2026-12-26). A table asks its workspace
  only for what `IContentEditingWorkspace` holds, and the saver gets a `ContentSaveSource` (where the files are, master
  as read, the trial build); `ContentSaving` adds the game's session rebuild and the paths of what is kept beside the
  content. `ContentEditingTableTests` runs both over a made-up record type with no session. The interface has one
  implementation, so it holds only what the table calls: add to it when a table needs more, never in advance. The
  workspace, `ContentEditing` and the tabs stay in the game's Workshop, since they read a `GameSession` and show
  Presentation's windows.
- **Rules live in the workspace, never the tab.** Delete (a published record only while nothing names it), Disable (a
  published record) and Enable each have a refusal (`ContentWorkspace.DeleteRefusal`/`DisableRefusal`/`EnableRefusal`)
  that the command's Enabled and tooltip read and the operation checks again, so every caller gets the same answer.
  The workspace returns what happened (a refusal, a `ContentSaveReport`, a `ContentEditStep`); `ContentEditing` turns it
  into the status line. Records are keyed by table and Guid (`ContentRecordKey`) wherever more than one table can meet.
- **Change tracking is the record's.** Every change goes through `EditableContentRecord`'s methods, which advance its
  `Version`; its JSON, `IsChanged` and each document's reference walk (`ContentRecordDocument.ReferencesNamed`) are worked
  out once per change, so the shell's per-frame unsaved check costs nothing. `Root` is for reading: a write to it is
  missed. Looks are compared through an index by glyph and colour and by sprite, not pair by pair.
- **The record is its JSON, never the definition.** Unknown keys and wrong-kind values are kept and shown read-only;
  the definition is decoded from the JSON after every edit, for the preview and the checks. Master is written only by
  the codec, from what that decode gives (`ContentTable.WriteLine`/`WriteDisabled`), so a published line is canonical;
  a draft line is the JSON as edited, decoding or not.
- **Saving.** Ctrl+S writes every changed record to `Definitions/Drafts` and never touches master. Publish (Ctrl+Shift+S,
  or a record's Publish) routes each record: an error at any layer, or naming a record that is only a draft, keeps it
  in Drafts; the rest are trial-built over master alone in memory, and each the build fails goes to Drafts with the
  failure. There is no "held" state: once Ctrl+S stopped publishing, the only thing it did was keep a draft out of
  Publish. A deleted published record is saved as a removal line in Drafts (`{"id":…,"rm":true}`,
  `ContentTableFiles.RemovalLine`) and leaves master on the next publish; a draft identical to master's record is
  removed rather than written. A publish reads master once (`ContentSaveSource.ReadMasterFiles`): its trial builds and its
  writes start from that one reading, so what was tried is what is written. It runs on the main thread, about 0.1 s a
  trial round warm: moving it to a worker would need edits frozen until it lands, since `CompleteSave` marks the records
  as saved.
- **Not filled in yet.** A required value an edit or undo newly leaves missing isn't shown as a problem until the
  record is saved or the value is filled in; it still stops the record publishing.
- **Disabling is ordinary editing.** `off` and `rep` are written into the record's JSON (the inspector shows them as
  its Disabled section, not as fields), so Disable, Enable and choosing a replacement are undo steps like any other, and
  Cascade is one step over several records (`ContentWorkspace.ApplyStep`). Cross-record problems -- a replacement that
  isn't published or comes back round, an enabled record naming one disabled with nothing replacing it -- are worked
  out after every change (`RefreshCrossRecordProblems`). What only code names (blueprints' `UsesItems`/`UsesActions`,
  the terrain world generation and Admin Mode lay) refuses Delete and Cascade; Replacement still works.
- **The session.** The Workshop's own session is rebuilt on a worker after each save, its mods validated again against
  master as saved (`WorkshopContentBuilds`, App; previews use the mods the latest build validated), and swapped between
  frames in one order (`ContentEditing.Update`): window factories bound to the old session are replaced first
  (`ElementPoolService.ReplaceFactory`), then the workspace's session, whose `SessionReplaced` reopens the tabs, keeping
  their selection by Guid. Documents, edits and the log outlive it. Undo and Redo are the shell's (`IWorkshopEditing`),
  given its `TabNavigator`, and focus the control of the field the step changed (`ContentEditStep.OriginFieldPath`, from
  `ContentInspectorEdit.FieldPath`; `off`/`rep` for Disable, Enable and Cascade) in the open tab or the tab they open --
  the nearest row above it when the field is gone; New and Delete name none.
- **Records that decode through another** (2026-11-26, with the Actions tab): a scroll holds its decoded spell, so an
  edit, undo, add or removal of any held record re-evaluates every held record of any table that names it, one step
  out (`ContentWorkspace.ReevaluateRecordsNaming` over `IContentEditingTable.ReevaluateRecordsNaming`), and its tab
  shows it at once -- before anything is saved. The Map tab's previews follow the same rule (2026-12-09): each is built with every held record that differs from master on top, as a Drafts layer (`ContentWorkspace.HeldEditsFiles`, `GameBootstrapper.Build(..., drafts:)`), and is built again when those change (`AreaPreviewCache.FollowHeldEdits`). The decode resolves through the workspace (`TryResolve`): a held
  record as it last decoded, a disabled one's replacement as the game resolves it, else the session's content. A table
  a record decodes through is built first in `BuilderTabs.Create` (Actions before Items).
- **The Workshop shows plain values.** A details window there has no user (`NoWorkshopPlayer`): each definition's own
  numbers, with no ability-score bonus, Intelligence scaling or modifiers. Values for chosen entities are TODO.md's
  "Workshop Test Preview".
- **Adding an editing tab** (checked with Auras, 2026-11-14, and not kept; the Actions tab is the second built,
  2026-11-26):
  1. A `ContentEditingTable<T>` in `BuilderTabs.Create` over the session's definitions: name, mod origin, the per-record
     checks (`ContentChecks.ProblemsOf`), and optionally its look (for the same-look warning) and a stand-in for a
     record that doesn't decode (`ActivatablePlaceholder` for actions and items; an action's holds an activator, which
     it requires), a limit (`capacity`, the auras' 256), problems its tree alone can show (`treeProblemsOf`), and how it
     makes a new record (`ContentNewRecords`: the noun and starting fields, the tab's static `NewRecords`, which
     "New..." reads too). Build it before any table whose records decode through it.
  2. A tab deriving `ContentEditingTab<T, TPreview>`: title, the name key,
     browser sections, the row's look and the preview. About forty lines. Its Uses and Used By (the bottom panel) come
     from the workspace: the documents' reference walk joined with the index.
  3. Its preview window's factory in `BuilderTabs.RegisterElementFactories` if it reads the session (so it is
     replaced on a rebuild).
  4. Anything only the game knows about its records (sprite pickers, notes, decorations) goes in `GameInspectorSource`,
     naming fields by the codec's own key constants (`ActivatableContent.*Key`), never a literal.
  5. A table records can name that isn't in `SessionContentTables` yet gets its entry there.
- **The Auras tab is the third user** (2026-12-08), and the first whose preview isn't an
  activatable's: `IDetailsContent` asks a content only for its comparison stats (`ComparisonStats(mode)`), so
  `AuraDetailsContent` (Strength, then Each tick, Description, Tags) compares in Compare Previews as an item does,
  magnitude and falloff marked changed only. Its table is built first: actions and items decode their grants through
  it. Its title counts toward the game's limit ("Auras 12/256"; `IContentEditingTable.Capacity`), and New, Duplicate
  and Enable are refused at it (`ContentWorkspace.NewRefusal`), as is restoring a deleted record that isn't disabled
  (`ContentWorkspace.RestoreRefusal`: a disabled one doesn't count toward the limit).
- **The Terrain tab is the fourth user** (2026-12-09). Its table is built after Auras,
  because a terrain decodes its `AuraSourceGrant`s through the Auras table, so an aura edit shows on the terrain at once.
  Its sections are Floors and Structures, and its filter is what the effects hold (contacts, auras, both, neither).
  - **Terrain Details** (`TerrainDetailsContent`, Presentation) shows, in order:
    - a 3x3 sample drawn as the map draws it (`TerrainSampleElement`: a structure joined, with tops raised over its
      faces);
    - the contacts, under "On stepping on" and its repeat;
    - each aura grant, with its aura's section;
    - the description and the contact tags.
  - A terrain may name only an entry a cell can apply. An entry of any other type is an error the moment it is chosen
    (`TerrainTab.EntryTypeProblemsOf`, over `TerrainContentValidation.AllowsEntryType`).
  - The sprite picker and the appearance preview are the ones items use (`GameInspectorSource.AppearanceTypeNames`).
  - A terrain held in the Workshop and not yet published may be named by an action
    (`ContentChecks.ResolvingTerrainThrough`, `ContentWorkspace.TryResolve`).
- **"New..." on a reference** (2026-12-08): a `Reference` row to a held table that makes records
  (`IContentInspectorSource.NewRecordOffer`; the game's: every held table with `ContentNewRecords`) carries a "New..."
  button between its picker and its revert (`FieldEditorDescription.ActionLabel`, `FieldRow.ActionRequested`), disabled
  with the refusal as its tooltip at the table's limit -- asked again, without rebuilding the rows, whenever the
  source's `NewRecordOffersVersion` moves (the game's: `ContentWorkspace.TablesVersion`, the held tables'
  `ProblemsVersion`s, which move with every record added, evaluated or taken away). The offer is asked per field
  (`NewRecordOffer(schema, field)`), so a field may choose the new record's starting fields
  (`ContentInspectorNewOffer.FieldsOf`): a scroll's Spell row makes a spell (`ActionsTab.NewSpellFields`), where the
  Actions table's own fields would make a Direct action the scroll can't cast. Pressed, the inspector asks its owner
  (`ContentInspector.NewReferenceRequested`) and the workspace makes the record and points the reference at it as one
  step (`ContentWorkspace.CreateReferenced`): undone, both are gone -- undo puts a step's records back last first, so a
  record made in it outlasts what named it. A new record that doesn't decode is refused before anything changes or is
  logged. Then its own tab opens with it selected and its name field focused
  (`TabNavigator.RequestOpenRecord`, `ContentNewRecords.NameKey`). It is
  what inline aura definitions would have bought (below), for any reference: a scroll's Spell row has it too.

## Typed text, shortcuts and files changed by git (2026-12-29)

- **Text typed in the inspector belongs to the record its rows show.** It is committed, as Enter would, before anything that
  takes those rows away or acts on the record: choosing another record, a command, New, an edit that changes the rows, Redo, a
  session swap, closing the tab, Play and quitting (`IUncommittedFieldText.CommitUncommitted`, `IWorkshopEditing.CommitTypedText`).
  The Debug tab's number fields do the same before a launch (`WorkshopDebugging.CommitTypedOptions`).
- **Shell shortcuts wait while a question is open** (`WorkshopCommandInputHandler`). Undo and Redo also wait while an open list or context
  menu takes typed text (`WorkshopCommand.WaitsForOpenList`): the text box under it isn't offered the key. A text box that isn't an inspector field
  takes Undo and Redo itself; an inspector field leaves them to the Workshop (`TextBox.LeavesUndoToOwner`).
- **A deletion is refused like an edit when master's line changed on disk**: kept in Drafts until Reload Master
  (`ContentSaver.RefuseMovedRemovals`).
- **The TODO marks and the folders are merged with their file before each write**: a line changed here is kept, any other is
  taken from the file, and a file left in conflict is never written over (`TodoMarks.TakeInFile`, `RecordFolders.TakeInFile`).
- **A line holding a key twice** (a bad merge) opens with its last value and an Error List warning; publishing the record
  rewrites it (`ContentTableFiles.WithoutRepeatedKeys`).
- **A save that fails partway puts back the files it had already replaced** (`ContentFileWrites.Commit`).
