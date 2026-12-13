# Common complaints about mainstream sprite tools

What users of mainstream sprite and tile tools most often complain about, gathered 2026-12-13 to check the Workshop's
Sprites, Sheets and linking work against: a change to those tabs should avoid what is listed here, and a gap the
Workshop shares is a candidate for `TODO.md`. Written from general knowledge of each tool and its community, not from
a fresh survey; check a point before acting on it alone.

## Unity (Sprite Editor, Sprite Atlas, Tile Palette, Rule Tiles)

- **Atlases are opaque**: when they are built and what is in them is unclear, and the editor and a build can behave
  differently.
- **`.meta` files** cause merge conflicts from small changes.
- **Import settings for pixel art** are tedious and easy to get wrong: the defaults (filtering, compression, pixels per
  unit) blur it until each texture is set right.
- **Re-cutting loses work**: slices and pivots don't survive a sheet being re-sliced or resized, and a renamed slice can
  break what referenced it.
- **Rule Tiles** are tedious to set up -- every rule clicked in by hand, no blob template -- and the editor slows down
  with many tiles.
- **The Tile Palette** is clumsy: switching palettes, unclear brush state, painting onto the wrong layer.
- **Seams**: thin lines between tiles, fixed only with padding, pixel snapping or a pixel-perfect camera.
- **Asset sprawl**: sprites, tiles, atlases and animations are separate assets, so one sprite becomes many files.

## Godot 4 (TileSet editor, terrains, SpriteFrames)

- **The TileSet editor** is dense and hard to learn, and the 3.x to 4.x change broke workflows and tutorials.
- **Terrain matching** gives unexpected tiles when pieces are missing or probabilities overlap, with no way to see why
  a tile was chosen.
- **Changing terrain at runtime** over a large area is slow.
- **Changing a TileSet's grid** shifts the tiles already placed.
- **Animated tiles and per-tile data** are buried across many panels.
- **AnimatedSprite and SpriteFrames** fit awkwardly beside the AnimationPlayer.

## GameMaker (sprite editor, tile sets, auto tiles)

- **Auto tiles** use fixed 16- or 47-tile layouts that the art must match exactly.
- **Tile sets** must be one uniform grid.
- **The built-in image editor** is weak, and re-importing from an external editor is manual.
- **Origins and collision masks** are tedious to change across many frames.
- **Texture groups** (atlases) are set up by hand, and texture page limits surprise people late in a project.
- **No references between assets**: a rename ripples through code that names assets by string.

## Tiled (tilesets, Wang sets, automapping)

- **Automapping rules** are maps themselves: powerful, but hard to read and to debug.
- **Wang sets** can't express some layouts well.
- **Per-engine importers**: properties and object types don't always carry over.
- **External tilesets** (`.tsx`) break the maps using them when they change or move.
- **Image-collection tilesets** can't be cropped or re-sliced in place.
- **No undo across files.**

## LDtk (auto-layer rules)

- **Rule order** and "stop at the first match" are hard to reason about.
- **Debugging** why a tile appeared means clicking through rule groups.
- **Baked results**: rule output is saved in the level, so files grow and diffs are noisy.
- **Engine support** depends on community importers.
- **A fixed world model** that doesn't suit every game.

## Across all of them

- Re-slicing or editing art upstream breaks the assignments made downstream.
- Little or no "where is this sprite used".
- No safe way to retire a sprite in favour of a replacement.
- What the editor shows differs from the build: atlases, filtering, variant randomness.
- Blob and auto-tile setup is tedious.
- Seams between tiles.
- Files that merge badly in version control.

## Where the Workshop stands

Already answered:
- **Used By** lists content and code users.
- **Disable with a replacement** redirects every user.
- **Content files** are one record per line, so they diff and merge well.
- **Previews** draw the way the game draws, with variants seeded by position.
- **One undo log** spans every table.

Open items for the rest are in `TODO.md`:
- "Workshop: automatic sheet slicing";
- "Sprite packing";
- "Linked sets: 47-tile blob";
- "UIEngine: 9-slice sprites";
- "Drag-and-drop reorder";
- "Mods' sprites".
