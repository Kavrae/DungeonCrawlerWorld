# Bird's-eye view (2026-12-23)

**From Flying with Sky Sense, each living creature on a Ground tile the player sees is drawn below, small and blurred: what
is there can be guessed, never read.**

- **What shows.** `IMapSight.MakesOutBelow`, answered in `PlayerMapSight` beside churned ground's and tremorsense's. Sky Sense
  is sight, so a creature in the dark or behind a wall doesn't show. Chests, piles and corpses never do. Admin Mode shows
  every creature.
- **Where it is drawn** (`MapRenderer.DrawCreaturesBelow`): after the wash that dims Ground's floor, before the ground marks
  and everything that flies. It is planned as the Ground view is (`MapDrawOrder.PlanCreaturesBelow`, a plan of its own), so
  creatures below cover each other in the right order. No health bars or badges.
- **Shrunk toward the point it stands on** (`BirdsEyeView.Shrunk`), so its feet stay on its tile. Glyphs use fonts of the
  smaller size rather than scaling the full one.
- **The blur** (`SpriteDrawMode.Blur`) is one 25-read Gaussian in the sprite effect, with no second render target. The batch
  grows the quad by the radius (`SpriteEffectQuads.Grown`) so the blur can spread past the sprite's edge, and gives it the cell's
  bounds: a read outside them counts as clear, so nothing of the next sprite on the sheet comes in. The radius follows the
  tile's size on screen. The reads are half a radius apart, so a much larger picture is read at the mip level that leaves no
  gaps; radius and level share the style's `ModeParameter`.
- **The inspector** says something, something large or something huge is on the ground below, never what.

**Measured** (Release, seed 1): headless A/B, same world, simulation +2.0% with a 1% spread in the old build's runs; the phase
changes no simulation code. Windowed, frames 600-2100, two runs a side, `Shell.Draw` ms/frame: before 0.416 and 0.361, after
0.379 and 0.366; a build that drew every living creature on Ground around the view a second time, small and blurred, 0.416
and 0.413. CPU time only: the 25 reads a pixel are the graphics card's, which isn't measured.
