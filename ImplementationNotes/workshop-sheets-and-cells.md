# Sheets, and a selected cell (2026-12-12)

- **A sheet is a record.** `Sheets.jsonl` (`SpriteSheetRecord`: path, cell width and height, 16 by default; `SpriteSheets`,
  SpriteFormat) holds every sheet a sprite draws from, by a Guid derived from its path (`SpriteSheetRecord.IdFor`). A
  cell names its sheet by that Guid (`sh`, a `Reference` to the Sheets table) and holds no size: every geometry question
  takes the sheet (`SourceRectangleOn`, `PlacementFor(cell, sheet)`, `HeightRows(sheets)`, `CanQuarterTurnOn`), so the
  in-memory cell can't disagree with its sheet. A cell on a sheet no record holds leaves its sprite out, as any rule
  the game loads sprites by does. The Sprites header went to version 2; master and Drafts were converted once, each
  cell's drawn rectangle checked equal before and after.
- **Sprites follow their sheet.** The sheet is a reference, so a sheet's edit re-evaluates every sprite naming it
  (`ReevaluateRecordsNaming`); `HeldSheets` rebuilds the held `SpriteSheets` on the table's `ProblemsVersion`, and
  `HeldSprites` rebuilds the manifest when either table's version moves -- one cell-size change redraws every sprite on
  the sheet, and Undo puts them back in one step.
- **The Sheets tab** (`SheetsTab`, its table built before the Sprites table, which checks against it): the browser by
  folder and no preview column (`RecordBrowserTab.HasPreview`); the sheet is drawn in the inspector under its fields
  (`SheetInspectorSource`, a `ContentInspectorDecoration` with `AfterFields`), cut by the grid the fields hold now. New
  opens the system's file picker at `Content/Spritesheets` for PNGs, several at once (`FileOpenDialog`, engine-side in
  `Cadence/Workshop/Files` over `SDL_ShowOpenFileDialog`: SDL answers on a thread of its own, so the choice is queued
  and the tab takes it on its next update). Each file under the folder no record holds becomes a sheet, all in one
  undo step (`SheetsTab.PlanNewSheets`, `ContentEditingTable.CreateNew(jsons, ...)`,
  `ContentWorkspace.RecordCreations`); one outside the folder or already a sheet is named on the status line. Delete is
  refused while a sprite draws from the sheet (`ContentWorkspace.DeleteRefusal`, naming what does) and Disable always
  (a sheet is deleted once unused, never replaced). Two records with one path are an error, a missing file a warning.
- **One selected cell per sprite.** `SpriteCellSelection` (part, cell index) is kept per record by the Sprites tab and
  set four ways: a tile in the inspector's cell picker, a click on the sheet (`SpriteSheetView.CellClicked`), the
  arrows in Sprite Details (`Step`, wrapping across parts) or a click on a piece of its placement or link preview (their
  `CellClicked`, from the rectangles each draw recorded), and going to a field inside a cell (`FocusField` tells the
  source first, `IContentInspectorSource.FocusingField`, so a problem or a change picks its cell). The sheet marks it,
  the placement preview draws it, the link preview shows its variant set with the selected slot outlined, and the
  inspector builds its fields under the picker. Sprite Details is only the name, the cell arrows (one width) and the
  previews: what it said about a cell or a sprite is the inspector's.
