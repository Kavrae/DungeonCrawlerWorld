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
- Everything else is `Contain`: every icon (through `IconElement` for buttons, details, rows and chips), item cells,
  currency, the drag ghost, folders, the hotbar's radial fill, and the map's loot-bag and charging
  badges, which are icons over the map rather than placed sprites.
- Every icon reaches the drawing through `SpriteOrGlyphRenderer`, so a new sprite drawn anywhere goes through it too,
  never a texture draw of its own.
