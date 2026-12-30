# One body from two races (2026-12-24)

**Any two races make one body by rule, with no pair written by hand.** Before this the second race's parts were appended to the first's: two heads, four arms, a throw on the first hit.

- **`BodyPlanMerge`**, a pure function over a list of `RaceFacet`s. A part matches one of the same `BodyPartType`, by name and
  then in order. Matched parts become one at the average of their maximums, vital if either was; unmatched ones are added at
  their own. So a body has the larger of the two counts of each type.
- **Simple health that gains a race becomes its parts** (a chest, a Tank's baseline), averaged with the race's total. Body plans
  are shared, so that share is kept on the entity (`BodyPartStateComponent.MaximumHealthScale`). No entity ever holds both kinds
  of health.
- **Part ids never move:** the first race's parts come first and later ones only add after them, so a burning part, a wound and
  a snapshot stay on the right part.
- **The first race sets the posture.** `VerticalPosition` only orders one race's own parts, so a matched part keeps the first
  race's height and an added one is placed between the parts the two share. Averaging was refused: the scales differ.
- **Limits:** `RaceFacet.MaximumBodyParts` 16, checked by name at build; `BodyPartStateComponent.MaximumParts` 32. Every pair
  fits, so nothing checks a pair. `BlueprintRegistry.BodyPlanOf(race1, race2)` caches each, dropped when a definition is replaced.
- **`MaximumHealthShift.GrantRace` is the one way a race is granted**, at build or on a live entity. A part keeps its missing
  health, a disabled one stays disabled, an added one starts full, simple health becomes the same fraction of every part, and a
  corpse gains none.
- **Two races at most** (`RaceSlotsComponent.MaximumRaces`); a third is dropped. The merge takes a list so that three could
  each count equally: chained pair by pair, the last race would weigh half.
- **`EntityHeritage`** (races, classes, a signature of the applied parts) is what a view compares to know a name or race line has changed. The
  inspector's race line once kept showing the old race.
- **The Rat** is the first race that isn't upright (four legs, head level with its torso), spawned only from Admin Mode until
  TODO "Janitor Mobs".
- **Measured** (headless Release A/B, seed 1, frames 600-3600, 3 runs a side): all systems 1.293 to 1.311 ms a frame, +1.4%
  against a 1.7% spread, nothing flagged. The two builds played different worlds, as expected: Goblin Fairies are among the
  spawns. `ComplexHealthRegenSystem` (-25%) and `BodyPartEffectsSystem` (-32%) got cheaper for the same number of hurt creatures,
  probably from reading one array where there were two; that wasn't isolated. Memory: `BodyPartStateComponent` +2.5 MB for
  11,577 holders, live heap +5.1 MB, one run a side. Hybrids being hit or gaining a race aren't measured on their own.
