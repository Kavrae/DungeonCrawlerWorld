# Changing size: hybrids, Grow and Shrink (2026-12-24)

**An entity's footprint can change while it is on the map, and only through `EntityResizer`.**

- **Two races' size is the average of each side, rounded down** (`ResolvedBlueprint.AverageOfRaceSizes`), replacing "the first
  race's". A size named by anything that isn't a race still wins at spawn. On a live entity its own size, whatever set it, is
  averaged with the new race's.
- **Shrinking always fits**, from the same origin tile. **Growing** takes the nearest position that still covers where it stands,
  else the nearest open place within 3 tiles that no wall hides from it (`LineOfSight`), else fails and changes nothing. A
  target marked on a tile the footprint no longer has is aimed at the nearest one it does (`TargetResolution.FootprintTileAt`).
- **When races merge, non-blocking wins over blocking**, whichever came first and whether it was spawned with or gained: a
  ghost-rat and a rat-ghost both share their tile. `EntityFactory.Apply` frees the tiles of an entity a gained part makes
  non-blocking. It says nothing about effects: a `ForceBlockingComponent` makes any of them block, and beats every
  non-blocking part, Tiny included.
- **A change is a move.** `World.ResizeEntity` updates the tiles and `SpawnMoves` records an `EntityMovedEvent` with its
  `OldSize`, so auras, tiers and light follow and terrain contact charges only the tiles newly covered. The player's walk works
  its destination out again for the new size.
- **`SizeChanges`** is a size held for a while over the entity's own (`SizeChangeComponent`, one at a time): the same change again
  only lasts longer, the opposite one ends it. Each side changes alone within 1 to 3, so a 2x3 grows to 3x3. A race gained
  meanwhile changes the own size under it (`TrySetOwnSize`).
- **Tiny is the size below 1x1.** A 1x1 shrinks to it and a Tiny one grows out of it at the footprint it has. It is still an
  occupancy marker (`NonBlockingKind.Tiny`), so a creature can be Tiny from several sources; growing takes them all and gives
  one back.
- **`SizeChangeExpirySystem`** (Core's only system) puts the size back, trying again every half second while there is no room.
- **Corpses change size too**, and never block: `DeathSystem` gives every corpse a `NonBlockingComponent` of its own, since one
  that died Tiny would block again once the spell ended. A Tiny corpse is crossed out in its cell of the tile's grid.
- **`SizeChange`** is the effect entry, for creatures and their corpses; a chest or a shop is one only
  once it has gained a race (`LivingCreatures`). The Grow and Shrink spells are
  test content the player starts with (marked TEMPORARY in `PlayerKit`).
- **Not shown** in the Health window or the status icons, only in Admin Mode's inspection.
