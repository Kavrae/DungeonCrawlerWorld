# Churned ground (2026-12-23)

**With Earth Sense, the floor over something living Underground is broken up and moving, and that is all the player is
told: something is there, and how big.**

- **What churns.** `IMapSight.FeelsBelow`: a living creature (`LayerSenseView.IsLivingCreature`: its blueprint holds a
  race, so an unbuilt skeleton counts, and it isn't dead) the player senses from Ground. A chest, a pile and a corpse
  don't move. Admin Mode feels every one. The tile itself must be seen; no light is needed below.
- **It is the tile's own floor drawn again,** through `SpriteDrawMode.Churn`, so any floor works with no art: clods of the
  picture shifted about, dark earth between them. Live each frame over the cached ground image, before the ground marks,
  so a target ring still reads on top. A wall over a digger shows nothing: it has no floor.
- **Coverage is a texture, one texel per tile** (`MapChurnTexels`), over the glow's own area and read by its transform.
  Filtered between texels and cut at half, it joins neighbouring tiles and softens the edge. A creature mid-slide is
  shared between the tiles it is over, so the patch slides with it. It is uploaded only when it changed.
- **The pattern belongs to the map** (`SpriteEffectChurn.WrappedFirstTile`, repeating every 64 tiles), so it doesn't
  swim as the camera moves, and its 2 s cycle runs on simulation frames, so it holds still while paused.
- **The vertex carries the sprite's cell** (`SpriteEffectVertex.SourceBounds`, 8 bytes, version 9): a mode that reads away
  from its own texel must not read the next sprite on the sheet. Only such a mode fills it in. For Churn the fade byte
  is the mip level, since the shader can't take one from coordinates that jump between clods.

**Measured** (Release, seed 1): headless A/B, simulation unchanged (-1.7%, same world). Windowed, frames 600-2100, two runs
a side, `Shell.Draw` ms/frame: before 0.435 and 0.359, after 0.416 and 0.395, so the wider vertex costs nothing that shows
above the noise; a build that churned the floor over every living creature underneath, sensed or not, 0.460 and 0.486.
That is time on the CPU: the shader's own time on the graphics card wasn't measured.