- **The cell picker.** `IContentInspectorSource.PickersFor` names, for an object and its schema, each `ContentInspectorPicker`:
  a block drawn by the source (placed at the top or before a field), the element it picks (built under it, at its own
  path, by the inspector's own element rows) and an `AddTo` that appends an element the source gives. `IsShownByPicker`
  leaves out the list rows it stands for. The Sprites tab's (`SpriteInspectorSource`, over the game's source through
  `DelegatingContentInspectorSource`) draws every part's cells as tiles under one heading per part
  (`SpriteCellPicker`, `SpriteCellTile`: the cell contain-fitted, selected outlined, a problem in its colour, an empty
  slot faint and disabled; a linked part's variant sets each start a row), so a wall top's cells read as its face's.
  "+" adds a cell on its neighbour's sheet one span along, so it decodes, and picks it. A part's Linking comes before
  its cells. A linked part's variant set chances are percent fields on the sets' headings: changing one shares the rest
  among the others in their proportions, so they always add up to 100 (`SpriteInspectorSource.Rebalanced`), and New
  variant set copies the last set, padding it with empty slots first, with an equal share; Delete, beside each set while
  there are several, removes a set and its slots, sharing its chance among the rest in proportion (`WithoutSet`) -- each one step, through the
  picker fill's `Change`. A cell's Width and Height (its span in grid cells) default to 1, written as absent;
  a part's Expected width and height are optional (none: what most of its cells have) and override nothing, a cell
  differing being a warning. An unset field's tooltip ends "[b]Unset:[/b] default", after an empty line when a hint is
  above it (`FieldRow`), and a hint's "none:" sentence goes on its own line the same way (`ContentFieldLabels.HintText`).
  A picker's fill holds its own copy of the JSON, so a click long after it was drawn still reads it.
- **The command bar wraps.** A browser's commands flow onto as many rows as the inspector's width needs, the view
  options right-aligned on the last row or one of their own; the details preview no longer has a Compare title button.
- **Long names.** Headings in the browser are one line, cut with "...", the full heading as their tooltip; the
  Sprites sheet pane names its sheet by file name, the full paths in the choice's tooltip.
- **Sheets from the source tree.** The Workshop draws and registers sheets from the source tree's `Content/Spritesheets`
  (`RepositoryPaths.SpritesheetsDirectory`, handed to the host as an absolute folder, which every `Path.Combine` under
  it keeps), as it reads master from there: a PNG put there is drawable at once, and the file picker, Copy Location
  and Open Location all name the file the repository holds, never the build's copy. The game still reads its output's.
- **Sheet names.** A sheet may be named (`n`, `SpriteSheetRecord.Name`; empty is the file name, `DisplayName`): the
  browser, the Sheet reference choices, the Sprites sheet pane and its title show it, and the search matches the name
  and the file name. A sheet row's menu adds Copy Location and Open Location (`MenuOnlyCommandsFor`: commands offered
  only on the menu, never as buttons).
- **A picker per part.** Each part's cells are a picker under its own Linking -- a face's at the root, a wall top's
  under Top -- and the picked cell's fields are built under the picker holding it. A linked part's variant sets are
  laid out by where each slot is used (`SpriteLinkLayout.DisplayLayout`: a top as the pieces of a room, a run and a
  pillar; a face as left end, middle, right end, standalone), the next slot to fill is "+" in its place, and a "+"
  after a full set starts the next. A line under the heading says how a tile chooses: one at random for options, the
  slot its neighbours call for when linked, a set at random first when there are several (with each set's chance).
  Linking's and Top's hints (their tooltips) say what each kind of linking means.
- **Rows follow the inspector's width.** The inspector rebuilds when its row width changes since it built, the width
  measured as if the scrollbar were shown (`Element.ScrollbarGutterSize` added back), so the bar showing or hiding
  never rebuilds it. A record shown before its window was laid out was otherwise built at the window's first size.
- **Rows clear of the scrollbar.** A browser builds its rows at the list's width before it knows whether the
  scrollbar shows; each update it gives every row the list's content width once they differ
  (`RecordBrowserTab.FitRowsToList`), so the markers move in from under the bar in every tab.
- **A formatted hint.** `IContentInspectorSource.HintFor` gives a field's label tooltip as formatted text, in place of
  the plain hint its display name ends with: Linking's is a bold-led paragraph per kind (`SpriteInspectorSource.LinkingHint`),
  while the codec keeps a one-line plain hint for anything else that reads the schema.
- **The status line fades.** A message holds for 5 seconds, fades over 1 and clears (`WorkshopStatusLine`),
  is one line cut with "...", and carries the whole message as its tooltip. A running build's "Building..." never fades:
  another message shows over it for its 5 seconds, then it returns, and it goes when the build ends.
