# Tremorsense (2026-12-23)

**From Underground with Earth Sense, each living creature on Ground sends out rings, through walls and darkness: something
is there, and how big.**

- **What rings.** `IMapSight.FeelsAbove`, churned ground's rule the other way up: `PlayerMapSight` answers both from one
  pair of helpers, so a chest, a pile and a corpse never ring, nor does a flyer. Admin Mode feels every creature.
- **Drawn last, unlit** (`MapRenderer.DrawTremors`), after the occupants. Under them, an isometric wall would hide the
  rings the sense is there to show; lit, they would be black wherever the player hasn't been.
- **One quad a creature,** `SpriteDrawMode.SoundWaves` on a plain rectangle: rings are worked out from the texture
  coordinate, so there is no art and nothing added to the vertex. The style's `ModeParameter` (a fade's depth, renamed)
  carries how far through the cycle they are. A creature is drawn at its origin cell only, so a large one rings once.
- **Size is the rings' width** (`Tremors.RingsAround`: twice the footprint's), half as high as wide, as the ground rings are.
  Each creature is offset in the 2 s cycle by its id, so a crowd doesn't pulse as one.
- **The inspector's line needs no sight of the tile,** unlike churned ground's: the rings are over walls and the dark too.
- `SensedCreatures` is the one reading of how big what is sensed is, for every look.

**Measured** (Release, seed 1): headless A/B, simulation unchanged (-0.2%, same world). Windowed, frames 600-2100, two runs
a side, `Shell.Draw` ms/frame: before 0.357 and 0.346, after 0.350 and 0.348; a build that ringed every living creature on
Ground around the view, 0.442 and 0.382. CPU time only, as for churned ground.
