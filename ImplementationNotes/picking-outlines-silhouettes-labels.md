# Picking by the drawn sprite, outlines, silhouettes and item labels (2026-12-22)

- **One picker.** `IMapEntityPicker` (`MapViewState.EntityPicker`, set by `MapWindow` from its renderer) answers which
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
- **T switches the targeting mode**, a plain `KeyPressInputHandler`, so typing holds it back.
- Tests: `MapEntityPickerTests`, `SpriteOpaquePartsTests`, `MapItemLabelsTests`, `TargetingModeSwitchTests`,
  `TargetResolutionTests`.
