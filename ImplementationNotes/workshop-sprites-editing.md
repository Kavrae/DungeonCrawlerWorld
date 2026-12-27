# Sprites as an editing tab (2026-12-11)

`Builders/Sprites/SpritesTab` is a `ContentEditingTab` over the Sprites table,
built first in `BuilderTabs.Create`, after the other tabs in the strip.

- **Codecs from the host.** No module declares the Sprites codecs, so the workspace reads through
  `ContentWorkspace.Types`: the session's registry `WithOwners(new SpriteContentTypes())`, a copy that leaves the
  session's alone, made again with each rebuilt session.
- **No trial build checks a sprite, so the record does.** The game build reads only the table's index, so the rules
  the game loads sprites by (`SpriteManifestValidation`) are the record's checks (`SpriteRecordProblems.ChecksOf`): an
  error keeps it out of master as a trial failure keeps an item, with the game's own sentence in the Error List. A sprite
  with no cells (a new one) is kept in Drafts the same way. The plan's `PublishCheck` wasn't needed.
- **Across records.** `ContentEditingTable`'s `crossRecordProblemsOf` is given every record as it last decoded on each
  refresh: two sprites with one name are each an error at `n`, a cell outside its span or a sheet that isn't there a
  warning at the cells (the "Has warnings" filter).
- **No Cascade.** `IContentEditingTable.OffersCascade` (false for sprites): Disable asks between a replacement and
  "Confirm With No Replacement", and `ContentWorkspace.DisableWithCascade` refuses.
- **Used By.** Content's `sp` references come from the tables' schema walk as any reference does; code's from
  `ContentReferenceIndex` (`ContentRecordKind.Sprite`, `DrawsSpriteInCode`): "Blueprints (code)", "Loot boxes (code)", "Tomes (code)" and
  "Interface (code)" over the constants' `UsedBy` lists. Those refuse Delete of a published sprite.
- **The Workshop draws what is held.** `HeldSprites`, run by `ContentEditing.RunEachUpdate`, builds a manifest from the
  table's records whenever its `ProblemsVersion` moves (a disabled record a redirect to its replacement; a record
  breaking a rule left out, as the game leaves it out) and swaps it in with `SpriteSheetService.ReplaceSprites`. What
  resolves a sprite as it is built (rows, icons, Terrain Details) shows it the next time it is built; the Map tab's
  `AreaMapView` makes its `MapRenderer` again when `SpritesVersion` moves, since a renderer keeps what it resolved.
- **Layout.** Browser, inspector, Sprite Details (`SpriteDetailsWindow` over `SpriteDetailsContent`, an
  `IDetailsContent`: name row, placement preview with the footprint choice, link preview, the comparison lines -- kind,
  cells, pixels per tile, pivot, reach -- and `SpriteEntrySummary`), then the sheet as the details pane
  (`SpriteSheetWindow`, marks only), right of the preview as the Map tab's details are.
- **Sizes** (2026-12-26). A sprite stays one row, its size count dimmed after its name (`RecordRowAppearance.Detail`).
  - The Sizes picker (`SpriteSizePicker`) is a second picker on the sprite, under its cells: a tile per size at its real
    pixels, the picked one's fields below. It is there only when the sprite may have sizes, or holds some to remove.
  - A size is selected as a cell is (`SpriteCellSelection.OfSize`), so the sheet, a problem and the inspector pick it the same way.
  - "+" (`SpritePartEdits.AddSize`) adds the smallest size the sprite lacks whose sheet has its own sheet's path with another
    size after the "@", at the same column and row; with none left, the sprite's own cell, to be pointed elsewhere. The name
    only helps the author here: the game never finds a size by its file.
  - Placing on the sheet (`PlaceSize`) sets the size's pixels to the cell's, so the two can't disagree. Sizes are kept smallest first.
  - A sprite with sizes refuses a second cell, a linked set and a wall, since the load rules would refuse the record. A refused
    gesture rebuilds the inspector, so a Kind field picked and refused shows what the record holds.
  - Sprite Details shows the picture at every size it has and every size the game draws icons at (`SpriteSizesPreview`,
    `GameIcons`), through the game's own icon drawing, on both greys. "from 44" marks one resized from another.
