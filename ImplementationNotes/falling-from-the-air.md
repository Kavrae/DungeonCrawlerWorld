# Falling from the air (2026-12-23)

**Flying has no floor, so what is let go of there comes down on Ground.**
`Falling` is the one place that says which layer has no floor and what lies straight below a tile.

- **A drop** follows `ItemDrops` like any other, aimed on the dropper's own layer, and lands straight below: in the pile
  there or a new one, never in a container, a corpse or a shop. `DropReceivers.FindAt` answers Ground for any tile in the
  air, so the container wash, "Add" and the pointer's pick agree with it. A wall below refuses it (`NothingToLandOn`).
- **`FallingDrops`** adds what only such a drop has: one hit of 5 Physical Blunt to every living creature on the landing
  tile (`LivingCreatures`, the rule sensing uses, so a chest or shop with health isn't hit), credited to the dropper but
  shaped by none of their stats, as terrain's is. The creature's own IncomingDamage modifiers and immunities count.
- **It waits for the action lock and takes it** (`ActionLocked`), since otherwise a stack dropped one at a time is a free hit
  each. Paused, that means one drop. A toggle item lit in Ground mode is dropped by a use with a lock of its own, so it does
  neither (`isPartOfUse`), and Presentation asks `CanLandAt` rather than `RefusalAt` for it.
- **A dead flyer** (`FallingFlyers`, subscribed after `DeathSystem`, so it is already a corpse that blocks nothing) goes
  through `EntityTeleporter` to the nearest place its whole footprint fits between walls (`OpenTiles`, which item piles
  put back after an unload use too), and hurts nobody. With none within 16 tiles it stays in the air.
- **Measured** (headless Release A/B, seed 1, frames 600-3600): same world, all systems +2.9% against a 2.5% spread, spread
  evenly over systems this didn't touch. No flyer died and nothing was dropped in the range, so a fall itself isn't in it.
