# The Workshop in isometric (2026-12-22)

The Workshop has no projection of its own: the Map tab's camera is the game's (`GameMapView.CameraOver`) and the Sprites
tab is handed `GameMapView.Projection` through `SpriteCellDrawer`, as an `ITileProjection`, since the engine's IDE library
can't see the game. Changing the game's projection changes both.

- **Marks are lines and shapes on the ground.** `TileGroundLines` (UIEngine) draws a segment, an outline (inset, so
  neighbours don't share a line) and a grid from tile coordinates through a `TileScreenTransform`, so a diamond needs no
  case of its own. The game's walk lines (`MapGroundLines`) use it too. Cells the area leaves alone carry a dot each, not
  a wash.
- **Zoom.** `ITileProjection.WholePixelScaleStep` is the step between tile scales whose tiles sit on whole pixels (4 in
  isometric, 1 in 3/4); the zoom steps, a fit and the previews all land on it. `TileMapCamera.StepTileScaleAround` keeps
  the ground under a point where it is; `FitGround` shows a rectangle of ground whole, with headroom for what stands on
  its far edge.
- **Walls with no player.** The game cuts a wall low where the player sees the floor behind it, so with no player every
  wall is tall. "Low walls" cuts them all (`FullMapSight.WithNearWallsCut`, `AreaLightingSight.CutsNearWalls`). In the
  Lighting preview a wall whose facing tile is dark takes the brightest open tile beside it, as `PlayerSight` does, or
  its near slabs would be black in a lit room.
- **Sprite previews** place through `SpritePreviewPlacement`, over the same `SpritePlacementMath` the map uses. An `Edges`
  piece stands on its own strip of the tile (`SpriteEdgeSlabs.PieceFor`). A record doesn't say it is a floor, so
  `LiesFlat` reads it from the picture: one tile wide, in a tile's proportions, with no pivot. The link preview shows an
  `Edges` set as a 3x3 room in solid rock, which uses all six pieces.
- **Fixed on the way:** the Sprites tab checked and drew records by the 3/4 placement rules, through an implicit
  conversion from a reach box. It now takes the projection's `PlacementRules`, as the game's loader does.
