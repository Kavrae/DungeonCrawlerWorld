# Window-shift tier drain: chunk-bucketed stripe sets rejected

Investigated 2026-09-26: should each `TieredEntityStripeSet` bucket its entities by neighborhood,
making a tier a property of the neighborhood so a window shift costs work per neighborhood rather
than per entity? No.

Measured (Release, seed 1, 3072², a temporary headless probe that teleports the player across a
border, counters on every tier change):

| | Diagonal shift | Straight shift |
|---|---|---|
| Entities dequeued | 815k | 508k |
| Tier changes | 439k | 364k |
| Drain settles after | ~1,590 frames (26 s) | ~990 frames (16.5 s) |
| Drain total | 930 ms | 711 ms |
| Skeleton builds (to Neighborhood) | 271 ms | 211 ms |
| Stripe-set `TierChanged` calls / real migrations | 3.07M / 0.2M | 2.55M / 0.2M |

- **~40% of dequeues are wasted:** neighborhoods queued while unloaded are walked after the streamer
  has loaded them, and their entities were born with the right tier.
- **60-67% of tier changes are Borough <-> Beyond,** unsimulated on both sides.
- **The changes that matter** are ~72k entering Neighborhood (builds, per entity by nature) and ~73k
  leaving it.
- **93% of stripe-set `TierChanged` calls are no-ops,** mostly skeletons, which no tiered set holds.
- **The drain isn't the worst frame.** It is budgeted at ~0.6 ms/frame; the spikes were the teleport
  frame itself and streamer/GC frames.

Why the idea was dropped: bucketing would remove only the stripe-set share of the drain. Thawing
still reaches every entity (builds, `SimulationScope` resume), Local still needs a per-entity
overlay, and the two queue fixes below remove most of the drain without restructuring anything.
Steady-state and move costs were not a concern (only one neighborhood is ever at Neighborhood tier;
movers only live in simulated tiers).

Decisions (don't re-litigate):
1. **Four tiers, each with its own job:** Local fully simulated, Neighborhood simulated slowly,
   Borough updated by end-of-day estimates (TODO "Borough end-of-day summaries"), Beyond frozen.
   Borough and Beyond are therefore not merged, even though nothing tells them apart yet.
2. **All four values stay exact on every entity.** Borough/Beyond is not moved to a
   neighborhood-level property: one rule for every tier is worth more than the saved work.
3. **Borough <-> Beyond transitions drain last,** after thawing and freezing. End-of-day summaries
   allow a time buffer so the labels have settled before they run.
4. **Neighborhoods not loaded at the shift are not queued;** whatever loads them tiers them at birth.

Landed 2026-09-26: `ProcessingTierTransitionBand` (Thawing, Freezing, Unsimulated) and the
`IMapQuery.IsNeighborhoodLoaded` check in `ProcessingTierSystem.QueueIfTierChanged`. The queue moved
onto `ProcessingTierResolver.Transitions` so anything waiting on a shift can ask
`HasPendingSimulatedChanges` (thaw and freeze bands done). Measured with scripted headless teleports
(a benchmark flag since removed; Release, seed 1, 3072², frames settled after the teleport):

| Teleport | All tiers, before -> after | Simulation settled |
|---|---|---|
| East into (1, 0) | 1,137 -> 710 | 284 |
| Diagonal into (1, -1) | 1,417 -> 708 | 283 |
| Back to (0, 0) | 1,137 -> 1,136 | 283 |

A teleport back only reorders the work: nothing it touches is unloaded. Frame cost across the run
unchanged (-4.4%, inside the noise), and the world differs because freezing now lands earlier.
