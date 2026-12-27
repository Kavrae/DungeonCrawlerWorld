# Sprite packs and what a build copies (2026-12-22)

- **Whole packs are registered,** used or not, so the Workshop can point anything at them: about 1,800 sheets, one PNG each.
  A texture is loaded the first time something draws it, so an unused sheet costs only its record.
- **A build copies only the sheets `Sheets.jsonl` registers** (`Content.csproj` reads the table), with each pack's licence.
  The packs hold about five times as much on disk. A sheet registered in the Workshop is copied by the next build.
- **`gothic-crypt-walls`** is ours, cut from the Gothic Crypt pack's two straight walls and its pillar; its low pieces are
  the same slabs with the middle taken out.
- **`crypt-icons` and `crypt-tiles`** are ours too: SVG sources and the script that renders them are in each one's `source` folder.
  `crypt-icons` has one sheet per size (`@16` to `@128`), every icon at the same column and row on each.
  A floor tile must be cut to the hard-edged diamond `build-tiles.ps1` uses; a smoothed edge shows as a seam.
- **`ContentTableLines` reads each line's Guid once.** It used to parse every line to find one record, so opening a table of
  1,800 records parsed about three million.
- `Spritesheets/LICENSES.md` lists every pack, its terms and its credit line.
- **The art is local-only** (`.gitignore`, `Content/Spritesheets/`): the paid packs forbid sharing their files. A
  checkout without the folder still builds (`Content.csproj` copies only the registered sheets that are on disk), passes
  its tests (the two that measure the art itself are inconclusive) and draws glyphs. A map visual whose sheet can't be
  loaded draws its glyph (`MapRenderer.DrawVisual`), as does an isometric wall, which otherwise stands only as slabs
  (`HasDrawableSlabs`).
- **Merging sheets into larger ones isn't worth it yet** (measured 2026-12-22, Release, camera panning). Sprites break
  into about 70 draw calls a flush. With every one forced onto a single texture, the most merging could save, a flush
  took 25 µs instead of 48: about 0.07 ms a frame at the roughly three flushes a frame there were then. That is processor time; the graphics
  card's wasn't measured. If it ever matters, pack the sheets automatically at build or load, never by hand: the
  Workshop edits them one file at a time.
- **The Workshop's inspector shows a sprite at the size the game draws it** (`SpriteGameScale`): the sheet opens at that
  zoom, and a cell's tile is never drawn larger. The wheel still zooms, 0.125x to 16x.
