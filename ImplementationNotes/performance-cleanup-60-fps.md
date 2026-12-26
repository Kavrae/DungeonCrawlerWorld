# Performance cleanup and the 60 fps limit (2026-12-24)

**The limit is a steady 60 fps: 16.67 ms a frame, on average and at worst.** The game is expected to get gradually slower as
it gains features, and that is accepted within it. The first frames of a session always go over it, as in almost every
game, and are a loading screen's to cover (TODO "Loading screen"). No limit is set on drift: a cleanup like this one is run
from time to time to take it back. The benchmark skill prints each run against the budget and saves the answer
(`withinBudget`).

**The drift** (headless Release A/Bs of old commits against this one, `EcsContext.Update` ms/frame): since 13 November
0.958 to 1.360, since 26 November 1.219 to 1.376, since 15 December 1.313 to 1.355, since 17 December 1.335 to 1.353.

**What was fixed.** The world simulated is the same before and after (one fingerprint).
- **Cheap questions first.** An NPC's decision, a move and a terrain contact each ask what most often says no before reading
  anything dearer; regeneration asks whether health is missing before working out its rate; an aura asks whether the entity is
  already exposed before the power reaching it, and an entity with no source of its own reads the cell's total.
- **One look-up instead of several.** A burning body part's tick finds its body plan and state once (`EntityBodyParts`); a step
  clears itself and starts its cooldown in one write (`MovementCooldown.StartStep`).
- **`LineOfSight.IsVisible`** answers at once for a tile and the four beside it.
- **Only what is seen is planned** (`MapDrawOrder` takes the `IMapSight`), so a crowd in the dark is never laid out or sorted.
- **A windup too far off to be seen isn't resolved** (`ActionTargetingController.CouldBeSeen`), by a distance that errs toward
  resolving.
- **What covers the player** is asked only of what is drawn near them on screen (`MapRenderer.IsCovered`).
- **The glow image ignores light auras** (`RemoveLightSources`), so a lantern carried through the view doesn't rebuild it.
- **One tile's terrain or wall change** redraws the terrain image only when it is near the view.
- **The hotbar resolves a slot once an update** (`SlotState`), and Draw reads that. The pointer's pick for the cursor text is
  reused by the hovered outline. The map's light no longer splits the batch (`SpriteEffectBatch`).

**Measured** (Release, seed 1). Headless, frames 600-3600, five runs a side and then four: `EcsContext.Update` 1.557 to 1.516
(-2.7%) and 1.485 to 1.374 (-7.4%), both within the runs' own spread (8% and 20%), so the total is only probably lower. The
rows aimed at fell both times: `SimpleHealthRegenSystem` -31% and -33%, `ComplexHealthRegenSystem` -21% and -26%,
`BodyPartBurningSystem` -16% and -22%, `TerrainContactSystem` -12% and -15%. `NpcDecisionSystem`, `AuraSystem` and
`MovementSystem` fell 1 to 6%, no more than noise. Windowed, frames 600-1500, two runs a side interleaved: `Shell.Draw` plus
`SpriteBatch.End` 0.495 and 0.394 before, 0.374 and 0.368 after. `SpriteBatch.End` alone rose (0.04 to 0.11), because the
frame's quads are now sent there rather than in the middle of `Shell.Draw`. A whole windowed frame averages 2.1 ms, 13% of the
budget. **Most of the drift is features' own cost and remains.**
