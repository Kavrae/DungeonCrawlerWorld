# Picking by the drawn sprite, outlines, silhouettes and item labels (2026-12-22)

- **One picker.** `IMapEntityPicker` (`MapViewState.EntityPicker`, set by `MapWindow`: its item labels, then its renderer's) answers which
  entity is drawn under the pointer. `MapEntityPicker` plans the renderer's own draw order (`MapDrawOrder`) over the few
  tiles whose occupants could reach the pointer (`TileMapCamera.FillRegionAround` with the reach box) and takes the last
  drawn one under it. Drawing and picking share `MapEntityLayout` (look, wall mount, footprint, sprite rectangle), so
  they can't disagree. Walls are never picked, nor anything the player doesn't see.
- **What counts as under it:** the box around the sprite's opaque pixels (`SpriteSheetService.PaintedArea`, worked
  out once per cell from the sheet's `SpritePaintMask` and kept; alpha under 48 is ignored so a soft shadow doesn't widen it); a glyph by its
  footprint's ground; a Tiny one by its cell of the tile's sub-grid.
- **What each reader may pick** (`MapPickTarget`): a press, a hold and the hover outline never the player, who would
  otherwise block clicks on the ground behind them; Ctrl+click, the context menu and Target mode anything -- but Target mode never the player
  for what never marks its user (`TargetingSpec.NeverMarksUser`); a drop only
  what would take it (`FindDropReceiverAt`).
- **Two tiles.** `MapPointerHit.Tile` is the picked entity's tile nearest the pointer, `GroundTile` the tile of ground. A
  sprite at the map's edge is picked where it reaches over ground that is off the map; its `GroundTile` is then its own.
  Walking, Force Move, Ground-mode aiming, "Walk here" and Admin Mode's tile options use the ground.
- **Target mode marks what was pointed at.** The picked entity goes to Game (`TargetResolution.Select`'s
  `pointedAtEntityId`), which marks it before any other on the tile, if it may be marked there. A walk into range
  passes the entity it followed.
- **The hovered outline** is a ground mark (`MapWindow.AddHoveredMark`): round the picked footprint, else the tile, never
  an unexplored one, none while dragging.
- **The silhouette** (`MapRenderer.DrawSilhouetteIfCovered`, `SpriteDrawMode.Silhouette`): the player and the inspected
  entity are drawn again flat at 35% after the row walk, only while another sprite or a tall wall in front covers them.
  Always drawing it would tint them in the open.
  - **Only the hidden part is tinted** (2026-12-25): what covers them is drawn first into the stencil
    (`SpriteDrawMode.SilhouetteMask`, no colour, alpha under 48 left out as in picking), and the silhouette shows only
    there. A mask starts with the first such draw after any other. Hosts ask for
    `SpriteEffectBatch.DepthStencilFormat`; without a stencil the whole silhouette shows.
- **Item labels** (`MapItemLabels`, while Left Alt is held): piles, corpses and opened chests
  (`IMapViewQuery.HasBeenOpened`) holding something. An unopened chest has none: what it holds isn't known. The first
  item and count, then "+N more". Placed from the bottom of the screen up, each pushed up until clear. A label is hit
  before any sprite. A corpse whose loot is reserved is labelled too; the click says why it won't open.
  - **A label is part of the one pick** (2026-12-27, `LabelsFirstEntityPicker`, which `MapWindow` sets as the `EntityPicker`), so
    an armed drop or Target-mode aim on a label means what it names, as a press and a dragged drop do. Ground mode still aims
    at the ground under the cursor. Labels are laid out before the aim is worked out, so the preview is never a frame behind.
    A drop on a label goes into what it names or is refused (`MapEntityPick.RefusesDrop`, one answer for an armed drop, a
    toggle put down and a drag): with a pile and a corpse on one tile, `DropReceivers` picks the corpse, so the pile's label
    refuses, with the refusal cursor and the pile lit red. Falling through to the ground under the cursor was rejected: it
    would drop somewhere the player didn't point.
    Hiding labels while something is armed was rejected: Alt+click could then not drop into a labelled pile.
- **T switches the targeting mode**, a plain `KeyPressInputHandler`, so typing holds it back.
- Tests: `MapEntityPickerTests`, `SpriteOpaquePartsTests`, `MapItemLabelsTests`, `TargetingModeSwitchTests`,
  `TargetResolutionTests`.
