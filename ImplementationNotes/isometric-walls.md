# Isometric walls (2026-12-22)

A wall is still a whole cell. In isometric it is drawn as thin slabs standing just inside its open sides, the Stone Crypt
pack's own scheme, which the Gothic Crypt walls the game draws follow.

- **Pieces.** `TileWallLayout` (UIEngine, for the map, a terrain sample and the sprite link preview alike) places what
  `SpriteEdgeSlabs.AddTo` makes: it turns the eight-neighbour join mask into slabs and pillars. South and east sides
  are a room's far walls, so tall; north and west sides stand between the viewer and a room, so they are cut while the player sees the floor they face
  (`IMapSight.IsInPlayersView`, their own sight even in Admin Mode) and tall otherwise. A pillar fills a
  room's corner, where both sides are joined and the diagonal is open. The mask is computed, never stored.
- **Placement.** A piece's pivot goes on the south corner of the ground it stands on, not on a footprint's centre as a
  creature's does (`SpritePlacementMath.RectangleOnPivot`).
- **Order.** Everything standing is sorted by x + y of the centre of its ground. That is right for any footprint against
  any slab it could overlap on screen; where neither is in front (side by side), the order means nothing.
- **Never cached.** The cached terrain image is lit per pixel, which would light a tall slab's top by the tiles behind
  it. Live, a piece takes its wall's light over its whole height.
- **Cutting.** A wall tile is cut on all its sides or none (`MapWallSight`, for 3/4's faces and tops too): when the player sees the
  floor one of its near sides faces, or a tall piece of it stands in front of them (`ITileProjection.IsInFrontOf`, by the
  ground each stands on) and its cover -- its height by the width of its ground, not its mostly clear image -- meets
  `OverhangFade.PlayerRectangle`. Never test "in front" by draw order: a wall running past the player's side is drawn
  after them where it reaches nearer the viewer, and covers nothing.
- **What is asked when.** Which slabs are shown, and which walls the floor they hide cuts, are worked out again only when
  the walls or the player's sight change (`MapWallPlan.Version`, `IMapSight.Version`); only what hides the player is asked
  every frame.
- **3/4** has no picture for an Edges wall and draws its glyph. Its own walls are cut by the same rule: a cut wall draws
  its top flat on its own tile.
