# Sprite fit outside the map (2026-11-20)

**A sprite drawn outside the map keeps its width-to-height ratio.** It is scaled as large as fits its container,
then placed on the container's bottom edge, centred across, so a tall creature or shrine shows whole in a square icon
and a wide sprite stands on its feet. A quarter-turned cell fits by its turned shape. A glyph is unchanged: it is
already centred on its ink.

How it's built:
- `SpriteFit` (`Fill`, `Contain`) is a required parameter of `SpriteRenderer.Draw` and `SpriteOrGlyphRenderer.Draw`,
  so every call site states its mode and none keeps a stretch by default. The rectangle comes from
  `SpriteFitMath.Contain` and is snapped through `PixelRectangle`.
- `Fill` is the map's placed sprites and the Workshop's placement and link previews (`SpriteCellDrawer`): placement
  (`SpritePlacementTiles`) has already sized their rectangle, and what they show is the map.
- **An icon the size of text** goes through `SpriteOrGlyphRenderer.DrawSmall` instead, which shrinks it to exactly its pixels
  ("Icons in text").
- **A sprite can hold the same picture at several sizes** (2026-12-26; `SpriteManifestEntry.Sizes`, `sz` in the table): a pixel size and the
  cell that holds it, beside its ordinary cell. An icon draws from the one of exactly its whole-pixel size, else the next larger, else the
  largest, the ordinary cell among them (`SpriteSizes.IsBetterFor`, which the Workshop's preview reads too), so an exact one is drawn pixel for pixel. An icon the size of text is drawn that
  way too when a size's painted part already fits its square, and is shrunk from the next larger one otherwise. `Fill` never reads
  sizes, so the map doesn't: it places art by tile at any zoom. Its badges are icons, so they do.
  - Rules at load (`SpriteManifestValidation`): one cell, neither linked nor a wall; no size twice; the cell's longer edge is the size, and
    its shape is the ordinary cell's.
  - **Which sizes to make is measured**: `--icon-sizes` writes every size icons were drawn at, the window, and the picture each was resized
    from, to `Log/diagnostics/icon-sizes.txt` (`IconSizeReport`, `IconSizeRecorder`, heard on the `IconDraws` channel; a branch per icon
    while off). A box is sized to fit a size the icons have (`HotbarContent.IconPixels`, its
    border added outside); no odd size is made to fit a box. Inside a rarity frame an icon takes the largest made
    size that clears the frame (`RarityFrameRenderer.IconAreaWithin`), and a dragged icon is the size of the one picked up.
  - A drawing that turns muddy at 16 and 24 has a simpler one for them (`x.small.svg` beside `x.svg`).
  - Rejected: a sprite per size (every use would name a size), and finding sizes by file name (a renamed file breaks silently).
- Everything else is `Contain`: every icon (through `IconElement` for buttons, details, rows and chips), item cells,
  currency, the drag ghost, folders, the hotbar's radial fill, and the map's loot-bag and charging
  badges, which are icons over the map rather than placed sprites.
- Every icon reaches the drawing through `SpriteOrGlyphRenderer`, so a new sprite drawn anywhere goes through it too,
  never a texture draw of its own.

**Measured** (2026-12-26, windowed Release, seed 1, map 3072, frames 600-1800, 4 runs a side, alternating, against the commit before the new
icons and their sizes). Temporary copies of both builds kept simulating with the Inventory window open on 20 different items. Both play the
same world (same fingerprint, headless). Median milliseconds a frame of processor time, with the runs' range; the graphics card wasn't
measured:

| | Before | After |
|---|---|---|
| Whole UI draw (`Shell.Draw`) | 0.359 (0.349-0.385) | 0.371 (0.362-0.388) |
| Inventory window | 0.045 (0.044-0.046) | 0.048 (0.047-0.051) |
| Hotbar, sidebar and what else draws above the menu dim | 0.033 (0.032-0.035) | 0.038 (0.036-0.039) |
| Sending the batch (`SpriteBatch.End`) | 0.116 (0.111-0.121) | 0.112 (0.108-0.115) |

A sheet per size costs no measurable texture switching. In that window `--icon-sizes` found every fixed-size icon exact, all 20 items at 36.
Only text icons (13 from 16) and map badges (23 from 24) were resized. Windows not opened with it on (shop, trade, loot, Item Details, the
inspector) rest on their layout's numbers.
